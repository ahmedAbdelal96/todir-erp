using Npgsql;

namespace Core.ControlPlane;

public interface IControlPlaneOperatorAuthority
{
    Task<IReadOnlySet<string>> LoadPermissionsAsync(Guid identityId, CancellationToken cancellationToken = default);
    Task<bool> IsAuthorizedAsync(Guid identityId, string permissionCode, CancellationToken cancellationToken = default);
    Task<Guid?> LoadManagingTenantAsync(Guid identityId, CancellationToken cancellationToken = default);
    Task<long> SetPermissionsAsync(Guid actorIdentityId, Guid targetIdentityId, long expectedVersion, IReadOnlyCollection<string> permissions, string status, string reason, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneOperatorAuthority(NpgsqlDataSource dataSource) : IControlPlaneOperatorAuthority
{
    public async Task<IReadOnlySet<string>> LoadPermissionsAsync(Guid identityId, CancellationToken cancellationToken = default)
    {
        if (identityId == Guid.Empty) return new HashSet<string>(StringComparer.Ordinal);
        const string sql = "select p.permission_code from platform.control_plane_operator o join platform.control_plane_operator_permission p using (identity_id) where o.identity_id = $1 and o.status = 'Active' order by p.permission_code";
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(identityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken)) permissions.Add(reader.GetString(0));
        return permissions;
    }

    public async Task<bool> IsAuthorizedAsync(Guid identityId, string permissionCode, CancellationToken cancellationToken = default)
    {
        if (identityId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode)) return false;
        const string sql = "select exists (select 1 from platform.control_plane_operator o join platform.control_plane_operator_permission p using (identity_id) where o.identity_id = $1 and o.status = 'Active' and p.permission_code = $2)";
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(identityId);
        command.Parameters.AddWithValue(permissionCode.Trim().ToLowerInvariant());
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    public async Task<Guid?> LoadManagingTenantAsync(Guid identityId, CancellationToken cancellationToken = default)
    {
        if (identityId == Guid.Empty) return null;
        const string sql = "select o.tenant_id from platform.control_plane_operator o join platform.control_plane_operator_permission p on p.identity_id=o.identity_id where o.identity_id=$1 and o.status='Active' and p.permission_code='control_plane.operator.manage' limit 1";
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(identityId);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid tenantId ? tenantId : null;
    }

    public async Task<long> SetPermissionsAsync(Guid actorIdentityId, Guid targetIdentityId, long expectedVersion, IReadOnlyCollection<string> permissions, string status, string reason, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select platform.set_control_plane_operator_permissions($1,$2,$3,$4,$5,$6)", connection);
        command.Parameters.AddWithValue(actorIdentityId);
        command.Parameters.AddWithValue(targetIdentityId);
        command.Parameters.AddWithValue(expectedVersion);
        command.Parameters.AddWithValue(permissions.Select(code => code.Trim().ToLowerInvariant()).ToArray());
        command.Parameters.AddWithValue(status);
        command.Parameters.AddWithValue(reason.Trim());
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("control_plane.operator_update_failed"));
    }
}

public sealed class UnavailableControlPlaneOperatorAuthority : IControlPlaneOperatorAuthority
{
    public Task<IReadOnlySet<string>> LoadPermissionsAsync(Guid identityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));
    public Task<bool> IsAuthorizedAsync(Guid identityId, string permissionCode, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<Guid?> LoadManagingTenantAsync(Guid identityId, CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);
    public Task<long> SetPermissionsAsync(Guid actorIdentityId, Guid targetIdentityId, long expectedVersion, IReadOnlyCollection<string> permissions, string status, string reason, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.authority_unavailable");
}
