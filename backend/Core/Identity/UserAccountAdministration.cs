using System.Security.Cryptography;
using System.Text;
using Npgsql;
using NpgsqlTypes;
using Shared.Primitives.Identifiers;
using Core.Services;

namespace Core.Identity;

public sealed record UserAccountSummary(
    Guid Id,
    Guid TenantId,
    string Name,
    string Email,
    string LoginPrefix,
    string Status,
    bool MustChangePassword,
    DateTimeOffset CreatedAt);

public sealed record CreatedUserAccount(UserAccountSummary User, string TemporaryPassword);
public sealed record UserAccountPage(IReadOnlyList<UserAccountSummary> Items, int TotalCount, int Page, int PageSize);

public interface IUserAccountAdminStore
{
    Task<CreatedUserAccount> CreateAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default);
    Task<CreatedUserAccount> CreateControlPlaneOperatorAsync(TenantId tenantId, Guid actorIdentityId, string name, string emailPrefix, IReadOnlyCollection<string> permissions, string reason, CancellationToken cancellationToken = default);
    Task<CreatedUserAccount> CreateInitialAdministratorAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default);
    Task<UserAccountPage> ListAsync(TenantId tenantId, string? search, bool? active, int offset, int limit, CancellationToken cancellationToken = default);
    Task<UserAccountSummary?> FindAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default);
    Task<bool> RenameAsync(TenantId tenantId, IdentityId identityId, string name, CancellationToken cancellationToken = default);
    Task<bool> RenameLoginPrefixAsync(TenantId tenantId, IdentityId identityId, string emailPrefix, CancellationToken cancellationToken = default);
    Task<bool> SetActiveAsync(TenantId tenantId, IdentityId identityId, bool active, CancellationToken cancellationToken = default);
    Task<string?> ResetPasswordAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default);
    Task<string> ChangeLoginDomainAsync(TenantId tenantId, string loginDomain, CancellationToken cancellationToken = default);
    Task<string?> LoadLoginDomainAsync(TenantId tenantId, CancellationToken cancellationToken = default);
}

public sealed class NullUserAccountAdminStore : IUserAccountAdminStore, Shared.Contracts.Platform.IPlatformMembershipLifecycleCapability
{
    public Task<CreatedUserAccount> CreateAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default) => throw new InvalidOperationException("identity.storage_unavailable");
    public Task<CreatedUserAccount> CreateControlPlaneOperatorAsync(TenantId tenantId, Guid actorIdentityId, string name, string emailPrefix, IReadOnlyCollection<string> permissions, string reason, CancellationToken cancellationToken = default) => throw new InvalidOperationException("identity.storage_unavailable");
    public Task<CreatedUserAccount> CreateInitialAdministratorAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default) => throw new InvalidOperationException("identity.storage_unavailable");
    public Task<UserAccountPage> ListAsync(TenantId tenantId, string? search, bool? active, int offset, int limit, CancellationToken cancellationToken = default) => Task.FromResult(new UserAccountPage([], 0, offset / Math.Max(1, limit) + 1, limit));
    public Task<UserAccountSummary?> FindAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default) => Task.FromResult<UserAccountSummary?>(null);
    public Task<bool> RenameAsync(TenantId tenantId, IdentityId identityId, string name, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<bool> RenameLoginPrefixAsync(TenantId tenantId, IdentityId identityId, string emailPrefix, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<bool> SetActiveAsync(TenantId tenantId, IdentityId identityId, bool active, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<string?> ResetPasswordAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task<string> ChangeLoginDomainAsync(TenantId tenantId, string loginDomain, CancellationToken cancellationToken = default) => throw new InvalidOperationException("identity.storage_unavailable");
    public Task<string?> LoadLoginDomainAsync(TenantId tenantId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task<bool> DeactivateMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class NpgsqlUserAccountAdminStore(NpgsqlDataSource dataSource, IAuditWriter audit, TimeProvider clock, Core.Entitlements.IEntitlementVerifier entitlementVerifier) : IUserAccountAdminStore, Shared.Contracts.Platform.IPlatformMembershipLifecycleCapability
{
    public async Task<bool> DeactivateMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken = default)
    {
        if (membershipId == Guid.Empty || string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Trim().Length > 100) return false;
        Guid identityId;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            // Membership revocation can remove the last operator's ability to sign in.
            if (await LoadTenantForUpdateAsync(connection, transaction, tenantId, cancellationToken) is null) return false;
            await using (var lastAdmin = new NpgsqlCommand("select exists(select 1 from platform.membership m join platform.control_plane_operator o on o.identity_id=m.identity_id and o.tenant_id=m.tenant_id join platform.control_plane_operator_permission p on p.identity_id=o.identity_id join platform.identity i on i.id=m.identity_id and i.tenant_id=m.tenant_id where m.tenant_id=$1 and m.id=$2 and m.status='Active' and i.status='Active' and o.status='Active' and p.permission_code='control_plane.operator.manage') and not exists(select 1 from platform.membership m join platform.control_plane_operator o on o.identity_id=m.identity_id and o.tenant_id=m.tenant_id join platform.control_plane_operator_permission p on p.identity_id=o.identity_id join platform.identity i on i.id=m.identity_id and i.tenant_id=m.tenant_id where m.tenant_id=$1 and m.id<>$2 and m.status='Active' and i.status='Active' and o.status='Active' and p.permission_code='control_plane.operator.manage')", connection, transaction))
            {
                lastAdmin.Parameters.AddWithValue(tenantId.Value);
                lastAdmin.Parameters.AddWithValue(membershipId);
                if (await lastAdmin.ExecuteScalarAsync(cancellationToken) is true)
                    throw new InvalidOperationException("control_plane.last_operator_admin_protected");
            }
            await using var command = new NpgsqlCommand("update platform.membership set status='Revoked',version=version+1 where tenant_id=$1 and id=$2 and status='Active' returning identity_id", connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(membershipId);
            var identity = await command.ExecuteScalarAsync(cancellationToken);
            if (identity is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return false;
            }
            identityId = (Guid)identity;
            await using (var devices = new NpgsqlCommand("update platform.notification_device set revoked_at=coalesce(revoked_at,now()),updated_at=now() where tenant_id=$1 and membership_id=$2 and revoked_at is null", connection, transaction))
            {
                devices.Parameters.AddWithValue(tenantId.Value); devices.Parameters.AddWithValue(membershipId); await devices.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var invalidate = new NpgsqlCommand("update platform.identity set security_stamp=$1,version=version+1 where tenant_id=$2 and id=$3 and status='Active'", connection, transaction))
            {
                invalidate.Parameters.AddWithValue(Guid.CreateVersion7()); invalidate.Parameters.AddWithValue(tenantId.Value); invalidate.Parameters.AddWithValue(identityId);
                await invalidate.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var challenges = new NpgsqlCommand("delete from platform.auth_challenge where identity_id=$1", connection, transaction))
            {
                challenges.Parameters.AddWithValue(identityId); await challenges.ExecuteNonQueryAsync(cancellationToken);
            }
            var now = clock.GetUtcNow();
            var cleanReason = reasonCode.Trim();
            await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "System", null, membershipId, "identity", "membership_deactivated_by_hr", "membership", membershipId, null,
                System.Text.Json.JsonSerializer.Serialize(new { identityId, status = "Revoked", source = "hr", reasonCode = cleanReason }), cleanReason, "worker", Guid.CreateVersion7(), null, now, null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return true;
    }

    public async Task<CreatedUserAccount> CreateAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default)
        => await CreateInternalAsync(tenantId, name, emailPrefix, roleIds, false, cancellationToken);

    public async Task<CreatedUserAccount> CreateInitialAdministratorAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default)
        => await CreateInternalAsync(tenantId, name, emailPrefix, roleIds, true, cancellationToken);

    public Task<CreatedUserAccount> CreateControlPlaneOperatorAsync(TenantId tenantId, Guid actorIdentityId, string name, string emailPrefix, IReadOnlyCollection<string> permissions, string reason, CancellationToken cancellationToken = default)
        => CreateInternalAsync(tenantId, name, emailPrefix, [], false, cancellationToken, new OperatorGrant(actorIdentityId, permissions, reason));

    private sealed record OperatorGrant(Guid ActorIdentityId, IReadOnlyCollection<string> Permissions, string Reason);

    private async Task<CreatedUserAccount> CreateInternalAsync(TenantId tenantId, string name, string emailPrefix, IReadOnlyCollection<Guid> roleIds, bool allowProvisioningTenant, CancellationToken cancellationToken, OperatorGrant? operatorGrant = null)
    {
        var cleanName = ValidateName(name);
        var prefix = LoginDomainConventions.NormalizePrefix(emailPrefix);
        var password = CreateTemporaryPassword();
        var identityId = IdentityId.New();
        var membershipId = MembershipId.New();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var domain = await LoadTenantForUpdateAsync(connection, transaction, tenantId, cancellationToken);
        if (domain is null) throw new InvalidOperationException("tenant.not_found");
        if (!string.Equals(domain.Value.Status, "Active", StringComparison.OrdinalIgnoreCase)
            && !(allowProvisioningTenant && string.Equals(domain.Value.Status, "Provisioning", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("tenant.unavailable");
        await EnforceUserLimitAsync(connection, transaction, tenantId, cancellationToken);
        var email = LoginDomainConventions.BuildEmail(prefix, domain.Value.Domain);
        try
        {
            await using (var identity = new NpgsqlCommand("insert into platform.identity (id, tenant_id, email, normalized_email, login_prefix, name, email_verified, password_hash, must_change_password, status, created_at, security_stamp, version) values ($1, $2, $3, $4, $5, $6, false, $7, true, 'Active', $8, $9, 1)", connection, transaction))
            {
                identity.Parameters.AddWithValue(identityId.Value); identity.Parameters.AddWithValue(tenantId.Value); identity.Parameters.AddWithValue(email); identity.Parameters.AddWithValue(IdentityConventions.NormalizeEmail(email)); identity.Parameters.AddWithValue(prefix); identity.Parameters.AddWithValue(cleanName); identity.Parameters.AddWithValue(IdentityConventions.HashPassword(password)); identity.Parameters.AddWithValue(clock.GetUtcNow()); identity.Parameters.AddWithValue(Guid.CreateVersion7());
                await identity.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var subject = new NpgsqlCommand("insert into platform.membership (id, tenant_id, identity_id, display_name, status, created_at, version) values ($1, $2, $3, $4, 'Active', $5, 1)", connection, transaction))
            {
                subject.Parameters.AddWithValue(membershipId.Value); subject.Parameters.AddWithValue(tenantId.Value); subject.Parameters.AddWithValue(identityId.Value); subject.Parameters.AddWithValue(cleanName); subject.Parameters.AddWithValue(clock.GetUtcNow());
                await subject.ExecuteNonQueryAsync(cancellationToken);
            }
            if (roleIds.Count > 0)
            {
                await using var roles = new NpgsqlCommand("insert into platform.membership_role_assignment (tenant_id, membership_id, role_id, scope_type) select @tenant_id, @membership_id, role.id, 'Tenant' from platform.role role where role.tenant_id = @tenant_id and role.id = any(@role_ids) and role.is_active", connection, transaction);
                roles.Parameters.AddWithValue("tenant_id", tenantId.Value); roles.Parameters.AddWithValue("membership_id", membershipId.Value); roles.Parameters.AddWithValue("role_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, roleIds.ToArray());
                if (await roles.ExecuteNonQueryAsync(cancellationToken) != roleIds.Count) throw new InvalidOperationException("identity.role_assignment_invalid");
            }
            // Employee identity and seller authority are one business operation. A rejected
            // grant must roll back the identity and membership, not leave an orphan account.
            if (operatorGrant is not null)
            {
                await using var grant = new NpgsqlCommand("select platform.set_control_plane_operator_permissions($1,$2,$3,$4,$5,$6)", connection, transaction);
                grant.Parameters.AddWithValue(operatorGrant.ActorIdentityId);
                grant.Parameters.AddWithValue(identityId.Value);
                grant.Parameters.AddWithValue(0L);
                grant.Parameters.AddWithValue(operatorGrant.Permissions.Select(code => code.Trim().ToLowerInvariant()).ToArray());
                grant.Parameters.AddWithValue("Active");
                grant.Parameters.AddWithValue(operatorGrant.Reason.Trim());
                if (await grant.ExecuteScalarAsync(cancellationToken) is not long version || version != 1L)
                    throw new InvalidOperationException("control_plane.operator_update_failed");
                await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", operatorGrant.ActorIdentityId, null, "identity", "user_created", "User", identityId.Value, null, null, operatorGrant.Reason.Trim(), "api", Guid.CreateVersion7(), null, clock.GetUtcNow(), null), cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new InvalidOperationException("identity.email_prefix_already_used", exception);
        }
        var result = new UserAccountSummary(identityId.Value, tenantId.Value, cleanName, email, prefix, "Active", true, clock.GetUtcNow());
        if (operatorGrant is null) await WriteAuditAsync(tenantId, identityId.Value, "user_created", cancellationToken);
        return new(result, password);
    }

    public async Task<UserAccountPage> ListAsync(TenantId tenantId, string? search, bool? active, int offset, int limit, CancellationToken cancellationToken = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(limit), "identity.pagination_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var countCommand = new NpgsqlCommand("select count(*) from platform.identity where tenant_id = $1 and ($2::text is null or lower(name) like lower($2) || '%' or normalized_email like upper($2) || '%') and ($3::boolean is null or status = case when $3 then 'Active' else 'Suspended' end)", connection, transaction);
        countCommand.Parameters.AddWithValue(tenantId.Value); countCommand.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value); countCommand.Parameters.AddWithValue((object?)active ?? DBNull.Value);
        var total = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        await using var command = new NpgsqlCommand("select id, tenant_id, name, email, login_prefix, status, must_change_password, created_at from platform.identity where tenant_id = $1 and ($2::text is null or lower(name) like lower($2) || '%' or normalized_email like upper($2) || '%') and ($3::boolean is null or status = case when $3 then 'Active' else 'Suspended' end) order by name, id limit $4 offset $5", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value); command.Parameters.AddWithValue((object?)active ?? DBNull.Value); command.Parameters.AddWithValue(limit); command.Parameters.AddWithValue(offset);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var users = new List<UserAccountSummary>();
        while (await reader.ReadAsync(cancellationToken)) users.Add(ReadSummary(reader));
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return new UserAccountPage(users, total, offset / limit + 1, limit);
    }

    public async Task<UserAccountSummary?> FindAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select id, tenant_id, name, email, login_prefix, status, must_change_password, created_at from platform.identity where tenant_id = $1 and id = $2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(identityId.Value);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        var result = await reader.ReadAsync(cancellationToken) ? ReadSummary(reader) : null;
        await reader.DisposeAsync(); await transaction.CommitAsync(cancellationToken); return result;
    }

    public Task<bool> RenameAsync(TenantId tenantId, IdentityId identityId, string name, CancellationToken cancellationToken = default) => UpdateNameAsync(tenantId, identityId, ValidateName(name), cancellationToken);

    private async Task<bool> UpdateNameAsync(TenantId tenantId, IdentityId identityId, string name, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.identity set name = $1, version = version + 1 where tenant_id = $2 and id = $3 and status <> 'Revoked'", connection, transaction); command.Parameters.AddWithValue(name); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(identityId.Value); var changed = await command.ExecuteNonQueryAsync(cancellationToken) == 1; await transaction.CommitAsync(cancellationToken); if (changed) await WriteAuditAsync(tenantId, identityId.Value, "user_name_changed", cancellationToken); return changed;
    }

    public async Task<bool> RenameLoginPrefixAsync(TenantId tenantId, IdentityId identityId, string emailPrefix, CancellationToken cancellationToken = default)
    {
        var prefix = LoginDomainConventions.NormalizePrefix(emailPrefix);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var domain = await LoadTenantForUpdateAsync(connection, transaction, tenantId, cancellationToken); if (domain is null) return false;
        var email = LoginDomainConventions.BuildEmail(prefix, domain.Value.Domain);
        try
        {
            await using var command = new NpgsqlCommand("update platform.identity set login_prefix = $1, email = $2, normalized_email = $3, security_stamp = $4, version = version + 1 where tenant_id = $5 and id = $6 and status <> 'Revoked'", connection, transaction); command.Parameters.AddWithValue(prefix); command.Parameters.AddWithValue(email); command.Parameters.AddWithValue(IdentityConventions.NormalizeEmail(email)); command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(identityId.Value); if (await command.ExecuteNonQueryAsync(cancellationToken) != 1) return false;
            await using var invalidate = new NpgsqlCommand("delete from platform.auth_challenge where identity_id = $1", connection, transaction); invalidate.Parameters.AddWithValue(identityId.Value); await invalidate.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken); await WriteAuditAsync(tenantId, identityId.Value, "login_email_changed", cancellationToken); return true;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation) { await transaction.RollbackAsync(cancellationToken); throw new InvalidOperationException("identity.email_prefix_already_used", exception); }
    }

    public async Task<bool> SetActiveAsync(TenantId tenantId, IdentityId identityId, bool active, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        // Serialize identity availability with operator permission changes for this platform tenant.
        if (await LoadTenantForUpdateAsync(connection, transaction, tenantId, cancellationToken) is null) return false;
        string? priorStatus;
        await using (var lockIdentity = new NpgsqlCommand("select status from platform.identity where tenant_id=$1 and id=$2 and status<>'Revoked' for update", connection, transaction))
        {
            lockIdentity.Parameters.AddWithValue(tenantId.Value); lockIdentity.Parameters.AddWithValue(identityId.Value);
            priorStatus = (string?)await lockIdentity.ExecuteScalarAsync(cancellationToken);
        }
        if (priorStatus is null) { await transaction.CommitAsync(cancellationToken); return false; }
        if (!active && priorStatus == "Active")
        {
            await using var lastAdmin = new NpgsqlCommand("select exists(select 1 from platform.control_plane_operator o join platform.control_plane_operator_permission p on p.identity_id=o.identity_id join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id join platform.membership m on m.identity_id=i.id and m.tenant_id=i.tenant_id where o.tenant_id=$1 and o.identity_id=$2 and o.status='Active' and m.status='Active' and p.permission_code='control_plane.operator.manage') and not exists(select 1 from platform.control_plane_operator o join platform.control_plane_operator_permission p on p.identity_id=o.identity_id join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id join platform.membership m on m.identity_id=i.id and m.tenant_id=i.tenant_id where o.tenant_id=$1 and o.identity_id<>$2 and o.status='Active' and i.status='Active' and m.status='Active' and p.permission_code='control_plane.operator.manage')", connection, transaction);
            lastAdmin.Parameters.AddWithValue(tenantId.Value);
            lastAdmin.Parameters.AddWithValue(identityId.Value);
            if (await lastAdmin.ExecuteScalarAsync(cancellationToken) is true)
                throw new InvalidOperationException("control_plane.last_operator_admin_protected");
        }
        if (active && priorStatus != "Active")
        {
            await EnforceUserLimitAsync(connection, transaction, tenantId, cancellationToken);
        }
        await using var command = new NpgsqlCommand("update platform.identity set status = $1, security_stamp = $2, version = version + 1 where tenant_id = $3 and id = $4 and status <> 'Revoked'", connection, transaction); command.Parameters.AddWithValue(active ? "Active" : "Suspended"); command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(identityId.Value); var changed = await command.ExecuteNonQueryAsync(cancellationToken) == 1;
        if (!active)
        {
            await using var invalidate = new NpgsqlCommand("delete from platform.auth_challenge where identity_id = $1", connection, transaction); invalidate.Parameters.AddWithValue(identityId.Value); await invalidate.ExecuteNonQueryAsync(cancellationToken);
            await using var devices = new NpgsqlCommand("update platform.notification_device set revoked_at=coalesce(revoked_at,now()),updated_at=now() where tenant_id=$1 and identity_id=$2 and revoked_at is null", connection, transaction);
            devices.Parameters.AddWithValue(tenantId.Value); devices.Parameters.AddWithValue(identityId.Value); await devices.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken); if (changed) await WriteAuditAsync(tenantId, identityId.Value, active ? "user_reactivated" : "user_deactivated", cancellationToken); return changed;
    }

    public async Task<string?> ResetPasswordAsync(TenantId tenantId, IdentityId identityId, CancellationToken cancellationToken = default)
    {
        var password = CreateTemporaryPassword();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.identity set password_hash = $1, must_change_password = true, security_stamp = $2, failed_login_count = 0, locked_until = null, version = version + 1 where tenant_id = $3 and id = $4 and status = 'Active'", connection, transaction); command.Parameters.AddWithValue(IdentityConventions.HashPassword(password)); command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(identityId.Value); if (await command.ExecuteNonQueryAsync(cancellationToken) != 1) return null;
        await using var invalidate = new NpgsqlCommand("delete from platform.auth_challenge where identity_id = $1", connection, transaction); invalidate.Parameters.AddWithValue(identityId.Value); await invalidate.ExecuteNonQueryAsync(cancellationToken); await transaction.CommitAsync(cancellationToken); await WriteAuditAsync(tenantId, identityId.Value, "password_reset", cancellationToken); return password;
    }

    public async Task<string> ChangeLoginDomainAsync(TenantId tenantId, string loginDomain, CancellationToken cancellationToken = default)
    {
        var domain = LoginDomainConventions.NormalizeDomain(loginDomain);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var current = await LoadTenantForUpdateAsync(connection, transaction, tenantId, cancellationToken) ?? throw new InvalidOperationException("tenant.not_found");
        if (string.Equals(current.Domain, domain, StringComparison.OrdinalIgnoreCase))
        {
            await transaction.CommitAsync(cancellationToken);
            return domain;
        }
        try
        {
            await using var tenantConflict = new NpgsqlCommand("select 1 from platform.tenant where normalized_login_domain = $1 and id <> $2 limit 1", connection, transaction);
            tenantConflict.Parameters.AddWithValue(domain); tenantConflict.Parameters.AddWithValue(tenantId.Value);
            if (await tenantConflict.ExecuteScalarAsync(cancellationToken) is not null) throw new InvalidOperationException("tenant.login_domain_already_used");
            await using var emailConflict = new NpgsqlCommand("select 1 from platform.identity where normalized_email in (select upper(login_prefix || '@' || $1) from platform.identity where tenant_id = $2) and tenant_id <> $2 limit 1", connection, transaction);
            emailConflict.Parameters.AddWithValue(domain); emailConflict.Parameters.AddWithValue(tenantId.Value);
            if (await emailConflict.ExecuteScalarAsync(cancellationToken) is not null) throw new InvalidOperationException("tenant.login_domain_already_used");
            await using var users = new NpgsqlCommand("update platform.identity set email = login_prefix || '@' || $1, normalized_email = upper(login_prefix || '@' || $1), security_stamp = gen_random_uuid(), version = version + 1 where tenant_id = $2", connection, transaction);
            users.Parameters.AddWithValue(domain); users.Parameters.AddWithValue(tenantId.Value); await users.ExecuteNonQueryAsync(cancellationToken);
            await using var tenant = new NpgsqlCommand("update platform.tenant set login_domain = $1, normalized_login_domain = $2, version = version + 1 where id = $3", connection, transaction);
            tenant.Parameters.AddWithValue(domain); tenant.Parameters.AddWithValue(domain); tenant.Parameters.AddWithValue(tenantId.Value); await tenant.ExecuteNonQueryAsync(cancellationToken);
            await using var invalidate = new NpgsqlCommand("delete from platform.auth_challenge where identity_id in (select id from platform.identity where tenant_id = $1)", connection, transaction);
            invalidate.Parameters.AddWithValue(tenantId.Value); await invalidate.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new InvalidOperationException("tenant.login_domain_already_used", exception);
        }
        await WriteAuditAsync(tenantId, tenantId.Value, "login_domain_changed", cancellationToken);
        return domain;
    }

    public async Task<string?> LoadLoginDomainAsync(TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select login_domain from platform.tenant where id = $1", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        var domain = (string?)await command.ExecuteScalarAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return domain;
    }

    private static async Task<(string Domain, string Status)?> LoadTenantForUpdateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select login_domain, status from platform.tenant where id = $1 for update", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken); return await reader.ReadAsync(cancellationToken) ? (reader.GetString(0), reader.GetString(1)) : null;
    }

    private async Task WriteAuditAsync(TenantId tenantId, Guid entityId, string action, CancellationToken cancellationToken) => await audit.WriteAsync(new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "User", null, null, "identity", action, "User", entityId, null, null, null, "api", Guid.CreateVersion7(), null, clock.GetUtcNow(), null), cancellationToken);
    private static string ValidateName(string name) { ArgumentException.ThrowIfNullOrWhiteSpace(name); var clean = name.Trim(); if (clean.Length > 200) throw new ArgumentException("identity.name_invalid", nameof(name)); return clean; }

    private async Task EnforceUserLimitAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var snapshotCommand = new NpgsqlCommand("select snapshot_version,issued_at,valid_until,key_id,modules::text,features::text,limits::text,signature from platform.entitlement_snapshot where tenant_id=$1 order by snapshot_version desc limit 1 for share", connection, transaction);
        snapshotCommand.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await snapshotCommand.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return;
        var snapshot = new Core.Entitlements.EntitlementSnapshot(tenantId, reader.GetInt64(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetString(3), System.Text.Json.JsonSerializer.Deserialize<HashSet<string>>(reader.GetString(4)) ?? [], System.Text.Json.JsonSerializer.Deserialize<HashSet<string>>(reader.GetString(5)) ?? [], System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, long>>(reader.GetString(6)) ?? [], reader.GetString(7));
        await reader.DisposeAsync();
        if (!snapshot.Limits.TryGetValue("users", out var maximumUsers)) return;
        if (!entitlementVerifier.Verify(snapshot)) throw new InvalidOperationException("identity.entitlement_unavailable");
        await using var count = new NpgsqlCommand("select count(*) from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.status='Active' and i.status='Active'", connection, transaction);
        count.Parameters.AddWithValue(tenantId.Value);
        var activeUsers = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        if (activeUsers >= maximumUsers) throw new InvalidOperationException("identity.user_limit_reached");
    }

    private static string CreateTemporaryPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', 'A').Replace('/', 'B').TrimEnd('=') + "a1A!";
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id', $1, true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(cancellationToken); }
    private static UserAccountSummary ReadSummary(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetBoolean(6), reader.GetFieldValue<DateTimeOffset>(7));
}
