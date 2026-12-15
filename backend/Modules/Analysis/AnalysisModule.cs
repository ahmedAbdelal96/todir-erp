using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public static class AnalysisModuleExtensions
{
    public static IServiceCollection AddAnalysisModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, AnalysisModuleManifestProvider>();
        services.AddSingleton<AnalysisRepository>();
        services.AddSingleton<CollectionsHygieneAnalyzer>();
        services.AddSingleton<CommercialSalesAnalyzer>();
        services.AddSingleton<InventoryIntelligenceAnalyzer>();
        services.AddSingleton<IAnalysisDefinitionHandler, CollectionsHygieneDefinitionHandler>();
        services.AddSingleton<IAnalysisDefinitionHandler, SalesIntelligenceDefinitionHandler>();
        services.AddSingleton<IAnalysisDefinitionHandler, InventoryIntelligenceDefinitionHandler>();
        services.AddSingleton<AnalysisDefinitionRegistry>();
        services.AddSingleton<AnalysisWorkerRuntimeState>();
        return services;
    }

    public static WebApplication MapAnalysisModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/analysis").WithTags("Analysis").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/definitions", async (Guid? legalEntityId, Guid? branchId, HttpContext h, IAuthorizationSubjectStore s, IPermissionAuthorizer a, AnalysisDefinitionRegistry definitions, CancellationToken ct) =>
        {
            if (legalEntityId is null && !await Read(h, s, a, "analysis.catalog.read", null, ct)) return Results.Forbid();
            var visible = new List<AnalysisDefinitionDto>();
            foreach (var definition in definitions.Definitions)
            {
                var permission = AnalysisPermissionNames.ForDefinition(definition.Code, "analysis.history.read");
                var entity = legalEntityId;
                if (await Read(h, s, a, permission, entity, ct, branchId) || await Read(h, s, a, AnalysisPermissionNames.ForDefinition(definition.Code, "analysis.run.create"), entity, ct, branchId))
                {
                    if (definition.Code != InventoryIntelligenceAnalyzer.Code || entity is { } scopedEntity && await Read(h, s, a, "inventory.stock.read", scopedEntity, ct, branchId)) visible.Add(definition);
                }
            }
            return Results.Ok(visible);
        });
        group.MapGet("/inventory-intelligence/latest", async (Guid legalEntityId, Guid? branchId, Guid? warehouseId,
            bool? includeFinancialValues, int? expiryHorizonDays, DateOnly? fromDate, DateOnly? toDate,
            HttpContext h, AnalysisRepository repository, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer,
            IModuleLifecycleEnforcer lifecycle, AnalysisDefinitionRegistry definitions,
            IEnumerable<Shared.Contracts.Analysis.IInventoryIntelligenceReadCapability> inventorySources, CancellationToken ct) =>
        {
            if (legalEntityId == Guid.Empty || fromDate is { } from && toDate is { } to && from > to ||
                expiryHorizonDays is < 0 or > 365) return Problem(400, "analysis.inventory_filter_invalid");
            var includeValues = includeFinancialValues == true;
            if (!await Read(h, subjects, authorizer, AnalysisPermissionNames.ForDefinition(InventoryIntelligenceAnalyzer.Code, "analysis.history.read"), legalEntityId, ct, branchId) ||
                !await Read(h, subjects, authorizer, "inventory.stock.read", legalEntityId, ct, branchId)) return Results.Forbid();
            if (includeValues && !await CanReadInventoryValue(h, subjects, authorizer, legalEntityId, ct, branchId)) return Results.Forbid();
            var inventoryAccess = await lifecycle.EvaluateAccessAsync(Tenant(h), "inventory", legalEntityId, false, ct);
            var analysisAccess = await lifecycle.EvaluateAccessAsync(Tenant(h), "analysis", legalEntityId, false, ct);
            if (!inventoryAccess.Allowed || !analysisAccess.Allowed) return Results.Forbid();
            var source = inventorySources.SingleOrDefault();
            if (source is null || !await source.IsScopeValidAsync(Tenant(h), legalEntityId, branchId, warehouseId, ct)) return Results.Forbid();
            var definition = definitions.Definitions.Single(x => x.Code == InventoryIntelligenceAnalyzer.Code);
            var run = await repository.FindLatestInventoryRunAsync(Tenant(h), legalEntityId, branchId, warehouseId,
                includeValues, expiryHorizonDays, fromDate, toDate, definition.Version, ct);
            if (run is null) return Results.NoContent();
            var result = await repository.GetResultAsync(Tenant(h), run.Id, ct);
            if (result is null || !await CanAccessInventoryResultSources(h, repository, subjects, authorizer, lifecycle, run.Id, result, ct)) return Results.Forbid();
            return Results.Ok(run);
        });
        group.MapPost("/runs", async (CreateAnalysisRunRequest request, HttpContext h, AnalysisRepository repository, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, IEnumerable<Shared.Contracts.Analysis.IInventoryIntelligenceReadCapability> inventorySources, ILegalEntityFinancialReadStore legalEntityReadStore, IConfiguration configuration, CancellationToken ct) =>
        {
            var idempotencyKey = ReadIdempotencyKey(h);
            var businessToday = request.Code == InventoryIntelligenceAnalyzer.Code && request.LegalEntityId != Guid.Empty
                ? await AnalysisBusinessCalendar.TodayAsync(legalEntityReadStore, Tenant(h), request.LegalEntityId, ct)
                : (DateOnly?)null;
            var validation = ValidateRequest(request, idempotencyKey, businessToday);
            if (validation is not null) return Problem(400, validation);
            var key = idempotencyKey; if (string.IsNullOrWhiteSpace(key)) return Problem(400, "analysis.idempotency_key_required");
            if (!Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || !Guid.TryParse(h.User.FindFirstValue("membership_id"), out var membership)) return Results.Unauthorized();
            if (!await Read(h, s, a, AnalysisPermissionNames.ForDefinition(request.Code, "analysis.run.create"), request.LegalEntityId, ct, request.BranchId)) return Results.Forbid();
            if (request.Code == InventoryIntelligenceAnalyzer.Code)
            {
                if (!await Read(h, s, a, "inventory.stock.read", request.LegalEntityId, ct, request.BranchId)) return Results.Forbid();
                if (request.IncludeFinancialValues && !await CanReadInventoryValue(h, s, a, request.LegalEntityId, ct, request.BranchId)) return Results.Forbid();
                if (!await lifecycle.CanMutateAsync(Tenant(h), "inventory", request.LegalEntityId, ct)) return Results.Forbid();
                var inventorySource = inventorySources.SingleOrDefault();
                if (inventorySource is null || !await inventorySource.IsScopeValidAsync(Tenant(h), request.LegalEntityId, request.BranchId, request.WarehouseId, ct)) return Results.Forbid();
            }
            var hash = AnalysisRepository.Hash(request);
            try
            {
                var existing = await repository.FindExistingRunAsync(Tenant(h), request, key.Trim(), hash, actor, membership, ct);
                if (existing is { } recovered)
                {
                    var readDecision = await lifecycle.EvaluateAccessAsync(Tenant(h), "analysis", request.LegalEntityId, false, ct);
                    if (!readDecision.Allowed) return Results.Forbid();
                    return Results.Accepted($"/api/v1/analysis/runs/{recovered.RunId:D}", new { runId = recovered.RunId, existing = true, status = recovered.Status });
                }
                if (!configuration.GetValue("TODIR_ANALYSIS_SUBMISSIONS_ENABLED", true)) return Problem(503, "analysis.processing_paused");
                if (!await lifecycle.CanMutateAsync(Tenant(h), "analysis", request.LegalEntityId, ct)) return Results.Forbid();
                var definition = await repository.EnsureDefinitionAsync(Tenant(h), request.Code, ct); var maxPending = Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_MAX_PENDING_RUNS", 1000), 1, 10_000); var created = await repository.CreateRunAsync(Tenant(h), request, key.Trim(), hash, definition, actor, membership, ct, maxPending); return Results.Accepted($"/api/v1/analysis/runs/{created.RunId:D}", new { runId = created.RunId, existing = created.Existing, status = created.Status });
            }
            catch (AnalysisException ex) { return Problem(ex.Code switch { "analysis.idempotency_conflict" => 409, "analysis.admission_capacity" => 503, _ => 400 }, ex.Code); }
        });
        group.MapGet("/runs", async (Guid legalEntityId, Guid? branchId, string? code, int? pageSize, string? cursor, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, AnalysisDefinitionRegistry definitions, CancellationToken ct) =>
        {
            code = string.IsNullOrWhiteSpace(code) ? null : code;
            if (!string.IsNullOrWhiteSpace(code) && !definitions.Definitions.Any(x => string.Equals(x.Code, code, StringComparison.Ordinal))) return Problem(400, "analysis.definition_not_found");
            var historyPermission = string.IsNullOrWhiteSpace(code) ? "analysis.history.read" : AnalysisPermissionNames.ForDefinition(code, "analysis.history.read");
            if (!await Read(h, s, a, historyPermission, legalEntityId, ct, branchId)) return Results.Forbid();
            if (code == InventoryIntelligenceAnalyzer.Code && !await Read(h, s, a, "inventory.stock.read", legalEntityId, ct, branchId)) return Results.Forbid();
            try
            {
                var page = await r.ListRunsAsync(Tenant(h), legalEntityId, pageSize ?? 25, cursor, code, branchId, ct);
                if (code == InventoryIntelligenceAnalyzer.Code)
                {
                    var visible = new List<AnalysisRunDto>(page.Items.Count);
                    foreach (var item in page.Items)
                    {
                        var result = item.Status == "Completed" ? await r.GetResultAsync(Tenant(h), item.Id, ct) : null;
                        if (result is null || await CanAccessInventoryResultSources(h, r, s, a, lifecycle, item.Id, result, ct)) visible.Add(item);
                    }
                    page = page with { Items = visible };
                }
                return Results.Ok(page);
            }
            catch (AnalysisException ex) when (ex.Code == "analysis.cursor_invalid") { return Problem(400, ex.Code); }
        });
        group.MapGet("/runs/{runId:guid}", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s,
            IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.run.read_own", true, ct)) return Results.Forbid();
            var run = await r.GetRunAsync(Tenant(h), runId, ct);
            if (run is null) return Results.NotFound();
            if (run.Code == InventoryIntelligenceAnalyzer.Code && run.Status == "Completed")
            {
                var result = await r.GetResultAsync(Tenant(h), runId, ct);
                if (result is null || !await CanAccessInventoryResultSources(h, r, s, a, lifecycle, runId, result, ct)) return Results.Forbid();
                if (run.IncludeFinancialValues && !await CanReadInventoryValue(h, s, a, run.LegalEntityId, ct, run.BranchId))
                    run = run with { IncludeFinancialValues = false };
            }
            return Results.Ok(run);
        });
        group.MapGet("/runs/{runId:guid}/result", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.result.read", false, ct)) return Results.Forbid();
            var result = await r.GetResultAsync(Tenant(h), runId, ct);
            if (result is null) return Results.NotFound();
            var run = await r.GetRunAsync(Tenant(h), runId, ct);
            if (!await CanAccessInventoryResultSources(h, r, s, a, lifecycle, runId, result, ct)) return Results.Forbid();
            if (result.Code == InventoryIntelligenceAnalyzer.Code && run is { } scopedRun && !await CanReadInventoryValue(h, s, a, scopedRun.LegalEntityId, ct, scopedRun.BranchId))
                result = RedactInventoryValue(result);
            return Results.Ok(result);
        });
        group.MapGet("/runs/{runId:guid}/evidence", async (Guid runId, int? pageSize, string? cursor, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.evidence.read", false, ct)) return Results.Forbid();
            var result = await r.GetResultAsync(Tenant(h), runId, ct);
            if (result is null) return Results.NotFound();
            if (!await CanAccessInventoryResultSources(h, r, s, a, lifecycle, runId, result, ct)) return Results.Forbid();
            try
            {
                var evidence = await r.ListEvidenceAsync(Tenant(h), runId, pageSize ?? 100, cursor, ct);
                if (evidence is null) return Results.NotFound();
                var security = await r.GetRunSecurityAsync(Tenant(h), runId, ct);
                if (security is { } scoped && scoped.Code == InventoryIntelligenceAnalyzer.Code
                    && !await CanReadInventoryValue(h, s, a, scoped.LegalEntityId, ct, scoped.BranchId))
                    evidence = evidence with { Items = evidence.Items.Select(RedactInventoryEvidence).ToArray() };
                return Results.Ok(evidence);
            }
            catch (AnalysisException ex) when (ex.Code == "analysis.cursor_invalid") { return Problem(400, ex.Code); }
        });
        group.MapGet("/runs/{runId:guid}/recommendations", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.recommendation.read", false, ct)) return Results.Forbid();
            var result = await r.GetResultAsync(Tenant(h), runId, ct);
            if (result is null) return Results.NotFound();
            if (!await CanAccessInventoryResultSources(h, r, s, a, lifecycle, runId, result, ct)) return Results.Forbid();
            var security = await r.GetRunSecurityAsync(Tenant(h), runId, ct);
            var recommendations = await r.ListRecommendationsAsync(Tenant(h), runId, ct);
            if (recommendations is null) return Results.NotFound();
            if (security is { } scoped && scoped.Code == InventoryIntelligenceAnalyzer.Code && !await CanReadInventoryValue(h, s, a, scoped.LegalEntityId, ct, scoped.BranchId))
                recommendations = recommendations.Select(x => x with { Amount = null, Currency = null }).ToArray();
            return Results.Ok(recommendations);
        });
        group.MapPost("/runs/{runId:guid}/cancel", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var security = await r.GetRunSecurityAsync(Tenant(h), runId, ct);
            if (security is null || !MatchesLegalEntityHeader(h, security.Value.LegalEntityId) || !await Read(h, s, a, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.run.cancel"), security.Value.LegalEntityId, ct, security.Value.BranchId)) return Results.Forbid();
            if (!await lifecycle.CanMutateAsync(Tenant(h), "analysis", security.Value.LegalEntityId, ct)) return Results.Forbid();
            if (!Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor != security.Value.RequestedBy && !await Read(h, s, a, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.history.read"), security.Value.LegalEntityId, ct, security.Value.BranchId)) return Results.Forbid();
            return await r.CancelAsync(Tenant(h), runId, ct) ? Results.Accepted($"/api/v1/analysis/runs/{runId:D}", new { runId, status = "CancellationRequested" }) : Results.NotFound();
        });
        group.MapPost("/recommendations/{recommendationId:guid}/review", async (Guid recommendationId, ReviewRecommendationRequest request, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var security = await r.GetRecommendationSecurityAsync(Tenant(h), recommendationId, ct);
            if (security is null || !MatchesLegalEntityHeader(h, security.Value.LegalEntityId) || security.Value.RunStatus != "Completed" || !await Read(h, s, a, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.recommendation.review"), security.Value.LegalEntityId, ct, security.Value.BranchId)) return Results.Forbid();
            var result = await r.GetResultAsync(Tenant(h), security.Value.RunId, ct);
            if (result is null || !await CanAccessInventoryResultSources(h, r, s, a, lifecycle, security.Value.RunId, result, ct)) return Results.Forbid();
            if (!await lifecycle.CanMutateAsync(Tenant(h), "analysis", security.Value.LegalEntityId, ct)) return Results.Forbid();
            if (!Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || !Guid.TryParse(h.User.FindFirstValue("membership_id"), out var membership)) return Results.Unauthorized();
            try { await r.ReviewAsync(Tenant(h), security.Value.LegalEntityId, actor, membership, recommendationId, request, ct); return Results.NoContent(); } catch (AnalysisException ex) { return Problem(409, ex.Code); }
        });
        return app;
    }

    private static TenantId Tenant(HttpContext h) => Guid.TryParse(h.User.FindFirstValue("tenant_id"), out var id) ? new(id) : throw new InvalidOperationException("analysis.tenant_required");
    private static string ReadIdempotencyKey(HttpContext h) => h.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? h.Request.Headers["X-Idempotency-Key"].FirstOrDefault() ?? string.Empty;
    private static string? ValidateRequest(CreateAnalysisRunRequest request, string idempotencyKey, DateOnly? inventoryBusinessToday = null)
    {
        if (request.LegalEntityId == Guid.Empty) return "analysis.legal_entity_required";
        if (request.Code is not ("collections-hygiene" or "sales-intelligence" or "inventory-intelligence")) return "analysis.definition_not_found";
        if (request.BranchId is not null && request.Code is not ("sales-intelligence" or "inventory-intelligence")) return "analysis.branch_unsupported";
        if (request.WarehouseId is not null && request.Code != "inventory-intelligence") return "analysis.warehouse_filter_unsupported";
        if (request.Code == "inventory-intelligence")
        {
            var today = inventoryBusinessToday ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (request.AsOfDate is { } inventoryAsOf && inventoryAsOf != today) return "analysis.inventory_historical_snapshot_unsupported";
            if (request.FromDate is { } inventoryFrom && request.ToDate is { } inventoryTo && (inventoryFrom > inventoryTo || inventoryTo > today || inventoryTo.DayNumber - inventoryFrom.DayNumber > 365)) return "analysis.inventory_period_invalid";
            if (request.ExpiryHorizonDays is < 0 or > 365) return "analysis.expiry_horizon_invalid";
        }
        else if (request.WarehouseId is not null || request.ExpiryHorizonDays is not null || request.IncludeFinancialValues) return "analysis.inventory_filter_unsupported";
        if (request.Code == "sales-intelligence" && request.PartyIds is { Count: > 0 }) return "analysis.sales_party_filter_unsupported";
        if (request.Code == "sales-intelligence" && request.DateBasis != "DocumentDate") return "analysis.sales_date_basis_invalid";
        if (request.PartyIds is { Count: > 500 }) return "analysis.party_filter_too_large";
        if (request.PageSize is < 1 or > 500) return "analysis.page_size_invalid";
        if (request.Code == "collections-hygiene" && request.AsOfDate is { } asOfDate && asOfDate != DateOnly.FromDateTime(DateTime.UtcNow)) return "analysis.historical_cutoff_unsupported";
        if (idempotencyKey.Length > 200) return "analysis.idempotency_key_too_long";
        return null;
    }
    private static async Task<bool> CanAccessRun(HttpContext h, AnalysisRepository repository, IAuthorizationSubjectStore store, IPermissionAuthorizer authorizer, Guid runId, string permission, bool allowHistoryOrOwnerFallback, CancellationToken ct)
    {
        var security = await repository.GetRunSecurityAsync(Tenant(h), runId, ct); if (security is null) return false;
        if (!MatchesLegalEntityHeader(h, security.Value.LegalEntityId)) return false;
        var scopedPermission = AnalysisPermissionNames.ForDefinition(security.Value.Code, permission);
        if (security.Value.Code == InventoryIntelligenceAnalyzer.Code && !await Read(h, store, authorizer, "inventory.stock.read", security.Value.LegalEntityId, ct, security.Value.BranchId)) return false;
        if (permission != "analysis.run.read_own" && await Read(h, store, authorizer, scopedPermission, security.Value.LegalEntityId, ct, security.Value.BranchId)) return true;
        if (!allowHistoryOrOwnerFallback) return false;
        if (await Read(h, store, authorizer, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.history.read"), security.Value.LegalEntityId, ct, security.Value.BranchId)) return true;
        return Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) && actor == security.Value.RequestedBy && await Read(h, store, authorizer, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.run.read_own"), security.Value.LegalEntityId, ct, security.Value.BranchId);
    }
    private static async Task<bool> CanAccessInventoryResultSources(HttpContext h, AnalysisRepository repository,
        IAuthorizationSubjectStore store, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle,
        Guid runId, AnalysisResultDto result, CancellationToken ct)
    {
        if (result.Code != InventoryIntelligenceAnalyzer.Code) return true;
        var security = await repository.GetRunSecurityAsync(Tenant(h), runId, ct);
        if (security is not { } scoped) return false;
        if ((result.SourceMetadata ?? []).Any(x => x.SourceId is not ("inventory.stock-snapshot" or "sales.confirmed-demand" or
                "manufacturing.production-material-demand" or "purchasing.open-purchase-orders"))) return false;
        var sourceModules = (result.SourceMetadata ?? []).Select(x => x.SourceId switch
            {
                "sales.confirmed-demand" => (Module: "sales", Permissions: (IReadOnlyList<string>)["sales.order.read"]),
                "manufacturing.production-material-demand" => (Module: "manufacturing", Permissions: (IReadOnlyList<string>)["manufacturing.production.read", "manufacturing.material.read"]),
                "purchasing.open-purchase-orders" => (Module: "purchasing", Permissions: (IReadOnlyList<string>)["purchasing.po.read"]),
                _ => (Module: string.Empty, Permissions: (IReadOnlyList<string>)Array.Empty<string>())
            }).Where(x => x.Module.Length > 0).GroupBy(x => x.Module, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToArray();
        foreach (var source in sourceModules)
        {
            var access = await lifecycle.EvaluateAccessAsync(Tenant(h), source.Module, scoped.LegalEntityId, false, ct);
            if (!access.Allowed) return false;
            var readable = false;
            foreach (var permission in source.Permissions)
                readable |= await Read(h, store, authorizer, permission, scoped.LegalEntityId, ct, scoped.BranchId);
            if (!readable) return false;
        }
        return true;
    }
    private static bool MatchesLegalEntityHeader(HttpContext h, Guid legalEntityId)
    {
        var header = h.Request.Headers["X-Legal-Entity-Id"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(header) || Guid.TryParse(header, out var requested) && requested == legalEntityId;
    }
    private static async Task<bool> CanReadInventoryValue(HttpContext h, IAuthorizationSubjectStore store, IPermissionAuthorizer authorizer,
        Guid entityId, CancellationToken ct, Guid? branchId = null)
        => await Read(h, store, authorizer, "analysis.inventory-intelligence.value.read", entityId, ct, branchId)
           && await Read(h, store, authorizer, "inventory.cost.read", entityId, ct, branchId)
           && await Read(h, store, authorizer, "inventory.valuation.read", entityId, ct, branchId);

    private static AnalysisResultDto RedactInventoryValue(AnalysisResultDto result)
    {
        string[] financialMetrics = ["carrying-value", "carrying-value-by-product", "observed-value-share", "category.carrying-value"];
        return result with
        {
            Metrics = result.Metrics.Where(x => !financialMetrics.Contains(x.Code, StringComparer.Ordinal)).ToArray(),
            Inventory = result.Inventory is null ? null : result.Inventory with
            {
                Metrics = result.Inventory.Metrics.Where(x => !financialMetrics.Contains(x.Code, StringComparer.Ordinal)).ToArray(),
                Projections = result.Inventory.Projections is null ? null : result.Inventory.Projections with
                {
                    Summary = result.Inventory.Projections.Summary with
                    {
                        CarryingValueByCurrency = [],
                        NonmovingCarryingValueByCurrency = []
                    },
                    Movement = result.Inventory.Projections.Movement.Select(x => x with { CarryingValue = null, CurrencyCode = null }).ToArray(),
                    ProductValues = [],
                    CategoryValues = []
                },
                IncludeFinancialValues = false,
                SuppressedMetrics = result.Inventory.SuppressedMetrics.Contains("carrying_value", StringComparer.Ordinal)
                    ? result.Inventory.SuppressedMetrics
                    : result.Inventory.SuppressedMetrics.Append("carrying_value").ToArray()
            }
        };
    }

    private static AnalysisEvidenceDto RedactInventoryEvidence(AnalysisEvidenceDto evidence)
        => evidence with { Currency = string.Empty, OpenAmount = 0m, TransactionAmount = null, TransactionCurrency = null };
    private static async Task<bool> Read(HttpContext h, IAuthorizationSubjectStore store, IPermissionAuthorizer authorizer, string permission, Guid? entity, CancellationToken ct, Guid? branchId = null)
    {
        if (!Guid.TryParse(h.User.FindFirstValue("tenant_id"), out var tenant) || !Guid.TryParse(h.User.FindFirstValue("membership_id"), out var membership)) return false;
        var subject = await store.LoadAsync(new TenantId(tenant), membership, ct); if (subject is null) return false;
        if (entity is not { } e) return authorizer.Authorize(subject, permission, PermissionScope.ForTenant(new TenantId(tenant)));
        return branchId is { } branch
            ? authorizer.Authorize(subject, permission, PermissionScope.ForBranch(new TenantId(tenant), new LegalEntityId(e), new BranchId(branch)))
            : authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(new TenantId(tenant), new LegalEntityId(e)));
    }
    private static IResult Problem(int status, string code) => Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });
}

public sealed class AnalysisModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("analysis", "1.0.0", 1, "L4", "business-module", true, "tenant", new(["platform-kernel", "subledger"], ["directory.party", "invoicing.sales-analysis", "pos.sales-analysis", "inventory.intelligence-read", "catalog.product-read", "purchasing.open-supply-read", "sales.confirmed-demand-read", "manufacturing.material-demand-read"]), new("business_analysis", ["analysis_definition", "analysis_run", "analysis_inventory_run_intent", "analysis_job", "analysis_job_attempt", "analysis_result", "analysis_evidence", "analysis_recommendation", "analysis_recommendation_review"]), ["analysis.catalog.read", "analysis.run.create", "analysis.run.read_own", "analysis.history.read", "analysis.result.read", "analysis.evidence.read", "analysis.recommendation.read", "analysis.recommendation.review", "analysis.run.cancel", "analysis.sales-intelligence.run.create", "analysis.sales-intelligence.run.read_own", "analysis.sales-intelligence.history.read", "analysis.sales-intelligence.result.read", "analysis.sales-intelligence.evidence.read", "analysis.sales-intelligence.recommendation.read", "analysis.sales-intelligence.recommendation.review", "analysis.sales-intelligence.run.cancel", "analysis.inventory-intelligence.run.create", "analysis.inventory-intelligence.run.read_own", "analysis.inventory-intelligence.history.read", "analysis.inventory-intelligence.result.read", "analysis.inventory-intelligence.evidence.read", "analysis.inventory-intelligence.recommendation.read", "analysis.inventory-intelligence.recommendation.review", "analysis.inventory-intelligence.run.cancel", "analysis.inventory-intelligence.value.read"], new(["analysis.collections-hygiene", "analysis.sales-intelligence", "analysis.inventory-intelligence"], ["subledger.collections-analysis", "directory.party", "invoicing.sales-analysis", "pos.sales-analysis", "inventory.intelligence-read", "catalog.product-read", "purchasing.open-supply-read", "sales.confirmed-demand-read", "manufacturing.material-demand-read"]), new([], []), new(true, "blocked_if_dependents"));
}
