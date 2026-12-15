using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shared.Contracts.Catalog;
using Shared.Contracts.Directory;
using Shared.Contracts.Payments;
using Shared.Contracts.Projects;
using Shared.Contracts.Purchasing;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed record ConstructionAccessResult(TenantId Tenant,Guid ActorId,Guid MembershipId,bool Allowed);
public static class ConstructionAccess
{
    public static async Task<ConstructionAccessResult?> AuthorizeAsync(HttpContext http,IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer,string permission,Guid entity,CancellationToken ct)
    {
        if(!Guid.TryParse(http.User.FindFirstValue("tenant_id"),out var tenantId) ||
           !Guid.TryParse(http.User.FindFirstValue("membership_id"),out var membership) ||
           !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier),out var actor)) return null;
        var tenant=new TenantId(tenantId);
        if(Guid.TryParse(http.User.FindFirstValue("legal_entity_id"),out var selected) && selected!=entity)
            return new(tenant,actor,membership,false);
        var lifecycle=http.RequestServices.GetRequiredService<IModuleLifecycleEnforcer>();
        var write=permission.EndsWith(".manage",StringComparison.Ordinal) || permission.EndsWith(".create",StringComparison.Ordinal);
        if(!(await lifecycle.EvaluateAccessAsync(tenant,"construction",entity,write,ct)).Allowed)
            return new(tenant,actor,membership,false);
        var subject=await subjects.LoadAsync(tenant,membership,ct);
        return new(tenant,actor,membership,subject is not null &&
            authorizer.Authorize(subject,permission,PermissionScope.ForLegalEntity(tenant,new LegalEntityId(entity))));
    }
}

public static partial class ConstructionWorkspaceEndpoints
{
    private static string? Permission(string kind) => kind switch {
        "estimates" or "contracts"=>"construction.commercial",
        "work-packages" or "activities"=>"construction.execution",
        "certificates"=>"construction.certificate","funding"=>"construction.funding",
        "opening-batches"=>"construction.opening",_=>null };
    private static readonly string[] Kinds=["estimates","contracts","work-packages","activities","certificates","funding","opening-batches"];
    private static readonly string[] CustomerHandoffPermissions=["projects.billing.manage","invoicing.customer_invoice.create"];
    private static readonly string[] SupplierHandoffPermissions=["purchasing.invoice.create_from_po","invoicing.supplier_invoice.create"];
    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"],out var id)?id:Guid.CreateVersion7();
    private static IResult Failure(ConstructionException e) => Results.Problem(
        statusCode:e.Code.EndsWith("not_found",StringComparison.Ordinal)?404:
            e.Code.EndsWith("conflict",StringComparison.Ordinal)?409:400,
        title:e.Code,extensions:new Dictionary<string,object?>{["code"]=e.Code});
    private static ConstructionDocumentDto Redact(ConstructionDocumentDto doc,bool financial)
    {
        if(financial) return doc;
        var node=JsonNode.Parse(doc.Details.GetRawText());
        var sensitive=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "materialRate","laborRate","equipmentRate","subcontractRate","overheadRate","sellingRate","fixedAmount",
            "marginPercent","markupPercent","estimatedCost","sellingAmount","rate","feePercent","amount","grossAmount",
            "adjustmentTotal","netAmount","requestedAmount","acceptedAmount","ownerInvoiceId","ownerHandoffs","invoicedAmount","unallocatedAmount","allocations","eligibleFundingIds"
        };
        void Scrub(JsonNode? n)
        {
            if(n is JsonObject obj)
                foreach(var p in obj.ToArray()) { if(sensitive.Contains(p.Key)) obj.Remove(p.Key); else Scrub(p.Value); }
            else if(n is JsonArray arr) foreach(var child in arr) Scrub(child);
        }
        Scrub(node);
        return doc with {Details=JsonSerializer.SerializeToElement(node,ConstructionJson.Options)};
    }
    private static async Task<bool> Allowed(HttpContext http,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,Guid entity,
        string permission,CancellationToken ct) =>
        (await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission,entity,ct))?.Allowed==true;

    public static WebApplication MapConstructionWorkspaces(this WebApplication app)
    {
        var root=app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        foreach(var kind in Kinds)
        {
            var permission=Permission(kind)!;
            root.MapGet("/"+kind,async(Guid legalEntityId,Guid? projectId,Guid? siteId,Guid? contractId,string? search,int? page,int? pageSize,
                HttpContext http,ConstructionStore store,IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
            {
                var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission+".read",legalEntityId,ct);
                if(access is null) return Results.Unauthorized();
                if(!access.Allowed) return Results.Forbid();
                if(projectId is {} p)
                {
                    if(await projects.FindAsync(access.Tenant,legalEntityId,p,access.ActorId,access.MembershipId,ct) is null) return Results.Forbid();
                }
                else if(!await Allowed(http,subjects,auth,legalEntityId,"projects.read",ct)) return Results.Forbid();
                var finance=await Allowed(http,subjects,auth,legalEntityId,"construction.finance.read",ct);
                if(kind is "funding" or "opening-batches" && !finance) return Results.Forbid();
                try
                {
                    var result=await store.ListAsync(access.Tenant,legalEntityId,kind,projectId,siteId,contractId,search,page??1,pageSize??50,ct);
                    return Results.Ok(result with {Items=result.Items.Select(d=>Redact(d,finance)).ToArray()});
                }
                catch(ConstructionException e) { return Failure(e); }
            }).RequireModuleRead("construction",permission+".read");
            root.MapGet("/"+kind+"/{id:guid}",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionStore store,
                IProjectStatementReader projects,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
            {
                var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission+".read",legalEntityId,ct);
                if(access is null) return Results.Unauthorized();
                if(!access.Allowed) return Results.Forbid();
                var finance=await Allowed(http,subjects,auth,legalEntityId,"construction.finance.read",ct);
                if(kind is "funding" or "opening-batches" && !finance) return Results.Forbid();
                var doc=await store.GetAsync(access.Tenant,legalEntityId,kind,id,ct);
                if(doc is null) return Results.NotFound();
                if(doc.ProjectId is {} p && await projects.FindAsync(access.Tenant,legalEntityId,p,access.ActorId,access.MembershipId,ct) is null) return Results.Forbid();
                return Results.Ok(Redact(doc,finance));
            }).RequireModuleRead("construction",permission+".read");
            root.MapPost("/"+kind,async(Guid legalEntityId,ConstructionDocumentRequest request,HttpContext http,ConstructionWorkspaceService service,
                IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
            {
                var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission+".manage",legalEntityId,ct);
                if(access is null) return Results.Unauthorized();
                if(!access.Allowed) return Results.Forbid();
                if(kind is "estimates" or "contracts" or "funding" or "opening-batches" &&
                    !await Allowed(http,subjects,auth,legalEntityId,"construction.finance.manage",ct)) return Results.Forbid();
                try
                {
                    var doc=await service.CreateAsync(access.Tenant,legalEntityId,access.ActorId,access.MembershipId,kind,request,http.Request.Headers["Idempotency-Key"].FirstOrDefault(),ct);
                    return Results.Created(http.Request.Path+"/"+doc.Id,Redact(doc,await Allowed(http,subjects,auth,legalEntityId,"construction.finance.read",ct)));
                }
                catch(ConstructionException e) { return Failure(e); }
            }).RequireModuleMutation("construction",permission+".manage");
            root.MapPost("/"+kind+"/{id:guid}/actions/{action}",async(Guid legalEntityId,Guid id,string action,ConstructionActionRequest request,
                HttpContext http,ConstructionWorkspaceService service,ConstructionStore store,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
            {
                var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,permission+".manage",legalEntityId,ct);
                if(access is null) return Results.Unauthorized();
                if(!access.Allowed) return Results.Forbid();
                if((kind is "estimates" or "contracts" or "funding" or "opening-batches" || action=="handoff") &&
                    !await Allowed(http,subjects,auth,legalEntityId,"construction.finance.manage",ct)) return Results.Forbid();
                if(action=="handoff")
                {
                    if(kind!="certificates") return Results.BadRequest();
                    var doc=await store.GetAsync(access.Tenant,legalEntityId,kind,id,ct);
                    if(doc is null) return Results.NotFound();
                    var direction=ConstructionJson.Read<CertificateDetails>(doc.Details).Direction;
                    var required=direction=="Customer" ? CustomerHandoffPermissions : SupplierHandoffPermissions;
                    foreach(var p in required) if(!await Allowed(http,subjects,auth,legalEntityId,p,ct)) return Results.Forbid();
                }
                if(action=="link-project")
                {
                    if(kind!="estimates" || request.Details is not {} linkDetails) return Results.BadRequest();
                    EstimateAwardRequest link;
                    try { link=ConstructionJson.Read<EstimateAwardRequest>(linkDetails); }
                    catch(ConstructionException e) { return Failure(e); }
                    if(!await Allowed(http,subjects,auth,legalEntityId,link.CreateProjectName is null?"projects.read":"projects.create",ct)) return Results.Forbid();
                }
                if(action=="quote" && (kind!="estimates" || !await Allowed(http,subjects,auth,legalEntityId,"sales.quotation.create",ct))) return Results.Forbid();
                try
                {
                    var doc=await service.ActAsync(access.Tenant,legalEntityId,access.ActorId,access.MembershipId,kind,id,action,request,
                        http.Request.Headers["Idempotency-Key"].FirstOrDefault(),Correlation(http),ct);
                    return Results.Ok(Redact(doc,await Allowed(http,subjects,auth,legalEntityId,"construction.finance.read",ct)));
                }
                catch(ConstructionException e) { return Failure(e); }
            }).RequireModuleMutation("construction",permission+".manage");
        }
        MapReferences(root);
        return app;
    }

    private static void MapReferences(RouteGroupBuilder root)
    {
        // The owner APIs below return only selection fields and always revalidate the current scope.
        root.MapGet("/references/projects",async(Guid legalEntityId,string? search,HttpContext http,IProjectStatementReader projects,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"projects.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed) return Results.Forbid();
            var rows=await projects.SearchAsync(access.Tenant,legalEntityId,access.ActorId,access.MembershipId,search,100,ct);
            return Results.Ok(rows.Select(p=>new ConstructionReference(p.Id,p.Number,p.Name)));
        }).RequireModuleRead("construction","construction.site.read");
        root.MapGet("/references/units",async(Guid legalEntityId,string? search,HttpContext http,ICatalogUnitReader units,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var access=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"catalog.product.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed) return Results.Forbid();
            var rows=await units.SearchActiveUnitsAsync(access.Tenant,search,1,100,ct);
            return Results.Ok(rows.Items.Select(x=>new ConstructionReference(x.UnitId,x.Code,x.NameAr)));
        });
        MapOtherReferences(root);
    }

    static partial void MapOtherReferences(RouteGroupBuilder root);
}
