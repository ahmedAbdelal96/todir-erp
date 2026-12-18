using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using Core.Transactions;

namespace Core.Services;

public sealed class NpgsqlPlatformApprovalCapability(NpgsqlDataSource dataSource, TimeProvider clock) : IPlatformApprovalCapability, ITransactionalPlatformApprovalCapability
{
    private static readonly Dictionary<(string Owner, string EntityType), string> DecisionPermissions =
        new Dictionary<(string, string), string>(StringTupleComparer.OrdinalIgnoreCase)
        {
            [("planning", "submission_unit")] = "planning.versions.approve",
            [("planning", "budget_override")] = "planning.budget_control.override.approve",
            [("purchasing", "purchase_requisition")] = "purchasing.request.approve",
            [("expenses", "expense")] = "expenses.approve",
            [("expenses", "expense_policy_exception")] = "expenses.approve",
            [("expenses", "business_advance_write_off")] = "expenses.approve",
            [("fixed-assets", "asset-impairment")] = "assets.impair",
            [("fixed-assets", "asset-revaluation")] = "assets.revalue"
        };

    public async Task<PlatformApprovalRequestResult> RequestAsync(ITransactionContext context, TenantId tenantId, Guid actorId, Guid membershipId,
        Guid legalEntityId, string ownerModule, string ownerEntityType, Guid ownerEntityId, long resourceVersion, Guid? policyVersionId,
        string? reason, string requesterPermission, CancellationToken cancellationToken = default)
    {
        EnsureSupportedOwner(ownerModule, ownerEntityType);
        if (actorId == Guid.Empty || membershipId == Guid.Empty || ownerEntityId == Guid.Empty || resourceVersion < 1)
            throw new InvalidOperationException("platform.approval_request_invalid");
        await EnsureAuthorizedAsync(context.Connection, context.Transaction, tenantId, actorId, membershipId, legalEntityId, requesterPermission, cancellationToken);
        if (string.Equals(ownerModule, "purchasing", StringComparison.OrdinalIgnoreCase) && string.Equals(ownerEntityType, "purchase_requisition", StringComparison.OrdinalIgnoreCase))
            policyVersionId = await NpgsqlPlatformApprovalResponsibilityCapability.ResolveCurrentPolicyIdAsync(
                context.Connection, context.Transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, clock.GetUtcNow(), cancellationToken);
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("insert into platform.approval_request(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,requested_by,request_reason,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,'Pending',$9,$10,$11) on conflict(tenant_id,owner_module,owner_entity_type,owner_entity_id,resource_version) do update set request_reason=platform.approval_request.request_reason returning id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by", context.Connection, context.Transaction);
        Add(command, tenantId.Value, id, legalEntityId, ownerModule.Trim(), ownerEntityType.Trim(), ownerEntityId, resourceVersion,
            (object?)policyVersionId ?? DBNull.Value, actorId, (object?)reason ?? DBNull.Value, clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_request_failed");
        return Read(reader);
    }

    public async Task<PlatformApprovalRequestResult> RecoverLegacyRequestAsync(ITransactionContext context, TenantId tenantId,
        Guid actorId, Guid membershipId, Guid legalEntityId, Guid ownerEntityId, long resourceVersion,
        Guid historicalRequesterId, string recoveryReason, CancellationToken cancellationToken = default)
    {
        const string ownerModule = "purchasing";
        const string ownerEntityType = "purchase_requisition";
        if (actorId == Guid.Empty || membershipId == Guid.Empty || ownerEntityId == Guid.Empty ||
            historicalRequesterId == Guid.Empty || resourceVersion < 1 || string.IsNullOrWhiteSpace(recoveryReason) ||
            recoveryReason.Trim().Length > 500)
            throw new InvalidOperationException("platform.approval_recovery_request_invalid");

        await EnsureAuthorizedAsync(context.Connection, context.Transaction, tenantId, actorId, membershipId,
            legalEntityId, "purchasing.settings.manage", cancellationToken);
        var policyId = await NpgsqlPlatformApprovalResponsibilityCapability.ResolveCurrentPolicyIdAsync(
            context.Connection, context.Transaction, tenantId, legalEntityId, ownerModule, ownerEntityType,
            clock.GetUtcNow(), cancellationToken);
        if (policyId is null) throw new InvalidOperationException("platform.approval_recovery_responsibility_missing");

        const string eligibleSql = """
            select count(distinct m.id)
            from platform.approval_responsibility_member rm
            join platform.approval_responsibility_policy p on p.tenant_id=rm.tenant_id and p.id=rm.policy_id
            join platform.membership m on m.tenant_id=rm.tenant_id and m.id=rm.membership_id and m.status='Active'
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
            where rm.tenant_id=$1 and p.id=$2 and p.status='Active'
              and exists(select 1 from platform.membership_role_assignment ra
                join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                join platform.role_permission rp on rp.tenant_id=ra.tenant_id and rp.role_id=ra.role_id
                  and rp.permission_code='purchasing.request.approve'
                where ra.tenant_id=m.tenant_id and ra.membership_id=m.id
                  and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$3)))
            """;
        await using (var eligible = new NpgsqlCommand(eligibleSql, context.Connection, context.Transaction))
        {
            Add(eligible, tenantId.Value, policyId.Value, legalEntityId);
            if (Convert.ToInt32(await eligible.ExecuteScalarAsync(cancellationToken),
                    System.Globalization.CultureInfo.InvariantCulture) == 0)
                throw new InvalidOperationException("platform.approval_recovery_responsibility_ineligible");
        }

        await using (var requester = new NpgsqlCommand(
            "select exists(select 1 from platform.identity where tenant_id=$1 and id=$2)",
            context.Connection, context.Transaction))
        {
            Add(requester, tenantId.Value, historicalRequesterId);
            if (!Convert.ToBoolean(await requester.ExecuteScalarAsync(cancellationToken),
                    System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidOperationException("platform.approval_recovery_requester_unverifiable");
        }

        await using var command = new NpgsqlCommand("""
            insert into platform.approval_request
                (tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,
                 policy_version_id,state,requested_by,request_reason,created_at)
            values($1,$2,$3,'purchasing','purchase_requisition',$4,$5,$6,'Pending',$7,$8,$9)
            on conflict(tenant_id,owner_module,owner_entity_type,owner_entity_id,resource_version) do nothing
            returning id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,
                      policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by
            """, context.Connection, context.Transaction);
        var newId = Guid.CreateVersion7();
        Add(command, tenantId.Value, newId, legalEntityId, ownerEntityId, resourceVersion, policyId.Value,
            historicalRequesterId, recoveryReason.Trim(), clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken)) return Read(reader);
        await reader.CloseAsync();

        await using var existing = new NpgsqlCommand("""
            select id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,
                   policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by
            from platform.approval_request
            where tenant_id=$1 and owner_module='purchasing' and owner_entity_type='purchase_requisition'
              and owner_entity_id=$2 and resource_version=$3
            for update
            """, context.Connection, context.Transaction);
        Add(existing, tenantId.Value, ownerEntityId, resourceVersion);
        await using var existingReader = await existing.ExecuteReaderAsync(cancellationToken);
        if (!await existingReader.ReadAsync(cancellationToken))
            throw new InvalidOperationException("platform.approval_recovery_conflict");
        var result = Read(existingReader);
        await existingReader.CloseAsync();
        if (result.LegalEntityId != legalEntityId || result.RequestedBy != historicalRequesterId || result.State != "Pending")
            throw new InvalidOperationException("platform.approval_recovery_ambiguous");
        if (result.PolicyVersionId != policyId)
        {
            await using var rebind = new NpgsqlCommand("""
                update platform.approval_request set policy_version_id=$4
                where tenant_id=$1 and id=$2 and state='Pending' and policy_version_id is not distinct from $3
                """, context.Connection, context.Transaction);
            Add(rebind, tenantId.Value, result.Id, (object?)result.PolicyVersionId ?? DBNull.Value, policyId.Value);
            if (await rebind.ExecuteNonQueryAsync(cancellationToken) != 1)
                throw new InvalidOperationException("platform.approval_recovery_conflict");
            result = result with { PolicyVersionId = policyId };
        }
        return result;
    }

    public async Task<PlatformApprovalRequestResult> DecideAsync(ITransactionContext context, TenantId tenantId, Guid actorId, Guid membershipId,
        Guid requestId, string decision, string? reason, CancellationToken cancellationToken = default)
    {
        if (decision is not ("Approved" or "Rejected")) throw new InvalidOperationException("platform.approval_decision_invalid");
        await AcquireDecisionScopeLockBeforeApprovalRowAsync(context.Connection, context.Transaction, tenantId, requestId,
            cancellationToken);
        await using var scope = new NpgsqlCommand("select legal_entity_id,owner_module,owner_entity_type,requested_by,policy_version_id from platform.approval_request where tenant_id=$1 and id=$2 for update", context.Connection, context.Transaction);
        Add(scope, tenantId.Value, requestId);
        await using var scopeReader = await scope.ExecuteReaderAsync(cancellationToken);
        if (!await scopeReader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_not_found");
        var entity = scopeReader.GetGuid(0); var owner = scopeReader.GetString(1); var type = scopeReader.GetString(2); var requestedBy = scopeReader.GetGuid(3); var policyVersionId = scopeReader.IsDBNull(4) ? (Guid?)null : scopeReader.GetGuid(4);
        await scopeReader.CloseAsync();
        var permission = EnsureSupportedOwner(owner, type);
        await EnsureAuthorizedAsync(context.Connection, context.Transaction, tenantId, actorId, membershipId, entity, permission, cancellationToken);
        await NpgsqlPlatformApprovalResponsibilityCapability.EnsureCurrentResponsibilityAsync(context.Connection,
            context.Transaction, tenantId, actorId, membershipId, entity, requestedBy, owner, type, policyVersionId, clock.GetUtcNow(), cancellationToken);
        await using var command = new NpgsqlCommand("update platform.approval_request set state=$3,decided_by=$4,decision_reason=$5,decided_at=$6 where tenant_id=$1 and id=$2 and state='Pending' and requested_by <> $4 returning id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by", context.Connection, context.Transaction);
        Add(command, tenantId.Value, requestId, decision, actorId, (object?)reason ?? DBNull.Value, clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_stale_or_unauthorized");
        return Read(reader);
    }

    public async Task<PlatformApprovalRequestResult> RequestAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, string ownerModule, string ownerEntityType, Guid ownerEntityId, long resourceVersion, Guid? policyVersionId, string? reason, string requesterPermission = "platform.approval.request", CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || membershipId == Guid.Empty || ownerEntityId == Guid.Empty || resourceVersion < 1) throw new InvalidOperationException("platform.approval_request_invalid");
        EnsureSupportedOwner(ownerModule, ownerEntityType);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken); await EnsureAuthorizedAsync(connection, transaction, tenantId, actorId, membershipId, legalEntityId, requesterPermission, cancellationToken);
        if (string.Equals(ownerModule, "purchasing", StringComparison.OrdinalIgnoreCase) && string.Equals(ownerEntityType, "purchase_requisition", StringComparison.OrdinalIgnoreCase))
            policyVersionId = await NpgsqlPlatformApprovalResponsibilityCapability.ResolveCurrentPolicyIdAsync(
                connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, clock.GetUtcNow(), cancellationToken);
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("insert into platform.approval_request(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,requested_by,request_reason,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,'Pending',$9,$10,$11) on conflict(tenant_id,owner_module,owner_entity_type,owner_entity_id,resource_version) do update set request_reason=platform.approval_request.request_reason returning id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by", connection, transaction);
        Add(command, tenantId.Value, id, legalEntityId, ownerModule.Trim(), ownerEntityType.Trim(), ownerEntityId, resourceVersion, (object?)policyVersionId ?? DBNull.Value, actorId, (object?)reason ?? DBNull.Value, clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_request_failed"); var result = Read(reader); await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return result;
    }

    public async Task<PlatformApprovalRequestResult> DecideAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid requestId, string decision, string? reason, CancellationToken cancellationToken = default)
    {
        if (decision is not ("Approved" or "Rejected")) throw new InvalidOperationException("platform.approval_decision_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await AcquireDecisionScopeLockBeforeApprovalRowAsync(connection, transaction, tenantId, requestId, cancellationToken);
        await using var scope = new NpgsqlCommand("select legal_entity_id,owner_module,owner_entity_type,requested_by,policy_version_id from platform.approval_request where tenant_id=$1 and id=$2 for update", connection, transaction); Add(scope, tenantId.Value, requestId); await using var scopeReader = await scope.ExecuteReaderAsync(cancellationToken); if (!await scopeReader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_not_found"); var legalEntityId = scopeReader.GetGuid(0); var ownerModule = scopeReader.GetString(1); var ownerEntityType = scopeReader.GetString(2); var requestedBy = scopeReader.GetGuid(3); var policyVersionId = scopeReader.IsDBNull(4) ? (Guid?)null : scopeReader.GetGuid(4); await scopeReader.CloseAsync(); var decisionPermission = EnsureSupportedOwner(ownerModule, ownerEntityType);
        await EnsureAuthorizedAsync(connection, transaction, tenantId, actorId, membershipId, legalEntityId, decisionPermission, cancellationToken);
        await NpgsqlPlatformApprovalResponsibilityCapability.EnsureCurrentResponsibilityAsync(connection, transaction,
            tenantId, actorId, membershipId, legalEntityId, requestedBy, ownerModule, ownerEntityType, policyVersionId, clock.GetUtcNow(), cancellationToken);
        await using var command = new NpgsqlCommand("update platform.approval_request set state=$4,decided_by=$5,decision_reason=$6,decided_at=$7 where tenant_id=$1 and id=$2 and state='Pending' and requested_by <> $5 returning id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by", connection, transaction);
        Add(command, tenantId.Value, requestId, actorId, decision, actorId, (object?)reason ?? DBNull.Value, clock.GetUtcNow());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_stale_or_unauthorized"); var result = Read(reader); await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return result;
    }

    public async Task<PlatformApprovalRequestResult?> GetAsync(TenantId tenantId, Guid requestId, CancellationToken cancellationToken = default)
    { await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken); await SetTenantAsync(connection, transaction, tenantId, cancellationToken); await using var command = new NpgsqlCommand("select id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,state,decided_by,decision_reason,created_at,decided_at,request_reason,requested_by from platform.approval_request where tenant_id=$1 and id=$2", connection, transaction); Add(command, tenantId.Value, requestId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); var result = await reader.ReadAsync(cancellationToken) ? Read(reader) : null; await reader.CloseAsync(); await transaction.CommitAsync(cancellationToken); return result; }

    private static PlatformApprovalRequestResult Read(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetGuid(4), reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.IsDBNull(9) ? null : reader.GetString(9), reader.GetFieldValue<DateTimeOffset>(10), reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11), reader.IsDBNull(12) ? null : reader.GetString(12), reader.IsDBNull(13) ? null : reader.GetGuid(13));
    private static async Task AcquireDecisionScopeLockBeforeApprovalRowAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var lookup = new NpgsqlCommand("select legal_entity_id,owner_module,owner_entity_type from platform.approval_request where tenant_id=$1 and id=$2", connection, transaction);
        Add(lookup, tenantId.Value, requestId);
        await using var reader = await lookup.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_not_found");
        var legalEntityId = reader.GetGuid(0);
        var ownerModule = reader.GetString(1);
        var ownerEntityType = reader.GetString(2);
        await reader.CloseAsync();
        await NpgsqlPlatformApprovalResponsibilityCapability.AcquireDecisionScopeLockAsync(connection, transaction,
            tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
    }
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); Add(command, tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }
    private async Task EnsureAuthorizedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, string permissionCode, CancellationToken ct)
    {
        const string sql = "select exists(select 1 from platform.membership m join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=a.role_id where m.tenant_id=$1 and m.id=$2 and m.identity_id=$3 and m.status='Active' and r.is_active and p.permission_code=$4 and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$5))) or exists(select 1 from platform.approval_delegation d where d.tenant_id=$1 and d.legal_entity_id=$5 and d.delegate_id=$3 and d.permission_code=$4 and d.status='Active' and d.effective_from <= $6 and d.effective_to > $6 and exists(select 1 from platform.membership delegate_membership join platform.membership_role_assignment delegate_assignment on delegate_assignment.tenant_id=delegate_membership.tenant_id and delegate_assignment.membership_id=delegate_membership.id join platform.role delegate_role on delegate_role.tenant_id=delegate_assignment.tenant_id and delegate_role.id=delegate_assignment.role_id join platform.role_permission delegate_permission on delegate_permission.tenant_id=delegate_role.tenant_id and delegate_permission.role_id=delegate_role.id where delegate_membership.tenant_id=d.tenant_id and delegate_membership.identity_id=d.delegator_id and delegate_membership.status='Active' and delegate_role.is_active and delegate_permission.permission_code=d.permission_code and (delegate_assignment.scope_type='Tenant' or (delegate_assignment.scope_type='LegalEntity' and delegate_assignment.scope_id=d.legal_entity_id))) and exists(select 1 from platform.membership delegate_target where delegate_target.tenant_id=$1 and delegate_target.id=$2 and delegate_target.identity_id=$3 and delegate_target.status='Active'))";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, membershipId, actorId, permissionCode, legalEntityId, clock.GetUtcNow());
        if (!Convert.ToBoolean(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture)) throw new InvalidOperationException("platform.approval_unauthorized");
    }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }

    internal static string EnsureSupportedOwner(string ownerModule, string ownerEntityType) =>
        DecisionPermissions.TryGetValue((ownerModule.Trim(), ownerEntityType.Trim()), out var permission)
            ? permission
            : throw new InvalidOperationException("platform.approval_owner_unsupported");

    private sealed class StringTupleComparer : IEqualityComparer<(string Owner, string EntityType)>
    {
        public static StringTupleComparer OrdinalIgnoreCase { get; } = new();
        public bool Equals((string Owner, string EntityType) x, (string Owner, string EntityType) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Owner, y.Owner) && StringComparer.OrdinalIgnoreCase.Equals(x.EntityType, y.EntityType);
        public int GetHashCode((string Owner, string EntityType) value) => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(value.Owner), StringComparer.OrdinalIgnoreCase.GetHashCode(value.EntityType));
    }
}
