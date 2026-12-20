using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class NpgsqlPlatformNotificationPreferenceStore(NpgsqlDataSource dataSource) : IPlatformNotificationPreferenceStore
{
    public async Task<NotificationChannelPreferences> GetAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await EnsureMembershipScopeAsync(connection, transaction, tenantId, membershipId, legalEntityId, cancellationToken);
        await using var command = new NpgsqlCommand("select channel,enabled from platform.notification_channel_preference where tenant_id=$1 and membership_id=$2 and legal_entity_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(membershipId); command.Parameters.AddWithValue(legalEntityId);
        var email = false; var whatsapp = false;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (reader.GetString(0) == "Email") email = reader.GetBoolean(1);
            else if (reader.GetString(0) == "WhatsApp") whatsapp = reader.GetBoolean(1);
        }
        await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken);
        return new(legalEntityId, email, whatsapp);
    }

    public async Task<NotificationChannelPreferences> SaveAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId,
        NotificationChannelPreferences preferences, CancellationToken cancellationToken = default)
    {
        if (preferences.LegalEntityId != legalEntityId) throw new InvalidOperationException("platform.notification_preference_scope_mismatch");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await EnsureMembershipScopeAsync(connection, transaction, tenantId, membershipId, legalEntityId, cancellationToken);
        await using (var scopeLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            scopeLock.Parameters.AddWithValue($"notification-channel-preference:{tenantId.Value:D}:{membershipId:D}:{legalEntityId:D}");
            await scopeLock.ExecuteScalarAsync(cancellationToken);
        }
        foreach (var (channel, enabled) in new[] { ("Email", preferences.EmailEnabled), ("WhatsApp", preferences.WhatsAppEnabled) })
        {
            await using var command = new NpgsqlCommand("insert into platform.notification_channel_preference(tenant_id,membership_id,legal_entity_id,channel,enabled,updated_at) values($1,$2,$3,$4,$5,now()) on conflict(tenant_id,membership_id,legal_entity_id,channel) do update set enabled=excluded.enabled,updated_at=excluded.updated_at", connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(membershipId); command.Parameters.AddWithValue(legalEntityId); command.Parameters.AddWithValue(channel); command.Parameters.AddWithValue(enabled);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return preferences;
    }

    private static async Task EnsureMembershipScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId,
        Guid membershipId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select exists(select 1 from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active' join platform.legal_entity e on e.tenant_id=m.tenant_id and e.id=$3 and e.status='Active' where m.tenant_id=$1 and m.id=$2 and m.status='Active')", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(membershipId); command.Parameters.AddWithValue(legalEntityId);
        if ((bool?)await command.ExecuteScalarAsync(cancellationToken) != true) throw new InvalidOperationException("platform.notification_preference_scope_denied");
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

public sealed class UnavailablePlatformNotificationPreferenceStore : IPlatformNotificationPreferenceStore
{
    public Task<NotificationChannelPreferences> GetAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_preference_store_unavailable");
    public Task<NotificationChannelPreferences> SaveAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, NotificationChannelPreferences preferences, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_preference_store_unavailable");
}
