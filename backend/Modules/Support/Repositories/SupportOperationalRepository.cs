using Modules.Support.DTOs;
using Modules.Support.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Support;
using System.Text.Json;

namespace Modules.Support.Repositories;

public sealed class SupportOperationalRepository(NpgsqlDataSource dataSource, IServiceSupportHandoffCapability? serviceHandoff = null, IQualitySupportHandoffCapability? qualityHandoff = null,
    ISalesSupportHandoffCapability? salesHandoff = null, IPaymentsSupportHandoffCapability? paymentsHandoff = null, ICrmSupportHandoffCapability? crmHandoff = null,
    ISupportHandoffCompletionInterceptor? completionInterceptor = null)
{
    private static readonly JsonSerializerOptions HandoffJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions AssignmentEventJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> ReferenceModules = new(StringComparer.OrdinalIgnoreCase) { "sales", "invoicing", "inventory", "service", "quality", "crm", "payments", "purchasing" };
    private static readonly HashSet<string> HandoffCapabilities = new(StringComparer.OrdinalIgnoreCase) { "service", "quality", "returns", "refunds", "crm" };

    public async Task<CaseReferenceView> AddReferenceAsync(TenantId tenantId, Guid actorId, Guid caseId, AddCaseReferenceRequest request, CancellationToken ct)
    {
        if (!ReferenceModules.Contains(request.SourceModule) || string.IsNullOrWhiteSpace(request.SourceType)) throw new SupportException("support.reference_type_not_allowed");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("insert into business_support.support_case_reference(tenant_id,id,case_id,source_module,source_type,source_id,reference_label,created_by) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict(tenant_id,case_id,source_module,source_type,source_id) do update set reference_label=excluded.reference_label returning id,source_module,source_type,source_id,reference_label,created_at", connection, transaction);
        Add(command, tenantId.Value, id, caseId, request.SourceModule.ToLowerInvariant(), request.SourceType.Trim(), request.SourceId, (object?)request.ReferenceLabel ?? DBNull.Value, actorId);
        await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new CaseReferenceView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<PhoneInteractionView> AddPhoneInteractionAsync(TenantId tenantId, Guid actorId, Guid caseId, AddPhoneInteractionRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.PhoneNumber) || request.PhoneNumber.Length > 80) throw new SupportException("support.phone_number_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("insert into business_support.support_phone_interaction(tenant_id,id,case_id,direction,phone_number,started_at,duration_seconds,outcome,recording_reference,notes,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11) returning id,direction,phone_number,started_at,duration_seconds,outcome,notes,created_at", connection, transaction);
        Add(command, tenantId.Value, id, caseId, request.Direction, request.PhoneNumber.Trim(), request.StartedAt, request.DurationSeconds is null ? DBNull.Value : request.DurationSeconds.Value, (object?)request.Outcome ?? DBNull.Value, (object?)request.RecordingReference ?? DBNull.Value, (object?)request.Notes ?? DBNull.Value, actorId);
        await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new PhoneInteractionView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetInt32(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetFieldValue<DateTimeOffset>(7)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<HandoffView> CreateHandoffAsync(TenantId tenantId, Guid actorId, Guid caseId, CreateSupportHandoffRequest request, CancellationToken ct)
    {
        if (!HandoffCapabilities.Contains(request.TargetCapability) || string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new SupportException("support.handoff_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_handoff(tenant_id,id,case_id,target_capability,request_type,context,idempotency_key,requested_by) values($1,$2,$3,$4,$5,$6::jsonb,$7,$8) on conflict(tenant_id,idempotency_key) do update set updated_at=business_support.support_handoff.updated_at where business_support.support_handoff.case_id=excluded.case_id and business_support.support_handoff.target_capability=excluded.target_capability and business_support.support_handoff.request_type=excluded.request_type and business_support.support_handoff.context=excluded.context returning id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.TargetCapability.ToLowerInvariant(), request.RequestType.Trim(), request.ContextJson ?? "{}", request.IdempotencyKey, actorId);
        await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.handoff_idempotency_conflict"); var result = new HandoffView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<HandoffView> UpdateHandoffAsync(TenantId tenantId, Guid handoffId, UpdateSupportHandoffRequest request, CancellationToken ct)
    {
        if (request.State is not ("Accepted" or "InProgress" or "Rejected" or "Cancelled")) throw new SupportException("support.handoff_state_invalid");
        if (request.LinkedObjectType is not null || request.LinkedObjectId is not null) throw new SupportException("support.handoff_owner_reference_forbidden");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var currentCommand = new NpgsqlCommand("select state from business_support.support_handoff where tenant_id=$1 and id=$2 for update", connection, transaction); Add(currentCommand, tenantId.Value, handoffId); var current = await currentCommand.ExecuteScalarAsync(ct) as string ?? throw new SupportException("support.handoff_not_found"); if (!IsValidHandoffTransition(current, request.State)) throw new SupportException("support.handoff_state_transition");
        await using var command = new NpgsqlCommand("update business_support.support_handoff set state=$1,updated_at=now() where tenant_id=$2 and id=$3 returning id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at", connection, transaction); Add(command, request.State, tenantId.Value, handoffId); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new HandoffView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<HandoffView> ExecuteHandoffAsync(TenantId tenantId, Guid actorId, Guid handoffId, CancellationToken ct)
    {
        string target; string requestType; string contextJson; Guid legalEntityId; Guid? customerPartyId; string title; string description;
        await using (var connection = await dataSource.OpenConnectionAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await SetTenantAsync(connection, transaction, tenantId, ct);
            await using var read = new NpgsqlCommand("select h.target_capability,h.state,h.request_type,h.context::text,c.legal_entity_id,c.customer_party_id,c.subject,coalesce((select m.text_body from business_support.support_message m where m.tenant_id=c.tenant_id and m.case_id=c.id and m.visibility='Customer' order by m.created_at desc limit 1),c.subject) from business_support.support_handoff h join business_support.support_case c on c.tenant_id=h.tenant_id and c.id=h.case_id where h.tenant_id=$1 and h.id=$2 for update", connection, transaction); Add(read, tenantId.Value, handoffId); await using var reader = await read.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.handoff_not_found"); target = reader.GetString(0); var state = reader.GetString(1); requestType = reader.GetString(2); contextJson = reader.GetString(3); legalEntityId = reader.GetGuid(4); customerPartyId = reader.IsDBNull(5) ? null : reader.GetGuid(5); title = reader.GetString(6); description = reader.GetString(7); await reader.CloseAsync(); if (state == "Completed") return await ReadHandoffAsync(connection, transaction, tenantId, handoffId, ct); if (state is not ("Requested" or "Accepted" or "InProgress")) throw new SupportException("support.handoff_state_transition"); await using var mark = new NpgsqlCommand("update business_support.support_handoff set state='InProgress',attempt_count=attempt_count+1,last_attempt_at=now(),last_error=null,updated_at=now() where tenant_id=$1 and id=$2", connection, transaction); Add(mark, tenantId.Value, handoffId); await mark.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct);
        }
        try
        {
            var request = new SupportHandoffOwnerRequest(handoffId, legalEntityId, customerPartyId, title, description, $"support-handoff:{handoffId:D}", contextJson);
            var owner = target switch
            {
                "service" => serviceHandoff is null ? throw new SupportException("support.service_handoff_unavailable") : await serviceHandoff.CreateFromSupportAsync(tenantId, actorId, request, ct),
                "quality" => qualityHandoff is null ? throw new SupportException("support.quality_handoff_unavailable") : await qualityHandoff.CreateFromSupportAsync(tenantId, actorId, request, ct),
                "returns" => salesHandoff is null ? throw new SupportException("support.sales_handoff_unavailable") : await salesHandoff.CreateReturnFromSupportAsync(tenantId, actorId, request, DeserializeContext<SupportSalesReturnRequest>(contextJson, customerPartyId, legalEntityId, title), ct),
                "refunds" => paymentsHandoff is null ? throw new SupportException("support.payments_handoff_unavailable") : await paymentsHandoff.CreateRefundReviewFromSupportAsync(tenantId, actorId, request, DeserializeContext<SupportRefundReviewRequest>(contextJson, customerPartyId, legalEntityId, title), ct),
                "crm" => crmHandoff is null ? throw new SupportException("support.crm_handoff_unavailable") : await crmHandoff.CreateReferralFromSupportAsync(tenantId, actorId, request, DeserializeContext<SupportCommercialReferralRequest>(contextJson, customerPartyId, legalEntityId, title), ct),
                _ => throw new SupportException("support.handoff_capability_unavailable")
            };
            if (completionInterceptor is not null) await completionInterceptor.BeforeCompletionAsync(handoffId, owner, ct);
            return await CompleteHandoffAsync(tenantId, handoffId, owner, ct);
        }
        catch (SupportException ex)
        {
            await FailHandoffAsync(tenantId, handoffId, ex.Code, ct);
            throw;
        }
        catch (Exception ex)
        {
            var ownerCode = ex.Message is { } message && (message.StartsWith("sales.", StringComparison.Ordinal) || message.StartsWith("payments.", StringComparison.Ordinal) || message.StartsWith("crm.", StringComparison.Ordinal))
                ? message : "support.handoff_owner_execution_failed";
            await FailHandoffAsync(tenantId, handoffId, ownerCode, ct);
            throw new SupportException(ownerCode);
        }
    }

    public async Task<EscalationView> CreateEscalationAsync(TenantId tenantId, Guid actorId, Guid caseId, CreateSupportEscalationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EscalationType) || string.IsNullOrWhiteSpace(request.Reason) || string.IsNullOrWhiteSpace(request.Trigger)) throw new SupportException("support.escalation_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        await using var existing = new NpgsqlCommand("select id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at from business_support.support_escalation where tenant_id=$1 and case_id=$2 and escalation_type=$3 and trigger=$4 and status in ('Open','Acknowledged') order by created_at desc limit 1", connection, transaction); Add(existing, tenantId.Value, caseId, request.EscalationType.Trim(), request.Trigger.Trim()); await using var existingReader = await existing.ExecuteReaderAsync(ct); if (await existingReader.ReadAsync(ct)) { var duplicate = ReadEscalation(existingReader); await existingReader.CloseAsync(); await transaction.CommitAsync(ct); return duplicate; }
        await existingReader.CloseAsync();
        await using var command = new NpgsqlCommand("insert into business_support.support_escalation(tenant_id,id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by) values($1,$2,$3,$4,$5,$6,$7,'Open',$8) returning id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at", connection, transaction); Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.EscalationType.Trim(), request.Reason.Trim(), request.Trigger.Trim(), (object?)request.OwnerAgentId ?? DBNull.Value, actorId); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = ReadEscalation(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<EscalationView> UpdateEscalationAsync(TenantId tenantId, Guid escalationId, UpdateSupportEscalationRequest request, CancellationToken ct)
    {
        if (request.Status is not ("Open" or "Acknowledged" or "Resolved" or "Cancelled")) throw new SupportException("support.escalation_status_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("update business_support.support_escalation set status=$1,owner_agent_id=$2,resolved_at=case when $1 in ('Resolved','Cancelled') then coalesce(resolved_at,now()) else resolved_at end where tenant_id=$3 and id=$4 returning id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at", connection, transaction); Add(command, request.Status, (object?)request.OwnerAgentId ?? DBNull.Value, tenantId.Value, escalationId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.escalation_not_found"); var result = ReadEscalation(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public Task<SupportRoutingDecisionView> PreviewRoutingAsync(TenantId tenantId, PreviewSupportRoutingRequest request, CancellationToken ct) => ResolveRoutingAsync(tenantId, request.CaseId, request.QueueId, false, Guid.Empty, ct);

    public Task<SupportRoutingDecisionView> RouteAsync(TenantId tenantId, Guid actorId, Guid caseId, Guid? queueId, CancellationToken ct) => ResolveRoutingAsync(tenantId, caseId, queueId, true, actorId, ct);

    public async Task<IReadOnlyCollection<SupportQueueView>> ListQueuesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var command = new NpgsqlCommand("select q.id,q.name,q.team_id,q.status,(select count(*) from business_support.support_case c where c.tenant_id=q.tenant_id and c.assigned_queue_id=q.id and c.status in ('New','Open')) from business_support.support_queue q where q.tenant_id=$1 order by q.name,q.id", connection, transaction); Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<SupportQueueView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetString(3), Convert.ToInt32(reader.GetInt64(4)))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportCaseSummary>> GetQueueWorkAsync(TenantId tenantId, Guid queueId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var command = new NpgsqlCommand("select c.id,c.case_number,c.customer_party_id,c.subject,c.status,c.priority,c.severity,c.channel,c.assigned_agent_id,c.created_at,c.updated_at from business_support.support_case c join business_support.support_queue q on q.tenant_id=c.tenant_id and q.id=c.assigned_queue_id where c.tenant_id=$1 and c.assigned_queue_id=$2 and c.status in ('New','Open') order by case c.priority when 'Critical' then 0 when 'High' then 1 when 'Normal' then 2 else 3 end,c.updated_at,c.id limit 100", connection, transaction); Add(command, tenantId.Value, queueId); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<SupportCaseSummary>(); while (await reader.ReadAsync(ct)) result.Add(ReadSummary(reader)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public Task<SupportWorkPage> GetMyWorkAsync(TenantId tenantId, Guid actorId, Guid legalEntityId, int? pageSize, string? cursor, CancellationToken ct) =>
        GetWorkPageAsync(tenantId, actorId, legalEntityId, null, pageSize, cursor, ct);

    public Task<SupportWorkPage> GetQueueWorkPageAsync(TenantId tenantId, Guid actorId, Guid legalEntityId, Guid queueId, int? pageSize, string? cursor, CancellationToken ct) =>
        GetWorkPageAsync(tenantId, actorId, legalEntityId, queueId, pageSize, cursor, ct);

    public async Task<IReadOnlyCollection<SupportWorkQueueView>> ListMyWorkQueuesAsync(TenantId tenantId, Guid actorId, Guid legalEntityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select q.id,q.name from business_support.support_queue_member m join business_support.support_queue q on q.tenant_id=m.tenant_id and q.id=m.queue_id where m.tenant_id=$1 and m.agent_id=$2 and q.status='Active' and exists(select 1 from business_support.support_case c where c.tenant_id=q.tenant_id and c.assigned_queue_id=q.id and c.legal_entity_id=$3 and c.status in ('New','Open')) order by q.name,q.id limit 100", connection, transaction);
        Add(command, tenantId.Value, actorId, legalEntityId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<SupportWorkQueueView>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetString(1)));
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return rows;
    }

    private async Task<SupportWorkPage> GetWorkPageAsync(TenantId tenantId, Guid actorId, Guid legalEntityId, Guid? queueId, int? requestedSize, string? cursor, CancellationToken ct)
    {
        var size = Math.Clamp(requestedSize ?? 25, 1, 100);
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            try { var parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|'); before = DateTimeOffset.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture); beforeId = Guid.Parse(parts[1]); }
            catch (Exception ex) when (ex is FormatException or ArgumentException or IndexOutOfRangeException) { throw new SupportException("support.work_cursor_invalid"); }
        }
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        if (queueId is not null)
        {
            await using var membership = new NpgsqlCommand("select 1 from business_support.support_queue_member m join business_support.support_queue q on q.tenant_id=m.tenant_id and q.id=m.queue_id where m.tenant_id=$1 and m.queue_id=$2 and m.agent_id=$3 and q.status='Active'", connection, transaction);
            Add(membership, tenantId.Value, queueId.Value, actorId);
            if (await membership.ExecuteScalarAsync(ct) is null) throw new SupportException("support.queue_access_denied");
        }
        var sql = """
            select c.id,c.case_number,c.subject,c.status,c.priority,c.severity,c.assigned_queue_id,
                   coalesce(s.next_response_due_at,s.resolution_due_at),assignment.reason,c.updated_at,q.name,assignee.display_name
            from business_support.support_case c
            left join business_support.support_case_sla s on s.tenant_id=c.tenant_id and s.case_id=c.id
            left join business_support.support_queue q on q.tenant_id=c.tenant_id and q.id=c.assigned_queue_id
            left join platform.membership assignee on assignee.tenant_id=c.tenant_id and assignee.identity_id=c.assigned_agent_id and assignee.status='Active'
            left join lateral (select a.reason from business_support.support_case_assignment a where a.tenant_id=c.tenant_id and a.case_id=c.id order by a.assigned_at desc,a.id desc limit 1) assignment on true
            where c.tenant_id=$1 and c.legal_entity_id=$2 and c.status in ('New','Open')
              and (($3::uuid is null and c.assigned_agent_id=$4) or ($3::uuid is not null and c.assigned_queue_id=$3))
              and ($5::timestamptz is null or (c.updated_at,c.id)<($5,$6))
            order by c.updated_at desc,c.id desc limit $7
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, (object?)queueId ?? DBNull.Value, actorId, (object?)before ?? DBNull.Value, (object?)beforeId ?? DBNull.Value, size + 1);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<(SupportWorkItemView Item, DateTimeOffset Updated)>();
        while (await reader.ReadAsync(ct))
        {
            var status = reader.GetString(3);
            rows.Add((new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), status, reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7), reader.IsDBNull(8) ? null : reader.GetString(8), status == "New" ? "triage" : "continue", reader.IsDBNull(10) ? null : reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetString(11)), reader.GetFieldValue<DateTimeOffset>(9)));
        }
        await reader.CloseAsync();
        var hasMore = rows.Count > size;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        string? next = null;
        if (hasMore && rows.Count > 0)
        {
            next = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{rows[^1].Updated.ToString("O", System.Globalization.CultureInfo.InvariantCulture)}|{rows[^1].Item.CaseId:D}"));
        }
        await transaction.CommitAsync(ct);
        return new(rows.Select(x => x.Item).ToArray(), next);
    }

    public async Task<SupportCaseSummary> AssignNextAsync(TenantId tenantId, Guid actorId, Guid queueId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); var now = DateTimeOffset.UtcNow;
        await using var update = new NpgsqlCommand("with candidate as (select c.id from business_support.support_case c where c.tenant_id=$1 and c.assigned_queue_id=$2 and c.assigned_agent_id is null and c.status in ('New','Open') order by case c.priority when 'Critical' then 0 when 'High' then 1 when 'Normal' then 2 else 3 end,c.updated_at,c.id for update skip locked limit 1) update business_support.support_case c set assigned_agent_id=$3,status=case when c.status='New' then 'Open' else c.status end,updated_at=$4 from candidate where c.tenant_id=$1 and c.id=candidate.id returning c.id,c.case_number,c.customer_party_id,c.subject,c.status,c.priority,c.severity,c.channel,c.assigned_agent_id,c.created_at,c.updated_at,c.legal_entity_id", connection, transaction); Add(update, tenantId.Value, queueId, actorId, now); await using var reader = await update.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.queue_empty"); var result = ReadSummary(reader); var legalEntityId = reader.GetGuid(11); await reader.CloseAsync(); var assignmentId = Guid.CreateVersion7(); await using var history = new NpgsqlCommand("insert into business_support.support_case_assignment(tenant_id,id,case_id,agent_id,reason,assigned_by,assigned_at) values($1,$2,$3,$4,'queue_assign_next',$4,$5)", connection, transaction); Add(history, tenantId.Value, assignmentId, result.Id, actorId, now); await history.ExecuteNonQueryAsync(ct); await using var stateHistory = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,'New','Open','queue_assign_next',$4,$5) on conflict do nothing", connection, transaction); Add(stateHistory, tenantId.Value, Guid.CreateVersion7(), result.Id, actorId, now); await stateHistory.ExecuteNonQueryAsync(ct); await EmitAssignmentEventAsync(connection, transaction, tenantId, assignmentId, result.Id, legalEntityId, actorId, now, ct); await transaction.CommitAsync(ct); return result;
    }

    private static async Task EmitAssignmentEventAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId,
        Guid assignmentId, Guid caseId, Guid legalEntityId, Guid recipientIdentityId, DateTimeOffset assignedAt, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { assignmentId, caseId, legalEntityId, recipientIdentityId, assignedActorIdentityId = recipientIdentityId, assignedAt }, AssignmentEventJsonOptions);
        await using var command = new NpgsqlCommand("insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status,attempts) values($1,'SupportCaseAssignedV1',$2::jsonb,$3,$4,$5,$6,'support','Pending',0)", connection, transaction);
        Add(command, Guid.CreateVersion7(), payload, tenantId.Value, assignedAt, assignmentId, assignmentId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<SupportPresenceView> SetPresenceAsync(TenantId tenantId, Guid agentId, SetSupportPresenceRequest request, CancellationToken ct)
    {
        if (request.Presence is not ("Available" or "Busy" or "Away" or "Offline") || request.CapacityOverride is <= 0) throw new SupportException("support.presence_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var command = new NpgsqlCommand("insert into business_support.support_agent_presence(tenant_id,agent_id,presence,capacity_override,changed_at) values($1,$2,$3,$4,now()) on conflict(tenant_id,agent_id) do update set presence=excluded.presence,capacity_override=excluded.capacity_override,changed_at=excluded.changed_at returning agent_id,presence,capacity_override,changed_at", connection, transaction); Add(command, tenantId.Value, agentId, request.Presence, (object?)request.CapacityOverride ?? DBNull.Value); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new SupportPresenceView(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2), reader.GetFieldValue<DateTimeOffset>(3)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    private async Task<SupportRoutingDecisionView> ResolveRoutingAsync(TenantId tenantId, Guid caseId, Guid? requestedQueueId, bool commit, Guid actorId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        Guid? queueId = requestedQueueId; string explanation;
        if (queueId is not null)
        {
            await using var queue = new NpgsqlCommand("select id from business_support.support_queue where tenant_id=$1 and id=$2 and status='Active'", connection, transaction); Add(queue, tenantId.Value, queueId.Value); if (await queue.ExecuteScalarAsync(ct) is null) throw new SupportException("support.queue_not_found"); explanation = "Explicit queue selected";
        }
        else
        {
            await using var rule = new NpgsqlCommand("select r.id,r.target_queue_id,r.name from business_support.support_routing_rule_version r where r.tenant_id=$1 and r.status='Active' and r.effective_from <= now() and (r.effective_to is null or r.effective_to > now()) and r.target_queue_id is not null order by r.priority,r.effective_from desc limit 1", connection, transaction); Add(rule, tenantId.Value); await using var ruleReader = await rule.ExecuteReaderAsync(ct); if (await ruleReader.ReadAsync(ct)) { queueId = ruleReader.GetGuid(1); explanation = $"Routing rule: {ruleReader.GetString(2)}"; } else explanation = "Default queue fallback"; await ruleReader.CloseAsync();
            if (queueId is null) { await using var fallback = new NpgsqlCommand("select id from business_support.support_queue where tenant_id=$1 and status='Active' order by name,id limit 1", connection, transaction); Add(fallback, tenantId.Value); var fallbackValue = await fallback.ExecuteScalarAsync(ct); queueId = fallbackValue is Guid fallbackId ? fallbackId : null; }
        }
        if (queueId is null) throw new SupportException("support.queue_not_configured");
        var decisionId = Guid.CreateVersion7();
        if (commit)
        {
            await using var update = new NpgsqlCommand("update business_support.support_case set assigned_queue_id=$1,updated_at=now() where tenant_id=$2 and id=$3", connection, transaction); Add(update, queueId.Value, tenantId.Value, caseId); await update.ExecuteNonQueryAsync(ct);
            await using var decision = new NpgsqlCommand("insert into business_support.support_case_routing_decision(tenant_id,id,case_id,queue_id,routing_method,explanation) values($1,$2,$3,$4,'Rule',$5)", connection, transaction); Add(decision, tenantId.Value, decisionId, caseId, queueId.Value, explanation); await decision.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return new(decisionId, caseId, queueId, null, "Rule", explanation, commit);
    }

    public async Task<CsatView> SubmitCsatAsync(TenantId tenantId, Guid caseId, SubmitCsatRequest request, CancellationToken ct)
    {
        if (request.Score is < 1 or > 5) throw new SupportException("support.csat_score_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_case_csat(tenant_id,id,case_id,score,comment,channel) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,case_id) do nothing returning id,score,comment,channel,submitted_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.Score, (object?)request.Comment ?? DBNull.Value, request.Channel.Trim());
        await using var reader = await command.ExecuteReaderAsync(ct);
        CsatView result;
        if (await reader.ReadAsync(ct)) result = new(reader.GetGuid(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4));
        else { await reader.CloseAsync(); await using var prior = new NpgsqlCommand("select id,score,comment,channel,submitted_at from business_support.support_case_csat where tenant_id=$1 and case_id=$2", connection, transaction); Add(prior, tenantId.Value, caseId); await using var priorReader = await prior.ExecuteReaderAsync(ct); if (!await priorReader.ReadAsync(ct)) throw new SupportException("support.csat_not_found"); result = new(priorReader.GetGuid(0), priorReader.GetInt32(1), priorReader.IsDBNull(2) ? null : priorReader.GetString(2), priorReader.GetString(3), priorReader.GetFieldValue<DateTimeOffset>(4)); await priorReader.CloseAsync(); }
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<KnowledgeArticleView>> SearchKnowledgeAsync(TenantId tenantId, string query, string? locale, bool customerVisible = false, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,slug,title,locale,category_id,ts_rank(to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')),plainto_tsquery('simple',$2)) from business_support.support_knowledge_article where tenant_id=$1 and status='Published' and ($3='' or locale=$3) and ($4=false or audience in ('CustomerPortal','Public')) and ($2='' or to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')) @@ plainto_tsquery('simple',$2)) order by 6 desc,id limit 50", connection, transaction);
        Add(command, tenantId.Value, query.Trim(), locale?.Trim() ?? "", customerVisible); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<KnowledgeArticleView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetDouble(5))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<ReplyTemplateView> CreateReplyTemplateAsync(TenantId tenantId, Guid actorId, CreateReplyTemplateRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Locale) || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Body)) throw new SupportException("support.reply_template_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_reply_template(tenant_id,id,code,locale,name,body,status,created_by) values($1,$2,$3,$4,$5,$6,'Active',$7) on conflict(tenant_id,code,locale) do update set name=excluded.name,body=excluded.body,status='Active',updated_at=now() returning id,code,locale,name,body,status,updated_at", connection, transaction); Add(command, tenantId.Value, Guid.CreateVersion7(), request.Code.Trim(), request.Locale.Trim(), request.Name.Trim(), request.Body.Trim(), actorId); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new ReplyTemplateView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<KnownIssueView> CreateKnownIssueAsync(TenantId tenantId, Guid actorId, CreateKnownIssueRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description)) throw new SupportException("support.known_issue_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_known_issue(tenant_id,id,code,title,description,workaround,knowledge_article_id,created_by) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict(tenant_id,code) do update set title=excluded.title,description=excluded.description,workaround=excluded.workaround,knowledge_article_id=excluded.knowledge_article_id,updated_at=now() returning id,code,title,description,status,workaround,knowledge_article_id,updated_at", connection, transaction); Add(command, tenantId.Value, Guid.CreateVersion7(), request.Code.Trim(), request.Title.Trim(), request.Description.Trim(), (object?)request.Workaround ?? DBNull.Value, (object?)request.KnowledgeArticleId ?? DBNull.Value, actorId); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = ReadKnownIssue(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<KnownIssueView> UpdateKnownIssueAsync(TenantId tenantId, Guid issueId, UpdateKnownIssueRequest request, CancellationToken ct)
    {
        if (request.Status is not ("Open" or "Mitigated" or "Resolved" or "Retired")) throw new SupportException("support.known_issue_status_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("update business_support.support_known_issue set status=$1,workaround=coalesce($2,workaround),updated_at=now() where tenant_id=$3 and id=$4 returning id,code,title,description,status,workaround,knowledge_article_id,updated_at", connection, transaction); Add(command, request.Status, (object?)request.Workaround ?? DBNull.Value, tenantId.Value, issueId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.known_issue_not_found"); var result = ReadKnownIssue(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<KnowledgeArticleAdminView> CreateKnowledgeArticleAsync(TenantId tenantId, Guid actorId, CreateKnowledgeArticleRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Slug) || string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Locale) || string.IsNullOrWhiteSpace(request.Body)) throw new SupportException("support.knowledge_article_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); var articleId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow;
        await using var article = new NpgsqlCommand("insert into business_support.support_knowledge_article(tenant_id,id,slug,title,locale,body,category_id,status,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,'Draft',$8,$9,$9) returning id,slug,title,locale,status,category_id,updated_at", connection, transaction); Add(article, tenantId.Value, articleId, request.Slug.Trim(), request.Title.Trim(), request.Locale.Trim(), request.Body.Trim(), (object?)request.CategoryId ?? DBNull.Value, actorId, now); await using var reader = await article.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new KnowledgeArticleAdminView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync();
        await using var version = new NpgsqlCommand("insert into business_support.support_knowledge_article_version(tenant_id,id,article_id,version_number,title,body,locale,created_by) values($1,$2,$3,1,$4,$5,$6,$7)", connection, transaction); Add(version, tenantId.Value, Guid.CreateVersion7(), articleId, request.Title.Trim(), request.Body.Trim(), request.Locale.Trim(), actorId); await version.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct); return result;
    }

    public async Task<KnowledgeVersionView> CreateKnowledgeVersionAsync(TenantId tenantId, Guid actorId, Guid articleId, CreateKnowledgeVersionRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Body)) throw new SupportException("support.knowledge_version_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var article = new NpgsqlCommand("select locale from business_support.support_knowledge_article where tenant_id=$1 and id=$2", connection, transaction); Add(article, tenantId.Value, articleId); var locale = await article.ExecuteScalarAsync(ct) as string ?? throw new SupportException("support.knowledge_article_not_found"); await using var version = new NpgsqlCommand("insert into business_support.support_knowledge_article_version(tenant_id,id,article_id,version_number,title,body,locale,created_by) select $1,$2,$3,coalesce(max(version_number),0)+1,$4,$5,$6,$7 from business_support.support_knowledge_article_version where tenant_id=$1 and article_id=$3 returning id,article_id,version_number,title,body,locale,status,created_by,created_at,reviewed_by,reviewed_at,published_at", connection, transaction); Add(version, tenantId.Value, Guid.CreateVersion7(), articleId, request.Title.Trim(), request.Body.Trim(), locale, actorId); await using var reader = await version.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = ReadKnowledgeVersion(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<KnowledgeVersionView> TransitionKnowledgeVersionAsync(TenantId tenantId, Guid actorId, Guid versionId, string targetStatus, CancellationToken ct)
    {
        if (targetStatus is not ("InReview" or "Published" or "Retired")) throw new SupportException("support.knowledge_status_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var read = new NpgsqlCommand("select id,article_id,version_number,title,body,locale,status,created_by,created_at,reviewed_by,reviewed_at,published_at from business_support.support_knowledge_article_version where tenant_id=$1 and id=$2 for update", connection, transaction); Add(read, tenantId.Value, versionId); await using var reader = await read.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.knowledge_version_not_found"); var current = ReadKnowledgeVersion(reader); await reader.CloseAsync(); if (targetStatus == "InReview" && current.Status != "Draft" || targetStatus == "Published" && current.Status != "InReview" || targetStatus == "Retired" && current.Status != "Published") throw new SupportException("support.knowledge_status_transition");
        var now = DateTimeOffset.UtcNow; await using var update = new NpgsqlCommand("update business_support.support_knowledge_article_version set status=$1,reviewed_by=case when $1 in ('InReview','Published') then $2 else reviewed_by end,reviewed_at=case when $1 in ('InReview','Published') then $3 else reviewed_at end,published_at=case when $1='Published' then $3 else published_at end where tenant_id=$4 and id=$5 returning id,article_id,version_number,title,body,locale,status,created_by,created_at,reviewed_by,reviewed_at,published_at", connection, transaction); Add(update, targetStatus, actorId, now, tenantId.Value, versionId); await using var updatedReader = await update.ExecuteReaderAsync(ct); await updatedReader.ReadAsync(ct); var result = ReadKnowledgeVersion(updatedReader); await updatedReader.CloseAsync(); if (targetStatus == "Published") { await using var publish = new NpgsqlCommand("update business_support.support_knowledge_article set title=$1,body=$2,status='Published',published_at=$3,updated_at=$3 where tenant_id=$4 and id=$5", connection, transaction); Add(publish, result.Title, result.Body, now, tenantId.Value, result.ArticleId); await publish.ExecuteNonQueryAsync(ct); } else if (targetStatus == "Retired") { await using var retire = new NpgsqlCommand("update business_support.support_knowledge_article set status='Retired',updated_at=$1 where tenant_id=$2 and id=$3", connection, transaction); Add(retire, now, tenantId.Value, result.ArticleId); await retire.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportCaseSlaView> EnsureSlaAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var existing = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(existing, tenantId.Value, caseId); await using var existingReader = await existing.ExecuteReaderAsync(ct); if (await existingReader.ReadAsync(ct)) { var result = ReadSla(existingReader); await existingReader.CloseAsync(); await transaction.CommitAsync(ct); return result; }
        await existingReader.CloseAsync();
        await using var policy = new NpgsqlCommand("select p.id,p.first_response_target_seconds,p.resolution_target_seconds,p.business_calendar_id,c.time_zone,c.working_days,c.daily_start,c.daily_end,c.holidays from business_support.support_case x join business_support.support_sla_policy_version p on p.tenant_id=x.tenant_id and p.status='Active' and p.effective_from <= now() and (p.effective_to is null or p.effective_to > now()) and (p.priority is null or p.priority=x.priority) and (p.severity is null or p.severity=x.severity) and (p.channel is null or p.channel=x.channel) left join business_support.support_business_calendar c on c.tenant_id=p.tenant_id and c.id=p.business_calendar_id where x.tenant_id=$1 and x.id=$2 order by (p.priority is not null)::int+(p.severity is not null)::int+(p.channel is not null)::int desc,p.effective_from desc limit 1", connection, transaction); Add(policy, tenantId.Value, caseId); await using var policyReader = await policy.ExecuteReaderAsync(ct); if (!await policyReader.ReadAsync(ct)) throw new SupportException("support.sla_policy_not_found"); var policyId = policyReader.GetGuid(0); var firstTarget = policyReader.IsDBNull(1) ? (TimeSpan?)null : TimeSpan.FromSeconds(policyReader.GetInt32(1)); var resolutionTarget = TimeSpan.FromSeconds(policyReader.GetInt32(2)); var calendar = ReadCalendar(policyReader); await policyReader.CloseAsync();
        var now = DateTimeOffset.UtcNow; DateTimeOffset? firstDue = firstTarget is null ? null : SupportSlaRules.AddBusinessTime(now, firstTarget.Value, calendar); var resolutionDue = SupportSlaRules.AddBusinessTime(now, resolutionTarget, calendar); var slaId = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand("insert into business_support.support_case_sla(tenant_id,id,case_id,policy_version_id,first_response_due_at,resolution_due_at) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,case_id) do nothing", connection, transaction); Add(insert, tenantId.Value, slaId, caseId, policyId, (object?)firstDue ?? DBNull.Value, resolutionDue); await insert.ExecuteNonQueryAsync(ct);
        await using var resultCommand = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(resultCommand, tenantId.Value, caseId); await using var resultReader = await resultCommand.ExecuteReaderAsync(ct); await resultReader.ReadAsync(ct); var resultValue = ReadSla(resultReader); await resultReader.CloseAsync(); await transaction.CommitAsync(ct); return resultValue;
    }

    public async Task<SupportCaseSlaView?> GetSlaAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); return null; }
        var result = ReadSla(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportSlaRiskView>> ListSlaAtRiskAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select s.case_id,s.id,s.first_response_due_at,s.resolution_due_at,s.first_response_breached,s.resolution_breached,c.case_number,c.subject from business_support.support_case_sla s join business_support.support_case c on c.tenant_id=s.tenant_id and c.id=s.case_id where s.tenant_id=$1 and ((s.first_response_at is null and s.first_response_due_at <= now()+interval '1 hour') or (s.resolution_at is null and s.resolution_due_at <= now()+interval '1 hour')) order by s.resolution_due_at,s.case_id limit 100", connection, transaction); Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<SupportSlaRiskView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetBoolean(4), reader.GetBoolean(5), reader.GetString(6), reader.GetString(7))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportSlaMonitorView> MonitorSlaAsync(TenantId tenantId, Guid actorId, CancellationToken ct)
    {
        var firstResponseBreaches = 0;
        var resolutionBreaches = 0;
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var now = DateTimeOffset.UtcNow;
        await using var select = new NpgsqlCommand("select id,case_id,first_response_due_at,resolution_due_at,first_response_breached,resolution_breached from business_support.support_case_sla where tenant_id=$1 and ((first_response_at is null and first_response_due_at <= $2 and first_response_breached=false) or (resolution_at is null and resolution_due_at <= $2 and resolution_breached=false)) order by coalesce(first_response_due_at,resolution_due_at),id for update skip locked limit 500", connection, transaction);
        Add(select, tenantId.Value, now);
        var due = new List<(Guid SlaId, Guid CaseId, DateTimeOffset? FirstDue, DateTimeOffset ResolutionDue, bool FirstBreached, bool ResolutionBreached)>();
        await using (var reader = await select.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct)) due.Add((reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetBoolean(4), reader.GetBoolean(5)));
        }
        foreach (var item in due)
        {
            if (!item.FirstBreached && item.FirstDue is { } firstDue && firstDue <= now)
            {
                await using var update = new NpgsqlCommand("update business_support.support_case_sla set first_response_breached=true where tenant_id=$1 and id=$2 and first_response_at is null and first_response_breached=false", connection, transaction);
                Add(update, tenantId.Value, item.SlaId);
                if (await update.ExecuteNonQueryAsync(ct) == 1)
                {
                    await InsertSlaEventAsync(connection, transaction, tenantId, item.SlaId, item.CaseId, "Breach", "FirstResponse", firstDue, null, null, "first_response_deadline_elapsed", actorId, "monitor", "{}", ct);
                    firstResponseBreaches++;
                }
            }
            if (!item.ResolutionBreached && item.ResolutionDue <= now)
            {
                await using var update = new NpgsqlCommand("update business_support.support_case_sla set resolution_breached=true where tenant_id=$1 and id=$2 and resolution_at is null and resolution_breached=false", connection, transaction);
                Add(update, tenantId.Value, item.SlaId);
                if (await update.ExecuteNonQueryAsync(ct) == 1)
                {
                    await InsertSlaEventAsync(connection, transaction, tenantId, item.SlaId, item.CaseId, "Breach", "Resolution", item.ResolutionDue, null, null, "resolution_deadline_elapsed", actorId, "monitor", "{}", ct);
                    resolutionBreaches++;
                }
            }
        }
        await transaction.CommitAsync(ct);
        return new SupportSlaMonitorView(firstResponseBreaches, resolutionBreaches);
    }

    public async Task<SupportCaseSlaView> OverrideSlaAsync(TenantId tenantId, Guid actorId, Guid caseId, SupportSlaOverrideRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.FirstResponseDueAt is null && request.NextResponseDueAt is null && request.ResolutionDueAt is null)
            throw new SupportException("support.sla_override_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var read = new NpgsqlCommand("select id,first_response_due_at,next_response_due_at,resolution_due_at from business_support.support_case_sla where tenant_id=$1 and case_id=$2 for update", connection, transaction);
        Add(read, tenantId.Value, caseId);
        await using var reader = await read.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.sla_not_found");
        var slaId = reader.GetGuid(0);
        var previousFirst = reader.IsDBNull(1) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(1);
        var previousNext = reader.IsDBNull(2) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(2);
        var previousResolution = reader.GetFieldValue<DateTimeOffset>(3);
        await reader.CloseAsync();
        var details = JsonSerializer.Serialize(new { previousFirst, previousNext, previousResolution, request.FirstResponseDueAt, request.NextResponseDueAt, request.ResolutionDueAt });
        await using var update = new NpgsqlCommand("update business_support.support_case_sla set first_response_due_at=coalesce($1,first_response_due_at),next_response_due_at=coalesce($2,next_response_due_at),resolution_due_at=coalesce($3,resolution_due_at) where tenant_id=$4 and case_id=$5", connection, transaction);
        Add(update, (object?)request.FirstResponseDueAt ?? DBNull.Value, (object?)request.NextResponseDueAt ?? DBNull.Value, (object?)request.ResolutionDueAt ?? DBNull.Value, tenantId.Value, caseId);
        await update.ExecuteNonQueryAsync(ct);
        await InsertSlaEventAsync(connection, transaction, tenantId, slaId, caseId, "Override", null, null, previousResolution, request.ResolutionDueAt, request.Reason.Trim(), actorId, "api", details, ct);
        await using var result = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction);
        Add(result, tenantId.Value, caseId);
        await using var resultReader = await result.ExecuteReaderAsync(ct);
        await resultReader.ReadAsync(ct);
        var value = ReadSla(resultReader);
        await resultReader.CloseAsync();
        await transaction.CommitAsync(ct);
        return value;
    }

    private static async Task InsertSlaEventAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid slaId, Guid caseId, string eventType, string? metric, DateTimeOffset? deadlineAt, DateTimeOffset? previousDeadlineAt, DateTimeOffset? newDeadlineAt, string reason, Guid actorId, string source, string details, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("insert into business_support.support_case_sla_event(tenant_id,id,sla_id,case_id,event_type,metric,deadline_at,previous_deadline_at,new_deadline_at,reason,actor_id,source,details) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13::jsonb) on conflict(tenant_id,sla_id,metric) where event_type='Breach' do nothing", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), slaId, caseId, eventType, (object?)metric ?? DBNull.Value, (object?)deadlineAt ?? DBNull.Value, (object?)previousDeadlineAt ?? DBNull.Value, (object?)newDeadlineAt ?? DBNull.Value, reason, actorId == Guid.Empty ? DBNull.Value : actorId, source, details);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static SupportCaseSlaView ReadSla(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4), reader.GetFieldValue<DateTimeOffset>(5), reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7), reader.GetBoolean(8), reader.GetBoolean(9), reader.GetInt64(10));
    private static SupportCaseSummary ReadSummary(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetString(3), Enum.Parse<SupportCaseStatus>(reader.GetString(4)), Enum.Parse<SupportPriority>(reader.GetString(5)), Enum.Parse<SupportSeverity>(reader.GetString(6)), Enum.Parse<SupportChannel>(reader.GetString(7)), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9), reader.GetFieldValue<DateTimeOffset>(10));
    private static EscalationView ReadEscalation(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetString(6), reader.GetGuid(7), reader.GetFieldValue<DateTimeOffset>(8), reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9));
    private static KnowledgeVersionView ReadKnowledgeVersion(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetGuid(7), reader.GetFieldValue<DateTimeOffset>(8), reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10), reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11));
    private static KnownIssueView ReadKnownIssue(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7));
    private static bool IsValidHandoffTransition(string current, string target) => current switch { "Requested" => target is "Accepted" or "Rejected" or "Cancelled", "Accepted" => target is "InProgress" or "Rejected" or "Cancelled", "InProgress" => target is "Completed" or "Rejected" or "Cancelled", _ => false };
    private static SupportBusinessCalendar ReadCalendar(NpgsqlDataReader reader)
    {
        if (reader.IsDBNull(4)) return new("UTC", new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }, new TimeOnly(0, 0), new TimeOnly(23, 59, 59), new HashSet<DateOnly>());
        var workingDays = JsonSerializer.Deserialize<int[]>(reader.GetString(5))?.Select(day => (DayOfWeek)day).ToHashSet() ?? new HashSet<DayOfWeek>();
        var holidays = JsonSerializer.Deserialize<string[]>(reader.GetString(8))?.Select(DateOnly.Parse).ToHashSet() ?? new HashSet<DateOnly>();
        return new(reader.GetString(4), workingDays, TimeOnly.FromTimeSpan(reader.GetTimeSpan(6)), TimeOnly.FromTimeSpan(reader.GetTimeSpan(7)), holidays);
    }

    public async Task<ExternalIdentityView> ResolveExternalIdentityAsync(TenantId tenantId, ResolveExternalIdentityRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Address)) throw new SupportException("support.external_identity_required");
        var normalized = Normalize(request.Channel, request.Address);
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_external_identity(tenant_id,id,channel,normalized_address,display_name,provider_identity_ref) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,channel,normalized_address) do update set display_name=coalesce(excluded.display_name,business_support.support_external_identity.display_name),updated_at=now() returning id,channel,normalized_address,display_name,verification_state,linked_contact_id,linked_party_id,created_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), request.Channel, normalized, (object?)request.DisplayName ?? DBNull.Value, (object?)request.ProviderIdentityReference ?? DBNull.Value); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new ExternalIdentityView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<ExternalIdentityView> LinkExternalIdentityAsync(TenantId tenantId, Guid actorId, Guid identityId, LinkExternalIdentityRequest request, CancellationToken ct)
    {
        if ((request.ContactId is null && request.PartyId is null) || string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.identity_link_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var identity = new NpgsqlCommand("select id,channel,normalized_address,display_name,verification_state,linked_contact_id,linked_party_id,created_at from business_support.support_external_identity where tenant_id=$1 and id=$2 for update", connection, transaction); Add(identity, tenantId.Value, identityId); await using var identityReader = await identity.ExecuteReaderAsync(ct); if (!await identityReader.ReadAsync(ct)) throw new SupportException("support.external_identity_not_found"); var prior = new ExternalIdentityView(identityReader.GetGuid(0), identityReader.GetString(1), identityReader.GetString(2), identityReader.IsDBNull(3) ? null : identityReader.GetString(3), identityReader.GetString(4), identityReader.IsDBNull(5) ? null : identityReader.GetGuid(5), identityReader.IsDBNull(6) ? null : identityReader.GetGuid(6), identityReader.GetFieldValue<DateTimeOffset>(7)); await identityReader.CloseAsync();
        if (request.PartyId is { } partyId) await EnsureDirectoryRowAsync(connection, transaction, "select 1 from foundation_directory.party where tenant_id=$1 and id=$2", tenantId, partyId, "support.party_not_found", ct);
        if (request.ContactId is { } contactId) await EnsureDirectoryRowAsync(connection, transaction, "select 1 from foundation_directory.contact_person where tenant_id=$1 and id=$2", tenantId, contactId, "support.contact_not_found", ct);
        await using var history = new NpgsqlCommand("insert into business_support.support_external_identity_link_history(tenant_id,id,external_identity_id,previous_contact_id,previous_party_id,new_contact_id,new_party_id,reason,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", connection, transaction); Add(history, tenantId.Value, Guid.CreateVersion7(), identityId, (object?)prior.LinkedContactId ?? DBNull.Value, (object?)prior.LinkedPartyId ?? DBNull.Value, (object?)request.ContactId ?? DBNull.Value, (object?)request.PartyId ?? DBNull.Value, request.Reason.Trim(), actorId); await history.ExecuteNonQueryAsync(ct);
        await using var update = new NpgsqlCommand("update business_support.support_external_identity set linked_contact_id=$1,linked_party_id=$2,verification_state='Verified',updated_at=now() where tenant_id=$3 and id=$4 returning id,channel,normalized_address,display_name,verification_state,linked_contact_id,linked_party_id,created_at", connection, transaction); Add(update, (object?)request.ContactId ?? DBNull.Value, (object?)request.PartyId ?? DBNull.Value, tenantId.Value, identityId); await using var reader = await update.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new ExternalIdentityView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    private static async Task EnsureDirectoryRowAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, TenantId tenantId, Guid id, string errorCode, CancellationToken ct)
    { await using var command = new NpgsqlCommand(sql, connection, transaction); Add(command, tenantId.Value, id); if (await command.ExecuteScalarAsync(ct) is null) throw new SupportException(errorCode); }

    public async Task<SupportCaseRelationView> MergeAsync(TenantId tenantId, Guid actorId, Guid sourceCaseId, MergeSupportCaseRequest request, CancellationToken ct)
    {
        if (sourceCaseId == request.TargetCaseId || string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.merge_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsureCaseAsync(connection, transaction, tenantId, sourceCaseId, ct); await EnsureCaseAsync(connection, transaction, tenantId, request.TargetCaseId, ct);
        await using var currentCommand = new NpgsqlCommand("select status from business_support.support_case where tenant_id=$1 and id=$2 for update", connection, transaction); Add(currentCommand, tenantId.Value, sourceCaseId); var currentStatus = await currentCommand.ExecuteScalarAsync(ct) as string ?? throw new SupportException("support.case_not_found");
        var relationId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow;
        await using var relation = new NpgsqlCommand("insert into business_support.support_case_relation(tenant_id,id,source_case_id,target_case_id,relation_type,reason,created_by) values($1,$2,$3,$4,'MergedInto',$5,$6) on conflict(tenant_id,source_case_id,target_case_id,relation_type) do update set reason=excluded.reason returning id,created_at", connection, transaction);
        Add(relation, tenantId.Value, relationId, sourceCaseId, request.TargetCaseId, request.Reason, actorId); await using var reader = await relation.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var createdAt = reader.GetFieldValue<DateTimeOffset>(1); await reader.CloseAsync();
        await using var close = new NpgsqlCommand("update business_support.support_case set status='Merged',closed_at=$1,updated_at=$1 where tenant_id=$2 and id=$3 and status <> 'Merged'", connection, transaction); Add(close, now, tenantId.Value, sourceCaseId); await close.ExecuteNonQueryAsync(ct);
        if (!string.Equals(currentStatus, "Closed", StringComparison.Ordinal))
        {
            await using var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,$4,'Merged',$5,$6,$7)", connection, transaction); Add(history, tenantId.Value, Guid.CreateVersion7(), sourceCaseId, currentStatus, $"merged_into:{request.TargetCaseId:D}", actorId, now); await history.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return new(relationId, sourceCaseId, request.TargetCaseId, "MergedInto", request.Reason, createdAt);
    }

    public async Task<SupportCaseRelationView> SplitAsync(TenantId tenantId, Guid actorId, Guid sourceCaseId, SplitSupportCaseRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.split_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var source = new NpgsqlCommand("select legal_entity_id,customer_party_id,requester_contact_id,priority,severity from business_support.support_case where tenant_id=$1 and id=$2", connection, transaction); Add(source, tenantId.Value, sourceCaseId); await using var sourceReader = await source.ExecuteReaderAsync(ct); if (!await sourceReader.ReadAsync(ct)) throw new SupportException("support.case_not_found"); var legalEntity = sourceReader.GetGuid(0); var customer = sourceReader.IsDBNull(1) ? (Guid?)null : sourceReader.GetGuid(1); var requester = sourceReader.IsDBNull(2) ? (Guid?)null : sourceReader.GetGuid(2); var priority = sourceReader.GetString(3); var severity = sourceReader.GetString(4); await sourceReader.CloseAsync();
        var newCaseId = Guid.CreateVersion7(); var conversationId = Guid.CreateVersion7(); var messageId = Guid.CreateVersion7(); var relationId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow; var number = $"SUP-{newCaseId.ToString("N")[..12].ToUpperInvariant()}";
        await using var insertCase = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,requester_contact_id,subject,status,priority,severity,channel,creation_idempotency_key,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,'Open',$8,$9,$10,$11,$12,$13,$13)", connection, transaction); Add(insertCase, tenantId.Value, newCaseId, legalEntity, number, (object?)customer ?? DBNull.Value, (object?)requester ?? DBNull.Value, request.Subject.Trim(), priority, severity, request.Channel.ToString(), $"split:{sourceCaseId:D}:{newCaseId:D}", actorId, now); await insertCase.ExecuteNonQueryAsync(ct);
        await using var conversation = new NpgsqlCommand("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$6)", connection, transaction); Add(conversation, tenantId.Value, conversationId, newCaseId, request.Channel.ToString(), $"split:{newCaseId:D}", now); await conversation.ExecuteNonQueryAsync(ct);
        await using var message = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values($1,$2,$3,$4,'Internal','Agent',$5,$6,$7,$8)", connection, transaction); Add(message, tenantId.Value, messageId, conversationId, newCaseId, actorId, request.Description.Trim(), $"split:{newCaseId:D}", now); await message.ExecuteNonQueryAsync(ct);
        await using var relation = new NpgsqlCommand("insert into business_support.support_case_relation(tenant_id,id,source_case_id,target_case_id,relation_type,reason,created_by) values($1,$2,$3,$4,'SplitFrom',$5,$6) returning created_at", connection, transaction); Add(relation, tenantId.Value, relationId, newCaseId, sourceCaseId, request.Reason, actorId); var createdValue = await relation.ExecuteScalarAsync(ct); var createdAt = createdValue is DateTimeOffset dateTimeOffset ? dateTimeOffset : createdValue is DateTime dateTime ? new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)) : now;
        await transaction.CommitAsync(ct); return new(relationId, newCaseId, sourceCaseId, "SplitFrom", request.Reason, createdAt);
    }

    public async Task<IReadOnlyCollection<CaseReferenceView>> ListReferencesAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,source_module,source_type,source_id,reference_label,created_at from business_support.support_case_reference where tenant_id=$1 and case_id=$2 order by created_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<CaseReferenceView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<PhoneInteractionView>> ListPhoneInteractionsAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,direction,phone_number,started_at,duration_seconds,outcome,notes,created_at from business_support.support_phone_interaction where tenant_id=$1 and case_id=$2 order by started_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<PhoneInteractionView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetInt32(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetFieldValue<DateTimeOffset>(7)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<HandoffView>> ListHandoffsAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at,last_error from business_support.support_handoff where tenant_id=$1 and case_id=$2 order by created_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<HandoffView>();
        while (await reader.ReadAsync(ct)) result.Add(ReadHandoff(reader));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);

        for (var i = 0; i < result.Count; i++)
        {
            var item = result[i];
            if (item.LinkedObjectId is not { } ownerId) continue;
            var ownerStatus = item.TargetCapability switch
            {
                "service" when serviceHandoff is not null => await serviceHandoff.GetStatusFromSupportAsync(tenantId, ownerId, ct),
                "quality" when qualityHandoff is not null => await qualityHandoff.GetStatusFromSupportAsync(tenantId, ownerId, ct),
                "returns" when salesHandoff is not null => await salesHandoff.GetStatusFromSupportAsync(tenantId, ownerId, ct),
                "refunds" when paymentsHandoff is not null => await paymentsHandoff.GetStatusFromSupportAsync(tenantId, ownerId, ct),
                "crm" when crmHandoff is not null => await crmHandoff.GetStatusFromSupportAsync(tenantId, ownerId, ct),
                _ => null
            };
            if (ownerStatus is not null)
                result[i] = item with { OwnerReference = ownerStatus.OwnerReference, OwnerStatus = ownerStatus.OwnerStatus };
        }
        return result;
    }

    public async Task<IReadOnlyCollection<EscalationView>> ListEscalationsAsync(TenantId tenantId, Guid? caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        var sql = caseId is null
            ? "select id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at from business_support.support_escalation where tenant_id=$1 order by created_at desc,id desc limit 100"
            : "select id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at from business_support.support_escalation where tenant_id=$1 and case_id=$2 order by created_at desc,id desc limit 100";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        if (caseId is null) Add(command, tenantId.Value); else Add(command, tenantId.Value, caseId.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<EscalationView>();
        while (await reader.ReadAsync(ct)) result.Add(ReadEscalation(reader));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportCaseRelationView>> ListRelationsAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,source_case_id,target_case_id,relation_type,reason,created_at from business_support.support_case_relation where tenant_id=$1 and (source_case_id=$2 or target_case_id=$2) order by created_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportCaseRelationView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<CsatView?> GetCsatAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,score,comment,channel,submitted_at from business_support.support_case_csat where tenant_id=$1 and case_id=$2", connection, transaction);
        Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct);
        CsatView? result = await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4)) : null;
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportCategoryView>> ListCategoriesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,code,name_ar,name_en from business_support.support_category where tenant_id=$1 order by name_ar,id limit 100", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportCategoryView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<ReplyTemplateView>> ListReplyTemplatesAsync(TenantId tenantId, string? locale, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,code,locale,name,body,status,updated_at from business_support.support_reply_template where tenant_id=$1 and ($2='' or locale=$2) order by name,id limit 100", connection, transaction);
        Add(command, tenantId.Value, locale?.Trim() ?? ""); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<ReplyTemplateView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<KnownIssueView>> ListKnownIssuesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,code,title,description,status,workaround,knowledge_article_id,updated_at from business_support.support_known_issue where tenant_id=$1 order by updated_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<KnownIssueView>();
        while (await reader.ReadAsync(ct)) result.Add(ReadKnownIssue(reader));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<KnowledgeArticleAdminView>> ListKnowledgeArticlesAdminAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,slug,title,locale,status,category_id,updated_at from business_support.support_knowledge_article where tenant_id=$1 order by updated_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<KnowledgeArticleAdminView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<KnowledgeVersionView>> ListKnowledgeVersionsAsync(TenantId tenantId, Guid articleId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,article_id,version_number,title,body,locale,status,created_by,created_at,reviewed_by,reviewed_at,published_at from business_support.support_knowledge_article_version where tenant_id=$1 and article_id=$2 order by version_number desc,id desc limit 50", connection, transaction);
        Add(command, tenantId.Value, articleId); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<KnowledgeVersionView>();
        while (await reader.ReadAsync(ct)) result.Add(ReadKnowledgeVersion(reader));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportPresenceView?> GetPresenceAsync(TenantId tenantId, Guid agentId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select agent_id,presence,capacity_override,changed_at from business_support.support_agent_presence where tenant_id=$1 and agent_id=$2", connection, transaction);
        Add(command, tenantId.Value, agentId); await using var reader = await command.ExecuteReaderAsync(ct);
        SupportPresenceView? result = await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2), reader.GetFieldValue<DateTimeOffset>(3)) : null;
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<ExternalIdentityView>> ListExternalIdentitiesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,channel,normalized_address,display_name,verification_state,linked_contact_id,linked_party_id,created_at from business_support.support_external_identity where tenant_id=$1 order by created_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<ExternalIdentityView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetFieldValue<DateTimeOffset>(7)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<PortalAccessScopeView>> ListPortalAccessScopesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,external_identity_id,party_id,role,site_id,active,granted_at from business_support.support_portal_access_scope where tenant_id=$1 order by granted_at desc,id desc limit 100", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<PortalAccessScopeView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetBoolean(5), reader.GetFieldValue<DateTimeOffset>(6)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportSlaPolicyView>> ListSlaPoliciesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,name,priority,severity,channel,first_response_target_seconds,resolution_target_seconds,pause_policy,status from business_support.support_sla_policy_version where tenant_id=$1 order by effective_from desc,id desc limit 50", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportSlaPolicyView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.GetInt32(6), reader.GetString(7), reader.GetString(8)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportRoutingRuleView>> ListRoutingRulesAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,name,priority,target_queue_id,assignment_mode,status from business_support.support_routing_rule_version where tenant_id=$1 order by priority,effective_from desc limit 50", connection, transaction);
        Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<SupportRoutingRuleView>();
        while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.GetString(4), reader.GetString(5)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    private static string Normalize(string channel, string address) => channel.Equals("Email", StringComparison.OrdinalIgnoreCase) ? address.Trim().ToLowerInvariant() : new string(address.Where(char.IsLetterOrDigit).ToArray());
    private static T DeserializeContext<T>(string contextJson, Guid? customerPartyId, Guid legalEntityId, string title)
    {
        try
        {
            using var document = JsonDocument.Parse(contextJson);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject())
                if (!names.Add(property.Name)) throw new SupportException("support.handoff_context_ambiguous");
            var value = JsonSerializer.Deserialize<T>(contextJson, HandoffJsonOptions);
            if (value is null) throw new SupportException("support.handoff_context_required");
            var entity = (Guid?)typeof(T).GetProperty("LegalEntityId")?.GetValue(value);
            var customer = (Guid?)typeof(T).GetProperty("CustomerPartyId")?.GetValue(value);
            if (entity != legalEntityId || customerPartyId is not { } authoritativeCustomer || customer != authoritativeCustomer)
                throw new SupportException("support.handoff_context_scope_invalid");
            return value;
        }
        catch (JsonException)
        {
            throw new SupportException("support.handoff_context_required");
        }
    }
    private static async Task EnsureCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct) { await using var command = new NpgsqlCommand("select 1 from business_support.support_case where tenant_id=$1 and id=$2", connection, transaction); Add(command, tenantId.Value, caseId); if (await command.ExecuteScalarAsync(ct) is null) throw new SupportException("support.case_not_found"); }
    private async Task<HandoffView> CompleteHandoffAsync(TenantId tenantId, Guid handoffId, SupportHandoffOwnerResult owner, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var current = new NpgsqlCommand("select state,linked_object_type,linked_object_id from business_support.support_handoff where tenant_id=$1 and id=$2 for update", connection, transaction); Add(current, tenantId.Value, handoffId); await using var currentReader = await current.ExecuteReaderAsync(ct); if (!await currentReader.ReadAsync(ct)) throw new SupportException("support.handoff_not_found"); var state = currentReader.GetString(0); var existingType = currentReader.IsDBNull(1) ? null : currentReader.GetString(1); var existingId = currentReader.IsDBNull(2) ? (Guid?)null : currentReader.GetGuid(2); await currentReader.CloseAsync();
        if (state == "Completed") { if (!string.Equals(existingType, owner.OwnerObjectType, StringComparison.Ordinal) || existingId != owner.OwnerObjectId) throw new SupportException("support.handoff_owner_reference_conflict"); var completed = await ReadHandoffAsync(connection, transaction, tenantId, handoffId, ct); await transaction.CommitAsync(ct); return completed; }
        if (state is "Rejected" or "Cancelled") throw new SupportException("support.handoff_state_transition");
        if ((existingType is not null && !string.Equals(existingType, owner.OwnerObjectType, StringComparison.Ordinal)) || (existingId is not null && existingId != owner.OwnerObjectId)) throw new SupportException("support.handoff_owner_reference_conflict");
        await using var command = new NpgsqlCommand("update business_support.support_handoff set state='Completed',linked_object_type=$1,linked_object_id=$2,last_error=null,updated_at=now() where tenant_id=$3 and id=$4 and state in ('Requested','Accepted','InProgress') returning id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at", connection, transaction); Add(command, owner.OwnerObjectType, owner.OwnerObjectId, tenantId.Value, handoffId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.handoff_state_transition"); var result = ReadHandoff(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }
    private async Task FailHandoffAsync(TenantId tenantId, Guid handoffId, string error, CancellationToken ct)
    { await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await using var command = new NpgsqlCommand("update business_support.support_handoff set state='Requested',last_error=$1,updated_at=now() where tenant_id=$2 and id=$3 and state not in ('Completed','Cancelled','Rejected')", connection, transaction); Add(command, error, tenantId.Value, handoffId); await command.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct); }
    private static async Task<HandoffView> ReadHandoffAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid handoffId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at from business_support.support_handoff where tenant_id=$1 and id=$2", connection, transaction); Add(command, tenantId.Value, handoffId); await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = ReadHandoff(reader); await reader.CloseAsync(); return result; }
    private static HandoffView ReadHandoff(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6), reader.FieldCount > 7 && !reader.IsDBNull(7) ? reader.GetString(7) : null);
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
}

public interface ISupportHandoffCompletionInterceptor
{
    Task BeforeCompletionAsync(Guid handoffId, SupportHandoffOwnerResult owner, CancellationToken cancellationToken);
}
