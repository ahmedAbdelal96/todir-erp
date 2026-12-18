using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Authorization;
using Core.IndustryProfiles;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public static class ConstructionModuleExtensions
{
    public static IServiceCollection AddConstructionModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, ConstructionModuleManifestProvider>();
        services.AddSingleton<ConstructionSiteService>();
        services.AddSingleton<IIndustryProfileOwnerSetup>(provider => provider.GetRequiredService<ConstructionSiteService>());
        return services;
    }

    public static WebApplication MapConstructionModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}/sites")
            .WithTags("Construction")
            .RequireAuthorization()
            .RequireRateLimiting("api")
            .AddModuleLifecycleEnforcement();

        group.MapGet("", async (Guid legalEntityId, HttpContext http, ConstructionSiteService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "construction.site.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            return Results.Ok(await service.ListAsync(access.Tenant, legalEntityId, ct));
        }).RequireModuleRead("construction", "construction.site.read");

        group.MapPost("", async (Guid legalEntityId, CreateConstructionSiteRequest request, HttpContext http, ConstructionSiteService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "construction.site.create", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(key)) return Results.Problem(statusCode: 400, title: "construction.idempotency_key_required", extensions: new Dictionary<string, object?> { ["code"] = "construction.idempotency_key_required" });
            try
            {
                var result = await service.CreateAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, key, request, Correlation(http), ct);
                return Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{result.Id:D}", result);
            }
            catch (ConstructionSiteException exception)
            {
                var status = exception.Code.EndsWith("conflict", StringComparison.Ordinal) ? 409 : exception.Code.EndsWith("not_found", StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode: status, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
            }
        }).RequireModuleMutation("construction", "construction.site.create");
        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != entityId)
            return new(new TenantId(tenantValue), actorId, membershipId, false);
        var tenant = new TenantId(tenantValue);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return new(tenant, actorId, membershipId, subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId))));
    }

    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var id) ? id : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}

public sealed class ConstructionModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new(
        "construction", "1.0.0", 1, "L4", "business-module", true, "tenant",
        new(["platform-kernel", "projects", "directory", "catalog", "finbase", "purchasing", "inventory", "expenses", "payments", "invoicing", "subledger", "ledger", "tax"], []),
        new("business_construction", ["construction_site", "construction_site_operation"]),
        ["construction.site.read", "construction.site.create"],
        new(["construction.site-context"], ["projects.identity-reference"]), new([], []), new(true, "blocked_if_dependents"));
}

public sealed record CreateConstructionSiteRequest(Guid ProjectId, string SiteCode, string DisplayName);
public sealed record ConstructionSiteDto(Guid Id, Guid LegalEntityId, Guid ProjectId, string SiteCode, string DisplayName, string State, Guid CreatedBy, Guid UpdatedBy, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed class ConstructionSiteException(string code) : Exception(code) { public string Code { get; } = code; }
