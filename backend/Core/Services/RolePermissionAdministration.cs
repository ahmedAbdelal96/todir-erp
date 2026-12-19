using System.Text.Json;
using Core.Transactions;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class RolePermissionMutationException(string code) : InvalidOperationException(code)
{
    public string Code { get; } = code;
}

public interface IRolePermissionAdministration
{
    Task<RoleSummary> ReplacePermissionsAsync(TenantId tenantId, Guid roleId, long expectedVersion,
        IReadOnlyCollection<string> permissionCodes, IReadOnlySet<string> catalog, IReadOnlySet<string> grantablePermissions, Guid actorId, Guid membershipId,
        CancellationToken cancellationToken = default);
}

public sealed class NpgsqlRolePermissionAdministration(NpgsqlDataSource dataSource, TimeProvider clock) : IRolePermissionAdministration
{
    public async Task<RoleSummary> ReplacePermissionsAsync(TenantId tenantId, Guid roleId, long expectedVersion,
        IReadOnlyCollection<string> permissionCodes, IReadOnlySet<string> catalog, IReadOnlySet<string> grantablePermissions, Guid actorId, Guid membershipId,
        CancellationToken cancellationToken = default)
    {
        var requested = permissionCodes.Select(code => code?.Trim() ?? string.Empty).ToArray();
        if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
            throw new RolePermissionMutationException("platform.role_permissions_invalid");
        if (requested.Any(code => code is "*" or "admin" || !catalog.Contains(code)))
            throw new RolePermissionMutationException("platform.permission_unknown");

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var roleCommand = new NpgsqlCommand("select code,name,is_system_template,is_active,version from platform.role where tenant_id=$1 and id=$2 for update", connection, transaction);
        roleCommand.Parameters.AddWithValue(tenantId.Value); roleCommand.Parameters.AddWithValue(roleId);
        string code; string name; bool systemTemplate; bool active; long version;
        await using (var reader = await roleCommand.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) throw new RolePermissionMutationException("platform.role_not_found");
            code = reader.GetString(0); name = reader.GetString(1); systemTemplate = reader.GetBoolean(2); active = reader.GetBoolean(3); version = reader.GetInt64(4);
        }
        if (systemTemplate || code is "admin" or "administrator") throw new RolePermissionMutationException("platform.role_protected");
        if (version != expectedVersion) throw new RolePermissionMutationException("platform.role_stale");

        var before = new List<string>();
        await using (var permissions = new NpgsqlCommand("select permission_code from platform.role_permission where tenant_id=$1 and role_id=$2 order by permission_code", connection, transaction))
        {
            permissions.Parameters.AddWithValue(tenantId.Value); permissions.Parameters.AddWithValue(roleId);
            await using var reader = await permissions.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) before.Add(reader.GetString(0));
        }
        var after = requested.Order(StringComparer.Ordinal).ToArray();
        if (after.Except(before, StringComparer.Ordinal).Any(permission => !grantablePermissions.Contains(permission)))
            throw new RolePermissionMutationException("platform.permission_grant_forbidden");
        if (before.SequenceEqual(after, StringComparer.Ordinal))
        {
            await transaction.CommitAsync(cancellationToken);
            return new(roleId, code, name, systemTemplate, active, version, before);
        }
        if (!before.Contains("platform.role.manage", StringComparer.Ordinal) && after.Contains("platform.role.manage", StringComparer.Ordinal))
            throw new RolePermissionMutationException("platform.role_escalation_forbidden");

        // A role permission edit must not strand the operator or remove the tenant's last administrator.
        if (!after.Contains("platform.role.manage", StringComparer.Ordinal))
        {
            await using var lockout = new NpgsqlCommand("""
                select
                    exists (
                        select 1 from platform.membership_role_assignment a
                        join platform.membership m on m.tenant_id=a.tenant_id and m.id=a.membership_id and m.status='Active'
                        join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                        join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id and p.permission_code='platform.role.manage'
                        where a.tenant_id=$1 and a.membership_id=$2 and a.role_id<>$3
                    ),
                    exists (
                        select 1 from platform.membership_role_assignment a
                        join platform.membership m on m.tenant_id=a.tenant_id and m.id=a.membership_id and m.status='Active'
                        join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                        join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id and p.permission_code='platform.role.manage'
                        where a.tenant_id=$1 and a.role_id<>$3
                    )
                """, connection, transaction);
            lockout.Parameters.AddWithValue(tenantId.Value); lockout.Parameters.AddWithValue(membershipId); lockout.Parameters.AddWithValue(roleId);
            await using var reader = await lockout.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken) || !reader.GetBoolean(0) || !reader.GetBoolean(1))
                throw new RolePermissionMutationException("platform.role_administrator_lockout");
        }

        await using (var delete = new NpgsqlCommand("delete from platform.role_permission where tenant_id=$1 and role_id=$2", connection, transaction))
        {
            delete.Parameters.AddWithValue(tenantId.Value); delete.Parameters.AddWithValue(roleId);
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }
        foreach (var permission in after)
        {
            await using var insert = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,$3)", connection, transaction);
            insert.Parameters.AddWithValue(tenantId.Value); insert.Parameters.AddWithValue(roleId); insert.Parameters.AddWithValue(permission);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var update = new NpgsqlCommand("update platform.role set version=version+1 where tenant_id=$1 and id=$2 and version=$3 returning version", connection, transaction))
        {
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(roleId); update.Parameters.AddWithValue(expectedVersion);
            version = (long?)await update.ExecuteScalarAsync(cancellationToken) ?? throw new RolePermissionMutationException("platform.role_stale");
        }

        // Role changes invalidate all sessions whose memberships inherit this role.
        await using (var invalidate = new NpgsqlCommand("""
            update platform.identity i set security_stamp=gen_random_uuid(),version=i.version+1
            where i.tenant_id=$1 and i.status='Active' and exists (
                select 1 from platform.membership m join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id
                where m.tenant_id=i.tenant_id and m.identity_id=i.id and m.status='Active' and a.role_id=$2
            )
            """, connection, transaction))
        {
            invalidate.Parameters.AddWithValue(tenantId.Value); invalidate.Parameters.AddWithValue(roleId);
            await invalidate.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var challenges = new NpgsqlCommand("delete from platform.auth_challenge where identity_id in (select i.id from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id where i.tenant_id=$1 and a.role_id=$2)", connection, transaction))
        {
            challenges.Parameters.AddWithValue(tenantId.Value); challenges.Parameters.AddWithValue(roleId);
            await challenges.ExecuteNonQueryAsync(cancellationToken);
        }

        var now = clock.GetUtcNow();
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null,
            "User", actorId, membershipId, "platform", "role_permissions_changed", "role", roleId,
            JsonSerializer.Serialize(before), JsonSerializer.Serialize(after), null, "api", Guid.CreateVersion7(), null, now, null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(roleId, code, name, systemTemplate, active, version, after);
    }
}
