using System.Text;
using Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class NotificationDeviceAcceptanceTests
{
    [Fact]
    public async Task DeviceTokensRotateAndRevokeWithinTheirIdentityMembershipAndMobileSession()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the notification device acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the notification device acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the authorized Development tenant id for the P6 acceptance gate."));
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var principals = new List<(Guid MembershipId, Guid IdentityId)>();
        await using (var select = new NpgsqlCommand("select distinct on(m.identity_id) m.id,m.identity_id from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.status='Active' and i.status='Active' order by m.identity_id,m.id limit 2", admin))
        {
            select.Parameters.AddWithValue(tenantId);
            await using var reader = await select.ExecuteReaderAsync();
            while (await reader.ReadAsync()) principals.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }
        Assert.Equal(2, principals.Count);
        var firstSessionId = Guid.CreateVersion7(); var secondSessionId = Guid.CreateVersion7();
        var firstDeviceId = Guid.CreateVersion7(); var secondDeviceId = Guid.CreateVersion7(); var otherDeviceId = Guid.CreateVersion7();
        var firstToken = $"p6-push-token-{Guid.CreateVersion7():N}"; var rotatedToken = $"p6-push-token-{Guid.CreateVersion7():N}";
        await InsertSessionAsync(admin, tenantId, principals[0], firstSessionId);
        await InsertSessionAsync(admin, tenantId, principals[1], secondSessionId);
        try
        {
            await using var source = NpgsqlDataSource.Create(runtimeConnectionString);
            var devices = new NpgsqlPlatformNotificationDeviceRegistry(source, new EphemeralDataProtectionProvider());
            var initial = await devices.RegisterAsync(new TenantId(tenantId), principals[0].IdentityId, principals[0].MembershipId, firstSessionId,
                new(firstDeviceId, "iOS", firstToken, "en"));
            Assert.Equal(firstDeviceId, initial.DeviceId);
            var rotated = await devices.RegisterAsync(new TenantId(tenantId), principals[0].IdentityId, principals[0].MembershipId, firstSessionId,
                new(firstDeviceId, "iOS", rotatedToken, "ar"));
            Assert.Equal(firstDeviceId, rotated.DeviceId);
            Assert.Equal("ar", rotated.Language);
            Assert.True(rotated.UpdatedAt >= initial.UpdatedAt);
            await devices.RegisterAsync(new TenantId(tenantId), principals[0].IdentityId, principals[0].MembershipId, firstSessionId,
                new(secondDeviceId, "Android", $"p6-push-token-{Guid.CreateVersion7():N}", "ar"));
            await devices.RegisterAsync(new TenantId(tenantId), principals[1].IdentityId, principals[1].MembershipId, secondSessionId,
                new(otherDeviceId, "Android", $"p6-push-token-{Guid.CreateVersion7():N}", "en"));
            Assert.False(await devices.RemoveAsync(new TenantId(tenantId), principals[1].IdentityId, principals[1].MembershipId, firstDeviceId));
            Assert.Equal(2, await CountAsync(admin, tenantId, principals[0].MembershipId));
            Assert.Equal(1, await CountAsync(admin, tenantId, principals[1].MembershipId));
            Assert.True(await IsTokenProtectedAsync(admin, tenantId, firstDeviceId, rotatedToken));
            await devices.RevokeSessionAsync(tenantId, firstSessionId);
            await ExecuteAsync(admin, "update platform.mobile_session set status='Revoked',revoked_at=now(),revoked_reason='p6_acceptance_logout' where tenant_id=$1 and id=$2", tenantId, firstSessionId);
            Assert.Equal(0, await CountAsync(admin, tenantId, principals[0].MembershipId));
            var denied = await Assert.ThrowsAsync<InvalidOperationException>(() => devices.RegisterAsync(new TenantId(tenantId), principals[0].IdentityId,
                principals[0].MembershipId, firstSessionId, new(firstDeviceId, "iOS", firstToken, "en")));
            Assert.Equal("platform.notification_device_session_invalid", denied.Message);
            Assert.Equal(1, await CountAsync(admin, tenantId, principals[1].MembershipId));
        }
        finally
        {
            await ExecuteAsync(admin, "delete from platform.notification_device where tenant_id=$1 and device_id=any($2)", tenantId, new[] { firstDeviceId, secondDeviceId, otherDeviceId });
            await ExecuteAsync(admin, "delete from platform.mobile_session where tenant_id=$1 and id=any($2)", tenantId, new[] { firstSessionId, secondSessionId });
        }
    }

    private static async Task InsertSessionAsync(NpgsqlConnection admin, Guid tenantId, (Guid MembershipId, Guid IdentityId) principal, Guid sessionId)
    {
        await ExecuteAsync(admin, "insert into platform.mobile_session(id,tenant_id,identity_id,membership_id,created_at,expires_at,security_stamp,status) values($1,$2,$3,$4,now(),now()+interval '1 day',$5,'Active')",
            sessionId, tenantId, principal.IdentityId, principal.MembershipId, Guid.CreateVersion7());
    }

    private static async Task<int> CountAsync(NpgsqlConnection admin, Guid tenantId, Guid membershipId)
    {
        await using var command = new NpgsqlCommand("select count(*) from platform.notification_device where tenant_id=$1 and membership_id=$2 and revoked_at is null", admin);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(membershipId); return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<bool> IsTokenProtectedAsync(NpgsqlConnection admin, Guid tenantId, Guid deviceId, string token)
    {
        await using var command = new NpgsqlCommand("select token_ciphertext,token_fingerprint from platform.notification_device where tenant_id=$1 and device_id=$2", admin);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(deviceId); await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync()); var ciphertext = reader.GetFieldValue<byte[]>(0); var fingerprint = reader.GetFieldValue<byte[]>(1);
        return !Encoding.UTF8.GetString(ciphertext).Contains(token, StringComparison.Ordinal) && fingerprint.Length == 32;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        await command.ExecuteNonQueryAsync();
    }
}
