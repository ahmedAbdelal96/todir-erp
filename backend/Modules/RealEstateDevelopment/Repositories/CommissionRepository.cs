using System.Data;
using System.Globalization;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Services;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class CommissionRepository(NpgsqlDataSource db)
{
    public async Task<IReadOnlyList<CommissionAgreementDto>> ListAgreementsAsync(TenantId tenant, Guid entity, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var list = new List<CommissionAgreementDto>();
            const string sql = """
                SELECT id, legal_entity_id, agreement_code, title, beneficiary_kind, party_id, employment_id,
                       development_id, currency_code, state, version
                FROM business_real_estate.commission_agreement
                ORDER BY agreement_code ASC;
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new CommissionAgreementDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6),
                    r.IsDBNull(7) ? null : r.GetGuid(7), r.GetString(8), r.GetString(9), r.GetInt64(10),
                    Array.Empty<CommissionAgreementVersionDto>()));
            }
            await r.CloseAsync();

            var result = new List<CommissionAgreementDto>(list.Count);
            foreach (var item in list)
            {
                var versions = await ReadAgreementVersionsAsync(conn, tx, item.Id, ct);
                result.Add(item with { Versions = versions });
            }
            return (IReadOnlyList<CommissionAgreementDto>)result;
        }, ct);

    public async Task<CommissionAgreementDto?> GetAgreementAsync(TenantId tenant, Guid entity, Guid agreementId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) => await ReadAgreementAsync(conn, tx, agreementId, ct), ct);

    public async Task<CommissionAgreementDto> CreateAgreementAsync(TenantId tenant, Guid entity, Guid actor, CreateCommissionAgreementRequest input, CancellationToken ct)
    {
        try
        {
            return await ScopedAsync(tenant, entity, async (conn, tx) =>
            {
                var id = Guid.CreateVersion7();
                const string insertSql = """
                    INSERT INTO business_real_estate.commission_agreement (
                        tenant_id, legal_entity_id, id, agreement_code, title, beneficiary_kind,
                        party_id, employment_id, development_id, currency_code, state, version, created_by
                    ) VALUES (
                        @t, @e, @id, @code, @title, @kind,
                        @party, @emp, @dev, @cur, 'Active', 1, @actor
                    );
                    """;
                await using (var cmd = new NpgsqlCommand(insertSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("t", tenant.Value);
                    cmd.Parameters.AddWithValue("e", entity);
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.Parameters.AddWithValue("code", input.AgreementCode);
                    cmd.Parameters.AddWithValue("title", input.Title);
                    cmd.Parameters.AddWithValue("kind", input.BeneficiaryKind);
                    cmd.Parameters.AddWithValue("party", (object?)input.PartyId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("emp", (object?)input.EmploymentId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("dev", (object?)input.DevelopmentId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("cur", input.CurrencyCode);
                    cmd.Parameters.AddWithValue("actor", actor);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                await InsertAgreementVersionAsync(conn, tx, tenant, entity, id, 1, actor,
                    input.EffectiveFrom, input.EffectiveTo, input.RatePercent, input.FixedAmount, input.MaxCapAmount,
                    input.ExcludedComponents ?? Array.Empty<string>(), input.EarningTrigger,
                    input.CollectionThresholdPercent, input.SigningSharePercent, input.ClawbackOnCancellation, input.PolicyReference, ct);

                return (await ReadAgreementAsync(conn, tx, id, ct))!;
            }, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new RealEstateDevelopmentException("realestate.commission_agreement_conflict", 409);
        }
    }

    public async Task<CommissionAgreementDto> AddAgreementVersionAsync(TenantId tenant, Guid entity, Guid agreementId, Guid actor, CreateCommissionAgreementVersionRequest input, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            const string lockSql = "SELECT version FROM business_real_estate.commission_agreement WHERE id = @id FOR UPDATE;";
            await using var lockCmd = new NpgsqlCommand(lockSql, conn, tx);
            lockCmd.Parameters.AddWithValue("id", agreementId);
            var existingVersionObj = await lockCmd.ExecuteScalarAsync(ct);
            if (existingVersionObj is null)
                throw new RealEstateDevelopmentException("realestate.commission_agreement_not_found", 404);
            var currentVersion = (long)existingVersionObj;
            if (currentVersion != input.ExpectedVersion)
                throw new RealEstateDevelopmentException("realestate.concurrency_conflict", 409);

            const string maxSql = "SELECT COALESCE(MAX(version_number), 0) FROM business_real_estate.commission_agreement_version WHERE agreement_id = @id;";
            await using var maxCmd = new NpgsqlCommand(maxSql, conn, tx);
            maxCmd.Parameters.AddWithValue("id", agreementId);
            var nextVersionNumber = Convert.ToInt32(await maxCmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) + 1;

            await InsertAgreementVersionAsync(conn, tx, tenant, entity, agreementId, nextVersionNumber, actor,
                input.EffectiveFrom, input.EffectiveTo, input.RatePercent, input.FixedAmount, input.MaxCapAmount,
                input.ExcludedComponents ?? Array.Empty<string>(), input.EarningTrigger,
                input.CollectionThresholdPercent, input.SigningSharePercent, input.ClawbackOnCancellation, input.PolicyReference, ct);

            const string updSql = "UPDATE business_real_estate.commission_agreement SET version = version + 1, updated_at = clock_timestamp() WHERE id = @id;";
            await using var updCmd = new NpgsqlCommand(updSql, conn, tx);
            updCmd.Parameters.AddWithValue("id", agreementId);
            await updCmd.ExecuteNonQueryAsync(ct);

            return (await ReadAgreementAsync(conn, tx, agreementId, ct))!;
        }, ct);

    public async Task<IReadOnlyList<ContractAttributionDto>> ListContractAttributionsAsync(TenantId tenant, Guid entity, Guid contractId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) => await ReadContractAttributionsAsync(conn, tx, contractId, ct), ct);

    public async Task<ContractAttributionDto> RecordContractAttributionAsync(
        TenantId tenant,
        Guid entity,
        Guid contractId,
        int contractRevision,
        Guid actor,
        RecordContractAttributionRequest input,
        IReadOnlyList<(Guid AgreementId, Guid AgreementVersionId, string BeneficiaryKind, Guid? PartyId, Guid? EmploymentId, decimal SplitPercent, string RoleLabel)> splits,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", conn, tx))
            {
                lockCmd.Parameters.AddWithValue("k", $"re-attr:{tenant.Value:N}:{entity:N}:{contractId:N}");
                await lockCmd.ExecuteNonQueryAsync(ct);
            }

            if (!input.MarkDisputed)
            {
                const string supersedeSql = """
                    UPDATE business_real_estate.contract_attribution
                    SET state = 'Superseded', version = version + 1, updated_at = clock_timestamp()
                    WHERE contract_id = @c AND state = 'Active';
                    """;
                await using var supCmd = new NpgsqlCommand(supersedeSql, conn, tx);
                supCmd.Parameters.AddWithValue("c", contractId);
                await supCmd.ExecuteNonQueryAsync(ct);
            }

            var attrId = Guid.CreateVersion7();
            var state = input.MarkDisputed ? "Disputed" : "Active";
            const string insertAttrSql = """
                INSERT INTO business_real_estate.contract_attribution (
                    tenant_id, legal_entity_id, id, contract_id, contract_revision, crm_reference,
                    attribution_mode, state, dispute_reason, evidence_reference, version, created_by
                ) VALUES (
                    @t, @e, @id, @c, @rev, @crm,
                    @mode, @state, @reason, @ev, 1, @actor
                );
                """;
            await using (var cmd = new NpgsqlCommand(insertAttrSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("t", tenant.Value);
                cmd.Parameters.AddWithValue("e", entity);
                cmd.Parameters.AddWithValue("id", attrId);
                cmd.Parameters.AddWithValue("c", contractId);
                cmd.Parameters.AddWithValue("rev", contractRevision);
                cmd.Parameters.AddWithValue("crm", (object?)input.CrmReference ?? DBNull.Value);
                cmd.Parameters.AddWithValue("mode", input.AttributionMode);
                cmd.Parameters.AddWithValue("state", state);
                cmd.Parameters.AddWithValue("reason", (object?)input.DisputeReason ?? DBNull.Value);
                cmd.Parameters.AddWithValue("ev", input.EvidenceReference);
                cmd.Parameters.AddWithValue("actor", actor);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            const string insertSplitSql = """
                INSERT INTO business_real_estate.contract_attribution_split (
                    tenant_id, legal_entity_id, id, attribution_id, agreement_id, agreement_version_id,
                    beneficiary_kind, party_id, employment_id, split_percent, role_label
                ) VALUES (
                    @t, @e, @id, @attr, @ag, @agv,
                    @kind, @party, @emp, @pct, @role
                );
                """;
            foreach (var s in splits)
            {
                await using var scmd = new NpgsqlCommand(insertSplitSql, conn, tx);
                scmd.Parameters.AddWithValue("t", tenant.Value);
                scmd.Parameters.AddWithValue("e", entity);
                scmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
                scmd.Parameters.AddWithValue("attr", attrId);
                scmd.Parameters.AddWithValue("ag", s.AgreementId);
                scmd.Parameters.AddWithValue("agv", s.AgreementVersionId);
                scmd.Parameters.AddWithValue("kind", s.BeneficiaryKind);
                scmd.Parameters.AddWithValue("party", (object?)s.PartyId ?? DBNull.Value);
                scmd.Parameters.AddWithValue("emp", (object?)s.EmploymentId ?? DBNull.Value);
                scmd.Parameters.AddWithValue("pct", s.SplitPercent);
                scmd.Parameters.AddWithValue("role", s.RoleLabel);
                await scmd.ExecuteNonQueryAsync(ct);
            }

            var list = await ReadContractAttributionsAsync(conn, tx, contractId, ct);
            return list.Single(x => x.Id == attrId);
        }, ct);

    public async Task<IReadOnlyList<CommissionEntitlementDto>> ListEntitlementsAsync(TenantId tenant, Guid entity, Guid? contractId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) => await ReadEntitlementsAsync(conn, tx, contractId, null, ct), ct);

    public async Task<CommissionEntitlementDto?> GetEntitlementAsync(TenantId tenant, Guid entity, Guid entitlementId, CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var list = await ReadEntitlementsAsync(conn, tx, null, entitlementId, ct);
            return list.SingleOrDefault();
        }, ct);

    public async Task<IReadOnlyList<CommissionEntitlementDto>> UpsertCalculatedEntitlementsAsync(
        TenantId tenant,
        Guid entity,
        Guid actor,
        IReadOnlyList<(
            Guid ContractId,
            Guid AttributionId,
            Guid SplitId,
            Guid AgreementId,
            Guid AgreementVersionId,
            string SourceOccurrenceKey,
            string StageCode,
            decimal CommissionBaseAmount,
            decimal ExcludedAmount,
            decimal CalculatedAmount,
            decimal EarnedAmount,
            string CurrencyCode,
            decimal QualifiedCollectedAmount,
            string EvidenceReference)> items,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var ids = new List<Guid>(items.Count);
            foreach (var item in items)
            {
                await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", conn, tx))
                {
                    lockCmd.Parameters.AddWithValue("k", $"re-comm:{tenant.Value:N}:{entity:N}:{item.SourceOccurrenceKey}");
                    await lockCmd.ExecuteNonQueryAsync(ct);
                }

                const string findSql = "SELECT id FROM business_real_estate.commission_entitlement WHERE source_occurrence_key = @k;";
                await using var findCmd = new NpgsqlCommand(findSql, conn, tx);
                findCmd.Parameters.AddWithValue("k", item.SourceOccurrenceKey);
                var existingObj = await findCmd.ExecuteScalarAsync(ct);
                if (existingObj is Guid existingId)
                {
                    ids.Add(existingId);
                    continue;
                }

                var entId = Guid.CreateVersion7();
                const string insSql = """
                    INSERT INTO business_real_estate.commission_entitlement (
                        tenant_id, legal_entity_id, id, contract_id, attribution_id, split_id,
                        agreement_id, agreement_version_id, source_occurrence_key, stage_code,
                        commission_base_amount, excluded_amount, calculated_amount, earned_amount,
                        payable_amount, paid_amount, recoverable_amount, recovered_amount,
                        currency_code, qualified_collected_amount, evidence_reference, version, created_by
                    ) VALUES (
                        @t, @e, @id, @c, @attr, @split,
                        @ag, @agv, @skey, @stage,
                        @base, @excl, @calc, @earned,
                        0, 0, 0, 0,
                        @cur, @qcol, @ev, 1, @actor
                    );
                    """;
                await using (var cmd = new NpgsqlCommand(insSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("t", tenant.Value);
                    cmd.Parameters.AddWithValue("e", entity);
                    cmd.Parameters.AddWithValue("id", entId);
                    cmd.Parameters.AddWithValue("c", item.ContractId);
                    cmd.Parameters.AddWithValue("attr", item.AttributionId);
                    cmd.Parameters.AddWithValue("split", item.SplitId);
                    cmd.Parameters.AddWithValue("ag", item.AgreementId);
                    cmd.Parameters.AddWithValue("agv", item.AgreementVersionId);
                    cmd.Parameters.AddWithValue("skey", item.SourceOccurrenceKey);
                    cmd.Parameters.AddWithValue("stage", item.StageCode);
                    cmd.Parameters.AddWithValue("base", item.CommissionBaseAmount);
                    cmd.Parameters.AddWithValue("excl", item.ExcludedAmount);
                    cmd.Parameters.AddWithValue("calc", item.CalculatedAmount);
                    cmd.Parameters.AddWithValue("earned", item.EarnedAmount);
                    cmd.Parameters.AddWithValue("cur", item.CurrencyCode);
                    cmd.Parameters.AddWithValue("qcol", item.QualifiedCollectedAmount);
                    cmd.Parameters.AddWithValue("ev", item.EvidenceReference);
                    cmd.Parameters.AddWithValue("actor", actor);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                await InsertEventAsync(conn, tx, tenant, entity, entId, "Calculated", item.CalculatedAmount,
                    item.CurrencyCode, null, null, $"calc:{item.SourceOccurrenceKey}", item.EvidenceReference, actor, ct);

                if (item.EarnedAmount > 0m)
                {
                    await InsertEventAsync(conn, tx, tenant, entity, entId, "EarnedProgressed", item.EarnedAmount,
                        item.CurrencyCode, null, null, $"earn-init:{item.SourceOccurrenceKey}", item.EvidenceReference, actor, ct);
                }

                ids.Add(entId);
            }

            var result = new List<CommissionEntitlementDto>(ids.Count);
            foreach (var id in ids)
            {
                var found = (await ReadEntitlementsAsync(conn, tx, null, id, ct)).Single();
                result.Add(found);
            }
            return (IReadOnlyList<CommissionEntitlementDto>)result;
        }, ct);

    public async Task<CommissionEntitlementDto> ProgressEntitlementAsync(
        TenantId tenant,
        Guid entity,
        Guid entitlementId,
        Guid actor,
        string operationKey,
        string newStageCode,
        decimal newEarnedAmount,
        decimal newQualifiedCollectedAmount,
        string evidenceReference,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var existingEvent = await FindEntitlementIdByOperationKeyAsync(conn, tx, operationKey, ct);
            if (existingEvent.HasValue)
                return (await ReadEntitlementsAsync(conn, tx, null, existingEvent.Value, ct)).Single();
            const string lockSql = """
                SELECT stage_code, earned_amount, currency_code, payable_amount, paid_amount
                FROM business_real_estate.commission_entitlement
                WHERE id = @id FOR UPDATE;
                """;
            string currentStage;
            decimal currentEarned;
            string currency;
            decimal payableAmount;
            decimal paidAmount;
            await using (var cmd = new NpgsqlCommand(lockSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("id", entitlementId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found", 404);
                currentStage = r.GetString(0);
                currentEarned = r.GetDecimal(1);
                currency = r.GetString(2);
                payableAmount = r.GetDecimal(3);
                paidAmount = r.GetDecimal(4);
            }

            var effectiveEarned = Math.Max(currentEarned, newEarnedAmount);
            var effectiveStage = paidAmount > 0m || payableAmount > 0m ? currentStage : newStageCode;

            const string updSql = """
                UPDATE business_real_estate.commission_entitlement
                SET stage_code = @stage,
                    earned_amount = @earned,
                    qualified_collected_amount = GREATEST(qualified_collected_amount, @qcol),
                    version = version + 1,
                    updated_at = clock_timestamp()
                WHERE id = @id;
                """;
            await using (var ucmd = new NpgsqlCommand(updSql, conn, tx))
            {
                ucmd.Parameters.AddWithValue("stage", effectiveStage);
                ucmd.Parameters.AddWithValue("earned", effectiveEarned);
                ucmd.Parameters.AddWithValue("qcol", newQualifiedCollectedAmount);
                ucmd.Parameters.AddWithValue("id", entitlementId);
                await ucmd.ExecuteNonQueryAsync(ct);
            }

            var delta = effectiveEarned - currentEarned;
            await InsertEventAsync(conn, tx, tenant, entity, entitlementId, "EarnedProgressed", delta,
                currency, null, null, operationKey, evidenceReference, actor, ct);

            return (await ReadEntitlementsAsync(conn, tx, null, entitlementId, ct)).Single();
        }, ct);

    public async Task<CommissionEntitlementDto> RecordSettlementRequestAsync(
        TenantId tenant,
        Guid entity,
        Guid entitlementId,
        Guid actor,
        string operationKey,
        decimal requestedPayableAmount,
        string ownerModule,
        string ownerReference,
        string evidenceReference,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var existingEvent = await FindEntitlementIdByOperationKeyAsync(conn, tx, operationKey, ct);
            if (existingEvent.HasValue)
                return (await ReadEntitlementsAsync(conn, tx, null, existingEvent.Value, ct)).Single();

            const string lockSql = "SELECT earned_amount, payable_amount, currency_code FROM business_real_estate.commission_entitlement WHERE id = @id FOR UPDATE;";
            decimal earnedAmount;
            decimal currentPayable;
            string currency;
            await using (var cmd = new NpgsqlCommand(lockSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("id", entitlementId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found", 404);
                earnedAmount = r.GetDecimal(0);
                currentPayable = r.GetDecimal(1);
                currency = r.GetString(2);
            }

            if (requestedPayableAmount <= 0m || requestedPayableAmount > earnedAmount)
                throw new RealEstateDevelopmentException("realestate.commission_not_eligible", 409);

            const string updSql = """
                UPDATE business_real_estate.commission_entitlement
                SET stage_code = 'ApprovedPayable',
                    payable_amount = @payable,
                    owner_settlement_module = @omod,
                    owner_settlement_ref = @oref,
                    version = version + 1,
                    updated_at = clock_timestamp()
                WHERE id = @id;
                """;
            await using (var ucmd = new NpgsqlCommand(updSql, conn, tx))
            {
                ucmd.Parameters.AddWithValue("payable", requestedPayableAmount);
                ucmd.Parameters.AddWithValue("omod", ownerModule);
                ucmd.Parameters.AddWithValue("oref", ownerReference);
                ucmd.Parameters.AddWithValue("id", entitlementId);
                await ucmd.ExecuteNonQueryAsync(ct);
            }

            await InsertEventAsync(conn, tx, tenant, entity, entitlementId, "PayableRequested", requestedPayableAmount - currentPayable,
                currency, ownerModule, ownerReference, operationKey, evidenceReference, actor, ct);

            return (await ReadEntitlementsAsync(conn, tx, null, entitlementId, ct)).Single();
        }, ct);

    public async Task<CommissionEntitlementDto> RecordClawbackAsync(
        TenantId tenant,
        Guid entity,
        Guid entitlementId,
        Guid actor,
        string operationKey,
        decimal clawbackAmount,
        string evidenceReference,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            var existingEvent = await FindEntitlementIdByOperationKeyAsync(conn, tx, operationKey, ct);
            if (existingEvent.HasValue)
                return (await ReadEntitlementsAsync(conn, tx, null, existingEvent.Value, ct)).Single();

            const string lockSql = "SELECT earned_amount, payable_amount, paid_amount, recoverable_amount, currency_code FROM business_real_estate.commission_entitlement WHERE id = @id FOR UPDATE;";
            decimal earnedAmount, payableAmount, paidAmount, currentRecoverable;
            string currency;
            await using (var cmd = new NpgsqlCommand(lockSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("id", entitlementId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found", 404);
                earnedAmount = r.GetDecimal(0);
                payableAmount = r.GetDecimal(1);
                paidAmount = r.GetDecimal(2);
                currentRecoverable = r.GetDecimal(3);
                currency = r.GetString(4);
            }

            var maxExposure = Math.Max(earnedAmount, Math.Max(payableAmount, paidAmount));
            if (clawbackAmount <= 0m || currentRecoverable + clawbackAmount > maxExposure)
                throw new RealEstateDevelopmentException("realestate.commission_clawback_invalid", 409);

            const string updSql = """
                UPDATE business_real_estate.commission_entitlement
                SET recoverable_amount = recoverable_amount + @amt,
                    version = version + 1,
                    updated_at = clock_timestamp()
                WHERE id = @id;
                """;
            await using (var ucmd = new NpgsqlCommand(updSql, conn, tx))
            {
                ucmd.Parameters.AddWithValue("amt", clawbackAmount);
                ucmd.Parameters.AddWithValue("id", entitlementId);
                await ucmd.ExecuteNonQueryAsync(ct);
            }

            await InsertEventAsync(conn, tx, tenant, entity, entitlementId, "ClawbackRecorded", clawbackAmount,
                currency, null, null, operationKey, evidenceReference, actor, ct);

            return (await ReadEntitlementsAsync(conn, tx, null, entitlementId, ct)).Single();
        }, ct);

    public async Task<CommissionEntitlementDto> RecordPaidAsync(TenantId tenant,Guid entity,Guid entitlementId,
        Guid actor,string operationKey,decimal amount,Guid paymentId,string evidenceReference,CancellationToken ct) =>
        await ScopedAsync(tenant,entity,async(conn,tx) =>
        {
            await using (var ownerLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended(@identity,0))",conn,tx))
            {
                ownerLock.Parameters.AddWithValue("identity",$"{tenant.Value:D}:{entity:D}:commission-paid:{paymentId:D}");
                await ownerLock.ExecuteNonQueryAsync(ct);
            }
            await using var lockRow = new NpgsqlCommand("""
                SELECT payable_amount,paid_amount,currency_code FROM business_real_estate.commission_entitlement
                WHERE tenant_id=@tenant AND legal_entity_id=@entity AND id=@id FOR UPDATE
                """,conn,tx);
            lockRow.Parameters.AddWithValue("tenant",tenant.Value);
            lockRow.Parameters.AddWithValue("entity",entity);
            lockRow.Parameters.AddWithValue("id",entitlementId);
            await using var reader = await lockRow.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found",404);
            var payable = reader.GetDecimal(0);
            var paid = reader.GetDecimal(1);
            var currency = reader.GetString(2);
            await reader.CloseAsync();
            if (await IsReplayAsync(conn,tx,operationKey,amount,paymentId.ToString("D"),evidenceReference,ct))
                return (await ReadEntitlementsAsync(conn,tx,null,entitlementId,ct)).Single();
            if (amount <= 0 || paid + amount > payable)
                throw new RealEstateDevelopmentException("realestate.commission_payment_mismatch",409);
            await using var duplicate = new NpgsqlCommand("""
                SELECT EXISTS(SELECT 1 FROM business_real_estate.commission_event
                    WHERE tenant_id=@tenant AND legal_entity_id=@entity AND event_kind='Settled'
                      AND owner_module='payments' AND owner_reference=@payment)
                """,conn,tx);
            duplicate.Parameters.AddWithValue("tenant",tenant.Value);
            duplicate.Parameters.AddWithValue("entity",entity);
            duplicate.Parameters.AddWithValue("payment",paymentId.ToString("D"));
            if ((bool)(await duplicate.ExecuteScalarAsync(ct))!)
                throw new RealEstateDevelopmentException("realestate.commission_payment_already_used",409);
            await using var update = new NpgsqlCommand("""
                UPDATE business_real_estate.commission_entitlement SET paid_amount=paid_amount+@amount,
                    version=version+1,updated_at=clock_timestamp()
                WHERE tenant_id=@tenant AND legal_entity_id=@entity AND id=@id
                """,conn,tx);
            update.Parameters.AddWithValue("amount",amount);
            update.Parameters.AddWithValue("tenant",tenant.Value);
            update.Parameters.AddWithValue("entity",entity);
            update.Parameters.AddWithValue("id",entitlementId);
            await update.ExecuteNonQueryAsync(ct);
            await InsertEventAsync(conn,tx,tenant,entity,entitlementId,"Settled",amount,currency,"payments",
                paymentId.ToString("D"),operationKey,evidenceReference,actor,ct);
            return (await ReadEntitlementsAsync(conn,tx,null,entitlementId,ct)).Single();
        },ct);

    public async Task<CommissionEntitlementDto> RecordRecoveryAsync(
        TenantId tenant,
        Guid entity,
        Guid entitlementId,
        Guid actor,
        string operationKey,
        decimal recoveredAmount,
        string? ownerModule,
        string? ownerReference,
        string evidenceReference,
        CancellationToken ct) =>
        await ScopedAsync(tenant, entity, async (conn, tx) =>
        {
            if (ownerModule == "payments" && !string.IsNullOrWhiteSpace(ownerReference))
            {
                await using var ownerLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended(@identity,0))",conn,tx);
                ownerLock.Parameters.AddWithValue("identity",$"{tenant.Value:D}:{entity:D}:commission-recovered:{ownerReference}");
                await ownerLock.ExecuteNonQueryAsync(ct);
            }
            if (ownerModule != "payments" || string.IsNullOrWhiteSpace(ownerReference))
                throw new RealEstateDevelopmentException("realestate.owner_receipt_required",409);
            const string lockSql = "SELECT recoverable_amount, recovered_amount, stage_code, currency_code FROM business_real_estate.commission_entitlement WHERE id = @id FOR UPDATE;";
            decimal recoverableAmount, currentRecovered;
            string currentStage, currency;
            await using (var cmd = new NpgsqlCommand(lockSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("id", entitlementId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new RealEstateDevelopmentException("realestate.commission_entitlement_not_found", 404);
                recoverableAmount = r.GetDecimal(0);
                currentRecovered = r.GetDecimal(1);
                currentStage = r.GetString(2);
                currency = r.GetString(3);
            }

            // The row lock serializes retries and receipt reuse checks for this entitlement.
            if (await IsReplayAsync(conn,tx,operationKey,recoveredAmount,ownerReference,evidenceReference,ct))
                return (await ReadEntitlementsAsync(conn,tx,null,entitlementId,ct)).Single();
            await using (var duplicate = new NpgsqlCommand("""
                SELECT EXISTS(SELECT 1 FROM business_real_estate.commission_event
                    WHERE tenant_id=@tenant AND legal_entity_id=@entity AND event_kind='Recovered'
                      AND owner_module='payments' AND owner_reference=@reference)
                """,conn,tx))
            {
                duplicate.Parameters.AddWithValue("tenant",tenant.Value);
                duplicate.Parameters.AddWithValue("entity",entity);
                duplicate.Parameters.AddWithValue("reference",ownerReference);
                if ((bool)(await duplicate.ExecuteScalarAsync(ct))!)
                    throw new RealEstateDevelopmentException("realestate.owner_receipt_already_used",409);
            }

            if (recoveredAmount <= 0m || currentRecovered + recoveredAmount > recoverableAmount)
                throw new RealEstateDevelopmentException("realestate.commission_recovery_invalid", 409);

            var nextRecovered = currentRecovered + recoveredAmount;
            var nextStage = nextRecovered >= recoverableAmount ? "Recovered" : currentStage;

            const string updSql = """
                UPDATE business_real_estate.commission_entitlement
                SET recovered_amount = @rec,
                    stage_code = @stage,
                    version = version + 1,
                    updated_at = clock_timestamp()
                WHERE id = @id;
                """;
            await using (var ucmd = new NpgsqlCommand(updSql, conn, tx))
            {
                ucmd.Parameters.AddWithValue("rec", nextRecovered);
                ucmd.Parameters.AddWithValue("stage", nextStage);
                ucmd.Parameters.AddWithValue("id", entitlementId);
                await ucmd.ExecuteNonQueryAsync(ct);
            }

            await InsertEventAsync(conn, tx, tenant, entity, entitlementId, "Recovered", recoveredAmount,
                currency, ownerModule, ownerReference, operationKey, evidenceReference, actor, ct);

            return (await ReadEntitlementsAsync(conn, tx, null, entitlementId, ct)).Single();
        }, ct);

    private static async Task InsertAgreementVersionAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, TenantId tenant, Guid entity, Guid agreementId,
        int versionNumber, Guid actor, DateOnly effectiveFrom, DateOnly? effectiveTo,
        decimal ratePercent, decimal? fixedAmount, decimal? maxCapAmount, IReadOnlyList<string> excludedComponents,
        string earningTrigger, decimal? collectionThresholdPercent, decimal? signingSharePercent,
        bool clawbackOnCancellation, string policyReference, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO business_real_estate.commission_agreement_version (
                tenant_id, legal_entity_id, id, agreement_id, version_number,
                effective_from, effective_to, rate_percent, fixed_amount, max_cap_amount,
                excluded_components, earning_trigger, collection_threshold_percent, signing_share_percent,
                clawback_on_cancellation, policy_reference, created_by
            ) VALUES (
                @t, @e, @id, @ag, @vn,
                @ef, @et, @rate, @fix, @cap,
                @excl, @trig, @cthr, @sshr,
                @claw, @pol, @actor
            );
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("t", tenant.Value);
        cmd.Parameters.AddWithValue("e", entity);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("ag", agreementId);
        cmd.Parameters.AddWithValue("vn", versionNumber);
        cmd.Parameters.AddWithValue("ef", effectiveFrom);
        cmd.Parameters.AddWithValue("et", (object?)effectiveTo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("rate", ratePercent);
        cmd.Parameters.AddWithValue("fix", (object?)fixedAmount ?? DBNull.Value);
        cmd.Parameters.AddWithValue("cap", (object?)maxCapAmount ?? DBNull.Value);
        cmd.Parameters.AddWithValue("excl", excludedComponents.ToArray());
        cmd.Parameters.AddWithValue("trig", earningTrigger);
        cmd.Parameters.AddWithValue("cthr", (object?)collectionThresholdPercent ?? DBNull.Value);
        cmd.Parameters.AddWithValue("sshr", (object?)signingSharePercent ?? DBNull.Value);
        cmd.Parameters.AddWithValue("claw", clawbackOnCancellation);
        cmd.Parameters.AddWithValue("pol", policyReference);
        cmd.Parameters.AddWithValue("actor", actor);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<CommissionAgreementDto?> ReadAgreementAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid agreementId, CancellationToken ct)
    {
        const string sql = """
            SELECT id, legal_entity_id, agreement_code, title, beneficiary_kind, party_id, employment_id,
                   development_id, currency_code, state, version
            FROM business_real_estate.commission_agreement
            WHERE id = @id;
            """;
        CommissionAgreementDto? item = null;
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", agreementId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                item = new CommissionAgreementDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6),
                    r.IsDBNull(7) ? null : r.GetGuid(7), r.GetString(8), r.GetString(9), r.GetInt64(10),
                    Array.Empty<CommissionAgreementVersionDto>());
            }
        }
        if (item is null) return null;
        var versions = await ReadAgreementVersionsAsync(conn, tx, agreementId, ct);
        return item with { Versions = versions };
    }

    private static async Task<IReadOnlyList<CommissionAgreementVersionDto>> ReadAgreementVersionsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid agreementId, CancellationToken ct)
    {
        const string sql = """
            SELECT id, version_number, effective_from, effective_to, rate_percent, fixed_amount, max_cap_amount,
                   excluded_components, earning_trigger, collection_threshold_percent, signing_share_percent,
                   clawback_on_cancellation, policy_reference, created_at
            FROM business_real_estate.commission_agreement_version
            WHERE agreement_id = @ag
            ORDER BY version_number DESC;
            """;
        var list = new List<CommissionAgreementVersionDto>();
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("ag", agreementId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new CommissionAgreementVersionDto(
                r.GetGuid(0),
                r.GetInt32(1),
                DateOnly.FromDateTime(r.GetDateTime(2)),
                r.IsDBNull(3) ? null : DateOnly.FromDateTime(r.GetDateTime(3)),
                r.GetDecimal(4),
                r.IsDBNull(5) ? null : r.GetDecimal(5),
                r.IsDBNull(6) ? null : r.GetDecimal(6),
                r.GetFieldValue<string[]>(7),
                r.GetString(8),
                r.IsDBNull(9) ? null : r.GetDecimal(9),
                r.IsDBNull(10) ? null : r.GetDecimal(10),
                r.GetBoolean(11),
                r.GetString(12),
                r.GetFieldValue<DateTimeOffset>(13)));
        }
        return list;
    }

    private static async Task<IReadOnlyList<ContractAttributionDto>> ReadContractAttributionsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid contractId, CancellationToken ct)
    {
        const string sql = """
            SELECT id, contract_id, contract_revision, crm_reference, attribution_mode, state,
                   dispute_reason, evidence_reference, version, created_at
            FROM business_real_estate.contract_attribution
            WHERE contract_id = @c
            ORDER BY created_at DESC;
            """;
        var rows = new List<(Guid Id, Guid ContractId, int Rev, string? Crm, string Mode, string State, string? Reason, string Ev, long Ver, DateTimeOffset CreatedAt)>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("c", contractId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                rows.Add((r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetString(3),
                    r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6),
                    r.GetString(7), r.GetInt64(8), r.GetFieldValue<DateTimeOffset>(9)));
            }
        }

        var result = new List<ContractAttributionDto>(rows.Count);
        foreach (var row in rows)
        {
            const string splitSql = """
                SELECT id, agreement_id, agreement_version_id, beneficiary_kind, party_id, employment_id, split_percent, role_label
                FROM business_real_estate.contract_attribution_split
                WHERE attribution_id = @attr
                ORDER BY split_percent DESC, id ASC;
                """;
            var splits = new List<ContractAttributionSplitDto>();
            await using var scmd = new NpgsqlCommand(splitSql, conn, tx);
            scmd.Parameters.AddWithValue("attr", row.Id);
            await using var sr = await scmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
            {
                splits.Add(new ContractAttributionSplitDto(
                    sr.GetGuid(0), sr.GetGuid(1), sr.GetGuid(2), sr.GetString(3),
                    sr.IsDBNull(4) ? null : sr.GetGuid(4), sr.IsDBNull(5) ? null : sr.GetGuid(5),
                    sr.GetDecimal(6), sr.GetString(7)));
            }

            result.Add(new ContractAttributionDto(
                row.Id, row.ContractId, row.Rev, row.Crm, row.Mode, row.State,
                row.Reason, row.Ev, row.Ver, splits, row.CreatedAt));
        }
        return result;
    }

    private static async Task<IReadOnlyList<CommissionEntitlementDto>> ReadEntitlementsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid? contractId, Guid? entitlementId, CancellationToken ct)
    {
        const string sql = """
            SELECT id, contract_id, attribution_id, split_id, agreement_id, agreement_version_id,
                   stage_code, commission_base_amount, excluded_amount, calculated_amount, earned_amount,
                   payable_amount, paid_amount, recoverable_amount, recovered_amount, currency_code,
                   qualified_collected_amount, owner_settlement_module, owner_settlement_ref,
                   evidence_reference, version
            FROM business_real_estate.commission_entitlement
            WHERE (@c::uuid IS NULL OR contract_id = @c::uuid)
              AND (@id::uuid IS NULL OR id = @id::uuid)
            ORDER BY created_at DESC;
            """;
        var items = new List<CommissionEntitlementDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("c", (object?)contractId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("id", (object?)entitlementId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new CommissionEntitlementDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetGuid(4), r.GetGuid(5),
                    r.GetString(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9), r.GetDecimal(10),
                    r.GetDecimal(11), r.GetDecimal(12), r.GetDecimal(13), r.GetDecimal(14), r.GetString(15),
                    r.GetDecimal(16), r.IsDBNull(17) ? null : r.GetString(17), r.IsDBNull(18) ? null : r.GetString(18),
                    r.GetString(19), r.GetInt64(20), Array.Empty<CommissionEventDto>()));
            }
        }

        var result = new List<CommissionEntitlementDto>(items.Count);
        foreach (var item in items)
        {
            const string evSql = """
                SELECT id, event_kind, amount_delta, currency_code, owner_module, owner_reference, evidence_reference, created_at
                FROM business_real_estate.commission_event
                WHERE entitlement_id = @ent
                ORDER BY created_at ASC, id ASC;
                """;
            var events = new List<CommissionEventDto>();
            await using var ecmd = new NpgsqlCommand(evSql, conn, tx);
            ecmd.Parameters.AddWithValue("ent", item.Id);
            await using var er = await ecmd.ExecuteReaderAsync(ct);
            while (await er.ReadAsync(ct))
            {
                events.Add(new CommissionEventDto(
                    er.GetGuid(0), er.GetString(1), er.GetDecimal(2), er.GetString(3),
                    er.IsDBNull(4) ? null : er.GetString(4), er.IsDBNull(5) ? null : er.GetString(5),
                    er.GetString(6), er.GetFieldValue<DateTimeOffset>(7)));
            }
            result.Add(item with { Events = events });
        }
        return result;
    }

    private static async Task<bool> IsReplayAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string key,
        decimal amount, string reference, string evidence, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT amount_delta = $2 AND owner_reference = $3 AND evidence_reference = $4
            FROM business_real_estate.commission_event WHERE operation_key = $1
            """, conn, tx);
        command.Parameters.AddWithValue(key);
        command.Parameters.AddWithValue(amount);
        command.Parameters.AddWithValue(reference);
        command.Parameters.AddWithValue(evidence);
        var result = await command.ExecuteScalarAsync(ct);
        if (result is null) return false;
        if (result is not true) throw new RealEstateDevelopmentException("realestate.idempotency_conflict", 409);
        return true;
    }

    private static async Task<Guid?> FindEntitlementIdByOperationKeyAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string operationKey, CancellationToken ct)
    {
        const string sql = "SELECT entitlement_id FROM business_real_estate.commission_event WHERE operation_key = @k;";
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("k", operationKey);
        var obj = await cmd.ExecuteScalarAsync(ct);
        return obj is Guid id ? id : null;
    }

    private static async Task InsertEventAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, TenantId tenant, Guid entity, Guid entitlementId,
        string eventKind, decimal amountDelta, string currencyCode, string? ownerModule, string? ownerReference,
        string operationKey, string evidenceReference, Guid actor, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO business_real_estate.commission_event (
                tenant_id, legal_entity_id, id, entitlement_id, event_kind, amount_delta, currency_code,
                owner_module, owner_reference, operation_key, evidence_reference, actor_id
            ) VALUES (
                @t, @e, @id, @ent, @kind, @delta, @cur,
                @omod, @oref, @okey, @ev, @actor
            );
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("t", tenant.Value);
        cmd.Parameters.AddWithValue("e", entity);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("ent", entitlementId);
        cmd.Parameters.AddWithValue("kind", eventKind);
        cmd.Parameters.AddWithValue("delta", amountDelta);
        cmd.Parameters.AddWithValue("cur", currencyCode);
        cmd.Parameters.AddWithValue("omod", (object?)ownerModule ?? DBNull.Value);
        cmd.Parameters.AddWithValue("oref", (object?)ownerReference ?? DBNull.Value);
        cmd.Parameters.AddWithValue("okey", operationKey);
        cmd.Parameters.AddWithValue("ev", evidenceReference);
        cmd.Parameters.AddWithValue("actor", actor);
        await cmd.ExecuteNonQueryAsync(ct);
    }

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
