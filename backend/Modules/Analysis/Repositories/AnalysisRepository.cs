using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net.Sockets;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class AnalysisRepository(NpgsqlDataSource dataSource)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<Guid> EnsureDefinitionAsync(TenantId tenantId, CancellationToken ct)
        => EnsureDefinitionAsync(tenantId, "collections-hygiene", ct);

    public async Task<Guid> EnsureDefinitionAsync(TenantId tenantId, string code, CancellationToken ct)
    {
        if (code is not ("collections-hygiene" or "sales-intelligence" or "inventory-intelligence")) throw new AnalysisException("analysis.definition_not_found", "The analysis definition is not available.");
        var version = code == CommercialSalesAnalyzer.Code ? CommercialSalesAnalyzer.DefinitionVersion : code == InventoryIntelligenceAnalyzer.Code ? InventoryIntelligenceAnalyzer.DefinitionVersion : 3;
        var displayAr = code == "collections-hygiene" ? "تحليل تحصيلات العملاء" : code == "sales-intelligence" ? "ذكاء المبيعات متعدد القنوات" : "تحليل المخزون";
        var displayEn = code == "collections-hygiene" ? "Collections Hygiene" : code == "sales-intelligence" ? "Multi-channel Sales Intelligence" : "Inventory Intelligence";
        var definition = code == "collections-hygiene"
            ? "{\"asOf\":\"current-source-state\",\"sourceConsistency\":\"owner-repeatable-read-snapshot\",\"version\":3}"
            : code == "sales-intelligence"
                ? "{\"periodBasis\":\"equal-length-inclusive-date-ranges\",\"amountBasis\":\"tax-exclusive-net\",\"dateBasis\":\"request-selected-posting-or-document-date\",\"sources\":[\"invoicing.finalized-receivable\",\"pos.completed-sales\"],\"evidence\":\"period-qualified-mandatory-reservation-with-hard-500-admission\",\"recommendations\":\"policy-disabled-by-default\",\"version\":3}"
                : "{\"snapshotBasis\":\"current-inventory-snapshot\",\"movementPeriod\":\"inclusive-operational-dates\",\"sourceConsistency\":\"inventory-owner-repeatable-read\",\"version\":1}";
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        const string sql = """
            insert into business_analysis.analysis_definition(tenant_id,id,code,version,display_name_ar,display_name_en,definition_json,created_at)
            values($1,$2,$3,$4,$5,$6,$7::jsonb,now())
            on conflict(tenant_id,code,version) do update set status='Active',definition_json=excluded.definition_json
            returning id
            """;
        await using (var deactivate = new NpgsqlCommand("update business_analysis.analysis_definition set status='Inactive' where tenant_id=$1 and code=$2 and version<>$3", connection, transaction))
        {
            deactivate.Parameters.AddWithValue(tenantId.Value); deactivate.Parameters.AddWithValue(code); deactivate.Parameters.AddWithValue(version);
            await deactivate.ExecuteNonQueryAsync(ct);
        }
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(code); command.Parameters.AddWithValue(version); command.Parameters.AddWithValue(displayAr); command.Parameters.AddWithValue(displayEn); command.Parameters.AddWithValue(definition);
        var id = (Guid)(await command.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("analysis.definition_not_created"));
        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<(Guid RunId, bool Existing, string Status)> CreateRunAsync(TenantId tenantId, CreateAnalysisRunRequest request, string idempotencyKey, string requestHash, Guid definitionId, Guid actorId, Guid membershipId, CancellationToken ct, int maxPendingRuns = 1000)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        maxPendingRuns = Math.Clamp(maxPendingRuns, 1, 10_000);
        await using (var admission = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended('todir.analysis.admission.' || $1::text, 0))", connection, transaction))
        {
            admission.Parameters.AddWithValue(tenantId.Value);
            await admission.ExecuteNonQueryAsync(ct);
        }
        var runIdNew = Guid.CreateVersion7(); var jobId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow;
        var snapshot = JsonSerializer.Serialize(request, JsonOptions);
        await using (var existing = new NpgsqlCommand("select id,request_hash,status,requested_by,requested_by_membership from business_analysis.analysis_run where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", connection, transaction))
        {
            Add(existing, tenantId.Value, request.LegalEntityId, idempotencyKey);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var existingRunId = reader.GetGuid(0); var priorHash = reader.GetString(1); var status = reader.GetString(2); var existingActor = reader.GetGuid(3); var existingMembership = reader.GetGuid(4);
                await reader.CloseAsync();
                if (existingActor != actorId || existingMembership != membershipId) throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key is already in use.");
                if (!string.Equals(priorHash, requestHash, StringComparison.Ordinal)) throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key was already used for a different request.");
                await transaction.CommitAsync(ct); return (existingRunId, true, status);
            }
        }
        if (request.Code == InventoryIntelligenceAnalyzer.Code)
        {
            await using (var intent = new NpgsqlCommand("select run_id,request_hash,requested_by,requested_by_membership from business_analysis.analysis_inventory_run_intent where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", connection, transaction))
            {
                Add(intent, tenantId.Value, request.LegalEntityId, idempotencyKey);
                await using var reader = await intent.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct))
                {
                    var runId = reader.GetGuid(0); var priorHash = reader.GetString(1); var priorActor = reader.GetGuid(2); var priorMembership = reader.GetGuid(3);
                    await reader.CloseAsync();
                    if (priorActor != actorId || priorMembership != membershipId || !string.Equals(priorHash, requestHash, StringComparison.Ordinal))
                        throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key is already in use.");
                    var status = await ReadRunStatusAsync(connection, transaction, tenantId, runId, ct);
                    await transaction.CommitAsync(ct);
                    return (runId, true, status);
                }
            }

            await using (var equivalent = new NpgsqlCommand("select r.id,r.status from business_analysis.analysis_run r join business_analysis.analysis_definition d on d.tenant_id=r.tenant_id and d.id=r.definition_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.request_hash=$3 and r.requested_by=$4 and r.requested_by_membership=$5 and d.code='inventory-intelligence' and r.status in ('Queued','Running') order by r.requested_at,r.id limit 1", connection, transaction))
            {
                Add(equivalent, tenantId.Value, request.LegalEntityId, requestHash, actorId, membershipId);
                await using var reader = await equivalent.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct))
                {
                    var runId = reader.GetGuid(0); var status = reader.GetString(1);
                    await reader.CloseAsync();
                    await using var alias = new NpgsqlCommand("insert into business_analysis.analysis_inventory_run_intent(tenant_id,legal_entity_id,idempotency_key,run_id,request_hash,requested_by,requested_by_membership,created_at) values($1,$2,$3,$4,$5,$6,$7,now())", connection, transaction);
                    Add(alias, tenantId.Value, request.LegalEntityId, idempotencyKey, runId, requestHash, actorId, membershipId);
                    await alias.ExecuteNonQueryAsync(ct);
                    await transaction.CommitAsync(ct);
                    return (runId, true, status);
                }
            }
        }
        await using (var pending = new NpgsqlCommand("select count(*) from business_analysis.analysis_run where tenant_id=$1 and status in ('Queued','Running')", connection, transaction))
        {
            pending.Parameters.AddWithValue(tenantId.Value);
            var count = Convert.ToInt32(await pending.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
            if (count >= maxPendingRuns) throw new AnalysisException("analysis.admission_capacity", "Analysis processing is temporarily at capacity. Try again later.");
        }
        Guid? insertedRunId = null;
        await using (var insert = new NpgsqlCommand("insert into business_analysis.analysis_run(tenant_id,legal_entity_id,id,definition_id,requested_by,requested_by_membership,idempotency_key,request_hash,filter_snapshot,status,requested_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9::jsonb,'Queued',$10) on conflict (tenant_id,legal_entity_id,idempotency_key) do nothing returning id", connection, transaction))
        {
            Add(insert, tenantId.Value, request.LegalEntityId, runIdNew, definitionId, actorId, membershipId, idempotencyKey, requestHash, snapshot, now);
            insertedRunId = (Guid?)await insert.ExecuteScalarAsync(ct);
        }
        if (insertedRunId is null)
        {
            await using var existing = new NpgsqlCommand("select id,request_hash,status,requested_by,requested_by_membership from business_analysis.analysis_run where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", connection, transaction);
            Add(existing, tenantId.Value, request.LegalEntityId, idempotencyKey);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new AnalysisException("analysis.idempotency_race", "The idempotency request could not be resolved.");
            var existingRunId = reader.GetGuid(0); var priorHash = reader.GetString(1); var status = reader.GetString(2); var existingActor = reader.GetGuid(3); var existingMembership = reader.GetGuid(4); await reader.CloseAsync();
            if (existingActor != actorId || existingMembership != membershipId) throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key is already in use.");
            if (!string.Equals(priorHash, requestHash, StringComparison.Ordinal)) throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key was already used for a different request.");
            await transaction.CommitAsync(ct); return (existingRunId, true, status);
        }
        if (request.Code == InventoryIntelligenceAnalyzer.Code)
        {
            await using var intent = new NpgsqlCommand("insert into business_analysis.analysis_inventory_run_intent(tenant_id,legal_entity_id,idempotency_key,run_id,request_hash,requested_by,requested_by_membership,created_at) values($1,$2,$3,$4,$5,$6,$7,$8)", connection, transaction);
            Add(intent, tenantId.Value, request.LegalEntityId, idempotencyKey, runIdNew, requestHash, actorId, membershipId, now);
            await intent.ExecuteNonQueryAsync(ct);
        }
        await using (var job = new NpgsqlCommand("insert into business_analysis.analysis_job(tenant_id,legal_entity_id,id,run_id,next_attempt_at,created_at,updated_at) values($1,$2,$3,$4,$5,$5,$5)", connection, transaction))
        {
            Add(job, tenantId.Value, request.LegalEntityId, jobId, runIdNew, now); await job.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return (runIdNew, false, "Queued");
    }

    public async Task<(Guid RunId, string Status)?> FindExistingRunAsync(TenantId tenantId, CreateAnalysisRunRequest request, string idempotencyKey, string requestHash, Guid actorId, Guid membershipId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        if (request.Code == InventoryIntelligenceAnalyzer.Code)
        {
            await using var intent = new NpgsqlCommand("select i.run_id,i.request_hash,i.requested_by,i.requested_by_membership,r.status from business_analysis.analysis_inventory_run_intent i join business_analysis.analysis_run r on r.tenant_id=i.tenant_id and r.legal_entity_id=i.legal_entity_id and r.id=i.run_id where i.tenant_id=$1 and i.legal_entity_id=$2 and i.idempotency_key=$3", connection, transaction);
            Add(intent, tenantId.Value, request.LegalEntityId, idempotencyKey);
            await using var intentReader = await intent.ExecuteReaderAsync(ct);
            if (await intentReader.ReadAsync(ct))
            {
                var intentRunId = intentReader.GetGuid(0); var intentHash = intentReader.GetString(1); var intentActor = intentReader.GetGuid(2); var intentMembership = intentReader.GetGuid(3); var intentStatus = intentReader.GetString(4);
                await intentReader.CloseAsync();
                if (intentActor != actorId || intentMembership != membershipId || !string.Equals(intentHash, requestHash, StringComparison.Ordinal))
                    throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key is already in use.");
                await transaction.CommitAsync(ct);
                return (intentRunId, intentStatus);
            }
        }
        await using var command = new NpgsqlCommand("select id,request_hash,status,requested_by,requested_by_membership from business_analysis.analysis_run where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", connection, transaction);
        Add(command, tenantId.Value, request.LegalEntityId, idempotencyKey);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            await reader.CloseAsync();
            await transaction.CommitAsync(ct);
            return null;
        }

        var runId = reader.GetGuid(0);
        var priorHash = reader.GetString(1);
        var status = reader.GetString(2);
        var existingActor = reader.GetGuid(3);
        var existingMembership = reader.GetGuid(4);
        await reader.CloseAsync();
        if (existingActor != actorId || existingMembership != membershipId || !string.Equals(priorHash, requestHash, StringComparison.Ordinal))
            throw new AnalysisException("analysis.idempotency_conflict", "The idempotency key is already in use.");

        await transaction.CommitAsync(ct);
        return (runId, status);
    }

    public Task<AnalysisRunPage> ListRunsAsync(TenantId tenantId, Guid legalEntityId, int pageSize, string? cursor, CancellationToken ct)
        => ListRunsAsync(tenantId, legalEntityId, pageSize, cursor, null, ct);

    public async Task<AnalysisRunPage> ListRunsAsync(TenantId tenantId, Guid legalEntityId, int pageSize, string? cursor, string? code, CancellationToken ct)
        => await ListRunsAsync(tenantId, legalEntityId, pageSize, cursor, code, null, ct);

    public async Task<AnalysisRunPage> ListRunsAsync(TenantId tenantId, Guid legalEntityId, int pageSize, string? cursor, string? code, Guid? branchId, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        var after = ParseCursor(cursor);
        if (after is { } runCursor)
        {
            await using var cursorScope = new NpgsqlCommand("select exists(select 1 from business_analysis.analysis_run r join business_analysis.analysis_definition d on d.tenant_id=r.tenant_id and d.id=r.definition_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.id=$3 and r.requested_at=$4 and (($5::text is not null and d.code=$5) or ($5::text is null and d.code not in ('sales-intelligence','inventory-intelligence'))) and ($6::uuid is null or nullif(coalesce(r.filter_snapshot->>'BranchId',r.filter_snapshot->>'branchId'),'')::uuid=$6))", connection, transaction);
            Add(cursorScope, tenantId.Value, legalEntityId, runCursor.Id, runCursor.At, code is null ? DBNull.Value : code, branchId is { } cursorBranch ? cursorBranch : DBNull.Value);
            if (!((bool?)await cursorScope.ExecuteScalarAsync(ct) ?? false)) throw new AnalysisException("analysis.cursor_invalid", "The history cursor is invalid.");
        }
        const string sql = "select x.id,x.definition_id,x.status,x.requested_at,x.completed_at,x.failure_code,d.code,coalesce((select array_agg(value::text) from jsonb_array_elements_text(coalesce((select warnings from business_analysis.analysis_result r where r.tenant_id=x.tenant_id and r.run_id=x.id),'[]'::jsonb))),array[]::text[]),nullif(coalesce(x.filter_snapshot->>'BranchId',x.filter_snapshot->>'branchId'),''),nullif(coalesce(x.filter_snapshot->>'FromDate',x.filter_snapshot->>'fromDate'),''),nullif(coalesce(x.filter_snapshot->>'ToDate',x.filter_snapshot->>'toDate'),''),nullif(coalesce(x.filter_snapshot->>'DueBefore',x.filter_snapshot->>'dueBefore'),''),nullif(coalesce(x.filter_snapshot->>'DateBasis',x.filter_snapshot->>'dateBasis'),''),nullif(coalesce(x.filter_snapshot->>'WarehouseId',x.filter_snapshot->>'warehouseId'),''),nullif(coalesce(x.filter_snapshot->>'AsOfDate',x.filter_snapshot->>'asOfDate'),''),nullif(coalesce(x.filter_snapshot->>'ExpiryHorizonDays',x.filter_snapshot->>'expiryHorizonDays'),'')::integer,coalesce(nullif(coalesce(x.filter_snapshot->>'IncludeFinancialValues',x.filter_snapshot->>'includeFinancialValues'),'')::boolean,false) from business_analysis.analysis_run x join business_analysis.analysis_definition d on d.tenant_id=x.tenant_id and d.id=x.definition_id where x.tenant_id=$1 and x.legal_entity_id=$2 and (($3::text is not null and d.code=$3) or ($3::text is null and d.code not in ('sales-intelligence','inventory-intelligence'))) and ($4::timestamptz is null or (x.requested_at,x.id)<($4,$5::uuid)) and ($7::uuid is null or nullif(coalesce(x.filter_snapshot->>'BranchId',x.filter_snapshot->>'branchId'),'')::uuid=$7) order by x.requested_at desc,x.id desc limit $6";
        await using var command = new NpgsqlCommand(sql, connection, transaction); Add(command, tenantId.Value, legalEntityId, code is null ? DBNull.Value : code, after?.At is null ? DBNull.Value : after.Value.At, after?.Id is null ? DBNull.Value : after.Value.Id, pageSize + 1, branchId is { } branch ? branch : DBNull.Value);
        var items = new List<AnalysisRunDto>(); await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) items.Add(new(
            reader.GetGuid(0), reader.GetString(6), reader.GetString(2), legalEntityId,
            reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4),
            reader.IsDBNull(7) ? [] : reader.GetFieldValue<string[]>(7), reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(8) ? null : Guid.Parse(reader.GetString(8)),
            reader.IsDBNull(9) ? null : reader.GetString(9), reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12), reader.IsDBNull(13) ? null : reader.GetString(13),
            reader.IsDBNull(14) ? null : reader.GetString(14), reader.IsDBNull(15) ? null : reader.GetInt32(15), !reader.IsDBNull(16) && reader.GetBoolean(16)));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        var more = items.Count > pageSize; if (more) items.RemoveAt(items.Count - 1); var next = more && items.Count > 0 ? $"{items[^1].RequestedAt:O}|{items[^1].Id:D}" : null; return new(items, next);
    }

    public async Task<AnalysisRunDto?> GetRunAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select x.legal_entity_id,x.status,x.requested_at,x.completed_at,x.failure_code,d.code,coalesce((select array_agg(value::text) from jsonb_array_elements_text(coalesce((select warnings from business_analysis.analysis_result r where r.tenant_id=x.tenant_id and r.run_id=x.id),'[]'::jsonb))),array[]::text[]),nullif(coalesce(x.filter_snapshot->>'BranchId',x.filter_snapshot->>'branchId'),''),nullif(coalesce(x.filter_snapshot->>'FromDate',x.filter_snapshot->>'fromDate'),''),nullif(coalesce(x.filter_snapshot->>'ToDate',x.filter_snapshot->>'toDate'),''),nullif(coalesce(x.filter_snapshot->>'DueBefore',x.filter_snapshot->>'dueBefore'),''),nullif(coalesce(x.filter_snapshot->>'DateBasis',x.filter_snapshot->>'dateBasis'),''),nullif(coalesce(x.filter_snapshot->>'WarehouseId',x.filter_snapshot->>'warehouseId'),''),nullif(coalesce(x.filter_snapshot->>'AsOfDate',x.filter_snapshot->>'asOfDate'),''),nullif(coalesce(x.filter_snapshot->>'ExpiryHorizonDays',x.filter_snapshot->>'expiryHorizonDays'),'')::integer,coalesce(nullif(coalesce(x.filter_snapshot->>'IncludeFinancialValues',x.filter_snapshot->>'includeFinancialValues'),'')::boolean,false) from business_analysis.analysis_run x join business_analysis.analysis_definition d on d.tenant_id=x.tenant_id and d.id=x.definition_id where x.tenant_id=$1 and x.id=$2", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId);
        await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null;
        var result = new AnalysisRunDto(
            runId, reader.GetString(5), reader.GetString(1), reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(6) ? [] : reader.GetFieldValue<string[]>(6),
            reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(7) ? null : Guid.Parse(reader.GetString(7)),
            reader.IsDBNull(8) ? null : reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12),
            reader.IsDBNull(13) ? null : reader.GetString(13), reader.IsDBNull(14) ? null : reader.GetInt32(14), !reader.IsDBNull(15) && reader.GetBoolean(15));
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<AnalysisRunDto?> FindLatestInventoryRunAsync(TenantId tenantId, Guid legalEntityId,
        Guid? branchId, Guid? warehouseId, bool includeFinancialValues, int? expiryHorizonDays,
        DateOnly? fromDate, DateOnly? toDate, int definitionVersion, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        const string sql = """
            select r.id
            from business_analysis.analysis_run r
            join business_analysis.analysis_definition d on d.tenant_id=r.tenant_id and d.id=r.definition_id and d.status='Active'
            join business_analysis.analysis_result x on x.tenant_id=r.tenant_id and x.run_id=r.id
            where r.tenant_id=$1 and r.legal_entity_id=$2 and d.code='inventory-intelligence'
              and x.definition_version=$3 and r.status='Completed'
              and coalesce(nullif(r.filter_snapshot->>'BranchId',''),nullif(r.filter_snapshot->>'branchId',''))::uuid is not distinct from $4::uuid
              and coalesce(nullif(r.filter_snapshot->>'WarehouseId',''),nullif(r.filter_snapshot->>'warehouseId',''))::uuid is not distinct from $5::uuid
              and coalesce(nullif(r.filter_snapshot->>'IncludeFinancialValues',''),nullif(r.filter_snapshot->>'includeFinancialValues',''))::boolean=$6
              and ($7::integer is null or coalesce(nullif(r.filter_snapshot->>'ExpiryHorizonDays',''),nullif(r.filter_snapshot->>'expiryHorizonDays',''))::integer=$7)
              and ($8::date is null or coalesce(nullif(r.filter_snapshot->>'FromDate',''),nullif(r.filter_snapshot->>'fromDate',''))::date=$8)
              and ($9::date is null or coalesce(nullif(r.filter_snapshot->>'ToDate',''),nullif(r.filter_snapshot->>'toDate',''))::date=$9)
            order by r.requested_at desc,r.id desc limit 1
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, legalEntityId, definitionVersion, branchId ?? (object)DBNull.Value,
            warehouseId ?? (object)DBNull.Value, includeFinancialValues,
            expiryHorizonDays ?? (object)DBNull.Value, fromDate ?? (object)DBNull.Value, toDate ?? (object)DBNull.Value);
        var id = await command.ExecuteScalarAsync(ct);
        await transaction.CommitAsync(ct);
        return id is Guid runId ? await GetRunAsync(tenantId, runId, ct) : null;
    }

    public async Task<(Guid LegalEntityId, Guid RequestedBy, Guid? BranchId, string Code, Guid RequestedByMembership, Guid? WarehouseId)?> GetRunSecurityAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select r.legal_entity_id,r.requested_by,coalesce(nullif(r.filter_snapshot->>'BranchId',''),nullif(r.filter_snapshot->>'branchId',''))::uuid,d.code,r.requested_by_membership,coalesce(nullif(r.filter_snapshot->>'WarehouseId',''),nullif(r.filter_snapshot->>'warehouseId',''))::uuid from business_analysis.analysis_run r join business_analysis.analysis_definition d on d.tenant_id=r.tenant_id and d.id=r.definition_id where r.tenant_id=$1 and r.id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var security = (reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2), reader.GetString(3), reader.GetGuid(4), reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        return security;
    }

    public async Task<AnalysisJobClaim?> ClaimNextJobAsync(string workerId, TimeSpan lease, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("select tenant_id,legal_entity_id,job_id,run_id,lease_id from business_analysis.claim_next_job($1,$2)", connection); command.Parameters.AddWithValue(workerId); command.Parameters.AddWithValue(lease);
        await using var reader = await command.ExecuteReaderAsync(ct); return await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetGuid(4)) : null;
    }

    public async Task<bool> RenewLeaseAsync(AnalysisJobClaim claim, TimeSpan lease, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("select business_analysis.renew_job_lease($1,$2,$3,$4)", connection);
        Add(command, claim.TenantId, claim.JobId, claim.LeaseId, lease);
        return (bool?)await command.ExecuteScalarAsync(ct) ?? false;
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
        await using var command = new NpgsqlCommand("update business_analysis.analysis_job set status=case when status='Queued' then 'Cancelled' else status end,cancel_requested=case when status='Queued' then cancel_requested else true end,lease_id=case when status='Queued' then null else lease_id end,lease_until=case when status='Queued' then null else lease_until end,updated_at=now() where tenant_id=$1 and run_id=$2 and status in ('Queued','Running')", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); var changed = await command.ExecuteNonQueryAsync(ct);
        if (changed > 0)
        {
            await using var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Cancelled',cancelled_at=now(),completed_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and status='Queued'", connection, transaction);
            Add(run, tenantId.Value, runId); await run.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return changed > 0;
    }

    public async Task<bool> IsCancelRequestedAsync(AnalysisJobClaim claim, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, new TenantId(claim.TenantId), ct);
        await using var command = new NpgsqlCommand("select cancel_requested from business_analysis.analysis_job where tenant_id=$1 and id=$2 and lease_id=$3", connection, transaction);
        Add(command, claim.TenantId, claim.JobId, claim.LeaseId);
        var value = (bool?)await command.ExecuteScalarAsync(ct) ?? false;
        await transaction.CommitAsync(ct);
        return value;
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
        await using (var fence = new NpgsqlCommand("select cancel_requested from business_analysis.analysis_job where tenant_id=$1 and id=$2 and lease_id=$3 and status='Running' for update", connection, transaction))
        {
            Add(fence, tenantId.Value, claim.JobId, claim.LeaseId);
            var cancelled = await fence.ExecuteScalarAsync(ct);
            if (cancelled is null) throw new AnalysisException("analysis.lease_lost", "The analysis lease is no longer owned by this worker.");
            if (cancelled is true) throw new AnalysisException("analysis.cancelled", "The analysis was cancelled before publication.");
        }
        ValidateWork(claim, work);
        if (work.Evidence.Count > 500) throw new AnalysisException("analysis.evidence_limit_exceeded", "An analysis result cannot publish more than 500 evidence rows.");
        var resultId = Guid.CreateVersion7(); var now = DateTimeOffset.UtcNow; var resultJson = JsonSerializer.Serialize(work.Result, JsonOptions); var warningsJson = JsonSerializer.Serialize(work.Result.Warnings, JsonOptions);
        await using (var result = new NpgsqlCommand("insert into business_analysis.analysis_result(tenant_id,legal_entity_id,id,run_id,definition_code,definition_version,result_json,source_watermark,filter_snapshot,warnings,published_at) select $1,$2,$3,$4,$5,$6,$7::jsonb,$8,r.filter_snapshot,$9::jsonb,$10 from business_analysis.analysis_run r where r.tenant_id=$1 and r.id=$4", connection, transaction))
        { Add(result, tenantId.Value, claim.LegalEntityId, resultId, claim.RunId, work.Result.Code, work.Result.DefinitionVersion, resultJson, sourceWatermark, warningsJson, now); await result.ExecuteNonQueryAsync(ct); }
        var evidenceIdsByIdentity = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var evidenceIdsByLegacyReference = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        foreach (var evidence in work.Evidence)
        {
            var evidenceId = Guid.CreateVersion7();
            await using var e = new NpgsqlCommand("insert into business_analysis.analysis_evidence(tenant_id,id,result_id,evidence_type,party_id,source_item_id,source_reference,evidence_json,created_at) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9)", connection, transaction);
            Add(e, tenantId.Value, evidenceId, resultId, evidence.EvidenceType, evidence.PartyId, evidence.SourceItemId, evidence.SourceReference, JsonSerializer.Serialize(evidence, JsonOptions), now);
            await e.ExecuteNonQueryAsync(ct);
            var identity = CollectionsAnalysisEvidenceIdentity.For(evidence.SourceType, evidence.SourceItemId);
            if (identity is not null && !string.IsNullOrWhiteSpace(evidence.AnalysisPeriod)) identity = $"{identity}|{evidence.AnalysisPeriod.ToLowerInvariant()}";
            if (identity is not null && !evidenceIdsByIdentity.TryAdd(identity, evidenceId)) throw new AnalysisException("analysis.evidence_duplicate_identity", "The analysis result contains duplicate evidence identities.");
            if (evidenceIdsByLegacyReference.ContainsKey(evidence.SourceReference)) evidenceIdsByLegacyReference[evidence.SourceReference] = null;
            else evidenceIdsByLegacyReference[evidence.SourceReference] = evidenceId;
        }
        foreach (var recommendation in work.Recommendations)
        {
            var evidenceIds = recommendation.EvidenceReferences!
                .Select(reference => evidenceIdsByIdentity.TryGetValue(reference, out var identityId)
                    ? identityId
                    : evidenceIdsByLegacyReference.TryGetValue(reference, out var legacyId) && legacyId is not null ? legacyId.Value : (Guid?)null)
                .Where(id => id is not null)
                .Select(id => id!.Value)
                .Distinct()
                .ToArray();
            await using var r = new NpgsqlCommand("insert into business_analysis.analysis_recommendation(tenant_id,id,result_id,rule_code,status,priority,party_id,explanation_json,evidence_ids,created_at) values($1,$2,$3,$4,'Open',$5,$6,$7::jsonb,$8::jsonb,$9)", connection, transaction);
            Add(r, tenantId.Value, recommendation.Id, resultId, recommendation.RuleCode, recommendation.Priority, recommendation.PartyId, JsonSerializer.Serialize(recommendation, JsonOptions), JsonSerializer.Serialize(evidenceIds, JsonOptions), now);
            await r.ExecuteNonQueryAsync(ct);
        }
        await using (var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Completed',completed_at=$3,result_id=$4,source_watermark=$5,row_version=row_version+1 where tenant_id=$1 and id=$2 and status='Running'", connection, transaction)) { Add(run, tenantId.Value, claim.RunId, now, resultId, sourceWatermark); if (await run.ExecuteNonQueryAsync(ct) != 1) throw new AnalysisException("analysis.lease_lost", "The analysis run is no longer publishable."); }
        await using (var job = new NpgsqlCommand("update business_analysis.analysis_job set status='Completed',lease_id=null,lease_until=null,updated_at=$3 where tenant_id=$1 and id=$2 and lease_id=$4", connection, transaction)) { Add(job, tenantId.Value, claim.JobId, now, claim.LeaseId); if (await job.ExecuteNonQueryAsync(ct) != 1) throw new AnalysisException("analysis.lease_lost", "The analysis lease changed during publication."); }
        await using (var attempt = new NpgsqlCommand("update business_analysis.analysis_job_attempt set finished_at=$4,outcome='Completed' where tenant_id=$1 and job_id=$2 and lease_id=$3 and finished_at is null", connection, transaction)) { Add(attempt, tenantId.Value, claim.JobId, claim.LeaseId, now); await attempt.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
    }

    public async Task MarkFailedAsync(TenantId tenantId, AnalysisJobClaim claim, string code, string detail, bool retryable, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        string? finalStatus = null;
        await using (var job = new NpgsqlCommand("update business_analysis.analysis_job set status=case when $5 and retry_count+1 < max_attempts then 'Queued' else 'Failed' end,last_error=$3,retry_count=retry_count+1,next_attempt_at=now()+case when $5 and retry_count+1 < max_attempts then interval '10 seconds' else interval '100 years' end,lease_id=null,lease_until=null,updated_at=now() where tenant_id=$1 and id=$2 and lease_id=$4 returning status", connection, transaction))
        {
            Add(job, tenantId.Value, claim.JobId, detail, claim.LeaseId, retryable);
            finalStatus = (string?)await job.ExecuteScalarAsync(ct);
        }
        await using (var attempt = new NpgsqlCommand("update business_analysis.analysis_job_attempt set finished_at=now(),outcome=$4,detail=$5 where tenant_id=$1 and job_id=$2 and lease_id=$3 and finished_at is null", connection, transaction)) { Add(attempt, tenantId.Value, claim.JobId, claim.LeaseId, finalStatus ?? "LeaseLost", detail); await attempt.ExecuteNonQueryAsync(ct); }
        if (finalStatus == "Failed") { await using var run = new NpgsqlCommand("update business_analysis.analysis_run set status='Failed',failure_code=$3,failure_detail=$4,completed_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and status in ('Queued','Running')", connection, transaction); Add(run, tenantId.Value, claim.RunId, code, detail); await run.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
    }

    public async Task<AnalysisResultDto?> GetResultAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select x.result_json from business_analysis.analysis_result x join business_analysis.analysis_run r on r.tenant_id=x.tenant_id and r.id=x.run_id where x.tenant_id=$1 and x.run_id=$2 and r.status='Completed'", connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); var json = await command.ExecuteScalarAsync(ct); if (json is not string text) return null; var result = JsonSerializer.Deserialize<AnalysisResultDto>(text, JsonOptions); if (result is null) return null; await transaction.CommitAsync(ct); return result;
    }

    public async Task<IReadOnlyList<AnalysisRecommendationDto>?> ListRecommendationsAsync(TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); const string sql = "select r.id,r.rule_code,r.status,r.priority,r.party_id,r.explanation_json,r.row_version from business_analysis.analysis_recommendation r join business_analysis.analysis_result x on x.tenant_id=r.tenant_id and x.id=r.result_id where r.tenant_id=$1 and x.run_id=$2 order by r.created_at,r.id"; await using var command = new NpgsqlCommand(sql, connection, transaction); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(runId); var list = new List<AnalysisRecommendationDto>(); await using var reader = await command.ExecuteReaderAsync(ct); while (await reader.ReadAsync(ct))
        {
            using var json = JsonDocument.Parse(reader.GetString(5));
            var root = json.RootElement;
            var dto = JsonSerializer.Deserialize<AnalysisRecommendationDto>(root.GetRawText(), JsonOptions);
            if (dto is null) continue;
            var hasCurrentContract = root.TryGetProperty("ruleVersion", out _) || root.TryGetProperty("evidenceReferences", out _);
            var partyLabel = root.TryGetProperty("partyLabel", out var party) && party.ValueKind == JsonValueKind.String ? party.GetString() : dto.PartyLabel;
            var explanation = root.TryGetProperty("explanation", out var detail) && detail.ValueKind == JsonValueKind.String ? detail.GetString() ?? string.Empty : dto.Explanation;
            list.Add(dto with
            {
                Id = reader.GetGuid(0),
                RuleCode = reader.GetString(1),
                Status = reader.GetString(2),
                Priority = reader.GetString(3),
                PartyLabel = partyLabel,
                Explanation = explanation,
                Version = reader.GetInt64(6),
                PartyId = reader.IsDBNull(4) ? dto.PartyId : reader.GetGuid(4),
                Confidence = hasCurrentContract ? dto.Confidence : "Unknown",
                DataQuality = hasCurrentContract ? dto.DataQuality : "Legacy"
            });
        }
        await reader.CloseAsync();
        await using (var state = new NpgsqlCommand("select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction))
        { Add(state, tenantId.Value, runId); var status = (string?)await state.ExecuteScalarAsync(ct); if (status is null || status != "Completed") return null; }
        await transaction.CommitAsync(ct); return list;
    }

    public async Task<(Guid LegalEntityId, Guid RunId, string RunStatus, Guid? BranchId, string Code)?> GetRecommendationSecurityAsync(TenantId tenantId, Guid recommendationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select r.legal_entity_id,r.id,r.status,coalesce(nullif(r.filter_snapshot->>'BranchId',''),nullif(r.filter_snapshot->>'branchId',''))::uuid,d.code from business_analysis.analysis_run r join business_analysis.analysis_definition d on d.tenant_id=r.tenant_id and d.id=r.definition_id join business_analysis.analysis_result x on x.tenant_id=r.tenant_id and x.run_id=r.id join business_analysis.analysis_recommendation n on n.tenant_id=x.tenant_id and n.result_id=x.id where n.tenant_id=$1 and n.id=$2", connection, transaction);
        Add(command, tenantId.Value, recommendationId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var security = (reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3), reader.GetString(4));
        await reader.CloseAsync(); await transaction.CommitAsync(ct);
        return security;
    }

    public async Task<AnalysisEvidencePage?> ListEvidenceAsync(TenantId tenantId, Guid runId, int pageSize, string? cursor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 250);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var after = ParseCursor(cursor);
        if (after is { } evidenceCursor)
        {
            await using var cursorScope = new NpgsqlCommand("select exists(select 1 from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.tenant_id=e.tenant_id and r.id=e.result_id where e.tenant_id=$1 and r.run_id=$2 and e.id=$3 and e.created_at=$4)", connection, transaction);
            Add(cursorScope, tenantId.Value, runId, evidenceCursor.Id, evidenceCursor.At);
            if (!((bool?)await cursorScope.ExecuteScalarAsync(ct) ?? false)) throw new AnalysisException("analysis.cursor_invalid", "The history cursor is invalid.");
        }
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
        await reader.CloseAsync();
        var more = rows.Count > pageSize; if (more) rows.RemoveAt(rows.Count - 1);
        var next = more && rows.Count > 0 ? $"{rows[^1].At:O}|{rows[^1].Id:D}" : null;
        await using (var state = new NpgsqlCommand("select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction))
        { Add(state, tenantId.Value, runId); var status = (string?)await state.ExecuteScalarAsync(ct); if (status is null || status != "Completed") return null; }
        await transaction.CommitAsync(ct);
        return new(rows.Select(row => row.Evidence).ToArray(), next);
    }

    public async Task ReviewAsync(TenantId tenantId, Guid legalEntityId, Guid actorId, Guid membershipId, Guid recommendationId, ReviewRecommendationRequest request, CancellationToken ct)
    {
        if (request.Decision is not ("Accepted" or "Rejected" or "Deferred")) throw new AnalysisException("analysis.review_decision_invalid", "The review decision is invalid.");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var update = new NpgsqlCommand("update business_analysis.analysis_recommendation n set status=$3,row_version=row_version+1 where n.tenant_id=$1 and n.id=$2 and n.row_version=$4 and exists (select 1 from business_analysis.analysis_result x join business_analysis.analysis_run r on r.tenant_id=x.tenant_id and r.id=x.run_id where x.tenant_id=n.tenant_id and x.id=n.result_id and r.legal_entity_id=$5 and r.status='Completed')", connection, transaction); Add(update, tenantId.Value, recommendationId, request.Decision, request.ExpectedVersion, legalEntityId); if (await update.ExecuteNonQueryAsync(ct) != 1) throw new AnalysisException("analysis.review_concurrency_conflict", "The recommendation changed before this review was saved.");
        await using var insert = new NpgsqlCommand("insert into business_analysis.analysis_recommendation_review(tenant_id,id,recommendation_id,reviewer_id,reviewer_membership,decision,note,previous_version,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,now())", connection, transaction); Add(insert, tenantId.Value, Guid.CreateVersion7(), recommendationId, actorId, membershipId, request.Decision, request.Note, request.ExpectedVersion); await insert.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }

    private static async Task<string> ReadRunStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid runId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select status from business_analysis.analysis_run where tenant_id=$1 and id=$2", connection, transaction);
        Add(command, tenantId.Value, runId);
        return (string?)await command.ExecuteScalarAsync(ct) ?? throw new AnalysisException("analysis.run_not_found", "The submitted analysis request is unavailable.");
    }
    private static void ValidateWork(AnalysisJobClaim claim, AnalysisWorkResult work)
    {
        if (work.Result.RunId != claim.RunId || work.Result.Code is not ("collections-hygiene" or "sales-intelligence" or "inventory-intelligence") || (work.Result.Code == "collections-hygiene" && work.Result.DefinitionVersion != 3) || (work.Result.Code == "sales-intelligence" && work.Result.DefinitionVersion != CommercialSalesAnalyzer.DefinitionVersion) || (work.Result.Code == "inventory-intelligence" && work.Result.DefinitionVersion != InventoryIntelligenceAnalyzer.DefinitionVersion))
            throw new AnalysisException("analysis.definition_mismatch", "The published analysis result does not match the claimed run definition.");
        if (work.Recommendations.Any(recommendation => recommendation.EvidenceReferences is null or { Count: 0 }))
            throw new AnalysisException("analysis.recommendation_evidence_missing", "Every analysis recommendation must reference persisted evidence.");
        var identities = new HashSet<string>(work.Evidence.Select(evidence =>
        {
            var identity = CollectionsAnalysisEvidenceIdentity.For(evidence.SourceType, evidence.SourceItemId);
            return identity is not null && !string.IsNullOrWhiteSpace(evidence.AnalysisPeriod) ? $"{identity}|{evidence.AnalysisPeriod.ToLowerInvariant()}" : identity;
        }).Where(identity => identity is not null)!, StringComparer.Ordinal);
        var legacy = work.Evidence.GroupBy(evidence => evidence.SourceReference, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count() == 1, StringComparer.Ordinal);
        foreach (var reference in work.Recommendations.SelectMany(recommendation => recommendation.EvidenceReferences!))
            if (!identities.Contains(reference) && (!legacy.TryGetValue(reference, out var unique) || !unique))
                throw new AnalysisException("analysis.recommendation_evidence_missing", "Every analysis recommendation evidence reference must resolve to persisted evidence.");
        if (work.Recommendations.Select(recommendation => recommendation.Id).Distinct().Count() != work.Recommendations.Count)
            throw new AnalysisException("analysis.recommendation_duplicate", "Analysis recommendation identifiers must be unique.");
    }
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
    private static (DateTimeOffset At, Guid Id)? ParseCursor(string? cursor) { if (string.IsNullOrWhiteSpace(cursor)) return null; var p = cursor.Split('|', 2); return p.Length == 2 && DateTimeOffset.TryParse(p[0], out var at) && Guid.TryParse(p[1], out var id) ? (at, id) : throw new AnalysisException("analysis.cursor_invalid", "The history cursor is invalid."); }
    public static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions)))).ToLowerInvariant();
    internal static bool IsRetryableException(Exception exception) => exception switch
    {
        TimeoutException or IOException or SocketException => true,
        NpgsqlException npgsql => npgsql.SqlState is not null && npgsql.SqlState.StartsWith("08", StringComparison.Ordinal),
        _ => false
    };
}
