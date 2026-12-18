using Core.Authorization;
using Core.IndustryProfiles;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment;

public static class RealEstateDevelopmentModuleExtensions
{
    public static IServiceCollection AddRealEstateDevelopmentModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, RealEstateDevelopmentModuleManifestProvider>();
        services.AddSingleton<DevelopmentIdentityService>();
        services.AddSingleton<IIndustryProfileOwnerSetup>(provider => provider.GetRequiredService<DevelopmentIdentityService>());
        return services;
    }

    public static WebApplication MapRealEstateDevelopmentModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/identities")
            .WithTags("Real Estate Development")
            .RequireAuthorization()
            .RequireRateLimiting("api")
            .AddModuleLifecycleEnforcement();

        group.MapGet("", async (Guid legalEntityId, HttpContext http, DevelopmentIdentityService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var result = await service.ListAsync(access.Tenant, legalEntityId, ct);
            return Results.Ok(result);
        }).RequireModuleRead("real-estate-development", "realestate.development.read");

        group.MapPost("", async (Guid legalEntityId, CreateDevelopmentIdentityRequest request, HttpContext http, DevelopmentIdentityService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.create", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(key)) return Results.Problem(statusCode: 400, title: "realestate.idempotency_key_required", extensions: new Dictionary<string, object?> { ["code"] = "realestate.idempotency_key_required" });
            try
            {
                var result = await service.CreateAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, key, request.DevelopmentCode, request.DisplayName, Correlation(http), ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/identities", result);
            }
            catch (DevelopmentIdentityException exception)
            {
                var status = exception.Code.EndsWith("conflict", StringComparison.Ordinal) ? 409 : 400;
                return Results.Problem(statusCode: status, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
            }
        }).RequireModuleMutation("real-estate-development", "realestate.development.create");

        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid legalEntityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != legalEntityId)
            return new(new TenantId(tenantValue), actorId, membershipId, false);
        var tenant = new TenantId(tenantValue);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return new(tenant, actorId, membershipId, subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId))));
    }

    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var id) ? id : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}

public sealed class RealEstateDevelopmentModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new(
        "real-estate-development", "1.0.0", 1, "L4", "business-module", true, "tenant",
        new(["platform-kernel", "directory"], []),
        new("business_real_estate", ["development_identity", "development_identity_operation"]),
        ["realestate.development.read", "realestate.development.create"],
        new(["real-estate-development.identity-setup"], []), new([], []), new(true, "blocked_if_dependents"));
}

public sealed record CreateDevelopmentIdentityRequest(string DevelopmentCode, string DisplayName);
public sealed record DevelopmentIdentityDto(Guid Id, Guid LegalEntityId, string DevelopmentCode, string DisplayName, string State, Guid CreatedBy, Guid UpdatedBy, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed class DevelopmentIdentityException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
