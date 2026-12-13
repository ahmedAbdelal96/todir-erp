using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Manufacturing.Repositories;

public sealed partial class ManufacturingRepository
{
    public Task<OutputCostAllocationPolicyResponse> CreateOutputCostAllocationPolicyAsync(
        TenantId tenant, Guid actor, Guid legalEntityId, Guid plantId, CreateOutputCostAllocationPolicyRequest request, CancellationToken ct) =>
        coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var rules = request.Lines.Select(line => new OutputCostAllocationRule(
                Guid.CreateVersion7(), line.OutputType, line.ProductVariantId, line.PlannedBaseQuantity, line.AllocationBasis, line.AllocationValue)).ToArray();
            ManufacturingOutputCostAllocation.ValidatePolicy(request.ResidualTreatment, request.LossTreatment, rules);
            if (!await ScalarAsync<bool>(context,
                    "select exists(select 1 from business_manufacturing.plant where tenant_id=$1 and id=$2 and legal_entity_id=$3 and state='Active')",
                    token, tenant.Value, plantId, legalEntityId))
                throw new ManufacturingException("manufacturing.plant_not_found");
            var configuredCurrency = await ScalarAsync<string?>(context,
                "select base_currency_code from platform.legal_entity where tenant_id=$1 and id=$2", token, tenant.Value, legalEntityId);
            if (string.IsNullOrWhiteSpace(configuredCurrency) || configuredCurrency.Trim().Length != 3)
                throw new ManufacturingException("manufacturing.legal_entity_currency_missing");
            configuredCurrency = configuredCurrency.Trim().ToUpperInvariant();

            await ExecuteAsync(context, "select pg_advisory_xact_lock(hashtextextended($1,0))", token,
                $"manufacturing-output-policy:{tenant.Value:D}:{legalEntityId:D}:{plantId:D}");
            var version = await ScalarAsync<int>(context,
                "select coalesce(max(version),0)+1 from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3",
                token, tenant.Value, legalEntityId, plantId);
            var id = Guid.CreateVersion7();
            await ExecuteAsync(context,
                "insert into business_manufacturing.output_cost_allocation_policy(tenant_id,id,legal_entity_id,plant_id,version,effective_from,currency_code,residual_treatment,loss_treatment,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)",
                token, tenant.Value, id, legalEntityId, plantId, version, request.EffectiveFrom, configuredCurrency, request.ResidualTreatment, request.LossTreatment, actor);
            var lines = new List<OutputCostAllocationPolicyLineResponse>(rules.Length);
            for (var i = 0; i < rules.Length; i++)
            {
                var rule = rules[i];
                await ExecuteAsync(context,
                    "insert into business_manufacturing.output_cost_allocation_policy_line(tenant_id,id,policy_id,sequence_no,output_type,product_variant_id,planned_base_quantity,allocation_basis,allocation_value) values($1,$2,$3,$4,$5,$6,$7,$8,$9)",
                    token, tenant.Value, rule.Id, id, i + 1, rule.OutputType, Db(rule.ProductVariantId), rule.PlannedBaseQuantity, rule.Basis, rule.Value);
                lines.Add(new(rule.Id, rule.OutputType, rule.ProductVariantId, rule.PlannedBaseQuantity, rule.Basis, rule.Value));
            }
            await AuditAsync(context, tenant.Value, "OutputCostAllocationPolicy", id, "created", actor, null, request, token);
            return new OutputCostAllocationPolicyResponse(id, legalEntityId, plantId, version, request.EffectiveFrom, configuredCurrency, "Draft",
                request.ResidualTreatment, request.LossTreatment, lines);
        }, ct);

    public Task<OutputCostAllocationPolicyResponse> ApproveOutputCostAllocationPolicyAsync(
        TenantId tenant, Guid actor, Guid legalEntityId, Guid plantId, Guid policyId, CancellationToken ct) =>
        coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var policy = await ReadOutputCostAllocationPolicyAsync(context, tenant.Value, policyId, forUpdate: true, token)
                ?? throw new ManufacturingException("manufacturing.output_allocation_policy_not_found");
            if (policy.LegalEntityId != legalEntityId || policy.PlantId != plantId)
                throw new ManufacturingException("manufacturing.output_allocation_policy_not_found");
            if (policy.State == "Approved") return policy;
            if (policy.State != "Draft") throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");
            var creator = await ScalarAsync<Guid>(context,
                "select created_by from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and id=$2",
                token, tenant.Value, policyId);
            ManufacturingOutputCostAllocation.EnsureApprovalIsSeparated(creator, actor);
            ManufacturingOutputCostAllocation.ValidatePolicy(policy.ResidualTreatment, policy.LossTreatment,
                policy.Lines.Select(line => new OutputCostAllocationRule(line.Id, line.OutputType, line.ProductVariantId,
                    line.PlannedBaseQuantity, line.AllocationBasis, line.AllocationValue)).ToArray());
            var currency = await ScalarAsync<string?>(context,
                "select base_currency_code from platform.legal_entity where tenant_id=$1 and id=$2", token, tenant.Value, policy.LegalEntityId);
            if (string.IsNullOrWhiteSpace(currency)) throw new ManufacturingException("manufacturing.legal_entity_currency_missing");
            if (!string.Equals(currency.Trim(), policy.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                throw new ManufacturingException("manufacturing.output_allocation_policy_currency_changed");
            try
            {
                await ExecuteAsync(context,
                    "update business_manufacturing.output_cost_allocation_policy set state='Approved',approved_by=$1,approved_at=now() where tenant_id=$2 and id=$3 and state='Draft'",
                    token, actor, tenant.Value, policyId);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ManufacturingException("manufacturing.output_allocation_policy_effective_date_conflict");
            }
            await AuditAsync(context, tenant.Value, "OutputCostAllocationPolicy", policyId, "approved", actor, policy, null, token);
            return await ReadOutputCostAllocationPolicyAsync(context, tenant.Value, policyId, false, token)
                ?? throw new ManufacturingException("manufacturing.output_allocation_policy_not_found");
        }, ct);

    public Task<OutputCostAllocationPolicyResponse?> GetOutputCostAllocationPolicyAsync(
        TenantId tenant, Guid legalEntityId, Guid plantId, Guid policyId, CancellationToken ct) =>
        coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var policy = await ReadOutputCostAllocationPolicyAsync(context, tenant.Value, policyId, false, token);
            return policy is not null && policy.LegalEntityId == legalEntityId && policy.PlantId == plantId ? policy : null;
        }, ct);

    public Task<IReadOnlyList<OutputCostAllocationPolicyResponse>> ListOutputCostAllocationPoliciesAsync(
        TenantId tenant, Guid legalEntityId, Guid plantId, int limit, CancellationToken ct) =>
        coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            if (limit is < 1 or > 100) throw new ManufacturingException("manufacturing.page_size_invalid");
            var ids = new List<Guid>();
            await using (var command = Command(context, """
                select id from business_manufacturing.output_cost_allocation_policy
                 where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3
                 order by effective_from desc,version desc,id desc limit $4
                """, tenant.Value, legalEntityId, plantId, limit))
            await using (var reader = await command.ExecuteReaderAsync(token))
                while (await reader.ReadAsync(token)) ids.Add(reader.GetGuid(0));

            var policies = new List<OutputCostAllocationPolicyResponse>(ids.Count);
            foreach (var id in ids)
                if (await ReadOutputCostAllocationPolicyAsync(context, tenant.Value, id, false, token) is { } policy)
                    policies.Add(policy);
            return (IReadOnlyList<OutputCostAllocationPolicyResponse>)policies;
        }, ct);

    private static async Task<OutputCostAllocationPolicyResponse?> ReadOutputCostAllocationPolicyAsync(
        Core.Transactions.ITransactionContext context, Guid tenant, Guid policyId, bool forUpdate, CancellationToken token)
    {
        await using var command = Command(context,
            $"select id,legal_entity_id,plant_id,version,effective_from,currency_code,state,residual_treatment,loss_treatment from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and id=$2{(forUpdate ? " for update" : string.Empty)}",
            tenant, policyId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        var result = new OutputCostAllocationPolicyResponse(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetInt32(3),
            reader.GetFieldValue<DateOnly>(4), reader.GetString(5).Trim(), reader.GetString(6), reader.GetString(7), reader.GetString(8), []);
        await reader.DisposeAsync();
        await using var linesCommand = Command(context,
            "select id,output_type,product_variant_id,planned_base_quantity,allocation_basis,allocation_value from business_manufacturing.output_cost_allocation_policy_line where tenant_id=$1 and policy_id=$2 order by sequence_no",
            tenant, policyId);
        await using var linesReader = await linesCommand.ExecuteReaderAsync(token);
        var lines = new List<OutputCostAllocationPolicyLineResponse>();
        while (await linesReader.ReadAsync(token))
            lines.Add(new(linesReader.GetGuid(0), linesReader.GetString(1), linesReader.IsDBNull(2) ? null : linesReader.GetGuid(2),
                linesReader.GetDecimal(3), linesReader.GetString(4), linesReader.GetDecimal(5)));
        return result with { Lines = lines };
    }

    private static async Task<(OutputCostAllocationPolicyResponse Policy, OutputCostAllocationRule Rule, decimal PriorValue, decimal PriorQuantity)?>
        ResolveOutputCostAllocationAsync(Core.Transactions.ITransactionContext context, Guid tenant, Guid orderId, string outputType,
            Guid productVariantId, DateOnly effectiveDate, CancellationToken token)
    {
        Guid legalEntityId;
        Guid plantId;
        await using (var orderCommand = Command(context,
            "select legal_entity_id,plant_id from business_manufacturing.production_order where tenant_id=$1 and id=$2", tenant, orderId))
        await using (var orderReader = await orderCommand.ExecuteReaderAsync(token))
        {
            if (!await orderReader.ReadAsync(token)) throw new ManufacturingException("manufacturing.production_order_not_found");
            legalEntityId = orderReader.GetGuid(0);
            plantId = orderReader.GetGuid(1);
        }
        // The first policy-bound output intent freezes the allocation policy for
        // this order. Later effective policy versions must not restart cumulative
        // quantities or capitalize the order's cost a second time.
        Guid? policyId = null;
        int? policyVersion = null;
        await using (var snapshot = Command(context,
            "select allocation_policy_id,allocation_policy_version from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and allocation_policy_id is not null order by reported_at,id limit 1",
            tenant, orderId))
        await using (var snapshotReader = await snapshot.ExecuteReaderAsync(token))
        {
            if (await snapshotReader.ReadAsync(token))
            {
                policyId = snapshotReader.GetGuid(0);
                policyVersion = snapshotReader.GetInt32(1);
            }
        }

        if (policyId is null)
            policyId = await ScalarAsync<Guid?>(context,
                "select id from business_manufacturing.output_cost_allocation_policy where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3 and state='Approved' and effective_from <= $4 order by effective_from desc,version desc limit 1",
                token, tenant, legalEntityId, plantId, effectiveDate);
        if (policyId is null) return null;
        var policy = await ReadOutputCostAllocationPolicyAsync(context, tenant, policyId.Value, false, token)
            ?? throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");
        if (policyVersion is { } snapshotVersion && policy.Version != snapshotVersion)
            throw new ManufacturingException("manufacturing.output_allocation_policy_snapshot_invalid");
        var line = policy.Lines.SingleOrDefault(item => item.OutputType == outputType && item.ProductVariantId == productVariantId);
        if (line is null) throw new ManufacturingException("manufacturing.output_allocation_policy_line_missing");
        // The approved header's LossTreatment is the explicit scrap policy.
        // RetainInWip intentionally needs no synthetic Loss output line;
        // AbsorbIntoGoodOutputs is validated to require a Good residual rule.
        await using var totalsCommand = Command(context,
            "select coalesce(sum(a.allocated_amount),0),coalesce(sum(o.base_quantity),0) from business_manufacturing.production_cost_allocation a join business_manufacturing.production_output o on o.tenant_id=a.tenant_id and o.id=a.output_id where a.tenant_id=$1 and a.policy_id=$2 and a.policy_version=$3 and a.policy_line_id=$4 and o.production_order_id=$5 and o.inventory_receipt_status='Committed'",
            tenant, policy.Id, policy.Version, line.Id, orderId);
        await using var totalsReader = await totalsCommand.ExecuteReaderAsync(token);
        if (!await totalsReader.ReadAsync(token)) throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");
        return (policy, new OutputCostAllocationRule(line.Id, line.OutputType, line.ProductVariantId, line.PlannedBaseQuantity,
            line.AllocationBasis, line.AllocationValue), totalsReader.GetDecimal(0), totalsReader.GetDecimal(1));
    }
}
