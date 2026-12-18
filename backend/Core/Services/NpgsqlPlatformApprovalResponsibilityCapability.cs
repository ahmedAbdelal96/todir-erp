using System.Text.Json;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class NpgsqlPlatformApprovalResponsibilityCapability(NpgsqlDataSource dataSource, TimeProvider clock)
    : IPlatformApprovalResponsibilityCapability, IPlatformApprovalWorkEligibilityCapability
{
    private const string ApprovalPermission = "purchasing.request.approve";
    private const string ManagePermission = "purchasing.settings.manage";
    private const string OwnerModule = "purchasing";
    private const string OwnerEntityType = "purchase_requisition";

    public async Task<ApprovalResponsibilityConfiguration> GetAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, CancellationToken cancellationToken = default)
    {
        EnsureSupported(ownerModule, ownerEntityType);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var now = clock.GetUtcNow();
        var policies = await ReadPoliciesAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, now, cancellationToken);
        var unroutedPendingCount = await ReadUnroutedPendingCountAsync(connection, transaction, tenantId, legalEntityId, now, cancellationToken);
        if (policies.Current.Count > 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return new(legalEntityId, OwnerModule, OwnerEntityType, "Ambiguous", null, null, policies.LatestVersion,
                null, null, [], unroutedPendingCount);
        }

        var current = policies.Current.SingleOrDefault();
        var selected = current ?? policies.Next;
        var status = current is not null ? "Configured" : selected is not null ? "Scheduled" : "Missing";
        var members = selected is null ? [] : await ReadMembersAsync(connection, transaction, tenantId, legalEntityId,
            selected.Id, cancellationToken);
        if (selected is not null && ((selected.Mode == "Individual" && members.Count != 1) ||
                                     (selected.Mode == "Pool" && members.Count == 0))) status = "Ambiguous";
        await transaction.CommitAsync(cancellationToken);
        return new(legalEntityId, OwnerModule, OwnerEntityType, status, selected?.Mode, selected?.Id,
            policies.LatestVersion, selected?.EffectiveFrom, selected?.EffectiveTo, members, unroutedPendingCount);
    }

    private static async Task<long> ReadUnroutedPendingCountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        const string sql = """
            select count(*)
            from platform.approval_request ar
            where ar.tenant_id=$1 and ar.legal_entity_id=$2 and ar.owner_module='purchasing'
              and ar.owner_entity_type='purchase_requisition' and ar.state='Pending'
              and not exists(
                select 1
                from platform.approval_responsibility_policy p
                join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id
                join platform.membership m on m.tenant_id=rm.tenant_id and m.id=rm.membership_id and m.status='Active'
                join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                where p.tenant_id=ar.tenant_id and p.legal_entity_id=ar.legal_entity_id
                  and p.owner_module=ar.owner_module and p.owner_entity_type=ar.owner_entity_type
                  and p.id=ar.policy_version_id and p.status='Active' and p.effective_from <= $3
                  and (p.effective_to is null or p.effective_to > $3)
                  and ((p.assignment_mode='Individual' and
                        (select count(*) from platform.approval_responsibility_member x where x.tenant_id=p.tenant_id and x.policy_id=p.id)=1)
                    or (p.assignment_mode='Pool' and
                        (select count(*) from platform.approval_responsibility_member x where x.tenant_id=p.tenant_id and x.policy_id=p.id)>0))
                  and (select count(*) from platform.approval_responsibility_policy cp
                    where cp.tenant_id=p.tenant_id and cp.legal_entity_id=p.legal_entity_id
                      and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                      and cp.status='Active' and cp.effective_from <= $3
                      and (cp.effective_to is null or cp.effective_to > $3))=1
                  and i.id <> ar.requested_by
                  and exists(select 1 from platform.membership_role_assignment ra
                    join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                    join platform.role_permission rp on rp.tenant_id=r.tenant_id and rp.role_id=r.id and rp.permission_code='purchasing.request.approve'
                    where ra.tenant_id=m.tenant_id and ra.membership_id=m.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$2)))
              )
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, now);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<ApprovalResponsibilityHistoryPage> GetHistoryAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        EnsureSupported(ownerModule, ownerEntityType);
        var offset = ((long)page - 1) * pageSize;
        if (page < 1 || pageSize is < 1 or > 50 || offset > 100_000)
            throw new InvalidOperationException("platform.approval_responsibility_paging_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        const string countSql = "select count(*) from platform.approval_responsibility_history where tenant_id=$1 and legal_entity_id=$2";
        long total;
        await using (var count = new NpgsqlCommand(countSql, connection, transaction))
        {
            Add(count, tenantId.Value, legalEntityId);
            total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }
        const string sql = "select h.action,m.display_name,h.reason,nullif(h.after_state->>'version','')::bigint,h.occurred_at from platform.approval_responsibility_history h join platform.membership m on m.tenant_id=h.tenant_id and m.id=h.actor_membership_id where h.tenant_id=$1 and h.legal_entity_id=$2 order by h.occurred_at desc,h.id desc offset $3 limit $4";
        var items = new List<ApprovalResponsibilityHistoryItem>(pageSize);
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            Add(command, tenantId.Value, legalEntityId, (int)offset, pageSize);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                items.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetInt64(3), reader.GetFieldValue<DateTimeOffset>(4)));
        }
        await transaction.CommitAsync(cancellationToken);
        return new(items, page, pageSize, checked((int)total));
    }

    public async Task<ApprovalResponsibilityCandidatesPage> GetCandidatesAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, string? search, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        EnsureSupported(ownerModule, ownerEntityType);
        var offset = ((long)page - 1) * pageSize;
        if (page < 1 || pageSize is < 1 or > 50 || offset > 100_000)
            throw new InvalidOperationException("platform.approval_responsibility_paging_invalid");
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (normalizedSearch?.Length > 100) throw new InvalidOperationException("platform.approval_responsibility_search_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        const string sql = """
            select m.id, m.display_name, m.status='Active' and i.status='Active',
                exists(select 1 from platform.membership_role_assignment a
                    join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                    join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id
                    where a.tenant_id=m.tenant_id and a.membership_id=m.id and p.permission_code=$4
                      and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$2)))
            from platform.membership m
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
            where m.tenant_id=$1 and m.status='Active' and i.status='Active' and ($5::text is null or m.display_name ilike '%' || $5 || '%')
            order by m.display_name, m.id offset $6 limit $7
            """;
        const string countSql = "select count(*) from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.status='Active' and i.status='Active' and ($2::text is null or m.display_name ilike '%' || $2 || '%')";
        long total;
        await using (var count = new NpgsqlCommand(countSql, connection, transaction))
        {
            Add(count, tenantId.Value, normalizedSearch);
            total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }
        var result = new List<ApprovalResponsibilityMember>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            Add(command, tenantId.Value, legalEntityId, OwnerModule, ApprovalPermission, normalizedSearch, (int)offset, pageSize);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var active = reader.GetBoolean(2);
                var hasPermission = reader.GetBoolean(3);
                result.Add(new(reader.GetGuid(0), reader.GetString(1), active, hasPermission, active && hasPermission,
                    !active ? "membership_inactive" : !hasPermission ? "permission_missing" : null));
            }
        }
        await transaction.CommitAsync(cancellationToken);
        return new(result, page, pageSize, checked((int)total));
    }

    public async Task<PlatformApprovalWorkPage> GetEligiblePendingAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid legalEntityId, int pageSize, DateTimeOffset? before, Guid? beforeId, Guid? ownerEntityId = null,
        CancellationToken cancellationToken = default)
    {
        if (pageSize is < 1 or > 50 || (before is null) != (beforeId is null))
            throw new InvalidOperationException("platform.approval_work_paging_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        const string sql = """
            with current_actor as (
                select m.id, m.identity_id from platform.membership m
                join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                where m.tenant_id=$1 and m.id=$2 and m.identity_id=$3 and m.status='Active'
            ), active_policies as (
                select p.id,p.assignment_mode,
                  (select count(*) from platform.approval_responsibility_member cm where cm.tenant_id=p.tenant_id and cm.policy_id=p.id) member_count
                from platform.approval_responsibility_policy p
                where p.tenant_id=$1 and p.legal_entity_id=$4 and p.owner_module='purchasing'
                  and p.owner_entity_type='purchase_requisition' and p.status='Active'
                  and p.effective_from <= $5 and (p.effective_to is null or p.effective_to > $5)
            ), current_policy as (
                select id,assignment_mode,member_count from active_policies
                where (select count(*) from active_policies)=1
            )
            select ar.id,ar.owner_entity_id,ar.resource_version,ar.policy_version_id,ar.created_at
            from platform.approval_request ar
            join current_policy p on p.id=ar.policy_version_id
            join platform.approval_responsibility_member assigned on assigned.tenant_id=ar.tenant_id and assigned.policy_id=p.id
            join platform.membership am on am.tenant_id=assigned.tenant_id and am.id=assigned.membership_id and am.status='Active'
            join platform.identity ai on ai.tenant_id=am.tenant_id and ai.id=am.identity_id and ai.status='Active'
            cross join current_actor actor
            where ar.tenant_id=$1 and ar.legal_entity_id=$4 and ar.owner_module='purchasing'
              and ar.owner_entity_type='purchase_requisition' and ar.state='Pending' and ar.requested_by<>actor.identity_id
              and ($10::uuid is null or ar.owner_entity_id=$10)
              and ((p.assignment_mode='Individual' and p.member_count=1) or (p.assignment_mode='Pool' and p.member_count>0))
              and ($6::timestamptz is null or (ar.created_at,ar.id) < ($6,$7))
              and (exists(select 1 from platform.membership_role_assignment ra
                    join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                    join platform.role_permission rp on rp.tenant_id=ra.tenant_id and rp.role_id=ra.role_id and rp.permission_code=$8
                    where ra.tenant_id=$1 and ra.membership_id=am.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$4)))
                and (am.id=actor.id or exists(select 1 from platform.approval_delegation d
                    where d.tenant_id=$1 and d.legal_entity_id=$4 and d.delegator_id=ai.id and d.delegate_id=actor.identity_id
                      and d.permission_code=$8 and d.status='Active' and d.effective_from <= $5 and d.effective_to > $5))
                and exists(select 1 from platform.membership_role_assignment ra
                    join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                    join platform.role_permission rp on rp.tenant_id=ra.tenant_id and rp.role_id=ra.role_id and rp.permission_code=$8
                    where ra.tenant_id=$1 and ra.membership_id=actor.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$4))))
            order by ar.created_at desc,ar.id desc limit $9
            """;
        var items = new List<PlatformApprovalWorkReference>(pageSize);
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            Add(command, tenantId.Value, membershipId, actorId, legalEntityId, clock.GetUtcNow(),
                (object?)before ?? DBNull.Value, (object?)beforeId ?? DBNull.Value, ApprovalPermission, pageSize + 1,
                (object?)ownerEntityId ?? DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                items.Add(new(legalEntityId, reader.GetGuid(0), reader.GetGuid(1), reader.GetInt64(2), reader.GetGuid(3), reader.GetFieldValue<DateTimeOffset>(4)));
        }
        var hasMore = items.Count > pageSize;
        if (hasMore) items.RemoveAt(items.Count - 1);
        var last = items.LastOrDefault();
        await transaction.CommitAsync(cancellationToken);
        return new(items, hasMore ? last?.RequestedAt : null, hasMore ? last?.ApprovalRequestId : null);
    }

    public async Task<IPlatformApprovalWorkReadScope> AcquirePendingWorkReadScopeAsync(TenantId tenantId,
        Guid legalEntityId, CancellationToken cancellationToken = default)
    {
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        NpgsqlTransaction? transaction = null;
        try
        {
            transaction = await connection.BeginTransactionAsync(cancellationToken);
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var command = new NpgsqlCommand(
                "select pg_advisory_xact_lock_shared(hashtextextended($1,0))", connection, transaction);
            Add(command, ResponsibilityScopeLockKey(tenantId.Value, legalEntityId));
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new PendingWorkReadScope(connection, transaction);
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<ApprovalResponsibilityConfiguration> SaveAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid legalEntityId, string ownerModule, string ownerEntityType, SaveApprovalResponsibilityRequest request,
        string? correlationId = null, CancellationToken cancellationToken = default)
    {
        EnsureSupported(ownerModule, ownerEntityType);
        if (request is null || string.IsNullOrWhiteSpace(request.AssignmentMode))
            throw new InvalidOperationException("platform.approval_responsibility_request_invalid");
        var mode = request.AssignmentMode.Trim();
        var ids = request.MembershipIds?.Distinct().ToArray() ?? [];
        if (mode is not ("Individual" or "Pool") || ids.Length == 0 || ids.Length > 100 ||
            (mode == "Individual" && ids.Length != 1) || ids.Any(id => id == Guid.Empty) ||
            request.EffectiveFrom == default || request.EffectiveTo is { } end && end <= request.EffectiveFrom ||
            request.Reason is null || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new InvalidOperationException("platform.approval_responsibility_request_invalid");
        if (correlationId?.Length > 120) correlationId = correlationId[..120];

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await EnsureCanManageAsync(connection, transaction, tenantId, actorId, membershipId, legalEntityId, cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            Add(lockCommand, ResponsibilityScopeLockKey(tenantId.Value, legalEntityId));
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }
        await EnsureEntityExistsAsync(connection, transaction, tenantId, legalEntityId, cancellationToken);
        await EnsureActiveMembershipsAsync(connection, transaction, tenantId, ids, cancellationToken);
        await EnsureApprovalPermissionAsync(connection, transaction, tenantId, legalEntityId, ids, cancellationToken);

        var previous = await ReadPoliciesAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType,
            clock.GetUtcNow(), cancellationToken);
        if (previous.LatestVersion != request.ExpectedVersion)
            throw new InvalidOperationException("platform.approval_responsibility_conflict");
        var newVersion = (previous.LatestVersion ?? 0) + 1;
        var policyId = Guid.CreateVersion7();
        var start = request.EffectiveFrom.ToUniversalTime();
        var endAt = request.EffectiveTo?.ToUniversalTime();

        var activePolicies = await ReadActivePoliciesAsync(connection, transaction, tenantId, legalEntityId, ownerModule,
            ownerEntityType, cancellationToken);
        var before = JsonSerializer.Serialize(activePolicies.Select(policy => new
        {
            policy.Id, policy.Version, policy.Mode, policy.EffectiveFrom, policy.EffectiveTo, policy.Status
        }));
        foreach (var policy in activePolicies)
        {
            if (!Overlaps(start, endAt, policy.EffectiveFrom, policy.EffectiveTo)) continue;
            if (policy.EffectiveFrom < start)
            {
                await using var shorten = new NpgsqlCommand("update platform.approval_responsibility_policy set effective_to=$4,changed_by=$5,changed_at=$6 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
                Add(shorten, tenantId.Value, legalEntityId, policy.Id, start, actorId, clock.GetUtcNow());
                await shorten.ExecuteNonQueryAsync(cancellationToken);
            }
            else
            {
                await using var supersede = new NpgsqlCommand("update platform.approval_responsibility_policy set status='Superseded',changed_by=$4,changed_at=$5 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
                Add(supersede, tenantId.Value, legalEntityId, policy.Id, actorId, clock.GetUtcNow());
                await supersede.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var insert = new NpgsqlCommand("insert into platform.approval_responsibility_policy(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,assignment_mode,effective_from,effective_to,status,version,created_by,changed_by,created_at,changed_at) values($1,$2,$3,$4,$5,$6,$7,$8,'Active',$9,$10,$10,$11,$11)", connection, transaction))
        {
            Add(insert, tenantId.Value, policyId, legalEntityId, OwnerModule, OwnerEntityType, mode, start,
                (object?)endAt ?? DBNull.Value, newVersion, actorId, clock.GetUtcNow());
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        foreach (var candidateId in ids)
        {
            await using var member = new NpgsqlCommand("insert into platform.approval_responsibility_member(tenant_id,policy_id,membership_id) values($1,$2,$3)", connection, transaction);
            Add(member, tenantId.Value, policyId, candidateId);
            await member.ExecuteNonQueryAsync(cancellationToken);
        }
        var routedRequests = new List<(Guid ApprovalRequestId, Guid OwnerEntityId, long ResourceVersion)>();
        if (start <= clock.GetUtcNow())
        {
            await using var rebind = new NpgsqlCommand("update platform.approval_request set policy_version_id=$4 where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$5 and state='Pending' and policy_version_id is distinct from $4 returning id,owner_entity_id,resource_version", connection, transaction);
            Add(rebind, tenantId.Value, legalEntityId, OwnerModule, policyId, OwnerEntityType);
            await using var reader = await rebind.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                routedRequests.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetInt64(2)));
        }
        else
        {
            const string pendingSql = "select id,owner_entity_id,resource_version from platform.approval_request where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$4 and state='Pending' and policy_version_id is distinct from $5";
            await using var pending = new NpgsqlCommand(pendingSql, connection, transaction);
            Add(pending, tenantId.Value, legalEntityId, OwnerModule, OwnerEntityType, policyId);
            await using var reader = await pending.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                routedRequests.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetInt64(2)));
        }
        foreach (var routed in routedRequests)
            await AddRoutedApprovalOutboxAsync(connection, transaction, tenantId, routed.ApprovalRequestId, routed.OwnerEntityId,
                routed.ResourceVersion, legalEntityId, policyId, correlationId,
                start > clock.GetUtcNow() ? start : clock.GetUtcNow(), cancellationToken);
        var after = JsonSerializer.Serialize(new { policyId, legalEntityId, ownerModule = OwnerModule, ownerEntityType = OwnerEntityType, mode, membershipIds = ids, effectiveFrom = start, effectiveTo = endAt, version = newVersion, routedPendingCount = routedRequests.Count });
        await InsertHistoryAsync(connection, transaction, tenantId, legalEntityId, policyId, actorId, membershipId,
            previous.LatestVersion is null ? "Created" : "Reassigned", string.IsNullOrWhiteSpace(before) ? null : before,
            after, request.Reason.Trim(), correlationId, clock.GetUtcNow(), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
    }

    private static async Task AddRoutedApprovalOutboxAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid approvalRequestId, Guid requisitionId, long resourceVersion, Guid legalEntityId,
        Guid policyVersionId, string? correlationId, DateTimeOffset availableAt, CancellationToken cancellationToken)
    {
        var correlation = Guid.TryParse(correlationId, out var parsed) ? parsed : Guid.CreateVersion7();
        const string sql = "insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,trace_parent,status,next_attempt_at) values($1,'PlatformApprovalRoutedV1',jsonb_build_object('approvalRequestId',$2::text,'purchaseRequisitionId',$3::text,'resourceVersion',$4::bigint,'legalEntityId',$5::text,'policyVersionId',$6::text),$7,now(),$8,$2,'platform',null,'Pending',$9)";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, Guid.CreateVersion7(), approvalRequestId, requisitionId, resourceVersion, legalEntityId,
            policyVersionId, tenantId.Value, correlation, availableAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> RebindPendingToCurrentPolicyAsync(TenantId tenantId, Guid legalEntityId,
        Guid approvalRequestId, long resourceVersion, Guid expectedPolicyVersionId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var now = clock.GetUtcNow();
        var policy = await ResolveCurrentPolicyIdAsync(connection, transaction, tenantId, legalEntityId,
            OwnerModule, OwnerEntityType, now, cancellationToken);
        if (policy != expectedPolicyVersionId)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }
        const string sql = "update platform.approval_request set policy_version_id=$6 where tenant_id=$1 and id=$2 and legal_entity_id=$3 and owner_module=$4 and owner_entity_type=$5 and resource_version=$7 and state='Pending' and policy_version_id is distinct from $6";
        await using var update = new NpgsqlCommand(sql, connection, transaction);
        Add(update, tenantId.Value, approvalRequestId, legalEntityId, OwnerModule, OwnerEntityType,
            expectedPolicyVersionId, resourceVersion);
        var changed = await update.ExecuteNonQueryAsync(cancellationToken) == 1;
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    public async Task RevokeAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, long expectedVersion, string reason,
        string? correlationId = null, CancellationToken cancellationToken = default)
    {
        EnsureSupported(ownerModule, ownerEntityType);
        if (expectedVersion < 1 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
            throw new InvalidOperationException("platform.approval_responsibility_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await EnsureCanManageAsync(connection, transaction, tenantId, actorId, membershipId, legalEntityId, cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            Add(lockCommand, ResponsibilityScopeLockKey(tenantId.Value, legalEntityId));
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }
        var policies = await ReadActivePoliciesAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
        var latestVersion = await ReadLatestVersionAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
        if (latestVersion != expectedVersion || policies.Count == 0)
            throw new InvalidOperationException("platform.approval_responsibility_conflict");
        const string pendingSql = "select exists(select 1 from platform.approval_request r join platform.approval_responsibility_policy p on p.tenant_id=r.tenant_id and p.id=r.policy_version_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.owner_module=$3 and r.owner_entity_type=$4 and r.state='Pending' and p.status='Active')";
        await using (var pending = new NpgsqlCommand(pendingSql, connection, transaction))
        {
            Add(pending, tenantId.Value, legalEntityId, OwnerModule, OwnerEntityType);
            if (Convert.ToBoolean(await pending.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidOperationException("platform.approval_responsibility_pending_work");
        }
        var now = clock.GetUtcNow();
        foreach (var policy in policies)
        {
            var before = JsonSerializer.Serialize(new { policy.Id, policy.Version, policy.Mode, policy.EffectiveFrom, policy.EffectiveTo, policy.Status });
            await using var revoke = new NpgsqlCommand("update platform.approval_responsibility_policy set status='Revoked',effective_to=case when effective_from < $4 then least(coalesce(effective_to,$4),$4) else effective_to end,changed_by=$5,changed_at=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3 returning id", connection, transaction);
            Add(revoke, tenantId.Value, legalEntityId, policy.Id, now, actorId);
            await revoke.ExecuteScalarAsync(cancellationToken);
            var after = JsonSerializer.Serialize(new { policyId = policy.Id, status = "Revoked", revokedAt = now, version = policy.Version + 1 });
            await InsertHistoryAsync(connection, transaction, tenantId, legalEntityId, policy.Id, actorId, membershipId,
                "Revoked", before, after, reason.Trim(), correlationId, now, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    internal static async Task<Guid?> ResolveCurrentPolicyIdAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, string ownerModule, string ownerEntityType, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!IsPurchasingRequisition(ownerModule, ownerEntityType)) return null;
        await using (var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            Add(lockCommand, ResponsibilityScopeLockKey(tenantId.Value, legalEntityId));
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }
        const string sql = "select id from platform.approval_responsibility_policy where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$4 and status='Active' and effective_from <= $5 and (effective_to is null or effective_to > $5) order by version desc limit 2";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, OwnerModule, OwnerEntityType, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var id = reader.GetGuid(0);
        if (await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("platform.approval_routing_ambiguous");
        return id;
    }

    internal static async Task EnsureCurrentResponsibilityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, Guid requestedBy, string ownerModule,
        string ownerEntityType, Guid? expectedPolicyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!IsPurchasingRequisition(ownerModule, ownerEntityType)) return;
        if (actorId == requestedBy) throw new InvalidOperationException("platform.approval_self_decision_denied");
        await AcquireDecisionScopeLockAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType,
            cancellationToken);
        const string sql = """
            with active_policy as (
                select id, assignment_mode, (select count(*) from platform.approval_responsibility_member am where am.tenant_id=$1 and am.policy_id=p.id) as member_count
                from platform.approval_responsibility_policy p
                where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$4
                  and status='Active' and effective_from <= $5 and (effective_to is null or effective_to > $5)
            ), selected_policy as (
                select id, assignment_mode, member_count from active_policy
                where id=$9 and ((assignment_mode='Individual' and member_count=1) or (assignment_mode='Pool' and member_count>0))
                  and (select count(*) from active_policy)=1
            ), assigned as (
                select m.id as membership_id, m.identity_id
                from selected_policy p
                join platform.approval_responsibility_member a on a.tenant_id=$1 and a.policy_id=p.id
                join platform.membership m on m.tenant_id=a.tenant_id and m.id=a.membership_id and m.status='Active'
                join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                where p.assignment_mode='Pool' or p.assignment_mode='Individual'
            )
            select exists(select 1 from assigned a where a.membership_id=$6 and a.identity_id=$7
                   and exists(select 1 from platform.membership_role_assignment ra
                     join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                     join platform.role_permission rp on rp.tenant_id=ra.tenant_id and rp.role_id=ra.role_id and rp.permission_code=$8
                     where ra.tenant_id=$1 and ra.membership_id=a.membership_id
                       and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$2))))
              or exists(select 1 from assigned a
                   join platform.approval_delegation d on d.tenant_id=$1 and d.legal_entity_id=$2 and d.delegator_id=a.identity_id
                     and d.delegate_id=$7 and d.permission_code=$8 and d.status='Active' and d.effective_from <= $5 and d.effective_to > $5
                   where exists(select 1 from platform.membership_role_assignment ra
                     join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
                     join platform.role_permission rp on rp.tenant_id=ra.tenant_id and rp.role_id=ra.role_id and rp.permission_code=$8
                     where ra.tenant_id=$1 and ra.membership_id=a.membership_id
                       and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$2)))
                     and exists(select 1 from platform.membership target where target.tenant_id=$1 and target.id=$6 and target.identity_id=$7 and target.status='Active'))
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, OwnerModule, OwnerEntityType, now, membershipId, actorId, ApprovalPermission,
            (object?)expectedPolicyId ?? DBNull.Value);
        if (!Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("platform.approval_not_responsible");
    }

    internal static async Task AcquireDecisionScopeLockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, string ownerModule, string ownerEntityType,
        CancellationToken cancellationToken)
    {
        if (!IsPurchasingRequisition(ownerModule, ownerEntityType)) return;
        await using (var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            Add(lockCommand, ResponsibilityScopeLockKey(tenantId.Value, legalEntityId));
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<IReadOnlyList<ApprovalResponsibilityMember>> ReadMembersAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, TenantId tenantId, Guid legalEntityId, Guid policyId, CancellationToken cancellationToken)
    {
        const string sql = """
            select m.id, m.display_name, m.status='Active' and i.status='Active',
                exists(select 1 from platform.membership_role_assignment a
                    join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                    join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id
                    where a.tenant_id=m.tenant_id and a.membership_id=m.id and p.permission_code=$4
                      and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$2)))
            from platform.approval_responsibility_member rm
            join platform.membership m on m.tenant_id=rm.tenant_id and m.id=rm.membership_id
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
            where rm.tenant_id=$1 and rm.policy_id=$3 order by m.display_name,m.id
            """;
        var result = new List<ApprovalResponsibilityMember>();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, policyId, ApprovalPermission);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var active = reader.GetBoolean(2);
            var permission = reader.GetBoolean(3);
            result.Add(new(reader.GetGuid(0), reader.GetString(1), active, permission, active && permission,
                !active ? "membership_inactive" : !permission ? "permission_missing" : null));
        }
        return result;
    }

    private static async Task<(List<Policy> Current, Policy? Next, long? LatestVersion)> ReadPoliciesAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await ReadActivePoliciesAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
        var current = active.Where(policy => policy.EffectiveFrom <= now && (policy.EffectiveTo is null || policy.EffectiveTo > now)).ToList();
        var next = active.Where(policy => policy.EffectiveFrom > now).OrderBy(policy => policy.EffectiveFrom).FirstOrDefault();
        var latest = await ReadLatestVersionAsync(connection, transaction, tenantId, legalEntityId, ownerModule, ownerEntityType, cancellationToken);
        return (current, next, latest);
    }

    private static async Task<List<Policy>> ReadActivePoliciesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, string ownerModule, string ownerEntityType, CancellationToken cancellationToken)
    {
        const string sql = "select id,assignment_mode,effective_from,effective_to,status,version from platform.approval_responsibility_policy where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$4 and status='Active' order by effective_from,id";
        var result = new List<Policy>();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, ownerModule, ownerEntityType);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.GetString(4), reader.GetInt64(5)));
        return result;
    }

    private static async Task<long?> ReadLatestVersionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, string ownerModule, string ownerEntityType, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select max(version) from platform.approval_responsibility_policy where tenant_id=$1 and legal_entity_id=$2 and owner_module=$3 and owner_entity_type=$4", connection, transaction);
        Add(command, tenantId.Value, legalEntityId, ownerModule, ownerEntityType);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task EnsureCanManageAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        const string sql = """
            select exists(select 1 from platform.membership m
              join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
              join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id
              join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
              join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id and p.permission_code=$4
              where m.tenant_id=$1 and m.id=$2 and m.identity_id=$3 and m.status='Active'
                and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$5)))
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, membershipId, actorId, ManagePermission, legalEntityId);
        if (!Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("platform.approval_responsibility_manage_denied");
    }

    private static async Task EnsureEntityExistsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction);
        Add(command, tenantId.Value, legalEntityId);
        if (!Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("platform.approval_responsibility_scope_invalid");
    }

    private static async Task EnsureActiveMembershipsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid[] ids, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select count(*) from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.id=any($2) and m.status='Active' and i.status='Active'", connection, transaction);
        Add(command, tenantId.Value, ids);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) != ids.Length)
            throw new InvalidOperationException("platform.approval_responsibility_membership_inactive");
    }

    private static async Task EnsureApprovalPermissionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, Guid[] ids, CancellationToken cancellationToken)
    {
        const string sql = """
            select count(distinct m.id)
            from platform.membership m
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
            where m.tenant_id=$1 and m.id=any($2) and m.status='Active'
              and exists(select 1 from platform.membership_role_assignment a
                join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id
                  and p.permission_code='purchasing.request.approve'
                where a.tenant_id=m.tenant_id and a.membership_id=m.id
                  and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$3)))
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, ids, legalEntityId);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) != ids.Length)
            throw new InvalidOperationException("platform.approval_responsibility_membership_ineligible");
    }

    private static async Task InsertHistoryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId,
        Guid legalEntityId, Guid policyId, Guid actorId, Guid actorMembershipId, string action, string? before, string after,
        string? reason, string? correlationId, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        const string sql = "insert into platform.approval_responsibility_history(tenant_id,id,legal_entity_id,policy_id,actor_identity_id,actor_membership_id,action,before_state,after_state,reason,correlation_id,occurred_at) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9::jsonb,$10,$11,$12)";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), legalEntityId, policyId, actorId, actorMembershipId, action,
            (object?)before ?? DBNull.Value, after, (object?)reason ?? DBNull.Value, (object?)correlationId ?? DBNull.Value, occurredAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static bool Overlaps(DateTimeOffset start, DateTimeOffset? end, DateTimeOffset otherStart, DateTimeOffset? otherEnd) =>
        (otherEnd is null || start < otherEnd) && (end is null || otherStart < end);

    private static bool IsPurchasingRequisition(string ownerModule, string ownerEntityType) =>
        string.Equals(ownerModule.Trim(), OwnerModule, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ownerEntityType.Trim(), OwnerEntityType, StringComparison.OrdinalIgnoreCase);

    internal static string ResponsibilityScopeLockKey(Guid tenantId, Guid legalEntityId) =>
        $"approval-responsibility:{tenantId:D}:{legalEntityId:D}:{OwnerModule}:{OwnerEntityType}";

    private static void EnsureSupported(string ownerModule, string ownerEntityType)
    {
        if (!IsPurchasingRequisition(ownerModule, ownerEntityType))
            throw new InvalidOperationException("platform.approval_responsibility_owner_unsupported");
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        Add(command, tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Add(NpgsqlCommand command, params object?[] values)
    {
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
    }

    private sealed class PendingWorkReadScope(NpgsqlConnection connection, NpgsqlTransaction transaction)
        : IPlatformApprovalWorkReadScope
    {
        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed record Policy(Guid Id, string Mode, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string Status, long Version);
}
