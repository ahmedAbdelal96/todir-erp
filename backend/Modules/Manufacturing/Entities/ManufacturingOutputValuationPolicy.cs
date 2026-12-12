namespace Modules.Manufacturing.Entities;

/// <summary>Allocates the remaining approved WIP cost across the remaining Good output quantity.</summary>
public static class ManufacturingOutputValuationPolicy
{
    public static decimal GetGoodOutputUnitCost(decimal totalApprovedCost, decimal committedOutputValue,
        decimal orderedBaseQuantity, decimal committedOutputQuantity, decimal requestedOutputQuantity)
    {
        if (totalApprovedCost <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_source_missing");
        if (committedOutputValue < 0m || orderedBaseQuantity <= 0m || committedOutputQuantity < 0m || requestedOutputQuantity <= 0m)
            throw new ManufacturingException("manufacturing.output_invalid");

        if (committedOutputQuantity + requestedOutputQuantity > orderedBaseQuantity)
            throw new ManufacturingException("manufacturing.output_exceeds_order");

        var remainingCost = totalApprovedCost - committedOutputValue;
        var remainingQuantity = orderedBaseQuantity - committedOutputQuantity;
        if (remainingCost <= 0m || remainingQuantity <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_exceeds_approved");

        var unitCost = decimal.Round(remainingCost / remainingQuantity, 6, MidpointRounding.ToEven);
        if (unitCost * requestedOutputQuantity > remainingCost)
            unitCost = decimal.Floor((remainingCost / requestedOutputQuantity) * 1_000_000m) / 1_000_000m;
        if (unitCost <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_precision_insufficient");
        return unitCost;
    }
}
