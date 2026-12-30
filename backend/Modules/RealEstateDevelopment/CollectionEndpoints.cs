using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapCollections(RouteGroupBuilder group)
    {
        MapAmendments(group);
        group.MapGet("/contracts/{contractId:guid}/credit-reservations", async (Guid legalEntityId, Guid contractId,
            HttpContext http, CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct)) return Results.Forbid();
            try { return Results.Ok(await service.HoldsAsync(access.Tenant,legalEntityId,contractId,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<IReadOnlyList<Shared.Contracts.Payments.CreditHoldStatus>>();
        foreach (var action in new[] { "reserve","release" })
        {
            group.MapPost("/credit-reservations/" + action, async (Guid legalEntityId, Shared.Contracts.Payments.CreditHold request,
                HttpContext http, CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            {
                var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.manage",legalEntityId,ct);
                if (access is null) return Results.Unauthorized();
                if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,true,ct)) return Results.Forbid();
                var key = IdempotencyKey(http);
                if (key is null) return IdempotencyProblem();
                try { return Results.Ok(await service.ChangeHoldAsync(access.Tenant,legalEntityId,access.ActorId,key,request,action=="release",ct)); }
                catch (RealEstateDevelopmentException error) { return Error(error); }
            }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<Shared.Contracts.Payments.CreditHoldStatus>();
        }
        group.MapPost("/contracts/{contractId:guid}/schedule-events", async (Guid legalEntityId, Guid contractId, ScheduleEvent request,
            HttpContext http, CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.manage",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await HasPermissionAsync(access,subjects,authorizer,"realestate.authority.verify",legalEntityId,ct)) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.RecordEventAsync(access.Tenant,legalEntityId,contractId,access.ActorId,key,request,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development","realestate.contract.manage").Produces<ScheduleEvent>();

        group.MapGet("/collections", async (Guid legalEntityId, Guid? contractId, Guid? buyerId, DateOnly agingDate,
            Guid? propertyRightId, string? search, string? component, DateOnly? dueFrom, DateOnly? dueTo, string? maturity,
            int? page, int? pageSize, HttpContext http, CollectionService service, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.StatementAsync(access.Tenant,legalEntityId,contractId,buyerId,agingDate,page ?? 1,pageSize ?? 50,
                propertyRightId,search,component,dueFrom,dueTo,maturity,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<CollectionStatement>();

        group.MapGet("/collections/customers/{buyerId:guid}/sources", async (Guid legalEntityId, Guid buyerId,
            int? page, int? pageSize, HttpContext http, CollectionService service, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"realestate.contract.read",legalEntityId,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access,subjects,authorizer,legalEntityId,false,ct) ||
                !await HasPermissionAsync(access,subjects,authorizer,"subledger.statement.read",legalEntityId,ct)) return Results.Forbid();
            try { return Results.Ok(await service.SourcesAsync(access.Tenant,legalEntityId,buyerId,page ?? 1,pageSize ?? 50,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development","realestate.contract.read").Produces<CustomerCollectionSources>();

        group.MapPost("/issued-obligations", async (Guid legalEntityId, IssuedObligation request, HttpContext http,
            CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access, subjects, authorizer, legalEntityId, true, ct)) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.LinkAsync(access.Tenant,legalEntityId,access.ActorId,key,request,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.contract.manage").Produces<IssuedObligation>();

        group.MapPost("/receipt-applications", async (Guid legalEntityId, ApplyInstallmentReceipt request, HttpContext http,
            CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access, subjects, authorizer, legalEntityId, true, ct)) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.ApplyAsync(access.Tenant,legalEntityId,access.ActorId,access.MembershipId,Correlation(http),key,request,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.contract.manage").Produces<Shared.Contracts.Subledger.SubledgerApplicationResult>();

        group.MapGet("/contracts/{contractId:guid}/issued-obligations", async (Guid legalEntityId, Guid contractId, HttpContext http,
            CollectionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || !await FinancialAccessAsync(access, subjects, authorizer, legalEntityId, false, ct)) return Results.Forbid();
            try { return Results.Ok(await service.PositionsAsync(access.Tenant,legalEntityId,contractId,ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.contract.read").Produces<IReadOnlyList<CollectionPosition>>();
    }

    private static async Task<bool> FinancialAccessAsync(Access access, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, Guid entity, bool write, CancellationToken ct)
    {
        var subject = await subjects.LoadAsync(access.Tenant, access.MembershipId, ct);
        var scope = PermissionScope.ForLegalEntity(access.Tenant, new LegalEntityId(entity));
        return subject is not null && authorizer.Authorize(subject,"subledger.read",scope)
            && authorizer.Authorize(subject,"payments.read",scope)
            && authorizer.Authorize(subject,"invoicing.customer_invoice.read",scope)
            && (!write || authorizer.Authorize(subject,"subledger.application.create",scope));
    }
}
