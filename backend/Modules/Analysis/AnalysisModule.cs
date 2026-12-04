using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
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
        services.AddSingleton<IAnalysisDefinitionHandler, CollectionsHygieneDefinitionHandler>();
        services.AddSingleton<IAnalysisDefinitionHandler, SalesIntelligenceDefinitionHandler>();
        services.AddSingleton<AnalysisDefinitionRegistry>();
        services.AddSingleton<AnalysisWorkerRuntimeState>();
        return services;
    }

    public static WebApplication MapAnalysisModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/analysis").WithTags("Analysis").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/definitions", async (HttpContext h, IAuthorizationSubjectStore s, IPermissionAuthorizer a, AnalysisDefinitionRegistry definitions, CancellationToken ct) => await Read(h, s, a, "analysis.catalog.read", null, ct) ? Results.Ok(definitions.Definitions) : Results.Forbid());
        group.MapPost("/runs", async (CreateAnalysisRunRequest request, HttpContext h, AnalysisRepository repository, IAuthorizationSubjectStore s, IPermissionAuthorizer a, IModuleLifecycleEnforcer lifecycle, IConfiguration configuration, CancellationToken ct) =>
        {
            var idempotencyKey = ReadIdempotencyKey(h);
            var validation = ValidateRequest(request, idempotencyKey);
            if (validation is not null) return Problem(400, validation);
            var key = idempotencyKey; if (string.IsNullOrWhiteSpace(key)) return Problem(400, "analysis.idempotency_key_required");
            if (!Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || !Guid.TryParse(h.User.FindFirstValue("membership_id"), out var membership)) return Results.Unauthorized();
            if (!await Read(h, s, a, AnalysisPermissionNames.ForDefinition(request.Code, "analysis.run.create"), request.LegalEntityId, ct, request.BranchId)) return Results.Forbid();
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
        group.MapGet("/runs", async (Guid legalEntityId, string? code, int? pageSize, string? cursor, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, AnalysisDefinitionRegistry definitions, CancellationToken ct) =>
        {
            code = string.IsNullOrWhiteSpace(code) ? null : code;
            if (!string.IsNullOrWhiteSpace(code) && !definitions.Definitions.Any(x => string.Equals(x.Code, code, StringComparison.Ordinal))) return Problem(400, "analysis.definition_not_found");
            var historyPermission = string.IsNullOrWhiteSpace(code) ? "analysis.history.read" : AnalysisPermissionNames.ForDefinition(code, "analysis.history.read");
            if (!await Read(h, s, a, historyPermission, legalEntityId, ct)) return Results.Forbid();
            try { return Results.Ok(await r.ListRunsAsync(Tenant(h), legalEntityId, pageSize ?? 25, cursor, code, ct)); }
            catch (AnalysisException ex) when (ex.Code == "analysis.cursor_invalid") { return Problem(400, ex.Code); }
        });
        group.MapGet("/runs/{runId:guid}", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, CancellationToken ct) => await CanAccessRun(h, r, s, a, runId, "analysis.run.read_own", true, ct) ? (await r.GetRunAsync(Tenant(h), runId, ct) is { } run ? Results.Ok(run) : Results.NotFound()) : Results.Forbid());
        group.MapGet("/runs/{runId:guid}/result", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, CancellationToken ct) => await CanAccessRun(h, r, s, a, runId, "analysis.result.read", false, ct) ? (await r.GetResultAsync(Tenant(h), runId, ct) is { } result ? Results.Ok(result) : Results.NotFound()) : Results.Forbid());
        group.MapGet("/runs/{runId:guid}/evidence", async (Guid runId, int? pageSize, string? cursor, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.evidence.read", false, ct)) return Results.Forbid();
            try { var evidence = await r.ListEvidenceAsync(Tenant(h), runId, pageSize ?? 100, cursor, ct); return evidence is null ? Results.NotFound() : Results.Ok(evidence); }
            catch (AnalysisException ex) when (ex.Code == "analysis.cursor_invalid") { return Problem(400, ex.Code); }
        });
        group.MapGet("/runs/{runId:guid}/recommendations", async (Guid runId, HttpContext h, AnalysisRepository r, IAuthorizationSubjectStore s, IPermissionAuthorizer a, CancellationToken ct) =>
        {
            if (!await CanAccessRun(h, r, s, a, runId, "analysis.recommendation.read", false, ct)) return Results.Forbid();
            var recommendations = await r.ListRecommendationsAsync(Tenant(h), runId, ct);
            return recommendations is null ? Results.NotFound() : Results.Ok(recommendations);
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
            if (!await lifecycle.CanMutateAsync(Tenant(h), "analysis", security.Value.LegalEntityId, ct)) return Results.Forbid();
            if (!Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || !Guid.TryParse(h.User.FindFirstValue("membership_id"), out var membership)) return Results.Unauthorized();
            try { await r.ReviewAsync(Tenant(h), security.Value.LegalEntityId, actor, membership, recommendationId, request, ct); return Results.NoContent(); } catch (AnalysisException ex) { return Problem(409, ex.Code); }
        });
        return app;
    }

    private static TenantId Tenant(HttpContext h) => Guid.TryParse(h.User.FindFirstValue("tenant_id"), out var id) ? new(id) : throw new InvalidOperationException("analysis.tenant_required");
    private static string ReadIdempotencyKey(HttpContext h) => h.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? h.Request.Headers["X-Idempotency-Key"].FirstOrDefault() ?? string.Empty;
    private static string? ValidateRequest(CreateAnalysisRunRequest request, string idempotencyKey)
    {
        if (request.LegalEntityId == Guid.Empty) return "analysis.legal_entity_required";
        if (request.Code is not ("collections-hygiene" or "sales-intelligence")) return "analysis.definition_not_found";
        if (request.BranchId is not null && request.Code != "sales-intelligence") return "analysis.branch_unsupported";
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
        if (permission != "analysis.run.read_own" && await Read(h, store, authorizer, scopedPermission, security.Value.LegalEntityId, ct, security.Value.BranchId)) return true;
        if (!allowHistoryOrOwnerFallback) return false;
        if (await Read(h, store, authorizer, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.history.read"), security.Value.LegalEntityId, ct, security.Value.BranchId)) return true;
        return Guid.TryParse(h.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) && actor == security.Value.RequestedBy && await Read(h, store, authorizer, AnalysisPermissionNames.ForDefinition(security.Value.Code, "analysis.run.read_own"), security.Value.LegalEntityId, ct, security.Value.BranchId);
    }
    private static bool MatchesLegalEntityHeader(HttpContext h, Guid legalEntityId)
    {
        var header = h.Request.Headers["X-Legal-Entity-Id"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(header) || Guid.TryParse(header, out var requested) && requested == legalEntityId;
    }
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
    public ModuleManifest Manifest { get; } = new("analysis", "1.0.0", 1, "L4", "business-module", true, "tenant", new(["platform-kernel", "subledger"], ["directory.party", "invoicing.sales-analysis", "pos.sales-analysis"]), new("business_analysis", ["analysis_definition", "analysis_run", "analysis_job", "analysis_job_attempt", "analysis_result", "analysis_evidence", "analysis_recommendation", "analysis_recommendation_review"]), ["analysis.catalog.read", "analysis.run.create", "analysis.run.read_own", "analysis.history.read", "analysis.result.read", "analysis.evidence.read", "analysis.recommendation.read", "analysis.recommendation.review", "analysis.run.cancel", "analysis.sales-intelligence.run.create", "analysis.sales-intelligence.run.read_own", "analysis.sales-intelligence.history.read", "analysis.sales-intelligence.result.read", "analysis.sales-intelligence.evidence.read", "analysis.sales-intelligence.recommendation.read", "analysis.sales-intelligence.recommendation.review", "analysis.sales-intelligence.run.cancel"], new(["analysis.collections-hygiene", "analysis.sales-intelligence"], ["subledger.collections-analysis", "directory.party", "invoicing.sales-analysis", "pos.sales-analysis"]), new([], []), new(true, "blocked_if_dependents"));
}
