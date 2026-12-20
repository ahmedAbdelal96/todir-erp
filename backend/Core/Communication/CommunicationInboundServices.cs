using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;

namespace Core.Communication;

public interface ICommunicationWebhookSecretResolver
{
    string? Resolve(TenantId tenantId, Guid accountId, CommunicationProvider provider);
}

public sealed class ConfigurationCommunicationWebhookSecretResolver(IConfiguration configuration) : ICommunicationWebhookSecretResolver
{
    public string? Resolve(TenantId tenantId, Guid accountId, CommunicationProvider provider) =>
        configuration[$"TODIR_COMMUNICATION_{provider.ToString().ToUpperInvariant()}_WEBHOOK_SECRET"];
}

public sealed record CommunicationInboundAcceptance(Guid EventId, bool AlreadyAccepted);
public sealed record CommunicationDeliveryAcceptance(CommunicationOperationStatus Status, bool AlreadyAccepted, bool OperationFound);

public sealed class CommunicationInboundService(NpgsqlDataSource dataSource)
{
    public async Task<bool> IsWebhookAccountAuthorizedAsync(TenantId tenantId, Guid accountId, CommunicationProvider provider, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select exists(select 1 from platform.communication_account where tenant_id=$1 and id=$2 and provider=$3 and enabled=true)", connection, transaction);
        Add(command, tenantId.Value, accountId, provider.ToString());
        var authorized = (bool)(await command.ExecuteScalarAsync(ct) ?? false);
        await transaction.CommitAsync(ct);
        return authorized;
    }

    public async Task<CommunicationInboundAcceptance> AcceptAsync(TenantId tenantId, Guid accountId, NormalizedInboundCommunication inbound, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(inbound.ProviderEventReference)) throw new CommunicationException("communication.inbound_event_reference_required");
        if (string.IsNullOrWhiteSpace(inbound.Sender)) throw new CommunicationException("communication.inbound_sender_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var eventId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into platform.communication_inbound_event(tenant_id,id,account_id,provider,provider_event_reference,sender,recipient,text_body,provider_message_reference,media_references,occurred_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10::jsonb,$11) on conflict (tenant_id,provider,provider_event_reference) do nothing returning id", connection, transaction))
        {
            Add(insert, tenantId.Value, eventId, accountId, inbound.Provider.ToString(), inbound.ProviderEventReference, inbound.Sender, (object?)inbound.Recipient ?? DBNull.Value, (object?)inbound.Text ?? DBNull.Value, (object?)inbound.ProviderMessageReference ?? DBNull.Value, JsonSerializer.Serialize(inbound.MediaReferences ?? []), inbound.OccurredAt);
            var inserted = await insert.ExecuteScalarAsync(ct);
            if (inserted is not Guid acceptedId)
            {
                await using var existing = new NpgsqlCommand("select id from platform.communication_inbound_event where tenant_id=$1 and provider=$2 and provider_event_reference=$3", connection, transaction);
                Add(existing, tenantId.Value, inbound.Provider.ToString(), inbound.ProviderEventReference);
                var existingId = await existing.ExecuteScalarAsync(ct);
                await transaction.CommitAsync(ct);
                return new(existingId is Guid priorId ? priorId : eventId, true);
            }
            eventId = acceptedId;
        }
        var payload = JsonSerializer.Serialize(inbound);
        await using (var outbox = new NpgsqlCommand("insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status,next_attempt_at) values($1,'CommunicationInboundAcceptedV1',$2::jsonb,$3,$4,$5,$5,'communication','Pending',$4)", connection, transaction))
        {
            Add(outbox, Guid.CreateVersion7(), payload, tenantId.Value, inbound.OccurredAt, eventId);
            await outbox.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return new(eventId, false);
    }

    public async Task<CommunicationDeliveryAcceptance> ApplyDeliveryAsync(TenantId tenantId, Guid accountId, CommunicationProvider provider, string eventReference, string messageReference, CommunicationOperationStatus status, DateTimeOffset occurredAt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(eventReference) || string.IsNullOrWhiteSpace(messageReference)) throw new CommunicationException("communication.delivery_reference_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var eventId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into platform.communication_delivery_event(tenant_id,id,account_id,provider,provider_event_reference,provider_message_reference,status,occurred_at) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict (tenant_id,provider,provider_event_reference) do nothing", connection, transaction))
        {
            Add(insert, tenantId.Value, eventId, accountId, provider.ToString(), eventReference, messageReference, status.ToString(), occurredAt);
            var inserted = await insert.ExecuteNonQueryAsync(ct);
            if (inserted == 0)
            {
                await using var duplicate = new NpgsqlCommand("select status from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2 and provider_reference=$3", connection, transaction);
                Add(duplicate, tenantId.Value, accountId, messageReference);
                var duplicateStatus = await duplicate.ExecuteScalarAsync(ct) as string;
                await transaction.CommitAsync(ct);
                return new(duplicateStatus is null ? CommunicationOperationStatus.Unknown : Enum.Parse<CommunicationOperationStatus>(duplicateStatus), true, duplicateStatus is not null);
            }
        }
        await using var update = new NpgsqlCommand("update platform.communication_outbound_operation set status=$1,sent_at=case when $1 in ('Sent','Delivered','Read') then coalesce(sent_at,$2) else sent_at end where tenant_id=$3 and account_id=$4 and provider_reference=$5 and (status not in ('Read','Delivered') or ($1='Read' and status='Delivered'))", connection, transaction);
        Add(update, status.ToString(), occurredAt, tenantId.Value, accountId, messageReference);
        var changed = await update.ExecuteNonQueryAsync(ct);
        await using var current = new NpgsqlCommand("select status from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2 and provider_reference=$3", connection, transaction);
        Add(current, tenantId.Value, accountId, messageReference);
        var currentStatus = await current.ExecuteScalarAsync(ct) as string;
        await transaction.CommitAsync(ct);
        return new(currentStatus is null ? CommunicationOperationStatus.Unknown : Enum.Parse<CommunicationOperationStatus>(currentStatus), false, changed > 0 || currentStatus is not null);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
}
