using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Entities;
using Modules.Manufacturing.Repositories;
using Modules.Manufacturing.Services;
using Shared.Contracts.Manufacturing;
using Shared.Primitives.Identifiers;

namespace Modules.Manufacturing;

public static class ManufacturingModuleExtensions
{
    public static IServiceCollection AddManufacturingModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, ManufacturingModuleManifestProvider>();
        services.AddSingleton<ManufacturingRepository>();
        services.AddSingleton<ManufacturingExecutionService>();
        services.AddSingleton<Shared.Contracts.Quality.IManufacturingQualityDispositionCapabilities, ManufacturingQualityDispositionOwner>();
        services.AddSingleton<IManufacturingCostReader>(provider => provider.GetRequiredService<ManufacturingRepository>());
        services.AddSingleton<ManufacturingPlanningOwnerSource>();
        services.AddSingleton<Shared.Contracts.Planning.IPlanningOwnerReconciliationSource>(provider => provider.GetRequiredService<ManufacturingPlanningOwnerSource>());
        return services;
    }

    public static WebApplication MapManufacturingModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/manufacturing").WithTags("Manufacturing").RequireAuthorization().RequireRateLimiting("api");

        group.MapPost("/plants", async (CreatePlantRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.plant.manage", request.LegalEntityId, ct), () => repository.CreatePlantAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/plants", async (Guid legalEntityId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", legalEntityId, ct), () => repository.ListPlantsAsync(Tenant(http), legalEntityId, ct)));
        group.MapPut("/product-profiles", async (CreateManufacturingProfileRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.profile.manage", request.LegalEntityId, ct), () => repository.SaveProfileAsync(Tenant(http), Actor(http), request, ct)));
        group.MapGet("/product-profiles", async (Guid legalEntityId, Guid? productVariantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", legalEntityId, ct), () => repository.ListProfilesAsync(Tenant(http), legalEntityId, productVariantId, ct)));
        group.MapPost("/boms", async (CreateBomRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateBomAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/boms", async (Guid? productVariantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListBomsAsync(Tenant(http), productVariantId, ct)));
        group.MapPost("/boms/{bomId:guid}/versions", async (Guid bomId, CreateBomVersionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateBomVersionAsync(Tenant(http), Actor(http), bomId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/boms/{bomId:guid}/versions", async (Guid bomId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListBomVersionsAsync(Tenant(http), bomId, ct)));
        group.MapGet("/bom-versions/{versionId:guid}", async (Guid versionId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.read", null, ct), async () => await repository.GetBomVersionAsync(Tenant(http), versionId, ct) ?? throw new ManufacturingException("manufacturing.bom_version_not_found")));
        foreach (var action in new[] { "approve", "activate", "supersede" }) group.MapPost("/bom-versions/{versionId:guid}/" + action, async (Guid versionId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.approve", null, ct), () => repository.ChangeBomVersionStateAsync(Tenant(http), Actor(http), versionId, action, ct)));
        group.MapPost("/definitions", async (CreateProductionDefinitionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", request.LegalEntityId, ct), () => repository.CreateDefinitionAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/definitions", async (Guid legalEntityId, Guid? plantId, Guid? productVariantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", legalEntityId, ct), () => repository.ListDefinitionsAsync(Tenant(http), legalEntityId, plantId, productVariantId, ct)));
        group.MapPost("/definitions/resolve", async (ResolveDefinitionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.read", request.LegalEntityId, ct), async () => await repository.ResolveDefinitionAsync(Tenant(http), request, ct) ?? throw new ManufacturingException("manufacturing.definition_missing")));
        group.MapPost("/formulas", async (CreateFormulaRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateFormulaAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/formulas", async (Guid? productVariantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListFormulasAsync(Tenant(http), productVariantId, ct)));
        group.MapPost("/formulas/{formulaId:guid}/versions", async (Guid formulaId, CreateFormulaVersionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateFormulaVersionAsync(Tenant(http), Actor(http), formulaId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/formulas/{formulaId:guid}/versions", async (Guid formulaId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListFormulaVersionsAsync(Tenant(http), formulaId, ct)));
        group.MapPost("/routings", async (CreateRoutingRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateRoutingAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/routings", async (Guid? productVariantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListRoutingsAsync(Tenant(http), productVariantId, ct)));
        group.MapPost("/routings/{routingId:guid}/versions", async (Guid routingId, CreateRoutingVersionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.definition.manage", null, ct), () => repository.CreateRoutingVersionAsync(Tenant(http), Actor(http), routingId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/routings/{routingId:guid}/versions", async (Guid routingId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListRoutingVersionsAsync(Tenant(http), routingId, ct)));
        group.MapPost("/substitution-groups", async (CreateSubstitutionGroupRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.substitution.manage", null, ct), () => repository.CreateSubstitutionGroupAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/substitution-groups", async (HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListSubstitutionGroupsAsync(Tenant(http), ct)));
        group.MapPost("/substitution-groups/{groupId:guid}/members", async (Guid groupId, AddSubstituteRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.substitution.manage", null, ct), () => repository.AddSubstituteAsync(Tenant(http), Actor(http), groupId, request, ct), StatusCodes.Status201Created));
        group.MapPost("/work-centers", async (CreateWorkCenterRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlantAsync(http, repository, subjects, authorizer, "manufacturing.capacity.manage", request.PlantId, ct), () => repository.CreateWorkCenterAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/work-centers", async (Guid? plantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, plantId is { } p ? await AccessForPlantAsync(http, repository, subjects, authorizer, "manufacturing.read", p, ct) : await AccessAsync(http, subjects, authorizer, "manufacturing.read", null, ct), () => repository.ListWorkCentersAsync(Tenant(http), plantId, ct)));
        group.MapPost("/work-centers/{workCenterId:guid}/calendar", async (Guid workCenterId, CreateWorkCenterCalendarRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForWorkCenterAsync(http, repository, subjects, authorizer, "manufacturing.capacity.manage", workCenterId, ct), async () => { await repository.CreateWorkCenterCalendarAsync(Tenant(http), Actor(http), workCenterId, request, ct); return new { workCenterId, added = true }; }, StatusCodes.Status201Created));
        group.MapGet("/plants/{plantId:guid}/capacity", async (Guid plantId, DateOnly from, DateOnly to, Guid? workCenterId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlantAsync(http, repository, subjects, authorizer, "manufacturing.capacity.manage", plantId, ct), () => repository.GetCapacityAsync(Tenant(http), plantId, from, to, workCenterId, ct)));
        group.MapGet("/planning-runs", async (Guid legalEntityId, int? limit, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.mrp.read", legalEntityId, ct), () => repository.ListPlanningRunsAsync(Tenant(http), legalEntityId, limit ?? 100, ct)));

        group.MapGet("/legal-entities/{legalEntityId:guid}/production-orders", async (Guid legalEntityId, string? state, Guid? productVariantId, Guid? plantId, string? search, int? limit, int? offset, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.production.read", legalEntityId, ct), () => repository.ListProductionOrdersAsync(Tenant(http), legalEntityId, state, productVariantId, plantId, search, limit ?? 50, offset ?? 0, ct)));
        group.MapGet("/production-orders", async (Guid legalEntityId, string? state, Guid? productVariantId, Guid? plantId, string? search, int? limit, int? offset, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.production.read", legalEntityId, ct), () => repository.ListProductionOrdersAsync(Tenant(http), legalEntityId, state, productVariantId, plantId, search, limit ?? 50, offset ?? 0, ct)));
        group.MapGet("/production-orders/count", async (Guid legalEntityId, string? state, Guid? productVariantId, Guid? plantId, string? search, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.production.read", legalEntityId, ct), () => repository.CountProductionOrdersAsync(Tenant(http), legalEntityId, state, productVariantId, plantId, search, ct)));
        group.MapPost("/production-orders", async (CreateProductionOrderRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.production.manage", request.LegalEntityId, ct), () => repository.CreateProductionOrderAsync(Tenant(http), Actor(http), request, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapGet("/production-orders/{orderId:guid}", async (Guid orderId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.read", orderId, ct), async () => await repository.GetProductionOrderAsync(Tenant(http), orderId, ct) ?? throw new ManufacturingException("manufacturing.production_order_not_found")));
        foreach (var action in new[] { "release", "start", "hold", "resume", "complete", "close", "cancel" }) group.MapPost("/production-orders/{orderId:guid}/" + action, async (Guid orderId, ProductionActionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.manage", orderId, ct), () => repository.TransitionProductionOrderAsync(Tenant(http), Actor(http), orderId, action, request.ExpectedVersion, Correlation(http), ct)));
        group.MapGet("/production-orders/{orderId:guid}/materials", async (Guid orderId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.read", orderId, ct), () => repository.ListMaterialsAsync(Tenant(http), orderId, ct)));
        group.MapGet("/production-orders/{orderId:guid}/operations", async (Guid orderId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.read", orderId, ct), () => repository.ListOperationsAsync(Tenant(http), orderId, ct)));
        group.MapGet("/plants/{plantId:guid}/shop-floor-queue", async (Guid plantId, DateOnly from, DateOnly to, string? state, int? limit, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlantAsync(http, repository, subjects, authorizer, "manufacturing.production.read", plantId, ct), () => repository.ListShopFloorQueueAsync(Tenant(http), plantId, from, to, state, limit ?? 200, ct)));
        group.MapPost("/production-operations/{operationId:guid}/{action}", async (Guid operationId, string action, OperationActionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOperationAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", operationId, ct), () => repository.TransitionOperationAsync(Tenant(http), Actor(http), operationId, action, request, Correlation(http), ct)));
        group.MapPost("/production-orders/{orderId:guid}/operations/{operationId:guid}/resources", async (Guid orderId, Guid operationId, AssignOperationResourceRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), async () => { await repository.AssignOperationResourceAsync(Tenant(http), Actor(http), orderId, operationId, request, ct); return new { operationId, resourceId = request.ResourceId, assigned = true }; }, StatusCodes.Status201Created));
        group.MapPost("/production-orders/{orderId:guid}/labor", async (Guid orderId, RecordLaborFactRequest request, HttpContext http, ManufacturingExecutionService execution, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.cost.manage", orderId, ct), () => execution.RecordLaborAsync(Tenant(http), Actor(http), orderId, request, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapPost("/production-orders/{orderId:guid}/quality-gates", async (Guid orderId, QualityGateDecisionRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), () => repository.SetQualityGateAsync(Tenant(http), Actor(http), orderId, request, ct), StatusCodes.Status201Created));
        group.MapPost("/production-orders/{orderId:guid}/quality-gates/policy", async (Guid orderId, QualityGatePolicyRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.quality.policy.manage", orderId, ct), () => repository.UpdateQualityGatePolicyAsync(Tenant(http), Actor(http), orderId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/production-orders/{orderId:guid}/quality-gates", async (Guid orderId, int? limit, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.read", orderId, ct), () => repository.ListQualityGatesAsync(Tenant(http), orderId, limit ?? 100, ct)));
        group.MapPost("/production-orders/{orderId:guid}/subcontract-commitments", async (Guid orderId, CreateSubcontractCommitmentRequest request, HttpContext http, ManufacturingExecutionService execution, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.cost.manage", orderId, ct), () => execution.CreateSubcontractCommitmentAsync(Tenant(http), Actor(http), orderId, request, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapPost("/production-orders/{orderId:guid}/materials", async (Guid orderId, MaterialActionRequest request, HttpContext http, ManufacturingExecutionService execution, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), () => execution.RecordMaterialAsync(Tenant(http), Actor(http), orderId, request, Correlation(http), ct), StatusCodes.Status201Created));
        foreach (var materialAction in new[] { (Route: "reserve", Event: "Reserved"), (Route: "issue", Event: "Issued"), (Route: "consume", Event: "Consumed"), (Route: "return", Event: "Returned") }) group.MapPost($"/production-orders/{{orderId:guid}}/materials/{materialAction.Route}", async (Guid orderId, MaterialActionRequest request, HttpContext http, ManufacturingExecutionService execution, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), () => execution.RecordMaterialAsync(Tenant(http), Actor(http), orderId, request with { EventType = materialAction.Event }, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapGet("/production-orders/{orderId:guid}/output-destinations", async Task<IResult> (Guid orderId, HttpContext http, ManufacturingRepository repository, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouses, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            var tenant = new TenantId(tenantId);
            var entityId = await repository.GetProductionOrderLegalEntityAsync(tenant, orderId, ct);
            if (entityId is null) return Results.NotFound();
            if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != entityId) return Results.Forbid();
            var subject = await subjects.LoadAsync(tenant, membershipId, ct);
            if (subject is null) return Results.Unauthorized();
            var (restricted, allowedWarehouseIds) = await repository.GetOutputPlantWarehouseScopeAsync(tenant, orderId, ct);
            var visible = new List<OutputWarehouseChoice>();
            foreach (var warehouse in await warehouses.ListWarehouseOptionsAsync(tenantId, entityId.Value, ct))
            {
                if (!warehouse.Active || restricted && !allowedWarehouseIds.Contains(warehouse.Id)) continue;
                var scope = warehouse.BranchId is { } branch
                    ? PermissionScope.ForBranch(tenant, new(entityId.Value), new(branch))
                    : PermissionScope.ForLegalEntity(tenant, new(entityId.Value));
                if (authorizer.Authorize(subject, "manufacturing.execution.manage", scope))
                    visible.Add(new(warehouse.Id, warehouse.Code, warehouse.Name, warehouse.LocationMode, warehouse.DefaultLocationId));
            }
            var access = new Access(tenant, actorId, membershipId, visible.Count > 0, entityId);
            return await Execute(http, access, () => Task.FromResult<IReadOnlyList<OutputWarehouseChoice>>(visible));
        }).RequireModuleRead("manufacturing");
        group.MapGet("/production-orders/{orderId:guid}/output-destinations/{warehouseId:guid}/locations", async (Guid orderId, Guid warehouseId, HttpContext http, ManufacturingRepository repository, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouses, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessForOutputWarehouseAsync(http, repository, warehouses, subjects, authorizer, orderId, warehouseId, ct);
            return await Execute(http, access, async () =>
            {
                var locations = await warehouses.ListReceivingLocationOptionsAsync(Tenant(http).Value, access!.LegalEntityId!.Value, warehouseId, ct);
                return locations.Where(location => location.Active && !location.Hidden && location.CanReceiveInto)
                    .Select(location => new OutputLocationChoice(location.Id, location.WarehouseId, location.Code,
                        location.Name, location.ParentLocationId, location.CanReceiveInto)).ToArray();
            });
        }).RequireModuleRead("manufacturing");
        group.MapPost("/production-orders/{orderId:guid}/outputs", async (Guid orderId, OutputReportRequest request, HttpContext http, ManufacturingExecutionService execution, ManufacturingRepository repository, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouses, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOutputWarehouseAsync(http, repository, warehouses, subjects, authorizer, orderId, request.WarehouseId, ct), () => execution.ReportOutputAsync(Tenant(http), Actor(http), orderId, request, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapPost("/production-orders/{orderId:guid}/scrap", async (Guid orderId, ScrapReportRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), () => repository.ReportScrapAsync(Tenant(http), Actor(http), orderId, request, Correlation(http), ct)));
        group.MapGet("/outputs/by-key/{key}", async (string key, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOutputKeyAsync(http, repository, subjects, authorizer, "manufacturing.production.read", key, ct), async () => await repository.GetOutputByKeyAsync(Tenant(http), key, ct) ?? throw new ManufacturingException("manufacturing.output_not_found")));
        group.MapPost("/production-orders/{orderId:guid}/genealogy", async (Guid orderId, GenealogyLinkRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.execution.manage", orderId, ct), () => repository.LinkGenealogyAsync(Tenant(http), Actor(http), orderId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/outputs/{outputId:guid}/genealogy", async (Guid outputId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOutputAsync(http, repository, subjects, authorizer, "manufacturing.production.read", outputId, ct), () => repository.ListForwardGenealogyAsync(Tenant(http), outputId, ct)));
        group.MapGet("/material-events/{inputEventId:guid}/genealogy", async (Guid inputEventId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForMaterialEventAsync(http, repository, subjects, authorizer, "manufacturing.production.read", inputEventId, ct), () => repository.ListReverseGenealogyAsync(Tenant(http), inputEventId, ct)));
        group.MapGet("/production-orders/{orderId:guid}/close-readiness", async (Guid orderId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.production.read", orderId, ct), () => repository.GetCloseReadinessAsync(Tenant(http), orderId, ct)));

        group.MapPost("/planning-runs", async (CreatePlanningRunRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.mrp.manage", request.LegalEntityId, ct), () => repository.CreatePlanningRunAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapPost("/planning-runs/{runId:guid}/demands", async (Guid runId, PlanningDemandRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlanningRunAsync(http, repository, subjects, authorizer, "manufacturing.mrp.manage", runId, ct), async () => { await repository.AddPlanningDemandAsync(Tenant(http), runId, request, ct); return new { planningRunId = runId, added = true }; }, StatusCodes.Status201Created));
        group.MapPost("/mps-plans", async (CreateMpsPlanRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.mrp.manage", request.LegalEntityId, ct), () => repository.CreateMpsPlanAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created));
        group.MapGet("/mps-plans", async (Guid legalEntityId, Guid? plantId, Guid? productVariantId, DateOnly? from, DateOnly? to, int? limit, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.mrp.read", legalEntityId, ct), () => repository.ListMpsPlansAsync(Tenant(http), legalEntityId, plantId, productVariantId, from, to, limit ?? 200, ct)));
        group.MapPost("/mps-plans/{planId:guid}/publish", async (Guid planId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForMpsPlanAsync(http, repository, subjects, authorizer, "manufacturing.mrp.manage", planId, ct), () => repository.PublishMpsPlanAsync(Tenant(http), Actor(http), planId, ct)));
        group.MapPost("/planning-runs/{runId:guid}/run", async (Guid runId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlanningRunAsync(http, repository, subjects, authorizer, "manufacturing.mrp.run", runId, ct), () => repository.RunPlanningWithOwnerSourcesAsync(Tenant(http), Actor(http), runId, ct)));
        group.MapGet("/planning-runs/{runId:guid}/supplies", async (Guid runId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlanningRunAsync(http, repository, subjects, authorizer, "manufacturing.mrp.read", runId, ct), () => repository.ListPlannedSupplyAsync(Tenant(http), runId, ct)));
        group.MapPost("/planned-supplies/{plannedSupplyId:guid}/firm-production", async (Guid plannedSupplyId, Guid legalEntityId, Guid plantId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForPlannedSupplyAsync(http, repository, subjects, authorizer, "manufacturing.mrp.manage", plannedSupplyId, ct), () => repository.FirmProductionAsync(Tenant(http), Actor(http), plannedSupplyId, legalEntityId, plantId, Correlation(http), ct), StatusCodes.Status201Created));
        group.MapGet("/production-orders/{orderId:guid}/cost", async (Guid orderId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.cost.read", orderId, ct), () => repository.GetProductionCostAsync(Tenant(http), orderId, ct)));
        group.MapPost("/production-orders/{orderId:guid}/cost-facts", async (Guid orderId, RecordCostFactRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.cost.manage", orderId, ct), () => repository.RecordCostFactAsync(Tenant(http), Actor(http), orderId, request, ct), StatusCodes.Status201Created));
        group.MapPost("/legal-entities/{legalEntityId:guid}/plants/{plantId:guid}/output-cost-allocation-policies", async (Guid legalEntityId, Guid plantId, CreateOutputCostAllocationPolicyRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.cost.manage", legalEntityId, ct), () => repository.CreateOutputCostAllocationPolicyAsync(Tenant(http), Actor(http), legalEntityId, plantId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/legal-entities/{legalEntityId:guid}/plants/{plantId:guid}/output-cost-allocation-policies/{policyId:guid}", async (Guid legalEntityId, Guid plantId, Guid policyId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.cost.read", legalEntityId, ct), async () => await repository.GetOutputCostAllocationPolicyAsync(Tenant(http), legalEntityId, plantId, policyId, ct) ?? throw new ManufacturingException("manufacturing.output_allocation_policy_not_found")));
        group.MapPost("/legal-entities/{legalEntityId:guid}/plants/{plantId:guid}/output-cost-allocation-policies/{policyId:guid}/approve", async (Guid legalEntityId, Guid plantId, Guid policyId, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.cost.manage", legalEntityId, ct), () => repository.ApproveOutputCostAllocationPolicyAsync(Tenant(http), Actor(http), legalEntityId, plantId, policyId, ct)));
        group.MapPost("/production-orders/{orderId:guid}/output-cost-allocations", async (Guid orderId, AllocateOutputCostRequest request, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessForOrderAsync(http, repository, subjects, authorizer, "manufacturing.cost.manage", orderId, ct), () => repository.AllocateOutputCostAsync(Tenant(http), Actor(http), orderId, request, ct), StatusCodes.Status201Created));
        group.MapGet("/legal-entities/{id:guid}/costing-summary", async (Guid id, HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "manufacturing.cost.read", id, ct), () => repository.GetCostingSummaryAsync(Tenant(http), id, ct)));
        return app;
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid? legalEntityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        if (subject is null) return null;
        if (legalEntityId is not null && Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != legalEntityId) return new(tenant, actorId, membershipId, false, legalEntityId);
        return new(tenant, actorId, membershipId, authorizer.Authorize(subject, permission, legalEntityId is { } entity ? PermissionScope.ForLegalEntity(tenant, new(entity)) : PermissionScope.ForTenant(tenant)), legalEntityId);
    }

    private static async Task<Access?> AccessForOrderAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid orderId, CancellationToken ct)
    {
        var entity = await repository.GetProductionOrderLegalEntityAsync(Tenant(http), orderId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForOutputWarehouseAsync(HttpContext http, ManufacturingRepository repository,
        Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouses, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, Guid orderId, Guid? warehouseId, CancellationToken ct)
    {
        var entityId = await repository.GetProductionOrderLegalEntityAsync(Tenant(http), orderId, ct);
        if (entityId is null || warehouseId is null) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != entityId)
            return new(Tenant(http), Actor(http), Guid.Empty, false, entityId);

        var location = await warehouses.GetWarehouseScopeAsync(Tenant(http).Value, entityId.Value, warehouseId.Value, ct);
        if (location is null) return null;
        if (!await repository.IsOutputWarehouseInPlantScopeAsync(Tenant(http), orderId, warehouseId.Value, ct)) return null;
        if (!Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)) return null;
        var subject = await subjects.LoadAsync(Tenant(http), membershipId, ct);
        if (subject is null) return null;
        var scope = location.BranchId is { } branchId
            ? PermissionScope.ForBranch(Tenant(http), new(entityId.Value), new(branchId))
            : PermissionScope.ForLegalEntity(Tenant(http), new(entityId.Value));
        var allowed = authorizer.Authorize(subject, "manufacturing.execution.manage", scope);
        return new(Tenant(http), Actor(http), membershipId, allowed, entityId);
    }

    private static async Task<Access?> AccessForPlantAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid plantId, CancellationToken ct)
    {
        var entity = await repository.GetPlantLegalEntityAsync(Tenant(http), plantId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForOperationAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid operationId, CancellationToken ct)
    {
        var entity = await repository.GetOperationLegalEntityAsync(Tenant(http), operationId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForWorkCenterAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid workCenterId, CancellationToken ct)
    {
        var entity = await repository.GetWorkCenterLegalEntityAsync(Tenant(http), workCenterId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForPlanningRunAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid runId, CancellationToken ct)
    {
        var entity = await repository.GetPlanningRunLegalEntityAsync(Tenant(http), runId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForMpsPlanAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid planId, CancellationToken ct)
    {
        var entity = await repository.GetMpsPlanLegalEntityAsync(Tenant(http), planId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForPlannedSupplyAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid supplyId, CancellationToken ct)
    {
        var entity = await repository.GetPlannedSupplyLegalEntityAsync(Tenant(http), supplyId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForOutputAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid outputId, CancellationToken ct)
    {
        var entity = await repository.GetOutputLegalEntityAsync(Tenant(http), outputId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForOutputKeyAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, string key, CancellationToken ct)
    {
        var entity = await repository.GetOutputKeyLegalEntityAsync(Tenant(http), key, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    private static async Task<Access?> AccessForMaterialEventAsync(HttpContext http, ManufacturingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid inputEventId, CancellationToken ct)
    {
        var entity = await repository.GetMaterialEventLegalEntityAsync(Tenant(http), inputEventId, ct);
        return entity is null ? null : await AccessAsync(http, subjects, authorizer, permission, entity, ct);
    }

    public static async Task<IResult> Execute<T>(HttpContext http, Access? access, Func<Task<T>> action, int status = StatusCodes.Status200OK)
    {
        if (access is null) return Results.Unauthorized();
        if (!access.Allowed) return Results.Forbid();
        var lifecycle = http.RequestServices.GetService<IModuleLifecycleEnforcer>();
        if (lifecycle is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "module.lifecycle_unavailable", extensions: new Dictionary<string, object?> { ["code"] = "module.lifecycle_unavailable" });
        }
        var isMutation = http.Request.Method != "GET" && http.Request.Method != "HEAD";
        var decision = await lifecycle.EvaluateAccessAsync(access.Tenant, "manufacturing", access.LegalEntityId, isMutation, http.RequestAborted);
        if (!decision.Allowed)
        {
            var code = decision.DeniedReason ?? (isMutation ? "module.lifecycle_readonly" : "module.disabled");
            var problemStatus = code == "infrastructure.unavailable" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status403Forbidden;
            return Results.Problem(statusCode: problemStatus, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });
        }
        try
        {
            var result = await action();
            return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, result) : Results.Ok(result);
        }
        catch (ManufacturingException ex)
        {
            var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("duplicate", StringComparison.Ordinal) ? 409 : 400;
            return Results.Problem(statusCode: statusCode, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
    }

    private static TenantId Tenant(HttpContext http) => new(Guid.Parse(http.User.FindFirstValue("tenant_id")!));
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var value) ? value : Guid.CreateVersion7();
    public sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed, Guid? LegalEntityId = null);
}

public sealed class ManufacturingModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("manufacturing", "1.0.0", 1, "L4", "business-module", true, "tenant", new(["platform-kernel", "catalog"], ["catalog.product", "inventory.history", "purchasing.commitments", "sales.demand", "crm.manufacturing-demand", "hr.core", "quality.results", "service.maintenance", "ledger.posting", "fixed-assets.capitalization", "platform.outbox"]), new("business_manufacturing", ["plant", "plant_warehouse_scope", "manufacturing_product_profile", "bom", "bom_version", "bom_component_line", "formula", "formula_version", "formula_ingredient_line", "formula_output_line", "routing", "routing_version", "routing_operation", "production_definition", "material_substitution_group", "material_substitute", "work_center", "work_center_calendar", "manufacturing_resource", "planning_run", "planning_demand", "planned_supply", "planning_exception", "mrp_pegging_link", "mps_plan", "production_order", "production_definition_snapshot", "production_material_requirement", "production_material_event", "production_operation", "production_operation_resource", "production_operation_event", "production_labor_fact", "production_quality_gate", "production_subcontract_commitment", "output_cost_allocation_policy", "output_cost_allocation_policy_line", "production_cost_allocation", "production_output", "production_scrap", "production_pause", "production_planned_cost_snapshot", "production_actual_cost_fact", "production_variance", "production_cost_projection", "component_usage_projection", "production_genealogy", "production_external_reference", "production_close_reconciliation", "manufacturing_idempotency", "manufacturing_audit_event"]), ["manufacturing.read", "manufacturing.manage", "manufacturing.plant.manage", "manufacturing.profile.manage", "manufacturing.product.read", "manufacturing.definition.read", "manufacturing.definition.manage", "manufacturing.definition.approve", "manufacturing.bom.read", "manufacturing.bom.create", "manufacturing.bom.edit", "manufacturing.bom.approve", "manufacturing.bom.activate", "manufacturing.bom.archive", "manufacturing.formula.read", "manufacturing.formula.create", "manufacturing.formula.activate", "manufacturing.routing.read", "manufacturing.routing.create", "manufacturing.routing.activate", "manufacturing.routing.manage", "manufacturing.substitution.manage", "manufacturing.substitute.manage", "manufacturing.substitute.apply", "manufacturing.capacity.manage", "manufacturing.workcenter.read", "manufacturing.workcenter.manage", "manufacturing.work-center.manage", "manufacturing.production.read", "manufacturing.production.manage", "manufacturing.production.create", "manufacturing.production.release", "manufacturing.production.execute", "manufacturing.production.complete", "manufacturing.production.close", "manufacturing.production.cancel", "manufacturing.execution.manage", "manufacturing.material.read", "manufacturing.material.reserve", "manufacturing.material.issue", "manufacturing.material.consume", "manufacturing.material.return", "manufacturing.material.scrap", "manufacturing.mrp.read", "manufacturing.mrp.manage", "manufacturing.mrp.run", "manufacturing.planning.read", "manufacturing.planning.run", "manufacturing.planning.firm", "manufacturing.cost.read", "manufacturing.cost.manage", "manufacturing.cost.sensitive.read", "manufacturing.cost.projection.read", "manufacturing.cost.actual.read", "manufacturing.variance.read", "manufacturing.margin.read", "manufacturing.cost_rate.read", "manufacturing.quality.policy.manage", "manufacturing.reports.read", "manufacturing.audit.read", "manufacturing.export"], new(["manufacturing.master-data", "manufacturing.execution", "manufacturing.mrp", "manufacturing.costing", "manufacturing.genealogy", "manufacturing.source-integration"], ["catalog.product", "inventory.reservations", "inventory.issue", "inventory.receipt", "purchasing.commitments", "sales.demand", "crm.manufacturing-demand", "hr.core", "quality.results", "service.maintenance", "ledger.posting", "fixed-assets.capitalization", "platform.numbering", "platform.outbox"]), new(["ProductionOrderCreatedV1", "ProductionOrderReleasedV1", "ProductionOrderStartedV1", "MaterialConsumedForProductionV1", "ProductionOutputReportedV1", "ProductionCostFactRecordedV1", "ProductionOrderClosedV1"], ["QuotationAcceptedV1", "SalesOrderConfirmedV1", "ForecastPublishedV1", "PurchaseOrderApprovedV1", "PurchaseOrderAmendedV1", "PurchaseOrderCancelledV1", "StockIssuedV1", "StockReversedV1", "TimeEntryFinalizedV1", "QualityInspectionCompletedV1", "MaintenanceDowntimeRecordedV1"]), new(true, "blocked_if_dependents"));
}
