using System.Text.Json;
using Core.Transactions;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Npgsql;
using NpgsqlTypes;
using Shared.Contracts.Ledger;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory.Repositories;

public sealed class InventoryValueCorrectionRepository(
    NpgsqlDataSource dataSource,
    ITransactionCoordinator transactions,
    TimeProvider clock,
    ITransactionalInventoryLedgerPostingCapability? ledgerPosting = null)
{
    public async Task<InventoryValueCorrectionView> CreateAsync(TenantId tenant, Guid actor, Guid entity,
        CreateInventoryValueCorrectionRequest request, Guid correlationId, CancellationToken ct)
    {
        ValidateRequest(request);
        if (ledgerPosting is null) throw new InventoryException("inventory.ledger_period_capability_required");
        var currency = request.CurrencyCode.Trim().ToUpperInvariant();
        var idempotencyKey = request.IdempotencyKey.Trim();
        var reasonCode = request.ReasonCode.Trim();
        var normalized = request with { CurrencyCode = currency, IdempotencyKey = idempotencyKey, ReasonCode = reasonCode };
        var requestHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized)))).ToLowerInvariant();
        var now = clock.GetUtcNow();
        var effectiveAt = new DateTimeOffset(request.PostingDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var correctionId = Guid.CreateVersion7();

        return await transactions.ExecuteAsync(tenant, async (context, token) =>
        {
            await LockIdempotencyAsync(context, tenant.Value, entity, idempotencyKey, token);
            var replay = await LoadByIdempotencyAsync(context, tenant.Value, entity, idempotencyKey, token);
            if (replay is not null)
            {
                if (!string.Equals(replay.RequestHash, requestHash, StringComparison.Ordinal))
                    throw new InventoryException("inventory.idempotency_conflict");
                return ToView(replay);
            }

            var profile = await LockValuationStateAsync(context, tenant.Value, entity, request.ProductVariantId, token);
            if (!string.Equals(profile.CurrencyCode, currency, StringComparison.Ordinal))
                throw new InventoryException("inventory.valuation_currency_mismatch");
            var baseCurrency = await ledgerPosting.ValidateInventoryPostingDateAsync(context, tenant, new LegalEntityId(entity), request.PostingDate, token)
                ?? throw new InventoryException("inventory.ledger_period_capability_required");
            if (!string.Equals(baseCurrency.Trim(), currency, StringComparison.OrdinalIgnoreCase))
                throw new InventoryException("inventory.value_correction_base_currency_required");
            await ValidateInventoryCutoffAsync(context, tenant.Value, entity, request.PostingDate, token);
            await ValidateCorrectionEffectiveDateAsync(context, tenant.Value, entity, request.ProductVariantId,
                request.PostingDate, token);

            var plan = await BuildPlanAsync(context, tenant.Value, entity, profile, normalized, token);
            var source = await ResolveSourceAsync(context, tenant.Value, entity, normalized, token);
            var sourceReference = source?.SourceDocumentReference ?? $"inventory-value-correction:{correctionId:N}";
            var sourceLineReference = source?.SourceLineReference;
            var scope = source is null ? "CurrentStock" : "SourceReceipt";

            await using (var insert = new NpgsqlCommand("""
                insert into business_inventory.inventory_value_correction(
                    tenant_id,id,legal_entity_id,product_variant_id,correction_scope,costing_method,
                    requested_signed_value_delta,posted_signed_value_delta,unapplied_consumed_value_delta,
                    currency_code,base_currency_code,exchange_rate,exchange_rate_snapshot_reference,
                    quantity_snapshot,cost_state_version,posting_date,effective_at,source_module,
                    source_document_reference,source_line_reference,original_receipt_movement_id,reason_code,
                    idempotency_key,request_hash,created_by,created_at)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,1,null,$12,$13,$14,$15,$16,$17,$18,$19,$20,$21,$22,$23,$24)
                """, context.Connection, context.Transaction))
            {
                Add(insert, tenant.Value, correctionId, entity, request.ProductVariantId, scope, profile.CostingMethod.ToString(),
                    normalized.SignedValueDelta, plan.SignedValueDelta, plan.UnappliedConsumedValueDelta,
                    currency, baseCurrency.Trim().ToUpperInvariant(), plan.QuantityBasis, profile.Version,
                    normalized.PostingDate, effectiveAt, source?.SourceModule ?? "inventory", sourceReference,
                    sourceLineReference ?? (object)DBNull.Value,
                    normalized.OriginalReceiptMovementId ?? (object)DBNull.Value, reasonCode, idempotencyKey,
                    requestHash, actor, now);
                await insert.ExecuteNonQueryAsync(token);
            }

            foreach (var allocation in plan.Allocations)
            {
                await using var insert = new NpgsqlCommand("""
                    insert into business_inventory.inventory_value_correction_allocation(
                        tenant_id,id,legal_entity_id,correction_id,cost_layer_id,source_valuation_id,
                        source_movement_id,quantity_basis,signed_value_delta,resulting_carrying_value,created_at)
                    values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)
                    """, context.Connection, context.Transaction);
                Add(insert, tenant.Value, Guid.CreateVersion7(), entity, correctionId,
                    allocation.CostLayerId ?? (object)DBNull.Value,
                    allocation.SourceValuationId ?? (object)DBNull.Value,
                    allocation.SourceMovementId ?? (object)DBNull.Value,
                    allocation.QuantityBasis, allocation.SignedValueDelta, allocation.ResultingCarryingValue, now);
                await insert.ExecuteNonQueryAsync(token);
            }

            await WriteAuditAsync(context, tenant.Value, entity, actor, "inventory.value_correction.created",
                correctionId, correlationId, now, new { request.ProductVariantId, scope, plan.SignedValueDelta,
                    plan.UnappliedConsumedValueDelta, request.CurrencyCode }, token);
            return new InventoryValueCorrectionView(correctionId, entity, request.ProductVariantId, scope,
                profile.CostingMethod.ToString(), request.SignedValueDelta, plan.SignedValueDelta, plan.UnappliedConsumedValueDelta,
                plan.QuantityBasis, currency, request.PostingDate, sourceReference, sourceLineReference,
                request.OriginalReceiptMovementId, reasonCode, "PendingApproval", actor, null, null, now, null);
        }, ct);
    }

    public async Task<InventoryValueCorrectionView> ApproveAndPostAsync(TenantId tenant, Guid actor, Guid entity,
        Guid correctionId, Guid correlationId, CancellationToken ct)
    {
        if (correctionId == Guid.Empty) throw new InventoryException("inventory.value_correction_not_found");
        if (ledgerPosting is null) throw new InventoryException("inventory.ledger_period_capability_required");
        var now = clock.GetUtcNow();
        return await transactions.ExecuteAsync(tenant, async (context, token) =>
        {
            var correction = await LoadByIdAsync(context, tenant.Value, entity, correctionId, token, forUpdate: true)
                ?? throw new InventoryException("inventory.value_correction_not_found");
            // A source-receipt correction can post only its open-layer share and
            // explicitly retain the consumed share as unapplied. Treat that
            // terminal outcome as a successful replay, exactly like a full post.
            if (correction.Status is "Posted" or "PostedWithUnappliedAmount" or "Stale")
                return ToView(correction);
            if (correction.CreatedBy == actor)
                throw new InventoryException("inventory.value_correction_separation_of_duties_required");

            var request = new CreateInventoryValueCorrectionRequest(correction.ProductVariantId,
                correction.RequestedSignedValueDelta, correction.CurrencyCode, correction.PostingDate,
                correction.IdempotencyKey, correction.ReasonCode, correction.OriginalReceiptMovementId);
            var profile = await LockValuationStateAsync(context, tenant.Value, entity, correction.ProductVariantId, token);
            if (profile.Version != correction.CostStateVersion)
            {
                await InsertEventAsync(context, tenant.Value, entity, correctionId, "Stale", actor, null, now, token);
                await WriteAuditAsync(context, tenant.Value, entity, actor, "inventory.value_correction.stale",
                    correctionId, correlationId, now, new { plannedVersion = correction.CostStateVersion, actualVersion = profile.Version }, token);
                return ToView(correction with { Status = "Stale", ApprovedBy = actor, ApprovedAt = now });
            }

            if (!string.Equals(profile.CurrencyCode, correction.CurrencyCode, StringComparison.Ordinal))
                throw new InventoryException("inventory.valuation_currency_mismatch");
            var baseCurrency = await ledgerPosting.ValidateInventoryPostingDateAsync(context, tenant,
                new LegalEntityId(entity), correction.PostingDate, token)
                ?? throw new InventoryException("inventory.ledger_period_capability_required");
            if (!string.Equals(baseCurrency.Trim(), correction.BaseCurrencyCode, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(baseCurrency.Trim(), correction.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                throw new InventoryException("inventory.value_correction_base_currency_required");
            await ValidateInventoryCutoffAsync(context, tenant.Value, entity, correction.PostingDate, token);
            await ValidateCorrectionEffectiveDateAsync(context, tenant.Value, entity, correction.ProductVariantId,
                correction.PostingDate, token);

            var plan = await BuildPlanAsync(context, tenant.Value, entity, profile, request, token);
            if (plan.SignedValueDelta != correction.PostedSignedValueDelta
                || plan.UnappliedConsumedValueDelta != correction.UnappliedConsumedValueDelta
                || plan.QuantityBasis != correction.QuantitySnapshot)
                throw new InventoryException("inventory.value_correction_plan_changed");
            var savedAllocations = await LoadAllocationsAsync(context, tenant.Value, entity, correctionId, token);
            if (!AllocationsMatch(plan.Allocations, savedAllocations))
                throw new InventoryException("inventory.value_correction_plan_changed");

            foreach (var allocation in plan.Allocations.Where(item => item.CostLayerId.HasValue))
            {
                await using var updateLayer = new NpgsqlCommand("""
                    update business_inventory.cost_layer
                    set remaining_carrying_value=$5
                    where tenant_id=$1 and legal_entity_id=$2 and id=$3
                      and remaining_quantity=$4 and remaining_carrying_value=$6
                    """, context.Connection, context.Transaction);
                var previousValue = allocation.ResultingCarryingValue - allocation.SignedValueDelta;
                Add(updateLayer, tenant.Value, entity, allocation.CostLayerId!.Value, allocation.QuantityBasis,
                    allocation.ResultingCarryingValue, previousValue);
                if (await updateLayer.ExecuteNonQueryAsync(token) != 1)
                    throw new InventoryException("inventory.value_correction_plan_changed");
            }

            var nextCarryingValue = checked(profile.CarryingValue + plan.SignedValueDelta);
            if (nextCarryingValue < 0m || profile.Quantity <= 0m)
                throw new InventoryException("inventory.value_correction_exceeds_carrying_value");
            var average = decimal.Round(nextCarryingValue / profile.Quantity, 10, MidpointRounding.ToEven);
            await using (var updateState = new NpgsqlCommand("""
                update business_inventory.cost_state
                set carrying_value=$5,average_unit_cost=$6,version=version+1,updated_at=$7
                where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and version=$4
                """, context.Connection, context.Transaction))
            {
                Add(updateState, tenant.Value, entity, correction.ProductVariantId, profile.Version,
                    nextCarryingValue, average, now);
                if (await updateState.ExecuteNonQueryAsync(token) != 1)
                    throw new InventoryException("inventory.value_correction_plan_changed");
            }

            if (profile.CostingMethod == CostingMethod.FIFO)
            {
                var layerTotal = await ReadFifoLayerTotalsAsync(context, tenant.Value, entity,
                    correction.ProductVariantId, token);
                if (layerTotal.Quantity != profile.Quantity || layerTotal.Value != nextCarryingValue)
                    throw new InventoryException("inventory.value_correction_allocation_inconsistent");
            }

            var correctionReference = $"inventory-value-correction:{correction.Id:N}";
            var payload = new InventoryValueCorrectionPayload(correction.Id, correction.PostedSignedValueDelta,
                correction.CurrencyCode, correction.PostedSignedValueDelta, correction.BaseCurrencyCode,
                "PRODUCT", correction.SourceDocumentReference, correction.SourceLineReference,
                correction.OriginalReceiptMovementId, correction.ReasonCode);
            var factId = Guid.CreateVersion7();
            var fact = new AccountingFactEnvelope<IAccountingFactPayload>(factId, tenant,
                new LegalEntityId(entity), AccountingFactTypes.InventoryCostAdjustment, 1, "inventory",
                correctionReference, correctionReference, correction.PostingDate, correction.PostingDate,
                payload, correlationId, actor);
            var posted = await ledgerPosting.PostInventoryValueCorrectionAsync(context, fact, payload, token);
            await InsertEventAsync(context, tenant.Value, entity, correctionId, "Posted", actor, posted.FactId, now, token);
            await WriteAuditAsync(context, tenant.Value, entity, actor, "inventory.value_correction.posted",
                correctionId, correlationId, now, new { posted.FactId, correction.PostedSignedValueDelta,
                    correction.UnappliedConsumedValueDelta, correction.CurrencyCode }, token);
            return ToView(correction with
            {
                Status = correction.UnappliedConsumedValueDelta == 0m ? "Posted" : "PostedWithUnappliedAmount",
                AccountingFactId = posted.FactId, ApprovedBy = actor, ApprovedAt = now
            });
        }, ct);
    }

    public async Task<InventoryValueCorrectionView?> GetAsync(TenantId tenant, Guid entity, Guid correctionId, CancellationToken ct)
    {
        await using var connection = await OpenTenantAsync(tenant, ct);
        await using var command = new NpgsqlCommand(CorrectionSelect + " where c.tenant_id=$1 and c.legal_entity_id=$2 and c.id=$3", connection);
        Add(command, tenant.Value, entity, correctionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadView(reader) : null;
    }

    public async Task<IReadOnlyList<InventoryValueCorrectionView>> ListAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 200) throw new InventoryException("inventory.page_size_invalid");
        await using var connection = await OpenTenantAsync(tenant, ct);
        await using var command = new NpgsqlCommand(CorrectionSelect + " where c.tenant_id=$1 and c.legal_entity_id=$2 order by c.created_at desc,c.id desc limit $3", connection);
        Add(command, tenant.Value, entity, limit);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<InventoryValueCorrectionView>();
        while (await reader.ReadAsync(ct)) rows.Add(ReadView(reader));
        return rows;
    }

    private const string CorrectionSelect = """
        select c.id,c.legal_entity_id,c.product_variant_id,c.correction_scope,c.costing_method,
               c.requested_signed_value_delta,c.posted_signed_value_delta,c.unapplied_consumed_value_delta,
               c.quantity_snapshot,c.currency_code,c.posting_date,c.source_document_reference,c.source_line_reference,
               c.original_receipt_movement_id,c.reason_code,
               case when e.event_type='Posted' and c.unapplied_consumed_value_delta<>0 then 'PostedWithUnappliedAmount'
                    else coalesce(e.event_type,'PendingApproval') end,c.created_by,
               e.actor_id,e.accounting_fact_id,c.created_at,e.occurred_at,c.request_hash,
               c.cost_state_version,c.base_currency_code,c.idempotency_key,c.exchange_rate
        from business_inventory.inventory_value_correction c
        left join business_inventory.inventory_value_correction_event e
          on e.tenant_id=c.tenant_id and e.legal_entity_id=c.legal_entity_id and e.correction_id=c.id
        """;

    private static async Task<IReadOnlyList<InventoryValueCorrectionAllocation>> LoadAllocationsAsync(
        ITransactionContext context, Guid tenant, Guid entity, Guid correctionId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            select cost_layer_id,source_valuation_id,source_movement_id,quantity_basis,signed_value_delta,resulting_carrying_value
            from business_inventory.inventory_value_correction_allocation
            where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3
            order by cost_layer_id nulls first,source_valuation_id nulls first,source_movement_id nulls first,id
            """, context.Connection, context.Transaction);
        Add(command, tenant, entity, correctionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var allocations = new List<InventoryValueCorrectionAllocation>();
        while (await reader.ReadAsync(ct))
            allocations.Add(new(reader.IsDBNull(0) ? null : reader.GetGuid(0),
                reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5)));
        return allocations;
    }

    private static bool AllocationsMatch(IReadOnlyList<InventoryValueCorrectionAllocation> planned,
        IReadOnlyList<InventoryValueCorrectionAllocation> persisted)
    {
        if (planned.Count != persisted.Count) return false;
        var expected = planned.OrderBy(item => item.CostLayerId).ThenBy(item => item.SourceValuationId)
            .ThenBy(item => item.SourceMovementId).ToArray();
        var actual = persisted.OrderBy(item => item.CostLayerId).ThenBy(item => item.SourceValuationId)
            .ThenBy(item => item.SourceMovementId).ToArray();
        return expected.Zip(actual).All(pair => pair.First == pair.Second);
    }

    private static async Task<CorrectionRecord?> LoadByIdAsync(ITransactionContext context, Guid tenant, Guid entity,
        Guid id, CancellationToken ct, bool forUpdate = false)
    {
        await using var command = new NpgsqlCommand(CorrectionSelect +
            " where c.tenant_id=$1 and c.legal_entity_id=$2 and c.id=$3" + (forUpdate ? " for update of c" : string.Empty),
            context.Connection, context.Transaction);
        Add(command, tenant, entity, id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadRecord(reader) : null;
    }

    private static async Task<CorrectionRecord?> LoadByIdempotencyAsync(ITransactionContext context, Guid tenant, Guid entity,
        string idempotencyKey, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(CorrectionSelect + " where c.tenant_id=$1 and c.legal_entity_id=$2 and c.idempotency_key=$3", context.Connection, context.Transaction);
        Add(command, tenant, entity, idempotencyKey);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return ReadRecord(reader);
    }

    private static async Task<ValuationProfile> LockValuationStateAsync(ITransactionContext context, Guid tenant, Guid entity,
        Guid productVariantId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            select p.valuation_mode,p.costing_method,s.quantity,s.carrying_value,s.currency_code,s.version
            from business_inventory.product_inventory_profile p
            join business_inventory.cost_state s on s.tenant_id=p.tenant_id and s.legal_entity_id=p.legal_entity_id and s.product_variant_id=p.product_variant_id
            where p.tenant_id=$1 and p.legal_entity_id=$2 and p.product_variant_id=$3 and p.status='Active'
            for update of s
            """, context.Connection, context.Transaction);
        Add(command, tenant, entity, productVariantId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new InventoryException("inventory.value_correction_no_valued_stock");
        if (!string.Equals(reader.GetString(0), nameof(ValuationMode.Perpetual), StringComparison.Ordinal)
            || reader.IsDBNull(1)) throw new InventoryException("inventory.product_not_perpetually_valued");
        return new(Enum.Parse<CostingMethod>(reader.GetString(1)), reader.GetDecimal(2), reader.GetDecimal(3),
            reader.GetString(4).Trim(), reader.GetInt64(5));
    }

    private static async Task<InventoryValueCorrectionPlan> BuildPlanAsync(ITransactionContext context, Guid tenant,
        Guid entity, ValuationProfile profile, CreateInventoryValueCorrectionRequest request, CancellationToken ct)
    {
        if (request.OriginalReceiptMovementId is { } sourceMovementId)
        {
            if (profile.CostingMethod != CostingMethod.FIFO)
                throw new InventoryException("inventory.value_correction_source_receipt_requires_fifo");
            var source = await LoadSourceLayerAsync(context, tenant, entity, request.ProductVariantId, sourceMovementId, ct);
            var consumed = source.OriginalQuantity - source.Layer.RemainingQuantity;
            return InventoryValueCorrectionPlanner.PlanSourceReceiptCostCorrection(source.Layer,
                source.OriginalQuantity, consumed, request.SignedValueDelta);
        }
        if (profile.CostingMethod == CostingMethod.MovingAverage)
            return InventoryValueCorrectionPlanner.PlanMovingAverage(profile.Quantity, profile.CarryingValue, request.SignedValueDelta);

        var layers = await LoadFifoLayersAsync(context, tenant, entity, request.ProductVariantId, ct);
        var layerQuantity = layers.Sum(layer => layer.RemainingQuantity);
        var layerValue = layers.Sum(layer => layer.RemainingCarryingValue);
        if (layerQuantity != profile.Quantity || layerValue != profile.CarryingValue)
            throw new InventoryException("inventory.cost_layers_inconsistent");
        return InventoryValueCorrectionPlanner.PlanFifo(layers, request.SignedValueDelta);
    }

    private static async Task<SourceReceiptLayer?> ResolveSourceAsync(ITransactionContext context, Guid tenant,
        Guid entity, CreateInventoryValueCorrectionRequest request, CancellationToken ct) =>
        request.OriginalReceiptMovementId is { } movementId
            ? await LoadSourceLayerAsync(context, tenant, entity, request.ProductVariantId, movementId, ct)
            : null;

    private static async Task<IReadOnlyList<InventoryValueCorrectionLayer>> LoadFifoLayersAsync(ITransactionContext context,
        Guid tenant, Guid entity, Guid variant, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            select l.id,l.source_valuation_id,v.movement_id,l.effective_at::date,l.remaining_quantity,l.remaining_carrying_value
            from business_inventory.cost_layer l
            join business_inventory.valuation_entry v on v.tenant_id=l.tenant_id and v.legal_entity_id=l.legal_entity_id and v.id=l.source_valuation_id
            where l.tenant_id=$1 and l.legal_entity_id=$2 and l.product_variant_id=$3 and l.remaining_quantity>0
            order by l.effective_at,l.id for update of l
            """, context.Connection, context.Transaction);
        Add(command, tenant, entity, variant);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var layers = new List<InventoryValueCorrectionLayer>();
        while (await reader.ReadAsync(ct))
            layers.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetFieldValue<DateOnly>(3),
                reader.GetDecimal(4), reader.GetDecimal(5)));
        return layers;
    }

    private static async Task<SourceReceiptLayer> LoadSourceLayerAsync(ITransactionContext context, Guid tenant,
        Guid entity, Guid variant, Guid movementId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            select l.id,l.source_valuation_id,v.movement_id,l.effective_at::date,l.original_quantity,
                   l.remaining_quantity,l.remaining_carrying_value,m.source_module,o.source_document_id,v.fact_type
            from business_inventory.stock_movement_entry m
            join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.legal_entity_id=m.legal_entity_id and o.id=m.operation_id
            join business_inventory.valuation_entry v on v.tenant_id=m.tenant_id and v.legal_entity_id=m.legal_entity_id and v.movement_id=m.id
            join business_inventory.cost_layer l on l.tenant_id=v.tenant_id and l.legal_entity_id=v.legal_entity_id and l.source_valuation_id=v.id
            where m.tenant_id=$1 and m.legal_entity_id=$2 and m.product_variant_id=$3 and m.id=$4
              and v.fact_type='InventoryReceiptValued' and v.quantity_delta>0
            for update of l
            """, context.Connection, context.Transaction);
        Add(command, tenant, entity, variant, movementId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new InventoryException("inventory.value_correction_source_receipt_invalid");
        if (reader.IsDBNull(8)) throw new InventoryException("inventory.value_correction_source_document_missing");
        var layer = new InventoryValueCorrectionLayer(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
            reader.GetFieldValue<DateOnly>(3), reader.GetDecimal(5), reader.GetDecimal(6));
        var sourceModule = reader.GetString(7);
        var sourceDocumentId = reader.GetGuid(8);
        var factType = reader.GetString(9);
        if (!string.Equals(factType, AccountingFactTypes.InventoryReceiptValued, StringComparison.Ordinal))
            throw new InventoryException("inventory.value_correction_source_receipt_invalid");
        return new(layer, reader.GetDecimal(4), $"{sourceModule}:{sourceDocumentId:D}", movementId.ToString("D"), sourceModule);
    }

    private static async Task<(decimal Quantity, decimal Value)> ReadFifoLayerTotalsAsync(ITransactionContext context,
        Guid tenant, Guid entity, Guid variant, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select coalesce(sum(remaining_quantity),0),coalesce(sum(remaining_carrying_value),0) from business_inventory.cost_layer where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", context.Connection, context.Transaction);
        Add(command, tenant, entity, variant);
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }

    private static async Task ValidateInventoryCutoffAsync(ITransactionContext context, Guid tenant, Guid entity,
        DateOnly postingDate, CancellationToken ct)
    {
        var policy = await ReadInventoryPolicyInTransactionAsync(context, tenant, entity, ct);
        InventoryInvariants.EnsureOperationalDateOpen(postingDate, policy.OperationalCutoffDate);
    }

    private static async Task ValidateCorrectionEffectiveDateAsync(ITransactionContext context, Guid tenant,
        Guid entity, Guid productVariantId, DateOnly postingDate, CancellationToken ct)
    {
        // A correction is planned from today's locked cost state. Dating that
        // current-state delta before an existing valuation would rewrite history
        // when users query stock as of that earlier date.
        await using var command = new NpgsqlCommand("""
            select max((effective_at at time zone 'UTC')::date)
            from (
                select effective_at from business_inventory.valuation_entry
                 where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3
                union all
                select effective_at from business_inventory.inventory_value_correction c
                 where c.tenant_id=$1 and c.legal_entity_id=$2 and c.product_variant_id=$3
                   and exists(select 1 from business_inventory.inventory_value_correction_event e
                     where e.tenant_id=c.tenant_id and e.legal_entity_id=c.legal_entity_id
                       and e.correction_id=c.id and e.event_type='Posted')
            ) valuation_dates
            """, context.Connection, context.Transaction);
        Add(command, tenant, entity, productVariantId);
        var value = await command.ExecuteScalarAsync(ct);
        var latestEffectiveDate = value is null or DBNull
            ? (DateOnly?)null
            : value is DateOnly date ? date : DateOnly.FromDateTime(Convert.ToDateTime(value, System.Globalization.CultureInfo.InvariantCulture));
        if (latestEffectiveDate is { } boundary && postingDate < boundary)
            throw new InventoryException("inventory.value_correction_date_before_current_valuation");
    }

    private static async Task<CountPolicy> ReadInventoryPolicyInTransactionAsync(ITransactionContext context,
        Guid tenant, Guid entity, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select operational_cutoff_date,version from business_inventory.inventory_policy where tenant_id=$1 and legal_entity_id=$2 for share", context.Connection, context.Transaction);
        Add(command, tenant, entity);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new(reader.IsDBNull(0) ? null : reader.GetFieldValue<DateOnly>(0), reader.GetInt64(1))
            : new(null, 1);
    }

    private static async Task InsertEventAsync(ITransactionContext context, Guid tenant, Guid entity, Guid correctionId,
        string eventType, Guid actor, Guid? accountingFactId, DateTimeOffset now, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("insert into business_inventory.inventory_value_correction_event(tenant_id,id,legal_entity_id,correction_id,event_type,actor_id,accounting_fact_id,occurred_at) values($1,$2,$3,$4,$5,$6,$7,$8)", context.Connection, context.Transaction);
        Add(command, tenant, Guid.CreateVersion7(), entity, correctionId, eventType, actor,
            accountingFactId ?? (object)DBNull.Value, now);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task WriteAuditAsync(ITransactionContext context, Guid tenant, Guid entity, Guid actor,
        string action, Guid correctionId, Guid correlationId, DateTimeOffset now, object evidence, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("insert into business_inventory.inventory_audit(tenant_id,id,legal_entity_id,actor_id,action,entity_type,entity_id,occurred_at,correlation_id,evidence) values($1,$2,$3,$4,$5,'InventoryValueCorrection',$6,$7,$8,$9)", context.Connection, context.Transaction);
        var json = JsonSerializer.Serialize(evidence);
        Add(command, tenant, Guid.CreateVersion7(), entity, actor, action, correctionId, now, correlationId,
            new NpgsqlParameter { Value = json, NpgsqlDbType = NpgsqlDbType.Jsonb });
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task LockIdempotencyAsync(ITransactionContext context, Guid tenant, Guid entity,
        string key, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", context.Connection, context.Transaction);
        command.Parameters.AddWithValue($"inventory:{tenant:D}:{entity:D}:value-correction:{key}");
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<NpgsqlConnection> OpenTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var connection = await dataSource.OpenConnectionAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
            command.Parameters.AddWithValue(tenant.Value.ToString("D"));
            await command.ExecuteNonQueryAsync(ct);
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static void ValidateRequest(CreateInventoryValueCorrectionRequest request)
    {
        if (request.ProductVariantId == Guid.Empty || request.PostingDate == DateOnly.MinValue
            || request.CurrencyCode?.Trim().Length != 3 || request.IdempotencyKey?.Trim().Length is < 1 or > 200
            || request.ReasonCode?.Trim().Length is < 1 or > 64)
            throw new InventoryException("inventory.value_correction_request_invalid");
        if (decimal.Round(request.SignedValueDelta, 6, MidpointRounding.ToEven) != request.SignedValueDelta)
            throw new InventoryException("inventory.value_correction_amount_invalid");
        if (request.OriginalReceiptMovementId == Guid.Empty)
            throw new InventoryException("inventory.value_correction_source_receipt_invalid");
    }

    private static InventoryValueCorrectionView ReadView(NpgsqlDataReader reader) => ToView(ReadRecord(reader));

    private static CorrectionRecord ReadRecord(NpgsqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.GetString(4),
        reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetDecimal(8), reader.GetString(9).Trim(),
        reader.GetFieldValue<DateOnly>(10), reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12),
        reader.IsDBNull(13) ? null : reader.GetGuid(13), reader.GetString(14), reader.GetString(15), reader.GetGuid(16),
        reader.IsDBNull(17) ? null : reader.GetGuid(17), reader.IsDBNull(18) ? null : reader.GetGuid(18),
        reader.GetFieldValue<DateTimeOffset>(19), reader.IsDBNull(20) ? null : reader.GetFieldValue<DateTimeOffset>(20),
        reader.GetString(21).Trim(), reader.GetInt64(22), reader.GetString(23).Trim(), reader.GetString(24),
        reader.GetDecimal(25));

    private static InventoryValueCorrectionView ToView(CorrectionRecord record) => new(record.Id,
        record.LegalEntityId, record.ProductVariantId, record.CorrectionScope, record.CostingMethod,
        record.RequestedSignedValueDelta, record.PostedSignedValueDelta, record.UnappliedConsumedValueDelta,
        record.QuantitySnapshot, record.CurrencyCode, record.PostingDate, record.SourceDocumentReference,
        record.SourceLineReference, record.OriginalReceiptMovementId, record.ReasonCode, record.Status,
        record.CreatedBy, record.ApprovedBy, record.AccountingFactId, record.CreatedAt, record.ApprovedAt);

    private static void Add(NpgsqlCommand command, params object?[] values)
    {
        foreach (var value in values)
        {
            if (value is NpgsqlParameter parameter) command.Parameters.Add(parameter);
            else command.Parameters.AddWithValue(value ?? DBNull.Value);
        }
    }

    private sealed record ValuationProfile(CostingMethod CostingMethod, decimal Quantity, decimal CarryingValue,
        string CurrencyCode, long Version);
    private sealed record SourceReceiptLayer(InventoryValueCorrectionLayer Layer, decimal OriginalQuantity,
        string SourceDocumentReference, string SourceLineReference, string SourceModule);
    private sealed record CountPolicy(DateOnly? OperationalCutoffDate, long Version);
    private sealed record CorrectionRecord(Guid Id, Guid LegalEntityId, Guid ProductVariantId,
        string CorrectionScope, string CostingMethod, decimal RequestedSignedValueDelta, decimal PostedSignedValueDelta,
        decimal UnappliedConsumedValueDelta, decimal QuantitySnapshot, string CurrencyCode, DateOnly PostingDate,
        string SourceDocumentReference, string? SourceLineReference, Guid? OriginalReceiptMovementId,
        string ReasonCode, string Status, Guid CreatedBy, Guid? ApprovedBy, Guid? AccountingFactId,
        DateTimeOffset CreatedAt, DateTimeOffset? ApprovedAt, string RequestHash, long CostStateVersion,
        string BaseCurrencyCode, string IdempotencyKey, decimal ExchangeRate);
}
