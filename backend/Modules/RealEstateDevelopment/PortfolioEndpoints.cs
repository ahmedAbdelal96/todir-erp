using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapPortfolio(RouteGroupBuilder group)
    {
        foreach(var operation in new[]{"create","validate","commit","retry","reconcile","read"})
        {
            var read=operation=="read";
            var route=operation=="create"?"/opening-batches":"/opening-batches/{batchId:guid}"+(read?"":"/"+operation);
            var permission=read?"realestate.contract.read":"realestate.contract.manage";
            var endpoint=group.MapMethods(route,[read?"GET":"POST"],async(HttpContext http,Guid legalEntityId,
                OpeningService service,IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
            {
                var access=await AuthorizeAsync(http,subjects,authorizer,permission,legalEntityId,ct);
                if(access is null) return Results.Unauthorized();
                if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
                var create=operation=="create";
                var subject=await subjects.LoadAsync(access.Tenant,access.MembershipId,ct);
                if(subject is null || !authorizer.Authorize(subject,"subledger.opening.manage",
                    PermissionScope.ForLegalEntity(access.Tenant,new Shared.Primitives.Identifiers.LegalEntityId(legalEntityId))))
                    return Results.Forbid();
                var key=create?IdempotencyKey(http):null;
                if(create && key is null) return IdempotencyProblem();
                var input=create?await http.Request.ReadFromJsonAsync<OpeningManifest>(ct):null;
                if(create && input==null) return Results.BadRequest();
                var id=create?Guid.CreateVersion7():Guid.Parse((string)http.Request.RouteValues["batchId"]!);
                try{return Results.Ok(await service.ProcessAsync(access.Tenant,legalEntityId,access.ActorId,
                    access.MembershipId,id,key,input,operation is "commit" or "retry",ct));}
                catch(RealEstateDevelopmentException error){return Error(error);}
            }).Produces<OpeningResult>();
            if(operation=="create") endpoint.Accepts<OpeningManifest>("application/json");
            if(read) endpoint.RequireModuleRead("real-estate-development",permission);
            else endpoint.RequireModuleMutation("real-estate-development",permission);
        }
        foreach(var route in new[]{"/portfolio/collections","/portfolio","/portfolio/export"})
        {
        group.MapGet(route,async(Guid legalEntityId,DateOnly asOfDate,string currencyCode,Guid? developmentId,
            HttpContext http,PortfolioService service,IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            try
            {
                http.Response.Headers.CacheControl="private, no-store";
                var snapshot=await service.ReadAsync(access.Tenant,legalEntityId,asOfDate,currencyCode,developmentId,ct,
                    route!="/portfolio/collections");
                if(route=="/portfolio/export")
                    http.Response.Headers.ContentDisposition="attachment; filename=portfolio.json";
                return Results.Ok(snapshot);
            }
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleRead("real-estate-development","realestate.contract.read")
          .Produces<PortfolioCollectionSnapshot>();
        }
    }
}
