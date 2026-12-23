using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Modules.Support.Repositories;
using Shared.Contracts.Ai;
using Shared.Primitives.Identifiers;

namespace Modules.Support;

public static class SupportModuleExtensions
{
    public static IServiceCollection AddSupportModule(this IServiceCollection services) { services.AddSingleton<IModuleManifestProvider, SupportModuleManifestProvider>(); services.AddSingleton<SupportRepository>(); services.AddSingleton<SupportOperationalRepository>(); services.AddSingleton<SupportScheduledWorkRepository>(); services.AddSingleton<SupportPortalRepository>(); services.AddSingleton<SupportAnalyticsRepository>(); services.AddSingleton<SupportLegacyImportRepository>(); services.AddSingleton<Shared.Contracts.Support.ISupportControlPlaneReadCapability, SupportControlPlaneReadCapability>(); return services; }

    public static WebApplication MapSupportModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/support").WithTags("Customer Support").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/portal/context", async (HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.GetPortalContextAsync(Tenant(http), id, ct)));
        group.MapGet("/portal/cases", async (int? page, int? pageSize, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.ListCasesAsync(Tenant(http), id, page ?? 1, pageSize ?? 25, ct)));
        group.MapGet("/portal/cases/{caseId:guid}", async (Guid caseId, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.GetCaseAsync(Tenant(http), id, caseId, ct), true));
        group.MapPost("/portal/cases", async (CreatePortalCaseRequest request, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.CreateCaseAsync(Tenant(http), id, request, Idempotency(http), ct), false, StatusCodes.Status201Created));
        group.MapPost("/portal/cases/{caseId:guid}/reply", async (Guid caseId, AddSupportMessageRequest request, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.ReplyAsync(Tenant(http), id, caseId, request.Text, Idempotency(http), ct), false, StatusCodes.Status201Created));
        group.MapPost("/portal/cases/{caseId:guid}/attachments", async (Guid caseId, AttachPortalFileRequest request, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.AttachReadyFileAsync(Tenant(http), id, caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/portal/cases/{caseId:guid}/attachments/upload-intents", async (Guid caseId, CreatePortalAttachmentUploadIntentRequest request, HttpContext http, SupportPortalRepository repo, CancellationToken ct) =>
        {
            var identityId = await PortalIdentityAsync(http, repo, ct);
            if (identityId is null || !TryActorAndMembership(http, out var actorId, out var membershipId)) return Results.Forbid();
            try
            {
                var intent = await repo.CreateAttachmentUploadIntentAsync(Tenant(http), actorId, membershipId, identityId.Value, caseId, request, ct);
                return Results.Created(http.Request.Path, intent);
            }
            catch (Shared.Contracts.Platform.PlatformFileStorageUnavailableException)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "platform.files_storage_unavailable");
            }
            catch (Core.Services.PlatformFileContentRejectedException ex)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: ex.ReasonCode, extensions: new Dictionary<string, object?> { ["code"] = ex.ReasonCode });
            }
            catch (SupportException ex)
            {
                return PortalSupportError(ex);
            }
        });
        group.MapPost("/portal/cases/{caseId:guid}/attachments/uploads/{fileRef:guid}/complete", async (Guid caseId, Guid fileRef, HttpContext http, SupportPortalRepository repo, CancellationToken ct) =>
        {
            var identityId = await PortalIdentityAsync(http, repo, ct);
            if (identityId is null || !TryActorAndMembership(http, out var actorId, out var membershipId)) return Results.Forbid();
            try
            {
                var completion = await repo.CompleteAttachmentUploadAsync(Tenant(http), actorId, membershipId, identityId.Value, caseId, fileRef, ct);
                return Results.Ok(completion);
            }
            catch (Shared.Contracts.Platform.PlatformFileStorageUnavailableException)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "platform.files_storage_unavailable");
            }
            catch (SupportException ex)
            {
                return PortalSupportError(ex);
            }
        });
        group.MapGet("/portal/cases/{caseId:guid}/attachments/{fileId:guid}", async (Guid caseId, Guid fileId, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.GetAttachmentAsync(Tenant(http), id, caseId, fileId, ct), true));
        group.MapPost("/portal/cases/{caseId:guid}/csat", async (Guid caseId, PortalCsatRequest request, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), id => repo.SubmitCsatAsync(Tenant(http), id, caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapGet("/portal/knowledge/search", async (string? query, string? locale, HttpContext http, SupportPortalRepository repo, CancellationToken ct) => await PortalExecute(http, await PortalIdentityAsync(http, repo, ct), _ => repo.SearchPublicKnowledgeAsync(Tenant(http), query ?? string.Empty, locale, ct)));
        group.MapPost("/portal/access-scopes", async (GrantPortalAccessScopeRequest request, HttpContext http, SupportPortalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.GrantAccessScopeAsync(Tenant(http), Actor(http), request, ct), false, StatusCodes.Status201Created));
        group.MapGet("/cases/{caseId:guid}/privacy/export", async (Guid caseId, HttpContext http, SupportPortalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.privacy.manage", ct), () => repo.ExportCaseAsync(Tenant(http), Actor(http), caseId, ct), true));
        group.MapPost("/cases/{caseId:guid}/privacy/legal-hold", async (Guid caseId, SupportLegalHoldRequest request, HttpContext http, SupportPortalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.privacy.manage", ct), async () => { await repo.SetLegalHoldAsync(Tenant(http), Actor(http), caseId, request, ct); return new { caseId, request.Enabled }; }));
        group.MapPost("/cases/{caseId:guid}/privacy/redact", async (Guid caseId, SupportRedactionRequest request, HttpContext http, SupportPortalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.privacy.manage", ct), async () => { await repo.RedactAsync(Tenant(http), Actor(http), caseId, request, ct); return new { caseId, redacted = true }; }));
        group.MapGet("/cases", async (SupportCaseStatus? status, Guid? customerPartyId, string? search, string? perspective, Guid? agentId, int? page, int? pageSize, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListAsync(Tenant(http), status, page ?? 1, pageSize ?? 25, ct, customerPartyId, search, perspective, string.Equals(perspective, "mine", StringComparison.OrdinalIgnoreCase) ? Actor(http) : agentId ?? Actor(http))));
        group.MapGet("/cases/{caseId:guid}", async (Guid caseId, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetAsync(Tenant(http), caseId, ct), true));
        group.MapPost("/cases", async (CreateSupportCaseRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.create", ct), () => repo.CreateAsync(Tenant(http), Actor(http), request, Idempotency(http), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/reply", async (Guid caseId, AddSupportMessageRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.reply", ct), () => repo.AddMessageAsync(Tenant(http), Actor(http), caseId, SupportMessageVisibility.Customer, request.Text, Idempotency(http), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/internal-notes", async (Guid caseId, AddSupportMessageRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.internal_note", ct), () => repo.AddMessageAsync(Tenant(http), Actor(http), caseId, SupportMessageVisibility.Internal, request.Text, Idempotency(http), ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/status", async (Guid caseId, ChangeSupportStatusRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, request.Status == SupportCaseStatus.Closed ? "support.case.close" : request.Status == SupportCaseStatus.Resolved ? "support.case.resolve" : "support.case.edit", ct), () => repo.ChangeStatusAsync(Tenant(http), Actor(http), caseId, request, ct)));
        group.MapPost("/cases/{caseId:guid}/triage", async (Guid caseId, TriageSupportCaseRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.TriageAsync(Tenant(http), Actor(http), caseId, request, ct)));
        group.MapPost("/cases/{caseId:guid}/assignment", async (Guid caseId, AssignSupportCaseRequest request, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.AssignAsync(Tenant(http), Actor(http), caseId, request.AgentId, request.Reason, ct)));
        group.MapPost("/cases/{caseId:guid}/claim", async (Guid caseId, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.ClaimAsync(Tenant(http), Actor(http), caseId, "agent_claim", ct)));
        group.MapPost("/cases/{caseId:guid}/references", async (Guid caseId, AddCaseReferenceRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.AddReferenceAsync(Tenant(http), Actor(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/phone-interactions", async (Guid caseId, AddPhoneInteractionRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.AddPhoneInteractionAsync(Tenant(http), Actor(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/handoffs", async (Guid caseId, CreateSupportHandoffRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.CreateHandoffAsync(Tenant(http), Actor(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/handoffs/{handoffId:guid}/status", async (Guid handoffId, UpdateSupportHandoffRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.UpdateHandoffAsync(Tenant(http), handoffId, request, ct)));
        group.MapPost("/handoffs/{handoffId:guid}/execute", async (Guid handoffId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.ExecuteHandoffAsync(Tenant(http), Actor(http), handoffId, ct)));
        group.MapPost("/cases/{caseId:guid}/escalations", async (Guid caseId, CreateSupportEscalationRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.CreateEscalationAsync(Tenant(http), Actor(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/escalations/{escalationId:guid}/status", async (Guid escalationId, UpdateSupportEscalationRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.UpdateEscalationAsync(Tenant(http), escalationId, request, ct)));
        group.MapPost("/routing/preview", async (PreviewSupportRoutingRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.PreviewRoutingAsync(Tenant(http), request, ct)));
        group.MapPost("/cases/{caseId:guid}/route", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.RouteAsync(Tenant(http), Actor(http), caseId, null, ct)));
        group.MapGet("/work/mine", async (Guid legalEntityId, int? pageSize, string? cursor, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await EntityAccessAsync(http, subjects, auth, "support.case.read", legalEntityId, ct), () => repo.GetMyWorkAsync(Tenant(http), Actor(http), legalEntityId, pageSize, cursor, ct)));
        group.MapGet("/queues/{queueId:guid}/work/read", async (Guid queueId, Guid legalEntityId, int? pageSize, string? cursor, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await EntityAccessAsync(http, subjects, auth, "support.case.read", legalEntityId, ct), () => repo.GetQueueWorkPageAsync(Tenant(http), Actor(http), legalEntityId, queueId, pageSize, cursor, ct)));
        group.MapGet("/queues/mine", async (Guid legalEntityId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await EntityAccessAsync(http, subjects, auth, "support.case.read", legalEntityId, ct), () => repo.ListMyWorkQueuesAsync(Tenant(http), Actor(http), legalEntityId, ct)));
        group.MapGet("/queues", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListQueuesAsync(Tenant(http), ct)));
        group.MapGet("/queues/{queueId:guid}/work", async (Guid queueId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetQueueWorkAsync(Tenant(http), queueId, ct)));
        group.MapPost("/queues/{queueId:guid}/assign-next", async (Guid queueId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.AssignNextAsync(Tenant(http), Actor(http), queueId, ct)));
        group.MapPost("/agents/me/presence", async (SetSupportPresenceRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.assign", ct), () => repo.SetPresenceAsync(Tenant(http), Actor(http), request, ct)));
        group.MapPost("/cases/{caseId:guid}/csat", async (Guid caseId, SubmitCsatRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.reply", ct), () => repo.SubmitCsatAsync(Tenant(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/cases/{caseId:guid}/merge", async (Guid caseId, MergeSupportCaseRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.MergeAsync(Tenant(http), Actor(http), caseId, request, ct)));
        group.MapPost("/cases/{caseId:guid}/split", async (Guid caseId, SplitSupportCaseRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.create", ct), () => repo.SplitAsync(Tenant(http), Actor(http), caseId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/external-identities/resolve", async (ResolveExternalIdentityRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.create", ct), () => repo.ResolveExternalIdentityAsync(Tenant(http), request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/external-identities/{identityId:guid}/link", async (Guid identityId, LinkExternalIdentityRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.LinkExternalIdentityAsync(Tenant(http), Actor(http), identityId, request, ct)));
        group.MapGet("/knowledge/search", async (string? query, string? locale, bool? publicOnly, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.SearchKnowledgeAsync(Tenant(http), query ?? string.Empty, locale, publicOnly == true, ct)));
        group.MapPost("/knowledge/articles", async (CreateKnowledgeArticleRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.CreateKnowledgeArticleAsync(Tenant(http), Actor(http), request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/knowledge/articles/{articleId:guid}/versions", async (Guid articleId, CreateKnowledgeVersionRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.CreateKnowledgeVersionAsync(Tenant(http), Actor(http), articleId, request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/knowledge/versions/{versionId:guid}/review", async (Guid versionId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.TransitionKnowledgeVersionAsync(Tenant(http), Actor(http), versionId, "InReview", ct)));
        group.MapPost("/knowledge/versions/{versionId:guid}/publish", async (Guid versionId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.TransitionKnowledgeVersionAsync(Tenant(http), Actor(http), versionId, "Published", ct)));
        group.MapPost("/knowledge/versions/{versionId:guid}/retire", async (Guid versionId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.TransitionKnowledgeVersionAsync(Tenant(http), Actor(http), versionId, "Retired", ct)));
        group.MapPost("/knowledge/templates", async (CreateReplyTemplateRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.CreateReplyTemplateAsync(Tenant(http), Actor(http), request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/known-issues", async (CreateKnownIssueRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.CreateKnownIssueAsync(Tenant(http), Actor(http), request, ct), false, StatusCodes.Status201Created));
        group.MapPost("/known-issues/{issueId:guid}/status", async (Guid issueId, UpdateKnownIssueRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.UpdateKnownIssueAsync(Tenant(http), issueId, request, ct)));
        group.MapPost("/cases/{caseId:guid}/sla/ensure", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.edit", ct), () => repo.EnsureSlaAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/sla", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetSlaAsync(Tenant(http), caseId, ct), true));
        group.MapGet("/sla/at-risk", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.analytics.read", ct), () => repo.ListSlaAtRiskAsync(Tenant(http), ct)));
        group.MapPost("/sla/monitor", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.sla.monitor", ct), () => repo.MonitorSlaAsync(Tenant(http), Actor(http), ct)));
        group.MapPost("/cases/{caseId:guid}/sla/override", async (Guid caseId, SupportSlaOverrideRequest request, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.sla.override", ct), () => repo.OverrideSlaAsync(Tenant(http), Actor(http), caseId, request, ct)));
        group.MapGet("/reports/summary", async (DateTimeOffset? from, DateTimeOffset? to, Guid? queueId, string? categoryCode, SupportCaseStatus? status, HttpContext http, SupportAnalyticsRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.reports.read", ct), () => repo.GetSummaryAsync(Tenant(http), new(from ?? DateTimeOffset.UtcNow.AddDays(-30), to ?? DateTimeOffset.UtcNow, queueId, categoryCode, status), ct)));
        group.MapGet("/reports/{metricCode}/cases", async (string metricCode, DateTimeOffset? from, DateTimeOffset? to, Guid? queueId, string? categoryCode, SupportCaseStatus? status, int? page, int? pageSize, HttpContext http, SupportAnalyticsRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.reports.read", ct), () => repo.DrillThroughAsync(Tenant(http), metricCode, new(from ?? DateTimeOffset.UtcNow.AddDays(-30), to ?? DateTimeOffset.UtcNow, queueId, categoryCode, status), page ?? 1, pageSize ?? 25, ct)));
        group.MapPost("/imports/legacy/preview", async (SupportLegacyImportRequest request, HttpContext http, SupportLegacyImportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.import", ct), () => repo.PreviewAsync(Tenant(http), Actor(http), request, ct)));
        group.MapPost("/imports/legacy/{batchId:guid}/validate", async (Guid batchId, HttpContext http, SupportLegacyImportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.import", ct), () => repo.ValidateAsync(Tenant(http), batchId, ct)));
        group.MapPost("/imports/legacy/{batchId:guid}/commit", async (Guid batchId, HttpContext http, SupportLegacyImportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.import", ct), () => repo.CommitAsync(Tenant(http), Actor(http), batchId, ct)));
        group.MapPost("/imports/legacy/{batchId:guid}/replay", async (Guid batchId, HttpContext http, SupportLegacyImportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.import", ct), () => repo.ReplayAsync(Tenant(http), Actor(http), batchId, ct)));
        group.MapGet("/imports/legacy/{batchId:guid}/reconciliation", async (Guid batchId, HttpContext http, SupportLegacyImportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.import", ct), () => repo.GetReconciliationAsync(Tenant(http), batchId, ct)));
        group.MapGet("/cases/{caseId:guid}/references", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListReferencesAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/phone-interactions", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListPhoneInteractionsAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/handoffs", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListHandoffsAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/escalations", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListEscalationsAsync(Tenant(http), caseId, ct)));
        group.MapGet("/escalations", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.analytics.read", ct), () => repo.ListEscalationsAsync(Tenant(http), null, ct)));
        group.MapGet("/cases/{caseId:guid}/history", async (Guid caseId, HttpContext http, SupportRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListHistoryAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/relations", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListRelationsAsync(Tenant(http), caseId, ct)));
        group.MapGet("/cases/{caseId:guid}/csat", async (Guid caseId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetCsatAsync(Tenant(http), caseId, ct)));
        group.MapGet("/categories", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListCategoriesAsync(Tenant(http), ct)));
        group.MapGet("/knowledge/templates", async (string? locale, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListReplyTemplatesAsync(Tenant(http), locale, ct)));
        group.MapGet("/known-issues", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListKnownIssuesAsync(Tenant(http), ct)));
        group.MapGet("/knowledge/articles", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListKnowledgeArticlesAdminAsync(Tenant(http), ct)));
        group.MapGet("/knowledge/articles/{articleId:guid}/versions", async (Guid articleId, HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.ListKnowledgeVersionsAsync(Tenant(http), articleId, ct)));
        group.MapGet("/agents/me/presence", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.GetPresenceAsync(Tenant(http), Actor(http), ct)));
        group.MapGet("/external-identities", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListExternalIdentitiesAsync(Tenant(http), ct)));
        group.MapGet("/portal/access-scopes", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.settings.manage", ct), () => repo.ListPortalAccessScopesAsync(Tenant(http), ct)));
        group.MapGet("/sla/policies", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListSlaPoliciesAsync(Tenant(http), ct)));
        group.MapGet("/routing/rules", async (HttpContext http, SupportOperationalRepository repo, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) => await Execute(http, await AccessAsync(http, subjects, auth, "support.case.read", ct), () => repo.ListRoutingRulesAsync(Tenant(http), ct)));
        group.MapPost("/cases/{caseId:guid}/ai/{tool}", async (Guid caseId, string tool, SupportAiAssistRequest? request, HttpContext http, SupportRepository repo, SupportOperationalRepository opRepo, IAiToolLayer ai, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, CancellationToken ct) =>
        {
            var perm = tool is "draft-reply" ? "support.case.reply" : tool is "handoff-summary" ? "support.case.edit" : "support.case.read";
            var access = await AccessAsync(http, subjects, auth, perm, ct);
            return await Execute(http, access, async () =>
            {
                var details = await repo.GetAsync(access!.Tenant, caseId, ct) ?? throw new SupportException("support.case_not_found");
                var kb = await opRepo.SearchKnowledgeAsync(access.Tenant, details.Case.Subject, null, false, ct);
                var knownIssues = await opRepo.ListKnownIssuesAsync(access.Tenant, ct);
                var sources = new List<AiSourceDocument>
                {
                    new(details.Case.Id.ToString("D"), AiSourceKind.Case, details.Case.Subject, $"{details.Case.Number} {details.Case.Subject}", AiSourceAudience.Internal, true, true)
                };
                foreach (var msg in details.Messages.TakeLast(10))
                {
                    sources.Add(new(msg.Id.ToString("D"), AiSourceKind.Conversation, msg.AuthorType, msg.Text, msg.Visibility == SupportMessageVisibility.Internal ? AiSourceAudience.Internal : AiSourceAudience.Customer, true, true));
                }
                foreach (var article in kb.Take(5))
                {
                    sources.Add(new(article.Id.ToString("D"), AiSourceKind.KnowledgeArticle, article.Title, article.Title, AiSourceAudience.Customer, true, true));
                }
                foreach (var ki in knownIssues.Take(5))
                {
                    sources.Add(new(ki.Id.ToString("D"), AiSourceKind.KnownIssue, ki.Title, $"{ki.Code}: {ki.Description} {ki.Workaround}", AiSourceAudience.Internal, true, true));
                }
                var aiAuth = new AiAuthorizationContext(true, true, true, true, perm == "support.case.reply" || auth.Authorize(await subjects.LoadAsync(access.Tenant, Guid.Parse(http.User.FindFirstValue("membership_id")!), ct) ?? throw new SupportException("support.unauthorized"), "support.case.reply", PermissionScope.ForTenant(access.Tenant)), true, true, true, true);
                var aiReq = new AiToolRequest(access.Tenant, access.ActorId, request?.DraftInput ?? details.Case.Subject, sources, aiAuth, tool == "draft-reply", request?.TargetLanguage, caseId.ToString("D"));
                object result = tool switch
                {
                    "summarize" => await ai.SummarizeAsync(aiReq, ct),
                    "classify" => await ai.ClassifyAsync(aiReq, ct),
                    "draft-reply" => await ai.DraftReplyAsync(aiReq, ct),
                    "translate" => await ai.SuggestTranslationAsync(aiReq, ct),
                    "duplicates" => await ai.SuggestDuplicatesAsync(aiReq, ct),
                    "known-issues" => await ai.SuggestKnownIssuesAsync(aiReq, ct),
                    "handoff-summary" => await ai.SummarizeHandoffAsync(aiReq, ct),
                    _ => throw new SupportException("support.ai_tool_unknown")
                };
                return result;
            });
        });
        return app;
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, string permission, CancellationToken ct) { if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null; var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, auth.Authorize(subject, permission, PermissionScope.ForTenant(tenant))); }
    private static async Task<Access?> EntityAccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer auth, string permission, Guid legalEntityId, CancellationToken ct) { if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || legalEntityId == Guid.Empty) return null; var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, auth.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new(legalEntityId)))); }
    private static async Task<IResult> Execute<T>(HttpContext http, Access? access, Func<Task<T>> action, bool nullAsNotFound = false, int status = StatusCodes.Status200OK) { if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid(); try { var value = await action(); if (nullAsNotFound && value is null) return Results.NotFound(); return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, value) : Results.Ok(value); } catch (SupportException ex) { var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("transition", StringComparison.Ordinal) ? 409 : ex.Code.Contains("denied", StringComparison.Ordinal) || ex.Code.Contains("unauthorized", StringComparison.Ordinal) ? 403 : 400; return Results.Problem(statusCode: statusCode, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); } }
    private static async Task<IResult> PortalExecute<T>(HttpContext http, Guid? externalIdentityId, Func<Guid, Task<T>> action, bool nullAsNotFound = false, int status = StatusCodes.Status200OK) { if (externalIdentityId is null) return Results.Forbid(); try { var value = await action(externalIdentityId.Value); if (nullAsNotFound && value is null) return Results.NotFound(); return status == StatusCodes.Status201Created ? Results.Created(http.Request.Path, value) : Results.Ok(value); } catch (SupportException ex) { var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("transition", StringComparison.Ordinal) ? 409 : ex.Code.Contains("denied", StringComparison.Ordinal) || ex.Code.Contains("unauthorized", StringComparison.Ordinal) ? 403 : 400; return Results.Problem(statusCode: statusCode, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); } }
    private static async Task<Guid?> PortalIdentityAsync(HttpContext http, SupportPortalRepository repo, CancellationToken ct)
    {
        foreach (var type in new[] { "external_identity_id", "portal_identity_id" })
            if (Guid.TryParse(http.User.FindFirstValue(type), out var claimValue)) return claimValue;
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId)) return null;
        var actorId = Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedActor) ? parsedActor : (Guid?)null;
        var email = http.User.FindFirstValue(ClaimTypes.Email) ?? http.User.FindFirstValue("email") ?? http.User.FindFirstValue("preferred_username");
        return await repo.ResolvePortalIdentityAsync(new TenantId(tenantId), actorId, email, ct);
    }
    private static string Idempotency(HttpContext http)
    {
        var direct = http.Request.Headers["Idempotency-Key"].ToString();
        return string.IsNullOrWhiteSpace(direct) ? http.Request.Headers["X-Idempotency-Key"].ToString() : direct;
    }
    private static IResult PortalSupportError(SupportException ex)
    {
        var statusCode = ex.Code.Contains("not_found", StringComparison.Ordinal) ? 404 : ex.Code.Contains("conflict", StringComparison.Ordinal) || ex.Code.Contains("transition", StringComparison.Ordinal) ? 409 : ex.Code.Contains("denied", StringComparison.Ordinal) || ex.Code.Contains("unauthorized", StringComparison.Ordinal) ? 403 : 400;
        return Results.Problem(statusCode: statusCode, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
    }
    private static bool TryActorAndMembership(HttpContext http, out Guid actorId, out Guid membershipId)
    {
        actorId = Guid.Empty;
        membershipId = Guid.Empty;
        return Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out actorId)
            && Guid.TryParse(http.User.FindFirstValue("membership_id"), out membershipId)
            && actorId != Guid.Empty
            && membershipId != Guid.Empty;
    }
    private static TenantId Tenant(HttpContext http) => new(Guid.Parse(http.User.FindFirstValue("tenant_id")!));
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private sealed record Access(TenantId Tenant, Guid ActorId, bool Allowed);
}

/// <summary>Restricts seller-side support reads to customer-linked case metadata and customer-visible messages.</summary>
public sealed class SupportControlPlaneReadCapability(SupportRepository support) : Shared.Contracts.Support.ISupportControlPlaneReadCapability
{
    public async Task<Shared.Contracts.Support.ControlPlaneSupportCasePage> ListCustomerCasesAsync(Shared.Primitives.Identifiers.TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var result = await support.ListAsync(tenantId, null, page, pageSize, cancellationToken, customerLinkedOnly: true);
        return new(result.Items.Select(value => Map(value)).ToArray(), result.Total, page, pageSize);
    }

    public async Task<Shared.Contracts.Support.ControlPlaneSupportCaseDetails?> GetCustomerCaseAsync(Shared.Primitives.Identifiers.TenantId tenantId, Guid caseId, CancellationToken cancellationToken = default)
    {
        var details = await support.GetAsync(tenantId, caseId, cancellationToken);
        if (details?.Case.CustomerPartyId is null) return null;
        var messages = details.Messages.Where(message => message.Visibility == SupportMessageVisibility.Customer)
            .Select(message => new Shared.Contracts.Support.ControlPlaneSupportMessage(message.Id, message.Visibility.ToString(), message.AuthorType, null, message.Text, message.CreatedAt)).ToArray();
        return new(Map(details.Case, details.Metadata?.AssignedAgentName), messages);
    }

    private static Shared.Contracts.Support.ControlPlaneSupportCaseSummary Map(SupportCaseSummary value, string? assignedAgentName = null) =>
        new(value.Id, value.Number, value.Subject, value.Status.ToString(), value.Priority.ToString(), value.Severity.ToString(), value.CustomerPartyId,
            value.AssignedAgentId, assignedAgentName, value.CreatedAt, value.UpdatedAt);
}

public sealed class SupportModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new("support", "1.0.0", 1, "L4", "business-module", true, "tenant", new(["platform-kernel", "directory"], ["platform.files", "service.requests", "quality.issues", "sales.returns", "payments.refund-review", "crm.leads"]), new("business_support", ["support_case", "support_conversation", "support_message", "support_case_assignment", "support_case_state_history", "support_case_relation", "support_business_calendar", "support_sla_policy_version", "support_case_sla", "support_case_sla_pause", "support_case_sla_event", "support_team", "support_queue", "support_queue_member", "support_agent_presence", "support_routing_rule_version", "support_case_routing_decision", "support_category", "support_external_identity", "support_external_identity_link_history", "support_portal_access_scope", "support_case_reference", "support_phone_interaction", "support_escalation", "support_handoff", "support_knowledge_article", "support_knowledge_article_version", "support_reply_template", "support_case_csat", "support_known_issue", "support_case_attachment", "support_case_privacy_control", "support_legacy_import_batch", "support_legacy_import_row", "support_legacy_case_reference", "support_legacy_message_reference"]), ["support.case.read", "support.case.create", "support.case.edit", "support.case.assign", "support.case.reply", "support.case.internal_note", "support.case.resolve", "support.case.close", "support.settings.manage", "support.analytics.read", "support.reports.read", "support.import", "support.sla.monitor", "support.sla.override", "support.privacy.manage"], new(["support.cases", "support.conversations", "support.customer-context"], ["directory.party", "platform.communication", "platform.files", "service.requests", "quality.issues", "sales.returns", "payments.refund-review", "crm.leads"]), new(["SupportCaseCreatedV1", "SupportMessageAddedV1", "SupportCaseResolvedV1"], ["CommunicationInboundAcceptedV1", "ServiceRequestUpdatedV1", "QualityIssueUpdatedV1"]), new(true, "blocked_if_dependents"));
}
