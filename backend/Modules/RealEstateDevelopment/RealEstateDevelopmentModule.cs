using System.Security.Claims;
using Core.Authorization;
using Core.IndustryProfiles;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Modules.RealEstateDevelopment.Services;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment;

public static class RealEstateDevelopmentModuleExtensions
{
    public static IServiceCollection AddRealEstateDevelopmentModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, RealEstateDevelopmentModuleManifestProvider>();
        services.AddSingleton<DevelopmentIdentityRepository>();
        services.AddSingleton<DevelopmentIdentityService>();
        services.AddSingleton<RealEstateDevelopmentRepository>();
        services.AddSingleton<RealEstateDevelopmentService>();
        services.AddSingleton<CollectionRepository>();
        services.AddSingleton<CollectionService>();
        services.AddSingleton<AmendmentRepository>();
        services.AddSingleton<AmendmentService>();
        services.AddSingleton<CommissionRepository>();
        services.AddSingleton<CommissionService>();
        services.AddSingleton<DevelopmentCostRepository>();
        services.AddSingleton<DevelopmentCostService>();
        services.AddSingleton<HandoverRepository>();
        services.AddSingleton<HandoverService>();
        services.AddSingleton<PortfolioService>();
        services.AddSingleton<OpeningRepository>();
        services.AddSingleton<OpeningService>();
        services.AddSingleton<RealEstateForecastSource>();
        services.AddSingleton<Shared.Contracts.Banking.IOwnerCashForecastSource>(provider => provider.GetRequiredService<RealEstateForecastSource>());
        services.AddSingleton<Shared.Contracts.Planning.IPlanningOwnerReconciliationSource>(provider => provider.GetRequiredService<RealEstateForecastSource>());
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

        app.MapRealEstateDevelopmentOperations();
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
        new(["platform-kernel", "directory", "projects", "finbase", "payments", "subledger"], ["crm.real-estate-context", "invoicing.financial-documents"]),
        new("business_real_estate", ["development_identity", "development_identity_operation", "development", "development_project_scope", "property_location", "property_unit", "property_unit_revision", "property_release_event", "property_right", "right_conflict_atom", "property_right_atom", "property_claim", "active_right_slot", "claim_atom", "property_claim_event", "command_operation", "price_list", "price_list_version", "price_rule", "payment_plan_template", "payment_plan_version", "payment_plan_line", "offer", "offer_revision", "inquiry", "reservation", "sale_contract", "sale_contract_revision", "contract_party_role", "issued_obligation", "schedule_event", "contract_amendment", "commission_agreement", "commission_agreement_version", "contract_attribution", "contract_attribution_split", "commission_entitlement", "commission_event", "development_cost_pool", "cost_source_attribution", "cost_allocation_run", "cost_allocation_line", "assigned_collection_right"]),
        ["realestate.development.read", "realestate.development.create", "realestate.development.manage", "realestate.property.read", "realestate.property.manage", "realestate.property.release", "realestate.authority.verify", "realestate.reservation.manage", "realestate.pricing.read", "realestate.pricing.manage", "realestate.price.override", "realestate.offer.manage", "realestate.inquiry.manage", "realestate.contract.read", "realestate.contract.manage", "realestate.commission.read", "realestate.commission.manage", "realestate.cost.read", "realestate.cost.manage", "realestate.cost.allocate"],
        new(["real-estate-development.property-registry", "real-estate-development.rights", "real-estate-development.offers", "real-estate-development.reservations", "real-estate-development.contracts", "real-estate-development.identity-setup", "real-estate-development.commissions", "real-estate-development.cost-allocation"], ["projects.identity-reference", "projects.statement", "directory.party", "payments.payment-read-model", "payments.money-movement", "subledger.open-items", "subledger.application", "invoicing.financial-documents", "finbase.money", "finbase.payment-schedule-calculation", "crm.real-estate-context", "hr.employment", "banking.treasury"]), new([], []), new(true, "blocked_if_dependents"));
}
