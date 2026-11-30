using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using System.Text.Json;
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
            try { return Results.Ok(await gateway.SendAsync(new(access.Tenant, request.AccountId, request.Recipient, request.Text, request.TemplateName, request.MediaUrl, request.IdempotencyKey, Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var correlation) ? correlation : null, request.TemplateLanguage), ct)); }
            catch (CommunicationException ex) { return Results.Problem(statusCode: ex.Code.Contains("not_found") ? 404 : 400, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); }
        });
        var webhooks = app.MapGroup("/api/v1/platform/communication/webhooks/{tenantId:guid}/{accountId:guid}").WithTags("Platform Communication").AllowAnonymous().RequireRateLimiting("api");
        webhooks.MapPost("/meta", HandleMetaWebhookAsync);
        webhooks.MapPost("/twilio", HandleTwilioWebhookAsync);
        return app;
    }

    private static async Task<IResult> HandleMetaWebhookAsync(Guid tenantId, Guid accountId, HttpContext http, CommunicationInboundService inbound, ICommunicationWebhookSecretResolver secrets, CancellationToken ct)
    {
        using var memory = new MemoryStream(); await http.Request.Body.CopyToAsync(memory, ct); var raw = memory.ToArray();
        var secret = secrets.Resolve(new TenantId(tenantId), accountId, CommunicationProvider.MetaWhatsApp);
        if (!CommunicationWebhookSecurity.VerifyMetaSignature(raw, http.Request.Headers["X-Hub-Signature-256"], secret ?? string.Empty)) return Results.Unauthorized();
        using var document = JsonDocument.Parse(raw); var accepted = 0; var duplicates = 0;
        if (document.RootElement.TryGetProperty("entry", out var entries))
            foreach (var entry in entries.EnumerateArray())
                if (entry.TryGetProperty("changes", out var changes))
                    foreach (var change in changes.EnumerateArray())
                    {
                        if (!change.TryGetProperty("value", out var value)) continue;
                        if (value.TryGetProperty("messages", out var messages))
                            foreach (var message in messages.EnumerateArray())
                            {
                                var media = message.EnumerateObject().Where(x => x.Name is "image" or "video" or "audio" or "document").Select(x => x.Value.TryGetProperty("id", out var mediaId) ? mediaId.GetString() : null).Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();
                                var result = await inbound.AcceptAsync(new(tenantId), accountId, new(CommunicationProvider.MetaWhatsApp, "", message.TryGetProperty("id", out var id) ? id.GetString() ?? string.Empty : string.Empty, message.TryGetProperty("from", out var from) ? from.GetString() ?? string.Empty : string.Empty, value.TryGetProperty("metadata", out var metadata) && metadata.TryGetProperty("display_phone_number", out var to) ? to.GetString() : null, message.TryGetProperty("text", out var text) && text.TryGetProperty("body", out var body) ? body.GetString() : null, DateTimeOffset.UtcNow, message.TryGetProperty("id", out var providerId) ? providerId.GetString() : null, media), ct);
                                if (result.AlreadyAccepted) duplicates++; else accepted++;
                            }
                    }
        return Results.Ok(new { accepted, duplicates });
    }

    private static async Task<IResult> HandleTwilioWebhookAsync(Guid tenantId, Guid accountId, HttpContext http, CommunicationInboundService inbound, ICommunicationWebhookSecretResolver secrets, CancellationToken ct)
    {
        var form = await http.Request.ReadFormAsync(ct); var values = form.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal);
        var secret = secrets.Resolve(new TenantId(tenantId), accountId, CommunicationProvider.TwilioWhatsApp);
        if (!CommunicationWebhookSecurity.VerifyTwilioSignature(http.Request.GetDisplayUrl(), values, http.Request.Headers["X-Twilio-Signature"], secret ?? string.Empty)) return Results.Unauthorized();
        if (values.TryGetValue("MessageStatus", out var statusText) && values.TryGetValue("MessageSid", out var messageSid))
        {
            var status = statusText.ToLowerInvariant() switch { "sent" => CommunicationOperationStatus.Sent, "delivered" => CommunicationOperationStatus.Delivered, "read" => CommunicationOperationStatus.Read, "failed" or "undelivered" => CommunicationOperationStatus.Failed, _ => CommunicationOperationStatus.Unknown };
            var result = await inbound.ApplyDeliveryAsync(new(tenantId), accountId, CommunicationProvider.TwilioWhatsApp, values.GetValueOrDefault("EventSid", messageSid), messageSid, status, DateTimeOffset.UtcNow, ct);
            return Results.Ok(result);
        }
        var media = values.Where(x => x.Key.StartsWith("MediaUrl", StringComparison.OrdinalIgnoreCase)).Select(x => x.Value).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        var inboundResult = await inbound.AcceptAsync(new(tenantId), accountId, new(CommunicationProvider.TwilioWhatsApp, values.GetValueOrDefault("AccountSid", string.Empty), values.GetValueOrDefault("MessageSid", string.Empty), values.GetValueOrDefault("From", string.Empty), values.GetValueOrDefault("To"), values.GetValueOrDefault("Body"), DateTimeOffset.UtcNow, values.GetValueOrDefault("MessageSid"), media), ct);
        return Results.Ok(inboundResult);
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant)));
    }
    public sealed record CommunicationAccountRequest(CommunicationChannel Channel, CommunicationProvider Provider, string DisplayName, string SenderReference, string CredentialReference, CommunicationCapabilities Capabilities, bool Enabled);
    public sealed record SendRequest(Guid AccountId, string Recipient, string Text, string? TemplateName, string? MediaUrl, string IdempotencyKey, string? TemplateLanguage = null);
    private sealed record Access(TenantId Tenant, Guid ActorId, bool Allowed);
}
