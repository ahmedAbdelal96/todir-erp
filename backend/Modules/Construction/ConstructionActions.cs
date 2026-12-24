using System.Text.Json;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Contracts.Purchasing;
using Shared.Primitives.Identifiers;
using Todir.Sales.Contracts;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed partial class ConstructionWorkspaceService
{
    public async Task<ConstructionDocumentDto> ActAsync(TenantId tenant,Guid entity,Guid actor,Guid membership,string kind,Guid id,
        string action,ConstructionActionRequest request,string? idempotencyKey,Guid correlation,CancellationToken ct)
    {
        var key=Key(idempotencyKey);
        var hash=Hash(new {operation=action,kind,id,request});
        if(action=="handoff") return await HandoffAsync(tenant,entity,actor,membership,id,request,key,hash,correlation,ct);
        return await store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            if(await ReplayAsync(c,t,tenant,entity,key,hash,ct) is {} replay)
                return await GetAsync(c,t,tenant,entity,kind,replay,ct) ?? throw new ConstructionException("construction.document_not_found");
            var doc=await GetAsync(c,t,tenant,entity,kind,id,ct) ?? throw new ConstructionException("construction.document_not_found");
            if(doc.ProjectId is {} project) await ValidateProjectAsync(tenant,entity,project,actor,membership,ct);
            Require(doc.Version==request.Version,"version_conflict");
            var resultId=id;
            var next=doc.State;
            var reason=request.Reason?.Trim();
            var requiresReason=action is "correct" or "dispute" or "cancel" or "terminate" || action=="revise" && doc.State=="Active";
            if(requiresReason) Text(reason,1000);
            switch(action)
            {
                case "revise":
                {
                    Require((kind is "estimates" or "contracts" or "certificates" or "opening-batches") &&
                        (doc.State=="Draft" || kind=="contracts" && doc.State=="Active"),"transition_invalid");
                    Require(request.Details is {},"details_required");
                    var details=await NormalizeAsync(c,t,tenant,entity,actor,membership,kind,doc.ProjectId,doc.SiteId,doc.ContractId,
                        request.Details!.Value,doc.Details,doc.CorrectionOfId,ct);
                    if(kind=="contracts" && doc.State=="Active")
                        await ValidateContractRevisionAsync(c,t,tenant,entity,doc,details,ct);
                    await InsertRevisionAsync(c,t,tenant,entity,id,doc.Revision+1,details,reason,actor,ct);
                    await ExecuteAsync(c,t,"update business_construction.construction_document set revision=revision+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
                    break;
                }
                case "issue":
                    Require(kind=="estimates" && doc.State=="Draft","transition_invalid"); next="Issued"; break;
                case "award":
                {
                    Require(kind=="estimates" && doc.State=="Issued","transition_invalid");
                    var estimate=ConstructionJson.Read<EstimateDetails>(doc.Details);
                    Require(estimate.CustomerPartyId is not null,"customer_required");
                    var award=request.Details is {} ad ? ConstructionJson.Read<EstimateAwardRequest>(ad) : new EstimateAwardRequest();
                    var date=award.AwardedOn??DateOnly.FromDateTime(DateTime.UtcNow);
                    Require(date!=default && award.ProjectId is null && award.CreateProjectName is null,"award_invalid");
                    var awarded=ConstructionJson.Element(estimate with {AwardedOn=date});
                    await InsertRevisionAsync(c,t,tenant,entity,id,doc.Revision+1,awarded,reason,actor,ct);
                    await ExecuteAsync(c,t,"update business_construction.construction_document set revision=revision+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
                    next="Awarded"; break;
                }
                case "quote":
                {
                    Require(kind=="estimates" && doc.State=="Issued" && request.Details is not null,"transition_invalid");
                    var estimate=ConstructionJson.Read<EstimateDetails>(doc.Details);
                    var quote=ConstructionJson.Read<EstimateQuotationRequest>(request.Details!.Value);
                    Require(estimate.QuotationId is null && (estimate.CustomerPartyId is null || estimate.CustomerPartyId==quote.PartyId),"quotation_conflict");
                    Require(quote.QuoteDate!=default && (quote.ValidUntil is null || quote.ValidUntil>=quote.QuoteDate),"date_invalid");
                    Require(await roles.HasActiveRoleAsync(tenant,quote.PartyId,entity,"Customer",ct),"party_not_found");
                    var lines=new List<SalesCommercialLine>();
                    foreach(var line in estimate.Lines)
                    {
                        var qty=line.Basis=="Fixed"?1m:line.Quantity!.Value;
                        var amount=line.SellingAmount!.Value;
                        var rate=decimal.Round(amount/qty,8,MidpointRounding.ToEven);
                        Require(Amount(rate*qty)==amount,"quotation_price_precision");
                        var unit=line.UnitId is {} unitId ? await units.FindActiveUnitAsync(tenant,unitId,ct) : null;
                        lines.Add(new(line.ProductVariantId,line.UnitId,line.Description,qty,rate,0,unit?.Code));
                    }
                    var quotation=await services.GetRequiredService<ISalesQuotationCapabilities>().CreateDraftQuotationAsync(tenant,actor,
                        new(entity,quote.PartyId,estimate.CurrencyCode,quote.QuoteDate,quote.ValidUntil,lines,doc.Number,
                            $"construction-quote:{id:D}:{doc.Revision}"),ct);
                    var updated=ConstructionJson.Element(estimate with {QuotationId=quotation,CustomerPartyId=quote.PartyId});
                    await InsertRevisionAsync(c,t,tenant,entity,id,doc.Revision+1,updated,reason,actor,ct);
                    await ExecuteAsync(c,t,"update business_construction.construction_document set revision=revision+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
                    break;
                }
                case "link-project":
                {
                    Require(kind=="estimates" && doc.State=="Awarded" && doc.ProjectId is null,"transition_invalid");
                    Require(request.Details is {},"details_required");
                    var link=ConstructionJson.Read<EstimateAwardRequest>(request.Details!.Value);
                    Require((link.ProjectId is null)!=(link.CreateProjectName is null),"project_required");
                    Guid projectId;
                    if(link.ProjectId is {} existing)
                    {
                        await ValidateProjectAsync(tenant,entity,existing,actor,membership,ct);
                        projectId=existing;
                    }
                    else
                    {
                        var name=Text(link.CreateProjectName);
                        projectId=await services.GetRequiredService<IProjectSourceIntegrationCapabilities>().CreateFromConstructionAwardAsync(
                            tenant,actor,membership,new CreateProjectFromConstructionAwardRequest(entity,id,doc.Revision,
                                $"construction-award:{id:D}",name),correlation,ct);
                    }
                    await ExecuteAsync(c,t,"update business_construction.construction_document set project_id=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id,projectId);
                    break;
                }
                case "agree":
                {
                    Require(kind=="contracts" && doc.State=="Draft","transition_invalid");
                    var con=ConstructionJson.Read<ContractDetails>(doc.Details);
                    Require(con.SignedOn is not null,"agreement_evidence_required"); next="Active"; break;
                }
                case "certify":
                {
                    Require(kind=="certificates" && doc.State=="Draft","transition_invalid");
                    var refreshed=await NormalizeAsync(c,t,tenant,entity,actor,membership,kind,doc.ProjectId,doc.SiteId,doc.ContractId,
                        doc.Details,doc.Details,doc.CorrectionOfId,ct);
                    var old=ConstructionJson.Read<CertificateDetails>(doc.Details);
                    var cert=ConstructionJson.Read<CertificateDetails>(refreshed);
                    Require(old.ContractRevision==cert.ContractRevision && old.GrossAmount==cert.GrossAmount &&
                        old.Lines.Select(x=>(x.ContractLineId,x.PreviousQuantity,x.CurrentQuantity,x.GrossAmount))
                            .SequenceEqual(cert.Lines.Select(x=>(x.ContractLineId,x.PreviousQuantity,x.CurrentQuantity,x.GrossAmount))),"certificate_stale_conflict");
                    Require(string.IsNullOrWhiteSpace(cert.ExternalReference) || !string.IsNullOrWhiteSpace(cert.EvidenceReference),"certificate_evidence_required");
                    cert=cert with {CertifiedOn=cert.CertifiedOn??DateOnly.FromDateTime(DateTime.UtcNow)};
                    if(doc.CorrectionOfId is {} original)
                    {
                        var prior=await GetAsync(c,t,tenant,entity,"certificates",original,ct);
                        Require(prior?.State is "Certified" or "Disputed","correction_source_invalid");
                        var handed=await ScalarAsync(c,t,"select exists(select 1 from business_construction.owner_handoff where tenant_id=$1 and legal_entity_id=$2 and document_id=$3)",ct,tenant.Value,entity,original);
                        Require(handed is not true,"owner_correction_required");
                        await RequireUnreleasedRetentionSourceAsync(c,t,tenant,entity,original,ct);
                        await ExecuteAsync(c,t,"update business_construction.construction_document set state='Corrected',version=version+1,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,original);
                    }
                    await InsertRevisionAsync(c,t,tenant,entity,id,doc.Revision+1,ConstructionJson.Element(cert),reason,actor,ct);
                    await ExecuteAsync(c,t,"update business_construction.construction_document set revision=revision+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
                    next="Certified"; break;
                }
                case "dispute":
                    Require(kind=="certificates" && doc.State=="Draft","transition_invalid"); next="Disputed"; break;
                case "correct":
                {
                    Require((kind=="certificates" && doc.State is "Certified" or "Disputed") ||
                        (kind is "activities" or "funding" && doc.State=="Recorded"),"transition_invalid");
                    Require(request.Details is {},"details_required");
                    if(kind=="funding")
                    {
                        await RequireUnusedAdvanceAllocationAsync(c,t,tenant,entity,id,ct);
                        var used=await ScalarAsync(c,t,"""
                          select exists(select 1 from business_construction.certificate_basis b join business_construction.construction_document d
                            on d.tenant_id=b.tenant_id and d.legal_entity_id=b.legal_entity_id and d.id=b.document_id and d.revision=b.revision
                          where b.tenant_id=$1 and b.legal_entity_id=$2 and b.funding_id=$3 and d.state='Certified')
                          """,ct,tenant.Value,entity,id);
                        Require(used is not true,"funding_used_conflict");
                    }
                    if(kind=="certificates")
                    {
                        var handed=await ScalarAsync(c,t,"select exists(select 1 from business_construction.owner_handoff where tenant_id=$1 and legal_entity_id=$2 and document_id=$3)",ct,tenant.Value,entity,id);
                        Require(handed is not true,"owner_correction_required");
                    }
                    var details=await NormalizeAsync(c,t,tenant,entity,actor,membership,kind,doc.ProjectId,doc.SiteId,doc.ContractId,
                        request.Details!.Value,null,id,ct);
                    resultId=Guid.CreateVersion7();
                    var number=await NextNumberAsync(c,t,tenant,entity,kind,ct);
                    var state=kind=="certificates"?"Draft":"Recorded";
                    await ExecuteAsync(c,t,"""
                       insert into business_construction.construction_document(tenant_id,legal_entity_id,id,kind,number,name,project_id,site_id,contract_id,correction_of_id,state,created_by)
                       values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)
                       """,ct,tenant.Value,entity,resultId,kind,number,doc.Name,doc.ProjectId,doc.SiteId,doc.ContractId,id,state,actor);
                    await InsertRevisionAsync(c,t,tenant,entity,resultId,1,details,reason,actor,ct);
                    if(kind!="certificates")
                        next="Corrected";
                    break;
                }
                case "allocate":
                {
                    Require(kind=="funding" && doc.State=="Recorded","transition_invalid");
                    Require(request.Details is {},"details_required");
                    var funding=ConstructionJson.Read<FundingDetails>(doc.Details);
                    Require(funding.Kind is "Receipt" or "Advance","payment_required");
                    await RequireUnusedAdvanceAllocationAsync(c,t,tenant,entity,id,ct);
                    var a=ConstructionJson.Read<FundingAllocationRequest>(request.Details!.Value).Allocations;
                    Require(a is not null && a.Count<=500 && a.Select(x=>x.ProjectId).Distinct().Count()==a.Count,"allocation_invalid");
                    foreach(var allocation in a!)
                    {
                        Number(allocation.Amount,true);
                        await ValidateProjectAsync(tenant,entity,allocation.ProjectId,actor,membership,ct);
                    }
                    var sum=a!.Sum(x=>x.Amount);
                    Require(sum<=funding.Amount,"allocation_exceeds_payment");
                    var updated=ConstructionJson.Element(funding with {Allocations=a,UnallocatedAmount=funding.Amount-sum});
                    await InsertRevisionAsync(c,t,tenant,entity,id,doc.Revision+1,updated,reason,actor,ct);
                    await ExecuteAsync(c,t,"update business_construction.construction_document set revision=revision+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
                    break;
                }
                case "complete":
                    Require(kind=="contracts" && doc.State=="Active" || kind=="work-packages" && doc.State=="Active","transition_invalid"); next="Completed"; break;
                case "terminate":
                    Require(kind=="contracts" && doc.State=="Active","transition_invalid");
                    next="Terminated"; break;
                case "close":
                    Require(kind=="contracts" && doc.State is "Completed" or "Terminated","transition_invalid");
                    var pending=await ScalarAsync(c,t,"""
                      select exists(select 1 from business_construction.construction_document d
                      left join business_construction.certificate cert on cert.tenant_id=d.tenant_id and cert.legal_entity_id=d.legal_entity_id and cert.document_id=d.id and cert.revision=d.revision
                      where d.tenant_id=$1 and d.legal_entity_id=$2 and d.contract_id=$3 and d.kind='certificates'
                        and (d.state in ('Draft','Disputed') or (d.state='Certified' and cert.net_amount>coalesce(
                          (select sum(h.amount) from business_construction.owner_handoff h where h.tenant_id=d.tenant_id and h.legal_entity_id=d.legal_entity_id and h.document_id=d.id and h.state='Completed'),0))))
                      """,ct,tenant.Value,entity,id);
                    Require(pending is not true,"unresolved_certificates_conflict"); next="Closed"; break;
                case "validate":
                    Require(kind=="opening-batches" && doc.State=="Draft","transition_invalid");
                    await ValidateOpeningAsync(c,t,tenant,entity,doc,ct); next="Validated"; break;
                case "apply":
                    Require(kind=="opening-batches" && doc.State=="Validated","transition_invalid");
                    await ValidateOpeningAsync(c,t,tenant,entity,doc,ct);
                    var unlinked=await ScalarAsync(c,t,"""
                      select exists(select 1 from business_construction.opening_row r
                       where r.tenant_id=$1 and r.legal_entity_id=$2 and r.document_id=$3 and r.revision=$4
                         and r.kind in ('Receivable','Payable') and not exists(
                           select 1 from business_construction.owner_opening_link l where l.tenant_id=r.tenant_id
                            and l.legal_entity_id=r.legal_entity_id and l.document_id=r.document_id and l.revision=r.revision and l.row_key=r.row_key))
                      """,ct,tenant.Value,entity,id,doc.Revision);
                    Require(unlinked is not true,"owner_opening_link_required"); next="Applied"; break;
                case "cancel":
                    Require(doc.State is "Draft" or "Issued" or "Disputed" or "Validated" ||
                        kind=="work-packages" && doc.State=="Active","transition_invalid");
                    if(kind=="work-packages")
                    {
                        var used=await ScalarAsync(c,t,"select exists(select 1 from business_construction.activity a join business_construction.construction_document d on d.tenant_id=a.tenant_id and d.legal_entity_id=a.legal_entity_id and d.id=a.document_id and d.revision=a.revision where a.tenant_id=$1 and a.legal_entity_id=$2 and a.work_package_id=$3 and d.state='Recorded')",ct,tenant.Value,entity,id);
                        Require(used is not true,"work_package_has_activity_conflict");
                    }
                    next="Cancelled"; break;
                default: throw new ConstructionException("construction.action_invalid");
            }
            await ExecuteAsync(c,t,"update business_construction.construction_document set state=$4,version=version+1,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",
                ct,tenant.Value,entity,id,next);
            await ExecuteAsync(c,t,"insert into business_construction.document_event(tenant_id,legal_entity_id,document_id,version,operation,previous_state,state,reason,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9)",ct,tenant.Value,entity,id,doc.Version+1,action,doc.State,next,reason,actor);
            await ReceiptAsync(c,t,tenant,entity,key,hash,resultId,actor,ct);
            return await GetAsync(c,t,tenant,entity,kind,resultId,ct) ?? throw new ConstructionException("construction.document_not_found");
        },ct);
    }

    private static async Task ValidateContractRevisionAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,
        ConstructionDocumentDto old,JsonElement details,CancellationToken ct)
    {
        var before=ConstructionJson.Read<ContractDetails>(old.Details);
        var after=ConstructionJson.Read<ContractDetails>(details);
        Require(before.Direction==after.Direction && before.PartyId==after.PartyId && before.CurrencyCode==after.CurrencyCode &&
            before.PurchaseOrderId==after.PurchaseOrderId,"contract_identity_conflict");
        foreach(var l in before.Lines)
        {
            var used=await ScalarAsync(c,t,"""
                select exists(select 1 from business_construction.construction_document d
                  left join business_construction.certificate_line cl on cl.tenant_id=d.tenant_id and cl.legal_entity_id=d.legal_entity_id and cl.document_id=d.id and cl.revision=d.revision
                  left join business_construction.work_package wp on wp.tenant_id=d.tenant_id and wp.legal_entity_id=d.legal_entity_id and wp.document_id=d.id and wp.revision=d.revision
                  where d.tenant_id=$1 and d.legal_entity_id=$2 and d.contract_id=$3
                    and ((d.state='Certified' and cl.contract_line_id=$4) or (d.state in ('Active','Completed') and wp.contract_line_id=$4)))
                """,ct,tenant.Value,entity,old.Id,l.Id);
            if(used is not true) continue;
            var replacement=after.Lines.FirstOrDefault(x=>x.Id==l.Id);
            Require(replacement is not null && replacement.Basis==l.Basis && replacement.UnitId==l.UnitId &&
                replacement.PurchaseOrderLineId==l.PurchaseOrderLineId,"used_line_conflict");
            var qty=Convert.ToDecimal(await ScalarAsync(c,t,"""
                select coalesce(sum(w.quantity),0) from business_construction.work_package w
                join business_construction.construction_document d on d.tenant_id=w.tenant_id and d.legal_entity_id=w.legal_entity_id and d.id=w.document_id and d.revision=w.revision
                where w.tenant_id=$1 and w.legal_entity_id=$2 and d.contract_id=$3 and w.contract_line_id=$4 and d.state in ('Active','Completed')
                """,ct,tenant.Value,entity,old.Id,l.Id)??0m,CultureInfo.InvariantCulture);
            Require(replacement!.Quantity is null || replacement.Quantity>=qty,"scope_overallocated");
            var certified=Convert.ToDecimal(await ScalarAsync(c,t,"""
                select coalesce(sum(cl.gross_amount),0) from business_construction.certificate_line cl
                join business_construction.construction_document d on d.tenant_id=cl.tenant_id and d.legal_entity_id=cl.legal_entity_id and d.id=cl.document_id and d.revision=cl.revision
                where cl.tenant_id=$1 and cl.legal_entity_id=$2 and d.contract_id=$3 and cl.contract_line_id=$4 and d.state='Certified'
                """,ct,tenant.Value,entity,old.Id,l.Id)??0m,CultureInfo.InvariantCulture);
            Require(replacement.FixedAmount is null || replacement.FixedAmount>=certified,"scope_overallocated");
        }
    }

    private static async Task ValidateOpeningAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,
        ConstructionDocumentDto doc,CancellationToken ct)
    {
        var opening=ConstructionJson.Read<OpeningDetails>(doc.Details);
        foreach(var row in opening.Rows)
        {
            if(row.Kind=="ManagedSpend") { Require(row.Amount is >0 && !string.IsNullOrWhiteSpace(row.Reference),"opening_row_invalid"); continue; }
            if(row.Kind=="AdvanceReference")
            {
                Require(doc.ContractId is not null && row.ContractLineId is null && row.Amount is >0 &&
                    !string.IsNullOrWhiteSpace(row.Reference),"opening_row_invalid");
                var advanceContract=await GetAsync(c,t,tenant,entity,"contracts",doc.ContractId!.Value,ct);
                Require(advanceContract?.ProjectId==doc.ProjectId,"opening_contract_invalid");
                var terms=ConstructionJson.Read<ContractDetails>(advanceContract!.Details);
                Require(row.CurrencyCode==terms.CurrencyCode,"opening_row_invalid");
                continue;
            }
            Require(doc.ContractId is not null && row.ContractLineId is not null,"opening_contract_required");
            var con=await GetAsync(c,t,tenant,entity,"contracts",doc.ContractId!.Value,ct);
            Require(con?.ProjectId==doc.ProjectId,"opening_contract_invalid");
            var line=ConstructionJson.Read<ContractDetails>(con!.Details).Lines.FirstOrDefault(x=>x.Id==row.ContractLineId);
            Require(line is not null,"contract_line_not_found");
            if(row.Kind=="CertifiedQuantity") Require(row.Quantity is >0,"opening_row_invalid");
            if(row.Kind=="CertifiedValue") Require(row.Amount is >0 && row.CurrencyCode==ConstructionJson.Read<ContractDetails>(con.Details).CurrencyCode,"opening_row_invalid");
            if(row.Kind is "Receivable" or "Payable")
            {
                var terms=ConstructionJson.Read<ContractDetails>(con.Details);
                Require(row.Amount is >0 && row.CurrencyCode==terms.CurrencyCode && !string.IsNullOrWhiteSpace(row.Reference) &&
                    (row.Kind=="Receivable"?terms.Direction=="Customer":terms.Direction=="Subcontract"),"opening_row_invalid");
            }
            var duplicate=await ScalarAsync(c,t,"""
                select exists(select 1 from business_construction.opening_row r
                join business_construction.opening_batch b on b.tenant_id=r.tenant_id and b.legal_entity_id=r.legal_entity_id and b.document_id=r.document_id and b.revision=r.revision
                join business_construction.construction_document d on d.tenant_id=b.tenant_id and d.legal_entity_id=b.legal_entity_id and d.id=b.document_id and d.revision=b.revision
                where r.tenant_id=$1 and r.legal_entity_id=$2 and b.source_name=$3 and r.row_key=$4 and d.state='Applied' and d.id<>$5)
                """,ct,tenant.Value,entity,opening.SourceName,row.RowKey,doc.Id);
            Require(duplicate is not true,"opening_duplicate_conflict");
        }
    }

    private async Task<ConstructionDocumentDto> HandoffAsync(TenantId tenant,Guid entity,Guid actor,Guid membership,Guid id,
        ConstructionActionRequest request,string key,string hash,Guid correlation,CancellationToken ct)
    {
        var details=request.Details is {} input ? ConstructionJson.Read<HandoffDetails>(input) : new HandoffDetails();
        var reserved=await store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            var replay=await ReplayAsync(c,t,tenant,entity,key,hash,ct);
            var doc=await GetAsync(c,t,tenant,entity,"certificates",id,ct) ?? throw new ConstructionException("construction.document_not_found");
            if(doc.ProjectId is {} p) await ValidateProjectAsync(tenant,entity,p,actor,membership,ct);
            if(replay is not null) return (doc,Amount:0m,Done:true);
            var cert=ConstructionJson.Read<CertificateDetails>(doc.Details);
            Require(doc.State=="Certified" && cert.NetAmount>0 && (cert.Adjustments?.Count??0)==0,"financial_policy_unavailable");
            var amount=details.Amount??cert.NetAmount;
            Require(amount>0 && amount<=cert.NetAmount && decimal.Round(amount,8)==amount,"handoff_amount_invalid");
            if(cert.Direction=="Subcontract")
                Require(amount==cert.NetAmount && !string.IsNullOrWhiteSpace(details.SupplierInvoiceNumber) && details.SupplierInvoiceDate is not null,"supplier_invoice_required");
            await using(var command=Command(c,t,"select request_hash,state from business_construction.owner_handoff where tenant_id=$1 and legal_entity_id=$2 and document_id=$3 and request_key=$4",tenant.Value,entity,id,key))
            await using(var reader=await command.ExecuteReaderAsync(ct))
            {
                if(await reader.ReadAsync(ct))
                {
                    Require(reader.GetString(0)==hash,"handoff_conflict");
                    var done=reader.GetString(1)=="Completed";
                    await reader.CloseAsync();
                    if(done) { await ReceiptAsync(c,t,tenant,entity,key,hash,id,actor,ct); return (doc,Amount:amount,Done:true); }
                    return (doc,Amount:amount,Done:false);
                }
            }
            Require(doc.Version==request.Version,"version_conflict");
            await using(var totals=Command(c,t,"""
                select coalesce(sum(amount),0),count(*) filter(where state='Pending') from business_construction.owner_handoff
                where tenant_id=$1 and legal_entity_id=$2 and document_id=$3
                """,tenant.Value,entity,id))
            await using(var r=await totals.ExecuteReaderAsync(ct))
            {
                await r.ReadAsync(ct);
                Require(r.GetDecimal(0)+amount<=cert.NetAmount && r.GetInt64(1)==0,"handoff_amount_conflict");
            }
            await ExecuteAsync(c,t,"insert into business_construction.owner_handoff(tenant_id,legal_entity_id,document_id,request_key,amount,request_hash) values($1,$2,$3,$4,$5,$6)",
                ct,tenant.Value,entity,id,key,amount,hash);
            return (doc,Amount:amount,Done:false);
        },ct);
        if(reserved.Done) return reserved.doc;
        var con=await store.GetAsync(tenant,entity,"contracts",reserved.doc.ContractId!.Value,ct) ?? throw new ConstructionException("construction.contract_not_found");
        var contract=ConstructionJson.Read<ContractDetails>(con.Details);
        var ownerKey=$"construction:{id:D}:{Hash(key)}";
        Guid owner;
        if(contract.Direction=="Customer")
        {
            owner=await services.GetRequiredService<IProjectSourceIntegrationCapabilities>().RequestConstructionInvoiceAsync(tenant,actor,membership,entity,id,reserved.Amount,ownerKey,correlation,ct);
        }
        else
        {
            Require(!string.IsNullOrWhiteSpace(details.SupplierInvoiceNumber) && details.SupplierInvoiceDate is not null,"supplier_invoice_required");
            owner=await services.GetRequiredService<IPurchasingSourceCapabilities>().RequestConstructionSupplierInvoiceAsync(tenant,actor,membership,entity,id,
                details.SupplierInvoiceNumber!,details.SupplierInvoiceDate!.Value,ownerKey,correlation,ct);
        }
        return await store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            if(await ReplayAsync(c,t,tenant,entity,key,hash,ct) is not null)
                return await GetAsync(c,t,tenant,entity,"certificates",id,ct) ?? throw new ConstructionException("construction.document_not_found");
            await ExecuteAsync(c,t,"update business_construction.owner_handoff set owner_id=$5,state='Completed' where tenant_id=$1 and legal_entity_id=$2 and document_id=$3 and request_key=$4",ct,tenant.Value,entity,id,key,owner);
            await ExecuteAsync(c,t,"update business_construction.construction_document set version=version+1,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id);
            await ExecuteAsync(c,t,"insert into business_construction.document_event(tenant_id,legal_entity_id,document_id,version,operation,state,actor_id) select tenant_id,legal_entity_id,id,version,'handoff',state,$4 from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant.Value,entity,id,actor);
            await ReceiptAsync(c,t,tenant,entity,key,hash,id,actor,ct);
            return await GetAsync(c,t,tenant,entity,"certificates",id,ct) ?? throw new ConstructionException("construction.document_not_found");
        },ct);
    }
}

public sealed record FundingAllocationRequest(IReadOnlyList<FundingAllocation> Allocations);
