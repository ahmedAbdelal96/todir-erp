using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class NpgsqlPlatformNotificationDeviceRegistry(NpgsqlDataSource dataSource, IDataProtectionProvider protectionProvider)
    : IPlatformNotificationDeviceRegistry
{
    private readonly IDataProtector tokenProtector = protectionProvider.CreateProtector("platform-notification-device-token-v1");

    public async Task<NotificationDeviceReceipt> RegisterAsync(TenantId tenantId, Guid identityId, Guid membershipId,
        Guid mobileSessionId, NotificationDeviceRegistration registration, CancellationToken cancellationToken = default)
    {
        if (registration.DeviceId == Guid.Empty || mobileSessionId == Guid.Empty ||
            registration.Platform is not ("Android" or "iOS") || registration.Language is not ("ar" or "en") ||
            string.IsNullOrWhiteSpace(registration.PushToken) || registration.PushToken.Length > 8192)
            throw new InvalidOperationException("platform.notification_device_registration_invalid");
        var ciphertext = Encoding.UTF8.GetBytes(tokenProtector.Protect(registration.PushToken));
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(registration.PushToken));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        const string sql = """
            insert into platform.notification_device(tenant_id,device_id,identity_id,membership_id,mobile_session_id,platform,
                token_ciphertext,token_fingerprint,language,registered_at,updated_at,revoked_at)
            select $1,$2,$3,$4,$5,$6,$7,$8,$9,now(),now(),null
            where exists(select 1 from platform.mobile_session s
                join platform.membership m on m.tenant_id=s.tenant_id and m.id=s.membership_id and m.identity_id=s.identity_id
                join platform.identity i on i.tenant_id=s.tenant_id and i.id=s.identity_id
                where s.tenant_id=$1 and s.id=$5 and s.identity_id=$3 and s.membership_id=$4 and s.status='Active'
                    and s.expires_at>now() and i.status='Active' and m.status='Active')
            on conflict(tenant_id,device_id) do update set mobile_session_id=excluded.mobile_session_id,
                platform=excluded.platform,token_ciphertext=excluded.token_ciphertext,token_fingerprint=excluded.token_fingerprint,
                language=excluded.language,updated_at=now(),revoked_at=null
            where platform.notification_device.identity_id=excluded.identity_id
                and platform.notification_device.membership_id=excluded.membership_id
            returning device_id,platform,language,updated_at
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(registration.DeviceId);
        command.Parameters.AddWithValue(identityId); command.Parameters.AddWithValue(membershipId); command.Parameters.AddWithValue(mobileSessionId);
        command.Parameters.AddWithValue(registration.Platform); command.Parameters.AddWithValue(ciphertext);
        command.Parameters.AddWithValue(fingerprint); command.Parameters.AddWithValue(registration.Language);
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.notification_device_session_invalid");
            var receipt = new NotificationDeviceReceipt(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3));
            await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return receipt;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException("platform.notification_device_token_in_use", exception);
        }
    }

    public async Task<bool> RemoveAsync(TenantId tenantId, Guid identityId, Guid membershipId, Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.notification_device set revoked_at=coalesce(revoked_at,now()),updated_at=now() where tenant_id=$1 and device_id=$2 and identity_id=$3 and membership_id=$4 and revoked_at is null", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(deviceId); command.Parameters.AddWithValue(identityId); command.Parameters.AddWithValue(membershipId);
        var removed = await command.ExecuteNonQueryAsync(cancellationToken) == 1;
        await transaction.CommitAsync(cancellationToken); return removed;
    }

    public async Task RevokeSessionAsync(Guid tenantId, Guid sessionId, CancellationToken cancellationToken = default)
        => await RevokeAsync(tenantId, "mobile_session_id", sessionId, cancellationToken);

    public async Task RevokeIdentityAsync(Guid tenantId, Guid identityId, CancellationToken cancellationToken = default)
        => await RevokeAsync(tenantId, "identity_id", identityId, cancellationToken);

    private async Task RevokeAsync(Guid tenantId, string column, Guid id, CancellationToken cancellationToken)
    {
        if (column is not ("mobile_session_id" or "identity_id")) throw new ArgumentOutOfRangeException(nameof(column));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, new TenantId(tenantId), cancellationToken);
        await using var command = new NpgsqlCommand($"update platform.notification_device set revoked_at=coalesce(revoked_at,now()),updated_at=now() where tenant_id=$1 and {column}=$2 and revoked_at is null", connection, transaction);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(id); await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

public sealed class UnavailablePlatformNotificationDeviceRegistry : IPlatformNotificationDeviceRegistry
{
    public Task<NotificationDeviceReceipt> RegisterAsync(TenantId tenantId, Guid identityId, Guid membershipId, Guid mobileSessionId, NotificationDeviceRegistration registration, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_device_store_unavailable");
    public Task<bool> RemoveAsync(TenantId tenantId, Guid identityId, Guid membershipId, Guid deviceId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_device_store_unavailable");
    public Task RevokeSessionAsync(Guid tenantId, Guid sessionId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_device_store_unavailable");
    public Task RevokeIdentityAsync(Guid tenantId, Guid identityId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("platform.notification_device_store_unavailable");
}
