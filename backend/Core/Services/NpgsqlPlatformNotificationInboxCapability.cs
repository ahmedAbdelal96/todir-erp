using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class NpgsqlPlatformNotificationInboxCapability(NpgsqlDataSource dataSource, TimeProvider clock)
    : IPlatformNotificationInboxCapability, IPlatformNotificationOccurrenceWriter
{
    private static string? InformationalReadPermission(string module, string entityType) => (module, entityType) switch
    {
        ("support", "support_case") => "support.case.read",
        ("expenses", "expense") => "expenses.read",
        ("projects", "project") => "projects.read",
        _ => null
    };

    public async Task CreateAsync(PlatformNotificationOccurrence occurrence, IReadOnlyList<Guid> recipientMembershipIds,
        CancellationToken cancellationToken = default)
    {
        var recipients = recipientMembershipIds.Distinct().Where(id => id != Guid.Empty).ToArray();
        if (occurrence.OwnerModule != "purchasing" || occurrence.OwnerEntityType != "purchase_requisition" ||
            occurrence.ResourceVersion < 1 || occurrence.PolicyVersionId == Guid.Empty || string.IsNullOrWhiteSpace(occurrence.SemanticKey) ||
            recipients.Length == 0 || recipients.Length > 100)
            throw new InvalidOperationException("platform.notification_occurrence_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, occurrence.TenantId, cancellationToken);
        await AcquireResponsibilityReadLockAsync(connection, transaction, occurrence.TenantId, occurrence.LegalEntityId,
            cancellationToken);
        const string eligibleRecipients = """
            select count(*),
              coalesce(array_agg(m.id order by m.id) filter(where i.id<>approval.requested_by), array[]::uuid[])
            from unnest($9::uuid[]) requested(membership_id)
            join platform.approval_request approval on approval.tenant_id=$1 and approval.legal_entity_id=$2
              and approval.owner_module=$3 and approval.owner_entity_type=$4 and approval.owner_entity_id=$6
              and approval.resource_version=$10 and approval.policy_version_id=$5 and approval.state='Pending'
            join platform.approval_responsibility_policy p on p.tenant_id=$1 and p.id=$5
              and p.legal_entity_id=$2 and p.owner_module=$3 and p.owner_entity_type=$4
              and p.status='Active' and p.effective_from <= $7 and (p.effective_to is null or p.effective_to > $7)
            join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=requested.membership_id
            join platform.membership m on m.tenant_id=rm.tenant_id and m.id=rm.membership_id and m.status='Active'
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
            where exists(select 1 from platform.membership_role_assignment ra
              join platform.role r on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active
              join platform.role_permission rp on rp.tenant_id=r.tenant_id and rp.role_id=r.id and rp.permission_code=$8
              where ra.tenant_id=m.tenant_id and ra.membership_id=m.id
                and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$2)))
              and (select count(*) from platform.approval_responsibility_policy current_policy
                where current_policy.tenant_id=p.tenant_id and current_policy.legal_entity_id=p.legal_entity_id
                  and current_policy.owner_module=p.owner_module and current_policy.owner_entity_type=p.owner_entity_type
                  and current_policy.status='Active' and current_policy.effective_from <= $7
                  and (current_policy.effective_to is null or current_policy.effective_to > $7))=1
            """;
        Guid[] actionableRecipients;
        await using (var validate = new NpgsqlCommand(eligibleRecipients, connection, transaction))
        {
            Add(validate, occurrence.TenantId.Value, occurrence.LegalEntityId, occurrence.OwnerModule,
                occurrence.OwnerEntityType, occurrence.PolicyVersionId, occurrence.OwnerEntityId, clock.GetUtcNow(),
                "purchasing.request.approve", recipients, occurrence.ResourceVersion);
            await using var reader = await validate.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                throw new InvalidOperationException("platform.notification_recipient_not_currently_authorized");
            if (reader.GetInt32(0) != recipients.Length)
                throw new InvalidOperationException("platform.notification_recipient_not_currently_authorized");
            actionableRecipients = reader.GetFieldValue<Guid[]>(1);
        }
        if (actionableRecipients.Length == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }
        const string insert = """
            insert into platform.notification_occurrence(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,
                resource_version,policy_version_id,semantic_key,title_key,summary_key,created_at,expires_at,correlation_id)
            values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)
            on conflict(tenant_id,owner_module,owner_entity_type,owner_entity_id,semantic_key,policy_version_id) do nothing
            returning id
            """;
        Guid occurrenceId;
        await using (var command = new NpgsqlCommand(insert, connection, transaction))
        {
            Add(command, occurrence.TenantId.Value, Guid.CreateVersion7(), occurrence.LegalEntityId, occurrence.OwnerModule,
                occurrence.OwnerEntityType, occurrence.OwnerEntityId, occurrence.ResourceVersion, occurrence.PolicyVersionId,
                occurrence.SemanticKey.Trim(), occurrence.TitleKey, occurrence.SummaryKey, occurrence.CreatedAt,
                (object?)occurrence.ExpiresAt ?? DBNull.Value, (object?)occurrence.CorrelationId ?? DBNull.Value);
            var inserted = await command.ExecuteScalarAsync(cancellationToken);
            occurrenceId = inserted is Guid id ? id : Guid.Empty;
        }
        if (occurrenceId == Guid.Empty)
        {
            await using var find = new NpgsqlCommand("select id from platform.notification_occurrence where tenant_id=$1 and owner_module=$2 and owner_entity_type=$3 and owner_entity_id=$4 and semantic_key=$5 and policy_version_id=$6", connection, transaction);
            Add(find, occurrence.TenantId.Value, occurrence.OwnerModule, occurrence.OwnerEntityType, occurrence.OwnerEntityId, occurrence.SemanticKey.Trim(), occurrence.PolicyVersionId);
            occurrenceId = (Guid)(await find.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("platform.notification_occurrence_conflict"));
        }
        const string insertRecipients = "insert into platform.notification_occurrence_recipient(tenant_id,notification_id,membership_id) select $1,$2,r.membership_id from unnest($3::uuid[]) as r(membership_id) on conflict do nothing";
        await using (var recipientsCommand = new NpgsqlCommand(insertRecipients, connection, transaction))
        {
            Add(recipientsCommand, occurrence.TenantId.Value, occurrenceId, actionableRecipients);
            await recipientsCommand.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CreateInformationalAsync(PlatformInformationalNotificationOccurrence occurrence,
        IReadOnlyList<Guid> recipientIdentityIds, CancellationToken cancellationToken = default)
    {
        var identities = recipientIdentityIds.Distinct().Where(id => id != Guid.Empty).ToArray();
        var requiredPermission = InformationalReadPermission(occurrence.OwnerModule, occurrence.OwnerEntityType);
        if (requiredPermission is null || occurrence.ResourceVersion < 1 || string.IsNullOrWhiteSpace(occurrence.SemanticKey) ||
            identities.Length == 0 || identities.Length > 100)
            throw new InvalidOperationException("platform.notification_occurrence_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, occurrence.TenantId, cancellationToken);
        const string recipientsSql = """
            select m.id
            from platform.membership m
            join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
            where m.tenant_id=$1 and i.id=any($2::uuid[]) and m.status='Active' and i.status='Active'
              and exists(select 1 from platform.membership_role_assignment ra
                join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id and rp.permission_code=$4
                where ra.tenant_id=m.tenant_id and ra.membership_id=m.id
                  and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$3)))
            order by m.id
            """;
        var memberships = new List<Guid>();
        await using (var resolve = new NpgsqlCommand(recipientsSql, connection, transaction))
        {
            Add(resolve, occurrence.TenantId.Value, identities, occurrence.LegalEntityId, requiredPermission);
            await using var reader = await resolve.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) memberships.Add(reader.GetGuid(0));
        }
        if (memberships.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }
        const string insert = """
            insert into platform.notification_occurrence(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,
                resource_version,policy_version_id,semantic_key,title_key,summary_key,created_at,expires_at,correlation_id)
            values($1,$2,$3,$4,$5,$6,$7,null,$8,$9,$10,$11,$12,$13)
            on conflict do nothing
            returning id
            """;
        var occurrenceId = Guid.Empty;
        await using (var create = new NpgsqlCommand(insert, connection, transaction))
        {
            Add(create, occurrence.TenantId.Value, Guid.CreateVersion7(), occurrence.LegalEntityId,
                occurrence.OwnerModule, occurrence.OwnerEntityType, occurrence.OwnerEntityId, occurrence.ResourceVersion,
                occurrence.SemanticKey.Trim(), occurrence.TitleKey, occurrence.SummaryKey, occurrence.CreatedAt,
                (object?)occurrence.ExpiresAt ?? DBNull.Value, (object?)occurrence.CorrelationId ?? DBNull.Value);
            var value = await create.ExecuteScalarAsync(cancellationToken);
            if (value is Guid id) occurrenceId = id;
        }
        if (occurrenceId == Guid.Empty)
        {
            await using var find = new NpgsqlCommand("select id from platform.notification_occurrence where tenant_id=$1 and owner_module=$2 and owner_entity_type=$3 and owner_entity_id=$4 and semantic_key=$5 and policy_version_id is null", connection, transaction);
            Add(find, occurrence.TenantId.Value, occurrence.OwnerModule, occurrence.OwnerEntityType, occurrence.OwnerEntityId, occurrence.SemanticKey.Trim());
            occurrenceId = (Guid)(await find.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("platform.notification_occurrence_conflict"));
        }
        const string insertRecipients = "insert into platform.notification_occurrence_recipient(tenant_id,notification_id,membership_id) select $1,$2,r.membership_id from unnest($3::uuid[]) as r(membership_id) on conflict do nothing";
        await using (var addRecipients = new NpgsqlCommand(insertRecipients, connection, transaction))
        {
            Add(addRecipients, occurrence.TenantId.Value, occurrenceId, memberships.Distinct().ToArray());
            await addRecipients.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<PlatformNotificationPage> GetAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid? legalEntityId, DateTimeOffset? before, Guid? beforeId, int pageSize,
        bool unreadOnly = false, CancellationToken cancellationToken = default)
    {
        if (pageSize is < 1 or > 50 || (before is null) != (beforeId is null))
            throw new InvalidOperationException("platform.notification_paging_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await AcquireResponsibilityReadLockAsync(connection, transaction, tenantId,
            legalEntityId ?? throw new InvalidOperationException("platform.notification_legal_entity_required"), cancellationToken);
        await EnsureActiveRecipientAsync(connection, transaction, tenantId, actorId, membershipId, cancellationToken);

        const string currentRecipient = """
            ((n.owner_module='purchasing' and n.owner_entity_type='purchase_requisition' and exists(select 1 from platform.approval_responsibility_policy p
              join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
              join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
              join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
              where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
                and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
                and p.status='Active' and p.effective_from <= $4 and (p.effective_to is null or p.effective_to > $4)
                and (select count(*) from platform.approval_responsibility_policy cp
                  where cp.tenant_id=p.tenant_id and cp.legal_entity_id=p.legal_entity_id
                    and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                    and cp.status='Active' and cp.effective_from <= $4 and (cp.effective_to is null or cp.effective_to > $4))=1
                and exists(select 1 from platform.membership_role_assignment ra
                  join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                  join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id and rp.permission_code='purchasing.request.approve'
                  where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                    and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id))))
             or (n.owner_module in ('support','expenses','projects')
                and n.owner_entity_type=case n.owner_module when 'support' then 'support_case' when 'expenses' then 'expense' when 'projects' then 'project' end
                and exists(select 1
                from platform.membership eligible
                where eligible.tenant_id=n.tenant_id and eligible.id=r.membership_id and eligible.status='Active'
                  and exists(select 1 from platform.membership_role_assignment ra
                    join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                    join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                      and rp.permission_code=case n.owner_module when 'support' then 'support.case.read' when 'expenses' then 'expenses.read' when 'projects' then 'projects.read' end
                    where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
            ))
            """;
        var countSql = $"select count(*) from platform.notification_occurrence_recipient r join platform.notification_occurrence n on n.tenant_id=r.tenant_id and n.id=r.notification_id where r.tenant_id=$1 and r.membership_id=$2 and r.read_at is null and ($3::uuid is null or n.legal_entity_id=$3) and (n.expires_at is null or n.expires_at > $4) and {currentRecipient}";
        long unreadCount;
        await using (var count = new NpgsqlCommand(countSql, connection, transaction))
        {
            Add(count, tenantId.Value, membershipId, (object?)legalEntityId ?? DBNull.Value, clock.GetUtcNow());
            unreadCount = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }

        var pageSql = $"""
            select n.id,n.legal_entity_id,n.owner_module,n.owner_entity_type,n.owner_entity_id,
                   n.resource_version,n.policy_version_id,n.title_key,n.summary_key,n.created_at,r.read_at
            from platform.notification_occurrence_recipient r
            join platform.notification_occurrence n on n.tenant_id=r.tenant_id and n.id=r.notification_id
            where r.tenant_id=$1 and r.membership_id=$2 and ($3::uuid is null or n.legal_entity_id=$3)
              and (n.expires_at is null or n.expires_at > $4)
              and (not $5::boolean or r.read_at is null)
              and ($6::timestamptz is null or (n.created_at,n.id) < ($6,$7)) and {currentRecipient}
            order by n.created_at desc,n.id desc limit $8
            """;
        var items = new List<PlatformNotificationItem>(pageSize);
        await using (var command = new NpgsqlCommand(pageSql, connection, transaction))
        {
            Add(command, tenantId.Value, membershipId, (object?)legalEntityId ?? DBNull.Value, clock.GetUtcNow(),
                unreadOnly, (object?)before ?? DBNull.Value, (object?)beforeId ?? DBNull.Value, pageSize + 1);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
                    reader.GetGuid(4), reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetGuid(6),
                    reader.GetString(7), reader.GetString(8), reader.GetFieldValue<DateTimeOffset>(9),
                    reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10)));
        }
        var hasMore = items.Count > pageSize;
        if (hasMore) items.RemoveAt(items.Count - 1);
        var last = items.LastOrDefault();
        await transaction.CommitAsync(cancellationToken);
        return new(items, hasMore ? last?.CreatedAt : null, hasMore ? last?.Id : null, unreadCount);
    }

    public async Task MarkReadAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await AcquireResponsibilityReadLockAsync(connection, transaction, tenantId, legalEntityId, cancellationToken);
        await EnsureActiveRecipientAsync(connection, transaction, tenantId, actorId, membershipId, cancellationToken);
        const string sql = """
            update platform.notification_occurrence_recipient r set read_at=coalesce(r.read_at,$5)
            from platform.notification_occurrence n
            where r.tenant_id=$1 and r.membership_id=$2 and r.notification_id=$3
              and n.tenant_id=r.tenant_id and n.id=r.notification_id and n.legal_entity_id=$4
              and (n.expires_at is null or n.expires_at > $5)
              and ((n.owner_module='purchasing' and n.owner_entity_type='purchase_requisition' and exists(select 1 from platform.approval_responsibility_policy p
                join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
                join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
                join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
                where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
                  and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
                  and p.status='Active' and p.effective_from <= $5 and (p.effective_to is null or p.effective_to > $5)
                  and (select count(*) from platform.approval_responsibility_policy cp
                    where cp.tenant_id=p.tenant_id and cp.legal_entity_id=p.legal_entity_id
                      and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                      and cp.status='Active' and cp.effective_from <= $5 and (cp.effective_to is null or cp.effective_to > $5))=1
                  and exists(select 1 from platform.membership_role_assignment ra
                    join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                    join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id and rp.permission_code='purchasing.request.approve'
                    where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
                or (n.owner_module in ('support','expenses','projects')
                  and n.owner_entity_type=case n.owner_module when 'support' then 'support_case' when 'expenses' then 'expense' when 'projects' then 'project' end
                  and exists(select 1 from platform.membership eligible
                  where eligible.tenant_id=n.tenant_id and eligible.id=r.membership_id and eligible.status='Active'
                    and exists(select 1 from platform.membership_role_assignment ra
                      join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                      join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                        and rp.permission_code=case n.owner_module when 'support' then 'support.case.read' when 'expenses' then 'expenses.read' when 'projects' then 'projects.read' end
                      where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                        and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
              )
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, membershipId, notificationId, legalEntityId, clock.GetUtcNow());
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            throw new InvalidOperationException("platform.notification_not_found");
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MarkReadAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        IReadOnlyList<Guid> notificationIds, CancellationToken cancellationToken = default)
    {
        var ids = notificationIds.Distinct().Where(id => id != Guid.Empty).ToArray();
        if (ids.Length == 0 || ids.Length > 50 || ids.Length != notificationIds.Count)
            throw new InvalidOperationException("platform.notification_batch_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await AcquireResponsibilityReadLockAsync(connection, transaction, tenantId, legalEntityId, cancellationToken);
        await EnsureActiveRecipientAsync(connection, transaction, tenantId, actorId, membershipId, cancellationToken);
        var now = clock.GetUtcNow();
        const string sql = """
            update platform.notification_occurrence_recipient r set read_at=coalesce(r.read_at,$5)
            from platform.notification_occurrence n
            where r.tenant_id=$1 and r.membership_id=$2 and r.notification_id=any($3::uuid[])
              and n.tenant_id=r.tenant_id and n.id=r.notification_id and n.legal_entity_id=$4
              and (n.expires_at is null or n.expires_at > $5)
              and ((n.owner_module='purchasing' and n.owner_entity_type='purchase_requisition' and exists(select 1 from platform.approval_responsibility_policy p
                join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
                join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
                join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
                where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
                  and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
                  and p.status='Active' and p.effective_from <= $5 and (p.effective_to is null or p.effective_to > $5)
                  and (select count(*) from platform.approval_responsibility_policy cp
                    where cp.tenant_id=p.tenant_id and cp.legal_entity_id=p.legal_entity_id
                      and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                      and cp.status='Active' and cp.effective_from <= $5 and (cp.effective_to is null or cp.effective_to > $5))=1
                  and exists(select 1 from platform.membership_role_assignment ra
                    join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                    join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id and rp.permission_code='purchasing.request.approve'
                    where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
                or (n.owner_module in ('support','expenses','projects')
                  and n.owner_entity_type=case n.owner_module when 'support' then 'support_case' when 'expenses' then 'expense' when 'projects' then 'project' end
                  and exists(select 1 from platform.membership eligible
                  where eligible.tenant_id=n.tenant_id and eligible.id=r.membership_id and eligible.status='Active'
                    and exists(select 1 from platform.membership_role_assignment ra
                      join platform.role role on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                      join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                        and rp.permission_code=case n.owner_module when 'support' then 'support.case.read' when 'expenses' then 'expenses.read' when 'projects' then 'projects.read' end
                      where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                        and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id)))))
              )
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, membershipId, ids, legalEntityId, now);
        var updated = await command.ExecuteNonQueryAsync(cancellationToken);
        if (updated != ids.Length)
            throw new InvalidOperationException("platform.notification_not_found");
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task EnsureActiveRecipientAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid actorId, Guid membershipId, CancellationToken cancellationToken)
    {
        const string sql = "select exists(select 1 from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.id=$2 and m.identity_id=$3 and m.status='Active' and i.status='Active')";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, membershipId, actorId);
        if (!Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("platform.notification_recipient_denied");
    }

    private static async Task AcquireResponsibilityReadLockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "select pg_advisory_xact_lock_shared(hashtextextended($1,0))", connection, transaction);
        command.Parameters.AddWithValue(NpgsqlPlatformApprovalResponsibilityCapability.ResponsibilityScopeLockKey(
            tenantId.Value, legalEntityId));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        Add(command, tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Add(NpgsqlCommand command, params object?[] values)
    {
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
    }
}
