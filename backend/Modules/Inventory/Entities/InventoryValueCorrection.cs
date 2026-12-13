namespace Modules.Inventory.Entities;

public sealed record InventoryValueCorrectionLayer(
    Guid CostLayerId,
    Guid SourceValuationId,
    Guid ReceiptMovementId,
    DateOnly EffectiveDate,
    decimal RemainingQuantity,
    decimal RemainingCarryingValue);

public sealed record InventoryValueCorrectionAllocation(
    Guid? CostLayerId,
    Guid? SourceValuationId,
    Guid? SourceMovementId,
    decimal QuantityBasis,
    decimal SignedValueDelta,
    decimal ResultingCarryingValue);

public sealed record InventoryValueCorrectionPlan(
    CostingMethod CostingMethod,
    decimal QuantityBasis,
    decimal SignedValueDelta,
    decimal ResultingCarryingValue,
    IReadOnlyList<InventoryValueCorrectionAllocation> Allocations,
    decimal UnappliedConsumedValueDelta = 0m);

/// <summary>Builds value-only correction allocations without changing stock quantity or receipt history.</summary>
public static class InventoryValueCorrectionPlanner
{
    public static InventoryValueCorrectionPlan PlanMovingAverage(
        decimal quantity,
        decimal carryingValue,
        decimal signedValueDelta)
    {
        ValidateCorrectionAmount(signedValueDelta);
        if (quantity <= 0m) throw new InventoryException("inventory.value_correction_no_valued_stock");
        if (carryingValue < 0m || carryingValue + signedValueDelta < 0m)
            throw new InventoryException("inventory.value_correction_exceeds_carrying_value");

        var resultingValue = checked(carryingValue + signedValueDelta);
        return new InventoryValueCorrectionPlan(CostingMethod.MovingAverage, quantity, signedValueDelta,
            resultingValue,
            [new InventoryValueCorrectionAllocation(null, null, null, quantity, signedValueDelta, resultingValue)]);
    }

    public static InventoryValueCorrectionPlan PlanFifo(
        IReadOnlyCollection<InventoryValueCorrectionLayer> layers,
        decimal signedValueDelta)
    {
        ValidateCorrectionAmount(signedValueDelta);
        var eligible = layers
            .Where(layer => layer.RemainingQuantity > 0m)
            .OrderBy(layer => layer.EffectiveDate)
            .ThenBy(layer => layer.CostLayerId)
            .ToArray();
        if (eligible.Length == 0) throw new InventoryException("inventory.value_correction_no_eligible_fifo_layers");
        if (eligible.Any(layer => layer.CostLayerId == Guid.Empty || layer.SourceValuationId == Guid.Empty
            || layer.ReceiptMovementId == Guid.Empty || layer.RemainingCarryingValue < 0m))
            throw new InventoryException("inventory.value_correction_fifo_layer_invalid");

        var totalQuantity = eligible.Sum(layer => layer.RemainingQuantity);
        if (totalQuantity <= 0m) throw new InventoryException("inventory.value_correction_no_eligible_fifo_layers");

        var allocations = new List<InventoryValueCorrectionAllocation>(eligible.Length);
        var allocated = 0m;
        for (var index = 0; index < eligible.Length; index++)
        {
            var layer = eligible[index];
            var valueDelta = index == eligible.Length - 1
                ? signedValueDelta - allocated
                : decimal.Round(signedValueDelta * layer.RemainingQuantity / totalQuantity, 6, MidpointRounding.ToEven);
            var resultingValue = checked(layer.RemainingCarryingValue + valueDelta);
            if (resultingValue < 0m)
                throw new InventoryException("inventory.value_correction_exceeds_fifo_layer_value");

            allocations.Add(new InventoryValueCorrectionAllocation(layer.CostLayerId, layer.SourceValuationId,
                layer.ReceiptMovementId, layer.RemainingQuantity, valueDelta, resultingValue));
            allocated = checked(allocated + valueDelta);
        }

        if (allocated != signedValueDelta || allocations.Sum(item => item.QuantityBasis) != totalQuantity)
            throw new InventoryException("inventory.value_correction_allocation_inconsistent");

        return new InventoryValueCorrectionPlan(CostingMethod.FIFO, totalQuantity, signedValueDelta,
            checked(eligible.Sum(layer => layer.RemainingCarryingValue) + signedValueDelta), allocations);
    }

    public static InventoryValueCorrectionPlan PlanSourceReceiptCostCorrection(
        InventoryValueCorrectionLayer sourceLayer,
        decimal originalReceiptQuantity,
        decimal consumedQuantity,
        decimal signedValueDelta)
    {
        if (originalReceiptQuantity <= 0m || consumedQuantity < 0m || consumedQuantity > originalReceiptQuantity
            || sourceLayer.RemainingQuantity != originalReceiptQuantity - consumedQuantity)
            throw new InventoryException("inventory.value_correction_receipt_lineage_inconsistent");
        if (sourceLayer.RemainingQuantity <= 0m)
            throw new InventoryException("inventory.value_correction_no_eligible_fifo_layers");

        // Correct only the source receipt's still-open share. The consumed share is
        // returned explicitly and is never turned into an unapproved COGS restatement.
        var openValueDelta = consumedQuantity == 0m
            ? signedValueDelta
            : decimal.Round(signedValueDelta * sourceLayer.RemainingQuantity / originalReceiptQuantity,
                6, MidpointRounding.ToEven);
        if (openValueDelta == 0m)
            throw new InventoryException("inventory.value_correction_open_source_delta_zero");

        var plan = PlanFifo([sourceLayer], openValueDelta);
        return plan with { UnappliedConsumedValueDelta = signedValueDelta - openValueDelta };
    }

    private static void ValidateCorrectionAmount(decimal signedValueDelta)
    {
        if (signedValueDelta == 0m || decimal.Round(signedValueDelta, 6, MidpointRounding.ToEven) != signedValueDelta)
            throw new InventoryException("inventory.value_correction_amount_invalid");
    }
}
