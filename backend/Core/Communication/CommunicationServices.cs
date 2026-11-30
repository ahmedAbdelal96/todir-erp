using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Npgsql;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;

namespace Core.Communication;

public interface ICommunicationProviderAdapter
{
    CommunicationProvider Provider { get; }
    Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default);
}

public sealed record AdapterSendResult(CommunicationOperationStatus Status, string? ProviderReference, string? ErrorCode);

public sealed class MetaWhatsAppAdapter(IHttpClientFactory clients) : ICommunicationProviderAdapter
{
    public CommunicationProvider Provider => CommunicationProvider.MetaWhatsApp;

    public async Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        if (request.MediaUrl is not null) return new(CommunicationOperationStatus.Failed, null, "communication.media_not_supported_in_text_path");
        if (!string.IsNullOrWhiteSpace(request.TemplateName)) return new(CommunicationOperationStatus.Failed, null, "communication.template_requires_approved_payload");
        using var client = clients.CreateClient("communication-meta");
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/v20.0/{Uri.EscapeDataString(account.SenderReference)}/messages");
        message.Content = new StringContent(JsonSerializer.Serialize(new { messaging_product = "whatsapp", to = request.Recipient, type = "text", text = new { body = request.Text } }), Encoding.UTF8, "application/json");
        // Credential values are intentionally never stored in CommunicationAccount. The configured client owns authentication.
        using var response = await client.SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode) return new(CommunicationOperationStatus.Failed, null, $"communication.provider_http_{(int)response.StatusCode}");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var reference = document.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0 && messages[0].TryGetProperty("id", out var id) ? id.GetString() : null;
        return new(CommunicationOperationStatus.Sent, reference, null);
    }
}

public sealed class TwilioWhatsAppAdapter(IHttpClientFactory clients) : ICommunicationProviderAdapter
{
    public CommunicationProvider Provider => CommunicationProvider.TwilioWhatsApp;

    public async Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        if (request.MediaUrl is not null) return new(CommunicationOperationStatus.Failed, null, "communication.media_not_supported_in_text_path");
        using var client = clients.CreateClient("communication-twilio");
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["From"] = account.SenderReference, ["To"] = $"whatsapp:{request.Recipient}", ["Body"] = request.Text });
        using var response = await client.PostAsync("/2010-04-01/Accounts/messages.json", content, cancellationToken);
        if (!response.IsSuccessStatusCode) return new(CommunicationOperationStatus.Failed, null, $"communication.provider_http_{(int)response.StatusCode}");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var reference = document.RootElement.TryGetProperty("sid", out var sid) ? sid.GetString() : null;
        return new(CommunicationOperationStatus.Sent, reference, null);
    }
}

public sealed class EmailCommunicationAdapter : ICommunicationProviderAdapter
{
    public CommunicationProvider Provider => CommunicationProvider.Email;
    public Task<AdapterSendResult> SendAsync(CommunicationAccount account, SendCommunicationRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(new AdapterSendResult(CommunicationOperationStatus.Failed, null, "communication.email_adapter_not_configured"));
}

public sealed class CommunicationGateway(NpgsqlDataSource dataSource, IEnumerable<ICommunicationProviderAdapter> adapters) : ICommunicationGateway
{
    private readonly Dictionary<CommunicationProvider, ICommunicationProviderAdapter> adapters = adapters.ToDictionary(x => x.Provider);

    public IReadOnlyCollection<CommunicationProviderDefinition> GetProviderDefinitions() =>
    [
        new(CommunicationProvider.MetaWhatsApp, CommunicationChannel.WhatsApp, CommunicationCapabilities.SendText | CommunicationCapabilities.SendTemplate | CommunicationCapabilities.SendMedia | CommunicationCapabilities.ReceiveMessage | CommunicationCapabilities.DeliveryCallback | CommunicationCapabilities.VerifyConnection, true),
        new(CommunicationProvider.TwilioWhatsApp, CommunicationChannel.WhatsApp, CommunicationCapabilities.SendText | CommunicationCapabilities.SendMedia | CommunicationCapabilities.ReceiveMessage | CommunicationCapabilities.DeliveryCallback | CommunicationCapabilities.VerifyConnection, true),
        new(CommunicationProvider.Email, CommunicationChannel.Email, CommunicationCapabilities.SendText | CommunicationCapabilities.ReceiveMessage | CommunicationCapabilities.DeliveryCallback, false)
    ];

    public async Task<IReadOnlyCollection<CommunicationAccount>> ListAccountsAsync(TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at from platform.communication_account where tenant_id=$1 order by display_name,id", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<CommunicationAccount>();
        while (await reader.ReadAsync(cancellationToken)) result.Add(ReadAccount(reader, tenantId));
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<CommunicationAccount> UpsertAccountAsync(CommunicationAccount account, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(account.CredentialReference)) throw new CommunicationException("communication.credential_reference_required");
        if (!GetProviderDefinitions().Any(x => x.Provider == account.Provider && x.Channel == account.Channel)) throw new CommunicationException("communication.provider_not_supported");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, account.TenantId, cancellationToken);
        const string sql = "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10) on conflict(tenant_id,id) do update set channel=excluded.channel,provider=excluded.provider,display_name=excluded.display_name,sender_reference=excluded.sender_reference,credential_reference=excluded.credential_reference,capabilities=excluded.capabilities,enabled=excluded.enabled,last_verified_at=excluded.last_verified_at returning id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(account.TenantId.Value); command.Parameters.AddWithValue(account.Id); command.Parameters.AddWithValue(account.Channel.ToString()); command.Parameters.AddWithValue(account.Provider.ToString()); command.Parameters.AddWithValue(account.DisplayName); command.Parameters.AddWithValue(account.SenderReference); command.Parameters.AddWithValue(account.CredentialReference); command.Parameters.AddWithValue((int)account.Capabilities); command.Parameters.AddWithValue(account.Enabled); command.Parameters.AddWithValue((object?)account.LastVerifiedAt ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); await reader.ReadAsync(cancellationToken); var result = ReadAccount(reader, account.TenantId); await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return result;
    }

    public async Task<SendCommunicationResult> SendAsync(SendCommunicationRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || string.IsNullOrWhiteSpace(request.Recipient) || string.IsNullOrWhiteSpace(request.Text)) throw new CommunicationException("communication.request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, request.TenantId, cancellationToken);
        await using var existing = new NpgsqlCommand("select id,status,provider_reference,error_code from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2 and idempotency_key=$3", connection, transaction);
        existing.Parameters.AddWithValue(request.TenantId.Value); existing.Parameters.AddWithValue(request.AccountId); existing.Parameters.AddWithValue(request.IdempotencyKey);
        await using var existingReader = await existing.ExecuteReaderAsync(cancellationToken);
        if (await existingReader.ReadAsync(cancellationToken)) { var prior = new SendCommunicationResult(existingReader.GetGuid(0), Enum.Parse<CommunicationOperationStatus>(existingReader.GetString(1)), existingReader.IsDBNull(2) ? null : existingReader.GetString(2), existingReader.IsDBNull(3) ? null : existingReader.GetString(3), true); await existingReader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return prior; }
        await existingReader.CloseAsync();
        await using var accountCommand = new NpgsqlCommand("select channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,last_verified_at from platform.communication_account where tenant_id=$1 and id=$2", connection, transaction);
        accountCommand.Parameters.AddWithValue(request.TenantId.Value); accountCommand.Parameters.AddWithValue(request.AccountId);
        await using var reader = await accountCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new CommunicationException("communication.account_not_found");
        var account = new CommunicationAccount(request.TenantId, request.AccountId, Enum.Parse<CommunicationChannel>(reader.GetString(0)), Enum.Parse<CommunicationProvider>(reader.GetString(1)), reader.GetString(2), reader.GetString(3), reader.GetString(4), (CommunicationCapabilities)reader.GetInt32(5), reader.GetBoolean(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7));
        await reader.CloseAsync();
        var operationId = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand("insert into platform.communication_outbound_operation(tenant_id,id,account_id,channel,provider,idempotency_key,recipient,text_body,template_name,media_url,status,created_at,correlation_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'Pending',now(),$11)", connection, transaction);
        insert.Parameters.AddWithValue(request.TenantId.Value); insert.Parameters.AddWithValue(operationId); insert.Parameters.AddWithValue(request.AccountId); insert.Parameters.AddWithValue(account.Channel.ToString()); insert.Parameters.AddWithValue(account.Provider.ToString()); insert.Parameters.AddWithValue(request.IdempotencyKey); insert.Parameters.AddWithValue(request.Recipient); insert.Parameters.AddWithValue(request.Text); insert.Parameters.AddWithValue((object?)request.TemplateName ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.MediaUrl ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.CorrelationId ?? DBNull.Value); await insert.ExecuteNonQueryAsync(cancellationToken);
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
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction);
            lockCommand.Parameters.AddWithValue(operationId.ToString("D")); await lockCommand.ExecuteScalarAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select o.account_id,o.channel,o.provider,o.idempotency_key,o.recipient,o.text_body,o.template_name,o.media_url,o.status,a.display_name,a.sender_reference,a.credential_reference,a.capabilities,a.enabled,a.last_verified_at from platform.communication_outbound_operation o join platform.communication_account a on a.tenant_id=o.tenant_id and a.id=o.account_id where o.tenant_id=$1 and o.id=$2", connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(operationId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new CommunicationException("communication.operation_not_found");
            var status = Enum.Parse<CommunicationOperationStatus>(reader.GetString(8));
            if (status is CommunicationOperationStatus.Sent or CommunicationOperationStatus.Delivered or CommunicationOperationStatus.Read or CommunicationOperationStatus.Failed)
            {
                await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return new(operationId, status, null, null, true);
            }
            var channel = Enum.Parse<CommunicationChannel>(reader.GetString(1));
            var provider = Enum.Parse<CommunicationProvider>(reader.GetString(2));
            account = new(tenantId, reader.GetGuid(0), channel, provider, reader.GetString(9), reader.GetString(10), reader.GetString(11), (CommunicationCapabilities)reader.GetInt32(12), reader.GetBoolean(13), reader.IsDBNull(14) ? null : reader.GetFieldValue<DateTimeOffset>(14));
            request = new(tenantId, account.Id, reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetString(3), operationId);
            await reader.CloseAsync();
            await using var attempt = new NpgsqlCommand("update platform.communication_outbound_operation set attempt_count=attempt_count+1,last_attempt_at=now() where tenant_id=$1 and id=$2", connection, transaction);
            attempt.Parameters.AddWithValue(tenantId.Value); attempt.Parameters.AddWithValue(operationId); await attempt.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        if (!account.Enabled) { await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, "communication.account_disabled", cancellationToken); return new(operationId, CommunicationOperationStatus.Failed, null, "communication.account_disabled", false); }
        if (!adapters.TryGetValue(account.Provider, out var adapter)) { await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Failed, null, "communication.provider_adapter_missing", cancellationToken); return new(operationId, CommunicationOperationStatus.Failed, null, "communication.provider_adapter_missing", false); }
        try
        {
            var sent = await adapter.SendAsync(account, request, cancellationToken);
            await MarkOperationAsync(tenantId, operationId, sent.Status, sent.ProviderReference, sent.ErrorCode, cancellationToken);
            return new(operationId, sent.Status, sent.ProviderReference, sent.ErrorCode, false);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            await MarkOperationAsync(tenantId, operationId, CommunicationOperationStatus.Unknown, null, "communication.provider_send_uncertain", cancellationToken);
            throw new CommunicationException("communication.provider_send_uncertain");
        }
    }

    private async Task MarkOperationAsync(TenantId tenantId, Guid operationId, CommunicationOperationStatus status, string? providerReference, string? errorCode, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var update = new NpgsqlCommand("update platform.communication_outbound_operation set status=$1,provider_reference=$2,error_code=$3,sent_at=case when $1='Sent' then now() else sent_at end where tenant_id=$4 and id=$5", connection, transaction);
        update.Parameters.AddWithValue(status.ToString()); update.Parameters.AddWithValue((object?)providerReference ?? DBNull.Value); update.Parameters.AddWithValue((object?)errorCode ?? DBNull.Value); update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operationId); await update.ExecuteNonQueryAsync(cancellationToken); await transaction.CommitAsync(cancellationToken);
    }

    private static CommunicationAccount ReadAccount(NpgsqlDataReader reader, TenantId tenantId) => new(tenantId, reader.GetGuid(0), Enum.Parse<CommunicationChannel>(reader.GetString(1)), Enum.Parse<CommunicationProvider>(reader.GetString(2)), reader.GetString(3), reader.GetString(4), reader.GetString(5), (CommunicationCapabilities)reader.GetInt32(6), reader.GetBoolean(7), reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8));
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken); }
}

public sealed class CommunicationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class UnavailableCommunicationGateway : ICommunicationGateway
{
    public IReadOnlyCollection<CommunicationProviderDefinition> GetProviderDefinitions() => [];
    public Task<IReadOnlyCollection<CommunicationAccount>> ListAccountsAsync(TenantId tenantId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyCollection<CommunicationAccount>>([]);
    public Task<CommunicationAccount> UpsertAccountAsync(CommunicationAccount account, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
    public Task<SendCommunicationResult> SendAsync(SendCommunicationRequest request, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
    public Task<SendCommunicationResult> ProcessPendingAsync(TenantId tenantId, Guid operationId, CancellationToken cancellationToken = default) => throw new CommunicationException("communication.database_unavailable");
}
