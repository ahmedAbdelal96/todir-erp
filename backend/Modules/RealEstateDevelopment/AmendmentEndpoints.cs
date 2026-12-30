using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapAmendments(RouteGroupBuilder group)
    {
        const string path = "/contracts/{contractId:guid}/amendments";
        group.MapGet(path + "/{reviewId:guid}", async (Guid legalEntityId, Guid contractId, Guid reviewId, HttpContext http,
            AmendmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.ReconcileAsync(access.Tenant,legalEntityId,contractId,reviewId,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<AmendmentReconciliation>();
        group.MapGet(path + "/{reviewId:guid}/refund", async (Guid legalEntityId, Guid contractId, Guid reviewId, HttpContext http,
            AmendmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.RefundAsync(access.Tenant,legalEntityId,contractId,reviewId,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<RefundPosition>();
        group.MapPost(path + "/preview", async (Guid legalEntityId, Guid contractId, AmendmentTerms terms, HttpContext http,
            AmendmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.PreviewAsync(access.Tenant,legalEntityId,contractId,terms,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<AmendmentPreview>();

        group.MapPost(path, async (Guid legalEntityId, Guid contractId, RecordAmendment request, HttpContext http,
            AmendmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            if (!await HasPermissionAsync(access,subjects,authorizer,"realestate.authority.verify",legalEntityId,ct)) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.RecordAsync(access.Tenant,legalEntityId,contractId,access.ActorId,key,request,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<AmendmentRecord>();

        group.MapGet(path, async (Guid legalEntityId, Guid contractId, int? page, HttpContext http,
            AmendmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.HistoryAsync(access.Tenant,legalEntityId,contractId,page ?? 1,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<IReadOnlyList<AmendmentRecord>>();
    }
}
