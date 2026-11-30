using Modules.Support.DTOs;
using Modules.Support.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;
using System.Text.Json;

namespace Modules.Support.Repositories;

public sealed class SupportOperationalRepository(NpgsqlDataSource dataSource)
{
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
        await using var command = new NpgsqlCommand("insert into business_support.support_handoff(tenant_id,id,case_id,target_capability,request_type,context,idempotency_key,requested_by) values($1,$2,$3,$4,$5,$6::jsonb,$7,$8) on conflict(tenant_id,idempotency_key) do update set updated_at=business_support.support_handoff.updated_at returning id,target_capability,request_type,state,linked_object_type,linked_object_id,created_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.TargetCapability.ToLowerInvariant(), request.RequestType.Trim(), request.ContextJson ?? "{}", request.IdempotencyKey, actorId);
        await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new HandoffView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<EscalationView> CreateEscalationAsync(TenantId tenantId, Guid actorId, Guid caseId, CreateSupportEscalationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EscalationType) || string.IsNullOrWhiteSpace(request.Reason) || string.IsNullOrWhiteSpace(request.Trigger)) throw new SupportException("support.escalation_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseAsync(connection, transaction, tenantId, caseId, ct);
        await using var existing = new NpgsqlCommand("select id,case_id,escalation_type,reason,trigger,owner_agent_id,status,created_by,created_at,resolved_at from business_support.support_escalation where tenant_id=$1 and case_id=$2 and escalation_type=$3 and trigger=$4 and status in ('Open','Acknowledged') order by created_at desc limit 1", connection, transaction); Add(existing, tenantId.Value, caseId, request.EscalationType.Trim(), request.Trigger.Trim()); await using var existingReader = await existing.ExecuteReaderAsync(ct); if (await existingReader.ReadAsync(ct)) { var duplicate = ReadEscalation(existingReader); await existingReader.CloseAsync(); await transaction.CommitAsync(ct); return duplicate; } await existingReader.CloseAsync();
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
        await using var command = new NpgsqlCommand("insert into business_support.support_case_csat(tenant_id,id,case_id,score,comment,channel) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,case_id) do update set score=excluded.score,comment=excluded.comment,channel=excluded.channel,submitted_at=now() returning id,score,comment,channel,submitted_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.Score, (object?)request.Comment ?? DBNull.Value, request.Channel.Trim());
        await using var reader = await command.ExecuteReaderAsync(ct); await reader.ReadAsync(ct); var result = new CsatView(reader.GetGuid(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<KnowledgeArticleView>> SearchKnowledgeAsync(TenantId tenantId, string query, string? locale, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,slug,title,locale,category_id,ts_rank(to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')),plainto_tsquery('simple',$2)) from business_support.support_knowledge_article where tenant_id=$1 and status='Published' and ($3='' or locale=$3) and ($2='' or to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')) @@ plainto_tsquery('simple',$2)) order by 6 desc,id limit 50", connection, transaction);
        Add(command, tenantId.Value, query.Trim(), locale?.Trim() ?? ""); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<KnowledgeArticleView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetDouble(5))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<SupportCaseSlaView> EnsureSlaAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var existing = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(existing, tenantId.Value, caseId); await using var existingReader = await existing.ExecuteReaderAsync(ct); if (await existingReader.ReadAsync(ct)) { var result = ReadSla(existingReader); await existingReader.CloseAsync(); await transaction.CommitAsync(ct); return result; } await existingReader.CloseAsync();
        await using var policy = new NpgsqlCommand("select p.id,p.first_response_target_seconds,p.resolution_target_seconds,p.business_calendar_id,c.time_zone,c.working_days,c.daily_start,c.daily_end,c.holidays from business_support.support_case x join business_support.support_sla_policy_version p on p.tenant_id=x.tenant_id and p.status='Active' and p.effective_from <= now() and (p.effective_to is null or p.effective_to > now()) and (p.priority is null or p.priority=x.priority) and (p.severity is null or p.severity=x.severity) and (p.channel is null or p.channel=x.channel) left join business_support.support_business_calendar c on c.tenant_id=p.tenant_id and c.id=p.business_calendar_id where x.tenant_id=$1 and x.id=$2 order by (p.priority is not null)::int+(p.severity is not null)::int+(p.channel is not null)::int desc,p.effective_from desc limit 1", connection, transaction); Add(policy, tenantId.Value, caseId); await using var policyReader = await policy.ExecuteReaderAsync(ct); if (!await policyReader.ReadAsync(ct)) throw new SupportException("support.sla_policy_not_found"); var policyId = policyReader.GetGuid(0); var firstTarget = policyReader.IsDBNull(1) ? (TimeSpan?)null : TimeSpan.FromSeconds(policyReader.GetInt32(1)); var resolutionTarget = TimeSpan.FromSeconds(policyReader.GetInt32(2)); var calendar = ReadCalendar(policyReader); await policyReader.CloseAsync();
        var now = DateTimeOffset.UtcNow; DateTimeOffset? firstDue = firstTarget is null ? null : SupportSlaRules.AddBusinessTime(now, firstTarget.Value, calendar); var resolutionDue = SupportSlaRules.AddBusinessTime(now, resolutionTarget, calendar); var slaId = Guid.CreateVersion7();
        await using var insert = new NpgsqlCommand("insert into business_support.support_case_sla(tenant_id,id,case_id,policy_version_id,first_response_due_at,resolution_due_at) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,case_id) do nothing", connection, transaction); Add(insert, tenantId.Value, slaId, caseId, policyId, (object?)firstDue ?? DBNull.Value, resolutionDue); await insert.ExecuteNonQueryAsync(ct);
        await using var resultCommand = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(resultCommand, tenantId.Value, caseId); await using var resultReader = await resultCommand.ExecuteReaderAsync(ct); await resultReader.ReadAsync(ct); var resultValue = ReadSla(resultReader); await resultReader.CloseAsync(); await transaction.CommitAsync(ct); return resultValue;
    }

    public async Task<SupportCaseSlaView?> GetSlaAsync(TenantId tenantId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,case_id,policy_version_id,first_response_due_at,next_response_due_at,resolution_due_at,first_response_at,resolution_at,first_response_breached,resolution_breached,paused_seconds from business_support.support_case_sla where tenant_id=$1 and case_id=$2", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); return null; } var result = ReadSla(reader); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyCollection<SupportSlaRiskView>> ListSlaAtRiskAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select case_id,id,first_response_due_at,resolution_due_at,first_response_breached,resolution_breached from business_support.support_case_sla where tenant_id=$1 and ((first_response_at is null and first_response_due_at <= now()+interval '1 hour') or (resolution_at is null and resolution_due_at <= now()+interval '1 hour')) order by resolution_due_at,case_id limit 100", connection, transaction); Add(command, tenantId.Value); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<SupportSlaRiskView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetBoolean(4), reader.GetBoolean(5))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    private static SupportCaseSlaView ReadSla(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4), reader.GetFieldValue<DateTimeOffset>(5), reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7), reader.GetBoolean(8), reader.GetBoolean(9), reader.GetInt64(10));
    private static EscalationView ReadEscalation(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetString(6), reader.GetGuid(7), reader.GetFieldValue<DateTimeOffset>(8), reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9));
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
        await using var close = new NpgsqlCommand("update business_support.support_case set status='Closed',closed_at=$1,updated_at=$1 where tenant_id=$2 and id=$3 and status <> 'Closed'", connection, transaction); Add(close, now, tenantId.Value, sourceCaseId); await close.ExecuteNonQueryAsync(ct);
        if (!string.Equals(currentStatus, "Closed", StringComparison.Ordinal))
        {
            await using var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,$4,'Closed',$5,$6,$7)", connection, transaction); Add(history, tenantId.Value, Guid.CreateVersion7(), sourceCaseId, currentStatus, $"merged_into:{request.TargetCaseId:D}", actorId, now); await history.ExecuteNonQueryAsync(ct);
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

    private static string Normalize(string channel, string address) => channel.Equals("Email", StringComparison.OrdinalIgnoreCase) ? address.Trim().ToLowerInvariant() : new string(address.Where(char.IsLetterOrDigit).ToArray());
    private static async Task EnsureCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct) { await using var command = new NpgsqlCommand("select 1 from business_support.support_case where tenant_id=$1 and id=$2", connection, transaction); Add(command, tenantId.Value, caseId); if (await command.ExecuteScalarAsync(ct) is null) throw new SupportException("support.case_not_found"); }
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
}
