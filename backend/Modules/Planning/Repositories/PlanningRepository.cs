using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Messaging;
using Core.Transactions;
using Npgsql;
using System.Diagnostics;
using NpgsqlTypes;
using Shared.Contracts.Platform;
using Shared.Contracts.Planning;
using Shared.Primitives.Identifiers;

namespace Modules.Planning;

public sealed partial class PlanningRepository(ITransactionCoordinator coordinator, IPlatformApprovalCapability? approvals = null, IEnumerable<IPlanningOwnerReconciliationSource>? ownerSources = null)
{
    public Task<PlanningCycleView> CreateCycleAsync(TenantId tenant, Guid actor, CreatePlanningCycleRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.StartPeriod > request.EndPeriod) throw new PlanningException("planning.cycle_invalid");
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var existing = await Scalar<Guid?>(c, "select id from business_planning.planning_cycle where tenant_id=$1 and idempotency_key=$2", token, tenant.Value, request.IdempotencyKey.Trim());
            if (existing is { } existingId) return await GetCycle(c, tenant.Value, existingId, token) ?? throw new PlanningException("planning.cycle_not_found");
        }
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_cycle(tenant_id,id,legal_entity_id,name,cycle_type,horizon,start_period,end_period,actual_cutoff,owner_user_id,due_at,idempotency_key,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13)", token, tenant.Value, id, request.LegalEntityId, request.Name.Trim(), request.CycleType, request.Horizon, request.StartPeriod, request.EndPeriod, Db(request.ActualCutoff), Db(request.OwnerUserId), Db(request.DueAt), Db(request.IdempotencyKey?.Trim()), actor);
        return await GetCycle(c, tenant.Value, id, token) ?? throw new PlanningException("planning.cycle_not_found");
    }, ct);

    public Task<IReadOnlyList<PlanningCycleView>> ListCyclesAsync(TenantId tenant, Guid? legalEntityId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var result = new List<PlanningCycleView>();
        await using var cmd = Cmd(c, "select id,legal_entity_id,name,cycle_type,horizon,start_period,end_period,actual_cutoff,state,row_version from business_planning.planning_cycle where tenant_id=$1 and ($2::uuid is null or legal_entity_id=$2) order by start_period desc,id desc limit 200", tenant.Value, Db(legalEntityId));
        await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) result.Add(ReadCycle(r)); return (IReadOnlyList<PlanningCycleView>)result;
    }, ct);

    public Task<PlanningCycleView> AdvanceCycleAsync(TenantId tenant, Guid actor, Guid id, string action, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var current = await Scalar<string>(c, "select state from business_planning.planning_cycle where tenant_id=$1 and id=$2 for update", token, tenant.Value, id) ?? throw new PlanningException("planning.cycle_not_found");
        var next = action.ToLowerInvariant() switch { "open" when current == "Draft" => "Open", "submit" when current is "Open" or "Collecting" => "Review", "approve" when current == "Review" => "Approved", "publish" when current == "Approved" => "Published", "close" when current == "Published" => "Closed", "archive" when current == "Closed" => "Archived", _ => throw new PlanningException("planning.cycle_transition_invalid") };
        await Exec(c, "update business_planning.planning_cycle set state=$3,row_version=row_version+1,updated_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, id, next);
        await Audit(c, tenant.Value, actor, "cycle_" + action, id, token);
        return await GetCycle(c, tenant.Value, id, token) ?? throw new PlanningException("planning.cycle_not_found");
    }, ct);

    public Task<PlanningModelView> CreateModelAsync(TenantId tenant, Guid actor, CreatePlanningModelRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.ModelType) || request.CurrencyCode.Trim().Length != 3)
            throw new PlanningException("planning.model_invalid");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_model(tenant_id,id,name,model_type,legal_entity_id,currency_code,created_by) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, request.Name.Trim(), request.ModelType, Db(request.LegalEntityId), request.CurrencyCode.Trim().ToUpperInvariant(), actor);
        return new PlanningModelView(id, request.Name.Trim(), request.ModelType, request.LegalEntityId, request.CurrencyCode.Trim().ToUpperInvariant(), "Draft");
    }, ct);

    public Task<ModelVersionView> CreateModelVersionAsync(TenantId tenant, Guid actor, CreateModelVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (await Scalar<Guid?>(c, "select id from business_planning.planning_model where tenant_id=$1 and id=$2", token, tenant.Value, request.ModelId) is null)
            throw new PlanningException("planning.model_not_found");
        var next = Convert.ToInt32(await Scalar<int>(c, "select coalesce(max(version_no),0)+1 from business_planning.planning_model_version where tenant_id=$1 and model_id=$2", token, tenant.Value, request.ModelId), CultureInfo.InvariantCulture);
        var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_model_version(tenant_id,id,model_id,version_no,definition,created_by) values($1,$2,$3,$4,$5::jsonb,$6)", token, tenant.Value, id, request.ModelId, Json(request.Definition), actor); return new ModelVersionView(id, request.ModelId, next, "Draft");
    }, ct);

    public Task<MetricView> CreateMetricAsync(TenantId tenant, Guid actor, CreateMetricRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name) || request.PrecisionScale is < 0 or > 8)
            throw new PlanningException("planning.metric_invalid");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_metric(tenant_id,id,code,name,metric_kind,data_type,source_policy,financial_role,unit_code,precision_scale,favorable_direction) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, id, request.Code.Trim(), request.Name.Trim(), request.MetricKind.Trim(), request.DataType.Trim(), request.SourcePolicy.Trim(), Db(request.FinancialRole?.Trim()), request.UnitCode.Trim(), request.PrecisionScale, request.FavorableDirection.Trim());
        await Audit(c, tenant.Value, actor, "metric_created", id, token);
        return new MetricView(id, request.Code.Trim(), request.Name.Trim(), request.MetricKind.Trim(), request.DataType.Trim(), request.SourcePolicy.Trim(), request.FinancialRole?.Trim(), request.UnitCode.Trim(), request.PrecisionScale, request.FavorableDirection.Trim(), true);
    }, ct);

    public Task<PlanVersionView> CreatePlanVersionAsync(TenantId tenant, Guid actor, CreatePlanVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.VersionKind is not ("Budget" or "Forecast" or "Target" or "Scenario"))
            throw new PlanningException("planning.version_invalid");
        var validScope = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_cycle c join business_planning.planning_model_version mv on mv.tenant_id=c.tenant_id and mv.id=$3 where c.tenant_id=$1 and c.id=$2 and c.state not in ('Closed','Archived'))", token, tenant.Value, request.CycleId, request.ModelVersionId);
        if (!validScope) throw new PlanningException("planning.version_scope_invalid");
        if (request.ScenarioId is { } scenario && await Scalar<bool>(c, "select exists(select 1 from business_planning.scenario where tenant_id=$1 and id=$2)", token, tenant.Value, scenario) is false)
            throw new PlanningException("planning.scenario_not_found");
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var existing = await Scalar<Guid?>(c, "select id from business_planning.plan_version where tenant_id=$1 and idempotency_key=$2", token, tenant.Value, request.IdempotencyKey.Trim());
            if (existing is { } existingId) return await GetPlanVersion(c, tenant.Value, existingId, token) ?? throw new PlanningException("planning.version_not_found");
        }
        var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.plan_version(tenant_id,id,cycle_id,model_version_id,name,version_kind,scenario_id,actual_cutoff,idempotency_key,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)", token, tenant.Value, id, request.CycleId, request.ModelVersionId, request.Name.Trim(), request.VersionKind, Db(request.ScenarioId), Db(request.ActualCutoff), Db(request.IdempotencyKey?.Trim()), actor); return await GetPlanVersion(c, tenant.Value, id, token) ?? throw new PlanningException("planning.version_not_found");
    }, ct);

    public Task<PlanVersionView> ClonePlanVersionAsync(TenantId tenant, Guid actor, Guid id, string name, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var source = await GetPlanVersion(c, tenant.Value, id, token) ?? throw new PlanningException("planning.version_not_found");
        await EnsurePlanVersionAccess(c, tenant.Value, id, actor, "Read", token);
        var clone = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.plan_version(tenant_id,id,cycle_id,model_version_id,name,version_kind,state,scenario_id,actual_cutoff,baseline_version_id,created_by) select tenant_id,$3,cycle_id,model_version_id,$4,version_kind,'Draft',scenario_id,actual_cutoff,$2, $5 from business_planning.plan_version where tenant_id=$1 and id=$2", token, tenant.Value, id, clone, string.IsNullOrWhiteSpace(name) ? source.Name + " Copy" : name.Trim(), actor);
        // A prior version can contain legacy duplicate coordinates created by an
        // older clone implementation. Clone one authoritative row per logical
        // coordinate. The persisted signature is retained for lineage; grid writes
        // resolve a legacy clone by its logical coordinate when the canonical hash is
        // not available in the stored row.
        const string sourceCoordinates = "select distinct on (legal_entity_id,period_start,metric_code,dimension_key::text) tenant_id,id,legal_entity_id,period_start,metric_code,dimension_key,signature from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 order by legal_entity_id,period_start,metric_code,dimension_key::text,id desc";
        await Exec(c, $"insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) select tenant_id,gen_random_uuid(),$3,legal_entity_id,period_start,metric_code,dimension_key,signature||':clone:'||$3::text from ({sourceCoordinates}) source", token, tenant.Value, id, clone);
        await Exec(c, $"insert into business_planning.planning_input_fact(tenant_id,id,coordinate_id,amount,currency_code,value_kind,source_label,explicit_zero,source_watermark,updated_by) select f.tenant_id,gen_random_uuid(),c2.id,f.amount,f.currency_code,f.value_kind,f.source_label,f.explicit_zero,f.source_watermark,$4 from business_planning.planning_input_fact f join ({sourceCoordinates}) c1 on c1.tenant_id=f.tenant_id and c1.id=f.coordinate_id join business_planning.planning_coordinate c2 on c2.tenant_id=c1.tenant_id and c2.plan_version_id=$3 and c2.legal_entity_id=c1.legal_entity_id and c2.period_start=c1.period_start and c2.metric_code=c1.metric_code and c2.dimension_key=c1.dimension_key where f.tenant_id=$1", token, tenant.Value, id, clone, actor);
        return await GetPlanVersion(c, tenant.Value, clone, token) ?? throw new PlanningException("planning.version_not_found");
    }, ct);

    public Task<PlanVersionView> AdvanceVersionAsync(TenantId tenant, Guid actor, Guid id, string action, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var current = await Scalar<string>(c, "select state from business_planning.plan_version where tenant_id=$1 and id=$2 for update", token, tenant.Value, id) ?? throw new PlanningException("planning.version_not_found");
        var next = action.ToLowerInvariant() switch { "submit" when current == "Draft" => "Submitted", "approve" when current == "Submitted" => "Approved", "publish" when current == "Approved" => "Published", "close" when current == "Published" => "Closed", _ => throw new PlanningException("planning.version_transition_invalid") };
        await Exec(c, "update business_planning.plan_version set state=$3,row_version=row_version+1,published_at=case when $3='Published' then now() else published_at end,actual_snapshot_id=case when $3='Published' then coalesce(actual_snapshot_id,(select s.id from business_planning.planning_actual_snapshot s where s.tenant_id=plan_version.tenant_id and s.plan_version_id=plan_version.id and s.state='Published' order by s.created_at desc,s.id desc limit 1)) else actual_snapshot_id end where tenant_id=$1 and id=$2", token, tenant.Value, id, next);
        if (next == "Published") { await Exec(c, "update business_planning.planning_model_version set state='Published' where tenant_id=$1 and id=(select model_version_id from business_planning.plan_version where tenant_id=$1 and id=$2)", token, tenant.Value, id); await Exec(c, "insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status) values($1,'BudgetPublishedV1',$2::jsonb,$3,now(),$1,$1,'planning','Pending') on conflict do nothing", token, Guid.CreateVersion7(), Json(new { planVersionId = id }), tenant.Value); }
        await Audit(c, tenant.Value, actor, "version_" + action, id, token); return await GetPlanVersion(c, tenant.Value, id, token) ?? throw new PlanningException("planning.version_not_found");
    }, ct);

    public Task<ScenarioView> CreateScenarioAsync(TenantId tenant, Guid actor, CreateScenarioRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.ScenarioType is not ("Base" or "Optimistic" or "Conservative" or "Stress" or "WhatIf") || request.Visibility is not ("Private" or "Shared"))
            throw new PlanningException("planning.scenario_invalid");
        if (request.BaseVersionId is { } baseVersion)
        {
            if (await Scalar<bool>(c, "select exists(select 1 from business_planning.plan_version where tenant_id=$1 and id=$2)", token, tenant.Value, baseVersion) is false)
                throw new PlanningException("planning.version_not_found");
            await EnsurePlanVersionAccess(c, tenant.Value, baseVersion, actor, "Read", token);
        }
        var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.scenario(tenant_id,id,name,scenario_type,base_version_id,visibility,created_by) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, request.Name.Trim(), request.ScenarioType, Db(request.BaseVersionId), request.Visibility, actor); return new ScenarioView(id, request.Name.Trim(), request.ScenarioType, request.Visibility, "Draft");
    }, ct);

    public Task<IReadOnlyList<ScenarioView>> ListScenariosAsync(TenantId tenant, Guid actor, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var result = new List<ScenarioView>();
        const string sql = "select s.id,s.name,s.scenario_type,s.visibility,s.state from business_planning.scenario s where s.tenant_id=$1 and (s.created_by=$2 or s.visibility='Shared' or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$2)) order by s.created_at desc,s.id desc limit 200";
        await using var command = Cmd(c, sql, tenant.Value, actor);
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        return (IReadOnlyList<ScenarioView>)result;
    }, ct);

    public Task<ScenarioView> CloneScenarioAsync(TenantId tenant, Guid actor, Guid id, string name, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await EnsureScenarioAccess(c, tenant.Value, id, actor, "Edit", token);
        var source = await ReadScenario(c, tenant.Value, id, token) ?? throw new PlanningException("planning.scenario_not_found"); var clone = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.scenario(tenant_id,id,name,scenario_type,base_version_id,visibility,state,assumptions,created_by) select tenant_id,$3,$4,scenario_type,base_version_id,'Private','Draft',assumptions,$5 from business_planning.scenario where tenant_id=$1 and id=$2", token, tenant.Value, id, clone, string.IsNullOrWhiteSpace(name) ? source.Name + " Copy" : name.Trim(), actor); return await ReadScenario(c, tenant.Value, clone, token) ?? throw new PlanningException("planning.scenario_not_found");
    }, ct);

    public Task<IReadOnlyList<GridCellView>> QueryGridAsync(TenantId tenant, GridQueryRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var result = new List<GridCellView>(); var page = Math.Max(1, request.Page ?? 1); var size = Math.Clamp(request.PageSize ?? 500, 1, 5000);
        var sql = "select c.id,c.legal_entity_id,c.period_start,c.metric_code,c.dimension_key::text,f.amount,a.amount,cf.amount,f.source_label,coalesce(f.row_version,0) from business_planning.planning_coordinate c left join business_planning.planning_input_fact f on f.tenant_id=c.tenant_id and f.coordinate_id=c.id left join business_planning.planning_actual_snapshot_fact a on a.tenant_id=c.tenant_id and a.coordinate_id=c.id and a.snapshot_id=coalesce((select v.actual_snapshot_id from business_planning.plan_version v where v.tenant_id=c.tenant_id and v.id=c.plan_version_id),(select s.id from business_planning.planning_actual_snapshot s where s.tenant_id=c.tenant_id and s.plan_version_id=c.plan_version_id and s.state='Published' order by s.created_at desc,s.id desc limit 1)) left join business_planning.planning_calculated_fact cf on cf.tenant_id=c.tenant_id and cf.coordinate_id=c.id where c.tenant_id=$1 and c.plan_version_id=$2 and ($3::uuid is null or c.legal_entity_id=$3) and ($4::date is null or c.period_start >= $4) and ($5::date is null or c.period_start <= $5) and ($6::text is null or c.metric_code=$6) order by c.period_start,c.metric_code,c.id limit $7 offset $8";
        await using var cmd = Cmd(c, sql, tenant.Value, request.PlanVersionId, Db(request.LegalEntityId), Db(request.From), Db(request.To), Db(request.MetricCode), size, (page - 1) * size); await using var r = await cmd.ExecuteReaderAsync(token);
        while (await r.ReadAsync(token)) result.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2), r.GetString(3), JsonDocument.Parse(r.GetString(4)).RootElement.Clone(), r.IsDBNull(5) ? null : r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetDecimal(7), r.IsDBNull(8) ? null : r.GetString(8), r.GetInt64(9))); return (IReadOnlyList<GridCellView>)result;
    }, ct);

    public Task<int> WriteGridAsync(TenantId tenant, Guid actor, GridWriteRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (request.Cells.Count == 0 || request.Cells.Count > 5000) throw new PlanningException("planning.grid_batch_invalid");
        var version = await ReadVersionState(c, tenant.Value, request.PlanVersionId, token) ?? throw new PlanningException("planning.version_not_found");
        if (version.State != "Draft") throw new PlanningException("planning.version_immutable");
        if (request.ExpectedVersion is { } expected && expected != version.RowVersion) throw new PlanningException("planning.concurrency_stale");
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        var count = 0; foreach (var cell in request.Cells)
        {
            var signature = Signature(cell.LegalEntityId, cell.PeriodStart, cell.MetricCode, cell.DimensionKey); if (!signatures.Add(signature)) throw new PlanningException("planning.grid_duplicate_coordinate");
            await EnsureGridCellMutable(c, tenant.Value, request.PlanVersionId, cell.LegalEntityId, cell.PeriodStart, cell.MetricCode, signature, cell.DimensionKey, token);
            var coordinate = await Scalar<Guid?>(c, "select id from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 and legal_entity_id=$3 and period_start=$4 and metric_code=$5 and signature=$6", token, tenant.Value, request.PlanVersionId, cell.LegalEntityId, cell.PeriodStart, cell.MetricCode, signature)
                ?? await Scalar<Guid?>(c, "select id from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 and legal_entity_id=$3 and period_start=$4 and metric_code=$5 and dimension_key=$6::jsonb order by id desc limit 1", token, tenant.Value, request.PlanVersionId, cell.LegalEntityId, cell.PeriodStart, cell.MetricCode, Json(cell.DimensionKey));
            var coordinateId = coordinate ?? Guid.CreateVersion7(); if (coordinate is null) await Exec(c, "insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) values($1,$2,$3,$4,$5,$6,$7::jsonb,$8)", token, tenant.Value, coordinateId, request.PlanVersionId, cell.LegalEntityId, cell.PeriodStart, cell.MetricCode, Json(cell.DimensionKey), signature);
            if (cell.Amount is null) await Exec(c, "delete from business_planning.planning_input_fact where tenant_id=$1 and coordinate_id=$2", token, tenant.Value, coordinateId);
            else await Exec(c, "insert into business_planning.planning_input_fact(tenant_id,id,coordinate_id,amount,currency_code,value_kind,source_label,explicit_zero,updated_by) values($1,$2,$3,$4,$5,'Input',$6,$7,$8) on conflict(tenant_id,coordinate_id) do update set amount=excluded.amount,currency_code=excluded.currency_code,source_label=excluded.source_label,explicit_zero=excluded.explicit_zero,updated_by=excluded.updated_by,updated_at=now(),row_version=business_planning.planning_input_fact.row_version+1", token, tenant.Value, Guid.CreateVersion7(), coordinateId, cell.Amount.Value, cell.CurrencyCode.Trim().ToUpperInvariant(), Db(cell.SourceLabel), cell.ExplicitZero, actor);
            count++;
        }
        await Exec(c, "update business_planning.plan_version set row_version=row_version+1 where tenant_id=$1 and id=$2", token, tenant.Value, request.PlanVersionId); await Audit(c, tenant.Value, actor, "grid_batch_written", request.PlanVersionId, token); return count;
    }, ct);

    public Task<AssumptionView> CreateAssumptionAsync(TenantId tenant, Guid actor, CreateAssumptionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_assumption(tenant_id,id,plan_version_id,code,name,unit,description) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, request.PlanVersionId, request.Code.Trim(), request.Name.Trim(), request.Unit.Trim(), Db(request.Description)); await Audit(c, tenant.Value, actor, "assumption_created", id, token); return new AssumptionView(id, request.PlanVersionId, request.Code.Trim(), request.Name.Trim(), request.Unit.Trim(), request.Description); }, ct);
    public async Task SetAssumptionValueAsync(TenantId tenant, Guid assumptionId, AssumptionValueRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { await EnsureDraftAssumption(c, tenant.Value, assumptionId, token); await Exec(c, "insert into business_planning.planning_assumption_value(tenant_id,id,assumption_id,period_start,value,source) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,assumption_id,period_start) do update set value=excluded.value,source=excluded.source", token, tenant.Value, Guid.CreateVersion7(), assumptionId, request.PeriodStart, request.Value, request.Source ?? "Manual"); return null; }, ct);

    public Task<BudgetCheckView> CheckBudgetAsync(TenantId tenant, Guid actor, BudgetCheckRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await CheckBudgetInTransaction(c, tenant, actor, request, token);
            PlanningMetrics.BudgetCheckDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("decision", result.Decision));
            if (string.Equals(result.Decision, "Block", StringComparison.OrdinalIgnoreCase)) PlanningMetrics.Decision("block");
            return result;
        }
        catch (PlanningBudgetControlException exception)
        {
            PlanningMetrics.Failure("budget_check", exception.Code);
            PlanningMetrics.BudgetCheckDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("decision", "failed"));
            throw;
        }
    }, ct);
    public Task<BudgetCheckView> ApproveTransferAsync(TenantId tenant, Guid actor, Guid transferId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var transfer = await ReadTransfer(c, tenant.Value, transferId, token) ?? throw new PlanningException("planning.transfer_not_found");
        if (transfer.State == "Approved") return new BudgetCheckView("Approved", transfer.ToBucketId, 0, 0, 0, transfer.Amount, 0, 0, "Conserved", ["planning.transfer_conserved"], null);
        if (transfer.State != "Draft" || transfer.FromBucketId == transfer.ToBucketId) throw new PlanningException("planning.transfer_state_invalid");
        var first = transfer.FromBucketId.CompareTo(transfer.ToBucketId) < 0 ? transfer.FromBucketId : transfer.ToBucketId;
        var second = first == transfer.FromBucketId ? transfer.ToBucketId : transfer.FromBucketId;
        await Scalar<Guid>(c, "select id from business_planning.budget_control_bucket where tenant_id=$1 and id=$2 for update", token, tenant.Value, first);
        await Scalar<Guid>(c, "select id from business_planning.budget_control_bucket where tenant_id=$1 and id=$2 for update", token, tenant.Value, second);
        var available = await Scalar<decimal>(c, "select coalesce(b.original_budget+b.revision_total+coalesce((select sum(t.amount) from business_planning.budget_transfer t where t.tenant_id=b.tenant_id and t.to_bucket_id=b.id and t.state='Approved' and t.effective_from <= current_date),0)-coalesce((select sum(t.amount) from business_planning.budget_transfer t where t.tenant_id=b.tenant_id and t.from_bucket_id=b.id and t.state='Approved' and t.effective_from <= current_date),0)-b.actual_total-b.commitment_total-b.precommitment_total-(select coalesce(sum(r.amount),0) from business_planning.budget_reservation r where r.tenant_id=b.tenant_id and r.bucket_id=b.id and r.state='Reserved'),0) from business_planning.budget_control_bucket b where b.tenant_id=$1 and b.id=$2", token, tenant.Value, transfer.FromBucketId);
        if (available < transfer.Amount) throw new PlanningException("planning.transfer_insufficient_budget");
        await Exec(c, "update business_planning.budget_transfer set state='Approved',approved_by=$3,approved_at=now() where tenant_id=$1 and id=$2 and state='Draft'", token, tenant.Value, transferId, actor);
        await Exec(c, "update business_planning.budget_control_bucket set transfer_out=transfer_out+$3,row_version=row_version+1 where tenant_id=$1 and id=$2", token, tenant.Value, transfer.FromBucketId, transfer.Amount);
        await Exec(c, "update business_planning.budget_control_bucket set transfer_in=transfer_in+$3,row_version=row_version+1 where tenant_id=$1 and id=$2", token, tenant.Value, transfer.ToBucketId, transfer.Amount);
        await Audit(c, tenant.Value, actor, "budget_transfer_approved", transferId, token);
        return new BudgetCheckView("Approved", transfer.ToBucketId, 0, 0, 0, transfer.Amount, 0, 0, "Conserved", ["planning.transfer_conserved"], null);
    }, ct);

    public Task<Guid> CreateBudgetTransferAsync(TenantId tenant, Guid actor, Guid baselineId, TransferRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { if (request.Amount <= 0 || request.FromCoordinateId == request.ToCoordinateId || string.IsNullOrWhiteSpace(request.Reason)) throw new PlanningException("planning.transfer_invalid"); var id = Guid.CreateVersion7(); var planVersionId = await Scalar<Guid?>(c, "select plan_version_id from business_planning.budget_baseline where tenant_id=$1 and id=$2", token, tenant.Value, baselineId) ?? throw new PlanningException("planning.baseline_not_found"); await EnsureDraftPlanVersion(c, tenant.Value, planVersionId, token); var fromBucket = request.FromBucketId ?? await Scalar<Guid?>(c, "select b.id from business_planning.budget_control_bucket b join business_planning.planning_coordinate x on x.tenant_id=b.tenant_id and x.id=$3 where b.tenant_id=$1 and b.plan_version_id=$2 and b.legal_entity_id=x.legal_entity_id and b.period_start=x.period_start and b.metric_code=x.metric_code and b.dimension_key=x.dimension_key", token, tenant.Value, planVersionId, request.FromCoordinateId); var toBucket = request.ToBucketId ?? await Scalar<Guid?>(c, "select b.id from business_planning.budget_control_bucket b join business_planning.planning_coordinate x on x.tenant_id=b.tenant_id and x.id=$3 where b.tenant_id=$1 and b.plan_version_id=$2 and x.legal_entity_id=b.legal_entity_id and b.period_start=x.period_start and b.metric_code=x.metric_code and b.dimension_key=x.dimension_key", token, tenant.Value, planVersionId, request.ToCoordinateId); if (fromBucket is null || toBucket is null || fromBucket == toBucket) throw new PlanningException("planning.transfer_invalid"); await Exec(c, "insert into business_planning.budget_transfer(tenant_id,id,baseline_id,from_coordinate_id,to_coordinate_id,from_bucket_id,to_bucket_id,amount,reason,effective_from,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,coalesce($10,current_date),$11)", token, tenant.Value, id, baselineId, request.FromCoordinateId, request.ToCoordinateId, fromBucket, toBucket, request.Amount, request.Reason.Trim(), Db(request.EffectiveFrom), actor); await Audit(c, tenant.Value, actor, "budget_transfer_created", id, token); return id; }, ct);

    public Task<Guid> CreateBaselineAsync(TenantId tenant, Guid actor, CreateBaselineRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.OriginalTotal < 0m || request.CurrencyCode.Trim().Length != 3) throw new PlanningException("planning.baseline_invalid");
        var state = await Scalar<string>(c, "select state from business_planning.plan_version where tenant_id=$1 and id=$2", token, tenant.Value, request.PlanVersionId) ?? throw new PlanningException("planning.version_not_found");
        if (state is "Closed" or "Archived") throw new PlanningException("planning.version_immutable");
        var existing = await Scalar<Guid?>(c, "select id from business_planning.budget_baseline where tenant_id=$1 and (plan_version_id=$2 or ($3::text is not null and idempotency_key=$3))", token, tenant.Value, request.PlanVersionId, Db(request.IdempotencyKey?.Trim()));
        if (existing is { } existingId) return existingId;
        var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.budget_baseline(tenant_id,id,plan_version_id,name,original_total,currency_code,idempotency_key) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, request.PlanVersionId, request.Name.Trim(), request.OriginalTotal, request.CurrencyCode.Trim().ToUpperInvariant(), Db(request.IdempotencyKey?.Trim())); await Audit(c, tenant.Value, actor, "budget_baseline_created", id, token); return id;
    }, ct);
    public Task<decimal> CurrentBudgetAsync(TenantId tenant, Guid baselineId, CancellationToken ct) => CurrentBudgetAsync(tenant, baselineId, null, ct);
    public Task<decimal> CurrentBudgetAsync(TenantId tenant, Guid baselineId, DateOnly? asOfDate, CancellationToken ct) => coordinator.ExecuteAsync(tenant, (c, token) => Scalar<decimal>(c, "select coalesce(b.original_total,0)+coalesce((select sum(r.delta_amount) from business_planning.budget_revision r where r.tenant_id=b.tenant_id and r.baseline_id=b.id and r.state='Approved' and r.effective_from <= coalesce($3::date,current_date)),0)+coalesce((select sum(t.amount) from business_planning.budget_transfer t where t.tenant_id=b.tenant_id and t.baseline_id=b.id and t.state='Approved' and t.effective_from <= coalesce($3::date,current_date)),0)-coalesce((select sum(t.amount) from business_planning.budget_transfer t where t.tenant_id=b.tenant_id and t.baseline_id=b.id and t.state='Approved' and t.effective_from <= coalesce($3::date,current_date)),0) from business_planning.budget_baseline b where b.tenant_id=$1 and b.id=$2", token, tenant.Value, baselineId, Db(asOfDate)), ct);
    public Task<string> AdvanceBaselineAsync(TenantId tenant, Guid actor, Guid baselineId, string action, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var current = await Scalar<string>(c, "select state from business_planning.budget_baseline where tenant_id=$1 and id=$2 for update", token, tenant.Value, baselineId) ?? throw new PlanningException("planning.baseline_not_found");
        var next = action.ToLowerInvariant() switch { "approve" when current == "Draft" => "Approved", "publish" when current == "Approved" => "Published", "close" when current == "Published" => "Closed", _ => throw new PlanningException("planning.baseline_transition_invalid") };
        await Exec(c, "update business_planning.budget_baseline set state=$3,approved_by=case when $3 in ('Approved','Published') then $4 else approved_by end,approved_at=case when $3 in ('Approved','Published') then now() else approved_at end where tenant_id=$1 and id=$2", token, tenant.Value, baselineId, next, actor); await Audit(c, tenant.Value, actor, "budget_baseline_" + action, baselineId, token); return next;
    }, ct);
    public async Task ApproveRevisionAsync(TenantId tenant, Guid actor, Guid baselineId, RevisionRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) =>
    {
        if (request.DeltaAmount == 0m || string.IsNullOrWhiteSpace(request.Reason)) throw new PlanningException("planning.revision_invalid");
        if (await Scalar<Guid?>(c, "select id from business_planning.budget_baseline where tenant_id=$1 and id=$2", token, tenant.Value, baselineId) is null) throw new PlanningException("planning.baseline_not_found");
        var effectiveFrom = request.EffectiveFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{baselineId:D}|{request.DeltaAmount:0.0000}|{request.Reason.Trim()}|{effectiveFrom:yyyy-MM-dd}"))).ToLowerInvariant();
        var existing = await Scalar<Guid?>(c, "select id from business_planning.budget_revision where tenant_id=$1 and baseline_id=$2 and idempotency_key=$3", token, tenant.Value, baselineId, key);
        if (existing is null)
        {
            var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.budget_revision(tenant_id,id,baseline_id,delta_amount,reason,state,approved_by,approved_at,effective_from,created_by,idempotency_key) values($1,$2,$3,$4,$5,'Approved',$6,now(),$7,$6,$8)", token, tenant.Value, id, baselineId, request.DeltaAmount, request.Reason.Trim(), actor, effectiveFrom, key); await Audit(c, tenant.Value, actor, "budget_revision_approved", id, token);
            var messageId = Guid.CreateVersion7(); await Exec(c, "insert into platform.outbox_message(id,message_type,payload,tenant_id,occurred_at,correlation_id,causation_id,source_module,status) values($1,'BudgetRevisionApprovedV1',$2::jsonb,$3,now(),$1,$1,'planning','Pending')", token, messageId, Json(new { baselineId, request.DeltaAmount, idempotencyKey = key }), tenant.Value);
        }
        return null;
    }, ct);

    public Task<Guid> CreateBucketAsync(TenantId tenant, BudgetBucketRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.budget_control_bucket(tenant_id,id,policy_id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,original_budget,currency_code) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9,$10)", token, tenant.Value, id, request.PolicyId, request.PlanVersionId, request.LegalEntityId, request.PeriodStart, request.MetricCode, Json(request.DimensionKey), request.OriginalBudget, request.CurrencyCode.Trim().ToUpperInvariant()); return id; }, ct);
    public Task<Guid> CreatePolicyAsync(TenantId tenant, Guid actor, Guid legalEntityId, string name, string mode, string basis, decimal threshold, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var normalizedMode = mode.Trim(); var normalizedBasis = basis.Trim();
        if (legalEntityId == Guid.Empty || string.IsNullOrWhiteSpace(name) || normalizedMode is not ("None" or "Warn" or "RequireApproval" or "Block") || normalizedBasis is not ("Precommitment" or "Commitment" or "CommitmentAndActual" or "Actual" or "ActualAndCommitment" or "ActualPrecommitmentCommitment" or "ActualOpenCommitmentProposed") || threshold < 0m || threshold > 100m)
            throw new PlanningException("planning.budget_policy_invalid");
        var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.budget_control_policy(tenant_id,id,legal_entity_id,name,mode,basis,threshold_percent) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, legalEntityId, name.Trim(), normalizedMode, normalizedBasis, threshold); return id;
    }, ct);

    public Task<IReadOnlyList<BudgetPolicyView>> ListPoliciesAsync(TenantId tenant, Guid? legalEntityId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await using var cmd = Cmd(c, "select id, legal_entity_id, name, mode, basis, threshold_percent, active, control_horizon from business_planning.budget_control_policy where tenant_id=$1 and ($2::uuid is null or legal_entity_id=$2) and active=true order by name", tenant.Value, Db(legalEntityId));
        await using var reader = await cmd.ExecuteReaderAsync(token);
        var list = new List<BudgetPolicyView>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetDecimal(5), reader.GetBoolean(6), reader.GetString(7)));
        return (IReadOnlyList<BudgetPolicyView>)list;
    }, ct);

    public Task<IReadOnlyList<BudgetBucketView>> ListBucketsAsync(TenantId tenant, Guid? legalEntityId, Guid? policyId, Guid? planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await using var cmd = Cmd(c, @"select b.id, b.policy_id, b.plan_version_id, b.legal_entity_id, b.period_start, b.metric_code, b.dimension_key::text, b.original_budget, coalesce(b.original_budget+b.revision_total+b.transfer_in-b.transfer_out,0), coalesce(b.original_budget+b.revision_total+b.transfer_in-b.transfer_out-b.actual_total-b.commitment_total-b.precommitment_total,0), b.currency_code from business_planning.budget_control_bucket b where b.tenant_id=$1 and ($2::uuid is null or b.legal_entity_id=$2) and ($3::uuid is null or b.policy_id=$3) and ($4::uuid is null or b.plan_version_id=$4) order by b.period_start, b.metric_code", tenant.Value, Db(legalEntityId), Db(policyId), Db(planVersionId));
        await using var reader = await cmd.ExecuteReaderAsync(token);
        var list = new List<BudgetBucketView>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetFieldValue<DateOnly>(4), reader.GetString(5), reader.GetString(6), reader.GetDecimal(7), reader.GetDecimal(8), reader.GetDecimal(9), reader.GetString(10).Trim()));
        return (IReadOnlyList<BudgetBucketView>)list;
    }, ct);

    public async Task<BudgetOverrideView> RequestBudgetOverrideAsync(TenantId tenant, Guid actor, Guid membershipId, BudgetOverrideRequest request, CancellationToken ct)
    {
        if (approvals is null) throw new PlanningException("planning.approvals_unavailable");
        if (request.BucketId == Guid.Empty || request.Amount <= 0m || string.IsNullOrWhiteSpace(request.SourceModule) || string.IsNullOrWhiteSpace(request.SourceDocumentId) || string.IsNullOrWhiteSpace(request.SourceLineId) || string.IsNullOrWhiteSpace(request.SourceVersion) || string.IsNullOrWhiteSpace(request.CurrencyCode) || request.CurrencyCode.Trim().Length != 3 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            throw new PlanningException("planning.budget_override_invalid");

        var seed = await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            await using var bucket = Cmd(c, "select b.legal_entity_id,b.plan_version_id,b.currency_code,p.mode,p.active,v.state from business_planning.budget_control_bucket b join business_planning.budget_control_policy p on p.tenant_id=b.tenant_id and p.id=b.policy_id join business_planning.plan_version v on v.tenant_id=b.tenant_id and v.id=b.plan_version_id where b.tenant_id=$1 and b.id=$2 for update", tenant.Value, request.BucketId);
            await using var reader = await bucket.ExecuteReaderAsync(token);
            if (!await reader.ReadAsync(token)) throw new PlanningException("planning.bucket_not_found");
            var legalEntityId = reader.GetGuid(0); var planVersionId = reader.GetGuid(1); var bucketCurrency = reader.GetString(2).Trim(); var mode = reader.GetString(3); var active = reader.GetBoolean(4); var versionState = reader.GetString(5);
            await reader.CloseAsync();
            if (!active || !string.Equals(versionState, "Published", StringComparison.OrdinalIgnoreCase) || mode is "None" or "Warn") throw new PlanningException("planning.budget_override_not_applicable");
            if (!string.Equals(bucketCurrency, request.CurrencyCode.Trim(), StringComparison.OrdinalIgnoreCase)) throw new PlanningException("planning.budget_currency_mismatch");
            var id = Guid.CreateVersion7();
            await Exec(c, "insert into business_planning.budget_override(tenant_id,id,bucket_id,source_module,source_document_id,source_line_id,source_version,amount,currency_code,reason,state,requested_by,valid_until) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'Requested',$11,$12)", token, tenant.Value, id, request.BucketId, request.SourceModule.Trim(), request.SourceDocumentId.Trim(), request.SourceLineId.Trim(), request.SourceVersion.Trim(), request.Amount, request.CurrencyCode.Trim().ToUpperInvariant(), request.Reason.Trim(), actor, Db(request.ValidUntil));
            await Audit(c, tenant.Value, actor, "budget_override_requested", id, token);
            return new OverrideSeed(id, legalEntityId, planVersionId);
        }, ct);

        PlatformApprovalRequestResult approval;
        try
        {
            approval = await approvals.RequestAsync(tenant, actor, membershipId, seed.LegalEntityId, "planning", "budget_override", seed.Id, 1, seed.PlanVersionId, request.Reason.Trim(), "planning.budget_control.override", ct);
        }
        catch
        {
            throw new PlanningException("planning.budget_override_approval_request_failed");
        }

        return await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            await Exec(c, "update business_planning.budget_override set state='Pending',approval_request_id=$3 where tenant_id=$1 and id=$2 and state='Requested'", token, tenant.Value, seed.Id, approval.Id);
            return await ReadBudgetOverride(c, tenant.Value, seed.Id, token) ?? throw new PlanningException("planning.budget_override_not_found");
        }, ct);
    }

    public async Task<IReadOnlyList<BudgetOverrideView>> ListBudgetOverridesAsync(TenantId tenant, Guid? bucketId, CancellationToken ct)
    {
        return await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            var sql = bucketId.HasValue && bucketId.Value != Guid.Empty
                ? "select id,bucket_id,coalesce(source_module,''),coalesce(source_document_id,''),coalesce(source_line_id,''),coalesce(source_version,''),amount,used_amount,coalesce(currency_code,''),state,reason,approval_request_id,requested_by,approved_by,valid_until from business_planning.budget_override where tenant_id=$1 and bucket_id=$2 order by created_at desc limit 100"
                : "select id,bucket_id,coalesce(source_module,''),coalesce(source_document_id,''),coalesce(source_line_id,''),coalesce(source_version,''),amount,used_amount,coalesce(currency_code,''),state,reason,approval_request_id,requested_by,approved_by,valid_until from business_planning.budget_override where tenant_id=$1 order by created_at desc limit 100";
            await using var command = bucketId.HasValue && bucketId.Value != Guid.Empty
                ? Cmd(c, sql, tenant.Value, bucketId.Value)
                : Cmd(c, sql, tenant.Value);
            await using var reader = await command.ExecuteReaderAsync(token);
            var list = new List<BudgetOverrideView>();
            while (await reader.ReadAsync(token))
            {
                list.Add(new BudgetOverrideView(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetDecimal(6),
                    reader.GetDecimal(7),
                    reader.GetString(8).Trim(),
                    reader.GetString(9),
                    reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetGuid(11),
                    reader.GetGuid(12),
                    reader.IsDBNull(13) ? null : reader.GetGuid(13),
                    reader.IsDBNull(14) ? null : reader.GetFieldValue<DateTimeOffset>(14)));
            }
            return list;
        }, ct);
    }

    public async Task<BudgetOverrideView> DecideBudgetOverrideAsync(TenantId tenant, Guid actor, Guid membershipId, Guid id, string decision, string? reason, CancellationToken ct)
    {
        if (approvals is null) throw new PlanningException("planning.approvals_unavailable");
        if (decision is not ("Approved" or "Rejected")) throw new PlanningException("planning.budget_override_decision_invalid");
        var approvalId = await coordinator.ExecuteAsync(tenant, (c, token) => Scalar<Guid?>(c, "select approval_request_id from business_planning.budget_override where tenant_id=$1 and id=$2", token, tenant.Value, id), ct) ?? throw new PlanningException("planning.budget_override_not_found");
        PlatformApprovalRequestResult approval;
        var existingApproval = await approvals.GetAsync(tenant, approvalId, ct);
        if (existingApproval is { State: "Approved" or "Rejected" })
        {
            if (!string.Equals(existingApproval.State, decision, StringComparison.Ordinal)) throw new PlanningException("planning.budget_override_approval_stale");
            approval = existingApproval;
        }
        else
        {
            try { approval = await approvals.DecideAsync(tenant, actor, membershipId, approvalId, decision, reason, ct); }
            catch { throw new PlanningException("planning.budget_override_approval_failed"); }
        }
        if (approval.OwnerModule != "planning" || approval.OwnerEntityType != "budget_override" || approval.OwnerEntityId != id || approval.State != decision) throw new PlanningException("planning.budget_override_scope_invalid");
        return await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            await Exec(c, "update business_planning.budget_override set state=$3,approved_by=$4,approved_at=now() where tenant_id=$1 and id=$2 and approval_request_id=$5 and state='Pending'", token, tenant.Value, id, decision, actor, approvalId);
            return await ReadBudgetOverride(c, tenant.Value, id, token) ?? throw new PlanningException("planning.budget_override_not_found");
        }, ct);
    }

    public Task<BudgetOverrideView?> GetBudgetOverrideAsync(TenantId tenant, Guid id, CancellationToken ct) => coordinator.ExecuteAsync(tenant, (c, token) => ReadBudgetOverride(c, tenant.Value, id, token), ct);

    public async Task<BudgetControlReconciliationView> ReconcileBudgetControlAsync(TenantId tenant, Guid actor, BudgetControlReconciliationRequest request, CancellationToken ct)
    {
        var runId = Guid.CreateVersion7();
        var startedAt = DateTimeOffset.UtcNow;
        try
        {
            if (ownerSources is null || !ownerSources.Any()) throw new PlanningException("planning.owner_reconciliation_unavailable");
            var ownerFacts = new List<PlanningOwnerFinancialFact>();
            foreach (var source in ownerSources)
                ownerFacts.AddRange(await source.ListFinancialFactsAsync(tenant, null, ct));
            if (ownerFacts.Count == 0 && request.BucketId is null) throw new PlanningException("planning.owner_reconciliation_empty");
            var sourceParts = ownerFacts.OrderBy(f => f.SourceModule).ThenBy(f => f.SourceDocumentId).ThenBy(f => f.SourceLineId).Select(f => $"{f.SourceModule}:{f.SourceDocumentId}:{f.SourceLineId}:{f.SourceVersion}:{f.LegalEntityId}:{f.PeriodStart:yyyy-MM-dd}:{f.MetricCode}:{NormalizeJson(f.DimensionKeyJson)}:{f.Amount}:{f.CurrencyCode}");
            var sourceWatermark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', sourceParts)))).ToLowerInvariant();
            return await coordinator.ExecuteAsync(tenant, async (c, token) =>
            {
                await Exec(c, "insert into business_planning.budget_control_reconciliation_run(tenant_id,id,bucket_id,state,rebuild_applied,requested_by) values($1,$2,$3,'Running',$4,$5)", token, tenant.Value, runId, Db(request.BucketId), request.Rebuild, actor);
                var bucketIds = new List<Guid>();
                await using (var list = Cmd(c, "select id from business_planning.budget_control_bucket where tenant_id=$1 and ($2::uuid is null or id=$2) order by id for update", tenant.Value, Db(request.BucketId)))
                await using (var reader = await list.ExecuteReaderAsync(token))
                    while (await reader.ReadAsync(token)) bucketIds.Add(reader.GetGuid(0));
                if (request.BucketId.HasValue && bucketIds.Count == 0) throw new PlanningException("planning.bucket_not_found");
                var discrepancy = 0m;
                foreach (var bucketId in bucketIds)
                {
                    var bucketScope = await ReadOwnerBucketScopeAsync(c, tenant.Value, bucketId, token);
                    var scopedFacts = ownerFacts.Where(f => f.LegalEntityId == bucketScope.LegalEntityId && f.PeriodStart == bucketScope.PeriodStart && string.Equals(f.MetricCode, bucketScope.MetricCode, StringComparison.OrdinalIgnoreCase) && string.Equals(f.CurrencyCode, bucketScope.CurrencyCode, StringComparison.OrdinalIgnoreCase) && JsonEquivalent(f.DimensionKeyJson, bucketScope.DimensionKeyJson)).ToArray();
                    var actual = scopedFacts.Where(f => f.SourceKind == "Actual").Sum(f => f.Amount);
                    var commitment = scopedFacts.Where(f => f.SourceKind == "Commitment").Sum(f => f.Amount);
                    var precommitment = scopedFacts.Where(f => f.SourceKind == "Precommitment").Sum(f => f.Amount);
                    await using var current = Cmd(c, "select actual_total,commitment_total,precommitment_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", tenant.Value, bucketId);
                    await using var currentReader = await current.ExecuteReaderAsync(token);
                    if (!await currentReader.ReadAsync(token)) throw new PlanningException("planning.bucket_not_found");
                    var bucketDiscrepancy = Math.Abs(currentReader.GetDecimal(0) - actual) + Math.Abs(currentReader.GetDecimal(1) - commitment) + Math.Abs(currentReader.GetDecimal(2) - precommitment);
                    discrepancy += bucketDiscrepancy;
                    await currentReader.CloseAsync();
                    if (request.Rebuild)
                        await Exec(c, "update business_planning.budget_control_bucket set actual_total=$3,commitment_total=$4,precommitment_total=$5,row_version=row_version+1 where tenant_id=$1 and id=$2", token, tenant.Value, bucketId, actual, commitment, precommitment);
                    await Exec(c, "insert into business_planning.budget_control_owner_reconciliation(tenant_id,id,bucket_id,state,source_count,expected_actual,expected_commitment,expected_precommitment,discrepancy_amount,source_watermark,completed_at,requested_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,now(),$11) on conflict(tenant_id,bucket_id) do update set state=excluded.state,source_count=excluded.source_count,expected_actual=excluded.expected_actual,expected_commitment=excluded.expected_commitment,expected_precommitment=excluded.expected_precommitment,discrepancy_amount=excluded.discrepancy_amount,source_watermark=excluded.source_watermark,completed_at=excluded.completed_at,requested_by=excluded.requested_by", token, tenant.Value, Guid.CreateVersion7(), bucketId, bucketDiscrepancy == 0m || request.Rebuild ? "Succeeded" : "Failed", scopedFacts.Length, actual, commitment, precommitment, bucketDiscrepancy, sourceWatermark, actor);
                }
                await Exec(c, "update business_planning.budget_control_reconciliation_run set state='Succeeded',bucket_count=$3,discrepancy_amount=$4,completed_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, runId, bucketIds.Count, discrepancy);
                await Audit(c, tenant.Value, actor, request.Rebuild ? "budget_control_projection_rebuilt" : "budget_control_reconciled", runId, token);
                return new BudgetControlReconciliationView(runId, request.BucketId, "Succeeded", request.Rebuild, bucketIds.Count, discrepancy, startedAt, DateTimeOffset.UtcNow, null);
            }, ct);
        }
        catch (Exception exception)
        {
            try
            {
                return await coordinator.ExecuteAsync(tenant, async (c, token) =>
                {
                    await Exec(c, "insert into business_planning.budget_control_reconciliation_run(tenant_id,id,bucket_id,state,rebuild_applied,bucket_count,discrepancy_amount,started_at,completed_at,error_detail,requested_by) values($1,$2,$3,'Failed',$4,0,0,$5,now(),$6,$7)", token, tenant.Value, runId, Db(request.BucketId), request.Rebuild, startedAt, exception.Message[..Math.Min(exception.Message.Length, 1000)], actor);
                    return new BudgetControlReconciliationView(runId, request.BucketId, "Failed", request.Rebuild, 0, 0m, startedAt, DateTimeOffset.UtcNow, exception.Message);
                }, ct);
            }
            catch { throw; }
        }
    }

    public Task<IReadOnlyList<WorkforcePlanView>> ListWorkforceAsync(TenantId tenant, Guid planVersionId, bool includeSensitive, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var list = new List<WorkforcePlanView>(); await using var cmd = Cmd(c, "select id,plan_version_id,legal_entity_id,department_ref,role_code,period_start,fte,average_cost,currency_code,source from business_planning.workforce_plan_line where tenant_id=$1 and plan_version_id=$2 order by period_start,id limit 5000", tenant.Value, planVersionId); await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.IsDBNull(3) ? null : r.GetGuid(3), includeSensitive && !r.IsDBNull(4) ? r.GetString(4) : null, r.GetFieldValue<DateOnly>(5), r.GetDecimal(6), includeSensitive ? r.GetDecimal(7) : 0m, r.GetString(8).Trim(), r.GetString(9))); return (IReadOnlyList<WorkforcePlanView>)list; }, ct);
    public Task<WorkforcePlanView> AddWorkforceAsync(TenantId tenant, Guid actor, WorkforcePlanRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.workforce_plan_line(tenant_id,id,plan_version_id,legal_entity_id,department_ref,role_code,period_start,fte,average_cost,currency_code,source) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, id, request.PlanVersionId, request.LegalEntityId, Db(request.DepartmentRef), Db(request.RoleCode), request.PeriodStart, request.Fte, request.AverageCost, request.CurrencyCode.Trim().ToUpperInvariant(), request.Source ?? "Manual"); await Audit(c, tenant.Value, actor, "workforce_plan_line_created", id, token); return new WorkforcePlanView(id, request.PlanVersionId, request.LegalEntityId, request.DepartmentRef, request.RoleCode, request.PeriodStart, request.Fte, request.AverageCost, request.CurrencyCode.Trim().ToUpperInvariant(), request.Source ?? "Manual"); }, ct);
    public Task<CapexPlanView> AddCapexAsync(TenantId tenant, Guid actor, CapexPlanRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); if (request.UsefulLifeMonths <= 0) throw new PlanningException("planning.capex_useful_life_invalid"); var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.capex_plan_item(tenant_id,id,plan_version_id,legal_entity_id,name,category,department_ref,planned_amount,currency_code,purchase_period,in_service_period,priority,justification,useful_life_months) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)", token, tenant.Value, id, request.PlanVersionId, request.LegalEntityId, request.Name.Trim(), request.Category.Trim(), Db(request.DepartmentRef), request.PlannedAmount, request.CurrencyCode.Trim().ToUpperInvariant(), request.PurchasePeriod, Db(request.InServicePeriod), request.Priority, Db(request.Justification), request.UsefulLifeMonths); await Audit(c, tenant.Value, actor, "capex_plan_item_created", id, token); return new CapexPlanView(id, request.PlanVersionId, request.LegalEntityId, request.Name.Trim(), request.Category.Trim(), request.PlannedAmount, request.CurrencyCode.Trim().ToUpperInvariant(), request.PurchasePeriod, request.InServicePeriod, request.Priority, "Draft", request.UsefulLifeMonths); }, ct);
    public async Task AddRevenueDriverAsync(TenantId tenant, RevenueDriverRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); await Exec(c, "insert into business_planning.revenue_plan_driver(tenant_id,id,plan_version_id,legal_entity_id,period_start,driver_key,volume,price,currency_code,source) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10) on conflict(tenant_id,plan_version_id,legal_entity_id,period_start,driver_key) do update set volume=excluded.volume,price=excluded.price,source=excluded.source", token, tenant.Value, Guid.CreateVersion7(), request.PlanVersionId, request.LegalEntityId, request.PeriodStart, request.DriverKey, request.Volume, request.Price, request.CurrencyCode.Trim().ToUpperInvariant(), request.Source ?? "Manual"); return null; }, ct);
    public async Task AddWorkingCapitalAsync(TenantId tenant, WorkingCapitalRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); await Exec(c, "insert into business_planning.working_capital_assumption(tenant_id,id,plan_version_id,legal_entity_id,period_start,dso,dpo,inventory_days) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict(tenant_id,plan_version_id,legal_entity_id,period_start) do update set dso=excluded.dso,dpo=excluded.dpo,inventory_days=excluded.inventory_days", token, tenant.Value, Guid.CreateVersion7(), request.PlanVersionId, request.LegalEntityId, request.PeriodStart, request.Dso, request.Dpo, request.InventoryDays); return null; }, ct);
    public async Task AddFxRateAsync(TenantId tenant, PlanningFxRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { await EnsureDraftPlanVersion(c, tenant.Value, request.PlanVersionId, token); await Exec(c, "insert into business_planning.planning_fx_rate(tenant_id,id,plan_version_id,period_start,from_currency,to_currency,rate,rate_type,source) values($1,$2,$3,$4,$5,$6,$7,$8,$9) on conflict(tenant_id,plan_version_id,period_start,from_currency,to_currency) do update set rate=excluded.rate,rate_type=excluded.rate_type,source=excluded.source", token, tenant.Value, Guid.CreateVersion7(), request.PlanVersionId, request.PeriodStart, request.FromCurrency.Trim().ToUpperInvariant(), request.ToCurrency.Trim().ToUpperInvariant(), request.Rate, request.RateType ?? "Planning", request.Source); return null; }, ct);

    public async Task<Guid> RefreshActualsAsync(TenantId tenant, Guid actor, ActualRefreshRequest request, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        if (string.IsNullOrWhiteSpace(request.MappingVersion)) throw new PlanningException("planning.actual_refresh_identity_required");
        if (request.Facts is { Count: > 0 }) throw new PlanningException("planning.actual_refresh_source_contract_required");
        var planVersionId = request.PlanVersionId ?? await coordinator.ExecuteAsync(tenant, (c, token) => Scalar<Guid?>(c, "select id from business_planning.plan_version where tenant_id=$1 and state in ('Draft','Published') order by created_at desc,id desc limit 1", token, tenant.Value), ct)
            ?? throw new PlanningException("planning.version_not_found");
        var runId = Guid.CreateVersion7();
        var sourceFacts = new List<PlanningOwnerFinancialFact>();
        var selected = Array.Empty<PlanningOwnerFinancialFact>();
        var currencies = Array.Empty<string>();
        var watermark = (string?)null;
        var actualThrough = request.ActualThrough;
        try
        {
            if (ownerSources is null) throw new PlanningException("planning.owner_reconciliation_unavailable");
            foreach (var source in ownerSources)
                sourceFacts.AddRange((await source.ListFinancialFactsAsync(tenant, null, ct)).Where(f => string.Equals(f.SourceKind, "Actual", StringComparison.OrdinalIgnoreCase)));
            if (sourceFacts.Count == 0) throw new PlanningException("planning.actual_refresh_empty");

            // Ledger is the canonical financial owner. If an operational provider
            // repeats the same source identity, keep the Ledger fact and never add it.
            var duplicateGroups = sourceFacts.GroupBy(f => f.RecognitionIdentity ?? $"{f.SourceDocumentId}|{f.SourceLineId}", StringComparer.OrdinalIgnoreCase);
            if (duplicateGroups.Any(group => group.Count() > 1 && !group.Any(f => string.Equals(f.SourceModule, "ledger", StringComparison.OrdinalIgnoreCase)) && group.Select(f => f.Amount).Distinct().Count() > 1))
                throw new PlanningException("planning.actual_source_conflict");
            selected = duplicateGroups
                .Select(group => group.OrderByDescending(f => string.Equals(f.SourceModule, "ledger", StringComparison.OrdinalIgnoreCase)).First())
                .ToArray();
            if (selected.Any(f => string.IsNullOrWhiteSpace(f.CurrencyCode) || f.LegalEntityId == Guid.Empty))
                throw new PlanningException("planning.actual_refresh_source_invalid");
            currencies = selected.Select(f => f.CurrencyCode.Trim().ToUpperInvariant()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (currencies.Length != 1) throw new PlanningException("planning.actual_refresh_currency_mismatch");
            watermark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', selected.OrderBy(f => f.SourceModule, StringComparer.Ordinal).ThenBy(f => f.SourceDocumentId, StringComparer.Ordinal).ThenBy(f => f.SourceLineId, StringComparer.Ordinal).Select(f => $"{f.SourceModule}:{f.SourceDocumentId}:{f.SourceLineId}:{f.SourceVersion}:{f.LegalEntityId:D}:{f.PeriodStart:yyyy-MM-dd}:{f.MetricCode}:{f.Amount}:{f.CurrencyCode}"))))).ToLowerInvariant();
            actualThrough ??= selected.Max(f => f.PeriodStart);
        }
        catch (Exception exception)
        {
            try
            {
                await coordinator.ExecuteAsync<object?>(tenant, async (c, token) =>
                {
                    await Exec(c, "insert into business_planning.actual_refresh_run(tenant_id,id,state,source_watermark,mapping_version,plan_version_id,actual_through,source_count,reconciliation_state,error_detail,requested_by,completed_at) values($1,$2,'Failed',$3,$4,$5,$6,$7,'Failed',$8,$9,now())", token, tenant.Value, runId, Db(watermark), request.MappingVersion.Trim(), planVersionId, Db(actualThrough), selected.Length, exception.Message[..Math.Min(exception.Message.Length, 1000)], actor);
                    return null;
                }, ct);
            }
            catch { }
            PlanningMetrics.Failure("actual_refresh", exception is PlanningException planning ? planning.Code : "planning.actual_refresh_failed");
            PlanningMetrics.ActualRefreshDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("outcome", "failed"));
            if (exception is PlanningException planningException) throw planningException;
            throw new PlanningException($"planning.actual_refresh_failed:{exception.Message}");
        }

        try
        {
            var refreshed = await coordinator.ExecuteAsync(tenant, async (c, token) =>
            {
                var existingId = await Scalar<Guid?>(c, "select id from business_planning.actual_refresh_run where tenant_id=$1 and mapping_version=$2 and source_watermark=$3 order by started_at desc,id desc limit 1", token, tenant.Value, request.MappingVersion.Trim(), watermark);
                if (existingId is { } existingRunId)
                {
                    var existingState = await Scalar<string>(c, "select state from business_planning.actual_refresh_run where tenant_id=$1 and id=$2", token, tenant.Value, existingRunId);
                    if (string.Equals(existingState, "Succeeded", StringComparison.OrdinalIgnoreCase) || string.Equals(existingState, "Running", StringComparison.OrdinalIgnoreCase))
                        return existingRunId;

                    runId = existingRunId;
                    await Exec(c, "update business_planning.actual_refresh_run set state='Running',plan_version_id=$4,actual_through=$5,source_count=$6,reconciliation_state='Running',error_detail=null,started_at=now(),completed_at=null,requested_by=$3 where tenant_id=$1 and id=$2", token, tenant.Value, runId, actor, planVersionId, actualThrough, selected.Length);
                }
                else
                {
                    await Exec(c, "insert into business_planning.actual_refresh_run(tenant_id,id,state,source_watermark,mapping_version,plan_version_id,actual_through,source_count,reconciliation_state,requested_by) values($1,$2,'Running',$3,$4,$5,$6,$7,'Running',$8)", token, tenant.Value, runId, watermark, request.MappingVersion.Trim(), planVersionId, actualThrough, selected.Length, actor);
                }
                var snapshot = Guid.CreateVersion7();
                await Exec(c, "insert into business_planning.planning_actual_snapshot(tenant_id,id,plan_version_id,actual_through,mapping_version,source_watermark,currency_basis,source_count,total_amount,reconciliation_state,state,requested_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,'Validated','Staged',$10)", token, tenant.Value, snapshot, planVersionId, actualThrough, request.MappingVersion.Trim(), watermark, currencies[0], selected.Length, selected.Sum(f => f.Amount), actor);
                foreach (var fact in selected)
                {
                    var targetMetric = await Scalar<string>(c, "select target_metric_code from business_planning.planning_metric_mapping where tenant_id=$1 and mapping_version=$2 and source_module=$3 and source_type='FinancialRole' and source_key=$4 and state='Published' and (legal_entity_id is null or legal_entity_id=$5) and (effective_from is null or effective_from <= $6) and (effective_to is null or effective_to >= $6) order by legal_entity_id nulls last,effective_from desc nulls last limit 1", token, tenant.Value, request.MappingVersion.Trim(), fact.SourceModule, fact.MetricCode, fact.LegalEntityId, fact.PeriodStart);
                    if (targetMetric is null) throw new PlanningException("planning.actual_unmapped_material_fact");
                    using var dimension = JsonDocument.Parse(string.IsNullOrWhiteSpace(fact.DimensionKeyJson) ? "{}" : fact.DimensionKeyJson);
                    var sig = Signature(fact.LegalEntityId, fact.PeriodStart, targetMetric, dimension.RootElement);
                    var cid = await Scalar<Guid?>(c, "select id from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 and legal_entity_id=$3 and period_start=$4 and metric_code=$5 and signature=$6", token, tenant.Value, planVersionId, fact.LegalEntityId, fact.PeriodStart, targetMetric, sig) ?? Guid.CreateVersion7();
                    await Exec(c, "insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) values($1,$2,$3,$4,$5,$6,$7::jsonb,$8) on conflict(tenant_id,plan_version_id,legal_entity_id,period_start,metric_code,signature) do nothing", token, tenant.Value, cid, planVersionId, fact.LegalEntityId, fact.PeriodStart, targetMetric, dimension.RootElement.GetRawText(), sig);
                    await Exec(c, "insert into business_planning.planning_actual_snapshot_fact(tenant_id,id,snapshot_id,coordinate_id,amount,currency_code,source_module,source_reference,source_line_id,source_version,recognition_identity,fiscal_basis,source_watermark,mapping_version,posting_date,fiscal_year,fiscal_period,source_kind) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,'Actual')", token, tenant.Value, Guid.CreateVersion7(), snapshot, cid, fact.Amount, fact.CurrencyCode.Trim().ToUpperInvariant(), fact.SourceModule, fact.SourceDocumentId, fact.SourceLineId, fact.SourceVersion, fact.RecognitionIdentity ?? $"{fact.SourceDocumentId}|{fact.SourceLineId}", fact.FiscalBasis ?? "PostedToDate", watermark, request.MappingVersion.Trim(), fact.PeriodStart, fact.PeriodStart.Year, fact.PeriodStart.Month);
                }
                await Exec(c, "update business_planning.planning_actual_snapshot set state='Superseded' where tenant_id=$1 and plan_version_id=$2 and state='Published' and id <> coalesce((select actual_snapshot_id from business_planning.plan_version where tenant_id=$1 and id=$2),'00000000-0000-0000-0000-000000000000'::uuid)", token, tenant.Value, planVersionId);
                await Exec(c, "update business_planning.planning_actual_snapshot set state='Published',published_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, snapshot);
                await Exec(c, "update business_planning.actual_refresh_run set state='Succeeded',snapshot_id=$3,reconciliation_state='Validated',completed_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, runId, snapshot);
                await Audit(c, tenant.Value, actor, "actual_snapshot_published", snapshot, token);
                return runId;
            }, ct);
            PlanningMetrics.ActualRefreshDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("outcome", "succeeded"));
            return refreshed;
        }
        catch (Exception exception)
        {
            try
            {
                await coordinator.ExecuteAsync<object?>(tenant, async (c, token) =>
                {
                    await Exec(c, "insert into business_planning.actual_refresh_run(tenant_id,id,state,source_watermark,mapping_version,plan_version_id,actual_through,source_count,reconciliation_state,error_detail,requested_by,completed_at) values($1,$2,'Failed',$3,$4,$5,$6,$7,'Failed',$8,$9,now()) on conflict (tenant_id,id) do update set state='Failed',reconciliation_state='Failed',error_detail=excluded.error_detail,completed_at=now()", token, tenant.Value, runId, watermark, request.MappingVersion.Trim(), planVersionId, actualThrough, selected.Length, exception.Message[..Math.Min(exception.Message.Length, 1000)], actor);
                    return null;
                }, ct);
            }
            catch { }
            PlanningMetrics.Failure("actual_refresh", exception is PlanningException planning ? planning.Code : "planning.actual_refresh_failed");
            PlanningMetrics.ActualRefreshDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("outcome", "failed"));
            if (exception is PlanningException planningException) throw planningException;
            throw new PlanningException($"planning.actual_refresh_failed:{exception.Message}");
        }
    }
    public Task<IReadOnlyList<VarianceView>> QueryVarianceAsync(TenantId tenant, VarianceQueryRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (request.From is { } from && request.To is { } to && from > to) throw new PlanningException("planning.variance_period_invalid");
        var list = new List<VarianceView>();
        await using var cmd = Cmd(c, "with x as (select c.id,c.legal_entity_id,c.period_start,c.metric_code,coalesce(m.favorable_direction,'Higher') favorable_direction from business_planning.planning_coordinate c left join business_planning.planning_metric m on m.tenant_id=c.tenant_id and m.code=c.metric_code where c.tenant_id=$1 and c.plan_version_id=$2 and c.legal_entity_id=$3 and ($4::date is null or c.period_start >= $4) and ($5::date is null or c.period_start <= $5) and ($6::text is null or c.metric_code=$6)), i as (select coordinate_id,sum(amount) amount from business_planning.planning_input_fact where tenant_id=$1 group by coordinate_id), f as (select coordinate_id,sum(amount) amount from business_planning.planning_calculated_fact where tenant_id=$1 group by coordinate_id), a as (select coordinate_id,sum(amount) amount from business_planning.planning_actual_snapshot_fact where tenant_id=$1 and snapshot_id=coalesce((select v.actual_snapshot_id from business_planning.plan_version v where v.tenant_id=$1 and v.id=$2),(select s.id from business_planning.planning_actual_snapshot s where s.tenant_id=$1 and s.plan_version_id=$2 and s.state='Published' order by s.created_at desc,s.id desc limit 1)) group by coordinate_id) select x.id,x.legal_entity_id,x.period_start,x.metric_code,x.favorable_direction,coalesce(i.amount,0),coalesce(f.amount,0),coalesce(a.amount,0),coalesce(i.amount,0)-coalesce(a.amount,0),abs(coalesce(i.amount,0)-coalesce(a.amount,0)) from x left join i on i.coordinate_id=x.id left join f on f.coordinate_id=x.id left join a on a.coordinate_id=x.id order by x.period_start,x.metric_code,x.id", tenant.Value, request.PlanVersionId, request.LegalEntityId, Db(request.From), Db(request.To), Db(request.MetricCode));
        await using var r = await cmd.ExecuteReaderAsync(token);
        while (await r.ReadAsync(token))
        {
            var budget = r.GetDecimal(5); var actual = r.GetDecimal(7); var delta = actual - budget;
            var favorability = delta == 0m ? "OnTrack" : string.Equals(r.GetString(4), "Lower", StringComparison.OrdinalIgnoreCase) == (delta < 0m) ? "Favorable" : "Unfavorable";
            list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2), r.GetString(3), budget, r.GetDecimal(6), actual, delta, r.GetDecimal(9), favorability));
        }
        return (IReadOnlyList<VarianceView>)list;
    }, ct);
    public Task<IReadOnlyList<PlanVersionView>> ListPlanVersionsAsync(TenantId tenant, Guid actor, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var list = new List<PlanVersionView>(); await using var cmd = Cmd(c, "select v.id,v.cycle_id,v.model_version_id,v.name,v.version_kind,v.state,v.actual_cutoff,v.row_version from business_planning.plan_version v where v.tenant_id=$1 and (v.scenario_id is null or exists(select 1 from business_planning.scenario s where s.tenant_id=v.tenant_id and s.id=v.scenario_id and (s.created_by=$2 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$2 and a.access_level in ('Read','Edit','Adopt'))))) order by v.created_at desc,v.id desc limit 200", tenant.Value, actor); await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.GetInt64(7))); return (IReadOnlyList<PlanVersionView>)list; }, ct);
    public Task<IReadOnlyList<DimensionView>> ListDimensionsAsync(TenantId tenant, Guid modelVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var list = new List<DimensionView>();
        await using var cmd = Cmd(c, "select id,model_version_id,code,name,member_kind,required,active from business_planning.planning_dimension where tenant_id=$1 and model_version_id=$2 order by code", tenant.Value, modelVersionId);
        await using var reader = await cmd.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetBoolean(5), reader.GetBoolean(6)));
        return (IReadOnlyList<DimensionView>)list;
    }, ct);
    public Task<IReadOnlyList<DimensionMemberView>> ListDimensionMembersAsync(TenantId tenant, Guid dimensionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var list = new List<DimensionMemberView>();
        await using var cmd = Cmd(c, "select id,dimension_id,member_code,display_name,parent_code,active from business_planning.planning_dimension_member where tenant_id=$1 and dimension_id=$2 order by member_code", tenant.Value, dimensionId);
        await using var reader = await cmd.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetBoolean(5)));
        return (IReadOnlyList<DimensionMemberView>)list;
    }, ct);
    public Task<IReadOnlyList<SubmissionUnitView>> ListSubmissionUnitsAsync(TenantId tenant, Guid actor, Guid? planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var list = new List<SubmissionUnitView>();
        await using var cmd = Cmd(c, "select u.id,u.plan_version_id,u.legal_entity_id,u.department_ref,u.name,u.state,u.row_version,u.approval_request_id from business_planning.submission_unit u where u.tenant_id=$1 and ($2::uuid is null or u.plan_version_id=$2) and (u.assigned_to=$3 or (u.assigned_to is null and u.created_by=$3) or exists(select 1 from platform.membership m join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id where m.tenant_id=u.tenant_id and m.identity_id=$3 and m.status='Active' and r.is_active and p.permission_code='planning.versions.approve' and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=u.legal_entity_id)))) and (u.plan_version_id is null or exists(select 1 from business_planning.plan_version v left join business_planning.scenario s on s.tenant_id=v.tenant_id and s.id=v.scenario_id where v.tenant_id=u.tenant_id and v.id=u.plan_version_id and (s.id is null or s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level in ('Read','Edit','Adopt'))))) order by u.id desc limit 500", tenant.Value, Db(planVersionId), actor);
        await using var reader = await cmd.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.GetString(4), reader.GetString(5), reader.GetInt64(6), reader.IsDBNull(7) ? null : reader.GetGuid(7)));
        return (IReadOnlyList<SubmissionUnitView>)list;
    }, ct);

    public Task<CalculationRunView> RecalculateAsync(TenantId tenant, Guid actor, Guid planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var run = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_calculation_run(tenant_id,id,plan_version_id,state,input_watermark) values($1,$2,'Running','planning-inputs')", token, tenant.Value, run, planVersionId);
        var drivers = new List<(Guid Entity, DateOnly Period, string Key, decimal Amount, string Currency)>();
        await using (var command = Cmd(c, "select legal_entity_id,period_start,driver_key,volume*price,currency_code from business_planning.revenue_plan_driver where tenant_id=$1 and plan_version_id=$2", tenant.Value, planVersionId))
        await using (var reader = await command.ExecuteReaderAsync(token)) { while (await reader.ReadAsync(token)) drivers.Add((reader.GetGuid(0), reader.GetFieldValue<DateOnly>(1), reader.GetString(2), reader.GetDecimal(3), reader.GetString(4).Trim())); }
        foreach (var driver in drivers)
        {
            using var document = JsonDocument.Parse("{}"); var signature = Signature(driver.Entity, driver.Period, "Revenue", document.RootElement); var coordinate = await Scalar<Guid?>(c, "select id from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 and legal_entity_id=$3 and period_start=$4 and metric_code='Revenue' and signature=$5", token, tenant.Value, planVersionId, driver.Entity, driver.Period, signature); var coordinateId = coordinate ?? Guid.CreateVersion7();
            if (coordinate is null) await Exec(c, "insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) values($1,$2,$3,$4,$5,'Revenue','{}'::jsonb,$6)", token, tenant.Value, coordinateId, planVersionId, driver.Entity, driver.Period, signature);
            await Exec(c, "insert into business_planning.planning_calculated_fact(tenant_id,id,coordinate_id,amount,currency_code,calculation_run_id,formula_code) values($1,$2,$3,$4,$5,$6,'Revenue.VolumeTimesPrice') on conflict(tenant_id,coordinate_id) do update set amount=excluded.amount,currency_code=excluded.currency_code,calculation_run_id=excluded.calculation_run_id,formula_code=excluded.formula_code", token, tenant.Value, Guid.CreateVersion7(), coordinateId, driver.Amount, driver.Currency, run);
            await Exec(c, "insert into business_planning.planning_calculation_trace(tenant_id,id,calculation_run_id,coordinate_id,formula_code,inputs,output_amount) values($1,$2,$3,$4,'Revenue.VolumeTimesPrice',$5::jsonb,$6)", token, tenant.Value, Guid.CreateVersion7(), run, coordinateId, Json(new { driver.Key, method = "volume*price" }), driver.Amount);
        }
        await Exec(c, "update business_planning.planning_calculation_run set state='Succeeded',completed_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, run); return new CalculationRunView(run, planVersionId, "Succeeded", drivers.Count, DateTimeOffset.UtcNow, null);
    }, ct);

    public Task<BudgetAvailabilityView> AvailabilityAsync(TenantId tenant, Guid bucketId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await using var command = Cmd(c, "select b.id,b.original_budget+b.revision_total+b.transfer_in-b.transfer_out,b.actual_total,b.commitment_total,b.precommitment_total,p.mode,p.threshold_percent from business_planning.budget_control_bucket b join business_planning.budget_control_policy p on p.tenant_id=b.tenant_id and p.id=b.policy_id where b.tenant_id=$1 and b.id=$2", tenant.Value, bucketId); await using var reader = await command.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) throw new PlanningException("planning.bucket_not_found"); var current = reader.GetDecimal(1); var actual = reader.GetDecimal(2); var bucketCommitment = reader.GetDecimal(3); var bucketPrecommitment = reader.GetDecimal(4); var mode = reader.GetString(5); var threshold = reader.GetDecimal(6); await reader.CloseAsync(); var ownerReconciled = await Scalar<bool>(c, "select exists(select 1 from business_planning.budget_control_owner_reconciliation where tenant_id=$1 and bucket_id=$2 and state='Succeeded' and discrepancy_amount=0)", token, tenant.Value, bucketId); var sourcePrecommitment = ownerReconciled ? 0m : await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Precommitment'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", token, tenant.Value, bucketId); var sourceCommitment = ownerReconciled ? 0m : await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Commitment'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", token, tenant.Value, bucketId); var manualReserved = await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Manual'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", token, tenant.Value, bucketId); var commitment = bucketCommitment + sourceCommitment; var precommitment = bucketPrecommitment + sourcePrecommitment; var available = current - actual - commitment - precommitment - manualReserved; return new BudgetAvailabilityView(bucketId, current, actual, commitment, precommitment, manualReserved, available, mode, current == 0 ? "Empty" : $"{(available / current * 100):0.##}%");
    }, ct);

    public async Task ReleaseReservationAsync(TenantId tenant, Guid actor, Guid id, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { var amount = await Scalar<decimal?>(c, "select amount from business_planning.budget_reservation where tenant_id=$1 and id=$2 and state='Reserved' for update", token, tenant.Value, id); if (amount is null) return null; if (await Scalar<Guid?>(c, "select bucket_id from business_planning.budget_reservation where tenant_id=$1 and id=$2", token, tenant.Value, id) is null) throw new PlanningException("planning.reservation_not_found"); await Exec(c, "update business_planning.budget_reservation set state='Released',released_at=now() where tenant_id=$1 and id=$2 and state='Reserved'", token, tenant.Value, id); return null; }, ct);

    public Task<ActualRefreshRunView> GetActualRefreshRunAsync(TenantId tenant, Guid id, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { await using var cmd = Cmd(c, "select id,state,mapping_version,source_watermark,started_at,completed_at,error_detail from business_planning.actual_refresh_run where tenant_id=$1 and id=$2", tenant.Value, id); await using var r = await cmd.ExecuteReaderAsync(token); if (!await r.ReadAsync(token)) throw new PlanningException("planning.actual_refresh_not_found"); return new ActualRefreshRunView(r.GetGuid(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetFieldValue<DateTimeOffset>(4), r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetString(6)); }, ct);
    public async Task AddCommentAsync(TenantId tenant, Guid actor, CommentRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) => { if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Length > 4000) throw new PlanningException("planning.comment_invalid"); await Exec(c, "insert into business_planning.planning_comment(tenant_id,id,plan_version_id,coordinate_id,body,created_by) values($1,$2,$3,$4,$5,$6)", token, tenant.Value, Guid.CreateVersion7(), request.PlanVersionId, Db(request.CoordinateId), request.Body.Trim(), actor); return null; }, ct);

    public Task<DimensionView> CreateDimensionAsync(TenantId tenant, Guid actor, CreateDimensionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name)) throw new PlanningException("planning.dimension_invalid");
        await EnsureDraftModelVersion(c, tenant.Value, request.ModelVersionId, token);
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_dimension(tenant_id,id,model_version_id,code,name,member_kind,required) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, request.ModelVersionId, request.Code.Trim(), request.Name.Trim(), request.MemberKind.Trim(), request.Required);
        await Audit(c, tenant.Value, actor, "dimension_created", id, token);
        return new DimensionView(id, request.ModelVersionId, request.Code.Trim(), request.Name.Trim(), request.MemberKind.Trim(), request.Required, true);
    }, ct);

    public Task<DimensionMemberView> AddDimensionMemberAsync(TenantId tenant, Guid actor, Guid dimensionId, CreateDimensionMemberRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var modelVersion = await Scalar<Guid?>(c, "select model_version_id from business_planning.planning_dimension where tenant_id=$1 and id=$2", token, tenant.Value, dimensionId) ?? throw new PlanningException("planning.dimension_not_found");
        await EnsureDraftModelVersion(c, tenant.Value, modelVersion, token);
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name)) throw new PlanningException("planning.dimension_member_invalid");
        if (await Scalar<Guid?>(c, "select id from business_planning.planning_dimension where tenant_id=$1 and id=$2 and active", token, tenant.Value, dimensionId) is null) throw new PlanningException("planning.dimension_not_found");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_dimension_member(tenant_id,id,dimension_id,member_code,display_name,parent_code,source_reference) values($1,$2,$3,$4,$5,$6,$7)", token, tenant.Value, id, dimensionId, request.Code.Trim(), request.Name.Trim(), Db(request.ParentCode), Db(request.SourceReference));
        await Audit(c, tenant.Value, actor, "dimension_member_created", id, token);
        return new DimensionMemberView(id, dimensionId, request.Code.Trim(), request.Name.Trim(), request.ParentCode, true);
    }, ct);

    public Task<Guid> AddDimensionMappingAsync(TenantId tenant, Guid actor, CreateDimensionMappingRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.MappingVersion) || string.IsNullOrWhiteSpace(request.SourceKey)) throw new PlanningException("planning.mapping_invalid");
        var modelVersion = await Scalar<Guid?>(c, "select d.model_version_id from business_planning.planning_dimension d where d.tenant_id=$1 and d.id=$2", token, tenant.Value, request.DimensionId) ?? throw new PlanningException("planning.dimension_not_found");
        await EnsureDraftModelVersion(c, tenant.Value, modelVersion, token);
        var memberValid = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_dimension_member m join business_planning.planning_dimension d on d.tenant_id=m.tenant_id and d.id=m.dimension_id where m.tenant_id=$1 and m.id=$2 and m.dimension_id=$3 and m.active and d.active)", token, tenant.Value, request.MemberId, request.DimensionId);
        if (!memberValid) throw new PlanningException("planning.dimension_member_invalid");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_dimension_mapping(tenant_id,id,dimension_id,member_id,mapping_version,source_module,source_type,source_key,effective_from,effective_to) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)", token, tenant.Value, id, request.DimensionId, request.MemberId, request.MappingVersion.Trim(), request.SourceModule.Trim(), request.SourceType.Trim(), request.SourceKey.Trim(), Db(request.EffectiveFrom), Db(request.EffectiveTo));
        await Audit(c, tenant.Value, actor, "dimension_mapping_created", id, token);
        return id;
    }, ct);

    public Task<MetricMappingView> CreateMetricMappingAsync(TenantId tenant, Guid actor, CreateMetricMappingRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.MappingVersion) || string.IsNullOrWhiteSpace(request.SourceModule) ||
            string.IsNullOrWhiteSpace(request.SourceType) || string.IsNullOrWhiteSpace(request.SourceKey) ||
            string.IsNullOrWhiteSpace(request.TargetMetricCode) || request.EffectiveTo < request.EffectiveFrom)
            throw new PlanningException("planning.mapping_invalid");
        var metricExists = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_metric where tenant_id=$1 and code=$2 and active)", token, tenant.Value, request.TargetMetricCode.Trim());
        if (!metricExists) throw new PlanningException("planning.metric_not_found");
        var sourceOwner = string.Equals(request.SourceType.Trim(), "FinancialRole", StringComparison.OrdinalIgnoreCase) && (ownerSources is null || !ownerSources.Any(x => string.Equals(x.SourceModule, request.SourceModule.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (sourceOwner) throw new PlanningException("planning.source_owner_not_registered");
        var conflict = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_metric_mapping where tenant_id=$1 and mapping_version=$2 and source_module=$3 and source_type=$4 and source_key=$5 and state <> 'Retired' and target_metric_code <> $6 and (legal_entity_id is not distinct from $7) and (effective_to is null or $8::date is null or effective_to >= $8) and (effective_from is null or $9::date is null or effective_from <= $9))", token, tenant.Value, request.MappingVersion.Trim(), request.SourceModule.Trim(), request.SourceType.Trim(), request.SourceKey.Trim(), request.TargetMetricCode.Trim(), Db(request.LegalEntityId), Db(request.EffectiveFrom), Db(request.EffectiveTo));
        if (conflict) throw new PlanningException("planning.mapping_conflict");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_metric_mapping(tenant_id,id,mapping_version,source_module,source_type,source_key,target_metric_code,legal_entity_id,effective_from,effective_to,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, id, request.MappingVersion.Trim(), request.SourceModule.Trim(), request.SourceType.Trim(), request.SourceKey.Trim(), request.TargetMetricCode.Trim(), Db(request.LegalEntityId), Db(request.EffectiveFrom), Db(request.EffectiveTo), actor);
        await Audit(c, tenant.Value, actor, "metric_mapping_created", id, token);
        return new MetricMappingView(id, request.MappingVersion.Trim(), request.SourceModule.Trim(), request.SourceType.Trim(), request.SourceKey.Trim(), request.TargetMetricCode.Trim(), request.LegalEntityId, "Draft");
    }, ct);

    public Task<MetricMappingView> AdvanceMetricMappingAsync(TenantId tenant, Guid actor, Guid id, string action, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var current = await Scalar<string>(c, "select state from business_planning.planning_metric_mapping where tenant_id=$1 and id=$2 for update", token, tenant.Value, id) ?? throw new PlanningException("planning.mapping_not_found");
        var next = action.ToLowerInvariant() switch { "publish" when current == "Draft" => "Published", "retire" when current == "Published" => "Retired", _ => throw new PlanningException("planning.mapping_transition_invalid") };
        await Exec(c, "update business_planning.planning_metric_mapping set state=$3,published_at=case when $3='Published' then now() else published_at end where tenant_id=$1 and id=$2", token, tenant.Value, id, next); await Audit(c, tenant.Value, actor, "metric_mapping_" + action, id, token);
        await using var command = Cmd(c, "select id,mapping_version,source_module,source_type,source_key,target_metric_code,legal_entity_id,state from business_planning.planning_metric_mapping where tenant_id=$1 and id=$2", tenant.Value, id);
        await using var reader = await command.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) throw new PlanningException("planning.mapping_not_found");
        return new MetricMappingView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.GetString(7));
    }, ct);

    public Task<FormulaView> CreateFormulaAsync(TenantId tenant, Guid actor, CreateFormulaRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await EnsureDraftModelVersion(c, tenant.Value, request.ModelVersionId, token);
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Expression) || request.Expression.Length > 1000 || request.Expression.Any(ch => !(char.IsLetterOrDigit(ch) || " _+-*/().,".Contains(ch)))) throw new PlanningException("planning.formula_invalid");
        var graph = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase);
        await using (var existing = Cmd(c, "select f.code,d.dependency_code from business_planning.planning_formula f left join business_planning.planning_formula_dependency d on d.tenant_id=f.tenant_id and d.formula_id=f.id where f.tenant_id=$1 and f.model_version_id=$2 and f.active", tenant.Value, request.ModelVersionId))
        await using (var reader = await existing.ExecuteReaderAsync(token)) { while (await reader.ReadAsync(token)) { var code = reader.GetString(0); var dep = reader.IsDBNull(1) ? null : reader.GetString(1); if (!graph.ContainsKey(code)) graph[code] = new List<string>(); if (dep is not null) ((List<string>)graph[code]).Add(dep); } }
        graph[request.Code.Trim()] = request.Dependencies.Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        PlanningFormulaEngine.EnsureAcyclic(graph);
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.planning_formula(tenant_id,id,model_version_id,code,expression,output_metric_code) values($1,$2,$3,$4,$5,$6)", token, tenant.Value, id, request.ModelVersionId, request.Code.Trim(), request.Expression.Trim(), request.OutputMetricCode.Trim());
        foreach (var dependency in graph[request.Code.Trim()]) await Exec(c, "insert into business_planning.planning_formula_dependency(tenant_id,id,formula_id,dependency_code) values($1,$2,$3,$4)", token, tenant.Value, Guid.CreateVersion7(), id, dependency);
        await Audit(c, tenant.Value, actor, "formula_created", id, token);
        return new FormulaView(id, request.ModelVersionId, request.Code.Trim(), request.Expression.Trim(), request.OutputMetricCode.Trim(), graph[request.Code.Trim()].ToArray(), true);
    }, ct);

    public Task<SubmissionUnitView> CreateSubmissionUnitAsync(TenantId tenant, Guid actor, CreateSubmissionUnitRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.CoordinateIds is { Count: > 5000 }) throw new PlanningException("planning.submission_invalid");
        var version = await ReadVersionState(c, tenant.Value, request.PlanVersionId, token) ?? throw new PlanningException("planning.version_not_found");
        if (version.State != "Draft") throw new PlanningException("planning.version_immutable");
        var id = Guid.CreateVersion7();
        await Exec(c, "insert into business_planning.submission_unit(tenant_id,id,plan_version_id,legal_entity_id,department_ref,name,assigned_to,created_by) values($1,$2,$3,$4,$5,$6,$7,$8)", token, tenant.Value, id, request.PlanVersionId, request.LegalEntityId, Db(request.DepartmentRef), request.Name.Trim(), Db(request.AssignedTo), actor);
        foreach (var coordinateId in request.CoordinateIds ?? [])
        {
            var valid = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_coordinate where tenant_id=$1 and id=$2 and plan_version_id=$3 and legal_entity_id=$4)", token, tenant.Value, coordinateId, request.PlanVersionId, request.LegalEntityId);
            if (!valid) throw new PlanningException("planning.submission_coordinate_invalid");
            await Exec(c, "insert into business_planning.submission_unit_coordinate(tenant_id,id,submission_unit_id,coordinate_id) values($1,$2,$3,$4) on conflict do nothing", token, tenant.Value, Guid.CreateVersion7(), id, coordinateId);
        }
        await Audit(c, tenant.Value, actor, "submission_created", id, token);
        return new SubmissionUnitView(id, request.PlanVersionId, request.LegalEntityId, request.DepartmentRef, request.Name.Trim(), "Draft", 1);
    }, ct);

    public async Task AttachSubmissionCoordinatesAsync(TenantId tenant, Guid actor, Guid id, SubmissionCoordinateRequest request, CancellationToken ct) => await coordinator.ExecuteAsync<object?>(tenant, async (c, token) =>
    {
        if (request.CoordinateIds.Count == 0 || request.CoordinateIds.Count > 5000) throw new PlanningException("planning.submission_coordinate_invalid");
        var submission = await ReadSubmission(c, tenant.Value, id, token) ?? throw new PlanningException("planning.submission_not_found");
        await EnsureSubmissionActor(c, tenant.Value, actor, id, token);
        if (submission.State is not ("Draft" or "Returned")) throw new PlanningException("planning.submission_scope_locked");
        foreach (var coordinateId in request.CoordinateIds)
        {
            var valid = await Scalar<bool>(c, "select exists(select 1 from business_planning.planning_coordinate where tenant_id=$1 and id=$2 and plan_version_id=$3 and legal_entity_id=$4)", token, tenant.Value, coordinateId, submission.PlanVersionId, submission.LegalEntityId);
            if (!valid) throw new PlanningException("planning.submission_coordinate_invalid");
            await Exec(c, "insert into business_planning.submission_unit_coordinate(tenant_id,id,submission_unit_id,coordinate_id) values($1,$2,$3,$4) on conflict do nothing", token, tenant.Value, Guid.CreateVersion7(), id, coordinateId);
        }
        await Audit(c, tenant.Value, actor, "submission_scope_attached", id, token); return null;
    }, ct);

    public Task<SubmissionUnitView> AdvanceSubmissionAsync(TenantId tenant, Guid actor, Guid id, SubmissionTransitionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await EnsureSubmissionActor(c, tenant.Value, actor, id, token);
        var current = await Scalar<string>(c, "select state from business_planning.submission_unit where tenant_id=$1 and id=$2 for update", token, tenant.Value, id) ?? throw new PlanningException("planning.submission_not_found");
        var action = request.Action.Trim().ToLowerInvariant();
        var next = action switch { "submit" when current is "Draft" or "Returned" => "Submitted", "return" when current == "Submitted" => "Returned", "approve" when current == "Submitted" => throw new PlanningException("planning.submission_approval_required"), "lock" when current == "Approved" => "Locked", _ => throw new PlanningException("planning.submission_transition_invalid") };
        await Exec(c, "update business_planning.submission_unit set state=$3,row_version=row_version+1,submitted_by=case when $3='Submitted' then $4 else submitted_by end,returned_by=case when $3='Returned' then $4 else returned_by end,approved_at=case when $3 in ('Approved','Locked') then now() else approved_at end where tenant_id=$1 and id=$2", token, tenant.Value, id, next, actor);
        await Audit(c, tenant.Value, actor, "submission_" + action, id, token);
        return await ReadSubmission(c, tenant.Value, id, token) ?? throw new PlanningException("planning.submission_not_found");
    }, ct);

    public async Task<SubmissionUnitView> RequestSubmissionApprovalAsync(TenantId tenant, Guid actor, Guid membershipId, Guid id, CancellationToken ct)
    {
        if (approvals is null) throw new PlanningException("planning.approvals_unavailable");
        var seed = await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            var submission = await ReadSubmission(c, tenant.Value, id, token) ?? throw new PlanningException("planning.submission_not_found");
            if (submission.State != "Submitted") throw new PlanningException("planning.submission_transition_invalid");
            await EnsureSubmissionActor(c, tenant.Value, actor, id, token);
            return submission;
        }, ct);
        var approval = await approvals.RequestAsync(tenant, actor, membershipId, seed.LegalEntityId, "planning", "submission_unit", id, seed.RowVersion, null, "Department planning submission", "planning.versions.submit", ct);
        return await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            await Exec(c, "update business_planning.submission_unit set approval_request_id=$3 where tenant_id=$1 and id=$2 and state='Submitted' and row_version=$4", token, tenant.Value, id, approval.Id, seed.RowVersion);
            return await ReadSubmission(c, tenant.Value, id, token) ?? throw new PlanningException("planning.submission_not_found");
        }, ct);
    }

    public async Task<SubmissionUnitView> SubmitSubmissionAsync(TenantId tenant, Guid actor, Guid membershipId, Guid id, string? reason, CancellationToken ct)
    {
        await AdvanceSubmissionAsync(tenant, actor, id, new SubmissionTransitionRequest("submit", reason), ct);
        return await RequestSubmissionApprovalAsync(tenant, actor, membershipId, id, ct);
    }

    public async Task<SubmissionUnitView> ApproveSubmissionAsync(TenantId tenant, Guid actor, Guid membershipId, Guid id, string? reason, CancellationToken ct)
    {
        if (approvals is null) throw new PlanningException("planning.approvals_unavailable");
        var approvalId = await coordinator.ExecuteAsync(tenant, (c, token) => Scalar<Guid?>(c, "select approval_request_id from business_planning.submission_unit where tenant_id=$1 and id=$2 and state='Submitted'", token, tenant.Value, id), ct) ?? throw new PlanningException("planning.submission_approval_required");
        PlatformApprovalRequestResult approval;
        try { approval = await approvals.DecideAsync(tenant, actor, membershipId, approvalId, "Approved", reason, ct); }
        catch { throw new PlanningException("planning.submission_approval_failed"); }
        if (approval.OwnerModule != "planning" || approval.OwnerEntityType != "submission_unit" || approval.OwnerEntityId != id || approval.State != "Approved") throw new PlanningException("planning.submission_scope_invalid");
        return await coordinator.ExecuteAsync(tenant, async (c, token) =>
        {
            var current = await Scalar<string>(c, "select state from business_planning.submission_unit where tenant_id=$1 and id=$2 for update", token, tenant.Value, id) ?? throw new PlanningException("planning.submission_not_found");
            if (current != "Submitted") throw new PlanningException("planning.submission_transition_invalid");
            await Exec(c, "update business_planning.submission_unit set state='Approved',approved_by=$3,approved_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and approval_request_id=$4 and state='Submitted'", token, tenant.Value, id, actor, approvalId);
            await Audit(c, tenant.Value, actor, "submission_approved", id, token);
            return await ReadSubmission(c, tenant.Value, id, token) ?? throw new PlanningException("planning.submission_not_found");
        }, ct);
    }

    public Task<IReadOnlyList<SpreadCellView>> SpreadAsync(TenantId tenant, Guid actor, SpreadRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (request.Total < 0 || request.TargetPeriods.Count == 0 || request.TargetPeriods.Count > 240) throw new PlanningException("planning.spread_invalid");
        var version = await ReadVersionState(c, tenant.Value, request.PlanVersionId, token) ?? throw new PlanningException("planning.version_not_found");
        if (version.State != "Draft") throw new PlanningException("planning.version_immutable");
        var weights = request.Weights is { Count: > 0 } ? request.Weights.ToArray() : Enumerable.Repeat(1m, request.TargetPeriods.Count).ToArray();
        if (weights.Length != request.TargetPeriods.Count || weights.Any(w => w < 0) || weights.Sum() <= 0) throw new PlanningException("planning.spread_weights_invalid");
        var values = new List<SpreadCellView>(); var amounts = PlanningFormulaEngine.AllocateExact(request.Total, weights);
        for (var i = 0; i < request.TargetPeriods.Count; i++) values.Add(new(request.TargetPeriods[i], amounts[i], weights[i]));
        var rule = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_spread_rule(tenant_id,id,plan_version_id,method,target_periods,weights,source_total,created_by) values($1,$2,$3,$4,$5::jsonb,$6::jsonb,$7,$8)", token, tenant.Value, rule, request.PlanVersionId, request.Method, JsonSerializer.Serialize(request.TargetPeriods), JsonSerializer.Serialize(weights), request.Total, actor);
        foreach (var cell in values) { var signature = Signature(request.LegalEntityId, cell.PeriodStart, request.MetricCode, request.DimensionKey); var coordinate = await Scalar<Guid?>(c, "select id from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2 and legal_entity_id=$3 and period_start=$4 and metric_code=$5 and signature=$6", token, tenant.Value, request.PlanVersionId, request.LegalEntityId, cell.PeriodStart, request.MetricCode, signature) ?? Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) values($1,$2,$3,$4,$5,$6,$7::jsonb,$8) on conflict (tenant_id,plan_version_id,legal_entity_id,period_start,metric_code,signature) do nothing", token, tenant.Value, coordinate, request.PlanVersionId, request.LegalEntityId, cell.PeriodStart, request.MetricCode, Json(request.DimensionKey), signature); await Exec(c, "insert into business_planning.planning_input_fact(tenant_id,id,coordinate_id,amount,currency_code,value_kind,source_label,explicit_zero,updated_by) values($1,$2,$3,$4,$5,'Input',$6,false,$7) on conflict(tenant_id,coordinate_id) do update set amount=excluded.amount,updated_by=excluded.updated_by,updated_at=now()", token, tenant.Value, Guid.CreateVersion7(), coordinate, cell.Amount, request.CurrencyCode.Trim().ToUpperInvariant(), "Spread:" + request.Method, actor); }
        await Audit(c, tenant.Value, actor, "spread_applied", rule, token); return (IReadOnlyList<SpreadCellView>)values;
    }, ct);

    public Task<IReadOnlyList<AllocationResultView>> AllocateAsync(TenantId tenant, Guid actor, AllocationRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (request.SourceAmount < 0 || request.Targets.Count == 0 || request.Targets.Any(x => x.Weight < 0) || request.Targets.Sum(x => x.Weight) <= 0) throw new PlanningException("planning.allocation_invalid");
        var version = await ReadVersionState(c, tenant.Value, request.PlanVersionId, token) ?? throw new PlanningException("planning.version_not_found");
        if (version.State != "Draft") throw new PlanningException("planning.version_immutable");
        var rule = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_allocation_rule(tenant_id,id,plan_version_id,rule_code,metric_code,driver_type,definition,created_by) values($1,$2,$3,$4,$5,'Manual',$6::jsonb,$7)", token, tenant.Value, rule, request.PlanVersionId, request.RuleCode.Trim(), request.MetricCode.Trim(), JsonSerializer.Serialize(request.Targets), actor); var totalWeight = request.Targets.Sum(x => x.Weight); var amounts = PlanningFormulaEngine.AllocateExact(request.SourceAmount, request.Targets.Select(x => x.Weight).ToArray()); var result = new List<AllocationResultView>();
        for (var i = 0; i < request.Targets.Count; i++) { var target = request.Targets[i]; var amount = amounts[i]; var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.planning_allocation_result(tenant_id,id,rule_id,plan_version_id,period_start,legal_entity_id,department_ref,dimension_key,source_amount,weight,amount) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9,$10,$11)", token, tenant.Value, id, rule, request.PlanVersionId, request.PeriodStart, target.LegalEntityId, Db(target.DepartmentRef), Json(target.DimensionKey), request.SourceAmount, target.Weight / totalWeight, amount); result.Add(new(id, request.PlanVersionId, request.PeriodStart, target.LegalEntityId, target.DepartmentRef, amount, target.Weight / totalWeight, request.RuleCode.Trim())); }
        await Audit(c, tenant.Value, actor, "allocation_applied", rule, token); return (IReadOnlyList<AllocationResultView>)result;
    }, ct);

    public Task<IReadOnlyList<StatementLineView>> QueryStatementAsync(TenantId tenant, StatementRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var rows = new Dictionary<(DateOnly Period, string Metric), decimal>();
        await using var cmd = Cmd(c, "select c.period_start,c.metric_code,coalesce(cf.amount,0)+coalesce(i.amount,0) from business_planning.planning_coordinate c left join business_planning.planning_input_fact i on i.tenant_id=c.tenant_id and i.coordinate_id=c.id left join business_planning.planning_calculated_fact cf on cf.tenant_id=c.tenant_id and cf.coordinate_id=c.id where c.tenant_id=$1 and c.plan_version_id=$2 and c.legal_entity_id=$3 and c.period_start between $4 and $5", tenant.Value, request.PlanVersionId, request.LegalEntityId, request.From, request.To); await using var reader = await cmd.ExecuteReaderAsync(token); while (await reader.ReadAsync(token)) rows[(reader.GetFieldValue<DateOnly>(0), reader.GetString(1))] = reader.GetDecimal(2);
        var result = new List<StatementLineView>(); foreach (var period in rows.Keys.Select(x => x.Period).Distinct().OrderBy(x => x)) { decimal Get(string metric) => rows.TryGetValue((period, metric), out var value) ? value : 0m; var revenue = Get("Revenue"); var cogs = Get("Cogs"); var opex = Get("Opex"); if (request.StatementType.Equals("P&L", StringComparison.OrdinalIgnoreCase) || request.StatementType.Equals("IncomeStatement", StringComparison.OrdinalIgnoreCase)) { result.Add(new("P&L", "Revenue", period, revenue, revenue, "planning_input_or_calculated_fact", true)); result.Add(new("P&L", "Cogs", period, cogs, cogs, "planning_input_or_calculated_fact", true)); result.Add(new("P&L", "Opex", period, opex, opex, "planning_input_or_calculated_fact", true)); result.Add(new("P&L", "NetIncome", period, revenue - cogs - opex, revenue - cogs - opex, "Revenue-Cogs-Opex", true)); } else if (request.StatementType.Equals("CashFlow", StringComparison.OrdinalIgnoreCase)) result.Add(new("CashFlow", "OperatingCashFlow", period, revenue - cogs - opex, revenue - cogs - opex, "P&L proxy; working-capital detail required", true)); }
        return (IReadOnlyList<StatementLineView>)result;
    }, ct);

    public Task<ForecastAccuracyView> CalculateAccuracyAsync(TenantId tenant, AccuracyRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        if (request.From > request.To || string.IsNullOrWhiteSpace(request.MetricCode)) throw new PlanningException("planning.accuracy_request_invalid");
        if (!await Scalar<bool>(c, "select exists(select 1 from business_planning.plan_version where tenant_id=$1 and id=$2)", token, tenant.Value, request.ForecastVersionId) || !await Scalar<bool>(c, "select exists(select 1 from business_planning.plan_version where tenant_id=$1 and id=$2)", token, tenant.Value, request.ActualVersionId))
            throw new PlanningException("planning.version_not_found");
        var forecast = await Scalar<decimal>(c, "select coalesce(sum(coalesce(cf.amount,i.amount)),0) from business_planning.planning_coordinate c left join business_planning.planning_input_fact i on i.tenant_id=c.tenant_id and i.coordinate_id=c.id left join business_planning.planning_calculated_fact cf on cf.tenant_id=c.tenant_id and cf.coordinate_id=c.id where c.tenant_id=$1 and c.plan_version_id=$2 and c.metric_code=$3 and c.period_start between $4 and $5", token, tenant.Value, request.ForecastVersionId, request.MetricCode, request.From, request.To);
        var actual = await Scalar<decimal>(c, "select coalesce(sum(a.amount),0) from business_planning.planning_coordinate c join business_planning.planning_actual_snapshot_fact a on a.tenant_id=c.tenant_id and a.coordinate_id=c.id and a.snapshot_id=coalesce((select v.actual_snapshot_id from business_planning.plan_version v where v.tenant_id=c.tenant_id and v.id=$2),(select s.id from business_planning.planning_actual_snapshot s where s.tenant_id=c.tenant_id and s.plan_version_id=$2 and s.state='Published' order by s.created_at desc,s.id desc limit 1)) where c.tenant_id=$1 and c.plan_version_id=$2 and c.metric_code=$3 and c.period_start between $4 and $5", token, tenant.Value, request.ActualVersionId, request.MetricCode, request.From, request.To); var absolute = Math.Abs(forecast - actual); var percentage = actual == 0 ? 0 : absolute / Math.Abs(actual) * 100; var bias = forecast - actual; var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.forecast_accuracy_projection(tenant_id,id,forecast_version_id,actual_version_id,metric_code,from_period,to_period,forecast_total,actual_total,absolute_error,percentage_error,bias) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12) on conflict(tenant_id,forecast_version_id,actual_version_id,metric_code,from_period,to_period) do update set forecast_total=excluded.forecast_total,actual_total=excluded.actual_total,absolute_error=excluded.absolute_error,percentage_error=excluded.percentage_error,bias=excluded.bias,calculated_at=now()", token, tenant.Value, id, request.ForecastVersionId, request.ActualVersionId, request.MetricCode, request.From, request.To, forecast, actual, absolute, percentage, bias); return new ForecastAccuracyView(request.ForecastVersionId, request.ActualVersionId, request.MetricCode, forecast, actual, absolute, percentage, bias);
    }, ct);

    public Task<ScenarioView> ShareScenarioAsync(TenantId tenant, Guid actor, Guid id, Guid userId, string accessLevel, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { if (accessLevel is not ("Read" or "Edit" or "Adopt") || userId == Guid.Empty) throw new PlanningException("planning.scenario_access_invalid"); await EnsureScenarioAccess(c, tenant.Value, id, actor, "Owner", token); var targetExists = await Scalar<bool>(c, "select exists(select 1 from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id where i.tenant_id=$1 and i.id=$2 and i.status='Active' and m.status='Active')", token, tenant.Value, userId); if (!targetExists) throw new PlanningException("planning.scenario_user_not_found"); await Exec(c, "insert into business_planning.scenario_access(tenant_id,id,scenario_id,user_id,access_level,created_by) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,scenario_id,user_id) do update set access_level=excluded.access_level", token, tenant.Value, Guid.CreateVersion7(), id, userId, accessLevel, actor); await Exec(c, "update business_planning.scenario set visibility='Shared',state=case when state='Draft' then 'Shared' else state end where tenant_id=$1 and id=$2", token, tenant.Value, id); return await ReadScenario(c, tenant.Value, id, token) ?? throw new PlanningException("planning.scenario_not_found"); }, ct);

    public Task<PlanVersionView> AdoptScenarioAsync(TenantId tenant, Guid actor, Guid scenarioId, ScenarioAdoptRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { await EnsureScenarioAccess(c, tenant.Value, scenarioId, actor, "Adopt", token); await using var cmd = Cmd(c, "select base_version_id from business_planning.scenario where tenant_id=$1 and id=$2", tenant.Value, scenarioId); var baseVersion = await cmd.ExecuteScalarAsync(token); if (baseVersion is null or DBNull) throw new PlanningException("planning.scenario_base_required"); var baseId = (Guid)baseVersion; await using var source = Cmd(c, "select cycle_id,model_version_id,actual_cutoff from business_planning.plan_version where tenant_id=$1 and id=$2", tenant.Value, baseId); await using var reader = await source.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) throw new PlanningException("planning.version_not_found"); var cycle = reader.GetGuid(0); var model = reader.GetGuid(1); var cutoff = request.ActualCutoff ?? (reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2)); await reader.CloseAsync(); var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.plan_version(tenant_id,id,cycle_id,model_version_id,name,version_kind,state,scenario_id,actual_cutoff,baseline_version_id,created_by) values($1,$2,$3,$4,$5,$6,'Draft',$7,$8,$9,$10)", token, tenant.Value, id, cycle, model, string.IsNullOrWhiteSpace(request.Name) ? "Adopted scenario" : request.Name.Trim(), request.VersionKind is "Budget" or "Forecast" or "Target" or "Scenario" ? request.VersionKind : "Forecast", scenarioId, Db(cutoff), baseId, actor); await Exec(c, "insert into business_planning.planning_coordinate(tenant_id,id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,signature) select tenant_id,gen_random_uuid(),$3,legal_entity_id,period_start,metric_code,dimension_key,signature||':adopt:'||$3::text from business_planning.planning_coordinate where tenant_id=$1 and plan_version_id=$2", token, tenant.Value, baseId, id); await Exec(c, "insert into business_planning.planning_input_fact(tenant_id,id,coordinate_id,amount,currency_code,value_kind,source_label,explicit_zero,source_watermark,updated_by) select f.tenant_id,gen_random_uuid(),c2.id,f.amount,f.currency_code,f.value_kind,f.source_label,f.explicit_zero,f.source_watermark,$4 from business_planning.planning_input_fact f join business_planning.planning_coordinate c1 on c1.tenant_id=f.tenant_id and c1.id=f.coordinate_id join business_planning.planning_coordinate c2 on c2.tenant_id=c1.tenant_id and c2.plan_version_id=$3 and c2.signature=c1.signature||':adopt:'||$3::text where f.tenant_id=$1 and c1.plan_version_id=$2", token, tenant.Value, baseId, id, actor); await Exec(c, "insert into business_planning.planning_assumption(tenant_id,id,plan_version_id,code,name,unit,description) select tenant_id,gen_random_uuid(),$3,code,name,unit,description from business_planning.planning_assumption where tenant_id=$1 and plan_version_id=$2", token, tenant.Value, baseId, id); await Exec(c, "insert into business_planning.planning_assumption_value(tenant_id,id,assumption_id,period_start,value,source) select v.tenant_id,gen_random_uuid(),a2.id,v.period_start,v.value,v.source from business_planning.planning_assumption_value v join business_planning.planning_assumption a1 on a1.tenant_id=v.tenant_id and a1.id=v.assumption_id join business_planning.planning_assumption a2 on a2.tenant_id=a1.tenant_id and a2.plan_version_id=$3 and a2.code=a1.code where v.tenant_id=$1 and a1.plan_version_id=$2", token, tenant.Value, baseId, id); await Exec(c, "update business_planning.scenario set state='Adopted' where tenant_id=$1 and id=$2", token, tenant.Value, scenarioId); await Audit(c, tenant.Value, actor, "scenario_adopted", scenarioId, token); return await GetPlanVersion(c, tenant.Value, id, token) ?? throw new PlanningException("planning.version_not_found"); }, ct);

    public Task<IReadOnlyList<AssumptionView>> ListAssumptionsAsync(TenantId tenant, Guid planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var list = new List<AssumptionView>(); await using var cmd = Cmd(c, "select id,plan_version_id,code,name,unit,description from business_planning.planning_assumption where tenant_id=$1 and plan_version_id=$2 order by code", tenant.Value, planVersionId); await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5))); return (IReadOnlyList<AssumptionView>)list; }, ct);

    public Task<IReadOnlyList<CompareVersionView>> CompareVersionsAsync(TenantId tenant, Guid versionId, CompareVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var left = new Dictionary<(Guid Entity, DateOnly Period, string Metric), decimal>(); var right = new Dictionary<(Guid Entity, DateOnly Period, string Metric), decimal>(); await LoadAmounts(c, tenant.Value, versionId, request, left, token); await LoadAmounts(c, tenant.Value, request.OtherVersionId, request, right, token); var keys = left.Keys.Union(right.Keys).OrderBy(x => x.Period).ThenBy(x => x.Metric); return (IReadOnlyList<CompareVersionView>)keys.Select(k => new CompareVersionView(k.Entity, k.Period, k.Metric, left.GetValueOrDefault(k), right.GetValueOrDefault(k), right.GetValueOrDefault(k) - left.GetValueOrDefault(k))).ToArray(); }, ct);

    public Task<BudgetAvailabilityView> AdjustReservationAsync(TenantId tenant, Guid actor, Guid id, AdjustReservationRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { if (request.Amount <= 0) throw new PlanningException("planning.amount_invalid"); var bucket = await Scalar<Guid?>(c, "select bucket_id from business_planning.budget_reservation where tenant_id=$1 and id=$2 and state='Reserved' for update", token, tenant.Value, id) ?? throw new PlanningException("planning.reservation_not_found"); var current = await Scalar<decimal>(c, "select amount from business_planning.budget_reservation where tenant_id=$1 and id=$2", token, tenant.Value, id); var delta = request.Amount - current; var available = await Scalar<decimal>(c, "select (b.original_budget+b.revision_total+b.transfer_in-b.transfer_out)-b.actual_total-b.commitment_total-b.precommitment_total-coalesce((select sum(r.amount) from business_planning.budget_reservation r where r.tenant_id=b.tenant_id and r.bucket_id=b.id and r.state='Reserved' and r.id<>$2),0) from business_planning.budget_control_bucket b where b.tenant_id=$1 and b.id=$3", token, tenant.Value, id, bucket); if (delta > 0 && available < delta) throw new PlanningException("planning.budget_insufficient"); await Exec(c, "update business_planning.budget_reservation set amount=$3 where tenant_id=$1 and id=$2 and state='Reserved'", token, tenant.Value, id, request.Amount); await Audit(c, tenant.Value, actor, "reservation_adjusted", id, token); return await AvailabilityAsyncInTransaction(c, tenant.Value, bucket, token); }, ct);

    public Task<IReadOnlyList<WorkforcePlanView>> ImportWorkforceAsync(TenantId tenant, Guid actor, IReadOnlyList<WorkforcePlanRequest> requests, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { if (requests.Count == 0 || requests.Count > 5000) throw new PlanningException("planning.workforce_import_invalid"); var result = new List<WorkforcePlanView>(); foreach (var request in requests) { var id = Guid.CreateVersion7(); await Exec(c, "insert into business_planning.workforce_plan_line(tenant_id,id,plan_version_id,legal_entity_id,department_ref,role_code,period_start,fte,average_cost,currency_code,source) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'Imported')", token, tenant.Value, id, request.PlanVersionId, request.LegalEntityId, Db(request.DepartmentRef), Db(request.RoleCode), request.PeriodStart, request.Fte, request.AverageCost, request.CurrencyCode.Trim().ToUpperInvariant()); result.Add(new WorkforcePlanView(id, request.PlanVersionId, request.LegalEntityId, request.DepartmentRef, request.RoleCode, request.PeriodStart, request.Fte, request.AverageCost, request.CurrencyCode.Trim().ToUpperInvariant(), "Imported")); } await Audit(c, tenant.Value, actor, "workforce_baseline_imported", result[0].Id, token); return (IReadOnlyList<WorkforcePlanView>)result; }, ct);

    public Task<IReadOnlyList<WorkforceCostImpactView>> WorkforceCostImpactAsync(TenantId tenant, Guid planVersionId, DateOnly? from, DateOnly? to, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var list = new List<WorkforceCostImpactView>(); await using var cmd = Cmd(c, "select plan_version_id,period_start,sum(fte),sum(fte*average_cost) from business_planning.workforce_plan_line where tenant_id=$1 and plan_version_id=$2 and ($3::date is null or period_start >= $3) and ($4::date is null or period_start <= $4) group by plan_version_id,period_start order by period_start", tenant.Value, planVersionId, Db(from), Db(to)); await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) list.Add(new(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), r.GetDecimal(2), r.GetDecimal(3))); return (IReadOnlyList<WorkforceCostImpactView>)list; }, ct);

    public Task<IReadOnlyList<CapexPlanView>> ListCapexAsync(TenantId tenant, Guid planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var list = new List<CapexPlanView>(); await using var cmd = Cmd(c, "select id,plan_version_id,legal_entity_id,name,category,planned_amount,currency_code,purchase_period,in_service_period,priority,state,useful_life_months from business_planning.capex_plan_item where tenant_id=$1 and plan_version_id=$2 order by priority,purchase_period,id", tenant.Value, planVersionId); await using var r = await cmd.ExecuteReaderAsync(token); while (await r.ReadAsync(token)) list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetDecimal(5), r.GetString(6).Trim(), r.GetFieldValue<DateOnly>(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8), r.GetInt32(9), r.GetString(10), r.GetInt32(11))); return (IReadOnlyList<CapexPlanView>)list; }, ct);
    public Task<CapexPlanView> PrioritizeCapexAsync(TenantId tenant, Guid actor, Guid id, int priority, CancellationToken ct) => UpdateCapexStateAsync(tenant, actor, id, priority, null, ct);
    public Task<CapexPlanView> ApproveCapexAsync(TenantId tenant, Guid actor, Guid id, CancellationToken ct) => UpdateCapexStateAsync(tenant, actor, id, null, "Approved", ct);
    private Task<CapexPlanView> UpdateCapexStateAsync(TenantId tenant, Guid actor, Guid id, int? priority, string? state, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { if (priority is < 1 or > 5) throw new PlanningException("planning.capex_priority_invalid"); var current = await ReadCapex(c, tenant.Value, id, token) ?? throw new PlanningException("planning.capex_not_found"); if (current.State is "Approved" && priority is not null) throw new PlanningException("planning.version_immutable"); await Exec(c, "update business_planning.capex_plan_item set priority=coalesce($3,priority),state=coalesce($4,state) where tenant_id=$1 and id=$2", token, tenant.Value, id, Db(priority), Db(state)); await Audit(c, tenant.Value, actor, state == "Approved" ? "capex_approved" : "capex_prioritized", id, token); return await ReadCapex(c, tenant.Value, id, token) ?? throw new PlanningException("planning.capex_not_found"); }, ct);

    public Task<IReadOnlyList<string>> VarianceDriversAsync(TenantId tenant, Guid coordinateId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => { var result = new List<string>(); await using var cmd = Cmd(c, "select coalesce(i.source_label,'Input'),coalesce(cf.formula_code,'Calculated'),coalesce(a.source_module,'Actual') from business_planning.planning_coordinate c left join business_planning.planning_input_fact i on i.tenant_id=c.tenant_id and i.coordinate_id=c.id left join business_planning.planning_calculated_fact cf on cf.tenant_id=c.tenant_id and cf.coordinate_id=c.id left join business_planning.planning_actual_snapshot_fact a on a.tenant_id=c.tenant_id and a.coordinate_id=c.id and a.snapshot_id=coalesce((select v.actual_snapshot_id from business_planning.plan_version v where v.tenant_id=c.tenant_id and v.id=c.plan_version_id),(select s.id from business_planning.planning_actual_snapshot s where s.tenant_id=c.tenant_id and s.plan_version_id=c.plan_version_id and s.state='Published' order by s.created_at desc,s.id desc limit 1)) where c.tenant_id=$1 and c.id=$2", tenant.Value, coordinateId); await using var r = await cmd.ExecuteReaderAsync(token); if (!await r.ReadAsync(token)) throw new PlanningException("planning.coordinate_not_found"); for (var i = 0; i < 3; i++) if (!r.IsDBNull(i)) result.Add(r.GetString(i)); return (IReadOnlyList<string>)result; }, ct);

    public Task<ActualBasisView> GetActualBasisAsync(TenantId tenant, Guid planVersionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        await using var command = Cmd(c, "select v.id,s.id,s.mapping_version,s.source_watermark,s.actual_through,s.currency_basis,s.state,s.published_at,v.actual_snapshot_id is not null from business_planning.plan_version v join business_planning.planning_actual_snapshot s on s.tenant_id=v.tenant_id and s.id=coalesce(v.actual_snapshot_id,(select latest.id from business_planning.planning_actual_snapshot latest where latest.tenant_id=v.tenant_id and latest.plan_version_id=v.id and latest.state='Published' order by latest.created_at desc,latest.id desc limit 1)) where v.tenant_id=$1 and v.id=$2", tenant.Value, planVersionId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) throw new PlanningException("planning.actual_snapshot_not_found");
        return new ActualBasisView(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateOnly>(4), reader.GetString(5).Trim(), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7), reader.GetBoolean(8));
    }, ct);

    private static async Task LoadAmounts(ITransactionContext c, Guid tenant, Guid version, CompareVersionRequest request, Dictionary<(Guid Entity, DateOnly Period, string Metric), decimal> target, CancellationToken ct) { await using var cmd = Cmd(c, "select c.legal_entity_id,c.period_start,c.metric_code,coalesce(cf.amount,i.amount,0) from business_planning.planning_coordinate c left join business_planning.planning_input_fact i on i.tenant_id=c.tenant_id and i.coordinate_id=c.id left join business_planning.planning_calculated_fact cf on cf.tenant_id=c.tenant_id and cf.coordinate_id=c.id where c.tenant_id=$1 and c.plan_version_id=$2 and c.legal_entity_id=$3 and ($4::date is null or c.period_start >= $4) and ($5::date is null or c.period_start <= $5) and ($6::text is null or c.metric_code=$6)", tenant, version, request.LegalEntityId, Db(request.From), Db(request.To), Db(request.MetricCode)); await using var r = await cmd.ExecuteReaderAsync(ct); while (await r.ReadAsync(ct)) target[(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), r.GetString(2))] = r.GetDecimal(3); }
    private static async Task<CapexPlanView?> ReadCapex(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select id,plan_version_id,legal_entity_id,name,category,planned_amount,currency_code,purchase_period,in_service_period,priority,state,useful_life_months from business_planning.capex_plan_item where tenant_id=$1 and id=$2", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetDecimal(5), r.GetString(6).Trim(), r.GetFieldValue<DateOnly>(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8), r.GetInt32(9), r.GetString(10), r.GetInt32(11)) : null; }
    private static async Task<BudgetAvailabilityView> AvailabilityAsyncInTransaction(ITransactionContext c, Guid tenant, Guid bucketId, CancellationToken ct) { await using var command = Cmd(c, "select b.id,b.original_budget+b.revision_total+b.transfer_in-b.transfer_out,b.actual_total,b.commitment_total,b.precommitment_total,p.mode,p.threshold_percent from business_planning.budget_control_bucket b join business_planning.budget_control_policy p on p.tenant_id=b.tenant_id and p.id=b.policy_id where b.tenant_id=$1 and b.id=$2", tenant, bucketId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new PlanningException("planning.bucket_not_found"); var current = reader.GetDecimal(1); var actual = reader.GetDecimal(2); var bucketCommitment = reader.GetDecimal(3); var bucketPrecommitment = reader.GetDecimal(4); var mode = reader.GetString(5); var threshold = reader.GetDecimal(6); await reader.CloseAsync(); var ownerReconciled = await Scalar<bool>(c, "select exists(select 1 from business_planning.budget_control_owner_reconciliation where tenant_id=$1 and bucket_id=$2 and state='Succeeded' and discrepancy_amount=0)", ct, tenant, bucketId); var sourcePrecommitment = ownerReconciled ? 0m : await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Precommitment'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", ct, tenant, bucketId); var sourceCommitment = ownerReconciled ? 0m : await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Commitment'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", ct, tenant, bucketId); var manualReserved = await Scalar<decimal>(c, "select coalesce(sum(amount) filter (where reservation_kind='Manual'),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", ct, tenant, bucketId); var commitment = bucketCommitment + sourceCommitment; var precommitment = bucketPrecommitment + sourcePrecommitment; return new BudgetAvailabilityView(bucketId, current, actual, commitment, precommitment, manualReserved, current - actual - commitment - precommitment - manualReserved, mode, current == 0 ? "Empty" : $"{(current - actual - commitment - precommitment - manualReserved) / current * 100:0.##}%"); }

    private static async Task<BudgetOverrideView?> ReadBudgetOverride(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct)
    {
        await using var command = Cmd(c, "select id,bucket_id,coalesce(source_module,''),coalesce(source_document_id,''),coalesce(source_line_id,''),coalesce(source_version,''),amount,used_amount,coalesce(currency_code,''),state,reason,approval_request_id,requested_by,approved_by,valid_until from business_planning.budget_override where tenant_id=$1 and id=$2", tenant, id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new BudgetOverrideView(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetString(8).Trim(), reader.GetString(9), reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetGuid(11), reader.GetGuid(12), reader.IsDBNull(13) ? null : reader.GetGuid(13), reader.IsDBNull(14) ? null : reader.GetFieldValue<DateTimeOffset>(14))
            : null;
    }

    private static async Task<SubmissionUnitView?> ReadSubmission(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select id,plan_version_id,legal_entity_id,department_ref,name,state,row_version,approval_request_id from business_planning.submission_unit where tenant_id=$1 and id=$2", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); return await r.ReadAsync(ct) ? new SubmissionUnitView(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.GetString(4), r.GetString(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetGuid(7)) : null; }
    private static async Task EnsureSubmissionActor(ITransactionContext c, Guid tenant, Guid actor, Guid submissionId, CancellationToken ct)
    {
        var allowed = await Scalar<bool>(c, "select exists(select 1 from business_planning.submission_unit u where u.tenant_id=$1 and u.id=$2 and (u.assigned_to=$3 or (u.assigned_to is null and u.created_by=$3) or exists(select 1 from platform.membership m join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id where m.tenant_id=u.tenant_id and m.identity_id=$3 and m.status='Active' and r.is_active and p.permission_code='planning.versions.approve' and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=u.legal_entity_id)))))", ct, tenant, submissionId, actor);
        if (!allowed) throw new PlanningException("planning.submission_access_denied");
    }
    private sealed record VersionState(string State, long RowVersion);
    private static async Task<VersionState?> ReadVersionState(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct)
    {
        await using var command = Cmd(c, "select state,row_version from business_planning.plan_version where tenant_id=$1 and id=$2 for update", tenant, id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new VersionState(reader.GetString(0), reader.GetInt64(1)) : null;
    }
    private static async Task EnsureGridCellMutable(ITransactionContext c, Guid tenant, Guid planVersionId, Guid legalEntityId, DateOnly periodStart, string metricCode, string signature, JsonElement dimensionKey, CancellationToken ct)
    {
        var sourcePolicy = await Scalar<string>(c, "select source_policy from business_planning.planning_metric where tenant_id=$1 and code=$2", ct, tenant, metricCode.Trim());
        if (sourcePolicy is "Actual" or "Calculated" or "Source") throw new PlanningException("planning.actual_or_calculated_read_only");
        var locked = await Scalar<bool>(c, "select exists(select 1 from business_planning.submission_unit_coordinate sc join business_planning.submission_unit su on su.tenant_id=sc.tenant_id and su.id=sc.submission_unit_id join business_planning.planning_coordinate pc on pc.tenant_id=sc.tenant_id and pc.id=sc.coordinate_id where sc.tenant_id=$1 and su.plan_version_id=$2 and pc.legal_entity_id=$3 and pc.period_start=$4 and pc.metric_code=$5 and (pc.signature=$6 or pc.dimension_key=$7::jsonb) and su.state in ('Submitted','Approved','Locked'))", ct, tenant, planVersionId, legalEntityId, periodStart, metricCode, signature, Json(dimensionKey));
        if (locked) throw new PlanningException("planning.submission_scope_locked");
    }
    private static async Task<OwnerBucketScope> ReadOwnerBucketScopeAsync(ITransactionContext c, Guid tenant, Guid bucketId, CancellationToken ct)
    {
        await using var command = Cmd(c, "select legal_entity_id,period_start,metric_code,currency_code,dimension_key::text from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", tenant, bucketId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new PlanningException("planning.bucket_not_found");
        return new(reader.GetGuid(0), reader.GetFieldValue<DateOnly>(1), reader.GetString(2), reader.GetString(3).Trim(), reader.GetString(4));
    }

    private static async Task<BudgetCheckView> CheckBudgetInTransaction(ITransactionContext c, TenantId tenant, Guid actor, BudgetCheckRequest request, CancellationToken token)
    {
        if (request.ProposedAmount <= 0) throw new PlanningException("planning.amount_invalid");

        await using var cmd = Cmd(c, "select b.original_budget+b.revision_total+b.transfer_in-b.transfer_out as current_budget,b.actual_total,b.commitment_total,b.precommitment_total,p.mode,p.threshold_percent from business_planning.budget_control_bucket b join business_planning.budget_control_policy p on p.tenant_id=b.tenant_id and p.id=b.policy_id where b.tenant_id=$1 and b.id=$2 for update", tenant.Value, request.BucketId);
        await using var r = await cmd.ExecuteReaderAsync(token);
        if (!await r.ReadAsync(token)) throw new PlanningException("planning.bucket_not_found");
        var current = r.GetDecimal(0);
        var actual = r.GetDecimal(1);
        var commitment = r.GetDecimal(2);
        var precommitment = r.GetDecimal(3);
        var policy = r.GetString(4);
        await r.CloseAsync();

        var reserved = await Scalar<decimal>(c, "select coalesce(sum(amount),0) from business_planning.budget_reservation where tenant_id=$1 and bucket_id=$2 and state='Reserved'", token, tenant.Value, request.BucketId);
        var before = current - actual - commitment - precommitment - reserved;
        var existingReservation = request.Reserve
            ? await Scalar<Guid?>(c, "select id from business_planning.budget_reservation where tenant_id=$1 and source_module=$2 and source_document_id=$3 and source_line_id=$4 and source_version=$5 for update", token, tenant.Value, request.SourceModule, request.SourceDocumentId, request.SourceLineId, request.SourceVersion)
            : null;
        var incrementalAmount = existingReservation is null ? request.ProposedAmount : 0m;
        var after = before - incrementalAmount;
        var decision = policy switch
        {
            "None" => "Allow",
            "Warn" when after < 0 => "Warn",
            "RequireApproval" when after < 0 => "RequireApproval",
            "Block" when after < 0 => "Block",
            _ => "Allow"
        };
        if (decision == "Block" && !request.Reserve)
            return new BudgetCheckView(decision, request.BucketId, current, actual, commitment, request.ProposedAmount, before, after, $"{(current == 0 ? 0 : (current - before) / current * 100):0.##}%", ["planning.budget_insufficient"], null);

        var reservation = existingReservation;
        if (request.Reserve && decision != "Block" && reservation is null)
        {
            reservation = Guid.CreateVersion7();
            await Exec(c, "insert into business_planning.budget_reservation(tenant_id,id,bucket_id,source_module,source_document_id,source_line_id,source_version,amount) values($1,$2,$3,$4,$5,$6,$7,$8)", token, tenant.Value, reservation, request.BucketId, request.SourceModule, request.SourceDocumentId, request.SourceLineId, request.SourceVersion, request.ProposedAmount);
        }

        return new BudgetCheckView(decision, request.BucketId, current, actual, commitment, request.ProposedAmount, before, after, $"{(current == 0 ? 0 : (current - before) / current * 100):0.##}%", after < 0 ? ["planning.budget_threshold_exceeded"] : [], reservation);
    }

    private sealed record OwnerBucketScope(Guid LegalEntityId, DateOnly PeriodStart, string MetricCode, string CurrencyCode, string DimensionKeyJson);
    private sealed record TransferInfo(Guid FromBucketId, Guid ToBucketId, decimal Amount, string State);
    private sealed record OverrideSeed(Guid Id, Guid LegalEntityId, Guid PlanVersionId);
    private static async Task<TransferInfo?> ReadTransfer(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select from_bucket_id,to_bucket_id,amount,state from business_planning.budget_transfer where tenant_id=$1 and id=$2 for update", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); if (!await r.ReadAsync(ct) || r.IsDBNull(0) || r.IsDBNull(1)) return null; return new TransferInfo(r.GetGuid(0), r.GetGuid(1), r.GetDecimal(2), r.GetString(3)); }
    private static async Task EnsureDraftAssumption(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { var state = await Scalar<string>(c, "select v.state from business_planning.planning_assumption a join business_planning.plan_version v on v.tenant_id=a.tenant_id and v.id=a.plan_version_id where a.tenant_id=$1 and a.id=$2", ct, tenant, id); if (state is null) throw new PlanningException("planning.assumption_not_found"); if (state != "Draft") throw new PlanningException("planning.version_immutable"); }
    private static async Task<PlanningCycleView?> GetCycle(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select id,legal_entity_id,name,cycle_type,horizon,start_period,end_period,actual_cutoff,state,row_version from business_planning.planning_cycle where tenant_id=$1 and id=$2", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); return await r.ReadAsync(ct) ? ReadCycle(r) : null; }
    private static PlanningCycleView ReadCycle(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetFieldValue<DateOnly>(5), r.GetFieldValue<DateOnly>(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateOnly>(7), r.GetString(8), r.GetInt64(9));
    private static async Task<PlanVersionView?> GetPlanVersion(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select id,cycle_id,model_version_id,name,version_kind,state,actual_cutoff,row_version from business_planning.plan_version where tenant_id=$1 and id=$2", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.GetInt64(7)) : null; }
    private static async Task EnsureScenarioAccess(ITransactionContext c, Guid tenant, Guid scenarioId, Guid actor, string requiredLevel, CancellationToken ct)
    {
        var allowed = requiredLevel == "Owner"
            ? await Scalar<bool>(c, "select exists(select 1 from business_planning.scenario where tenant_id=$1 and id=$2 and created_by=$3)", ct, tenant, scenarioId, actor)
            : await Scalar<bool>(c, "select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level=$4)))", ct, tenant, scenarioId, actor, requiredLevel);
        if (!allowed) throw new PlanningException("planning.scenario_access_denied");
    }
    private static async Task EnsurePlanVersionAccess(ITransactionContext c, Guid tenant, Guid planVersionId, Guid actor, string requiredLevel, CancellationToken ct)
    {
        var exists = await Scalar<bool>(c, "select exists(select 1 from business_planning.plan_version where tenant_id=$1 and id=$2)", ct, tenant, planVersionId);
        if (!exists) throw new PlanningException("planning.version_not_found");
        var scenario = await Scalar<Guid?>(c, "select scenario_id from business_planning.plan_version where tenant_id=$1 and id=$2", ct, tenant, planVersionId);
        if (scenario is not null) await EnsureScenarioAccess(c, tenant, scenario.Value, actor, requiredLevel, ct);
    }
    public Task<bool> CanAccessPlanVersionAsync(TenantId tenant, Guid actor, Guid planVersionId, string requiredLevel, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var exists = await Scalar<bool>(c, "select exists(select 1 from business_planning.plan_version where tenant_id=$1 and id=$2)", token, tenant.Value, planVersionId);
        if (!exists) return false;
        var scenario = await Scalar<Guid?>(c, "select scenario_id from business_planning.plan_version where tenant_id=$1 and id=$2", token, tenant.Value, planVersionId);
        if (scenario is null) return true;
        return await ScenarioAccessAllowed(c, tenant.Value, scenario.Value, actor, requiredLevel, token);
    }, ct);
    private static Task<bool> ScenarioAccessAllowed(ITransactionContext c, Guid tenant, Guid scenarioId, Guid actor, string requiredLevel, CancellationToken ct) => Scalar<bool>(c, requiredLevel switch
    {
        "Adopt" => "select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level='Adopt')))",
        "Edit" => "select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level in ('Edit','Adopt'))))",
        _ => "select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level in ('Read','Edit','Adopt'))))"
    }, ct, tenant, scenarioId, actor);
    public Task<bool> CanAccessCoordinateAsync(TenantId tenant, Guid actor, Guid coordinateId, string requiredLevel, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var planVersionId = await Scalar<Guid?>(c, "select plan_version_id from business_planning.planning_coordinate where tenant_id=$1 and id=$2", token, tenant.Value, coordinateId);
        if (planVersionId is null) return false;
        var scenario = await Scalar<Guid?>(c, "select scenario_id from business_planning.plan_version where tenant_id=$1 and id=$2", token, tenant.Value, planVersionId.Value);
        if (scenario is null) return true;
        var allowedLevels = requiredLevel switch
        {
            "Edit" => "('Edit','Adopt')",
            "Adopt" => "('Adopt')",
            _ => "('Read','Edit','Adopt')"
        };
        return await Scalar<bool>(c, $"select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level in {allowedLevels})))", token, tenant.Value, scenario.Value, actor);
    }, ct);
    public Task<Guid?> GetCoordinateLegalEntityIdAsync(TenantId tenant, Guid coordinateId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) => await Scalar<Guid?>(c, "select legal_entity_id from business_planning.planning_coordinate where tenant_id=$1 and id=$2", token, tenant.Value, coordinateId), ct);
    public Task<bool> CanAccessPlanVersionReferenceAsync(TenantId tenant, Guid actor, string referenceType, Guid referenceId, string requiredLevel, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (c, token) =>
    {
        var planVersionId = referenceType switch
        {
            "plan_version" => referenceId,
            "calculation_run" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.planning_calculation_run where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "budget_baseline" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.budget_baseline where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "budget_bucket" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "budget_reservation" => await Scalar<Guid?>(c, "select b.plan_version_id from business_planning.budget_reservation r join business_planning.budget_control_bucket b on b.tenant_id=r.tenant_id and b.id=r.bucket_id where r.tenant_id=$1 and r.id=$2", token, tenant.Value, referenceId),
            "budget_override" => await Scalar<Guid?>(c, "select b.plan_version_id from business_planning.budget_override o join business_planning.budget_control_bucket b on b.tenant_id=o.tenant_id and b.id=o.bucket_id where o.tenant_id=$1 and o.id=$2", token, tenant.Value, referenceId),
            "budget_transfer" => await Scalar<Guid?>(c, "select b.plan_version_id from business_planning.budget_transfer t join business_planning.budget_baseline b on b.tenant_id=t.tenant_id and b.id=t.baseline_id where t.tenant_id=$1 and t.id=$2", token, tenant.Value, referenceId),
            "submission" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.submission_unit where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "capex" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.capex_plan_item where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "target" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.planning_target where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "proposal" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.planning_proposal where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "assumption" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.planning_assumption where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            "actual_refresh_run" => await Scalar<Guid?>(c, "select plan_version_id from business_planning.actual_refresh_run where tenant_id=$1 and id=$2", token, tenant.Value, referenceId),
            _ => throw new ArgumentOutOfRangeException(nameof(referenceType))
        };
        if (planVersionId is not { } id) return false;
        var scenario = await Scalar<Guid?>(c, "select scenario_id from business_planning.plan_version where tenant_id=$1 and id=$2", token, tenant.Value, id);
        if (scenario is null) return true;
        var allowedLevels = requiredLevel switch
        {
            "Edit" => "('Edit','Adopt')",
            "Adopt" => "('Adopt')",
            _ => "('Read','Edit','Adopt')"
        };
        return await Scalar<bool>(c, $"select exists(select 1 from business_planning.scenario s where s.tenant_id=$1 and s.id=$2 and (s.created_by=$3 or exists(select 1 from business_planning.scenario_access a where a.tenant_id=s.tenant_id and a.scenario_id=s.id and a.user_id=$3 and a.access_level in {allowedLevels})))", token, tenant.Value, scenario.Value, actor);
    }, ct);
    private static async Task<ScenarioView?> ReadScenario(ITransactionContext c, Guid tenant, Guid id, CancellationToken ct) { await using var cmd = Cmd(c, "select id,name,scenario_type,visibility,state from business_planning.scenario where tenant_id=$1 and id=$2", tenant, id); await using var r = await cmd.ExecuteReaderAsync(ct); return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)) : null; }
    private static async Task Audit(ITransactionContext c, Guid tenant, Guid actor, string action, Guid entity, CancellationToken ct) { await Exec(c, "insert into business_planning.planning_audit_event(tenant_id,id,actor_user_id,action,entity_id) values($1,$2,$3,$4,$5)", ct, tenant, Guid.CreateVersion7(), actor, action, entity); }
    private static async Task<T?> Scalar<T>(ITransactionContext c, string sql, CancellationToken ct, params object?[] values) { await using var cmd = Cmd(c, sql, values); var value = await cmd.ExecuteScalarAsync(ct); if (value is null or DBNull) return default; var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T); if (target == typeof(Guid)) return (T)(object)(Guid)value; if (target == typeof(DateOnly)) return (T)(object)(DateOnly.FromDateTime((DateTime)value)); return (T)Convert.ChangeType(value, target, CultureInfo.InvariantCulture); }
    private static async Task Exec(ITransactionContext c, string sql, CancellationToken ct, params object?[] values) { await using var cmd = Cmd(c, sql, values); await cmd.ExecuteNonQueryAsync(ct); }
    private static NpgsqlCommand Cmd(ITransactionContext c, string sql, params object?[] values) { var cmd = new NpgsqlCommand(sql, c.Connection, c.Transaction); for (var i = 0; i < values.Length; i++) { var isJson = values[i] is JsonDocument or JsonElement || (values[i] is string text && text.StartsWith('{') && sql.Contains("jsonb", StringComparison.OrdinalIgnoreCase)); var p = cmd.Parameters.AddWithValue(values[i] ?? DBNull.Value); if (isJson) p.NpgsqlDbType = NpgsqlDbType.Jsonb; } return cmd; }
    private static object Db(object? value) => value ?? DBNull.Value;
    private static string Json(JsonElement value) => value.GetRawText();
    private static string Json(object value) => JsonSerializer.Serialize(value);
    private static bool JsonEquivalent(string left, string right)
    {
        try { return string.Equals(NormalizeJson(left), NormalizeJson(right), StringComparison.Ordinal); }
        catch (JsonException) { return false; }
    }
    private static string NormalizeJson(string value) => JsonDocument.Parse(string.IsNullOrWhiteSpace(value) ? "{}" : value).RootElement.GetRawText();
    private static string Signature(Guid entity, DateOnly period, string metric, JsonElement key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{entity:D}|{period:yyyy-MM-dd}|{metric}|{key.GetRawText()}"))).ToLowerInvariant();
}
