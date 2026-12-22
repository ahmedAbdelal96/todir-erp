using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Compliance.Adapters;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Compliance.Controllers;

public static class ComplianceModuleExtensions
{
    public static IServiceCollection AddComplianceModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IModuleManifestProvider, ComplianceModuleManifestProvider>();
        services.AddSingleton<IComplianceSecretResolver, PlatformComplianceSecretResolver>();
        services.AddHttpClient("eta-identity", client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IEtaAccessTokenProvider, EtaOAuthTokenProvider>();
        services.AddSingleton<IEtaDocumentMappingProfile, UnconfiguredEtaDocumentMappingProfile>();
        services.AddHttpClient<EgyptEtaAdapter>(client => { client.BaseAddress = new Uri("https://api.preprod.invoicing.eta.gov.eg/"); client.Timeout = TimeSpan.FromSeconds(30); });
        services.AddSingleton<IInvoiceComplianceCountryAdapter>(provider => provider.GetRequiredService<EgyptEtaAdapter>());
        services.AddSingleton<IComplianceAdapterRegistry, ComplianceAdapterRegistry>();
        services.AddSingleton<IComplianceDocumentSigner, CadesBesComplianceDocumentSigner>();
        services.AddSingleton<ComplianceService>();
        return services;
    }

    public static WebApplication MapComplianceModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/compliance").WithTags("Compliance").RequireAuthorization().RequireRateLimiting("api");
        group.MapGet("/invoices/{invoiceId:guid}", async (Guid invoiceId, Guid legalEntityId, HttpContext http, ComplianceService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "compliance.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed)
                access = await AuthorizeAsync(http, subjects, authorizer, "invoicing.regulatory_details", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            return Results.Ok(await service.GetAsync(access.Tenant, legalEntityId, invoiceId, ct));
        });
        group.MapPost("/invoices/{invoiceId:guid}/submit", async (Guid invoiceId, Guid legalEntityId, HttpContext http, ComplianceService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "compliance.submit", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.PrepareAndSubmitAsync(access.Tenant, legalEntityId, invoiceId, ct)); }
            catch (ComplianceException error) { return Results.Problem(title: error.Message, statusCode: 422, extensions: new Dictionary<string, object?> { ["code"] = error.Code }); }
        });
        group.MapPost("/invoices/{invoiceId:guid}/reconcile", async (Guid invoiceId, Guid legalEntityId, HttpContext http, ComplianceService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "compliance.reconcile", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try
            {
                var correlation = Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var supplied) ? supplied : Guid.CreateVersion7();
                return Results.Ok(await service.ReconcileAsync(access.Tenant, access.ActorId, access.MembershipId, legalEntityId, invoiceId, correlation, ct));
            }
            catch (ComplianceException error) { return Results.Problem(title: error.Message, statusCode: 422, extensions: new Dictionary<string, object?> { ["code"] = error.Code }); }
        });
        group.MapPost("/invoices/{invoiceId:guid}/cancel", async (Guid invoiceId, Guid legalEntityId, ComplianceCancellationRequest request, HttpContext http, ComplianceService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "compliance.cancel", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try
            {
                var correlation = Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var supplied) ? supplied : Guid.CreateVersion7();
                return Results.Ok(await service.CancelAsync(access.Tenant, access.ActorId, access.MembershipId, legalEntityId, invoiceId, request.Reason, correlation, ct));
            }
            catch (ComplianceException error) { return Results.Problem(title: error.Message, statusCode: 422, extensions: new Dictionary<string, object?> { ["code"] = error.Code }); }
        });
        group.MapPut("/providers/egypt-eta", async (ComplianceConfigurationRequest request, HttpContext http, ComplianceService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "compliance.configure", request.LegalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try
            {
                var correlation = Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var supplied) ? supplied : Guid.CreateVersion7();
                return Results.Ok(await service.ConfigureSandboxAsync(access.Tenant, access.ActorId, access.MembershipId, request, correlation, ct));
            }
            catch (ComplianceException error) { return Results.Problem(title: error.Message, statusCode: 422, extensions: new Dictionary<string, object?> { ["code"] = error.Code }); }
        });
        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid legalEntityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) ||
            !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) ||
            !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.User.FindFirstValue("sub"), out var actorId)) return null;
        var tenant = new TenantId(tenantId);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        if (subject is null) return null;
        var allowed = authorizer.Authorize(subject, permission, Core.Authorization.PermissionScope.ForLegalEntity(tenant, new Shared.Primitives.Identifiers.LegalEntityId(legalEntityId)));
        return new(tenant, allowed, actorId, membershipId);
    }
    private sealed record Access(TenantId Tenant, bool Allowed, Guid ActorId, Guid MembershipId);
}

public sealed class PlatformComplianceSecretResolver(IPlatformProtectedValueResolver protectedValues) : IComplianceSecretResolver
{
    public async ValueTask<string> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken)
    {
        try
        {
            var value = await protectedValues.ResolveAsync(tenantId, legalEntityId, reference, cancellationToken);
            return !string.IsNullOrWhiteSpace(value) ? value : throw new ComplianceException("compliance.secret_unavailable", "A protected provider credential is unavailable.");
        }
        catch (InvalidOperationException)
        { throw new ComplianceException("compliance.secret_reference_invalid", "A protected provider credential reference is invalid."); }
    }
}

public sealed class ComplianceModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("compliance", "1.0.0", 1, "L4", "module", false, "tenant",
        new(["platform-kernel", "invoicing", "tax"], ["platform.files"]),
        new("business_compliance", ["provider_configuration", "document_submission", "submission_attempt", "regulatory_state_history"]),
        ["compliance.read", "compliance.configure", "compliance.submit", "compliance.reconcile", "compliance.cancel", "compliance.audit.view"],
        new(["compliance.invoice-submission", "compliance.regulatory-state", "compliance.country-provider"], ["invoicing.compliance-snapshot", "tax.country-pack", "platform.audit", "platform.outbox", "platform.inbox"]),
        new(["ComplianceStateChangedV1"], ["InvoiceComplianceRequestedV1"]), new(false, "blocked_if_dependents"));
}
