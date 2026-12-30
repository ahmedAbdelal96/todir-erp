using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;
using Shared.Contracts.Platform;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapHandover(RouteGroupBuilder group)
    {
        const string prefix="/contracts/{contractId:guid}/handover";
        group.MapPost(prefix+"/upload-intents",async(Guid legalEntityId,Guid contractId,HandoverUpload request,HttpContext http,
            RealEstateDevelopmentService contracts,IPlatformFileUploadCapability uploads,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.manage",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            try
            {
                var sale=await contracts.GetSaleContractAsync(access.Tenant,legalEntityId,contractId,ct);
                var intent=await uploads.CreateUploadIntentAsync(access.Tenant,access.ActorId,access.MembershipId,
                    HandoverService.OwnerModule,HandoverService.OwnerType(sale.Revision),contractId,
                    request.FileName,request.ContentType,request.SizeBytes,"confidential",ct);
                return intent==null?Results.StatusCode(503):Results.Ok(intent);
            }
            catch(Core.Services.PlatformFileContentRejectedException error){return Results.BadRequest(new{code=error.ReasonCode});}
            catch(PlatformFileStorageUnavailableException){return Results.StatusCode(503);}
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<SignedPlatformFileUpload>();
        group.MapPost(prefix+"/uploads/{fileRef:guid}/complete",async(Guid legalEntityId,Guid contractId,Guid fileRef,HttpContext http,
            RealEstateDevelopmentService contracts,IPlatformFileUploadCapability uploads,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.manage",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            try
            {
                var sale=await contracts.GetSaleContractAsync(access.Tenant,legalEntityId,contractId,ct);
                var result=await uploads.CompleteUploadAsync(access.Tenant,access.ActorId,access.MembershipId,
                    HandoverService.OwnerModule,HandoverService.OwnerType(sale.Revision),contractId,fileRef,ct);
                return result==null?Results.NotFound():Results.Ok(result);
            }
            catch(Core.Services.PlatformFileContentRejectedException error){return Results.BadRequest(new{code=error.ReasonCode});}
            catch(PlatformFileStorageUnavailableException){return Results.StatusCode(503);}
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<PlatformFileUploadCompletion>();
        group.MapGet(prefix+"/events/{eventId:guid}/download",async(Guid legalEntityId,Guid contractId,Guid eventId,HttpContext http,
            HandoverService service,IAuthorizationSubjectStore subjects,IPermissionAuthorizer authorizer,CancellationToken ct)=>
        {
            var access=await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if(access is null) return Results.Unauthorized();
            if(!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            http.Response.Headers.CacheControl="no-store";
            try{return Results.Ok(await service.DownloadAsync(access.Tenant,legalEntityId,contractId,eventId,ct));}
            catch(PlatformFileStorageUnavailableException){return Results.StatusCode(503);}
            catch(RealEstateDevelopmentException error){return Error(error);}
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<SignedPlatformFileDownload>();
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
