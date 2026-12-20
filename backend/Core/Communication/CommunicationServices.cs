using System.Net.Http.Headers;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;

namespace Core.Communication;

public interface ICommunicationProviderAdapter
{
    CommunicationProvider Provider { get; }
    bool IsAvailable => true;
    Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default);
}

public sealed record AdapterSendResult(CommunicationOperationStatus Status, string? ProviderReference, string? ErrorCode);

public sealed record CommunicationProviderCredentials(string? AccessToken, string? AccountSid, string? AuthToken);

public interface ICommunicationCredentialResolver
{
    CommunicationProviderCredentials? Resolve(string credentialReference, CommunicationProvider provider);
}

public sealed class ConfigurationCommunicationCredentialResolver(IConfiguration configuration) : ICommunicationCredentialResolver
{
    public CommunicationProviderCredentials? Resolve(string credentialReference, CommunicationProvider provider)
    {
        var key = $"TODIR_COMMUNICATION_CREDENTIAL_{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(credentialReference))).ToLowerInvariant()}";
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value)) value = configuration[$"TODIR_COMMUNICATION_{provider.ToString().ToUpperInvariant()}_CREDENTIAL"];
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<CommunicationProviderCredentials>(value); }
        catch (JsonException) { return provider == CommunicationProvider.MetaWhatsApp ? new(value, null, null) : new(null, null, value); }
    }
}

internal static class CommunicationAdapterErrors
{
    public static string Classify(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "communication.provider_authentication_failed",
        (HttpStatusCode)429 => "communication.provider_rate_limited",
        >= HttpStatusCode.InternalServerError => "communication.provider_transient_failure",
        _ => $"communication.provider_rejected_{(int)status}"
    };
    public static string MediaType(string url) => Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant() switch
    { ".jpg" or ".jpeg" or ".png" or ".webp" => "image", ".mp4" or ".mov" => "video", ".mp3" or ".ogg" => "audio", _ => "document" };
}

public sealed class MetaWhatsAppAdapter(IHttpClientFactory clients, ICommunicationCredentialResolver credentials) : ICommunicationProviderAdapter
{
    public CommunicationProvider Provider => CommunicationProvider.MetaWhatsApp;

    public async Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        var auth = credentials.Resolve(account.CredentialReference, Provider);
        if (string.IsNullOrWhiteSpace(auth?.AccessToken)) return new(CommunicationOperationStatus.Failed, null, "communication.credential_unavailable");
        using var client = clients.CreateClient("communication-meta");
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/v20.0/{Uri.EscapeDataString(account.SenderReference)}/messages");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        object payload;
        if (!string.IsNullOrWhiteSpace(request.TemplateName))
            payload = new { messaging_product = "whatsapp", to = request.Recipient, type = "template", template = new { name = request.TemplateName, language = new { code = request.TemplateLanguage ?? "en_US" }, components = Array.Empty<object>() } };
        else if (request.MediaUrl is { } media)
        {
            var type = CommunicationAdapterErrors.MediaType(media);
            payload = new JsonObject { ["messaging_product"] = "whatsapp", ["to"] = request.Recipient, ["type"] = type, [type] = new JsonObject { ["link"] = media } };
        }
        else payload = new { messaging_product = "whatsapp", to = request.Recipient, type = "text", text = new { body = request.Text } };
        message.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode) return new(response.StatusCode >= HttpStatusCode.InternalServerError ? CommunicationOperationStatus.Unknown : (int)response.StatusCode == 429 ? CommunicationOperationStatus.Pending : CommunicationOperationStatus.Failed, null, CommunicationAdapterErrors.Classify(response.StatusCode));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var reference = document.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0 && messages[0].TryGetProperty("id", out var id) ? id.GetString() : null;
        return new(CommunicationOperationStatus.Sent, reference, null);
    }
}

public sealed class TwilioWhatsAppAdapter(IHttpClientFactory clients, ICommunicationCredentialResolver credentials) : ICommunicationProviderAdapter
{
    public CommunicationProvider Provider => CommunicationProvider.TwilioWhatsApp;

    public async Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        var auth = credentials.Resolve(account.CredentialReference, Provider);
        if (string.IsNullOrWhiteSpace(auth?.AccountSid) || string.IsNullOrWhiteSpace(auth.AuthToken)) return new(CommunicationOperationStatus.Failed, null, "communication.credential_unavailable");
        using var client = clients.CreateClient("communication-twilio");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{auth.AccountSid}:{auth.AuthToken}")));
        var fields = new Dictionary<string, string> { ["From"] = account.SenderReference.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase) ? account.SenderReference : $"whatsapp:{account.SenderReference}", ["To"] = request.Recipient.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase) ? request.Recipient : $"whatsapp:{request.Recipient}" };
        if (!string.IsNullOrWhiteSpace(request.TemplateName)) { fields["ContentSid"] = request.TemplateName; if (!string.IsNullOrWhiteSpace(request.TemplateLanguage)) fields["ContentVariables"] = request.TemplateLanguage; }
        else { if (!string.IsNullOrWhiteSpace(request.Text)) fields["Body"] = request.Text; if (request.MediaUrl is { } media) fields["MediaUrl"] = media; }
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync("/2010-04-01/Accounts/messages.json", content, cancellationToken);
        if (!response.IsSuccessStatusCode) return new(response.StatusCode >= HttpStatusCode.InternalServerError ? CommunicationOperationStatus.Unknown : (int)response.StatusCode == 429 ? CommunicationOperationStatus.Pending : CommunicationOperationStatus.Failed, null, CommunicationAdapterErrors.Classify(response.StatusCode));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var reference = document.RootElement.TryGetProperty("sid", out var sid) ? sid.GetString() : null;
        return new(CommunicationOperationStatus.Sent, reference, null);
    }
}

public sealed class EmailCommunicationAdapter : ICommunicationProviderAdapter
{
    private readonly IHttpClientFactory? clients;
    private readonly ICommunicationCredentialResolver? credentials;
    private readonly Uri? endpoint;
    private readonly bool allowDevelopmentHttp;

    public EmailCommunicationAdapter() { }

    public EmailCommunicationAdapter(IHttpClientFactory clients, ICommunicationCredentialResolver credentials, IConfiguration configuration)
    {
        this.clients = clients;
        this.credentials = credentials;
        var configured = configuration["TODIR_COMMUNICATION_EMAIL_ENDPOINT"];
        if (Uri.TryCreate(configured, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttps || (parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback)))
            endpoint = parsed;
        allowDevelopmentHttp = string.Equals(configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
    }

    public CommunicationProvider Provider => CommunicationProvider.Email;
    public bool IsAvailable => endpoint is not null && clients is not null && credentials is not null;

    public async Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        if (!IsAvailable || endpoint is null || clients is null || credentials is null)
            return new(CommunicationOperationStatus.Failed, null, "communication.email_adapter_not_configured");
        var secret = credentials.Resolve(account.CredentialReference, Provider)?.AccessToken;
        if (string.IsNullOrWhiteSpace(secret)) return new(CommunicationOperationStatus.Failed, null, "communication.credential_unavailable");
        if (!allowDevelopmentHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            return new(CommunicationOperationStatus.Failed, null, "communication.email_endpoint_not_secure");
        if (!MailAddressIsValid(account.SenderReference) || !MailAddressIsValid(request.Recipient))
            return new(CommunicationOperationStatus.Failed, null, "communication.email_address_invalid");

        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        message.Content = new StringContent(JsonSerializer.Serialize(new EmailRelayRequest(account.SenderReference, request.Recipient,
            request.Text, request.TemplateName, request.TemplateLanguage)), Encoding.UTF8, "application/json");
        using var response = await clients.CreateClient("communication-email-relay").SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new(response.StatusCode >= HttpStatusCode.InternalServerError ? CommunicationOperationStatus.Unknown :
                (int)response.StatusCode == 429 ? CommunicationOperationStatus.Pending : CommunicationOperationStatus.Failed,
                null, CommunicationAdapterErrors.Classify(response.StatusCode));
        var providerReference = (string?)null;
        if (response.Content.Headers.ContentLength is not 0)
        {
            try
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (document.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                    providerReference = id.GetString();
            }
            catch (JsonException) { return new(CommunicationOperationStatus.Unknown, null, "communication.provider_response_invalid"); }
        }
        return new(CommunicationOperationStatus.Sent, providerReference, null);
    }

    private static bool MailAddressIsValid(string value)
    {
        try { return string.Equals(new System.Net.Mail.MailAddress(value).Address, value, StringComparison.OrdinalIgnoreCase); }
        catch (FormatException) { return false; }
    }

    private sealed record EmailRelayRequest(string From, string To, string Text, string? TemplateName, string? Language);
}

public sealed class CommunicationGateway(NpgsqlDataSource dataSource, IEnumerable<ICommunicationProviderAdapter> adapters) : ICommunicationGateway
{
    private readonly Dictionary<CommunicationProvider, ICommunicationProviderAdapter> adapters = adapters.ToDictionary(x => x.Provider);
    private const string CurrentNotificationRecipientSql = """
        ((n.owner_module='purchasing' and n.owner_entity_type='purchase_requisition' and exists(select 1 from platform.approval_responsibility_policy p
          join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
          join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
          join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
          where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
            and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
            and p.status='Active' and p.effective_from <= now() and (p.effective_to is null or p.effective_to > now())
            and (select count(*) from platform.approval_responsibility_policy cp
              where cp.tenant_id=p.tenant_id and cp.legal_entity_id=p.legal_entity_id
                and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                and cp.status='Active' and cp.effective_from <= now() and (cp.effective_to is null or cp.effective_to > now()))=1
            and exists(select 1 from platform.membership_role_assignment ra
              join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
              join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id and rp.permission_code='purchasing.request.approve'
              where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id))))
         or (n.owner_module in ('support','expenses','projects')
            and n.owner_entity_type=case n.owner_module when 'support' then 'support_case' when 'expenses' then 'expense' when 'projects' then 'project' end
            and exists(select 1 from platform.membership eligible
            join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
            where eligible.tenant_id=n.tenant_id and eligible.id=r.membership_id and eligible.status='Active'
              and exists(select 1 from platform.membership_role_assignment ra
                join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                  and rp.permission_code=case n.owner_module when 'support' then 'support.case.read' when 'expenses' then 'expenses.read' when 'projects' then 'projects.read' end
                where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                  and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
        ))
        """;

    public IReadOnlyCollection<CommunicationProviderDefinition> GetProviderDefinitions() =>
    [
        new(CommunicationProvider.MetaWhatsApp, CommunicationChannel.WhatsApp, CommunicationCapabilities.SendText | CommunicationCapabilities.SendTemplate | CommunicationCapabilities.SendMedia | CommunicationCapabilities.ReceiveMessage | CommunicationCapabilities.DeliveryCallback | CommunicationCapabilities.VerifyConnection, true),
        new(CommunicationProvider.TwilioWhatsApp, CommunicationChannel.WhatsApp, CommunicationCapabilities.SendText | CommunicationCapabilities.SendMedia | CommunicationCapabilities.ReceiveMessage | CommunicationCapabilities.DeliveryCallback | CommunicationCapabilities.VerifyConnection, true),
        new(CommunicationProvider.Email, CommunicationChannel.Email, CommunicationCapabilities.SendText, adapters.TryGetValue(CommunicationProvider.Email, out var emailAdapter) && emailAdapter.IsAvailable)
    ];

    public async Task<IReadOnlyCollection<CommunicationAccount>> ListAccountsAsync(TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at,legal_entity_id,usage_module,usage_key from platform.communication_account where tenant_id=$1 order by display_name,id", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<CommunicationAccount>();
        while (await reader.ReadAsync(cancellationToken)) result.Add(ReadAccount(reader, tenantId));
        await reader.CloseAsync();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyCollection<CommunicationNotificationDeliveryStatus>> ListNotificationDeliveryStatusesAsync(
        TenantId tenantId, Guid membershipId, Guid legalEntityId, IReadOnlyCollection<Guid> notificationIds,
        CancellationToken cancellationToken = default)
    {
        var ids = notificationIds.Where(id => id != Guid.Empty).Distinct().Take(25).ToArray();
        if (ids.Length == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var sql = $"""
            select distinct on(o.notification_id,o.channel) o.notification_id,o.channel,o.status,
                coalesce(o.sent_at,o.last_attempt_at,o.created_at)
            from platform.communication_outbound_operation o
            join platform.notification_occurrence n on n.tenant_id=o.tenant_id and n.id=o.notification_id
            join platform.notification_occurrence_recipient r on r.tenant_id=n.tenant_id and r.notification_id=n.id
                and r.membership_id=o.recipient_membership_id
            where o.tenant_id=$1 and o.recipient_membership_id=$2 and o.legal_entity_id=$3
                and o.notification_id=any($4) and n.legal_entity_id=$3 and r.membership_id=$2
                and {CurrentNotificationRecipientSql}
            order by o.notification_id,o.channel,coalesce(o.sent_at,o.last_attempt_at,o.created_at) desc,o.id desc
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(membershipId);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(ids);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<CommunicationNotificationDeliveryStatus>();
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new(reader.GetGuid(0), Enum.Parse<CommunicationChannel>(reader.GetString(1)),
                Enum.Parse<CommunicationOperationStatus>(reader.GetString(2)), reader.GetFieldValue<DateTimeOffset>(3)));
        }
        await reader.CloseAsync();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<CommunicationAccount> UpsertAccountAsync(CommunicationAccount account, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(account.CredentialReference)) throw new CommunicationException("communication.credential_reference_required");
        if (account.Enabled && (account.LegalEntityId is null || string.IsNullOrWhiteSpace(account.UsageModule) || string.IsNullOrWhiteSpace(account.UsageKey)))
            throw new CommunicationException("communication.account_usage_scope_required");
        if (account.UsageModule is { } module && !string.Equals(module, module.Trim().ToLowerInvariant(), StringComparison.Ordinal) || account.UsageKey is { } usage && !string.Equals(usage, usage.Trim().ToLowerInvariant(), StringComparison.Ordinal))
            throw new CommunicationException("communication.account_usage_scope_invalid");
        var definition = GetProviderDefinitions().FirstOrDefault(x => x.Provider == account.Provider && x.Channel == account.Channel);
        if (definition is null) throw new CommunicationException("communication.provider_not_supported");
        if (!definition.Available && account.Enabled) throw new CommunicationException("communication.provider_unavailable");
        if ((account.Capabilities & ~definition.Capabilities) != 0) throw new CommunicationException("communication.account_capability_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, account.TenantId, cancellationToken);
        const string sql = "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at,legal_entity_id,usage_module,usage_key) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13) on conflict(tenant_id,id) do update set channel=excluded.channel,provider=excluded.provider,display_name=excluded.display_name,sender_reference=excluded.sender_reference,credential_reference=excluded.credential_reference,capabilities=excluded.capabilities,enabled=excluded.enabled,last_verified_at=excluded.last_verified_at,legal_entity_id=excluded.legal_entity_id,usage_module=excluded.usage_module,usage_key=excluded.usage_key returning id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at,legal_entity_id,usage_module,usage_key";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(account.TenantId.Value); command.Parameters.AddWithValue(account.Id); command.Parameters.AddWithValue(account.Channel.ToString()); command.Parameters.AddWithValue(account.Provider.ToString()); command.Parameters.AddWithValue(account.DisplayName); command.Parameters.AddWithValue(account.SenderReference); command.Parameters.AddWithValue(account.CredentialReference); command.Parameters.AddWithValue((int)account.Capabilities); command.Parameters.AddWithValue(account.Enabled); command.Parameters.AddWithValue((object?)account.LastVerifiedAt ?? DBNull.Value); command.Parameters.AddWithValue((object?)account.LegalEntityId ?? DBNull.Value); command.Parameters.AddWithValue((object?)account.UsageModule ?? DBNull.Value); command.Parameters.AddWithValue((object?)account.UsageKey ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); await reader.ReadAsync(cancellationToken); var result = ReadAccount(reader, account.TenantId); await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return result;
    }

    public async Task<SendCommunicationResult> SendAsync(SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || string.IsNullOrWhiteSpace(request.Recipient) || request.LegalEntityId is null || string.IsNullOrWhiteSpace(request.UsageModule) || string.IsNullOrWhiteSpace(request.UsageKey) || (string.IsNullOrWhiteSpace(request.Text) && string.IsNullOrWhiteSpace(request.TemplateName) && string.IsNullOrWhiteSpace(request.MediaUrl))) throw new CommunicationException("communication.request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, request.TenantId, cancellationToken);
        if (request.NotificationId is not null && request.RecipientMembershipId is { } preferenceMembershipId)
        {
            await using var preferenceLock = new NpgsqlCommand("select pg_advisory_xact_lock_shared(hashtextextended($1,0))", connection, transaction);
            preferenceLock.Parameters.AddWithValue($"notification-channel-preference:{request.TenantId.Value:D}:{preferenceMembershipId:D}:{request.LegalEntityId:D}");
            await preferenceLock.ExecuteScalarAsync(cancellationToken);
        }
        await using (var idempotencyLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            idempotencyLock.Parameters.AddWithValue($"{request.TenantId.Value:D}:{request.AccountId:D}:{request.IdempotencyKey}");
            await idempotencyLock.ExecuteScalarAsync(cancellationToken);
        }
        await using var existing = new NpgsqlCommand("select id,status,provider_reference,error_code,recipient,text_body,template_name,media_url,template_language,legal_entity_id,usage_module,usage_key,notification_id,recipient_membership_id from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2 and idempotency_key=$3", connection, transaction);
        existing.Parameters.AddWithValue(request.TenantId.Value); existing.Parameters.AddWithValue(request.AccountId); existing.Parameters.AddWithValue(request.IdempotencyKey);
        await using var existingReader = await existing.ExecuteReaderAsync(cancellationToken);
        if (await existingReader.ReadAsync(cancellationToken))
        {
            var matches = string.Equals(existingReader.GetString(4), request.Recipient, StringComparison.Ordinal) &&
                string.Equals(existingReader.GetString(5), request.Text, StringComparison.Ordinal) &&
                string.Equals(existingReader.IsDBNull(6) ? null : existingReader.GetString(6), request.TemplateName, StringComparison.Ordinal) &&
                string.Equals(existingReader.IsDBNull(7) ? null : existingReader.GetString(7), request.MediaUrl, StringComparison.Ordinal) &&
                string.Equals(existingReader.IsDBNull(8) ? null : existingReader.GetString(8), request.TemplateLanguage, StringComparison.Ordinal) &&
                existingReader.GetGuid(9) == request.LegalEntityId && existingReader.GetString(10) == request.UsageModule && existingReader.GetString(11) == request.UsageKey &&
                (existingReader.IsDBNull(12) ? null : existingReader.GetGuid(12)) == request.NotificationId &&
                (existingReader.IsDBNull(13) ? null : existingReader.GetGuid(13)) == request.RecipientMembershipId;
            if (!matches) throw new CommunicationException("communication.idempotency_payload_conflict");
            var prior = new SendCommunicationResult(existingReader.GetGuid(0), Enum.Parse<CommunicationOperationStatus>(existingReader.GetString(1)), existingReader.IsDBNull(2) ? null : existingReader.GetString(2), existingReader.IsDBNull(3) ? null : existingReader.GetString(3), true);
            await existingReader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return prior;
        }
        await existingReader.CloseAsync();
        await using var accountCommand = new NpgsqlCommand("select channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at,legal_entity_id,usage_module,usage_key from platform.communication_account where tenant_id=$1 and id=$2", connection, transaction);
        accountCommand.Parameters.AddWithValue(request.TenantId.Value); accountCommand.Parameters.AddWithValue(request.AccountId);
        await using var reader = await accountCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new CommunicationException("communication.account_not_found");
        var account = new CommunicationAccount(request.TenantId, request.AccountId, Enum.Parse<CommunicationChannel>(reader.GetString(0)), Enum.Parse<CommunicationProvider>(reader.GetString(1)), reader.GetString(2), reader.GetString(3), reader.GetString(4), (CommunicationCapabilities)reader.GetInt32(5), reader.GetBoolean(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.IsDBNull(9) ? null : reader.GetString(9), reader.IsDBNull(10) ? null : reader.GetString(10));
        await reader.CloseAsync();
        if (account.LegalEntityId != request.LegalEntityId || account.UsageModule != request.UsageModule || account.UsageKey != request.UsageKey)
            throw new CommunicationException("communication.account_usage_scope_mismatch");
        if (request.NotificationId is { } notificationIdentity && request.RecipientMembershipId is { } recipientIdentity)
        {
            await using var notificationLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction);
            notificationLock.Parameters.AddWithValue($"communication-notification-recipient:{request.TenantId.Value:D}:{notificationIdentity:D}:{recipientIdentity:D}:{account.Channel}");
            await notificationLock.ExecuteScalarAsync(cancellationToken);
            await using var notificationOperation = new NpgsqlCommand("select id,account_id,recipient,text_body,template_name,media_url,template_language,legal_entity_id,usage_module,usage_key,status,provider_reference,error_code from platform.communication_outbound_operation where tenant_id=$1 and notification_id=$2 and recipient_membership_id=$3 and channel=$4", connection, transaction);
            notificationOperation.Parameters.AddWithValue(request.TenantId.Value); notificationOperation.Parameters.AddWithValue(notificationIdentity); notificationOperation.Parameters.AddWithValue(recipientIdentity); notificationOperation.Parameters.AddWithValue(account.Channel.ToString());
            await using var notificationReader = await notificationOperation.ExecuteReaderAsync(cancellationToken);
            if (await notificationReader.ReadAsync(cancellationToken))
            {
                var samePayload = notificationReader.GetGuid(1) == request.AccountId &&
                    string.Equals(notificationReader.GetString(2), request.Recipient, StringComparison.Ordinal) &&
                    string.Equals(notificationReader.GetString(3), request.Text, StringComparison.Ordinal) &&
                    string.Equals(notificationReader.IsDBNull(4) ? null : notificationReader.GetString(4), request.TemplateName, StringComparison.Ordinal) &&
                    string.Equals(notificationReader.IsDBNull(5) ? null : notificationReader.GetString(5), request.MediaUrl, StringComparison.Ordinal) &&
                    string.Equals(notificationReader.IsDBNull(6) ? null : notificationReader.GetString(6), request.TemplateLanguage, StringComparison.Ordinal) &&
                    notificationReader.GetGuid(7) == request.LegalEntityId && notificationReader.GetString(8) == request.UsageModule && notificationReader.GetString(9) == request.UsageKey;
                if (!samePayload) throw new CommunicationException("communication.notification_operation_payload_conflict");
                var prior = new SendCommunicationResult(notificationReader.GetGuid(0), Enum.Parse<CommunicationOperationStatus>(notificationReader.GetString(10)),
                    notificationReader.IsDBNull(11) ? null : notificationReader.GetString(11), notificationReader.IsDBNull(12) ? null : notificationReader.GetString(12), true);
                await notificationReader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return prior;
            }
            await notificationReader.CloseAsync();
        }
        if (request.NotificationId is not null && request.RecipientMembershipId is null)
            throw new CommunicationException("communication.notification_recipient_required");
        if (request.NotificationId is { } notificationId && request.RecipientMembershipId is { } recipientMembershipId)
        {
            await using var eligibility = new NpgsqlCommand($"select exists(select 1 from platform.notification_occurrence n join platform.notification_occurrence_recipient r on r.tenant_id=n.tenant_id and r.notification_id=n.id where n.tenant_id=$1 and n.id=$2 and n.legal_entity_id=$3 and r.membership_id=$4 and (n.expires_at is null or n.expires_at > now()) and {CurrentNotificationRecipientSql} and exists(select 1 from platform.notification_channel_preference p where p.tenant_id=$1 and p.membership_id=$4 and p.legal_entity_id=$3 and p.channel=$5 and p.enabled))", connection, transaction);
            eligibility.Parameters.AddWithValue(request.TenantId.Value); eligibility.Parameters.AddWithValue(notificationId); eligibility.Parameters.AddWithValue(request.LegalEntityId.Value); eligibility.Parameters.AddWithValue(recipientMembershipId); eligibility.Parameters.AddWithValue(account.Channel.ToString());
            if ((bool?)await eligibility.ExecuteScalarAsync(cancellationToken) != true) throw new CommunicationException("communication.notification_channel_not_eligible");
        }
        var required = !string.IsNullOrWhiteSpace(request.TemplateName) ? CommunicationCapabilities.SendTemplate : request.MediaUrl is not null ? CommunicationCapabilities.SendMedia : CommunicationCapabilities.SendText;
        if (!account.Capabilities.HasFlag(required)) throw new CommunicationException("communication.account_capability_missing");
        var operationId = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand("insert into platform.communication_outbound_operation(tenant_id,id,account_id,channel,provider,idempotency_key,recipient,text_body,template_name,media_url,template_language,status,created_at,correlation_id,legal_entity_id,usage_module,usage_key,notification_id,recipient_membership_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,'Pending',now(),$12,$13,$14,$15,$16,$17)", connection, transaction);
        insert.Parameters.AddWithValue(request.TenantId.Value); insert.Parameters.AddWithValue(operationId); insert.Parameters.AddWithValue(request.AccountId); insert.Parameters.AddWithValue(account.Channel.ToString()); insert.Parameters.AddWithValue(account.Provider.ToString()); insert.Parameters.AddWithValue(request.IdempotencyKey); insert.Parameters.AddWithValue(request.Recipient); insert.Parameters.AddWithValue(request.Text); insert.Parameters.AddWithValue((object?)request.TemplateName ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.MediaUrl ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.TemplateLanguage ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.CorrelationId ?? DBNull.Value); insert.Parameters.AddWithValue(request.LegalEntityId.Value); insert.Parameters.AddWithValue(request.UsageModule!); insert.Parameters.AddWithValue(request.UsageKey!); insert.Parameters.AddWithValue((object?)request.NotificationId ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.RecipientMembershipId ?? DBNull.Value); await insert.ExecuteNonQueryAsync(cancellationToken);
        var payload = JsonSerializer.Serialize(new CommunicationOutboundRequested(operationId));
        await using var outbox = new NpgsqlCommand("insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status,next_attempt_at) values($1,'CommunicationOutboundRequestedV1',$2::jsonb,$3,now(),$4,$4,'communication','Pending',now())", connection, transaction);
        outbox.Parameters.AddWithValue(Guid.CreateVersion7()); outbox.Parameters.AddWithValue(payload); outbox.Parameters.AddWithValue(request.TenantId.Value); outbox.Parameters.AddWithValue(request.CorrelationId ?? operationId);
        await outbox.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(operationId, CommunicationOperationStatus.Pending, null, null, false);
    }

    public async Task<SendCommunicationResult> ProcessPendingAsync(TenantId tenantId, Guid operationId, CancellationToken cancellationToken = default)
    {
        CommunicationAccount account;
        SendCommunicationRequest request;
        var attemptNumber = 0;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction);
            lockCommand.Parameters.AddWithValue(operationId.ToString("D")); await lockCommand.ExecuteScalarAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select o.account_id,o.channel,o.provider,o.idempotency_key,o.recipient,o.text_body,o.template_name,o.media_url,o.template_language,o.status,a.display_name,a.sender_reference,a.credential_reference,a.capabilities,a.enabled,a.last_verified_at,o.dispatch_state,o.dispatch_lease_until,o.legal_entity_id,o.usage_module,o.usage_key,o.notification_id,o.recipient_membership_id,a.legal_entity_id,a.usage_module,a.usage_key from platform.communication_outbound_operation o join platform.communication_account a on a.tenant_id=o.tenant_id and a.id=o.account_id where o.tenant_id=$1 and o.id=$2", connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(operationId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new CommunicationException("communication.operation_not_found");
            var status = Enum.Parse<CommunicationOperationStatus>(reader.GetString(9));
            if (status is CommunicationOperationStatus.Sent or CommunicationOperationStatus.Delivered or CommunicationOperationStatus.Read or CommunicationOperationStatus.Failed or CommunicationOperationStatus.Unknown)
            {
                await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return new(operationId, status, null, null, true);
            }
            var dispatchState = reader.GetString(16);
            var leaseUntil = reader.IsDBNull(17) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(17);
            if (dispatchState == "ExternalAttempted")
            {
                if (leaseUntil > DateTimeOffset.UtcNow)
                {
                    await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return new(operationId, CommunicationOperationStatus.Pending, null, null, true);
                }
                await reader.CloseAsync();
                await using var uncertain = new NpgsqlCommand("update platform.communication_outbound_operation set status='Unknown',dispatch_state='Completed',dispatch_lease_until=null,error_code='communication.provider_send_uncertain' where tenant_id=$1 and id=$2 and status='Pending'", connection, transaction);
                uncertain.Parameters.AddWithValue(tenantId.Value); uncertain.Parameters.AddWithValue(operationId); await uncertain.ExecuteNonQueryAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new(operationId, CommunicationOperationStatus.Unknown, null, "communication.provider_send_uncertain", false);
            }
            if (dispatchState == "Leased" && leaseUntil > DateTimeOffset.UtcNow)
            {
                await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return new(operationId, CommunicationOperationStatus.Pending, null, null, true);
            }
            var channel = Enum.Parse<CommunicationChannel>(reader.GetString(1));
            var provider = Enum.Parse<CommunicationProvider>(reader.GetString(2));
            var storedEntityId = reader.IsDBNull(18) ? (Guid?)null : reader.GetGuid(18);
            var storedUsageModule = reader.IsDBNull(19) ? null : reader.GetString(19);
            var storedUsageKey = reader.IsDBNull(20) ? null : reader.GetString(20);
            var accountScopeChanged = storedEntityId != (reader.IsDBNull(23) ? (Guid?)null : reader.GetGuid(23)) ||
                !string.Equals(storedUsageModule, reader.IsDBNull(24) ? null : reader.GetString(24), StringComparison.Ordinal) ||
                !string.Equals(storedUsageKey, reader.IsDBNull(25) ? null : reader.GetString(25), StringComparison.Ordinal);
            if (accountScopeChanged)
            {
                await reader.CloseAsync();
                await using var rejectScope = new NpgsqlCommand("update platform.communication_outbound_operation set status='Failed',dispatch_state='Completed',error_code='communication.operation_scope_mismatch' where tenant_id=$1 and id=$2 and status='Pending'", connection, transaction);
                rejectScope.Parameters.AddWithValue(tenantId.Value); rejectScope.Parameters.AddWithValue(operationId);
                await rejectScope.ExecuteNonQueryAsync(cancellationToken); await transaction.CommitAsync(cancellationToken);
                return new(operationId, CommunicationOperationStatus.Failed, null, "communication.operation_scope_mismatch", false);
            }
            account = new(tenantId, reader.GetGuid(0), channel, provider, reader.GetString(10), reader.GetString(11), reader.GetString(12), (CommunicationCapabilities)reader.GetInt32(13), reader.GetBoolean(14), reader.IsDBNull(15) ? null : reader.GetFieldValue<DateTimeOffset>(15), reader.IsDBNull(23) ? null : reader.GetGuid(23), reader.IsDBNull(24) ? null : reader.GetString(24), reader.IsDBNull(25) ? null : reader.GetString(25));
            request = new(tenantId, account.Id, reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetString(3), operationId, reader.IsDBNull(8) ? null : reader.GetString(8), account.LegalEntityId, account.UsageModule, account.UsageKey, reader.IsDBNull(21) ? null : reader.GetGuid(21), reader.IsDBNull(22) ? null : reader.GetGuid(22));
            await reader.CloseAsync();
            await using var attempt = new NpgsqlCommand("update platform.communication_outbound_operation set status='Pending',dispatch_state='Leased',dispatch_lease_until=now()+interval '3 minutes',error_code=null,attempt_count=attempt_count+1,last_attempt_at=now() where tenant_id=$1 and id=$2 and status='Pending' returning attempt_count", connection, transaction);
            attempt.Parameters.AddWithValue(tenantId.Value); attempt.Parameters.AddWithValue(operationId);
            var attemptValue = await attempt.ExecuteScalarAsync(cancellationToken);
            if (attemptValue is not int value) { await transaction.CommitAsync(cancellationToken); return new(operationId, status, null, null, true); }
            attemptNumber = value;
            await transaction.CommitAsync(cancellationToken);
        }
        if (!account.Enabled) { await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, "communication.account_disabled", cancellationToken); return new(operationId, CommunicationOperationStatus.Failed, null, "communication.account_disabled", false); }
        if (request.NotificationId is not null && !await IsNotificationChannelEligibleAsync(request, account.Channel, cancellationToken))
        {
            await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, "communication.notification_channel_not_eligible", cancellationToken);
            return new(operationId, CommunicationOperationStatus.Failed, null, "communication.notification_channel_not_eligible", false);
        }
        if (!adapters.TryGetValue(account.Provider, out var adapter)) { await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, "communication.provider_adapter_missing", cancellationToken); return new(operationId, CommunicationOperationStatus.Failed, null, "communication.provider_adapter_missing", false); }
        try
        {
            await SetDispatchStateAsync(tenantId, operationId, "ExternalAttempted", cancellationToken);
            var sent = await adapter.SendAsync(account, request, cancellationToken);
            if (sent.Status == CommunicationOperationStatus.Pending)
            {
                if (attemptNumber < 3)
                {
                    await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Pending, null, sent.ErrorCode, cancellationToken, "Idle");
                    throw new CommunicationRetryableException("communication.provider_rate_limited");
                }
                await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, sent.ErrorCode, cancellationToken);
                return new(operationId, CommunicationOperationStatus.Failed, null, sent.ErrorCode, false);
            }
            await MarkOperationAsync(tenantId, operationId, sent.Status, sent.ProviderReference, sent.ErrorCode, cancellationToken);
            return new(operationId, sent.Status, sent.ProviderReference, sent.ErrorCode, false);
        }
        catch (CommunicationRetryableException) { throw; }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Unknown, null, "communication.provider_send_uncertain", cancellationToken);
            throw new CommunicationException("communication.provider_send_uncertain");
        }
    }

    private async Task MarkOperationAsync(TenantId tenantId, Guid operationId, CommunicationOperationStatus status, string? providerReference, string? errorCode, CancellationToken cancellationToken, string? dispatchState = null)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var update = new NpgsqlCommand("update platform.communication_outbound_operation set status=$1,provider_reference=$2,error_code=$3,sent_at=case when $1='Sent' then now() else sent_at end,dispatch_state=$6,dispatch_lease_until=null where tenant_id=$4 and id=$5", connection, transaction);
        update.Parameters.AddWithValue(status.ToString()); update.Parameters.AddWithValue((object?)providerReference ?? DBNull.Value); update.Parameters.AddWithValue((object?)errorCode ?? DBNull.Value); update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operationId); update.Parameters.AddWithValue(dispatchState ?? (status == CommunicationOperationStatus.Pending ? "Idle" : "Completed")); await update.ExecuteNonQueryAsync(cancellationToken); await transaction.CommitAsync(cancellationToken);
    }

    private async Task SetDispatchStateAsync(TenantId tenantId, Guid operationId, string state, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var update = new NpgsqlCommand("update platform.communication_outbound_operation set dispatch_state=$1,dispatch_lease_until=now()+interval '3 minutes' where tenant_id=$2 and id=$3 and status='Pending' and dispatch_state='Leased'", connection, transaction);
        update.Parameters.AddWithValue(state); update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operationId);
        if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new CommunicationException("communication.dispatch_claim_lost");
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<bool> IsNotificationChannelEligibleAsync(SendCommunicationRequest request, CommunicationChannel channel, CancellationToken cancellationToken)
    {
        if (request.NotificationId is not { } notificationId || request.RecipientMembershipId is not { } membershipId || request.LegalEntityId is not { } entityId) return false;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, request.TenantId, cancellationToken);
        await using (var scopeLock = new NpgsqlCommand("select pg_advisory_xact_lock_shared(hashtextextended($1,0))", connection, transaction))
        {
            scopeLock.Parameters.AddWithValue($"notification-channel-preference:{request.TenantId.Value:D}:{membershipId:D}:{entityId:D}");
            await scopeLock.ExecuteScalarAsync(cancellationToken);
        }
        await using var eligibility = new NpgsqlCommand($"select exists(select 1 from platform.notification_occurrence n join platform.notification_occurrence_recipient r on r.tenant_id=n.tenant_id and r.notification_id=n.id join platform.legal_entity e on e.tenant_id=n.tenant_id and e.id=n.legal_entity_id and e.status='Active' where n.tenant_id=$1 and n.id=$2 and n.legal_entity_id=$3 and r.membership_id=$4 and (n.expires_at is null or n.expires_at > now()) and {CurrentNotificationRecipientSql} and exists(select 1 from platform.notification_channel_preference p where p.tenant_id=$1 and p.membership_id=$4 and p.legal_entity_id=$3 and p.channel=$5 and p.enabled))", connection, transaction);
        eligibility.Parameters.AddWithValue(request.TenantId.Value); eligibility.Parameters.AddWithValue(notificationId); eligibility.Parameters.AddWithValue(entityId); eligibility.Parameters.AddWithValue(membershipId); eligibility.Parameters.AddWithValue(channel.ToString());
        var result = (bool?)await eligibility.ExecuteScalarAsync(cancellationToken) == true;
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static CommunicationAccount ReadAccount(NpgsqlDataReader reader, TenantId tenantId) => new(tenantId, reader.GetGuid(0), Enum.Parse<CommunicationChannel>(reader.GetString(1)), Enum.Parse<CommunicationProvider>(reader.GetString(2)), reader.GetString(3), reader.GetString(4), reader.GetString(5), (CommunicationCapabilities)reader.GetInt32(6), reader.GetBoolean(7), reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8), reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.IsDBNull(10) ? null : reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetString(11));
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken); }
}

public sealed class CommunicationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class CommunicationRetryableException(string code) : Exception(code);

public sealed class UnavailableCommunicationGateway : ICommunicationGateway
{
    public IReadOnlyCollection<CommunicationProviderDefinition> GetProviderDefinitions() => [];
    public Task<IReadOnlyCollection<CommunicationAccount>> ListAccountsAsync(TenantId tenantId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyCollection<CommunicationAccount>>([]);
    public Task<IReadOnlyCollection<CommunicationNotificationDeliveryStatus>> ListNotificationDeliveryStatusesAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, IReadOnlyCollection<Guid> notificationIds, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyCollection<CommunicationNotificationDeliveryStatus>>([]);
    public Task<CommunicationAccount> UpsertAccountAsync(CommunicationAccount account, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
    public Task<SendCommunicationResult> SendAsync(SendCommunicationRequest request, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
    public Task<SendCommunicationResult> ProcessPendingAsync(TenantId tenantId, Guid operationId, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
}
