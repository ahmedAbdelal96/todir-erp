using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneAccessRestriction(Guid TenantId, string Status, string Reason, Guid ChangedBy, DateTimeOffset ChangedAt, long Version);
public sealed record SetControlPlaneAccessRestrictionRequest(long ExpectedVersion, bool Blocked, string Reason);
public sealed class ControlPlaneAccessRestrictionException(string code, bool conflict = false) : Exception(code) { public string Code { get; } = code; public bool Conflict { get; } = conflict; }

public interface IControlPlaneAccessRestrictionService
{
    Task<ControlPlaneAccessRestriction?> LoadAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<ControlPlaneAccessRestriction> SetAsync(Guid actorId, Guid tenantId, SetControlPlaneAccessRestrictionRequest request, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneAccessRestrictionService(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneAccessRestrictionService
{
    public async Task<ControlPlaneAccessRestriction?> LoadAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select tenant_id,status,reason,changed_by,changed_at,version from platform.control_plane_access_restriction where tenant_id=$1", connection);
        command.Parameters.AddWithValue(tenantId); await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetGuid(3), reader.GetFieldValue<DateTimeOffset>(4), reader.GetInt64(5)) : null;
    }

    public async Task<ControlPlaneAccessRestriction> SetAsync(Guid actorId, Guid tenantId, SetControlPlaneAccessRestrictionRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || tenantId == Guid.Empty || request.ExpectedVersion < 0 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500) throw new ControlPlaneAccessRestrictionException("control_plane.access_restriction_invalid");
        var targetStatus = request.Blocked ? "Blocked" : "Restored"; var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var acquire = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction)) { acquire.Parameters.AddWithValue(tenantId.ToString("D")); await acquire.ExecuteNonQueryAsync(cancellationToken); }
        string? previous = null; long version;
        await using (var current = new NpgsqlCommand("select status,version from platform.control_plane_access_restriction where tenant_id=$1 for update", connection, transaction))
        { current.Parameters.AddWithValue(tenantId); await using var reader = await current.ExecuteReaderAsync(cancellationToken); if (await reader.ReadAsync(cancellationToken)) { previous = reader.GetString(0); version = reader.GetInt64(1); } else version = 0; }
        if (version != request.ExpectedVersion) throw new ControlPlaneAccessRestrictionException("control_plane.access_restriction_version_conflict", true);
        if (version == 0 && !request.Blocked) throw new ControlPlaneAccessRestrictionException("control_plane.access_restriction_not_found");
        version++;
        await using (var upsert = new NpgsqlCommand("insert into platform.control_plane_access_restriction(tenant_id,status,reason,changed_by,changed_at,version) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id) do update set status=excluded.status,reason=excluded.reason,changed_by=excluded.changed_by,changed_at=excluded.changed_at,version=excluded.version", connection, transaction))
        { upsert.Parameters.AddWithValue(tenantId); upsert.Parameters.AddWithValue(targetStatus); upsert.Parameters.AddWithValue(request.Reason.Trim()); upsert.Parameters.AddWithValue(actorId); upsert.Parameters.AddWithValue(now); upsert.Parameters.AddWithValue(version); await upsert.ExecuteNonQueryAsync(cancellationToken); }
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_access_restriction_audit(id,tenant_id,actor_identity_id,from_status,to_status,reason) values($1,$2,$3,$4,$5,$6)", connection, transaction))
        { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(tenantId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue((object?)previous ?? DBNull.Value); audit.Parameters.AddWithValue(targetStatus); audit.Parameters.AddWithValue(request.Reason.Trim()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken); return new(tenantId, targetStatus, request.Reason.Trim(), actorId, now, version);
    }
}

public sealed class UnavailableControlPlaneAccessRestrictionService : IControlPlaneAccessRestrictionService
{
    private static ControlPlaneAccessRestrictionException Error() => new("control_plane.access_restriction_unavailable");
    public Task<ControlPlaneAccessRestriction?> LoadAsync(Guid tenantId, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneAccessRestriction> SetAsync(Guid actorId, Guid tenantId, SetControlPlaneAccessRestrictionRequest request, CancellationToken cancellationToken = default) => throw Error();
}
