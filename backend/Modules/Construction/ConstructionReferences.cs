using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shared.Contracts.Catalog;
using Shared.Contracts.Directory;
using Shared.Contracts.Payments;
using Shared.Contracts.Projects;
using Shared.Contracts.Purchasing;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public static partial class ConstructionWorkspaceEndpoints
{
    private static async Task<ConstructionAccessResult?> ReferenceAccessAsync(HttpContext http,IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer auth,Guid entity,CancellationToken ct)
    {
        foreach(var permission in new[]{"construction.site.read","construction.site.create","construction.commercial.read",
                    "construction.commercial.manage","construction.execution.read","construction.execution.manage",
                    "construction.certificate.read","construction.certificate.manage","construction.opening.read","construction.funding.read"})
        {
            var result=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission,entity,ct);
            if(result?.Allowed==true) return result;
        }
        return null;
    }
    static partial void MapOtherReferences(RouteGroupBuilder root)
    {
        root.MapGet("/references/parties",async(Guid legalEntityId,string? role,string? search,HttpContext http,IDirectoryPartySearchReader directory,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || !(await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"directory.party.read",legalEntityId,ct))!.Allowed) return Results.Forbid();
            if(role is not (null or "Customer" or "Supplier")) return Results.BadRequest();
            var result=await directory.SearchActivePartiesAsync(a.Tenant,legalEntityId,role,search,1,100,ct);
            return Results.Ok(result.Items.Select(p=>new ConstructionReference(p.PartyId,"",p.DisplayName)));
        });
        foreach(var kind in new[]{"contracts","contract-lines","work-packages"})
        {
            root.MapGet("/references/"+kind,async(Guid legalEntityId,Guid? projectId,Guid? siteId,Guid? contractId,string? search,
                HttpContext http,ConstructionStore store,IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
            {
                var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
                if(a is null) return Results.Forbid();
                if(projectId is {} p)
                {
                    if(await projects.FindAsync(a.Tenant,legalEntityId,p,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
                }
                else if(!(await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"projects.read",legalEntityId,ct))!.Allowed) return Results.Forbid();
                if(kind=="contract-lines" && contractId is null) return Results.BadRequest();
                return await store.InScopeAsync(a.Tenant,legalEntityId,false,async(c,t)=>
                {
                    var sql=kind=="contract-lines" ? """
                       select l.line_id,l.position::text,l.description from business_construction.contract_line l
                       join business_construction.construction_document d on d.tenant_id=l.tenant_id and d.legal_entity_id=l.legal_entity_id and d.id=l.document_id and d.revision=l.revision
                       where l.tenant_id=$1 and l.legal_entity_id=$2 and d.id=$3 and d.state='Active'
                         and ($5::uuid is null or d.project_id=$5)
                         and ($4::text is null or position(lower($4) in lower(l.description))>0) order by l.position limit 500
                       """ : """
                       select id,number,name from business_construction.construction_document
                       where tenant_id=$1 and legal_entity_id=$2 and kind=$3 and state='Active'
                         and ($4::uuid is null or project_id=$4) and ($5::uuid is null or site_id=$5)
                         and ($6::text is null or position(lower($6) in lower(name || ' ' || number))>0)
                       order by number limit 100
                       """;
                    await using var cmd=kind=="contract-lines" ? Command(c,t,sql,a.Tenant.Value,legalEntityId,contractId,search,projectId) :
                        Command(c,t,sql,a.Tenant.Value,legalEntityId,kind,projectId,siteId,search);
                    var result=new List<ConstructionReference>();
                    await using var r=await cmd.ExecuteReaderAsync(ct);
                    while(await r.ReadAsync(ct)) result.Add(new(r.GetGuid(0),r.GetString(1),r.GetString(2)));
                    return Results.Ok(result);
                },ct);
            });
        }
        root.MapGet("/references/purchase-orders",async(Guid legalEntityId,Guid projectId,string? search,HttpContext http,
            IPurchasingReadCapabilities purchasing,IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"purchasing.po.read",legalEntityId,ct))?.Allowed!=true ||
               await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var page=await purchasing.SearchApprovedProjectOrdersAsync(a.Tenant,legalEntityId,projectId,search,1,100,ct);
            return Results.Ok(page.Items.Select(x=>new ConstructionReference(x.PurchaseOrderId,x.OrderDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),x.Description)));
        });
        root.MapGet("/references/project-cost-facts",async(Guid legalEntityId,Guid projectId,string? search,HttpContext http,
            IProjectCostFactReader projectCosts,IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.finance.read",legalEntityId,ct))?.Allowed!=true
                || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"projects.cost.read",legalEntityId,ct))?.Allowed!=true
                || await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var term=search?.Trim();
            var facts=await projectCosts.ListAsync(a.Tenant,projectId,cancellationToken:ct);
            var result=facts.Where(fact=>fact.State=="Finalized" && (fact.SourceModule is "expenses" or "inventory")
                    && (fact.SourceType is "ExpenseFinalizedV1" or "StockIssuedV1" or "Reversal")
                    && fact.BaseAmount>0 && (fact.SourceType!="Reversal" || fact.CorrectionOfFactId is not null))
                .Select(fact=>new ConstructionReference(fact.FactId,fact.BaseCurrency,
                    $"{fact.SourceModule} · {fact.SourceType} · {fact.OriginalAmount:0.####} {fact.OriginalCurrency} · {fact.FactDate:yyyy-MM-dd}"))
                .Where(item=>string.IsNullOrWhiteSpace(term) || item.Name.Contains(term,StringComparison.OrdinalIgnoreCase))
                .Take(100).ToArray();
            return Results.Ok(result);
        });
        root.MapGet("/references/project-owner-sources",async(Guid legalEntityId,Guid projectId,string sourceModule,string? search,HttpContext http,
            IProjectCostFactReader projectCosts,IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.finance.read",legalEntityId,ct))?.Allowed!=true
                || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"projects.cost.read",legalEntityId,ct))?.Allowed!=true
                || await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var ownerPermission=sourceModule switch
            {
                "expenses" => "expenses.read",
                "inventory" => "inventory.history.read",
                _ => null
            };
            if(ownerPermission is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,ownerPermission,legalEntityId,ct))?.Allowed!=true)
                return Results.Forbid();
            var facts=await projectCosts.ListAsync(a.Tenant,projectId,cancellationToken:ct);
            var result=facts.Where(fact=>fact.State=="Finalized" && fact.SourceModule==sourceModule
                    && fact.BaseAmount>0 && Guid.TryParse(fact.SourceId,out _))
                .GroupBy(fact=>fact.SourceId,StringComparer.OrdinalIgnoreCase).Select(group=>group.OrderByDescending(fact=>fact.FactDate).First())
                .Select(fact=>new ConstructionReference(Guid.Parse(fact.SourceId),fact.SourceType,
                    $"{fact.CostCategory} · {fact.BaseAmount:0.####} {fact.BaseCurrency} · {fact.FactDate:yyyy-MM-dd}"))
                .Where(item=>string.IsNullOrWhiteSpace(search) || item.Name.Contains(search.Trim(),StringComparison.OrdinalIgnoreCase))
                .Take(100).ToArray();
            return Results.Ok(result);
        });
        root.MapGet("/references/project-inventory-receipts",async(Guid legalEntityId,Guid projectId,Guid productVariantId,Guid supplierPartyId,HttpContext http,
            Shared.Contracts.Inventory.IInventoryCapabilities inventory,IConstructionPurchaseWorkflowCapability purchasing,IProjectStatementReader projects,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"inventory.history.read",legalEntityId,ct))?.Allowed!=true
                || await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var page=await inventory.ListProjectOperationsAsync(a.Tenant.Value,legalEntityId,projectId,1,100,ct);
            var result=new List<ConstructionInventoryReceiptOption>();
            foreach(var operation in page.Items.Where(item=>item.ProjectId==projectId && item.ProductVariantId==productVariantId
                && item.Status=="Confirmed" && !item.IsReversal && item.OperationType=="Receipt"
                && item.SourceModule=="purchasing" && item.SourceDocumentId is not null
                && item.EnteredUomId is not null && item.BaseQuantity>0))
            {
                var sourceOrder=await purchasing.GetPurchaseOrderAsync(a.Tenant,legalEntityId,operation.SourceDocumentId!.Value,ct);
                if(sourceOrder is null || sourceOrder.LegalEntityId!=legalEntityId || sourceOrder.ProjectId!=projectId
                    || sourceOrder.SupplierPartyId!=supplierPartyId) continue;
                var factor=operation.ConversionFactorSnapshot??1m;
                if(factor<=0) continue;
                var quantity=operation.BaseQuantity/factor;
                var unitCost=operation.ValuationAmount==0?0:operation.ValuationAmount/operation.BaseQuantity*factor;
                result.Add(new(operation.OperationId,productVariantId,operation.WarehouseId??Guid.Empty,operation.LocationId,
                    operation.EnteredUomId!.Value,quantity,unitCost,operation.CurrencyCode??string.Empty,
                    operation.OperationalDate??DateOnly.MinValue,
                    $"{operation.OperationalDate:yyyy-MM-dd} · {quantity:0.########} · {operation.CurrencyCode??string.Empty}"));
            }
            return Results.Ok(result);
        });
        root.MapGet("/references/supplier-invoices",async(Guid legalEntityId,Guid projectId,string? search,HttpContext http,
            IPurchasingReadCapabilities purchasing,IProjectStatementReader projects,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"invoicing.supplier_invoice.read",legalEntityId,ct))?.Allowed!=true ||
               await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var invoices=await purchasing.ListLinkedProjectInvoicesAsync(a.Tenant,legalEntityId,projectId,ct);
            var term=search?.Trim();
            var result=invoices.Select(x=>new ConstructionReference(x.InvoiceId,x.CurrencyCode,
                    $"Supplier invoice {x.InvoiceSequence} · {x.PurchaseDescription} · {x.OrderDate:yyyy-MM-dd}"))
                .Where(x=>string.IsNullOrWhiteSpace(term) || x.Name.Contains(term,StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return Results.Ok(result);
        });
        root.MapGet("/references/purchase-order-lines",async(Guid legalEntityId,Guid purchaseOrderId,HttpContext http,IPurchasingReadCapabilities purchasing,
            IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"purchasing.po.read",legalEntityId,ct))?.Allowed!=true) return Results.Forbid();
            var order=await purchasing.FindApprovedOrderAsync(a.Tenant,legalEntityId,purchaseOrderId,ct);
            if(order is null) return Results.NotFound();
            if(order.ProjectId is not {} projectId || await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            return Results.Ok(order.Lines.Where(x=>x.IsService).Select(x=>new ConstructionReference(x.LineId,x.UnitCode??"",x.Description)));
        });
        root.MapGet("/references/payments",async(Guid legalEntityId,Guid? partyId,string? search,HttpContext http,ICompletedPaymentSourceReader payments,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"payments.read",legalEntityId,ct))?.Allowed!=true ||
               (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.finance.read",legalEntityId,ct))?.Allowed!=true) return Results.Forbid();
            var page=await payments.SearchCompletedReceiptsAsync(a.Tenant,legalEntityId,partyId,search,1,100,ct);
            return Results.Ok(page.Items.Select(x=>new ConstructionReference(x.PaymentId,x.PaymentNumber,x.CurrencyCode)));
        });
        root.MapGet("/references/inventory-operations",async(Guid legalEntityId,Guid projectId,Guid productVariantId,HttpContext http,
            Shared.Contracts.Inventory.IInventoryCapabilities inventory,Shared.Contracts.Catalog.ICatalogCapabilities catalog,
            IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ReferenceAccessAsync(http,subjects,auth,legalEntityId,ct);
            if(a is null || (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"inventory.history.read",legalEntityId,ct))?.Allowed!=true ||
               await projects.FindAsync(a.Tenant,legalEntityId,projectId,a.ActorId,a.MembershipId,ct) is null) return Results.Forbid();
            var product=await catalog.FindVariantAsync(a.Tenant,productVariantId,legalEntityId,ct);
            if(product is null || product.Status!="Active" || product.Nature=="Service") return Results.BadRequest();
            var movements=await inventory.GetMovementHistoryAsync(a.Tenant.Value,new(productVariantId,legalEntityId,PageSize:100),ct);
            var seen=new HashSet<Guid>();
            var result=new List<ConstructionReference>();
            foreach(var movement in movements.Where(x=>seen.Add(x.OperationId)))
            {
                var operation=await inventory.GetOperationSnapshotAsync(a.Tenant.Value,legalEntityId,movement.OperationId,ct);
                if(operation is null || operation.Status!="Confirmed" || operation.IsReversal) continue;
                var label=$"{movement.EffectiveAt:yyyy-MM-dd} · {movement.MovementType} · {movement.SignedBaseQuantity:0.########} {product.DisplayName}";
                result.Add(new(movement.OperationId,movement.MovementType,label));
            }
            return Results.Ok(result);
        });
    }
}
