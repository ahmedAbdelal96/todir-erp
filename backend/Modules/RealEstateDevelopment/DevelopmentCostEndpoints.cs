using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    private static void MapDevelopmentCosts(RouteGroupBuilder group)
    {
        group.MapGet("/costs/pools", async (Guid legalEntityId, Guid? developmentId, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPoolsAsync(access.Tenant, legalEntityId, developmentId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<IReadOnlyList<DevelopmentCostPoolDto>>();

        group.MapPost("/costs/pools", async (Guid legalEntityId, CreateCostPoolRequest request, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.CreatePoolAsync(access.Tenant, legalEntityId, access.ActorId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.cost.manage")
          .Produces<DevelopmentCostPoolDto>();

        group.MapGet("/costs/attributions", async (Guid legalEntityId, Guid? developmentId, Guid? poolId, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListAttributionsAsync(access.Tenant, legalEntityId, developmentId, poolId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<IReadOnlyList<CostSourceAttributionDto>>();

        group.MapPost("/costs/attributions", async (Guid legalEntityId, AttributeProjectCostRequest request, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.AttributeProjectCostAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.cost.manage")
          .Produces<CostSourceAttributionDto>();

        group.MapPost("/allocations/preview", async (Guid legalEntityId, PreviewCostAllocationRequest request, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.allocate", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.PreviewAllocationAsync(access.Tenant, legalEntityId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.allocate")
          .Produces<CostAllocationPreviewDto>();

        group.MapPost("/allocations/commit", async (Guid legalEntityId, CommitCostAllocationRequest request, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.allocate", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http);
            if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.CommitAllocationAsync(access.Tenant, legalEntityId, access.ActorId, key, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.cost.allocate")
          .Produces<CostAllocationRunDto>();

        group.MapGet("/allocations/runs", async (Guid legalEntityId, Guid? developmentId, Guid? poolId, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListAllocationRunsAsync(access.Tenant, legalEntityId, developmentId, poolId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<IReadOnlyList<CostAllocationRunDto>>();

        group.MapGet("/allocations/runs/{runId:guid}", async (Guid legalEntityId, Guid runId, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetAllocationRunAsync(access.Tenant, legalEntityId, runId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<CostAllocationRunDto>();

        group.MapGet("/assigned-rights", async (Guid legalEntityId, Guid? developmentId, Guid? contractId, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListAssignedRightsAsync(access.Tenant, legalEntityId, developmentId, contractId, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<IReadOnlyList<AssignedCollectionRightDto>>();

        group.MapPost("/assigned-rights", async (Guid legalEntityId, CreateAssignedCollectionRightRequest request, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.CreateAssignedRightAsync(access.Tenant, legalEntityId, access.ActorId, request, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.cost.manage")
          .Produces<AssignedCollectionRightDto>();

        group.MapPost("/assigned-rights/{rightId:guid}/release", async (Guid legalEntityId, Guid rightId, long expectedVersion, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ReleaseAssignedRightAsync(access.Tenant, legalEntityId, rightId, expectedVersion, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleMutation("real-estate-development", "realestate.cost.manage")
          .Produces<AssignedCollectionRightDto>();

        group.MapGet("/developments/{developmentId:guid}/cost-summary", async (Guid legalEntityId, Guid developmentId, string? currencyCode,
            HttpContext http, DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetDevelopmentCostSummaryAsync(access.Tenant, legalEntityId, developmentId, access.ActorId, access.MembershipId, currencyCode, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<DevelopmentCostSummaryDto>();

        group.MapGet("/developments/{developmentId:guid}/unit-profitability", async (Guid legalEntityId, Guid developmentId, string? currencyCode,
            HttpContext http, DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetUnitProfitabilityAsync(access.Tenant, legalEntityId, developmentId, currencyCode, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<IReadOnlyList<UnitCostProfitabilityDto>>();

        group.MapGet("/developments/{developmentId:guid}/cash-forecast", async (Guid legalEntityId, Guid developmentId,
            DateOnly asOfDate, DateOnly horizonEndDate, string? currencyCode, HttpContext http,
            DevelopmentCostService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.cost.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetCashForecastAsync(access.Tenant, legalEntityId, developmentId, access.ActorId, access.MembershipId, asOfDate, horizonEndDate, currencyCode, ct)); }
            catch (RealEstateDevelopmentException error) { return Error(error); }
        }).RequireModuleRead("real-estate-development", "realestate.cost.read")
          .Produces<DevelopmentCashForecastDto>();
    }
}
