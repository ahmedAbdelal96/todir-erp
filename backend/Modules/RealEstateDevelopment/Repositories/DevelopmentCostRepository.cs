using System.Data;
using System.Globalization;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Services;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class DevelopmentCostRepository(NpgsqlDataSource db)
{
    public async Task<IReadOnlyList<DevelopmentCostPoolDto>> ListPoolsAsync(TenantId tenant, Guid entity, Guid? developmentId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT id, development_id, pool_code, display_name, scope_kind, location_id, property_unit_id,
                       allocation_method, currency_code, policy_reference, state, version
                FROM business_real_estate.development_cost_pool
                WHERE (@dev::uuid IS NULL OR development_id = @dev::uuid)
                ORDER BY pool_code ASC;
                """;
            var list = new List<DevelopmentCostPoolDto>();
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("dev", (object?)developmentId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new DevelopmentCostPoolDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6),
                    r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetInt64(11)));
            }
            return (IReadOnlyList<DevelopmentCostPoolDto>)list;
        }, ct);

    public async Task<DevelopmentCostPoolDto?> GetPoolAsync(TenantId tenant, Guid entity, Guid poolId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT id, development_id, pool_code, display_name, scope_kind, location_id, property_unit_id,
                       allocation_method, currency_code, policy_reference, state, version
                FROM business_real_estate.development_cost_pool
                WHERE id = @id;
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("id", poolId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            return new DevelopmentCostPoolDto(
                r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6),
                r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetInt64(11));
        }, ct);

    public async Task<DevelopmentCostPoolDto> CreatePoolAsync(TenantId tenant, Guid entity, Guid actor, CreateCostPoolRequest input, CancellationToken ct)
    {
        try
        {
            return await ScopedAsync(tenant, entity, async (conn, tx) =>
            {
                var id = Guid.CreateVersion7();
                const string sql = """
                    INSERT INTO business_real_estate.development_cost_pool (
                        tenant_id, legal_entity_id, id, development_id, pool_code, display_name,
                        scope_kind, location_id, property_unit_id, allocation_method, currency_code,
                        policy_reference, state, version, created_by
                    ) VALUES (
                        @t, @e, @id, @dev, @code, @name,
                        @scope, @loc, @unit, @meth, @cur,
                        @pol, 'Active', 1, @actor
                    );
                    """;
                await using (var cmd = new NpgsqlCommand(sql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("t", tenant.Value);
                    cmd.Parameters.AddWithValue("e", entity);
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.Parameters.AddWithValue("dev", input.DevelopmentId);
                    cmd.Parameters.AddWithValue("code", input.PoolCode);
                    cmd.Parameters.AddWithValue("name", input.DisplayName);
                    cmd.Parameters.AddWithValue("scope", input.ScopeKind);
                    cmd.Parameters.AddWithValue("loc", (object?)input.LocationId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("unit", (object?)input.PropertyUnitId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("meth", input.AllocationMethod);
                    cmd.Parameters.AddWithValue("cur", input.CurrencyCode);
                    cmd.Parameters.AddWithValue("pol", input.PolicyReference);
                    cmd.Parameters.AddWithValue("actor", actor);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                return new DevelopmentCostPoolDto(id, input.DevelopmentId, input.PoolCode, input.DisplayName,
                    input.ScopeKind, input.LocationId, input.PropertyUnitId, input.AllocationMethod,
                    input.CurrencyCode, input.PolicyReference, "Active", 1);
            }, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new RealEstateDevelopmentException("realestate.cost_pool_conflict", 409);
        }
    }

    public async Task<IReadOnlyList<CostSourceAttributionDto>> ListAttributionsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? poolId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT id, development_id, project_id, source_fact_id, source_module, source_document_id,
                       cost_category, pool_id, target_scope_kind, target_location_id, target_unit_id,
                       source_amount, attributed_amount, currency_code, fact_date, state,
                       correction_of_id, evidence_reference, created_at
                FROM business_real_estate.cost_source_attribution
                WHERE (@dev::uuid IS NULL OR development_id = @dev::uuid)
                  AND (@pool::uuid IS NULL OR pool_id = @pool::uuid)
                ORDER BY created_at DESC, id DESC;
                """;
            var list = new List<CostSourceAttributionDto>();
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("dev", (object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("pool", (object?)poolId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(MapAttribution(r));
            }
            return (IReadOnlyList<CostSourceAttributionDto>)list;
        }, ct);

    public async Task<CostSourceAttributionDto> AttributeProjectCostAsync(
        TenantId tenant,
        Guid entity,
        Guid actor,
        string operationKey,
        AttributeProjectCostRequest input,
        string sourceModule,
        string sourceDocumentId,
        string costCategory,
        decimal sourceAmount,
        string currencyCode,
        DateOnly factDate,
        CancellationToken ct)
    {
        try
        {
            return await ScopedAsync(tenant, entity, async (conn, tx) =>
            {
                await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", conn, tx))
                {
                    lockCmd.Parameters.AddWithValue("k", $"re-cost-src:{tenant.Value:N}:{entity:N}:{input.SourceFactId:N}");
                    await lockCmd.ExecuteNonQueryAsync(ct);
                }

                const string existingOpSql = """
                    SELECT id, development_id, project_id, source_fact_id, source_module, source_document_id,
                           cost_category, pool_id, target_scope_kind, target_location_id, target_unit_id,
                           source_amount, attributed_amount, currency_code, fact_date, state,
                           correction_of_id, evidence_reference, created_at
                    FROM business_real_estate.cost_source_attribution
                    WHERE operation_key = @op;
                    """;
                await using (var opCmd = new NpgsqlCommand(existingOpSql, conn, tx))
                {
                    opCmd.Parameters.AddWithValue("op", operationKey);
                    await using var opr = await opCmd.ExecuteReaderAsync(ct);
                    if (await opr.ReadAsync(ct))
                        return MapAttribution(opr);
                }

                if (input.CorrectionOfId.HasValue)
                {
                    const string lockPriorSql = """
                        SELECT source_fact_id, state, development_id, pool_id, target_unit_id
                        FROM business_real_estate.cost_source_attribution
                        WHERE id = @cid FOR UPDATE;
                        """;
                    await using var pCmd = new NpgsqlCommand(lockPriorSql, conn, tx);
                    pCmd.Parameters.AddWithValue("cid", input.CorrectionOfId.Value);
                    await using var pr = await pCmd.ExecuteReaderAsync(ct);
                    if (!await pr.ReadAsync(ct))
                        throw new RealEstateDevelopmentException("realestate.cost_attribution_not_found", 404);
                    if (pr.GetGuid(0) != input.SourceFactId)
                        throw new RealEstateDevelopmentException("realestate.cost_correction_source_mismatch", 409);
                    if (pr.GetGuid(2) != input.DevelopmentId ||
                        (pr.IsDBNull(3) ? (Guid?)null : pr.GetGuid(3)) != input.PoolId ||
                        (pr.IsDBNull(4) ? (Guid?)null : pr.GetGuid(4)) != input.TargetUnitId)
                        throw new RealEstateDevelopmentException("realestate.cost_correction_scope_mismatch", 409);
                    if (pr.GetString(1) != "Active")
                        throw new RealEstateDevelopmentException("realestate.cost_attribution_already_reversed", 409);
                    await pr.CloseAsync();
                    if (input.TargetUnitId is Guid unit)
                        await EnsureUnsoldAsync(conn, tx, [unit], ct);

                    const string revSql = "UPDATE business_real_estate.cost_source_attribution SET state = 'Reversed' WHERE id = @cid;";
                    await using var revCmd = new NpgsqlCommand(revSql, conn, tx);
                    revCmd.Parameters.AddWithValue("cid", input.CorrectionOfId.Value);
                    await revCmd.ExecuteNonQueryAsync(ct);
                }

                if (input.PoolId is Guid poolId)
                {
                    await using var poolLock = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", conn, tx);
                    poolLock.Parameters.AddWithValue("k", $"re-alloc:{tenant.Value:N}:{entity:N}:{poolId:N}");
                    await poolLock.ExecuteNonQueryAsync(ct);
                }

                const string sumSql = """
                    SELECT COALESCE(SUM(attributed_amount), 0)
                    FROM business_real_estate.cost_source_attribution
                    WHERE source_fact_id = @sf AND state = 'Active';
                    """;
                await using (var sumCmd = new NpgsqlCommand(sumSql, conn, tx))
                {
                    sumCmd.Parameters.AddWithValue("sf", input.SourceFactId);
                    var activeAttributed = Convert.ToDecimal(await sumCmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
                    if (activeAttributed + input.AttributedAmount > sourceAmount)
                        throw new RealEstateDevelopmentException("realestate.cost_over_allocation", 409);
                }

                var id = Guid.CreateVersion7();
                const string insSql = """
                    INSERT INTO business_real_estate.cost_source_attribution (
                        tenant_id, legal_entity_id, id, development_id, project_id, source_fact_id,
                        source_module, source_document_id, cost_category, pool_id,
                        target_scope_kind, target_location_id, target_unit_id,
                        source_amount, attributed_amount, currency_code, fact_date,
                        state, correction_of_id, operation_key, evidence_reference, actor_id
                    ) VALUES (
                        @t, @e, @id, @dev, @proj, @sf,
                        @smod, @sdoc, @cat, @pool,
                        @scope, @loc, @unit,
                        @samt, @aamt, @cur, @fdate,
                        'Active', @corr, @op, @ev, @actor
                    )
                    RETURNING created_at;
                    """;
                DateTimeOffset createdAt;
                await using (var cmd = new NpgsqlCommand(insSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("t", tenant.Value);
                    cmd.Parameters.AddWithValue("e", entity);
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.Parameters.AddWithValue("dev", input.DevelopmentId);
                    cmd.Parameters.AddWithValue("proj", input.ProjectId);
                    cmd.Parameters.AddWithValue("sf", input.SourceFactId);
                    cmd.Parameters.AddWithValue("smod", sourceModule);
                    cmd.Parameters.AddWithValue("sdoc", sourceDocumentId);
                    cmd.Parameters.AddWithValue("cat", costCategory);
                    cmd.Parameters.AddWithValue("pool", (object?)input.PoolId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("scope", input.TargetScopeKind);
                    cmd.Parameters.AddWithValue("loc", (object?)input.TargetLocationId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("unit", (object?)input.TargetUnitId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("samt", sourceAmount);
                    cmd.Parameters.AddWithValue("aamt", input.AttributedAmount);
                    cmd.Parameters.AddWithValue("cur", currencyCode);
                    cmd.Parameters.AddWithValue("fdate", factDate);
                    cmd.Parameters.AddWithValue("corr", (object?)input.CorrectionOfId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("op", operationKey);
                    cmd.Parameters.AddWithValue("ev", input.EvidenceReference);
                    cmd.Parameters.AddWithValue("actor", actor);
                    await using var r = await cmd.ExecuteReaderAsync(ct);
                    await r.ReadAsync(ct);
                    createdAt = r.GetFieldValue<DateTimeOffset>(0);
                }

                return new CostSourceAttributionDto(
                    id, input.DevelopmentId, input.ProjectId, input.SourceFactId,
                    sourceModule, sourceDocumentId, costCategory, input.PoolId,
                    input.TargetScopeKind, input.TargetLocationId, input.TargetUnitId,
                    sourceAmount, input.AttributedAmount, currencyCode, factDate,
                    "Active", input.CorrectionOfId, input.EvidenceReference, createdAt);
            }, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new RealEstateDevelopmentException("realestate.cost_duplicate_attribution", 409);
        }
    }

    public async Task<decimal> GetActivePoolNetAmountAsync(TenantId tenant, Guid entity, Guid poolId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT COALESCE(SUM(attributed_amount), 0)
                FROM business_real_estate.cost_source_attribution
                WHERE pool_id = @pool AND state = 'Active';
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("pool", poolId);
            return Convert.ToDecimal(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }, ct);

    public async Task<IReadOnlyList<CostAllocationRunDto>> ListAllocationRunsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? poolId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) => await ReadAllocationRunsAsync(conn, tx, developmentId, poolId, null, ct), ct);

    public async Task<CostAllocationRunDto?> GetAllocationRunAsync(TenantId tenant, Guid entity, Guid runId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var list = await ReadAllocationRunsAsync(conn, tx, null, null, runId, ct);
            return list.SingleOrDefault();
        }, ct);

    private static async Task EnsureUnsoldAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid[] units, CancellationToken ct)
    {
        await using var check = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM business_real_estate.sale_contract sc
                JOIN business_real_estate.property_right pr ON pr.id = sc.property_right_id
                WHERE pr.unit_id = ANY(@units) AND sc.state <> 'Cancelled')
            """, conn, tx);
        check.Parameters.AddWithValue("units", units);
        if ((bool)(await check.ExecuteScalarAsync(ct))!)
            throw new RealEstateDevelopmentException("realestate.sold_unit_period_policy_required", 409);
    }

    public async Task<CostAllocationRunDto> CommitAllocationRunAsync(
        TenantId tenant,
        Guid entity,
        Guid actor,
        string operationKey,
        string runNumber,
        CostAllocationPreviewDto preview,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", conn, tx))
            {
                lockCmd.Parameters.AddWithValue("k", $"re-alloc:{tenant.Value:N}:{entity:N}:{preview.PoolId:N}");
                await lockCmd.ExecuteNonQueryAsync(ct);
            }

            const string findOpSql = "SELECT id FROM business_real_estate.cost_allocation_run WHERE operation_key = @op;";
            await using (var findCmd = new NpgsqlCommand(findOpSql, conn, tx))
            {
                findCmd.Parameters.AddWithValue("op", operationKey);
                var existingObj = await findCmd.ExecuteScalarAsync(ct);
                if (existingObj is Guid existingId)
                {
                    var existing = (await ReadAllocationRunsAsync(conn, tx, null, null, existingId, ct)).Single();
                    if (existing.PoolId != preview.PoolId || existing.PriorRunId != preview.PriorRunId ||
                        existing.RunNumber != runNumber || existing.DriverBasis != preview.DriverBasis ||
                        existing.PolicyReference != preview.PolicyReference)
                        throw new RealEstateDevelopmentException("realestate.allocation_idempotency_conflict", 409);
                    return existing;
                }
            }

            // A retry of an already committed correction survives a later sale.
            if (preview.Issues.Count > 0 || preview.Lines.Count == 0)
                throw new RealEstateDevelopmentException("realestate.allocation_not_executable", 409);
            await using (var check = new NpgsqlCommand("""
                SELECT (SELECT id FROM business_real_estate.cost_allocation_run
                        WHERE pool_id = @pool ORDER BY created_at DESC, id DESC LIMIT 1),
                       COALESCE(SUM(attributed_amount), 0)
                FROM business_real_estate.cost_source_attribution
                WHERE pool_id = @pool AND state = 'Active'
                """, conn, tx))
            {
                check.Parameters.AddWithValue("pool", preview.PoolId);
                await using var reader = await check.ExecuteReaderAsync(ct);
                await reader.ReadAsync(ct);
                Guid? latest = reader.IsDBNull(0) ? null : reader.GetGuid(0);
                if (latest != preview.PriorRunId || reader.GetDecimal(1) != preview.EligibleAmount)
                    throw new RealEstateDevelopmentException("realestate.allocation_source_changed", 409);
                if (preview.AllocatedAmount == 0m)
                    throw new RealEstateDevelopmentException("realestate.allocation_no_change", 409);
            }
            if (preview.IsCorrection)
                await EnsureUnsoldAsync(conn, tx, preview.Lines.Select(line => line.PropertyUnitId).ToArray(), ct);

            var runId = Guid.CreateVersion7();
            const string insRunSql = """
                INSERT INTO business_real_estate.cost_allocation_run (
                    tenant_id, legal_entity_id, id, development_id, pool_id, run_number,
                    allocation_method, driver_basis, currency_code,
                    eligible_amount, allocated_amount, unallocated_amount, rounding_residual,
                    total_weight, prior_run_id, is_correction, policy_reference, operation_key, actor_id
                ) VALUES (
                    @t, @e, @id, @dev, @pool, @rnum,
                    @meth, @basis, @cur,
                    @elig, @alloc, @unalloc, @res,
                    @tw, @prior, @corr, @pol, @op, @actor
                );
                """;
            await using (var rcmd = new NpgsqlCommand(insRunSql, conn, tx))
            {
                rcmd.Parameters.AddWithValue("t", tenant.Value);
                rcmd.Parameters.AddWithValue("e", entity);
                rcmd.Parameters.AddWithValue("id", runId);
                rcmd.Parameters.AddWithValue("dev", preview.DevelopmentId);
                rcmd.Parameters.AddWithValue("pool", preview.PoolId);
                rcmd.Parameters.AddWithValue("rnum", runNumber);
                rcmd.Parameters.AddWithValue("meth", preview.AllocationMethod);
                rcmd.Parameters.AddWithValue("basis", preview.DriverBasis);
                rcmd.Parameters.AddWithValue("cur", preview.CurrencyCode);
                rcmd.Parameters.AddWithValue("elig", preview.EligibleAmount);
                rcmd.Parameters.AddWithValue("alloc", preview.AllocatedAmount);
                rcmd.Parameters.AddWithValue("unalloc", preview.UnallocatedAmount);
                rcmd.Parameters.AddWithValue("res", preview.RoundingResidual);
                rcmd.Parameters.AddWithValue("tw", preview.TotalWeight);
                rcmd.Parameters.AddWithValue("prior", (object?)preview.PriorRunId ?? DBNull.Value);
                rcmd.Parameters.AddWithValue("corr", preview.IsCorrection);
                rcmd.Parameters.AddWithValue("pol", preview.PolicyReference);
                rcmd.Parameters.AddWithValue("op", operationKey);
                rcmd.Parameters.AddWithValue("actor", actor);
                await rcmd.ExecuteNonQueryAsync(ct);
            }

            const string insLineSql = """
                INSERT INTO business_real_estate.cost_allocation_line (
                    tenant_id, legal_entity_id, id, run_id, property_unit_id, unit_code_snapshot,
                    weight, raw_share, rounded_share, residual_adjustment, final_amount, currency_code
                ) VALUES (
                    @t, @e, @id, @run, @unit, @ucode,
                    @w, @raw, @rnd, @adj, @fin, @cur
                );
                """;
            foreach (var line in preview.Lines)
            {
                await using var lcmd = new NpgsqlCommand(insLineSql, conn, tx);
                lcmd.Parameters.AddWithValue("t", tenant.Value);
                lcmd.Parameters.AddWithValue("e", entity);
                lcmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
                lcmd.Parameters.AddWithValue("run", runId);
                lcmd.Parameters.AddWithValue("unit", line.PropertyUnitId);
                lcmd.Parameters.AddWithValue("ucode", line.UnitCode);
                lcmd.Parameters.AddWithValue("w", line.Weight);
                lcmd.Parameters.AddWithValue("raw", line.RawShare);
                lcmd.Parameters.AddWithValue("rnd", line.RoundedShare);
                lcmd.Parameters.AddWithValue("adj", line.ResidualAdjustment);
                lcmd.Parameters.AddWithValue("fin", line.FinalAmount);
                lcmd.Parameters.AddWithValue("cur", line.CurrencyCode);
                await lcmd.ExecuteNonQueryAsync(ct);
            }

            return (await ReadAllocationRunsAsync(conn, tx, null, null, runId, ct)).Single();
        }, ct);

    public async Task<IReadOnlyList<AssignedCollectionRightDto>> ListAssignedRightsAsync(TenantId tenant, Guid entity, Guid? developmentId, Guid? contractId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT id, development_id, contract_id, beneficiary_party_id, assigned_amount, currency_code,
                       effective_from, effective_to, authority_reference, evidence_reference, state, version
                FROM business_real_estate.assigned_collection_right
                WHERE (@dev::uuid IS NULL OR development_id = @dev::uuid)
                  AND (@c::uuid IS NULL OR contract_id = @c::uuid)
                ORDER BY created_at DESC;
                """;
            var list = new List<AssignedCollectionRightDto>();
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("dev", (object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("c", (object?)contractId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new AssignedCollectionRightDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.GetString(5),
                    DateOnly.FromDateTime(r.GetDateTime(6)),
                    r.IsDBNull(7) ? null : DateOnly.FromDateTime(r.GetDateTime(7)),
                    r.GetString(8), r.GetString(9), r.GetString(10), r.GetInt64(11)));
            }
            return (IReadOnlyList<AssignedCollectionRightDto>)list;
        }, ct);

    public async Task<AssignedCollectionRightDto> CreateAssignedRightAsync(TenantId tenant, Guid entity, Guid actor, CreateAssignedCollectionRightRequest input, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var id = Guid.CreateVersion7();
            const string sql = """
                INSERT INTO business_real_estate.assigned_collection_right (
                    tenant_id, legal_entity_id, id, development_id, contract_id, beneficiary_party_id,
                    assigned_amount, currency_code, effective_from, effective_to,
                    authority_reference, evidence_reference, state, version, created_by
                ) VALUES (
                    @t, @e, @id, @dev, @c, @party,
                    @amt, @cur, @ef, @et,
                    @auth, @ev, 'Active', 1, @actor
                );
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("t", tenant.Value);
            cmd.Parameters.AddWithValue("e", entity);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("dev", input.DevelopmentId);
            cmd.Parameters.AddWithValue("c", input.ContractId);
            cmd.Parameters.AddWithValue("party", input.BeneficiaryPartyId);
            cmd.Parameters.AddWithValue("amt", input.AssignedAmount);
            cmd.Parameters.AddWithValue("cur", input.CurrencyCode);
            cmd.Parameters.AddWithValue("ef", input.EffectiveFrom);
            cmd.Parameters.AddWithValue("et", (object?)input.EffectiveTo ?? DBNull.Value);
            cmd.Parameters.AddWithValue("auth", input.AuthorityReference);
            cmd.Parameters.AddWithValue("ev", input.EvidenceReference);
            cmd.Parameters.AddWithValue("actor", actor);
            await cmd.ExecuteNonQueryAsync(ct);

            return new AssignedCollectionRightDto(
                id, input.DevelopmentId, input.ContractId, input.BeneficiaryPartyId,
                input.AssignedAmount, input.CurrencyCode, input.EffectiveFrom, input.EffectiveTo,
                input.AuthorityReference, input.EvidenceReference, "Active", 1);
        }, ct);

    public async Task<AssignedCollectionRightDto> ReleaseAssignedRightAsync(TenantId tenant, Guid entity, Guid rightId, long expectedVersion, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string lockSql = "SELECT version FROM business_real_estate.assigned_collection_right WHERE id = @id FOR UPDATE;";
            await using (var lockCmd = new NpgsqlCommand(lockSql, conn, tx))
            {
                lockCmd.Parameters.AddWithValue("id", rightId);
                var obj = await lockCmd.ExecuteScalarAsync(ct);
                if (obj is null)
                    throw new RealEstateDevelopmentException("realestate.assigned_right_not_found", 404);
                if ((long)obj != expectedVersion)
                    throw new RealEstateDevelopmentException("realestate.concurrency_conflict", 409);
            }

            const string updSql = """
                UPDATE business_real_estate.assigned_collection_right
                SET state = 'Released', version = version + 1, updated_at = clock_timestamp()
                WHERE id = @id
                RETURNING id, development_id, contract_id, beneficiary_party_id, assigned_amount, currency_code,
                          effective_from, effective_to, authority_reference, evidence_reference, state, version;
                """;
            await using var ucmd = new NpgsqlCommand(updSql, conn, tx);
            ucmd.Parameters.AddWithValue("id", rightId);
            await using var r = await ucmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            return new AssignedCollectionRightDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.GetString(5),
                DateOnly.FromDateTime(r.GetDateTime(6)),
                r.IsDBNull(7) ? null : DateOnly.FromDateTime(r.GetDateTime(7)),
                r.GetString(8), r.GetString(9), r.GetString(10), r.GetInt64(11));
        }, ct);

    public async Task<IReadOnlyList<(Guid UnitId, string UnitCode, Guid? LocationId, decimal MeasuredArea, decimal PlannedArea, decimal? ContractConsideration)>> ReadDevelopmentUnitsAsync(
        TenantId tenant, Guid entity, Guid developmentId, Guid? locationId, Guid? unitId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string sql = """
                SELECT u.id, u.unit_code, u.location_id,
                       COALESCE(u.measured_area, 0), COALESCE(u.planned_area, 0),
                       (
                           SELECT scr.total_consideration
                           FROM business_real_estate.sale_contract sc
                           JOIN business_real_estate.sale_contract_revision scr
                             ON scr.contract_id = sc.id AND scr.revision = sc.current_revision
                           JOIN business_real_estate.property_right pr ON pr.id = sc.property_right_id
                           WHERE pr.unit_id = u.id AND sc.state <> 'Cancelled'
                           ORDER BY sc.created_at DESC
                           LIMIT 1
                       ) AS contract_consideration
                FROM business_real_estate.property_unit u
                WHERE u.development_id = @dev
                  AND (@loc::uuid IS NULL OR u.location_id = @loc::uuid)
                  AND (@unit::uuid IS NULL OR u.id = @unit::uuid)
                ORDER BY u.unit_code ASC, u.id ASC;
                """;
            var list = new List<(Guid, string, Guid?, decimal, decimal, decimal?)>();
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("dev", developmentId);
            cmd.Parameters.AddWithValue("loc", (object?)locationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("unit", (object?)unitId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add((
                    r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2),
                    r.GetDecimal(3), r.GetDecimal(4),
                    r.IsDBNull(5) ? null : r.GetDecimal(5)));
            }
            return (IReadOnlyList<(Guid, string, Guid?, decimal, decimal, decimal?)>)list;
        }, ct);

    public async Task<(IReadOnlyDictionary<Guid, decimal> DirectByUnit, IReadOnlyDictionary<Guid, decimal> SharedByUnit, decimal UnallocatedDevelopmentOrLocation)> ReadCostBreakdownAsync(
        TenantId tenant, Guid entity, Guid developmentId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var directByUnit = new Dictionary<Guid, decimal>();
            var sharedByUnit = new Dictionary<Guid, decimal>();
            decimal unallocated = 0m;

            const string attrSql = """
                SELECT target_scope_kind, target_unit_id, pool_id, attributed_amount
                FROM business_real_estate.cost_source_attribution
                WHERE development_id = @dev AND state = 'Active';
                """;
            decimal totalPooled = 0m;
            await using (var cmd = new NpgsqlCommand(attrSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("dev", developmentId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var scope = r.GetString(0);
                    var unitId = r.IsDBNull(1) ? (Guid?)null : r.GetGuid(1);
                    var poolId = r.IsDBNull(2) ? (Guid?)null : r.GetGuid(2);
                    var amount = r.GetDecimal(3);
                    if (poolId.HasValue)
                    {
                        totalPooled += amount;
                    }
                    else if (scope == "Unit" && unitId.HasValue)
                    {
                        directByUnit[unitId.Value] = directByUnit.GetValueOrDefault(unitId.Value) + amount;
                    }
                    else
                    {
                        unallocated += amount;
                    }
                }
            }

            const string allocSql = """
                SELECT l.property_unit_id, SUM(l.final_amount)
                FROM business_real_estate.cost_allocation_line l
                JOIN business_real_estate.cost_allocation_run r ON r.id = l.run_id
                WHERE r.development_id = @dev
                GROUP BY l.property_unit_id;
                """;
            decimal totalAllocated = 0m;
            await using (var acmd = new NpgsqlCommand(allocSql, conn, tx))
            {
                acmd.Parameters.AddWithValue("dev", developmentId);
                await using var r = await acmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var uid = r.GetGuid(0);
                    var amt = r.GetDecimal(1);
                    sharedByUnit[uid] = amt;
                    totalAllocated += amt;
                }
            }

            unallocated += Math.Max(0m, totalPooled - totalAllocated);
            return (directByUnit, sharedByUnit, unallocated);
        }, ct);

    private static async Task<IReadOnlyList<CostAllocationRunDto>> ReadAllocationRunsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid? developmentId, Guid? poolId, Guid? runId, CancellationToken ct)
    {
        const string sql = """
            SELECT id, development_id, pool_id, run_number, allocation_method, driver_basis, currency_code,
                   eligible_amount, allocated_amount, unallocated_amount, rounding_residual, total_weight,
                   prior_run_id, is_correction, policy_reference, created_at
            FROM business_real_estate.cost_allocation_run
            WHERE (@dev::uuid IS NULL OR development_id = @dev::uuid)
              AND (@pool::uuid IS NULL OR pool_id = @pool::uuid)
              AND (@id::uuid IS NULL OR id = @id::uuid)
            ORDER BY created_at DESC, id DESC;
            """;
        var runs = new List<CostAllocationRunDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("dev", (object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("pool", (object?)poolId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("id", (object?)runId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                runs.Add(new CostAllocationRunDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5),
                    r.GetString(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9), r.GetDecimal(10),
                    r.GetDecimal(11), r.IsDBNull(12) ? null : r.GetGuid(12), r.GetBoolean(13), r.GetString(14),
                    r.GetFieldValue<DateTimeOffset>(15), Array.Empty<CostAllocationLineDto>()));
            }
        }

        var result = new List<CostAllocationRunDto>(runs.Count);
        foreach (var run in runs)
        {
            const string lineSql = """
                SELECT property_unit_id, unit_code_snapshot, weight, raw_share, rounded_share,
                       residual_adjustment, final_amount, currency_code
                FROM business_real_estate.cost_allocation_line
                WHERE run_id = @run
                ORDER BY unit_code_snapshot ASC, id ASC;
                """;
            var lines = new List<CostAllocationLineDto>();
            await using var lcmd = new NpgsqlCommand(lineSql, conn, tx);
            lcmd.Parameters.AddWithValue("run", run.Id);
            await using var lr = await lcmd.ExecuteReaderAsync(ct);
            while (await lr.ReadAsync(ct))
            {
                lines.Add(new CostAllocationLineDto(
                    lr.GetGuid(0), lr.GetString(1), lr.GetDecimal(2), lr.GetDecimal(3),
                    lr.GetDecimal(4), lr.GetDecimal(5), lr.GetDecimal(6), lr.GetString(7)));
            }
            result.Add(run with { Lines = lines });
        }
        return result;
    }

    private static CostSourceAttributionDto MapAttribution(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3),
        r.GetString(4), r.GetString(5), r.GetString(6), r.IsDBNull(7) ? null : r.GetGuid(7),
        r.GetString(8), r.IsDBNull(9) ? null : r.GetGuid(9), r.IsDBNull(10) ? null : r.GetGuid(10),
        r.GetDecimal(11), r.GetDecimal(12), r.GetString(13), DateOnly.FromDateTime(r.GetDateTime(14)),
        r.GetString(15), r.IsDBNull(16) ? null : r.GetGuid(16), r.GetString(17),
        r.GetFieldValue<DateTimeOffset>(18));

    private async Task<T> ScopedAsync<T>(TenantId tenant, Guid entity, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> run, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using var setCmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true), set_config('app.legal_entity_id', @e, true);", conn, tx);
        setCmd.Parameters.AddWithValue("t", tenant.Value.ToString());
        setCmd.Parameters.AddWithValue("e", entity.ToString());
        await setCmd.ExecuteNonQueryAsync(ct);
        var result = await run(conn, tx);
        await tx.CommitAsync(ct);
        return result;
    }
}
