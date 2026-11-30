using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Modules.Support.Repositories;
using Shared.Primitives.Identifiers;

namespace Modules.Support;

public static class SupportModuleExtensions
{
    public static IServiceCollection AddSupportModule(this IServiceCollection services) { services.AddSingleton<IModuleManifestProvider, SupportModuleManifestProvider>(); services.AddSingleton<SupportRepository>(); return services; }

    public static WebApplication MapSupportModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/support").WithTags("Customer Support").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/cases", async (SupportCaseStatus? status, int? page, int? pageSize, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListAsync(Tenant(http), status, page ?? 1, pageSize ?? 25, ct)));
        group.MapGet("/cases/{caseId:guid}", async (Guid caseId, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetAsync(Tenant(http), caseId, ct), true));
        group.MapPost("/cases", async (CreateSupportCaseRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.create", ct), () => repo.CreateAsync(Tenant(http), Actor(http), request, http.Request.Headers["Idempotency-Key"].ToString(), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/reply", async (Guid caseId, AddSupportMessageRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.reply", ct), () => repo.AddMessageAsync(Tenant(http), Actor(http), caseId, SupportMessageVisibility.Customer, request.Text, http.Request.Headers["Idempotency-Key"].ToString(), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/internal-notes", async (Guid caseId, AddSupportMessageRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.internal_note", ct), () => repo.AddMessageAsync(Tenant(http), Actor(http), caseId, SupportMessageVisibility.Internal, request.Text, http.Request.Headers["Idempotency-Key"].ToString(), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/status", async (Guid caseId, ChangeSupportStatusRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, request.Status == SupportCaseStatus.Closed ? "support.case.close" : request.Status == SupportCaseStatus.Resolved ? "support.case.resolve" : "support.case.edit", ct), () => repo.ChangeStatusAsync(Tenant(http), Actor(http), caseId, request.Status, request.Reason, ct)));
        group.MapPost("/cases/{caseId:guid}/assignment", async (Guid caseId, AssignSupportCaseRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.AssignAsync(Tenant(http), Actor(http), caseId, request.AgentId, request.Reason, ct)));
        return app;
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, string permission, CancellationToken ct) { if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null; var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, auth.Authorize(subject, permission, PermissionScope.ForTenant(tenant))); }
    private static async Task<IResult> Execute<T>(HttpContext http, Access? access, Func<Task<T>> action, bool nullAsNotFound = false, int status = StatusCodes.Status200OK) { if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid(); try { var value = await action(); if (nullAsNotFound && value is null) return Results.NotFound(); return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, value) : Results.Ok(value); } catch (SupportException ex) { var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("transition", StringComparison.Ordinal) ? 409 : 400; return Results.Problem(statusCode: statusCode, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); } }
    private static TenantId Tenant(HttpContext http) => new(Guid.Parse(http.User.FindFirstValue("tenant_id")!));
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private sealed record Access(TenantId Tenant, Guid ActorId, bool Allowed);
}

public sealed class SupportModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("support", "1.0.0", 1, "L4", "business-module", true, "tenant", new(["platform-kernel", "directory"], ["platform.files", "service.requests", "quality.issues", "crm.leads"]), new("business_support", ["support_case", "support_conversation", "support_message", "support_case_assignment", "support_case_state_history", "support_business_calendar", "support_sla_policy_version", "support_case_sla", "support_case_sla_pause", "support_team", "support_queue", "support_queue_member", "support_agent_presence", "support_routing_rule_version", "support_case_routing_decision"]), ["support.case.read", "support.case.create", "support.case.edit", "support.case.assign", "support.case.reply", "support.case.internal_note", "support.case.resolve", "support.case.close", "support.settings.manage", "support.analytics.read"], new(["support.cases", "support.conversations", "support.customer-context"], ["directory.party", "platform.communication", "platform.files", "service.requests", "quality.issues", "crm.leads"]), new(["SupportCaseCreatedV1", "SupportMessageAddedV1", "SupportCaseResolvedV1"], ["CommunicationInboundAcceptedV1", "ServiceRequestUpdatedV1", "QualityIssueUpdatedV1"]), new(true, "blocked_if_dependents"));
}
