using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Repositories;
using Modules.Inventory.Services;
using Modules.Inventory.Contracts;
using Todir.Inventory.Contracts;
using Todir.Sales.Contracts;
using Shared.Contracts.Accounting;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory;

public static class InventoryModuleExtensions
{
    private static readonly string[] CountReadPermissions =
        ["inventory.count.create", "inventory.count.enter", "inventory.count.approve", "inventory.count.post", "inventory.stock.read"];
    private static readonly string[] WarehouseReadPermissions =
        ["inventory.stock.read", "inventory.warehouse.manage", "inventory.count.create", "inventory.count.enter", "inventory.count.approve", "inventory.count.post", "inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive", "inventory.adjustment.create", "inventory.adjustment.approve", "inventory.adjustment.post", "inventory.traceability.manage"];
    private static readonly string[] TransferReadPermissions =
        ["inventory.stock.read", "inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive"];
    private static readonly string[] AdjustmentReadPermissions =
        ["inventory.stock.read", "inventory.adjustment.create", "inventory.adjustment.approve", "inventory.adjustment.post"];
    private static readonly string[] ReservationReadPermissions =
        ["inventory.stock.read", "inventory.reservation.create", "inventory.reservation.release"];

    public static IServiceCollection AddInventoryModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, InventoryModuleManifestProvider>();
        services.AddSingleton<InventoryRepository>();
        services.AddSingleton<InventoryValueCorrectionRepository>();
        services.AddSingleton<InventoryOpeningBatchRepository>();
        services.AddSingleton<InventoryService>();
        services.AddSingleton<Shared.Contracts.Inventory.IInventoryCapabilities, InventoryCapabilityAdapter>();
        services.AddSingleton<Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<IInventoryCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<Shared.Contracts.Inventory.IInventoryPurchasingCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<Shared.Contracts.Inventory.IInventoryFixedAssetCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<Shared.Contracts.Quality.IInventoryQualityCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<Shared.Contracts.Quality.IInventoryQualityDispositionCapabilities>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<IInventoryAccountingRead>(provider => provider.GetRequiredService<InventoryService>());
        services.AddSingleton<ISalesInventoryCapabilities, SalesInventoryCapabilities>();
        services.AddSingleton<InventoryPlanningOwnerSource>();
        services.AddSingleton<Shared.Contracts.Planning.IPlanningOwnerReconciliationSource>(provider => provider.GetRequiredService<InventoryPlanningOwnerSource>());
        return services;
    }

    public static WebApplication MapInventoryModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/inventory").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/legal-entities/{entityId:guid}/warehouses", async (Guid entityId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var permissions = WarehouseReadPermissions;
            var access = await AccessAnyAsync(http, subjects, authorizer, permissions, entityId, ct);
            if (access is null) return Results.Unauthorized();
            var rows = await repository.ListWarehousesAsync(access.Tenant, entityId, ct);
            if (access.Allowed) return Results.Ok(rows);
            var visible = new List<Modules.Inventory.Entities.Warehouse>();
            foreach (var row in rows)
            {
                foreach (var permission in permissions)
                {
                    var scoped = await WarehouseAccessAsync(http, inventory, subjects, authorizer, permission, entityId, row.Id, ct);
                    if (scoped is { Allowed: true }) { visible.Add(row); break; }
                }
            }
            return Results.Ok(visible);
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/policy", async (Guid entityId, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAnyAsync(http, subjects, authorizer, ["inventory.stock.read", "inventory.policy.manage", "inventory.adjustment.create", "inventory.count.create"], entityId, ct), () => repository.GetPolicyAsync(new TenantId(Tenant(http)), entityId, ct))).RequireModuleRead("inventory");
        group.MapPut("/legal-entities/{entityId:guid}/policy", async (Guid entityId, UpdateInventoryPolicyRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.policy.manage", entityId, ct), lifecycle, entityId, () => repository.SavePolicyAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.policy.manage");
        group.MapGet("/legal-entities/{entityId:guid}/negative-stock-conditions", async (Guid entityId, string? status, DateTimeOffset? beforeOpenedAt, Guid? beforeId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct), () => repository.GetNegativeStockConditionsAsync(new TenantId(Tenant(http)), entityId, status ?? "Active", beforeOpenedAt, beforeId, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/warehouses", async (Guid entityId, CreateWarehouseRequest request, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.warehouse.manage", entityId, ct), lifecycle, entityId, () => repository.CreateWarehouseAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.warehouse.manage");
        group.MapPut("/legal-entities/{entityId:guid}/warehouses/{warehouseId:guid}/status", async (Guid entityId, Guid warehouseId, ChangeWarehouseStatusRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.warehouse.manage", entityId, warehouseId, ct), lifecycle, entityId, () => repository.ChangeWarehouseStatusAsync(new TenantId(Tenant(http)), Actor(http), entityId, warehouseId, request.Status, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.warehouse.manage");
        group.MapPut("/legal-entities/{entityId:guid}/warehouses/{warehouseId:guid}/picking", async (Guid entityId, Guid warehouseId, ConfigureWarehousePickingRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.warehouse.manage", entityId, warehouseId, ct), lifecycle, entityId, () => repository.ConfigureWarehousePickingAsync(new TenantId(Tenant(http)), Actor(http), entityId, warehouseId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.warehouse.manage");
        group.MapPut("/legal-entities/{entityId:guid}/warehouses/{warehouseId:guid}/putaway", async (Guid entityId, Guid warehouseId, ConfigureWarehousePutawayRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.warehouse.manage", entityId, warehouseId, ct), lifecycle, entityId, () => repository.ConfigureWarehousePutawayAsync(new TenantId(Tenant(http)), Actor(http), entityId, warehouseId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.warehouse.manage");
        group.MapGet("/legal-entities/{entityId:guid}/warehouses/{warehouseId:guid}/locations", async (Guid entityId, Guid warehouseId, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct), () => repository.ListLocationsAsync(new TenantId(Tenant(http)), entityId, warehouseId, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/locations", async (Guid entityId, CreateLocationRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.location.manage", entityId, request.WarehouseId, ct), lifecycle, entityId, () => repository.CreateLocationAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.location.manage");
        group.MapPut("/legal-entities/{entityId:guid}/locations/{locationId:guid}/parent", async (Guid entityId, Guid locationId, MoveLocationRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var tenant = TryGetTenant(http);
            var warehouseId = tenant is null ? null : await inventory.GetLocationWarehouseIdAsync(tenant.Value, entityId, locationId, ct);
            var access = warehouseId is { } existingWarehouse
                ? await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.location.manage", entityId, existingWarehouse, ct)
                : null;
            if (request.ParentLocationId is { } parentId && tenant is { } tenantId)
            {
                var parentWarehouseId = await inventory.GetLocationWarehouseIdAsync(tenantId, entityId, parentId, ct);
                access = CombineAccess(access, parentWarehouseId is { } parentWarehouse
                    ? await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.location.manage", entityId, parentWarehouse, ct)
                    : null);
            }
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.MoveLocationAsync(new TenantId(Tenant(http)), Actor(http), entityId, locationId, request, Correlation(http), ct));
        }).RequireModuleMutation("inventory", "inventory.location.manage");
        group.MapDelete("/legal-entities/{entityId:guid}/locations/{locationId:guid}", async (Guid entityId, Guid locationId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var tenant = TryGetTenant(http);
            var warehouseId = tenant is null ? null : await inventory.GetLocationWarehouseIdAsync(tenant.Value, entityId, locationId, ct);
            var access = warehouseId is { } id
                ? await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.location.manage", entityId, id, ct)
                : null;
            return await ExecuteMutation(http, access, lifecycle, entityId, async () => { await repository.ArchiveLocationAsync(new TenantId(Tenant(http)), Actor(http), entityId, locationId, Correlation(http), ct); return true; });
        }).RequireModuleMutation("inventory", "inventory.location.manage");
        group.MapPut("/legal-entities/{entityId:guid}/profiles/{productVariantId:guid}", async (Guid entityId, Guid productVariantId, CreateInventoryProfileRequest request, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (request.ProductVariantId != productVariantId) return Results.Problem(statusCode: 400, title: "Product profile identity does not match the route.", extensions: new Dictionary<string, object?> { ["code"] = "inventory.profile_identity_mismatch" });
            return await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.profile.manage", entityId, ct), lifecycle, entityId, () => repository.SaveProfileAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct));
        }).RequireModuleMutation("inventory", "inventory.profile.manage");
        group.MapGet("/legal-entities/{entityId:guid}/profiles/{productVariantId:guid}", async (Guid entityId, Guid productVariantId, Guid? warehouseId, HttpContext http, InventoryRepository inventory, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct);
            if (access?.Allowed != true) access = await AccessAsync(http, subjects, authorizer, "inventory.profile.manage", entityId, ct);
            if (access?.Allowed != true && warehouseId is { } selectedWarehouse)
                access = await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.receipt.confirm", entityId, selectedWarehouse, ct);
            return await Execute(http, access, async () =>
            {
                var tracking = await repository.GetProductTrackingAsync(new TenantId(Tenant(http)), entityId, productVariantId, ct);
                return tracking ?? throw new InventoryException("inventory.profile_not_found");
            });
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/lots", async (Guid entityId, CreateLotRequest request, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.traceability.manage", entityId, ct), lifecycle, entityId, () => repository.CreateLotAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.traceability.manage");
        group.MapGet("/legal-entities/{entityId:guid}/receipts/traceability-options", async (Guid entityId, Guid productVariantId, Guid warehouseId, HttpContext http, InventoryRepository inventory, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.receipt.confirm", entityId, warehouseId, ct),
                () => repository.GetReceiptTraceabilityOptionsAsync(new TenantId(Tenant(http)), entityId, productVariantId, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/serials", async (Guid entityId, CreateSerialRequest request, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.traceability.manage", entityId, ct), lifecycle, entityId, () => repository.CreateSerialAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.traceability.manage");
        group.MapGet("/legal-entities/{entityId:guid}/lots", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAnyAsync(http, subjects, authorizer, ["inventory.stock.read", "inventory.traceability.manage"], entityId, ct), () => repository.ListLotsAsync(new TenantId(Tenant(http)), entityId, limit ?? 200, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/serials", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAnyAsync(http, subjects, authorizer, ["inventory.stock.read", "inventory.traceability.manage"], entityId, ct), () => repository.ListSerialsAsync(new TenantId(Tenant(http)), entityId, limit ?? 200, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/balances", async (Guid entityId, Guid? productVariantId, Guid? warehouseId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct), () => repository.GetBalancesAsync(new TenantId(Tenant(http)), entityId, productVariantId, warehouseId, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/balances/page", async (Guid entityId, Guid? productVariantId, Guid? warehouseId, string? cursor, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct), () => repository.GetBalancesPageAsync(new TenantId(Tenant(http)), entityId, productVariantId, warehouseId, cursor, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/balances/export", async (Guid entityId, Guid? productVariantId, Guid? warehouseId, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct);
            return await ExecuteExport(http, access, stream => service.WriteStockBalancesCsvAsync(access!.Tenant, entityId, productVariantId, warehouseId, stream, ct), "inventory-stock-balances.csv");
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/balances/summary", async (Guid entityId, Guid? warehouseId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct), () => repository.GetBalanceSummaryAsync(new TenantId(Tenant(http)), entityId, warehouseId, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/history", async (Guid entityId, Guid? productVariantId, Guid? warehouseId, Guid? locationId, Guid? lotId, Guid? serialId, Guid? sourceDocumentId, string? movementType, DateTimeOffset? beforeEffectiveAt, long? beforeSequence, Guid? beforeId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.history.read", entityId, warehouseId, ct), () => repository.GetMovementHistoryAsync(new TenantId(Tenant(http)), entityId, productVariantId, warehouseId, locationId, lotId, serialId, sourceDocumentId, beforeEffectiveAt, beforeSequence, beforeId, limit ?? 100, ct, movementType: movementType))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/history/export", async (Guid entityId, Guid? productVariantId, Guid? warehouseId, Guid? locationId, DateTimeOffset? from, DateTimeOffset? to, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.history.read", entityId, warehouseId, ct);
            return await ExecuteExport(http, access, stream => service.WriteMovementHistoryCsvAsync(access!.Tenant, entityId, productVariantId, warehouseId, locationId, null, null, from, to, stream, ct), "inventory-movement-history.csv");
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/traceability/export", async (Guid entityId, Guid? lotId, Guid? serialId, Guid? warehouseId, DateTimeOffset? from, DateTimeOffset? to, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if ((lotId is null) == (serialId is null)) return Results.Problem(statusCode: 400, title: "Select exactly one lot or serial.", extensions: new Dictionary<string, object?> { ["code"] = "inventory.trace_export_identity_required" });
            var access = await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.history.read", entityId, warehouseId, ct);
            return await ExecuteExport(http, access, stream => service.WriteMovementHistoryCsvAsync(access!.Tenant, entityId, null, warehouseId, null, lotId, serialId, from, to, stream, ct), "inventory-lot-serial-trace.csv");
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/stock-as-of", async (Guid entityId, DateTimeOffset asOf, Guid? productVariantId, Guid? warehouseId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await WarehouseFilteredReadAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.read", entityId, warehouseId, ct), () => repository.GetStockAsOfAsync(new TenantId(Tenant(http)), entityId, asOf, productVariantId, warehouseId, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/reconciliation", async (Guid entityId, DateOnly asOfDate, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await CostAccessAsync(http, subjects, authorizer, "inventory.reconciliation.read", entityId, ct), () => repository.ReconcileAsync(Tenant(http), entityId, asOfDate, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/products/{productVariantId:guid}/valuation", async (Guid entityId, Guid productVariantId, DateOnly asOfDate, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await CostAccessAsync(http, subjects, authorizer, "inventory.valuation.read", entityId, ct), () => repository.GetValuationAsync(Tenant(http), new InventoryValuationQuery(entityId, productVariantId, asOfDate), ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/valuation/export", async (Guid entityId, DateOnly asOfDate, HttpContext http, InventoryService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await CostAccessAsync(http, subjects, authorizer, "inventory.valuation.read", entityId, ct);
            return await ExecuteExport(http, access, stream => service.WriteValuationCsvAsync(access!.Tenant, entityId, asOfDate, stream, ct), $"inventory-valuation-{asOfDate:yyyyMMdd}.csv");
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/value-corrections", async (Guid entityId, int? limit, HttpContext http, InventoryValueCorrectionRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await CostAccessAsync(http, subjects, authorizer, "inventory.valuation.read", entityId, ct);
            if (access?.Allowed != true) access = await AccessAsync(http, subjects, authorizer, "inventory.revaluation.approve", entityId, ct);
            return await Execute(http, access, () => repository.ListAsync(new TenantId(Tenant(http)), entityId, limit ?? 100, ct));
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/value-corrections/{correctionId:guid}", async (Guid entityId, Guid correctionId, HttpContext http, InventoryValueCorrectionRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await CostAccessAsync(http, subjects, authorizer, "inventory.valuation.read", entityId, ct);
            if (access?.Allowed != true) access = await AccessAsync(http, subjects, authorizer, "inventory.revaluation.approve", entityId, ct);
            return await Execute(http, access, async () => await repository.GetAsync(new TenantId(Tenant(http)), entityId, correctionId, ct)
                ?? throw new InventoryException("inventory.value_correction_not_found"));
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/value-corrections", async (Guid entityId, CreateInventoryValueCorrectionRequest request, HttpContext http, InventoryValueCorrectionRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.create", entityId, ct), lifecycle, entityId,
                () => repository.CreateAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created))
            .RequireModuleMutation("inventory", "inventory.revaluation.create");
        group.MapPost("/legal-entities/{entityId:guid}/value-corrections/{correctionId:guid}/approve", async (Guid entityId, Guid correctionId, HttpContext http, InventoryValueCorrectionRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.approve", entityId, ct), lifecycle, entityId,
                () => repository.ApproveAndPostAsync(new TenantId(Tenant(http)), Actor(http), entityId, correctionId, Correlation(http), ct)))
            .RequireModuleMutation("inventory", "inventory.revaluation.approve");
        group.MapGet("/legal-entities/{entityId:guid}/products/{productVariantId:guid}/locator", async (Guid entityId, Guid productVariantId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct), () => repository.LocateProductAsync(new TenantId(Tenant(http)), entityId, productVariantId, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/products/{productVariantId:guid}/putaway-suggestion", async (Guid entityId, Guid productVariantId, Guid? warehouseId, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct), () => repository.SuggestPutawayAsync(Tenant(http), entityId, productVariantId, warehouseId, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/products/{productVariantId:guid}/picking-suggestions", async (Guid entityId, Guid productVariantId, Guid? warehouseId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct), () => repository.SuggestPickingAsync(Tenant(http), entityId, productVariantId, warehouseId, limit ?? 100, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/scan/resolve", async (Guid entityId, ResolveInventoryScanRequest request, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "inventory.stock.read", entityId, ct), () => repository.ResolveScanAsync(Tenant(http), entityId, request.Code, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/receipts/confirm", async (Guid entityId, ConfirmStockMovementRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await ProjectReferenceAllowedAsync(http, projects, entityId, request.ProjectId, ct)) return Results.Forbid();
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.receipt.confirm", entityId, request.WarehouseId, ct);
            if (request.UnitCost is not null || request.CurrencyCode is not null)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => repository.ReceiveAsync(new TenantId(Tenant(http)), Actor(http), entityId, request with { SourceModule = "inventory" }, Correlation(http), Activity(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.receipt.confirm");
        group.MapPost("/legal-entities/{entityId:guid}/receipts/batch", async (Guid entityId, ReceiveStockBatchRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (request.Lines is null || request.Lines.Count is < 1 or > 500 || request.Lines.Any(line => line is null || line.Movement is null))
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Receipt batch lines are invalid.", extensions: new Dictionary<string, object?> { ["code"] = "inventory.batch_line_count_invalid" });
            foreach (var projectId in request.Lines.Select(line => line.Movement.ProjectId).Where(id => id is not null).Distinct())
                if (!await ProjectReferenceAllowedAsync(http, projects, entityId, projectId, ct)) return Results.Forbid();
            var warehouses = request.Lines?.Select(line => line.Movement.WarehouseId).Distinct().ToArray() ?? [];
            var access = warehouses.Length == 0
                ? await AccessAsync(http, subjects, authorizer, "inventory.receipt.confirm", entityId, ct)
                : await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.receipt.confirm", entityId, warehouses[0], ct);
            for (var index = 1; index < warehouses.Length; index++)
                access = CombineAccess(access, await WarehouseAccessAsync(http, repository, subjects, authorizer,
                    "inventory.receipt.confirm", entityId, warehouses[index], ct));
            if (request.Lines?.Any(line => line.Movement.UnitCost is not null || line.Movement.CurrencyCode is not null) == true)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => repository.ReceiveStockDocumentBatchAsync(new TenantId(Tenant(http)), Actor(http), entityId, request,
                    Correlation(http), Activity(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.receipt.confirm");
        group.MapPost("/legal-entities/{entityId:guid}/issues/confirm", async (Guid entityId, ConfirmStockMovementRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await ProjectReferenceAllowedAsync(http, projects, entityId, request.ProjectId, ct)) return Results.Forbid();
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.issue.confirm", entityId, request.WarehouseId, ct);
            var canOverrideNegative = await HasPermissionAsync(http, subjects, authorizer, "inventory.stock.negative.override", entityId, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.IssueAsync(new TenantId(Tenant(http)), Actor(http), entityId, request with { SourceModule = "inventory" }, Correlation(http), Activity(http), ct, canOverrideNegative), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.issue.confirm");
        group.MapPost("/legal-entities/{entityId:guid}/issues/batch", async (Guid entityId, IssueStockBatchRequest request, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (request.Lines is null || request.Lines.Count is < 1 or > 500 || request.Lines.Any(line => line is null || line.Movement is null))
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Issue batch lines are invalid.", extensions: new Dictionary<string, object?> { ["code"] = "inventory.batch_line_count_invalid" });
            foreach (var projectId in request.Lines.Select(line => line.Movement.ProjectId).Where(id => id is not null).Distinct())
                if (!await ProjectReferenceAllowedAsync(http, projects, entityId, projectId, ct)) return Results.Forbid();
            var warehouses = request.Lines.Select(line => line.Movement.WarehouseId).Distinct().ToArray();
            var access = warehouses.Length == 0
                ? await AccessAsync(http, subjects, authorizer, "inventory.issue.confirm", entityId, ct)
                : await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.issue.confirm", entityId, warehouses[0], ct);
            for (var index = 1; index < warehouses.Length; index++)
                access = CombineAccess(access, await WarehouseAccessAsync(http, inventory, subjects, authorizer,
                    "inventory.issue.confirm", entityId, warehouses[index], ct));
            var canOverrideNegative = await HasPermissionAsync(http, subjects, authorizer, "inventory.stock.negative.override", entityId, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => service.IssueBatchAsync(new TenantId(Tenant(http)), Actor(http), entityId, request,
                    Correlation(http), Activity(http), ct, canOverrideNegative), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.issue.confirm");
        group.MapPost("/legal-entities/{entityId:guid}/opening-stock/post", async (Guid entityId, ConfirmStockMovementRequest request, HttpContext http, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await ProjectReferenceAllowedAsync(http, projects, entityId, request.ProjectId, ct)) return Results.Forbid();
            var access = await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.opening.post", entityId, request.WarehouseId, ct);
            if (request.UnitCost is not null || request.CurrencyCode is not null)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => inventory.OpenAsync(new TenantId(Tenant(http)), Actor(http), entityId, request with { SourceModule = "inventory" }, Correlation(http), Activity(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.opening.post");
        group.MapPost("/legal-entities/{entityId:guid}/opening-stock/batches", async (Guid entityId, CreateOpeningStockBatchRequest request, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            foreach (var projectId in (request.Lines ?? []).Where(line => line?.Movement is not null)
                         .Select(line => line.Movement.ProjectId).Where(id => id is not null).Distinct())
                if (!await ProjectReferenceAllowedAsync(http, projects, entityId, projectId, ct)) return Results.Forbid();
            var access = await AccessAsync(http, subjects, authorizer, "inventory.opening.manage", entityId, ct);
            if (access is { Allowed: true })
                foreach (var warehouseId in (request.Lines?.Where(line => line?.Movement is not null).Select(line => line.Movement.WarehouseId).Distinct()) ?? [])
                    access = CombineAccess(access, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.opening.manage", entityId, warehouseId, ct));
            if (request.Lines?.Any(line => line?.Movement is not null && (line.Movement.UnitCost is not null || line.Movement.CurrencyCode is not null)) == true)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => service.CreateOpeningBatchAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.opening.manage");
        group.MapGet("/legal-entities/{entityId:guid}/opening-stock/batches/by-idempotency-key", async (Guid entityId, string key, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var entityAccess = await AccessAsync(http, subjects, authorizer, "inventory.opening.manage", entityId, ct);
            if (entityAccess is null) return Results.Unauthorized();
            if (!entityAccess.Allowed) return Results.Forbid();
            var batch = await service.GetOpeningBatchByIdempotencyKeyAsync(entityAccess.Tenant, entityId, key, ct);
            if (batch is null)
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Opening batch not found.", extensions: new Dictionary<string, object?> { ["code"] = "inventory.opening_batch_not_found" });
            var scopedAccess = await OpeningBatchAccessAsync(http, service, inventory, subjects, authorizer, "inventory.opening.manage", entityId, batch.Id, ct);
            return await Execute(http, scopedAccess, () => Task.FromResult(batch));
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/opening-stock/batches/{batchId:guid}", async (Guid entityId, Guid batchId, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await OpeningBatchAccessAsync(http, service, inventory, subjects, authorizer, "inventory.opening.manage", entityId, batchId, ct), () => service.GetOpeningBatchAsync(new TenantId(Tenant(http)), entityId, batchId, ct))).RequireModuleRead("inventory");
        group.MapPut("/legal-entities/{entityId:guid}/opening-stock/batches/{batchId:guid}/lines/{lineId:guid}", async (Guid entityId, Guid batchId, Guid lineId, CorrectOpeningStockBatchLineRequest request, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await ProjectReferenceAllowedAsync(http, projects, entityId, request.Movement.ProjectId, ct)) return Results.Forbid();
            var access = await OpeningBatchAccessAsync(http, service, inventory, subjects, authorizer, "inventory.opening.manage", entityId, batchId, ct);
            access = CombineAccess(access, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.opening.manage", entityId, request.Movement.WarehouseId, ct));
            if (request.Movement.UnitCost is not null || request.Movement.CurrencyCode is not null)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => service.CorrectOpeningBatchLineAsync(new TenantId(Tenant(http)), Actor(http), entityId, batchId, lineId, request, Correlation(http), ct));
        }).RequireModuleMutation("inventory", "inventory.opening.manage");
        group.MapPost("/legal-entities/{entityId:guid}/opening-stock/batches/{batchId:guid}/validate", async (Guid entityId, Guid batchId, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await OpeningBatchAccessAsync(http, service, inventory, subjects, authorizer, "inventory.opening.manage", entityId, batchId, ct), () => service.ValidateOpeningBatchAsync(new TenantId(Tenant(http)), Actor(http), entityId, batchId, Correlation(http), ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/opening-stock/batches/{batchId:guid}/post", async (Guid entityId, Guid batchId, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IProjectStatementReader projects, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var tenant = new TenantId(Tenant(http));
            var access = await OpeningBatchAccessAsync(http, service, inventory, subjects, authorizer, "inventory.opening.post", entityId, batchId, ct);
            if (access is { Allowed: true })
            {
                var batch = await service.GetOpeningBatchAsync(tenant, entityId, batchId, ct);
                foreach (var projectId in batch.Lines.Select(line => line.ProjectId).Where(id => id is not null).Distinct())
                    if (!await ProjectReferenceAllowedAsync(http, projects, entityId, projectId, ct)) return Results.Forbid();
                if (await service.OpeningBatchRequiresValuationPermissionAsync(tenant, entityId, batchId, ct))
                    access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            }
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => service.PostOpeningBatchAsync(tenant, Actor(http), entityId, batchId, Correlation(http), Activity(http), ct));
        }).RequireModuleMutation("inventory", "inventory.opening.post");
        group.MapPost("/legal-entities/{entityId:guid}/stock-status/change", async (Guid entityId, ChangeStockStatusRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.stock.status.change", entityId, request.WarehouseId, ct), lifecycle, entityId, () => repository.ChangeStockStatusAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), Activity(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.stock.status.change");
        group.MapPost("/legal-entities/{entityId:guid}/adjustments", async (Guid entityId, AdjustStockRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.adjustment.post", entityId, request.WarehouseId, ct);
            if (request.UnitCost is not null || request.CurrencyCode is not null)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            var canOverrideNegative = await HasPermissionAsync(http, subjects, authorizer, "inventory.stock.negative.override", entityId, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.AdjustAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), Activity(http), ct, canOverrideNegative), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.adjustment.post");
        group.MapPost("/legal-entities/{entityId:guid}/adjustment-requests", async (Guid entityId, CreateAdjustmentRequest request, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.adjustment.create", entityId, request.WarehouseId, ct);
            if (request.UnitCost is not null || request.CurrencyCode is not null)
                access = CombineAccess(access, await AccessAsync(http, subjects, authorizer, "inventory.revaluation.manage", entityId, ct));
            return await ExecuteMutation(http, access, lifecycle, entityId,
                () => repository.CreateAdjustmentRequestAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.adjustment.create");
        group.MapGet("/legal-entities/{entityId:guid}/adjustment-requests", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var permissions = AdjustmentReadPermissions;
            var access = await AccessAnyAsync(http, subjects, authorizer, permissions, entityId, ct);
            if (access is null) return Results.Unauthorized();
            var rows = await repository.ListAdjustmentRequestsAsync(access.Tenant, entityId, limit ?? 200, ct);
            if (access.Allowed) return Results.Ok(rows);
            var visible = new List<AdjustmentRequestView>();
            foreach (var row in rows)
                if (await AnyWarehouseAccessAsync(http, inventory, subjects, authorizer, permissions, entityId, row.WarehouseId, ct) is { Allowed: true })
                    visible.Add(row);
            return Results.Ok(visible);
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/adjustment-requests/{requestId:guid}/approve", async (Guid entityId, Guid requestId, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var tenant = TryGetTenant(http);
            var warehouseId = tenant is null ? null : await repository.GetAdjustmentWarehouseIdAsync(tenant.Value, entityId, requestId, ct);
            var access = warehouseId is null ? null : await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.adjustment.approve", entityId, warehouseId.Value, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.ApproveAdjustmentRequestAsync(new TenantId(Tenant(http)), Actor(http), entityId, requestId, Correlation(http), ct));
        }).RequireModuleMutation("inventory", "inventory.adjustment.approve");
        group.MapPost("/legal-entities/{entityId:guid}/adjustment-requests/{requestId:guid}/post", async (Guid entityId, Guid requestId, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var tenant = TryGetTenant(http);
            var warehouseId = tenant is null ? null : await repository.GetAdjustmentWarehouseIdAsync(tenant.Value, entityId, requestId, ct);
            var access = warehouseId is null ? null : await WarehouseAccessAsync(http, repository, subjects, authorizer, "inventory.adjustment.post", entityId, warehouseId.Value, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.PostAdjustmentRequestAsync(new TenantId(Tenant(http)), Actor(http), entityId, requestId, Correlation(http), Activity(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.adjustment.post");
        group.MapPost("/legal-entities/{entityId:guid}/operations/reverse", async (Guid entityId, ReverseInventoryOperationRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await PersistedWarehouseSetAccessAsync(http, inventory, subjects, authorizer, "inventory.operation.reverse", entityId,
                request.OperationId, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.ReverseOperationAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), Activity(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("inventory", "inventory.operation.reverse");
        group.MapPost("/legal-entities/{entityId:guid}/transfers", async (Guid entityId, CreateTransferRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, CombineAccess(
                await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.create", entityId, request.SourceWarehouseId, ct),
                await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.create", entityId, request.DestinationWarehouseId, ct)), lifecycle, entityId,
                () => repository.CreateTransferAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.transfer.create");
        group.MapGet("/legal-entities/{entityId:guid}/transfers", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var permissions = TransferReadPermissions;
            var access = await AccessAnyAsync(http, subjects, authorizer, permissions, entityId, ct);
            if (access is null) return Results.Unauthorized();
            var rows = await repository.ListTransfersAsync(access.Tenant, entityId, limit ?? 200, ct);
            if (access.Allowed) return Results.Ok(rows);
            var visible = new List<InventoryTransferView>();
            foreach (var row in rows)
            {
                var source = await AnyWarehouseAccessAsync(http, inventory, subjects, authorizer, permissions, entityId, row.SourceWarehouseId, ct);
                var destination = await AnyWarehouseAccessAsync(http, inventory, subjects, authorizer, permissions, entityId, row.DestinationWarehouseId, ct);
                if (source is { Allowed: true } && destination is { Allowed: true }) visible.Add(row);
            }
            return Results.Ok(visible);
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/transfers/{transferId:guid}/ship", async (Guid entityId, Guid transferId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await TransferAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.ship", entityId, transferId, useSourceWarehouse: true, ct), lifecycle, entityId, () => repository.ShipTransferAsync(new TenantId(Tenant(http)), Actor(http), entityId, transferId, Correlation(http), Activity(http), ct))).RequireModuleMutation("inventory", "inventory.transfer.ship");
        group.MapPost("/legal-entities/{entityId:guid}/transfers/{transferId:guid}/receipts", async (Guid entityId, Guid transferId, ReceiveTransferRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await TransferAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.receive", entityId, transferId, useSourceWarehouse: false, ct), lifecycle, entityId, () => repository.ReceiveTransferAsync(new TenantId(Tenant(http)), Actor(http), entityId, transferId, request, Correlation(http), Activity(http), ct))).RequireModuleMutation("inventory", "inventory.transfer.receive");
        group.MapPost("/legal-entities/{entityId:guid}/transfer-documents", async (Guid entityId, CreateTransferDocumentRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, CombineAccess(
                await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.create", entityId, request.SourceWarehouseId, ct),
                await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.create", entityId, request.DestinationWarehouseId, ct)), lifecycle, entityId,
                () => repository.CreateTransferDocumentAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.transfer.create");
        group.MapGet("/legal-entities/{entityId:guid}/transfer-documents/{documentId:guid}", async (Guid entityId, Guid documentId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await TransferDocumentReadAccessAsync(http, inventory, subjects, authorizer, entityId, documentId, ct), () => repository.GetTransferDocumentAsync(new TenantId(Tenant(http)), entityId, documentId, ct))).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/transfer-documents/{documentId:guid}/ship", async (Guid entityId, Guid documentId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await TransferDocumentAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.ship", entityId, documentId, useSourceWarehouse: true, ct), lifecycle, entityId,
                () => repository.ShipTransferDocumentAsync(new TenantId(Tenant(http)), Actor(http), entityId, documentId, Correlation(http), Activity(http), ct))).RequireModuleMutation("inventory", "inventory.transfer.ship");
        group.MapPost("/legal-entities/{entityId:guid}/transfer-documents/{documentId:guid}/lines/{lineId:guid}/receipts", async (Guid entityId, Guid documentId, Guid lineId, ReceiveTransferRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await TransferDocumentLineAccessAsync(http, inventory, subjects, authorizer, "inventory.transfer.receive", entityId, documentId, lineId, ct), lifecycle, entityId,
                () => repository.ReceiveTransferDocumentLineAsync(new TenantId(Tenant(http)), Actor(http), entityId, documentId, lineId, request, Correlation(http), Activity(http), ct))).RequireModuleMutation("inventory", "inventory.transfer.receive");
        group.MapPost("/legal-entities/{entityId:guid}/reservations", async (Guid entityId, ReserveStockRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.reservation.create", entityId, request.WarehouseId, ct), lifecycle, entityId, () => repository.ReserveAsync(new TenantId(Tenant(http)), Actor(http), entityId, request with { SourceModule = "inventory" }, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.reservation.create");
        group.MapGet("/legal-entities/{entityId:guid}/reservations", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var permissions = ReservationReadPermissions;
            var access = await AccessAnyAsync(http, subjects, authorizer, permissions, entityId, ct);
            if (access is null) return Results.Unauthorized();
            var rows = await repository.ListReservationsAsync(access.Tenant, entityId, limit ?? 200, ct);
            if (access.Allowed) return Results.Ok(rows);
            var visible = new List<InventoryReservationView>();
            foreach (var row in rows)
                if (await AnyWarehouseAccessAsync(http, inventory, subjects, authorizer, permissions, entityId, row.WarehouseId, ct) is { Allowed: true })
                    visible.Add(row);
            return Results.Ok(visible);
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/reservations/{reservationId:guid}/release", async (Guid entityId, Guid reservationId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PersistedReservationAccessAsync(http, inventory, subjects, authorizer, "inventory.reservation.release", entityId, reservationId, ct), lifecycle, entityId, async () => { await repository.ReleaseReservationAsync(new TenantId(Tenant(http)), Actor(http), entityId, reservationId, Correlation(http), ct); return true; })).RequireModuleMutation("inventory", "inventory.reservation.release");
        group.MapPost("/legal-entities/{entityId:guid}/reservations/{reservationId:guid}/cancel", async (Guid entityId, Guid reservationId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PersistedReservationAccessAsync(http, inventory, subjects, authorizer, "inventory.reservation.release", entityId, reservationId, ct), lifecycle, entityId, async () => { await repository.CancelReservationAsync(new TenantId(Tenant(http)), Actor(http), entityId, reservationId, Correlation(http), ct); return true; })).RequireModuleMutation("inventory", "inventory.reservation.release");
        group.MapPost("/legal-entities/{entityId:guid}/reservations/expire", async (Guid entityId, int? limit, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await AccessAsync(http, subjects, authorizer, "inventory.reservation.release", entityId, ct), lifecycle, entityId, () => repository.ExpireReservationsAsync(new TenantId(Tenant(http)), entityId, limit ?? 500, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.reservation.release");
        group.MapPost("/legal-entities/{entityId:guid}/reservations/{reservationId:guid}/consume", async (Guid entityId, Guid reservationId, ConfirmStockMovementRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PersistedReservationAccessAsync(http, inventory, subjects, authorizer, "inventory.issue.confirm", entityId, reservationId, ct), lifecycle, entityId, () => repository.ConsumeReservationAsync(new TenantId(Tenant(http)), Actor(http), entityId, reservationId, request with { SourceModule = "inventory" }, Correlation(http), Activity(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.issue.confirm");
        group.MapPost("/legal-entities/{entityId:guid}/counts", async (Guid entityId, CreatePhysicalCountRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await WarehouseAccessAsync(http, inventory, subjects, authorizer, "inventory.count.create", entityId, request.WarehouseId, ct), lifecycle, entityId, () => repository.CreatePhysicalCountAsync(new TenantId(Tenant(http)), Actor(http), entityId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.count.create");
        group.MapGet("/legal-entities/{entityId:guid}/counts", async (Guid entityId, Guid? warehouseId, string? status, int? page, int? pageSize, HttpContext http, InventoryService repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAnyAsync(http, subjects, authorizer, ["inventory.count.create", "inventory.count.enter", "inventory.count.approve", "inventory.count.post", "inventory.stock.read"], entityId, ct), () => repository.GetPhysicalCountsAsync(new TenantId(Tenant(http)), entityId, warehouseId, status, page ?? 1, pageSize ?? 25, ct))).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/counts/{countId:guid}/lines", async (Guid entityId, Guid countId, string? search, int? page, int? pageSize, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await PhysicalCountPermissionsAccessAsync(http, inventory, subjects, authorizer, CountReadPermissions, entityId, countId, ct);
            var revealBlindExpected = (await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.approve", entityId, countId, ct))?.Allowed == true;
            return await Execute(http, access, () => repository.GetPhysicalCountLinesAsync(new TenantId(Tenant(http)), entityId, countId, search, page ?? 1, pageSize ?? 50, ct, revealBlindExpected, Actor(http)));
        }).RequireModuleRead("inventory");
        group.MapGet("/legal-entities/{entityId:guid}/counts/{countId:guid}/variance/export", async (Guid entityId, Guid countId, HttpContext http, InventoryService service, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.approve", entityId, countId, ct);
            var revealBlindExpected = access?.Allowed == true;
            return await ExecuteExport(http, access, stream => service.WritePostedCountVarianceCsvAsync(access!.Tenant, entityId, countId, revealBlindExpected, Actor(http), stream, ct), "inventory-count-variance.csv");
        }).RequireModuleRead("inventory");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/lines", async (Guid entityId, Guid countId, AddCountLineRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.create", entityId, countId, ct), lifecycle, entityId, () => repository.AddPhysicalCountLineAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("inventory", "inventory.count.create");
        group.MapPut("/legal-entities/{entityId:guid}/counts/{countId:guid}/lines/{lineId:guid}", async (Guid entityId, Guid countId, Guid lineId, EnterCountLineRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.enter", entityId, countId, ct), lifecycle, entityId, () => repository.EnterPhysicalCountLineAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, lineId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.count.enter");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/entries", async (Guid entityId, Guid countId, EnterCountLinesBatchRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.enter", entityId, countId, ct), lifecycle, entityId, () => repository.EnterPhysicalCountLinesBatchAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.count.enter");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/scan", async (Guid entityId, Guid countId, EnterPhysicalCountScanRequest request, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.enter", entityId, countId, ct), lifecycle, entityId, () => repository.EnterPhysicalCountScanAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, request, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.count.enter");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/submit", async (Guid entityId, Guid countId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.enter", entityId, countId, ct), lifecycle, entityId, () => repository.SubmitPhysicalCountAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.count.enter");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/approve", async (Guid entityId, Guid countId, HttpContext http, InventoryService repository, InventoryRepository inventory, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
            await ExecuteMutation(http, await PhysicalCountAccessAsync(http, inventory, subjects, authorizer, "inventory.count.approve", entityId, countId, ct), lifecycle, entityId, () => repository.ApprovePhysicalCountAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, Correlation(http), ct))).RequireModuleMutation("inventory", "inventory.count.approve");
        group.MapPost("/legal-entities/{entityId:guid}/counts/{countId:guid}/post", async (Guid entityId, Guid countId, HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await PhysicalCountAccessAsync(http, repository, subjects, authorizer, "inventory.count.post", entityId, countId, ct);
            return await ExecuteMutation(http, access, lifecycle, entityId, () => repository.PostPhysicalCountAsync(new TenantId(Tenant(http)), Actor(http), entityId, countId, RequestIdempotencyKey(http), Correlation(http), Activity(http), ct));
        }).RequireModuleMutation("inventory", "inventory.count.post");
        return app;
    }

    private static Access? CombineAccess(Access? first, Access? second)
    {
        if (first is null || second is null) return null;
        return first with { Allowed = first.Allowed && second.Allowed };
    }

    private static async Task<Access?> OpeningBatchAccessAsync(HttpContext http, InventoryService service,
        InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer,
        string permission, Guid entityId, Guid batchId, CancellationToken ct)
    {
        var access = await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
        if (access is not { Allowed: true }) return access;
        IReadOnlyList<Guid>? warehouses;
        try
        {
            warehouses = await service.GetOpeningBatchWarehouseIdsAsync(access.Tenant, entityId, batchId, ct);
        }
        catch (Entities.InventoryException)
        {
            return access with { Allowed = false };
        }
        if (warehouses is null) return access;
        foreach (var warehouseId in warehouses)
            access = CombineAccess(access, await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, warehouseId, ct));
        return access;
    }

    private static async Task<Access?> TransferAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid entityId, Guid transferId, bool useSourceWarehouse, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouses = await repository.GetTransferWarehouseIdsAsync(tenant.Value, entityId, transferId, ct);
        if (warehouses is null) return await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
        var warehouseId = useSourceWarehouse ? warehouses.Value.SourceWarehouseId : warehouses.Value.DestinationWarehouseId;
        return await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, warehouseId, ct);
    }

    private static async Task<Access?> PhysicalCountAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid entityId, Guid countId, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouseId = await repository.GetPhysicalCountWarehouseIdAsync(tenant.Value, entityId, countId, ct);
        return warehouseId is { } id
            ? await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, id, ct)
            : await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
    }

    private static async Task<Access?> PhysicalCountPermissionsAccessAsync(HttpContext http, InventoryRepository repository,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string[] permissions, Guid entityId, Guid countId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var boundEntity) && boundEntity != entityId)
            return new(new(tenantId), actorId, false);
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        if (subject is null) return null;
        var warehouseId = await repository.GetPhysicalCountWarehouseIdAsync(tenant, entityId, countId, ct);
        var branchId = warehouseId is { } id ? await repository.GetWarehouseBranchAsync(tenant, entityId, id, ct) : null;
        var scope = branchId is { } branch
            ? PermissionScope.ForBranch(tenant, new LegalEntityId(entityId), new BranchId(branch))
            : PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId));
        return new(tenant, actorId, permissions.Any(permission => authorizer.Authorize(subject, permission, scope)));
    }

    private static async Task<Access?> TransferDocumentAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid entityId, Guid documentId, bool useSourceWarehouse, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouses = await repository.GetTransferDocumentWarehouseIdsAsync(tenant.Value, entityId, documentId, ct);
        if (warehouses is null) return await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
        var warehouseId = useSourceWarehouse ? warehouses.Value.SourceWarehouseId : warehouses.Value.DestinationWarehouseId;
        return await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, warehouseId, ct);
    }

    private static async Task<Access?> TransferDocumentLineAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid entityId, Guid documentId, Guid lineId, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var line = await repository.GetTransferDocumentLineWarehouseIdsAsync(tenant.Value, entityId, documentId, lineId, ct);
        return line is { } value
            ? await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, value.DestinationWarehouseId, ct)
            : await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
    }

    private static async Task<Access?> TransferDocumentReadAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, Guid entityId, Guid documentId, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouses = await repository.GetTransferDocumentWarehouseIdsAsync(tenant.Value, entityId, documentId, ct);
        if (warehouses is null)
            return await AccessAnyAsync(http, subjects, authorizer, ["inventory.stock.read", "inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive"], entityId, ct);

        Access? denied = null;
        var permissions = TransferReadPermissions;
        foreach (var warehouseId in new[] { warehouses.Value.SourceWarehouseId, warehouses.Value.DestinationWarehouseId }.Distinct())
        foreach (var permission in permissions)
        {
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, warehouseId, ct);
            if (access is null) continue;
            denied ??= access;
            if (access.Allowed) return access;
        }

        return denied;
    }

    private static TenantId? TryGetTenant(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) ? new TenantId(tenantId) : null;

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var boundEntity) && boundEntity != entityId) return new(new(tenantId), actorId, false);
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return subject is null ? null : new(tenant, actorId, authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId))));
    }

    private static async Task<Access?> AccessAnyAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string[] permissions, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var boundEntity) && boundEntity != entityId) return new(new(tenantId), actorId, false);
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        if (subject is null) return null;
        var scope = PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId));
        var allowed = permissions.Any(p => authorizer.Authorize(subject, p, scope));
        return new(tenant, actorId, allowed);
    }

    private static async Task<Access?> WarehouseAccessAsync(HttpContext http, InventoryRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, Guid warehouseId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var boundEntity) && boundEntity != entityId) return new(new(tenantId), actorId, false);
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        if (subject is null) return null;
        if (!await repository.WarehouseExistsAsync(tenant, entityId, warehouseId, ct))
            return new(tenant, actorId, false);
        var branchId = await repository.GetWarehouseBranchAsync(tenant, entityId, warehouseId, ct);
        var scope = branchId is { } branch ? PermissionScope.ForBranch(tenant, new LegalEntityId(entityId), new BranchId(branch)) : PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId));
        return new(tenant, actorId, authorizer.Authorize(subject, permission, scope));
    }

    private static Task<Access?> WarehouseFilteredReadAccessAsync(HttpContext http, InventoryRepository repository,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId,
        Guid? warehouseId, CancellationToken ct) => warehouseId is { } id
            ? WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, id, ct)
            : AccessAsync(http, subjects, authorizer, permission, entityId, ct);

    private static async Task<Access?> AnyWarehouseAccessAsync(HttpContext http, InventoryRepository repository,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string[] permissions,
        Guid entityId, Guid warehouseId, CancellationToken ct)
    {
        Access? denied = null;
        foreach (var permission in permissions)
        {
            var access = await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, warehouseId, ct);
            if (access is null) continue;
            denied ??= access;
            if (access.Allowed) return access;
        }
        return denied;
    }

    private static async Task<Access?> PersistedReservationAccessAsync(HttpContext http, InventoryRepository repository,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId,
        Guid reservationId, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouseId = await repository.GetReservationWarehouseIdAsync(tenant.Value, entityId, reservationId, ct);
        return warehouseId is { } id
            ? await WarehouseAccessAsync(http, repository, subjects, authorizer, permission, entityId, id, ct)
            : await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
    }

    private static async Task<Access?> PersistedWarehouseSetAccessAsync(HttpContext http, InventoryRepository repository,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId,
        Guid operationId, CancellationToken ct)
    {
        var tenant = TryGetTenant(http);
        if (tenant is null) return null;
        var warehouseIds = await repository.GetOperationWarehouseIdsAsync(tenant.Value, entityId, operationId, ct);
        if (warehouseIds is null || warehouseIds.Count == 0)
            return await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
        Access? access = null;
        foreach (var warehouseId in warehouseIds)
        {
            var warehouseAccess = await WarehouseAccessAsync(http, repository, subjects, authorizer,
                permission, entityId, warehouseId, ct);
            if (warehouseAccess is null) return null;
            access = access is null ? warehouseAccess : CombineAccess(access, warehouseAccess);
        }
        return access;
    }

    private static async Task<IResult> Execute<T>(HttpContext http, Access? access, Func<Task<T>> action, int status = StatusCodes.Status200OK)
    {
        if (access is null) return Results.Unauthorized();
        if (!access.Allowed) return Results.Forbid();
        try
        {
            var result = await action();
            return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, result) : Results.Ok(result);
        }
        catch (Entities.InventoryException exception)
        {
            var code = exception.Code;
            var statusCode = code.Contains("not_found", StringComparison.Ordinal) ? 404 : code.Contains("conflict", StringComparison.Ordinal) || code.Contains("duplicate", StringComparison.Ordinal) ? 409 : 400;
            return Results.Problem(statusCode: statusCode, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });
        }
    }

    private static async Task<IResult> ExecuteExport(HttpContext http, Access? access, Func<Stream, Task> action, string fileName)
    {
        if (access is null) return Results.Unauthorized();
        if (!access.Allowed) return Results.Forbid();
        try
        {
            http.Response.ContentType = "text/csv; charset=utf-8";
            http.Response.Headers["Content-Disposition"] = $"attachment; filename=\"{fileName}\"";
            await action(http.Response.Body);
            return Results.Empty;
        }
        catch (Entities.InventoryException exception)
        {
            if (http.Response.HasStarted) throw;
            var code = exception.Code;
            var status = code == "inventory.export_row_limit_exceeded" ? StatusCodes.Status413PayloadTooLarge
                : code.Contains("not_found", StringComparison.Ordinal) ? StatusCodes.Status404NotFound
                : code.Contains("conflict", StringComparison.Ordinal) ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            return Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });
        }
    }

    private static async Task<IResult> ExecuteMutation<T>(HttpContext http, Access? access, IModuleLifecycleEnforcer lifecycle, Guid entityId, Func<Task<T>> action, int status = StatusCodes.Status200OK)
    {
        if (access is null) return Results.Unauthorized();
        if (!access.Allowed) return Results.Forbid();
        if (!await lifecycle.CanMutateAsync(access.Tenant, "inventory", entityId, http.RequestAborted))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Module is in read-only or wind-down mode. Mutations are prohibited.", extensions: new Dictionary<string, object?> { ["code"] = "module.lifecycle_readonly" });
        }
        try
        {
            var result = await action();
            return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, result) : Results.Ok(result);
        }
        catch (Entities.InventoryException exception)
        {
            var code = exception.Code;
            var statusCode = code.Contains("not_found", StringComparison.Ordinal) ? 404 : code.Contains("conflict", StringComparison.Ordinal) || code.Contains("duplicate", StringComparison.Ordinal) ? 409 : 400;
            return Results.Problem(statusCode: statusCode, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });
        }
    }

    private static Guid Tenant(HttpContext http) => Guid.Parse(http.User.FindFirstValue("tenant_id")!);
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static async Task<bool> ProjectReferenceAllowedAsync(HttpContext http, IProjectStatementReader projects,
        Guid entityId, Guid? projectId, CancellationToken ct)
    {
        if (projectId is null) return true;
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            || (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var boundEntity) && boundEntity != entityId))
            return false;
        return await projects.FindAsync(new TenantId(tenantId), entityId, projectId.Value, actorId, membershipId, ct) is not null;
    }
    private static async Task<bool> HasPermissionAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)) return false;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId)));
    }
    private static async Task<Access?> CostAccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        var access = await AccessAsync(http, subjects, authorizer, permission, entityId, ct);
        if (access is null || !access.Allowed) return access;
        return await HasPermissionAsync(http, subjects, authorizer, "inventory.cost.read", entityId, ct)
            ? access
            : access with { Allowed = false };
    }
    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var value) ? value : Guid.CreateVersion7();
    private static string? Activity(HttpContext http) => System.Diagnostics.Activity.Current?.Id;
    private static string RequestIdempotencyKey(HttpContext http) => http.Request.Headers["Idempotency-Key"].ToString();
    private sealed record Access(TenantId Tenant, Guid Actor, bool Allowed);
}

public sealed class InventoryModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("inventory", "1.0.0", 1, "L2", "module", false, "tenant",
        new(["platform-kernel", "catalog", "finbase"], []),
        new("business_inventory", ["warehouse", "movement_sequence", "location", "product_inventory_profile", "lot", "serial", "inventory_operation", "stock_movement_entry", "stock_balance", "reservation", "reservation_allocation", "reservation_event", "inventory_transfer", "inventory_transfer_document", "inventory_transfer_document_line", "transfer_receipt", "transfer_event", "valuation_entry", "cost_layer", "cost_layer_consumption", "cost_state", "inventory_value_correction", "inventory_value_correction_allocation", "inventory_value_correction_event", "physical_count", "count_line", "inventory_audit", "inventory_policy", "inventory_adjustment_request", "opening_stock_batch", "opening_stock_batch_line", "issue_batch", "issue_batch_line", "receipt_batch", "receipt_batch_line"]),
        ["inventory.stock.read", "inventory.history.read", "inventory.cost.read", "inventory.valuation.read", "inventory.receipt.create", "inventory.receipt.confirm", "inventory.receipt.reverse", "inventory.issue.create", "inventory.issue.confirm", "inventory.issue.reverse", "inventory.stock.negative.override", "inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive", "inventory.transfer.reverse", "inventory.reservation.create", "inventory.reservation.release", "inventory.reservation.override", "inventory.count.create", "inventory.count.enter", "inventory.count.approve", "inventory.count.post", "inventory.adjustment.create", "inventory.adjustment.approve", "inventory.adjustment.post", "inventory.revaluation.manage", "inventory.revaluation.create", "inventory.revaluation.approve", "inventory.warehouse.manage", "inventory.location.manage", "inventory.profile.manage", "inventory.policy.manage", "inventory.traceability.manage", "inventory.opening.manage", "inventory.opening.post", "inventory.reconciliation.read", "inventory.audit.view"],
        new(["inventory.availability", "inventory.reservations", "inventory.receipts", "inventory.receipt-batches", "inventory.issues", "inventory.issue-batches", "inventory.transfers", "inventory.history", "inventory.valuation", "inventory.opening-batches", "inventory.warehouse-picking", "inventory.warehouse-putaway"], ["catalog.product", "catalog.quantity-conversion", "finbase.money", "ledger.semantic-facts", "platform.transaction-coordination", "platform.outbox"]),
        new(["StockReceivedV1", "StockIssuedV1", "StockOpeningPostedV1", "StockTransferredV1", "ReservationCreatedV1", "ReservationReleasedV1", "StockAdjustedV1", "PhysicalCountPostedV1", "InventoryProfileChangedV1", "WarehousePickingPolicyChangedV1", "WarehousePutawayPolicyChangedV1"], []), new(true, "blocked_if_dependents"));
}
