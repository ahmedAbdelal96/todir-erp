using System.Text.Json;
using Shared.Contracts.Catalog;
using Shared.Contracts.Directory;
using Shared.Contracts.Payments;
using Shared.Contracts.Projects;
using Shared.Contracts.Purchasing;
using Shared.Primitives.Identifiers;
using Npgsql;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed partial class ConstructionWorkspaceService(ConstructionStore store, IProjectStatementReader projects,
    IDirectoryPartyRoleCapabilities roles, ICatalogUnitReader units,
    ICompletedPaymentSourceReader payments, IPurchasingReadCapabilities purchasing, IServiceProvider services,
    IProjectCostFactReader? projectCosts = null)
{
    private static readonly HashSet<string> Bases = ["UnitRate","Fixed","Milestone","TimeRate","EligibleCostPlus","FeeOnly"];
    private static readonly HashSet<string> Responsibilities = ["Company","Counterparty","Shared","NotApplicable"];
    private static void Require(bool condition,string code) { if(!condition) throw new ConstructionException("construction."+code); }
    private static string Text(string? value,int max=200)
    {
        var s=value?.Trim()??"";
        Require(s.Length is >= 2 && s.Length<=max,"text_invalid");
        return s;
    }
    private static string Currency(string? value)
    {
        var s=value?.Trim().ToUpperInvariant()??"";
        Require(s.Length==3 && s.All(char.IsAsciiLetter),"currency_invalid");
        return s;
    }
    private static decimal? Number(decimal? value,bool positive=false)
    {
        if(value is {} n) Require(n>=0 && (!positive || n>0) && n<=1_000_000_000_000m && decimal.Round(n,8)==n,"number_invalid");
        return value;
    }
    private static decimal Amount(decimal value)
    {
        Require(value>=0 && value<1_000_000_000_000_000_000m,"amount_invalid");
        return decimal.Round(value,8,MidpointRounding.ToEven);
    }
    private static IReadOnlyList<T> Lines<T>(IReadOnlyList<T>? items)
    {
        Require(items is {Count:>0 and <=500},"lines_invalid");
        return items!;
    }
    private static Guid LineId(Guid? id,HashSet<Guid> old)
    {
        if(id is null) return Guid.CreateVersion7();
        Require(id!=Guid.Empty && old.Contains(id.Value),"line_identity_invalid");
        return id.Value;
    }
    private async Task ValidateUnitAsync(TenantId tenant,Guid? unit,CancellationToken ct)
    {
        if(unit is {} id) Require(await units.FindActiveUnitAsync(tenant,id,ct) is not null,"unit_not_found");
    }
    private async Task ValidateProjectAsync(TenantId tenant,Guid entity,Guid project,Guid actor,Guid membership,CancellationToken ct)
    {
        Require(project!=Guid.Empty && await projects.FindAsync(tenant,entity,project,actor,membership,ct) is not null,"project_not_found");
    }
    private static async Task ValidateHeaderAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,
        string kind,Guid? project,Guid? site,Guid? contract,CancellationToken ct)
    {
        Require(kind is "opening-batches" or "estimates" || project is not null,"project_required");
        if(site is {} s)
        {
            var ok=await ScalarAsync(c,t,"select exists(select 1 from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and id=$3 and project_id=$4 and state in ('Draft','Active'))",ct,tenant.Value,entity,s,project);
            Require(ok is true,"site_scope_invalid");
        }
        if(contract is {} k)
        {
            var ok=await ScalarAsync(c,t,"select exists(select 1 from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=$3 and kind='contracts' and project_id=$4 and state='Active')",ct,tenant.Value,entity,k,project);
            Require(ok is true,"contract_scope_invalid");
        }
        Require(kind is not ("work-packages" or "activities") || site is not null,"site_required");
        Require(kind is not ("work-packages" or "certificates") || contract is not null,"contract_required");
    }

    public async Task<ConstructionDocumentDto> CreateAsync(TenantId tenant,Guid entity,Guid actor,Guid membership,string kind,
        ConstructionDocumentRequest request,string? idempotencyKey,CancellationToken ct)
    {
        Require(Kinds.Contains(kind),"collection_not_found");
        var key=Key(idempotencyKey);
        var hash=Hash(new { operation="create",kind,request });
        if(request.ProjectId is {} p) await ValidateProjectAsync(tenant,entity,p,actor,membership,ct);
        return await store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            if(await ReplayAsync(c,t,tenant,entity,key,hash,ct) is {} existing)
                return await GetAsync(c,t,tenant,entity,kind,existing,ct) ?? throw new ConstructionException("construction.document_not_found");
            var name=Text(request.Name);
            await ValidateHeaderAsync(c,t,tenant,entity,kind,request.ProjectId,request.SiteId,request.ContractId,ct);
            var id=Guid.CreateVersion7();
            var details=await NormalizeAsync(c,t,tenant,entity,actor,membership,kind,request.ProjectId,request.SiteId,request.ContractId,request.Details,null,null,ct);
            var number=await NextNumberAsync(c,t,tenant,entity,kind,ct);
            var state=kind switch {"work-packages"=>"Active","activities" or "funding"=>"Recorded",_=>"Draft"};
            await ExecuteAsync(c,t,"""
                insert into business_construction.construction_document(tenant_id,legal_entity_id,id,kind,number,name,project_id,site_id,contract_id,state,created_by)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)
                """,ct,tenant.Value,entity,id,kind,number,name,request.ProjectId,request.SiteId,request.ContractId,state,actor);
            await InsertRevisionAsync(c,t,tenant,entity,id,1,details,null,actor,ct);
            await ExecuteAsync(c,t,"insert into business_construction.document_event(tenant_id,legal_entity_id,document_id,version,operation,state,actor_id) values($1,$2,$3,1,'create',$4,$5)",ct,tenant.Value,entity,id,state,actor);
            await ReceiptAsync(c,t,tenant,entity,key,hash,id,actor,ct);
            return await GetAsync(c,t,tenant,entity,kind,id,ct) ?? throw new InvalidOperationException("Inserted document missing");
        },ct);
    }

    private async Task<JsonElement> NormalizeAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,Guid actor,Guid membership,
        string kind,Guid? project,Guid? site,Guid? contract,JsonElement input,JsonElement? previous,Guid? correctionOf,CancellationToken ct)
    {
        switch(kind)
        {
            case "estimates":
            {
                var d=ConstructionJson.Read<EstimateDetails>(input);
                if(d.CustomerPartyId is {} customer)
                    Require(await roles.HasActiveRoleAsync(tenant,customer,entity,"Customer",ct),"party_not_found");
                Require(previous is not null || d.QuotationId is null && d.AwardedOn is null,"estimate_source_invalid");
                if(previous is {} priorDetails)
                {
                    var existing=ConstructionJson.Read<EstimateDetails>(priorDetails);
                    Require(d.QuotationId==existing.QuotationId && d.AwardedOn==existing.AwardedOn,"estimate_source_invalid");
                }
                var prior=previous is {} prev ? ConstructionJson.Read<EstimateDetails>(prev).Lines.Where(l=>l.Id.HasValue).Select(l=>l.Id!.Value).ToHashSet() : [];
                var result=new List<EstimateLine>(); var seen=new HashSet<Guid>();
                foreach(var l in Lines(d.Lines))
                {
                    var id=LineId(l.Id,prior); Require(seen.Add(id),"line_duplicate");
                    Require(l.Basis is "UnitRate" or "Fixed" or "TimeRate","basis_invalid");
                    await ValidateUnitAsync(tenant,l.UnitId,ct);
                    Require(l.Basis=="Fixed" || l.Quantity is >0 && l.UnitId is not null,"quantity_required");
                    var qty=Number(l.Quantity,l.Basis!="Fixed");
                    var rates=new[]{l.MaterialRate,l.LaborRate,l.EquipmentRate,l.SubcontractRate,l.OverheadRate};
                    foreach(var rate in rates) Number(rate);
                    Number(l.SellingRate); Number(l.FixedAmount); Number(l.MarginPercent); Number(l.MarkupPercent);
                    Require(l.MarginPercent is null || l.MarginPercent<100,"margin_invalid");
                    Require(!(l.MarginPercent is not null && l.MarkupPercent is not null),"pricing_invalid");
                    var cost=Amount(rates.Sum(x=>x??0)*(l.Basis=="Fixed"?1:qty??0));
                    decimal? price=l.MarginPercent is {} m ? Amount(cost/(1-m/100)) :
                        l.MarkupPercent is {} u ? Amount(cost*(1+u/100)) :
                        l.Basis=="Fixed" ? l.FixedAmount : l.SellingRate is {} sr ? Amount(sr*(qty??0)) : null;
                    Require(price is not null,"selling_price_required");
                    result.Add(l with {Id=id,Description=Text(l.Description),EstimatedCost=cost,SellingAmount=price});
                }
                return ConstructionJson.Element(d with {CurrencyCode=Currency(d.CurrencyCode),Lines=result});
            }
            case "contracts":
            {
                var d=ConstructionJson.Read<ContractDetails>(input);
                Require(d.Direction is "Customer" or "Subcontract","direction_invalid");
                Require(await roles.HasActiveRoleAsync(tenant,d.PartyId,entity,d.Direction=="Customer"?"Customer":"Supplier",ct),"party_not_found");
                Require(d.EffectiveOn!=default,"date_required");
                if(d.Direction=="Customer") Require(d.PurchaseOrderId is null,"purchase_order_invalid");
                var order=d.PurchaseOrderId is {} orderId ? await purchasing.FindApprovedOrderAsync(tenant,entity,orderId,ct) : null;
                Require(d.PurchaseOrderId is null || order is not null && order.ProjectId==project && order.SupplierPartyId==d.PartyId && order.CurrencyCode==Currency(d.CurrencyCode),"purchase_order_invalid");
                if(d.SourceEstimateId is {} est)
                {
                    var e=await GetAsync(c,t,tenant,entity,"estimates",est,ct);
                    Require(e?.ProjectId==project && e?.State=="Awarded","estimate_scope_invalid");
                }
                var prior=previous is {} prev ? ConstructionJson.Read<ContractDetails>(prev).Lines.Where(l=>l.Id.HasValue).Select(l=>l.Id!.Value).ToHashSet() : [];
                var result=new List<ContractLine>(); var seen=new HashSet<Guid>();
                foreach(var l in Lines(d.Lines))
                {
                    var id=LineId(l.Id,prior); Require(seen.Add(id),"line_duplicate");
                    Require(Bases.Contains(l.Basis) && Responsibilities.Contains(l.MaterialResponsibility),"basis_invalid");
                    var unit=l.UnitId is {} uid ? await units.FindActiveUnitAsync(tenant,uid,ct) : null;
                    Require(l.UnitId is null || unit is not null,"unit_not_found");
                    Number(l.Quantity); Number(l.Rate); Number(l.FixedAmount); Number(l.FeePercent);
                    decimal? amount=l.Basis switch {
                        "UnitRate" or "TimeRate" => l.Quantity is >0 && l.Rate is >0 && unit is not null ? Amount(l.Quantity.Value*l.Rate.Value) : null,
                        "Fixed" or "Milestone" => l.FixedAmount is >0 ? l.FixedAmount : null,
                        "EligibleCostPlus" or "FeeOnly" => l.FeePercent is >0 and <=100 ? null : throw new ConstructionException("construction.fee_invalid"),
                        _ => null };
                    Require(l.Basis is "EligibleCostPlus" or "FeeOnly" || amount is not null,"contract_line_invalid");
                    Require(d.Direction!="Subcontract" || l.PurchaseOrderLineId is null || d.PurchaseOrderId is not null,"purchase_order_invalid");
                    if(order is not null)
                    {
                        var source=order.Lines.FirstOrDefault(x=>x.LineId==l.PurchaseOrderLineId);
                        Require(source is not null && source.IsService && l.Quantity is >0 && l.Quantity<=source.AvailableQuantity &&
                            (l.Basis=="UnitRate" || l.Basis=="TimeRate") && l.Rate==source.UnitPrice && unit?.Code==source.UnitCode,"purchase_order_line_invalid");
                    }
                    result.Add(l with {Id=id,Description=Text(l.Description),UnitCode=unit?.Code,Amount=amount});
                }
                Require(d.Direction!="Subcontract" || d.PurchaseOrderId is null || result.All(x=>x.PurchaseOrderLineId is not null),"purchase_order_line_required");
                return ConstructionJson.Element(d with {CurrencyCode=Currency(d.CurrencyCode),Lines=result});
            }
            case "work-packages":
            {
                var d=ConstructionJson.Read<WorkPackageDetails>(input);
                Require(d.Assignment is "Self" or "Subcontract","assignment_invalid");
                Number(d.Quantity,true);
                Require(d.Assignment=="Self" ? d.SubcontractId is null && d.SubcontractLineId is null :
                    d.SubcontractId is not null && d.SubcontractLineId is not null,"assignment_invalid");
                var con=await GetAsync(c,t,tenant,entity,"contracts",contract!.Value,ct);
                var line=ConstructionJson.Read<ContractDetails>(con!.Details).Lines.FirstOrDefault(x=>x.Id==d.ContractLineId);
                Require(line is not null,"contract_line_not_found");
                if(d.SubcontractId is {} sub)
                {
                    var sc=await GetAsync(c,t,tenant,entity,"contracts",sub,ct);
                    Require(sc?.ProjectId==project && sc?.State=="Active" && ConstructionJson.Read<ContractDetails>(sc.Details).Direction=="Subcontract","subcontract_scope_invalid");
                    var subLine=ConstructionJson.Read<ContractDetails>(sc!.Details).Lines.FirstOrDefault(x=>x.Id==d.SubcontractLineId);
                    Require(subLine is not null && (line!.UnitId is null || subLine.UnitId==line.UnitId),"subcontract_line_invalid");
                    if(subLine!.Quantity is {} subCap && d.Quantity is {} subQty)
                    {
                        var assigned=Convert.ToDecimal(await ScalarAsync(c,t,"""
                            select coalesce(sum(w.quantity),0) from business_construction.work_package w
                            join business_construction.construction_document d on d.tenant_id=w.tenant_id and d.legal_entity_id=w.legal_entity_id
                              and d.id=w.document_id and d.revision=w.revision
                            where w.tenant_id=$1 and w.legal_entity_id=$2 and w.subcontract_id=$3 and w.subcontract_line_id=$4 and d.state='Active'
                            """,ct,tenant.Value,entity,sub,d.SubcontractLineId)??0m,System.Globalization.CultureInfo.InvariantCulture);
                        Require(assigned+subQty<=subCap,"scope_overallocated");
                    }
                }
                if(line!.Quantity is {} cap && d.Quantity is {} qty)
                {
                    var allocated=Convert.ToDecimal(await ScalarAsync(c,t,"""
                        select coalesce(sum(w.quantity),0) from business_construction.work_package w
                        join business_construction.construction_document d on d.tenant_id=w.tenant_id and d.legal_entity_id=w.legal_entity_id and d.id=w.document_id and d.revision=w.revision
                        where w.tenant_id=$1 and w.legal_entity_id=$2 and d.contract_id=$3 and w.contract_line_id=$4 and d.state='Active'
                        """,ct,tenant.Value,entity,contract,d.ContractLineId)??0m,System.Globalization.CultureInfo.InvariantCulture);
                    Require(allocated+qty<=cap,"scope_overallocated");
                }
                return ConstructionJson.Element(d);
            }
            case "activities":
            {
                var d=ConstructionJson.Read<ActivityDetails>(input);
                Require(d.Kind is "Measurement" or "Labor" or "Equipment" or "Material" or "Note","activity_kind_invalid");
                Require(d.OccurredOn!=default,"date_required");
                Number(d.Quantity,d.Kind!="Note");
                Require(d.Kind=="Note" || d.Quantity is >0 && d.UnitId is not null,"quantity_required");
                await ValidateUnitAsync(tenant,d.UnitId,ct);
                if(d.WorkPackageId is {} workPackageId)
                {
                    var wp=await GetAsync(c,t,tenant,entity,"work-packages",workPackageId,ct);
                    Require(wp?.ProjectId==project && wp?.SiteId==site && wp?.State=="Active","work_package_scope_invalid");
                }
                else Require(d.Kind is "Measurement" or "Note","work_package_scope_invalid");
                return ConstructionJson.Element(d with {Notes=d.Notes?.Trim()});
            }
            case "certificates":
            {
                var d=ConstructionJson.Read<CertificateDetails>(input);
                Require(d.PeriodStart!=default && d.PeriodEnd>=d.PeriodStart,"period_invalid");
                var con=await GetAsync(c,t,tenant,entity,"contracts",contract!.Value,ct);
                Require(con?.State=="Active","contract_scope_invalid");
                var terms=ConstructionJson.Read<ContractDetails>(con!.Details);
                var result=new List<CertificateLine>(); var seen=new HashSet<Guid>(); var usedFunding=new HashSet<Guid>();
                var certificateLines = d.Lines is {Count:0} && d.Adjustments?.Any(a=>a.Kind=="RetentionRelease")==true
                    ? d.Lines : Lines(d.Lines);
                foreach(var l in certificateLines)
                {
                    Require(seen.Add(l.ContractLineId) && l.Mode is "Current" or "Cumulative","certificate_line_invalid");
                    var line=terms.Lines.FirstOrDefault(x=>x.Id==l.ContractLineId);
                    Require(line is not null,"contract_line_not_found");
                    Number(l.RequestedQuantity); Number(l.AcceptedQuantity); Number(l.RequestedAmount); Number(l.AcceptedAmount);
                    decimal prevQty=0,prevAmount=0;
                    await using(var cmd=Command(c,t,"""
                       select coalesce(sum(l.current_quantity),0),coalesce(sum(l.gross_amount),0)
                       from business_construction.certificate_line l join business_construction.construction_document d
                         on d.tenant_id=l.tenant_id and d.legal_entity_id=l.legal_entity_id and d.id=l.document_id and d.revision=l.revision
                       where l.tenant_id=$1 and l.legal_entity_id=$2 and d.contract_id=$3 and l.contract_line_id=$4 and d.state='Certified'
                         and ($5::uuid is null or d.id<>$5)
                       """,tenant.Value,entity,contract,l.ContractLineId,correctionOf))
                    await using(var r=await cmd.ExecuteReaderAsync(ct)) { await r.ReadAsync(ct); prevQty=r.GetDecimal(0); prevAmount=r.GetDecimal(1); }
                    await using(var opening=Command(c,t,"""
                       select coalesce(sum(r.quantity),0),coalesce(sum(r.amount),0) from business_construction.opening_row r
                       join business_construction.construction_document d on d.tenant_id=r.tenant_id and d.legal_entity_id=r.legal_entity_id and d.id=r.document_id and d.revision=r.revision
                       where r.tenant_id=$1 and r.legal_entity_id=$2 and d.contract_id=$3 and r.contract_line_id=$4 and d.state='Applied'
                         and r.kind in ('CertifiedQuantity','CertifiedValue')
                       """,tenant.Value,entity,contract,l.ContractLineId))
                    await using(var r=await opening.ExecuteReaderAsync(ct)) { await r.ReadAsync(ct); prevQty+=r.GetDecimal(0); prevAmount+=r.GetDecimal(1); }
                    decimal qty=0,amount;
                    if(line!.Basis is "UnitRate" or "TimeRate")
                    {
                        Require(l.AcceptedQuantity is not null && l.RequestedQuantity is not null && l.AcceptedQuantity<=l.RequestedQuantity,"accepted_quantity_invalid");
                        qty=l.Mode=="Cumulative" ? l.AcceptedQuantity!.Value-prevQty : l.AcceptedQuantity!.Value;
                        Require(qty>0 && prevQty+qty<=line.Quantity,"quantity_exceeds_scope");
                        amount=Amount(qty*line.Rate!.Value);
                    }
                    else if(line.Basis is "Fixed" or "Milestone")
                    {
                        Require(l.AcceptedAmount is not null && l.RequestedAmount is not null && l.AcceptedAmount<=l.RequestedAmount,"accepted_amount_invalid");
                        amount=l.Mode=="Cumulative" ? l.AcceptedAmount!.Value-prevAmount : l.AcceptedAmount!.Value;
                        Require(amount>0 && prevAmount+amount<=line.FixedAmount,"amount_exceeds_scope");
                    }
                    else
                    {
                        Require(l.EligibleFundingIds is {Count:>0 and <=500},"eligible_basis_required");
                        decimal eligible=0;
                        foreach(var fundingId in l.EligibleFundingIds!)
                        {
                            Require(usedFunding.Add(fundingId),"eligible_basis_duplicate");
                            var f=await GetAsync(c,t,tenant,entity,"funding",fundingId,ct);
                            Require(f?.State=="Recorded" && f.ProjectId==project && f.ContractId==contract,"eligible_basis_invalid");
                            var basis=ConstructionJson.Read<FundingDetails>(f!.Details);
                            Require(basis.Kind=="ManagedSpend" && basis.CurrencyCode==terms.CurrencyCode && !string.IsNullOrWhiteSpace(basis.Reference),"eligible_basis_invalid");
                            var claimed=await ScalarAsync(c,t,"""
                              select exists(select 1 from business_construction.certificate_basis b join business_construction.construction_document d
                                on d.tenant_id=b.tenant_id and d.legal_entity_id=b.legal_entity_id and d.id=b.document_id and d.revision=b.revision
                              where b.tenant_id=$1 and b.legal_entity_id=$2 and b.funding_id=$3 and d.state='Certified' and ($4::uuid is null or d.id<>$4))
                              """,ct,tenant.Value,entity,fundingId,correctionOf);
                            Require(claimed is not true,"eligible_basis_duplicate");
                            eligible=Amount(eligible+basis.Amount);
                        }
                        amount=Amount(eligible*line.FeePercent!.Value/100 + (line.Basis=="EligibleCostPlus"?eligible:0));
                        Require(l.AcceptedAmount is null || l.AcceptedAmount==amount,"accepted_amount_invalid");
                    }
                    result.Add(l with {PreviousQuantity=prevQty,CurrentQuantity=qty,GrossAmount=amount});
                }
                var adjustments=d.Adjustments??[];
                Require(adjustments.Count<=30,"adjustments_invalid");
                foreach(var a in adjustments) { Require(a.Kind is "Retention" or "RetentionRelease" or "AdvanceRecovery" or "Deduction" or "Addition","adjustments_invalid"); Number(a.Amount,true); }
                var gross=Amount(result.Sum(l=>l.GrossAmount));
                await ValidateAdjustmentsAsync(c,t,tenant,entity,project!.Value,contract.Value,terms.CurrencyCode,adjustments,gross,correctionOf,ct);
                var adjustment=adjustments.Sum(a=>a.Kind is "Addition" or "RetentionRelease"?a.Amount:-a.Amount);
                Require(gross+adjustment>=0,"net_amount_invalid");
                return ConstructionJson.Element(d with {Lines=result,Adjustments=adjustments,GrossAmount=gross,
                    AdjustmentTotal=adjustment,NetAmount=Amount(gross+adjustment),ContractRevision=con.Revision,
                    CertifiedOn=d.CertifiedOn,OwnerInvoiceId=null,Direction=terms.Direction});
            }
            case "funding":
            {
                var d=ConstructionJson.Read<FundingDetails>(input);
                Require(d.Kind is "Receipt" or "Advance" or "ManagedSpend" or "Observation","funding_kind_invalid");
                Number(d.Amount,true); var currency=Currency(d.CurrencyCode);
                Require(d.OccurredOn!=default,"date_required");
                if(d.Kind is "Receipt" or "Advance")
                {
                    Require(d.PaymentId is not null,"payment_required");
                    var payment=await payments.FindCompletedPaymentAsync(tenant,entity,d.PaymentId!.Value,ct);
                    Require(payment is not null && payment.CurrencyCode==currency && payment.Amount==d.Amount &&
                        payment.PaymentDate==d.OccurredOn && (d.Kind=="Receipt"?payment.Direction=="Incoming":payment.Direction=="Outgoing"),"payment_mismatch");
                    var duplicate=await ScalarAsync(c,t,"""
                       select exists(select 1 from business_construction.funding f join business_construction.construction_document d
                         on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id and d.id=f.document_id and d.revision=f.revision
                       where f.tenant_id=$1 and f.legal_entity_id=$2 and f.payment_id=$3 and d.state='Recorded' and ($4::uuid is null or d.id<>$4))
                       """,ct,tenant.Value,entity,d.PaymentId,correctionOf);
                    Require(duplicate is not true,"payment_already_attributed");
                }
                else Require(d.PaymentId is null && !string.IsNullOrWhiteSpace(d.Reference),"observation_evidence_required");
                if (d.ProjectCostFactId is { } sourceFactId)
                {
                    if (d.Kind != "ManagedSpend" || projectCosts is null || project is null)
                        throw new ConstructionException("construction.managed_spend_source_invalid");
                    var source = (await projectCosts.ListAsync(tenant, project.Value, null, null, ct))
                        .SingleOrDefault(fact => fact.FactId == sourceFactId);
                    if (source is null || source.SourceModule is not ("expenses" or "inventory")
                        || source.SourceType is not ("ExpenseFinalizedV1" or "StockIssuedV1" or "Reversal")
                        || (source.SourceType == "Reversal" && source.CorrectionOfFactId is null)
                        || (source.SourceType != "Reversal" && source.CorrectionOfFactId is not null)
                        || source.BaseAmount <= 0 || source.OriginalAmount != d.Amount || source.OriginalCurrency != currency
                        || source.BaseCurrency != currency)
                        throw new ConstructionException("construction.managed_spend_source_invalid");
                }
                return ConstructionJson.Element(d with {CurrencyCode=currency,Allocations=[],UnallocatedAmount=d.Amount});
            }
            case "opening-batches":
            {
                var d=ConstructionJson.Read<OpeningDetails>(input);
                var rows=Lines(d.Rows); var keys=new HashSet<string>(StringComparer.Ordinal);
                foreach(var r in rows)
                {
                    Require(keys.Add(Text(r.RowKey,120)) && r.Kind is "ContractLine" or "CertifiedQuantity" or "CertifiedValue" or "ManagedSpend" or "Receivable" or "Payable" or "AdvanceReference","opening_row_invalid");
                    Number(r.Quantity); Number(r.Amount);
                    if(r.CurrencyCode is not null) Currency(r.CurrencyCode);
                    if(r.Kind is "Receivable" or "Payable")
                        Require(r.Amount is >0 && r.CurrencyCode is not null && r.ContractLineId is not null && !string.IsNullOrWhiteSpace(r.Reference),"opening_row_invalid");
                    if(r.Kind=="AdvanceReference")
                        Require(r.Amount is >0 && r.CurrencyCode is not null && r.ContractLineId is null && !string.IsNullOrWhiteSpace(r.Reference),"opening_row_invalid");
                }
                return ConstructionJson.Element(d with {SourceName=Text(d.SourceName)});
            }
            default: throw new ConstructionException("construction.collection_not_found");
        }
    }
}
