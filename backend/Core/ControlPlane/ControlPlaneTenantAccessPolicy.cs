using Npgsql;

namespace Core.ControlPlane;

/// <summary>Marks tenant self-service operations available to the provisioned company administrator after expiry.</summary>
public sealed record AllowExpiredTenantAdministrator;

public interface IControlPlaneTenantAccessPolicy
{
    Task<bool> IsRequestAllowedAsync(Guid tenantId, Guid identityId, bool isLimitedSelfServiceEndpoint, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneTenantAccessPolicy(NpgsqlDataSource dataSource) : IControlPlaneTenantAccessPolicy
{
    public static bool Evaluate(bool hasCommercialRecord, bool hasCurrentTerm, bool manuallyBlocked, bool isLimitedSelfServiceEndpoint, bool isDesignatedAdministrator) =>
        !manuallyBlocked && (!hasCommercialRecord || hasCurrentTerm || isLimitedSelfServiceEndpoint && isDesignatedAdministrator);

    public async Task<bool> IsRequestAllowedAsync(Guid tenantId, Guid identityId, bool isLimitedSelfServiceEndpoint, CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || identityId == Guid.Empty) return false;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            context.Parameters.AddWithValue(tenantId.ToString("D"));
            await context.ExecuteNonQueryAsync(cancellationToken);
        }
        const string statusSql = """
            select
                exists(select 1 from platform.control_plane_subscription where tenant_id=$1)
                or exists(select 1 from platform.control_plane_trial where tenant_id=$1),
                exists(select 1 from platform.control_plane_subscription where tenant_id=$1 and status in ('Active','Scheduled') and starts_at<=now() and valid_until>now())
                or exists(select 1 from platform.control_plane_trial where tenant_id=$1 and status in ('Active','Scheduled') and starts_at<=now() and expires_at>now())
                or exists(select 1 from platform.control_plane_subscription_renewal r join platform.control_plane_subscription s on s.id=r.subscription_id where s.tenant_id=$1 and s.status in ('Active','Expired') and r.status='Scheduled' and r.starts_at<=now() and r.valid_until>now()),
                exists(select 1 from platform.control_plane_access_restriction where tenant_id=$1 and status='Blocked')
            """;
        bool hasCommercialRecord; bool hasCurrentTerm; bool manuallyBlocked;
        await using (var status = new NpgsqlCommand(statusSql, connection, transaction))
        {
            status.Parameters.AddWithValue(tenantId);
            await using var reader = await status.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) return false;
            hasCommercialRecord = reader.GetBoolean(0); hasCurrentTerm = reader.GetBoolean(1); manuallyBlocked = reader.GetBoolean(2);
        }
        if (Evaluate(hasCommercialRecord, hasCurrentTerm, manuallyBlocked, false, false)) return true;
        if (manuallyBlocked || !hasCommercialRecord || hasCurrentTerm || !isLimitedSelfServiceEndpoint) return false;

        const string administratorSql = """
            select exists(
                select 1
                  from platform.control_plane_provisioning p
                  join platform.control_plane_provisioning_audit a on a.provisioning_id=p.id and a.action='AdministratorReady'
                  join platform.membership m on m.tenant_id=p.tenant_id and m.identity_id=$2 and m.status='Active'
                  join platform.membership_role_assignment assignment on assignment.tenant_id=m.tenant_id and assignment.membership_id=m.id
                  join platform.role r on r.tenant_id=assignment.tenant_id and r.id=assignment.role_id and r.code='company_administrator' and r.is_active
                 where p.tenant_id=$1 and p.status='Ready' and (a.details->>'identityId')::uuid=$2
            )
            """;
        await using var administrator = new NpgsqlCommand(administratorSql, connection, transaction);
        administrator.Parameters.AddWithValue(tenantId); administrator.Parameters.AddWithValue(identityId);
        var isDesignatedAdministrator = (bool)(await administrator.ExecuteScalarAsync(cancellationToken) ?? false);
        var allowed = Evaluate(hasCommercialRecord, hasCurrentTerm, manuallyBlocked, isLimitedSelfServiceEndpoint, isDesignatedAdministrator);
        await transaction.CommitAsync(cancellationToken);
        return allowed;
    }
}

public sealed class NoControlPlaneTenantAccessPolicy : IControlPlaneTenantAccessPolicy
{
    // A missing persistence authority cannot establish whether a tenant is expired or blocked.
    public Task<bool> IsRequestAllowedAsync(Guid tenantId, Guid identityId, bool isLimitedSelfServiceEndpoint, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class UnavailableControlPlaneTenantAccessPolicy : IControlPlaneTenantAccessPolicy
{
    public Task<bool> IsRequestAllowedAsync(Guid tenantId, Guid identityId, bool isLimitedSelfServiceEndpoint, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
