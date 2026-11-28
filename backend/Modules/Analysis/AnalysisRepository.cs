using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class AnalysisRepository(NpgsqlDataSource dataSource)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Guid> EnsureDefinitionAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        const string sql = """
            insert into business_analysis.analysis_definition(tenant_id,id,code,version,display_name_ar,display_name_en,definition_json,created_at)
            values($1,$2,'collections-hygiene',1,'تحليل تحصيلات العملاء','Collections Hygiene', $3::jsonb, now())
            on conflict(tenant_id,code,version) do update set status='Active'
            returning id
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(Guid.CreateVersion7());
        command.Parameters.AddWithValue("{\"cutoff\":\"today\",\"thresholds\":{\"highBalance\":1000},\"version\":1}");
        var id = (Guid)(await command.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("analysis.definition_not_created"));
        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<(Guid RunId, bool Existing)> CreateRunAsync(TenantId tenantId, CreateAnalysisRunRequest request, string idempotencyKey, string requestHash, Guid definitionId, Guid actorId, Guid membershipId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        const string existingSql = "select id,request_hash from business_analysis.analysis_run where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3";
        await using (var existing = new NpgsqlCommand(existingSql, connection, transaction))
        {
            existing.Parameters.AddWithValue(tenantId.Value); existing.Parameters.AddWithValue(request.LegalEntityId); existing.Parameters.AddWithValue(idempotencyKey);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var runId = reader.GetGuid(0); var priorHash = reader.GetString(1); await reader.CloseAsync();
                if (!string.Equals(priorHash, requestHash, StringComparison.Ordinal)) throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key was already used for a different request.");
                await transaction.CommitAsync(ct); return (runId, true);
            }
            await reader.CloseAsync();
        }
        var runIdNew = Guid.CreateVersion7(); var jobId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow;
        var snapshot = JsonSerializer.Serialize(request, JsonOptions);
        await using (var insert = new NpgsqlCommand("insert into business_analysis.analysis_run(tenant_id,legal_entity_id,id,definition_id,requested_by,requested_by_membership,idempotency_key,request_hash,filter_snapshot,status,requested_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9::jsonb,'Queued',$10)", connection, transaction))
        {
            Add(insert, tenantId.Value, request.LegalEntityId, runIdNew, definitionId, actorId, membershipId, idempotencyKey, requestHash, snapshot, now);
            await insert.ExecuteNonQueryAsync(ct);
        }
        await using (var job = new NpgsqlCommand("insert into business_analysis.analysis_job(tenant_id,legal_entity_id,id,run_id,next_attempt_at,created_at,updated_at) values($1,$2,$3,$4,$5,$5,$5)", connection, transaction))
        {
            Add(job, tenantId.Value, request.LegalEntityId, jobId, runIdNew, now); await job.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return (runIdNew, false);
    }

    public async Task<AnalysisRunPage> ListRunsAsync(TenantId tenantId, Guid legalEntityId, int pageSize, string? cursor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        var after = ParseCursor(cursor);
        const string sql = "select id,definition_id,status,requested_at,completed_at,coalesce((select array_agg(value::text) from jsonb_array_elements_text(coalesce((select warnings from business_analysis.analysis_result r where r.tenant_id=x.tenant_id and r.run_id=x.id),'[]'::jsonb))),array[]::text[]) from business_analysis.analysis_run x where tenant_id=$1 and legal_entity_id=$2 and ($3::timestamptz is null or (requested_at,id)<($3,$4::uuid)) order by requested_at desc,id desc limit $5";
        await using var command = new NpgsqlCommand(sql, connection, transaction); Add(command, tenantId.Value, legalEntityId, after?.At is null ? DBNull.Value : after.Value.At, after?.Id is null ? DBNull.Value : after.Value.Id, pageSize + 1);
        var items = new List<AnalysisRunDto>(); await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) items.Add(new(reader.GetGuid(0), "collections-hygiene", reader.GetString(2), legalEntityId, reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4), reader.IsDBNull(5) ? [] : reader.GetFieldValue<string[]>(5)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        var more = items.Count > pageSize; if (more) items.RemoveAt(items.Count - 1); var next = more && items.Count > 0 ? $"{items[^1].RequestedAt:O}|{items[^1].Id:D}" : null; return new(items, next);
    }

    public async Task<AnalysisRunDto?> GetRunAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select legal_entity_id,status,requested_at,completed_at,coalesce((select array_agg(value::text) from jsonb_array_elements_text(coalesce((select warnings from business_analysis.analysis_result r where r.tenant_id=x.tenant_id and r.run_id=x.id),'[]'::jsonb))),array[]::text[]) from business_analysis.analysis_run x where tenant_id=$1 and id=$2", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId);
        await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null; var result = new AnalysisRunDto(runId, "collections-hygiene", reader.GetString(1), reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? [] : reader.GetFieldValue<string[]>(4)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<(Guid LegalEntityId, Guid RequestedBy)?> GetRunSecurityAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select legal_entity_id,requested_by from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var security = (reader.GetGuid(0), reader.GetGuid(1));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        return security;
    }

    public async Task<AnalysisJobClaim?> ClaimNextJobAsync(string workerId, TimeSpan lease, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("select tenant_id,legal_entity_id,job_id,run_id,lease_id from business_analysis.claim_next_job($1,$2)", connection); command.Parameters.AddWithValue(workerId); command.Parameters.AddWithValue(lease);
        await using var reader = await command.ExecuteReaderAsync(ct); return await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetGuid(4)) : null;
    }

    public async Task<CreateAnalysisRunRequest?> LoadRequestAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select filter_snapshot from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId);
        var value = await command.ExecuteScalarAsync(ct);
        await transaction.CommitAsync(ct);
        return value switch
        {
            string json => JsonSerializer.Deserialize<CreateAnalysisRunRequest>(json, JsonOptions),
            JsonDocument document => document.Deserialize<CreateAnalysisRunRequest>(JsonOptions),
            _ => null
        };
    }

    public async Task<bool> CancelAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("update business_analysis.analysis_job set cancel_requested=true,updated_at=now() where tenant_id=$1 and run_id=$2 and status in ('Queued','Running')", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); var changed = await command.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct); return changed > 0;
    }

    public async Task<bool> IsCancelRequestedAsync(AnalysisJobClaim claim, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("select cancel_requested from business_analysis.analysis_job where tenant_id=$1 and id=$2 and lease_id=$3", connection);
        Add(command, claim.TenantId, claim.JobId, claim.LeaseId);
        return (bool?)await command.ExecuteScalarAsync(ct) ?? false;
    }

    public async Task MarkCancelledAsync(AnalysisJobClaim claim, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, new TenantId(claim.TenantId), ct);
        await using (var job = new NpgsqlCommand("update business_analysis.analysis_job set status='Cancelled',lease_id=null,lease_until=null,updated_at=now() where tenant_id=$1 and id=$2 and lease_id=$3", connection, transaction))
        { Add(job, claim.TenantId, claim.JobId, claim.LeaseId); await job.ExecuteNonQueryAsync(ct); }
        await using (var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Cancelled',cancelled_at=now(),completed_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and status in ('Queued','Running')", connection, transaction))
        { Add(run, claim.TenantId, claim.RunId); await run.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
    }

    public async Task SaveWorkAsync(TenantId tenantId, AnalysisJobClaim claim, AnalysisWorkResult work, string sourceWatermark, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        var resultId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow; var resultJson = JsonSerializer.Serialize(work.Result, JsonOptions); var warningsJson = JsonSerializer.Serialize(work.Result.Warnings, JsonOptions);
        await using (var result = new NpgsqlCommand("insert into business_analysis.analysis_result(tenant_id,legal_entity_id,id,run_id,definition_code,definition_version,result_json,source_watermark,filter_snapshot,warnings,published_at) select $1,$2,$3,$4,'collections-hygiene',$5,$6::jsonb,$7,r.filter_snapshot,$8::jsonb,$9 from business_analysis.analysis_run r where r.tenant_id=$1 and r.id=$4", connection, transaction))
        { Add(result, tenantId.Value, claim.LegalEntityId, resultId, claim.RunId, work.Result.DefinitionVersion, resultJson, sourceWatermark, warningsJson, now); await result.ExecuteNonQueryAsync(ct); }
        foreach (var evidence in work.Evidence)
        {
            await using var e = new NpgsqlCommand("insert into business_analysis.analysis_evidence(tenant_id,id,result_id,evidence_type,source_reference,evidence_json,created_at) values($1,$2,$3,$4,$5,$6::jsonb,$7)", connection, transaction); Add(e, tenantId.Value, Guid.CreateVersion7(), resultId, evidence.EvidenceType, evidence.SourceReference, JsonSerializer.Serialize(evidence, JsonOptions), now); await e.ExecuteNonQueryAsync(ct);
        }
        foreach (var recommendation in work.Recommendations)
        {
            await using var r = new NpgsqlCommand("insert into business_analysis.analysis_recommendation(tenant_id,id,result_id,rule_code,status,priority,explanation_json,created_at) values($1,$2,$3,$4,'Open',$5,$6::jsonb,$7)", connection, transaction); Add(r, tenantId.Value, recommendation.Id, resultId, recommendation.RuleCode, recommendation.Priority, JsonSerializer.Serialize(new { recommendation.Explanation, recommendation.PartyLabel }, JsonOptions), now); await r.ExecuteNonQueryAsync(ct);
        }
        await using (var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Completed',completed_at=$3,result_id=$4,source_watermark=$5,row_version=row_version+1 where tenant_id=$1 and id=$2", connection, transaction)) { Add(run, tenantId.Value, claim.RunId, now, resultId, sourceWatermark); await run.ExecuteNonQueryAsync(ct); }
        await using (var job = new NpgsqlCommand("update business_analysis.analysis_job set status='Completed',lease_id=null,lease_until=null,updated_at=$3 where tenant_id=$1 and id=$2 and lease_id=$4", connection, transaction)) { Add(job, tenantId.Value, claim.JobId, now, claim.LeaseId); await job.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
    }

    public async Task MarkFailedAsync(TenantId tenantId, AnalysisJobClaim claim, string code, string detail, bool retryable, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        var status = retryable ? "Queued" : "Failed"; await using var job = new NpgsqlCommand("update business_analysis.analysis_job set status=$5,last_error=$3,retry_count=retry_count+1,next_attempt_at=now()+case when $5='Queued' then interval '10 seconds' else interval '100 years' end,lease_id=null,lease_until=null,updated_at=now() where tenant_id=$1 and id=$2 and lease_id=$4", connection, transaction); Add(job, tenantId.Value, claim.JobId, detail, claim.LeaseId, status); await job.ExecuteNonQueryAsync(ct);
        if (!retryable) { await using var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Failed',failure_code=$3,failure_detail=$4,completed_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2", connection, transaction); Add(run, tenantId.Value, claim.RunId, code, detail); await run.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
    }

    public async Task<AnalysisResultDto?> GetResultAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select definition_version,result_json,source_watermark,published_at from business_analysis.analysis_result where tenant_id=$1 and run_id=$2", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null; var result = JsonSerializer.Deserialize<AnalysisResultDto>(reader.GetString(1), JsonOptions); if (result is null) return null; await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyList<AnalysisRecommendationDto>> ListRecommendationsAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); const string sql = "select r.id,r.rule_code,r.status,r.priority,r.explanation_json,r.row_version from business_analysis.analysis_recommendation r join business_analysis.analysis_result x on x.tenant_id=r.tenant_id and x.id=r.result_id where r.tenant_id=$1 and x.run_id=$2 order by r.created_at,r.id"; await using var command = new NpgsqlCommand(sql, connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); var list = new List<AnalysisRecommendationDto>(); await using var reader = await command.ExecuteReaderAsync(ct); while (await reader.ReadAsync(ct)) { using var json = JsonDocument.Parse(reader.GetString(4)); var root = json.RootElement; list.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), root.TryGetProperty("partyLabel", out var party) ? party.GetString() : null, root.GetProperty("explanation").GetString() ?? "", reader.GetInt64(5))); } await reader.CloseAsync(); await transaction.CommitAsync(ct); return list;
    }

    public async Task<AnalysisEvidencePage> ListEvidenceAsync(TenantId tenantId, Guid runId, int pageSize, string? cursor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 250);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var after = ParseCursor(cursor);
        const string sql = "select e.id,e.created_at,e.evidence_json from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.tenant_id=e.tenant_id and r.id=e.result_id where e.tenant_id=$1 and r.run_id=$2 and ($3::timestamptz is null or (e.created_at,e.id)>($3,$4::uuid)) order by e.created_at,e.id limit $5";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, runId, after?.At is null ? DBNull.Value : after.Value.At, after?.Id is null ? DBNull.Value : after.Value.Id, pageSize + 1);
        var rows = new List<(Guid Id, DateTimeOffset At, AnalysisEvidenceDto Evidence)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var evidence = JsonSerializer.Deserialize<AnalysisEvidenceDto>(reader.GetString(2), JsonOptions);
            if (evidence is not null) rows.Add((reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), evidence));
        }
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        var more = rows.Count > pageSize; if (more) rows.RemoveAt(rows.Count - 1);
        var next = more && rows.Count > 0 ? $"{rows[^1].At:O}|{rows[^1].Id:D}" : null;
        return new(rows.Select(row => row.Evidence).ToArray(), next);
    }

    public async Task ReviewAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid recommendationId, ReviewRecommendationRequest request, CancellationToken ct)
    {
        if (request.Decision is not ("Accepted" or "Rejected" or "Deferred")) throw new AnalysisException("analysis.review_decision_invalid", "The review decision is invalid.");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var update = new NpgsqlCommand("update business_analysis.analysis_recommendation set status=$3,row_version=row_version+1 where tenant_id=$1 and id=$2 and row_version=$4", connection, transaction); Add(update, tenantId.Value, recommendationId, request.Decision, request.ExpectedVersion); if (await update.ExecuteNonQueryAsync(ct) != 1) throw new AnalysisException("analysis.review_concurrency_conflict", "The recommendation changed before this review was saved.");
        await using var insert = new NpgsqlCommand("insert into business_analysis.analysis_recommendation_review(tenant_id,id,recommendation_id,reviewer_id,reviewer_membership,decision,note,previous_version,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,now())", connection, transaction); Add(insert, tenantId.Value, Guid.CreateVersion7(), recommendationId, actorId, membershipId, request.Decision, request.Note, request.ExpectedVersion); await insert.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
    private static (DateTimeOffset At, Guid Id)? ParseCursor(string? cursor) { if (string.IsNullOrWhiteSpace(cursor)) return null; var p = cursor.Split('|', 2); return p.Length == 2 && DateTimeOffset.TryParse(p[0], out var at) && Guid.TryParse(p[1], out var id) ? (at, id) : throw new AnalysisException("analysis.cursor_invalid", "The history cursor is invalid."); }
    public static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions)))).ToLowerInvariant();
}
