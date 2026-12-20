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
    private const int MaximumWebhookBodyBytes = 256 * 1024;

    public static WebApplication MapCommunication(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/platform/communication").WithTags("Platform Communication").RequireAuthorization().RequireRateLimiting("api");
        group.MapGet("/providers", (ICommunicationGateway gateway) => Results.Ok(gateway.GetProviderDefinitions()));
        group.MapGet("/accounts", async (Guid legalEntityId, HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (legalEntityId == Guid.Empty || !Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)) return Results.BadRequest(new { code = "communication.account_usage_scope_required" });
            var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); if (subject is null) return Results.Unauthorized();
            if (!authorizer.Authorize(subject, "platform.settings.read", PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId)))) return Results.Forbid();
            return Results.Ok((await gateway.ListAccountsAsync(tenant, ct)).Where(account => account.LegalEntityId == legalEntityId).Select(SafeAccount));
        });
        group.MapPut("/accounts/{accountId:guid}", async (Guid accountId, CommunicationAccountRequest request, HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (request.LegalEntityId is null || !Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)) return Results.BadRequest(new { code = "communication.account_usage_scope_required" });
            var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); if (subject is null) return Results.Unauthorized();
            if (!authorizer.Authorize(subject, "platform.settings.manage", PermissionScope.ForLegalEntity(tenant, new LegalEntityId(request.LegalEntityId.Value)))) return Results.Forbid();
            try { return Results.Ok(SafeAccount(await gateway.UpsertAccountAsync(new(tenant, accountId, request.Channel, request.Provider, request.DisplayName, request.SenderReference, request.CredentialReference, request.Capabilities, request.Enabled, null, request.LegalEntityId, request.UsageModule, request.UsageKey), ct))); }
            catch (CommunicationException ex) { return Results.Problem(statusCode: 400, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); }
        });
        group.MapPost("/send", async (SendRequest request, HttpContext http, ICommunicationGateway gateway, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            if (request.LegalEntityId is null || !Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)) return Results.BadRequest(new { code = "communication.account_usage_scope_required" });
            var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); if (subject is null) return Results.Unauthorized();
            if (!authorizer.Authorize(subject, "platform.settings.manage", PermissionScope.ForLegalEntity(tenant, new LegalEntityId(request.LegalEntityId.Value)))) return Results.Forbid();
            try { return Results.Ok(await gateway.SendAsync(new(tenant, request.AccountId, request.Recipient, request.Text, request.TemplateName, request.MediaUrl, request.IdempotencyKey, Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var correlation) ? correlation : null, request.TemplateLanguage, request.LegalEntityId, request.UsageModule, request.UsageKey, request.NotificationId, request.RecipientMembershipId), ct)); }
            catch (CommunicationException ex) { return Results.Problem(statusCode: ex.Code.Contains("not_found") ? 404 : ex.Code.Contains("idempotency_payload_conflict") ? 409 : 400, title: ex.Code, extensions: new Dictionary<string, object?> { ["code"] = ex.Code }); }
        });
        var webhooks = app.MapGroup("/api/v1/platform/communication/webhooks/{tenantId:guid}/{accountId:guid}").WithTags("Platform Communication").AllowAnonymous().RequireRateLimiting("api");
        webhooks.MapPost("/meta", HandleMetaWebhookAsync);
        webhooks.MapPost("/twilio", HandleTwilioWebhookAsync);
        return app;
    }

    private static async Task<IResult> HandleMetaWebhookAsync(Guid tenantId, Guid accountId, HttpContext http, CommunicationInboundService inbound, ICommunicationWebhookSecretResolver secrets, CancellationToken ct)
    {
        if (!await inbound.IsWebhookAccountAuthorizedAsync(new TenantId(tenantId), accountId, CommunicationProvider.MetaWhatsApp, ct)) return Results.NotFound();
        var raw = await ReadBoundedWebhookBodyAsync(http.Request, ct);
        if (raw is null) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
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
        if (!await inbound.IsWebhookAccountAuthorizedAsync(new TenantId(tenantId), accountId, CommunicationProvider.TwilioWhatsApp, ct)) return Results.NotFound();
        if (!http.Request.HasFormContentType) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        var raw = await ReadBoundedWebhookBodyAsync(http.Request, ct);
        if (raw is null) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        await using var formBody = new MemoryStream(raw, writable: false);
        http.Request.Body = formBody;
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

    private static async Task<byte[]?> ReadBoundedWebhookBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaximumWebhookBodyBytes) return null;
        await using var memory = new MemoryStream(Math.Min((int)(request.ContentLength ?? 0), MaximumWebhookBodyBytes));
        var buffer = new byte[8192];
        while (true)
        {
            var read = await request.Body.ReadAsync(buffer, cancellationToken);
            if (read == 0) return memory.ToArray();
            if (memory.Length + read > MaximumWebhookBodyBytes) return null;
            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private static async Task<Access?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct); return subject is null ? null : new(tenant, actorId, authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant)));
    }
    private static SafeCommunicationAccount SafeAccount(CommunicationAccount account) => new(account.Id, account.Channel, account.Provider,
        account.DisplayName, account.SenderReference, account.Capabilities, account.Enabled, account.LastVerifiedAt,
        account.LegalEntityId, account.UsageModule, account.UsageKey, account.CredentialReference.Length > 0);
    public sealed record CommunicationAccountRequest(CommunicationChannel Channel, CommunicationProvider Provider, string DisplayName, string SenderReference, string CredentialReference, CommunicationCapabilities Capabilities, bool Enabled, Guid? LegalEntityId, string? UsageModule, string? UsageKey);
    public sealed record SendRequest(Guid AccountId, string Recipient, string Text, string? TemplateName, string? MediaUrl, string IdempotencyKey, string? TemplateLanguage = null, Guid? LegalEntityId = null, string? UsageModule = null, string? UsageKey = null, Guid? NotificationId = null, Guid? RecipientMembershipId = null);
    public sealed record SafeCommunicationAccount(Guid Id, CommunicationChannel Channel, CommunicationProvider Provider, string DisplayName,
        string SenderReference, CommunicationCapabilities Capabilities, bool Enabled, DateTimeOffset? LastVerifiedAt,
        Guid? LegalEntityId, string? UsageModule, string? UsageKey, bool CredentialConfigured);
    private sealed record Access(TenantId Tenant, Guid ActorId, bool Allowed);
}
