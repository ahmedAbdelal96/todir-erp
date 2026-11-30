using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;

namespace Core.Communication;

public static class CommunicationEndpoints
{
    public static WebApplication MapCommunication(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/platform/communication").WithTags("Platform Communication").RequireAuthorization().RequireRateLimiting("api");
        group.MapGet("/providers", (ICommunicationGateway gateway) => Results.Ok(gateway.GetProviderDefinitions()));
        group.MapGet("/accounts", async (HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            await AccessAsync(http, subjects, authorizer, "platform.settings.read", ct) is { } access ? Results.Ok(await gateway.ListAccountsAsync(access.Tenant, ct)) : Results.Unauthorized());
        group.MapPut("/accounts/{accountId:guid}", async (Guid accountId, CommunicationAccountRequest request, HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.manage", ct); if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await gateway.UpsertAccountAsync(new(access.Tenant, accountId, request.Channel, request.Provider, request.DisplayName, request.SenderReference, request.CredentialReference, request.Capabilities, request.Enabled, null), ct)); }
            catch (CommunicationException ex) { return Results.Problem(statusCode: 400, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); }
        });
        group.MapPost("/send", async (SendRequest request, HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.manage", ct); if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await gateway.SendAsync(new(access.Tenant, request.AccountId, request.Recipient, request.Text, request.TemplateName, request.MediaUrl, request.IdempotencyKey, Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var correlation) ? correlation : null), ct)); }
            catch (CommunicationException ex) { return Results.Problem(statusCode: ex.Code.Contains("not_found") ? 404 : 400, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); }
        });
        return app;
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant)));
    }
    public sealed record CommunicationAccountRequest(CommunicationChannel Channel, CommunicationProvider Provider, string DisplayName, string SenderReference, string CredentialReference, CommunicationCapabilities Capabilities, bool Enabled);
    public sealed record SendRequest(Guid AccountId, string Recipient, string Text, string? TemplateName, string? MediaUrl, string IdempotencyKey);
    private sealed record Access(TenantId Tenant, Guid ActorId, bool Allowed);
}
