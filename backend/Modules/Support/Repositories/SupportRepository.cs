using System.Data;
using System.Text.Json;
using Shared.Contracts.Communication;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Support.Repositories;

public sealed class SupportRepository(NpgsqlDataSource dataSource)
{
    public sealed record SupportAssignmentNotificationTarget(Guid AssignmentId, Guid CaseId, Guid LegalEntityId, Guid RecipientIdentityId, string Status, DateTimeOffset UpdatedAt, Guid AssignedActorIdentityId, DateTimeOffset AssignedAt);
    public async Task ApplyInboundAsync(TenantId tenantId, NormalizedInboundCommunication inbound, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(inbound.Text)) return;
        var threadKey = $"{inbound.Provider}:{inbound.ProviderAccountReference}:{inbound.Sender}";
        var messageKey = $"communication:{inbound.Provider}:{inbound.ProviderEventReference}";
        var channel = inbound.Provider == CommunicationProvider.Email ? SupportChannel.Email : SupportChannel.WhatsApp;
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var now = DateTimeOffset.UtcNow;
        Guid caseId;
        Guid conversationId;
        await using (var existing = new NpgsqlCommand("select c.id,co.id from business_support.support_conversation co join business_support.support_case c on c.tenant_id=co.tenant_id and c.id=co.case_id where co.tenant_id=$1 and co.external_thread_key=$2 order by co.last_activity_at desc limit 1", connection, transaction))
        {
            Add(existing, tenantId.Value, threadKey);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct)) { caseId = reader.GetGuid(0); conversationId = reader.GetGuid(1); }
            else
            {
                await reader.CloseAsync();
                var legalEntityAndActor = await ResolveDefaultOwnerAsync(connection, transaction, tenantId, ct);
                caseId = Guid.CreateVersion7(); conversationId = Guid.CreateVersion7();
                var caseNumber = $"SUP-{caseId.ToString("N")[..12].ToUpperInvariant()}";
                await using var insertCase = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,subject,status,priority,severity,channel,creation_idempotency_key,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,'Open','Normal','Normal',$6,$7,$8,$9,$9)", connection, transaction);
                Add(insertCase, tenantId.Value, caseId, legalEntityAndActor.LegalEntityId, caseNumber, inbound.Text[..Math.Min(inbound.Text.Length, 240)], channel.ToString(), $"inbound:{inbound.Provider}:{inbound.ProviderEventReference}", legalEntityAndActor.ActorId, now);
                await insertCase.ExecuteNonQueryAsync(ct);
                await using var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,null,'Open','inbound_message',$4,$5)", connection, transaction);
                Add(history, tenantId.Value, Guid.CreateVersion7(), caseId, legalEntityAndActor.ActorId, now);
                await history.ExecuteNonQueryAsync(ct);
                await using var insertConversation = new NpgsqlCommand("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$6)", connection, transaction);
                Add(insertConversation, tenantId.Value, conversationId, caseId, channel.ToString(), threadKey, now);
                await insertConversation.ExecuteNonQueryAsync(ct);
            }
            await reader.CloseAsync();
        }
        await using (var insertMessage = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values($1,$2,$3,$4,'Customer','Customer',null,$5,$6,$7) on conflict(tenant_id,idempotency_key) do nothing", connection, transaction))
        {
            Add(insertMessage, tenantId.Value, Guid.CreateVersion7(), conversationId, caseId, inbound.Text, messageKey, now);
            await insertMessage.ExecuteNonQueryAsync(ct);
        }
        await using (var touch = new NpgsqlCommand("update business_support.support_conversation set last_activity_at=$1 where tenant_id=$2 and id=$3", connection, transaction))
        {
            Add(touch, now, tenantId.Value, conversationId);
            await touch.ExecuteNonQueryAsync(ct);
        }
        await using (var touchCase = new NpgsqlCommand("update business_support.support_case set status=case when status in ('Resolved','Closed') then 'Open' else status end,updated_at=$1 where tenant_id=$2 and id=$3", connection, transaction))
        {
            Add(touchCase, now, tenantId.Value, caseId);
            await touchCase.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task<SupportCaseDetails> CreateAsync(TenantId tenantId, Guid actorId, CreateSupportCaseRequest request, string idempotencyKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new SupportException("support.idempotency_required");
        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 240) throw new SupportException("support.subject_required");
        if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Length > 20000) throw new SupportException("support.description_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var existing = new NpgsqlCommand("select id from business_support.support_case where tenant_id=$1 and creation_idempotency_key=$2", connection, transaction); existing.Parameters.AddWithValue(tenantId.Value); existing.Parameters.AddWithValue(idempotencyKey); var existingId = await existing.ExecuteScalarAsync(ct);
        if (existingId is Guid duplicate) { await transaction.CommitAsync(ct); return await GetAsync(tenantId, duplicate, ct) ?? throw new SupportException("support.case_not_found"); }
        var caseId = Guid.CreateVersion7(); var conversationId = Guid.CreateVersion7(); var messageId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow; var number = $"SUP-{caseId.ToString("N")[..12].ToUpperInvariant()}";
        await using (var insert = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,requester_contact_id,subject,status,priority,severity,channel,assigned_agent_id,creation_idempotency_key,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,'Open',$8,$9,$10,null,$11,$12,$13,$13)", connection, transaction))
        { Add(insert, tenantId.Value, caseId, request.LegalEntityId, number, request.CustomerPartyId, request.RequesterContactId, request.Subject, request.Priority.ToString(), request.Severity.ToString(), request.Channel.ToString(), idempotencyKey, actorId, now); await insert.ExecuteNonQueryAsync(ct); }
        await using (var conversation = new NpgsqlCommand("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$6)", connection, transaction)) { Add(conversation, tenantId.Value, conversationId, caseId, request.Channel.ToString(), $"manual:{caseId:D}", now); await conversation.ExecuteNonQueryAsync(ct); }
        await using (var message = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values($1,$2,$3,$4,'Customer','Agent',$5,$6,$7,$8)", connection, transaction)) { Add(message, tenantId.Value, messageId, conversationId, caseId, actorId, request.Description, $"case:{idempotencyKey}", now); await message.ExecuteNonQueryAsync(ct); }
        await using (var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,null,'Open','created',$4,$5)", connection, transaction)) { Add(history, tenantId.Value, Guid.CreateVersion7(), caseId, actorId, now); await history.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct); return await GetAsync(tenantId, caseId, ct) ?? throw new SupportException("support.case_not_found");
    }

    public async Task<SupportCaseListView> ListAsync(TenantId tenantId, SupportCaseStatus? status, int page, int pageSize, CancellationToken ct, Guid? customerPartyId = null, string? search = null, string? perspective = null, Guid? agentId = null, bool customerLinkedOnly = false)
    {
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 100); await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        const string sql = """
            select c.id,c.case_number,c.customer_party_id,c.subject,c.status,c.priority,c.severity,c.channel,c.assigned_agent_id,c.created_at,c.updated_at,p.display_name
            from business_support.support_case c
            left join foundation_directory.party p on p.tenant_id=c.tenant_id and p.id=c.customer_party_id
            where c.tenant_id=$1
              and ($2::text is null or c.status=$2)
              and ($3::uuid is null or c.customer_party_id=$3)
              and (not $9::boolean or c.customer_party_id is not null)
              and ($4::text is null or c.case_number ilike '%'||$4||'%' or c.subject ilike '%'||$4||'%' or p.display_name ilike '%'||$4||'%')
              and ($5::text is null or $5='all' or ($5='mine' and c.assigned_agent_id=$6) or ($5='unassigned' and c.assigned_agent_id is null) or ($5='critical' and (c.severity='Critical' or c.priority='Urgent')) or ($5='open' and c.status='Open') or ($5='resolved' and c.status='Resolved') or ($5='closed' and c.status='Closed'))
            order by c.updated_at desc,c.id desc offset $7 limit $8
            """;
        await using var countCommand = new NpgsqlCommand("select count(*) from business_support.support_case c left join foundation_directory.party p on p.tenant_id=c.tenant_id and p.id=c.customer_party_id where c.tenant_id=$1 and ($2::text is null or c.status=$2) and ($3::uuid is null or c.customer_party_id=$3) and (not $7::boolean or c.customer_party_id is not null) and ($4::text is null or c.case_number ilike '%'||$4||'%' or c.subject ilike '%'||$4||'%' or p.display_name ilike '%'||$4||'%') and ($5::text is null or $5='all' or ($5='mine' and c.assigned_agent_id=$6) or ($5='unassigned' and c.assigned_agent_id is null) or ($5='critical' and (c.severity='Critical' or c.priority='Urgent')) or ($5='open' and c.status='Open') or ($5='resolved' and c.status='Resolved') or ($5='closed' and c.status='Closed'))", connection, transaction);
        countCommand.Parameters.AddWithValue(tenantId.Value);
        countCommand.Parameters.AddWithValue(status is null ? DBNull.Value : status.Value.ToString());
        countCommand.Parameters.AddWithValue(customerPartyId is null ? DBNull.Value : customerPartyId.Value);
        countCommand.Parameters.AddWithValue(string.IsNullOrWhiteSpace(search) ? DBNull.Value : search.Trim());
        countCommand.Parameters.AddWithValue(string.IsNullOrWhiteSpace(perspective) ? DBNull.Value : perspective.Trim().ToLowerInvariant());
        countCommand.Parameters.AddWithValue(agentId is null ? DBNull.Value : agentId.Value);
        countCommand.Parameters.AddWithValue(customerLinkedOnly);
        var countValue = await countCommand.ExecuteScalarAsync(ct);
        var total = countValue is long count ? checked((int)count) : 0;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(status is null ? DBNull.Value : status.Value.ToString());
        command.Parameters.AddWithValue(customerPartyId is null ? DBNull.Value : customerPartyId.Value);
        command.Parameters.AddWithValue(string.IsNullOrWhiteSpace(search) ? DBNull.Value : search.Trim());
        command.Parameters.AddWithValue(string.IsNullOrWhiteSpace(perspective) ? DBNull.Value : perspective.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue(agentId is null ? DBNull.Value : agentId.Value);
        command.Parameters.AddWithValue((page - 1) * pageSize);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue(customerLinkedOnly);
        await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<SupportCaseSummary>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetString(3), Enum.Parse<SupportCaseStatus>(reader.GetString(4)), Enum.Parse<SupportPriority>(reader.GetString(5)), Enum.Parse<SupportSeverity>(reader.GetString(6)), Enum.Parse<SupportChannel>(reader.GetString(7)), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9), reader.GetFieldValue<DateTimeOffset>(10), reader.IsDBNull(11) ? null : reader.GetString(11))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return new(result, total);
    }

    public async Task<SupportCaseDetails?> GetAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var caseCommand = new NpgsqlCommand("select id,case_number,customer_party_id,subject,status,priority,severity,channel,assigned_agent_id,created_at,updated_at,legal_entity_id,requester_contact_id,category_id,waiting_on,resolution_code,resolution_notes,public_resolution,assigned_queue_id,site_id,requester_external_identity_id from business_support.support_case where tenant_id=$1 and id=$2", connection, transaction); caseCommand.Parameters.AddWithValue(tenantId.Value); caseCommand.Parameters.AddWithValue(caseId); await using var caseReader = await caseCommand.ExecuteReaderAsync(ct); if (!await caseReader.ReadAsync(ct)) return null; var summary = ReadSummary(caseReader);
        var metadata = new SupportCaseMetadata(
            caseReader.GetGuid(11),
            caseReader.IsDBNull(12) ? null : caseReader.GetGuid(12),
            caseReader.IsDBNull(13) ? null : caseReader.GetGuid(13),
            caseReader.IsDBNull(14) ? null : caseReader.GetString(14),
            caseReader.IsDBNull(15) ? null : caseReader.GetString(15),
            caseReader.IsDBNull(16) ? null : caseReader.GetString(16),
            caseReader.IsDBNull(17) ? null : caseReader.GetString(17),
            caseReader.IsDBNull(18) ? null : caseReader.GetGuid(18),
            caseReader.IsDBNull(19) ? null : caseReader.GetGuid(19),
            caseReader.IsDBNull(20) ? null : caseReader.GetGuid(20));
        await caseReader.CloseAsync();
        var requesterName = await ReadScalarStringAsync(connection, transaction, "select display_name from foundation_directory.contact_person where tenant_id=$1 and id=$2", ct, tenantId.Value, metadata.RequesterContactId);
        var assignedName = await ReadScalarStringAsync(connection, transaction, "select coalesce(m.display_name,i.name) from platform.identity i left join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id and m.status='Active' where i.tenant_id=$1 and i.id=$2", ct, tenantId.Value, summary.AssignedAgentId);
        metadata = metadata with { RequesterContactName = requesterName, AssignedAgentName = assignedName };
        await using var messageCommand = new NpgsqlCommand("select id,visibility,author_type,author_id,text_body,created_at from business_support.support_message where tenant_id=$1 and case_id=$2 order by created_at,id", connection, transaction); messageCommand.Parameters.AddWithValue(tenantId.Value); messageCommand.Parameters.AddWithValue(caseId); await using var messageReader = await messageCommand.ExecuteReaderAsync(ct); var messages = new List<SupportMessageView>(); while (await messageReader.ReadAsync(ct)) messages.Add(new(messageReader.GetGuid(0), Enum.Parse<SupportMessageVisibility>(messageReader.GetString(1)), messageReader.GetString(2), messageReader.IsDBNull(3) ? null : messageReader.GetGuid(3), messageReader.GetString(4), messageReader.GetFieldValue<DateTimeOffset>(5))); await messageReader.CloseAsync(); await transaction.CommitAsync(ct); return new(summary, messages, metadata);
    }

    public async Task<IReadOnlyCollection<SupportStateHistoryView>> ListHistoryAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,from_status,to_status,reason,actor_id,occurred_at from business_support.support_case_state_history where tenant_id=$1 and case_id=$2 order by occurred_at desc,id desc limit 100", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(caseId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportStateHistoryView>();
        while (await reader.ReadAsync(ct))
            result.Add(new(reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetFieldValue<DateTimeOffset>(5)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportMessageView> AddMessageAsync(TenantId tenantId, Guid actorId, Guid caseId, SupportMessageVisibility visibility, string text, string idempotencyKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 20000) throw new SupportException("support.message_required");
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new SupportException("support.idempotency_required");

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var now = DateTimeOffset.UtcNow;
        await using var duplicate = new NpgsqlCommand("select id,visibility,author_type,author_id,text_body,created_at from business_support.support_message where tenant_id=$1 and idempotency_key=$2", connection, transaction);
        duplicate.Parameters.AddWithValue(tenantId.Value);
        duplicate.Parameters.AddWithValue(idempotencyKey);
        await using var duplicateReader = await duplicate.ExecuteReaderAsync(ct);
        if (await duplicateReader.ReadAsync(ct))
        {
            var view = new SupportMessageView(duplicateReader.GetGuid(0), Enum.Parse<SupportMessageVisibility>(duplicateReader.GetString(1)), duplicateReader.GetString(2), duplicateReader.IsDBNull(3) ? null : duplicateReader.GetGuid(3), duplicateReader.GetString(4), duplicateReader.GetFieldValue<DateTimeOffset>(5));
            await duplicateReader.CloseAsync();
            await transaction.CommitAsync(ct);
            return view;
        }
        await duplicateReader.CloseAsync();

        await using var caseStatusCommand = new NpgsqlCommand("select status from business_support.support_case where tenant_id=$1 and id=$2 for update", connection, transaction);
        Add(caseStatusCommand, tenantId.Value, caseId);
        var currentStatusValue = await caseStatusCommand.ExecuteScalarAsync(ct) as string ?? throw new SupportException("support.case_not_found");
        var messageId = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) select $1,$2,id,case_id,$3,'Agent',$4,$5,$6,$7 from business_support.support_conversation where tenant_id=$1 and case_id=$8 order by last_activity_at desc limit 1 returning id,visibility,author_type,author_id,text_body,created_at", connection, transaction);
        Add(insert, tenantId.Value, messageId, visibility.ToString(), actorId, text, idempotencyKey, now, caseId);
        await using var reader = await insert.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.case_not_found");
        var result = new SupportMessageView(reader.GetGuid(0), Enum.Parse<SupportMessageVisibility>(reader.GetString(1)), reader.GetString(2), reader.GetGuid(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5));
        await reader.CloseAsync();
        await using var touch = new NpgsqlCommand("update business_support.support_case set status=case when $3='Customer' and status in ('Resolved','Closed') then 'Open' else status end,updated_at=$4 where tenant_id=$1 and id=$2", connection, transaction);
        Add(touch, tenantId.Value, caseId, visibility.ToString(), now);
        await touch.ExecuteNonQueryAsync(ct);
        if (visibility == SupportMessageVisibility.Customer)
        {
            await using var firstResponse = new NpgsqlCommand("update business_support.support_case_sla set first_response_at=coalesce(first_response_at,$1),first_response_breached=first_response_breached or (first_response_due_at is not null and first_response_due_at <= $1) where tenant_id=$2 and case_id=$3", connection, transaction);
            Add(firstResponse, now, tenantId.Value, caseId);
            await firstResponse.ExecuteNonQueryAsync(ct);
            await using var firstBreach = new NpgsqlCommand("insert into business_support.support_case_sla_event(tenant_id,id,sla_id,case_id,event_type,metric,deadline_at,reason,actor_id,source,details) select tenant_id,$1,id,case_id,'Breach','FirstResponse',first_response_due_at,'first_response_deadline_elapsed',$2,'case_message','{}'::jsonb from business_support.support_case_sla where tenant_id=$3 and case_id=$4 and first_response_breached=true and first_response_due_at is not null on conflict(tenant_id,sla_id,metric) where event_type='Breach' do nothing", connection, transaction);
            Add(firstBreach, Guid.CreateVersion7(), actorId, tenantId.Value, caseId);
            await firstBreach.ExecuteNonQueryAsync(ct);
        }
        if (visibility == SupportMessageVisibility.Customer && (currentStatusValue is nameof(SupportCaseStatus.Resolved) or nameof(SupportCaseStatus.Closed) or nameof(SupportCaseStatus.Cancelled) or nameof(SupportCaseStatus.Merged)))
        {
            await using var stateHistory = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,$4,'Open','customer_follow_up',$5,$6)", connection, transaction);
            Add(stateHistory, tenantId.Value, Guid.CreateVersion7(), caseId, currentStatusValue, actorId, now);
            await stateHistory.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<SupportCaseSummary> ChangeStatusAsync(TenantId tenantId, Guid actorId, Guid caseId, ChangeSupportStatusRequest request, CancellationToken ct)
    {
        var waitingRequested = !string.IsNullOrWhiteSpace(request.WaitingOn);
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var read = new NpgsqlCommand("select status,waiting_on from business_support.support_case where tenant_id=$1 and id=$2 for update", connection, transaction); Add(read, tenantId.Value, caseId); await using var readReader = await read.ExecuteReaderAsync(ct); if (!await readReader.ReadAsync(ct)) throw new SupportException("support.case_not_found"); var currentValue = readReader.GetString(0); var currentWaitingOn = readReader.IsDBNull(1) ? null : readReader.GetString(1); await readReader.CloseAsync(); var current = Enum.Parse<SupportCaseStatus>(currentValue); SupportCaseRules.EnsureTransition(current, request.Status); var now = DateTimeOffset.UtcNow;
        var updateSql = "update business_support.support_case set status=$1,waiting_on=$2,resolution_code=$3,resolution_notes=$4,public_resolution=$5,resolved_at=case when $1='Resolved' then coalesce(resolved_at,$6) else resolved_at end,closed_at=case when $1='Closed' then coalesce(closed_at,$6) else closed_at end,updated_at=$6 where tenant_id=$7 and id=$8";
        await using var update = new NpgsqlCommand(updateSql, connection, transaction); Add(update, request.Status.ToString(), (object?)request.WaitingOn?.Trim() ?? DBNull.Value, (object?)request.ResolutionCode ?? DBNull.Value, (object?)request.ResolutionNotes ?? DBNull.Value, (object?)request.PublicResolution ?? DBNull.Value, now, tenantId.Value, caseId); await update.ExecuteNonQueryAsync(ct);
        if (request.Status is SupportCaseStatus.Resolved or SupportCaseStatus.Closed)
        {
            await using var resolution = new NpgsqlCommand("update business_support.support_case_sla set resolution_at=coalesce(resolution_at,$1),resolution_breached=resolution_breached or resolution_due_at <= $1 where tenant_id=$2 and case_id=$3", connection, transaction);
            Add(resolution, now, tenantId.Value, caseId);
            await resolution.ExecuteNonQueryAsync(ct);
            await using var resolutionBreach = new NpgsqlCommand("insert into business_support.support_case_sla_event(tenant_id,id,sla_id,case_id,event_type,metric,deadline_at,reason,actor_id,source,details) select tenant_id,$1,id,case_id,'Breach','Resolution',resolution_due_at,'resolution_deadline_elapsed',$2,'case_resolution','{}'::jsonb from business_support.support_case_sla where tenant_id=$3 and case_id=$4 and resolution_breached=true and resolution_due_at <= $5 on conflict(tenant_id,sla_id,metric) where event_type='Breach' do nothing", connection, transaction);
            Add(resolutionBreach, Guid.CreateVersion7(), actorId, tenantId.Value, caseId, now);
            await resolutionBreach.ExecuteNonQueryAsync(ct);
        }
        if (waitingRequested && currentWaitingOn is null)
        {
            await using var pausePolicy = new NpgsqlCommand("select p.pause_policy from business_support.support_case_sla s join business_support.support_sla_policy_version p on p.tenant_id=s.tenant_id and p.id=s.policy_version_id where s.tenant_id=$1 and s.case_id=$2", connection, transaction);
            Add(pausePolicy, tenantId.Value, caseId);
            var policy = await pausePolicy.ExecuteScalarAsync(ct) as string;
            if (policy is "WaitingCustomer" or "WaitingCustomerAndApprovedDependency")
            {
                await using var pause = new NpgsqlCommand("insert into business_support.support_case_sla_pause(tenant_id,id,case_id,reason,started_at,actor_id,policy_basis) values($1,$2,$3,'WaitingCustomer',$4,$5,$6) on conflict do nothing", connection, transaction);
                Add(pause, tenantId.Value, Guid.CreateVersion7(), caseId, now, actorId, policy);
                await pause.ExecuteNonQueryAsync(ct);
            }
        }
        else if (currentWaitingOn is not null && !waitingRequested)
        {
            await using var resume = new NpgsqlCommand("with open_pause as (select id,started_at from business_support.support_case_sla_pause where tenant_id=$1 and case_id=$2 and ended_at is null order by started_at desc limit 1) update business_support.support_case_sla_pause p set ended_at=$3 where p.tenant_id=$1 and p.id=(select id from open_pause) returning p.started_at", connection, transaction);
            Add(resume, tenantId.Value, caseId, now);
            var started = await resume.ExecuteScalarAsync(ct);
            var startedAt = started switch
            {
                DateTimeOffset value => value.UtcDateTime,
                DateTime value => DateTime.SpecifyKind(value, DateTimeKind.Utc),
                _ => (DateTime?)null
            };
            if (startedAt is { } startedDateTime)
            {
                await using var addPaused = new NpgsqlCommand("update business_support.support_case_sla set paused_seconds=paused_seconds+greatest(0,extract(epoch from ($1-$2)))::bigint where tenant_id=$3 and case_id=$4", connection, transaction);
                Add(addPaused, now.UtcDateTime, startedDateTime, tenantId.Value, caseId);
                await addPaused.ExecuteNonQueryAsync(ct);
            }
        }
        await using var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,$4,$5,$6,$7,$8)", connection, transaction); Add(history, tenantId.Value, Guid.CreateVersion7(), caseId, current.ToString(), request.Status.ToString(), request.Reason, actorId, now); await history.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct); return (await GetAsync(tenantId, caseId, ct))!.Case;
    }

    public async Task<SupportCaseSummary> TriageAsync(TenantId tenantId, Guid actorId, Guid caseId, TriageSupportCaseRequest request, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        string? categoryCode = null; string? categoryNameAr = null; string? categoryNameEn = null;
        if (request.CategoryId is { } categoryId)
        {
            await using var category = new NpgsqlCommand("select code,name_ar,name_en from business_support.support_category where tenant_id=$1 and id=$2 and status='Active'", connection, transaction); Add(category, tenantId.Value, categoryId); await using var categoryReader = await category.ExecuteReaderAsync(ct); if (!await categoryReader.ReadAsync(ct)) throw new SupportException("support.category_not_found"); categoryCode = categoryReader.GetString(0); categoryNameAr = categoryReader.GetString(1); categoryNameEn = categoryReader.GetString(2); await categoryReader.CloseAsync();
        }
        var now = DateTimeOffset.UtcNow;
        await using var update = new NpgsqlCommand("update business_support.support_case set category_id=$1,category_code_snapshot=$2,category_name_ar_snapshot=$3,category_name_en_snapshot=$4,priority=$5,severity=$6,triaged_at=$7,triaged_by=$8,updated_at=$7 where tenant_id=$9 and id=$10 returning id,case_number,customer_party_id,subject,status,priority,severity,channel,assigned_agent_id,created_at,updated_at", connection, transaction); Add(update, (object?)request.CategoryId ?? DBNull.Value, (object?)categoryCode ?? DBNull.Value, (object?)categoryNameAr ?? DBNull.Value, (object?)categoryNameEn ?? DBNull.Value, request.Priority.ToString(), request.Severity.ToString(), now, actorId, tenantId.Value, caseId); await using var reader = await update.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.case_not_found"); var result = ReadSummary(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportCaseSummary> AssignAsync(TenantId tenantId, Guid actorId, Guid caseId, Guid? agentId, string? reason, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var now = DateTimeOffset.UtcNow;
        await using var currentCommand = new NpgsqlCommand("select status,legal_entity_id from business_support.support_case where tenant_id=$1 and id=$2 for update", connection, transaction);
        Add(currentCommand, tenantId.Value, caseId);
        await using var currentReader = await currentCommand.ExecuteReaderAsync(ct);
        if (!await currentReader.ReadAsync(ct)) throw new SupportException("support.case_not_found");
        var currentStatusValue = currentReader.GetString(0); var legalEntityId = currentReader.GetGuid(1);
        await currentReader.CloseAsync();
        if (currentStatusValue is nameof(SupportCaseStatus.Resolved) or nameof(SupportCaseStatus.Closed) or nameof(SupportCaseStatus.Cancelled) or nameof(SupportCaseStatus.Merged))
            throw new SupportException("support.case_assignment_conflict");
        await using var update = new NpgsqlCommand("update business_support.support_case set assigned_agent_id=$1,status=case when status='New' and $1 is not null then 'Open' else status end,updated_at=$2 where tenant_id=$3 and id=$4 returning id,case_number,customer_party_id,subject,status,priority,severity,channel,assigned_agent_id,created_at,updated_at", connection, transaction);
        Add(update, (object?)agentId ?? DBNull.Value, now, tenantId.Value, caseId);
        await using var reader = await update.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.case_not_found");
        var result = ReadSummary(reader);
        await reader.CloseAsync();
        var assignmentId = Guid.CreateVersion7();
        await using var assignmentHistory = new NpgsqlCommand("insert into business_support.support_case_assignment(tenant_id,id,case_id,agent_id,reason,assigned_by,assigned_at) values($1,$2,$3,$4,$5,$6,$7)", connection, transaction);
        Add(assignmentHistory, tenantId.Value, assignmentId, caseId, (object?)agentId ?? DBNull.Value, reason, actorId, now);
        await assignmentHistory.ExecuteNonQueryAsync(ct);
        if (currentStatusValue == nameof(SupportCaseStatus.New) && agentId is not null)
        {
            await using var stateHistory = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,'New','Open',$4,$5,$6)", connection, transaction);
            Add(stateHistory, tenantId.Value, Guid.CreateVersion7(), caseId, reason ?? "assigned", actorId, now);
            await stateHistory.ExecuteNonQueryAsync(ct);
        }
        if (agentId is not null) await EmitAssignmentEventAsync(connection, transaction, tenantId, assignmentId, caseId, legalEntityId, agentId.Value, actorId, now, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<SupportCaseSummary> ClaimAsync(TenantId tenantId, Guid actorId, Guid caseId, string reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new SupportException("support.claim_reason_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var now = DateTimeOffset.UtcNow;
        await using var current = new NpgsqlCommand("select status,legal_entity_id from business_support.support_case where tenant_id=$1 and id=$2 and assigned_agent_id is null for update", connection, transaction);
        Add(current, tenantId.Value, caseId);
        await using var currentReader = await current.ExecuteReaderAsync(ct);
        if (!await currentReader.ReadAsync(ct)) throw new SupportException("support.case_claim_conflict");
        var currentStatusValue = currentReader.GetString(0); var legalEntityId = currentReader.GetGuid(1);
        await currentReader.CloseAsync();
        await using var update = new NpgsqlCommand("update business_support.support_case set assigned_agent_id=$1,status=case when status='New' then 'Open' else status end,updated_at=$2 where tenant_id=$3 and id=$4 and assigned_agent_id is null and status in ('New','Open') returning id,case_number,customer_party_id,subject,status,priority,severity,channel,assigned_agent_id,created_at,updated_at", connection, transaction);
        Add(update, actorId, now, tenantId.Value, caseId);
        await using var reader = await update.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.case_claim_conflict");
        var result = ReadSummary(reader);
        await reader.CloseAsync();
        var assignmentId = Guid.CreateVersion7();
        await using var assignmentHistory = new NpgsqlCommand("insert into business_support.support_case_assignment(tenant_id,id,case_id,agent_id,reason,assigned_by,assigned_at) values($1,$2,$3,$4,$5,$6,$7)", connection, transaction);
        Add(assignmentHistory, tenantId.Value, assignmentId, caseId, actorId, reason.Trim(), actorId, now);
        await assignmentHistory.ExecuteNonQueryAsync(ct);
        if (currentStatusValue == nameof(SupportCaseStatus.New))
        {
            await using var stateHistory = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,'New','Open',$4,$5,$6)", connection, transaction);
            Add(stateHistory, tenantId.Value, Guid.CreateVersion7(), caseId, reason.Trim(), actorId, now);
            await stateHistory.ExecuteNonQueryAsync(ct);
        }
        await EmitAssignmentEventAsync(connection, transaction, tenantId, assignmentId, caseId, legalEntityId, actorId, actorId, now, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<SupportAssignmentNotificationTarget?> ResolveCurrentAssignmentAsync(TenantId tenantId, Guid assignmentId, Guid caseId, Guid entityId, Guid recipientIdentityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select a.id,c.id,c.legal_entity_id,c.assigned_agent_id,c.status,c.updated_at,a.assigned_by,a.assigned_at from business_support.support_case_assignment a join business_support.support_case c on c.tenant_id=a.tenant_id and c.id=a.case_id where a.tenant_id=$1 and a.id=$2 and c.id=$3 and c.legal_entity_id=$4 and a.agent_id=$5 and c.assigned_agent_id=$5 and c.status not in ('Resolved','Closed','Cancelled','Merged')", connection, transaction);
        Add(command, tenantId.Value, assignmentId, caseId, entityId, recipientIdentityId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) { await transaction.CommitAsync(ct); return null; }
        var target = new SupportAssignmentNotificationTarget(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5), reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return target;
    }

    private static async Task EmitAssignmentEventAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid assignmentId, Guid caseId, Guid entityId, Guid recipientIdentityId, Guid actorIdentityId, DateTimeOffset assignedAt, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { assignmentId, caseId, legalEntityId = entityId, recipientIdentityId, assignedActorIdentityId = actorIdentityId, assignedAt });
        await using var outbox = new NpgsqlCommand("insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status,attempts) values($1,'SupportCaseAssignedV1',$2::jsonb,$3,$4,$5,$6,'support','Pending',0)", connection, transaction);
        Add(outbox, Guid.CreateVersion7(), payload, tenantId.Value, assignedAt, assignmentId, assignmentId); await outbox.ExecuteNonQueryAsync(ct);
    }

    private static SupportCaseSummary ReadSummary(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetString(3), Enum.Parse<SupportCaseStatus>(reader.GetString(4)), Enum.Parse<SupportPriority>(reader.GetString(5)), Enum.Parse<SupportSeverity>(reader.GetString(6)), Enum.Parse<SupportChannel>(reader.GetString(7)), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9), reader.GetFieldValue<DateTimeOffset>(10));
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }
    private static async Task<string?> ReadScalarStringAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, CancellationToken ct, params object?[] values) { await using var command = new NpgsqlCommand(sql, connection, transaction); Add(command, values); var value = await command.ExecuteScalarAsync(ct); return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
    private static async Task<(Guid LegalEntityId, Guid ActorId)> ResolveDefaultOwnerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select (select id from platform.legal_entity where tenant_id=$1 order by id limit 1),(select id from platform.identity where tenant_id=$1 and login_prefix='admin' order by id limit 1)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || reader.IsDBNull(0) || reader.IsDBNull(1)) throw new SupportException("support.inbound_owner_not_configured");
        return (reader.GetGuid(0), reader.GetGuid(1));
    }
}
