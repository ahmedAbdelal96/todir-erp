using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapCommissions(RouteGroupBuilder group)
    {
        group.MapGet("/commissions/agreements", async (Guid legalEntityId, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListAgreementsAsync(access.Tenant, legalEntityId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.commission.read")
          .Produces<IReadOnlyList<CommissionAgreementDto>>();

        group.MapGet("/commissions/agreements/{agreementId:guid}", async (Guid legalEntityId, Guid agreementId, HttpContext http,
            CommissionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetAgreementAsync(access.Tenant, legalEntityId, agreementId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.commission.read")
          .Produces<CommissionAgreementDto>();

        group.MapPost("/commissions/agreements", async (Guid legalEntityId, CreateCommissionAgreementRequest request, HttpContext http,
            CommissionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.CreateAgreementAsync(access.Tenant, legalEntityId, access.ActorId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionAgreementDto>();

        group.MapPost("/commissions/agreements/{agreementId:guid}/versions", async (Guid legalEntityId, Guid agreementId,
            CreateCommissionAgreementVersionRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.AddAgreementVersionAsync(access.Tenant, legalEntityId, agreementId, access.ActorId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionAgreementDto>();

        group.MapGet("/contracts/{contractId:guid}/attributions", async (Guid legalEntityId, Guid contractId, HttpContext http,
            CommissionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListContractAttributionsAsync(access.Tenant, legalEntityId, contractId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.commission.read")
          .Produces<IReadOnlyList<ContractAttributionDto>>();

        group.MapPost("/contracts/{contractId:guid}/attributions", async (Guid legalEntityId, Guid contractId,
            RecordContractAttributionRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.RecordContractAttributionAsync(access.Tenant, legalEntityId, contractId, access.ActorId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<ContractAttributionDto>();

        group.MapGet("/commissions/entitlements", async (Guid legalEntityId, Guid? contractId, HttpContext http,
            CommissionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListEntitlementsAsync(access.Tenant, legalEntityId, contractId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.commission.read")
          .Produces<IReadOnlyList<CommissionEntitlementDto>>();

        group.MapGet("/commissions/entitlements/{entitlementId:guid}", async (Guid legalEntityId, Guid entitlementId, HttpContext http,
            CommissionService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetEntitlementAsync(access.Tenant, legalEntityId, entitlementId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.commission.read")
          .Produces<CommissionEntitlementDto>();

        group.MapPost("/contracts/{contractId:guid}/commissions/calculate", async (Guid legalEntityId, Guid contractId,
            CalculateCommissionRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.CalculateForContractAsync(access.Tenant, legalEntityId, contractId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<IReadOnlyList<CommissionEntitlementDto>>();

        group.MapPost("/commissions/entitlements/{entitlementId:guid}/progress", async (Guid legalEntityId, Guid entitlementId,
            ProgressCommissionRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.ProgressEntitlementAsync(access.Tenant, legalEntityId, entitlementId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionEntitlementDto>();

        group.MapPost("/commissions/entitlements/{entitlementId:guid}/request-settlement", async (Guid legalEntityId, Guid entitlementId,
            RequestCommissionSettlementRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.RequestSettlementAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, entitlementId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionEntitlementDto>();

        group.MapPost("/commissions/entitlements/{entitlementId:guid}/confirm-payment", async (Guid legalEntityId, Guid entitlementId,
            ConfirmCommissionPaymentRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.ConfirmPaymentAsync(access.Tenant, legalEntityId, entitlementId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionEntitlementDto>();

        group.MapPost("/commissions/entitlements/{entitlementId:guid}/clawback", async (Guid legalEntityId, Guid entitlementId,
            RecordCommissionClawbackRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.RecordClawbackAsync(access.Tenant, legalEntityId, entitlementId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionEntitlementDto>();

        group.MapPost("/commissions/entitlements/{entitlementId:guid}/recover", async (Guid legalEntityId, Guid entitlementId,
            RecordCommissionRecoveryRequest request, HttpContext http, CommissionService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.commission.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.RecordRecoveryAsync(access.Tenant, legalEntityId, entitlementId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.commission.manage")
          .Produces<CommissionEntitlementDto>();
    }
}
