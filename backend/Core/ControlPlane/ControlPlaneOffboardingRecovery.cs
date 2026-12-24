using Core.Identity;
using Core.Security;
using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneOffboardingResult(int RevokedWebSessions, int RevokedMobileSessions, int RevokedSupportGrants);

/// <summary>Resumes persisted commercial termination intent using each revocation owner's existing capability.</summary>
public sealed class ControlPlaneOffboardingRecovery(NpgsqlDataSource dataSource, ISessionService sessions,
    IMobileSessionService mobileSessions, ISupportAccessWorkflow supportAccess)
{
    public async Task<ControlPlaneOffboardingResult> CompleteAsync(Guid customerId, Guid tenantId, long requestVersion, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // Prevent restoring access while the independently durable revocations are running.
        await NpgsqlControlPlaneAccessRestrictionService.LockTenantAsync(connection, transaction, tenantId, cancellationToken);
        Guid actorId;
        await using (var operation = new NpgsqlCommand("select requested_by,status,revoked_web_sessions,revoked_mobile_sessions,revoked_support_grants from platform.control_plane_offboarding where customer_id=$1 and tenant_id=$2 and request_version=$3 for update", connection, transaction))
        {
            operation.Parameters.AddWithValue(customerId); operation.Parameters.AddWithValue(tenantId); operation.Parameters.AddWithValue(requestVersion);
            await using var reader = await operation.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneInquiryException("control_plane.offboarding_not_found");
            if (reader.GetString(1) == "Completed")
                return new(reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4));
            actorId = reader.GetGuid(0);
        }
        await using (var restriction = new NpgsqlCommand("select exists(select 1 from platform.control_plane_access_restriction where tenant_id=$1 and status='Blocked')", connection, transaction))
        {
            restriction.Parameters.AddWithValue(tenantId);
            if (await restriction.ExecuteScalarAsync(cancellationToken) is not true)
                throw new ControlPlaneInquiryException("control_plane.offboarding_restriction_missing", true);
        }
        // Owner revocations are idempotent; if any fails, the Pending intent remains
        // blocked and the next API retry or Worker scan repeats them safely.
        var web = await sessions.RevokeTenantAsync(new(tenantId), "customer_offboarded", cancellationToken);
        var mobile = await mobileSessions.RevokeTenantAsync(new(tenantId), "customer_offboarded", cancellationToken);
        var grants = await supportAccess.RevokeAllAsync(new(tenantId), actorId, "Commercial termination and safe offboarding", cancellationToken);
        await using var update = new NpgsqlCommand("update platform.control_plane_offboarding set status='Completed',completed_at=now(),revoked_web_sessions=$4,revoked_mobile_sessions=$5,revoked_support_grants=$6 where customer_id=$1 and tenant_id=$2 and request_version=$3 and status='Pending'", connection, transaction);
        update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(tenantId); update.Parameters.AddWithValue(requestVersion);
        update.Parameters.AddWithValue(web); update.Parameters.AddWithValue(mobile); update.Parameters.AddWithValue(grants);
        if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneInquiryException("control_plane.offboarding_state_conflict", true);
        await transaction.CommitAsync(cancellationToken);
        return new(web, mobile, grants);
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        var operations = new List<(Guid CustomerId, Guid TenantId, long RequestVersion)>();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var command = new NpgsqlCommand("select customer_id,tenant_id,request_version from platform.control_plane_offboarding where status='Pending' order by requested_at,tenant_id limit 100", connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) operations.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetInt64(2)));
        var failure = false;
        foreach (var operation in operations)
        {
            try { await CompleteAsync(operation.CustomerId, operation.TenantId, operation.RequestVersion, cancellationToken); }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException and not StackOverflowException) { failure = true; }
        }
        if (failure) throw new InvalidOperationException("control_plane.offboarding_recovery_pending");
    }
}
