using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapHandover(RouteGroupBuilder group)
    {
        group.MapGet("/contracts/{contractId:guid}/handover",async(Guid legalEntityId,Guid contractId,HttpContext http,
            HandoverService service,IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            try
            {
                var position=await service.ReadAsync(access.Tenant,legalEntityId,contractId,ct);
                if(!await HasPermissionAsync(access,subjects,authorizer,"support.case.read",legalEntityId,ct))
                    position=position with { Events=position.Events.Where(e=>e.SupportCaseId is null).ToArray() };
                return Results.Ok(position);
            }
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<HandoverPosition>();
        group.MapPost("/contracts/{contractId:guid}/handover/events",async(Guid legalEntityId,Guid contractId,
            RecordHandoverEvent request,HttpContext http,HandoverService service,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.manage",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            if(request.EventKind=="DefectReported" && !await HasPermissionAsync(access,subjects,authorizer,"support.case.read",legalEntityId,ct))
                return Results.Forbid();
            var key=IdempotencyKey(http);
            if(key is null) return IdempotencyProblem();
            try{return Results.Ok(await service.RecordAsync(access.Tenant,legalEntityId,contractId,access.ActorId,key,request,ct));}
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<HandoverEvent>();
    }
}
