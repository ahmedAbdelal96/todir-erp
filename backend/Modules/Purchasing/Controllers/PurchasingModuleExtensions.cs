using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Entities;
using Modules.Purchasing.Repositories;
using Modules.Purchasing.Services;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Purchasing;

public static class PurchasingModuleExtensions
{
    public static IServiceCollection AddPurchasingModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, PurchasingModuleManifestProvider>();
        services.AddSingleton<Shared.Contracts.Platform.ITenantExportDatasetContribution, Modules.Purchasing.Repositories.PurchasingTenantExportRepository>();
        services.AddSingleton<Repositories.PurchasingRepository>();
        services.AddSingleton<Repositories.PurchasingOwnerReconciliationSource>();
        services.AddSingleton<Repositories.PurchasingInventoryIntelligenceOwnerSource>();
        services.AddSingleton<Shared.Contracts.Purchasing.IPurchasingInventoryIntelligenceReadSource>(p => p.GetRequiredService<Repositories.PurchasingInventoryIntelligenceOwnerSource>());
        services.AddSingleton<Shared.Contracts.Planning.IPlanningOwnerReconciliationSource>(p => p.GetRequiredService<Repositories.PurchasingOwnerReconciliationSource>());
        services.AddSingleton<PurchasingService>();
        services.AddSingleton<Shared.Contracts.Purchasing.IPurchasingSourceCapabilities>(p => p.GetRequiredService<PurchasingService>());
        services.AddSingleton<Shared.Contracts.Purchasing.IPurchasingFixedAssetCapabilities>(p => p.GetRequiredService<PurchasingService>());
        services.AddSingleton<Shared.Contracts.Purchasing.IPurchasingReadCapabilities>(p => p.GetRequiredService<PurchasingService>());
        services.AddSingleton<Shared.Contracts.Purchasing.IManufacturingSubcontractSourceCapabilities>(p => p.GetRequiredService<PurchasingService>());
        services.AddSingleton<Shared.Contracts.Purchasing.IPurchasingLandedCostCapabilities>(p => p.GetRequiredService<PurchasingService>());
        services.AddSingleton<Shared.Contracts.Quality.IPurchasingQualityDispositionCapabilities, Services.PurchasingQualityDispositionOwner>();
        services.AddSingleton<Shared.Contracts.ManufacturingPlanning.IManufacturingSupplyCapabilities>(p => p.GetRequiredService<PurchasingService>());
        return services;
    }

    public static WebApplication MapPurchasingModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/purchasing").WithTags("Purchasing").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/legal-entities/{entityId:guid}/purchase-orders", async (Guid entityId, Guid? branchId, string? state, string? search, int? page, int? pageSize, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessScopedAsync(http, subjects, authorizer, "purchasing.po.read", entityId, branchId, ct), () => service.ListAsync(Tenant(http), entityId, branchId, state, search, page ?? 1, pageSize ?? 50, ct))).RequireModuleRead("purchasing");
        group.MapGet("/legal-entities/{entityId:guid}/purchase-orders/management-summary", async (Guid entityId, Guid? branchId, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessScopedAsync(http, subjects, authorizer, "purchasing.po.read", entityId, branchId, ct);
            var canReadFinancial = await AccessScopedAsync(http, subjects, authorizer, "purchasing.price.read", entityId, branchId, ct);
            return await Execute(http, access, () => service.GetManagementSummaryAsync(Tenant(http), entityId, branchId,
                canReadFinancial?.Allowed == true, ct));
        }).RequireModuleRead("purchasing");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-requisitions", async (Guid entityId, CreatePurchaseRequisitionRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (request.LegalEntityId != entityId) return Results.BadRequest(new { code = "purchasing.entity_mismatch" });
            return await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.request.create", entityId, ct), () => service.CreateRequisitionAsync(Tenant(http), Actor(http), request, ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("purchasing", "purchasing.request.create");
        group.MapGet("/legal-entities/{entityId:guid}/purchase-requisitions/{id:guid}", async (Guid entityId, Guid id, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.request.read", entityId, ct), () => service.GetRequisitionAsync(Tenant(http), entityId, id, ct))).RequireModuleRead("purchasing");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-requisitions/{id:guid}/submit", async (Guid entityId, Guid id, PurchaseRequisitionCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.request.create", entityId, ct), () => service.SubmitRequisitionAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request, ct))).RequireModuleMutation("purchasing", "purchasing.request.create");
        group.MapGet("/legal-entities/{entityId:guid}/my-work", async (Guid entityId, int? pageSize, DateTimeOffset? before, Guid? beforeId,
            HttpContext http, PurchasingRepository repository, IPlatformApprovalWorkEligibilityCapability eligibility,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var read = await AccessAsync(http, subjects, authorizer, "purchasing.request.read", entityId, ct);
            if (read is null) return Results.Unauthorized();
            if (!read.Allowed) return Results.Forbid();
            var approve = await AccessAsync(http, subjects, authorizer, "purchasing.request.approve", entityId, ct);
            return await ExecuteResponsibility(http, approve, async () =>
            {
                await using var responsibilityReadScope = await eligibility.AcquirePendingWorkReadScopeAsync(
                    Tenant(http), entityId, ct);
                var references = await eligibility.GetEligiblePendingAsync(Tenant(http), Actor(http), Membership(http),
                    entityId, pageSize ?? 25, before, beforeId, cancellationToken: ct);
                return await repository.ListMyWorkAsync(Tenant(http), entityId, references, ct);
            });
        }).RequireModuleRead("purchasing");
        group.MapGet("/legal-entities/{entityId:guid}/my-work/{requisitionId:guid}", async (Guid entityId, Guid requisitionId,
            HttpContext http, PurchasingRepository repository, IPlatformApprovalWorkEligibilityCapability eligibility,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var read = await AccessAsync(http, subjects, authorizer, "purchasing.request.read", entityId, ct);
            if (read is null) return Results.Unauthorized();
            if (!read.Allowed) return Results.Forbid();
            var approve = await AccessAsync(http, subjects, authorizer, "purchasing.request.approve", entityId, ct);
            return await ExecuteResponsibility(http, approve, async () =>
            {
                await using var responsibilityReadScope = await eligibility.AcquirePendingWorkReadScopeAsync(
                    Tenant(http), entityId, ct);
                var references = await eligibility.GetEligiblePendingAsync(Tenant(http), Actor(http), Membership(http),
                    entityId, 1, null, null, requisitionId, ct);
                var page = await repository.ListMyWorkAsync(Tenant(http), entityId, references, ct);
                return page.Items.Count == 0 ? Results.NotFound() : Results.Ok(page.Items[0]);
            });
        }).RequireModuleRead("purchasing");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-requisitions/{id:guid}/approve", async (Guid entityId, Guid id, PurchaseRequisitionCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.request.approve", entityId, ct), () => service.DecideRequisitionAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request, "Approved", ct))).RequireModuleMutation("purchasing", "purchasing.request.approve");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-requisitions/{id:guid}/reject", async (Guid entityId, Guid id, PurchaseRequisitionCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.request.approve", entityId, ct), () => service.DecideRequisitionAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request, "Rejected", ct))).RequireModuleMutation("purchasing", "purchasing.request.approve");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-requisitions/{id:guid}/convert", async (Guid entityId, Guid id, ConvertPurchaseRequisitionRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.create", entityId, ct), () => service.ConvertRequisitionAsync(Tenant(http), Actor(http), entityId, id, request, ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.po.create");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders", async (Guid entityId, CreatePurchaseOrderRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (request.LegalEntityId != entityId) return Results.BadRequest(new { code = "purchasing.entity_mismatch" });
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.po.create", entityId, ct);
            if (access is { Allowed: true } && request.Lines.Any(x => x.UnitPrice is not null) && !await HasPermissionAsync(http, subjects, authorizer, "purchasing.price.override", entityId, ct)) return Results.Forbid();
            var canOverride = access?.Allowed == true && await HasPriceOverride(http, subjects, authorizer, entityId, ct);
            return await Execute(http, access, () => service.CreateAsync(Tenant(http), Actor(http), request, canOverride, Correlation(http), ct), StatusCodes.Status201Created);
        }).RequireModuleMutation("purchasing", "purchasing.po.create");
        group.MapGet("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}", async (Guid entityId, Guid id, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => { var access = await AccessAsync(http, subjects, authorizer, "purchasing.po.read", entityId, ct); var includePrice = await HasPermissionAsync(http, subjects, authorizer, "purchasing.price.read", entityId, ct); var includeInvoiceLinks = await HasPermissionAsync(http, subjects, authorizer, "purchasing.invoice.view_link", entityId, ct); return await Execute(http, access, () => service.GetAsync(Tenant(http), entityId, id, includePrice, ct, includeInvoiceLinks)); }).RequireModuleRead("purchasing");
        group.MapPut("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}", async (Guid entityId, Guid id, UpdatePurchaseOrderRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.po.edit", entityId, ct);
            if (access is { Allowed: true } && request.Lines.Any(x => x.UnitPrice is not null) && !await HasPermissionAsync(http, subjects, authorizer, "purchasing.price.override", entityId, ct)) return Results.Forbid();
            return await Execute(http, access, () => service.UpdateAsync(Tenant(http), Actor(http), entityId, id, request, false, Correlation(http), ct));
        }).RequireModuleMutation("purchasing", "purchasing.po.edit");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/amend", async (Guid entityId, Guid id, UpdatePurchaseOrderRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.amend", entityId, ct), () => service.UpdateAsync(Tenant(http), Actor(http), entityId, id, request, true, Correlation(http), ct, true, "Controlled amendment"))).RequireModuleMutation("purchasing", "purchasing.po.amend");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/approve", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.approve", entityId, ct), () => service.ApproveAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.approve");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/issue", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.create", entityId, ct), () => service.IssueAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.create");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/reject", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.reject", entityId, ct), () => service.RejectAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.reject");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/cancel-remaining", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.cancel", entityId, ct), () => service.CancelAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.cancel");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/close", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.close", entityId, ct), () => service.CloseAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.close");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/close-short", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.close", entityId, ct), () => service.CloseShortAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.po.close");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/receive", async (Guid entityId, Guid id, ReceivePurchaseOrderRequest request, HttpContext http, PurchasingService service, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouseScopes, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await WarehouseReceiptAccessAsync(http, subjects, authorizer, warehouseScopes, request, entityId, ct), () => service.ReceiveAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.receipt.request");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/create-supplier-invoice", async (Guid entityId, Guid id, CreateSupplierInvoiceRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.invoice.create_from_po", entityId, ct), () => service.CreateSupplierInvoiceAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.invoice.create_from_po");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/approve-and-bill", async (Guid entityId, Guid id, ApproveAndBillRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.approve", entityId, ct), () => service.ApproveAndBillAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request.Approval, request.Invoice, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.po.approve");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/receive-and-bill", async (Guid entityId, Guid id, ReceiveAndBillRequest request, HttpContext http, PurchasingService service, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouseScopes, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await WarehouseReceiptAccessAsync(http, subjects, authorizer, warehouseScopes, request.Receipt, entityId, ct), () => service.ReceiveAndBillAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request.Receipt, request.Invoice, Correlation(http), ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.receipt.request");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/match", async (Guid entityId, Guid id, MatchPurchaseOrderRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, request.ApproveException ? "purchasing.match.override" : "purchasing.match.read", entityId, ct), () => service.MatchAsync(Tenant(http), Actor(http), entityId, id, request, Correlation(http), ct))).RequireModuleMutation("purchasing", "purchasing.match.override");
        group.MapGet("/legal-entities/{entityId:guid}/suppliers/{supplierId:guid}/profile", async (Guid entityId, Guid supplierId, HttpContext http, PurchasingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.po.read", entityId, ct), () => repository.GetProfileAsync(Tenant(http), entityId, supplierId, ct))).RequireModuleRead("purchasing");
        group.MapPut("/legal-entities/{entityId:guid}/suppliers/{supplierId:guid}/profile", async (Guid entityId, Guid supplierId, SupplierPurchaseProfileRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.supplier_profile.manage", entityId, ct), () => service.SaveProfileAsync(Tenant(http), Actor(http), request with { LegalEntityId = entityId, SupplierPartyId = supplierId }, ct))).RequireModuleMutation("purchasing", "purchasing.supplier_profile.manage");
        group.MapGet("/legal-entities/{entityId:guid}/settings", async (Guid entityId, HttpContext http, PurchasingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct), () => repository.GetSettingsAsync(Tenant(http), entityId, ct))).RequireModuleRead("purchasing");
        group.MapPut("/legal-entities/{entityId:guid}/settings", async (Guid entityId, PurchaseSettingsRequest request, HttpContext http, PurchasingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct), () => repository.SaveSettingsAsync(Tenant(http), Actor(http), request with { LegalEntityId = entityId }, ct))).RequireModuleMutation("purchasing", "purchasing.settings.manage");
        group.MapGet("/legal-entities/{entityId:guid}/approval-responsibility", async (Guid entityId, HttpContext http, IPlatformApprovalResponsibilityCapability responsibilities, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await ExecuteResponsibility(http, access, () => responsibilities.GetAsync(Tenant(http), entityId, "purchasing", "purchase_requisition", ct));
        }).RequireModuleRead("purchasing");
        group.MapGet("/legal-entities/{entityId:guid}/approval-responsibility/candidates", async (Guid entityId, string? search, int? page, int? pageSize, HttpContext http, IPlatformApprovalResponsibilityCapability responsibilities, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await ExecuteResponsibility(http, access, () => responsibilities.GetCandidatesAsync(Tenant(http), entityId, "purchasing", "purchase_requisition", search, page ?? 1, pageSize ?? 50, ct));
        }).RequireModuleRead("purchasing");
        group.MapGet("/legal-entities/{entityId:guid}/approval-responsibility/history", async (Guid entityId, int? page, int? pageSize, HttpContext http, IPlatformApprovalResponsibilityCapability responsibilities, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await ExecuteResponsibility(http, access, () => responsibilities.GetHistoryAsync(Tenant(http), entityId, "purchasing", "purchase_requisition", page ?? 1, pageSize ?? 20, ct));
        }).RequireModuleRead("purchasing");
        group.MapGet("/legal-entities/{entityId:guid}/approval-responsibility/legacy-pending", async (Guid entityId, int? page, int? pageSize, HttpContext http, PurchasingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await Execute(http, access, () => repository.ListLegacyApprovalRecoveryAsync(Tenant(http), entityId, page ?? 1, pageSize ?? 20, ct));
        }).RequireModuleRead("purchasing");
        group.MapPost("/legal-entities/{entityId:guid}/approval-responsibility/legacy-pending/{id:guid}/recover", async (Guid entityId, Guid id, PurchaseRequisitionCommandRequest request, HttpContext http, PurchasingRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct),
                () => repository.RecoverLegacyApprovalBindingAsync(Tenant(http), Actor(http), Membership(http), entityId, id, request, ct)))
            .RequireModuleMutation("purchasing", "purchasing.settings.manage");
        group.MapPut("/legal-entities/{entityId:guid}/approval-responsibility", async (Guid entityId, SaveApprovalResponsibilityRequest request, HttpContext http, IPlatformApprovalResponsibilityCapability responsibilities, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await ExecuteResponsibility(http, access, async () => await responsibilities.SaveAsync(Tenant(http), Actor(http), Membership(http), entityId, "purchasing", "purchase_requisition", request, Correlation(http).ToString("D"), ct));
        }).RequireModuleMutation("purchasing", "purchasing.settings.manage");
        group.MapPost("/legal-entities/{entityId:guid}/approval-responsibility/revoke", async (Guid entityId, RevokeApprovalResponsibilityRequest request, HttpContext http, IPlatformApprovalResponsibilityCapability responsibilities, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "purchasing.settings.manage", entityId, ct);
            return await ExecuteResponsibility(http, access, async () =>
            {
                await responsibilities.RevokeAsync(Tenant(http), Actor(http), Membership(http), entityId, "purchasing", "purchase_requisition", request.ExpectedVersion, request.Reason, Correlation(http).ToString("D"), ct);
                return Results.NoContent();
            });
        }).RequireModuleMutation("purchasing", "purchasing.settings.manage");
        group.MapPost("/legal-entities/{entityId:guid}/purchase-orders/{id:guid}/returns", async (Guid entityId, Guid id, CreateSupplierReturnRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.return.create", entityId, ct), () => service.CreateReturnAsync(Tenant(http), Actor(http), entityId, id, request, ct), StatusCodes.Status201Created)).RequireModuleMutation("purchasing", "purchasing.return.create");
        group.MapGet("/legal-entities/{entityId:guid}/returns/{id:guid}", async (Guid entityId, Guid id, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.history.read", entityId, ct), () => service.GetReturnAsync(Tenant(http), entityId, id, ct))).RequireModuleRead("purchasing");
        group.MapPost("/legal-entities/{entityId:guid}/returns/{id:guid}/approve", async (Guid entityId, Guid id, PurchaseOrderCommandRequest request, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.return.approve", entityId, ct), () => service.ApproveReturnAsync(Tenant(http), Actor(http), entityId, id, request.Version, ct))).RequireModuleMutation("purchasing", "purchasing.return.approve");
        group.MapPost("/legal-entities/{entityId:guid}/returns/{id:guid}/execute", async (Guid entityId, Guid id, HttpContext http, PurchasingService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, authorizer, "purchasing.return.execute", entityId, ct), () => service.ExecuteReturnAsync(Tenant(http), Actor(http), Membership(http), entityId, id, ct))).RequireModuleMutation("purchasing", "purchasing.return.execute");
        return app;
    }

    private static async Task<IResult> Execute<T>(HttpContext http, Access? access, Func<Task<T>> action, int status = StatusCodes.Status200OK)
    { if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid(); try { var result = await action(); return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, result) : Results.Ok(result); } catch (PurchasingException ex) { var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("stale", StringComparison.Ordinal) || ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("already", StringComparison.Ordinal) ? 409 : 400; return Results.Problem(statusCode: statusCode, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); } catch (Core.Transactions.PlanningBudgetControlException ex) { var statusCode = ex.Code.Contains("insufficient", StringComparison.Ordinal) ? 409 : 400; return Results.Problem(statusCode: statusCode, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); } }
    private static async Task<IResult> ExecuteResponsibility<T>(HttpContext http, Access? access, Func<Task<T>> action)
    {
        if (access is null) return Results.Unauthorized();
        if (!access.Allowed) return Results.Forbid();
        try
        {
            var result = await action();
            return result is IResult httpResult ? httpResult : Results.Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            var code = ex.Message;
            var status = code.EndsWith("denied", StringComparison.Ordinal) ? StatusCodes.Status403Forbidden
                : code.EndsWith("conflict", StringComparison.Ordinal) || code.EndsWith("ambiguous", StringComparison.Ordinal) ? StatusCodes.Status409Conflict
                : code.EndsWith("not_found", StringComparison.Ordinal) ? StatusCodes.Status404NotFound
                : StatusCodes.Status400BadRequest;
            return Results.Problem(statusCode: status, title: "Purchasing responsibility request could not be completed",
                extensions: new Dictionary<string, object?> { ["code"] = code });
        }
    }
    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entity, CancellationToken ct)
    { if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenant) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return null; var subject = await subjects.LoadAsync(new TenantId(tenant), membership, ct); return subject is null ? null : new(new TenantId(tenant), actor, membership, authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(new TenantId(tenant), new LegalEntityId(entity)))); }
    private static async Task<Access?> AccessScopedAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entity, Guid? branch, CancellationToken ct)
    {
        if (branch is null) return await AccessAsync(http, subjects, authorizer, permission, entity, ct);
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenant) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membership) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var bound) && bound != entity) return new(new TenantId(tenant), actor, membership, false);
        var subject = await subjects.LoadAsync(new TenantId(tenant), membership, ct);
        return subject is null ? null : new(new TenantId(tenant), actor, membership, authorizer.Authorize(subject, permission, PermissionScope.ForBranch(new TenantId(tenant), new LegalEntityId(entity), new Shared.Primitives.Identifiers.BranchId(branch.Value))));
    }
    private static async Task<bool> HasPermissionAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entity, CancellationToken ct) => (await AccessAsync(http, subjects, authorizer, permission, entity, ct))?.Allowed == true;
    private static async Task<Access?> WarehouseReceiptAccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities warehouseScopes, ReceivePurchaseOrderRequest request, Guid entity, CancellationToken ct)
    {
        var entityAccess = await AccessAsync(http, subjects, authorizer, "purchasing.receipt.request", entity, ct);
        if (entityAccess is null || !entityAccess.Allowed) return entityAccess;
        var subject = await subjects.LoadAsync(entityAccess.Tenant, entityAccess.MembershipId, ct);
        if (subject is null) return null;
        if (request.Lines is null || request.Lines.Count == 0) return entityAccess;
        foreach (var warehouseId in request.Lines.Select(line => line.WarehouseId).Where(id => id != Guid.Empty).Distinct())
        {
            var scope = await warehouseScopes.GetWarehouseScopeAsync(entityAccess.Tenant.Value, entity, warehouseId, ct);
            if (scope is null) return entityAccess with { Allowed = false };
            var permissionScope = scope.BranchId is { } branch
                ? PermissionScope.ForBranch(entityAccess.Tenant, new LegalEntityId(entity), new BranchId(branch))
                : PermissionScope.ForLegalEntity(entityAccess.Tenant, new LegalEntityId(entity));
            if (!authorizer.Authorize(subject, "inventory.receipt.confirm", permissionScope)) return entityAccess with { Allowed = false };
        }
        return entityAccess;
    }
    private static Task<bool> HasPriceOverride(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, Guid entity, CancellationToken ct) => HasPermissionAsync(http, subjects, authorizer, "purchasing.price.override", entity, ct);
    private static TenantId Tenant(HttpContext http) => new(Guid.Parse(http.User.FindFirstValue("tenant_id")!));
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static Guid Membership(HttpContext http) => Guid.Parse(http.User.FindFirstValue("membership_id")!);
    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-ID"], out var value) ? value : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
    private sealed record ApproveAndBillRequest(PurchaseOrderCommandRequest Approval, CreateSupplierInvoiceRequest Invoice);
    private sealed record ReceiveAndBillRequest(ReceivePurchaseOrderRequest Receipt, CreateSupplierInvoiceRequest Invoice);
}

public sealed class PurchasingModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("purchasing", "1.0.0", 1, "L3", "module", true, "tenant", new(["platform-kernel", "directory", "catalog", "finbase", "pricing", "tax", "invoicing"], ["inventory.receipts", "platform.outbox"]), new("business_purchasing", ["supplier_purchase_profile", "purchase_settings", "purchase_order", "purchase_order_line", "purchase_order_state_history", "purchase_order_approval", "purchase_order_amendment", "purchase_order_invoice_link", "purchase_order_receipt_link", "purchase_order_match_result", "purchase_order_exception", "purchase_requisition", "purchase_requisition_line", "purchase_requisition_approval", "purchase_requisition_conversion", "supplier_return_request", "supplier_return_request_line", "purchase_return_link", "purchase_order_list_projection", "purchase_order_workflow"]), ["purchasing.po.read", "purchasing.po.create", "purchasing.po.edit", "purchasing.po.approve", "purchasing.po.reject", "purchasing.po.amend", "purchasing.po.cancel", "purchasing.po.close", "purchasing.price.read", "purchasing.price.override", "purchasing.request.read", "purchasing.request.create", "purchasing.request.approve", "purchasing.receipt.request", "purchasing.receipt.view", "purchasing.invoice.create_from_po", "purchasing.invoice.view_link", "purchasing.match.read", "purchasing.match.override", "purchasing.supplier_profile.manage", "purchasing.settings.manage", "purchasing.history.read", "purchasing.audit.read", "purchasing.return.create", "purchasing.return.approve", "purchasing.return.execute"], new(["purchasing.purchase-orders", "purchasing.purchase-requisitions", "purchasing.supplier-profile", "purchasing.invoice-source", "purchasing.matching", "purchasing.returns", "purchasing.landed-cost-context"], ["directory.party", "catalog.product-uom", "pricing.batch-resolution", "tax.batch-calculation", "finbase.money", "invoicing.source-draft", "invoicing.correction", "platform.audit", "platform.transaction-coordination", "platform.outbox"]), new(["PurchaseOrderApprovedV1", "PurchaseOrderAmendedV1", "PurchaseOrderCancelledV1", "PurchaseOrderClosedV1", "PurchaseInvoiceRequestedV1", "PurchaseInvoiceLinkedV1", "PurchaseOrderReceiptLinkedV1", "PurchaseMatchEvaluatedV1", "SupplierReturnRequestedV1", "SupplierReturnCompletedV1", "PurchaseRequisitionApprovalRequestedV1"], []), new(false, "blocked_if_dependents"));
}
