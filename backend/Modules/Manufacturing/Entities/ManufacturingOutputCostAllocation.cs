namespace Modules.Manufacturing.Entities;

public sealed record OutputCostAllocationRule(
    Guid Id,
    string OutputType,
    Guid? ProductVariantId,
    decimal PlannedBaseQuantity,
    string Basis,
    decimal Value);

public sealed record OutputCostAllocationResult(decimal AllocatedValue, decimal UnitCost);

/// <summary>Validates immutable plant policy rules and allocates only the current output's authorized share.</summary>
public static class ManufacturingOutputCostAllocation
{
    private const decimal AmountPrecision = 1_000_000m;

    public static void EnsureApprovalIsSeparated(Guid createdBy, Guid approvedBy)
    {
        if (createdBy == approvedBy)
            throw new ManufacturingException("manufacturing.output_allocation_policy_self_approval_forbidden");
    }

    public static void ValidatePolicy(string residualTreatment, string lossTreatment, IReadOnlyList<OutputCostAllocationRule> rules)
    {
        if (residualTreatment is not ("AssignToOutput" or "RetainInWip")
            || lossTreatment is not ("AbsorbIntoGoodOutputs" or "RetainInWip")
            || rules.Count == 0
            || rules.Any(rule => rule.OutputType is not ("Good" or "CoProduct" or "ByProduct" or "Loss")
                || rule.PlannedBaseQuantity <= 0m
                || rule.Basis is not ("FixedValue" or "Percentage" or "Residual")
                || rule.Value < 0m
                || (rule.Basis == "Percentage" && rule.Value is <= 0m or > 100m)
                || (rule.Basis == "Residual" && rule.Value != 0m)
                || (rule.OutputType == "Loss" ? rule.ProductVariantId is not null : rule.ProductVariantId is null))
            || rules.GroupBy(rule => (rule.OutputType, rule.ProductVariantId)).Any(group => group.Count() > 1)
            || rules.Count(rule => rule.Basis == "Residual") > 1
            || rules.Where(rule => rule.Basis == "Percentage").Sum(rule => rule.Value) > 100m
            || !rules.Any(rule => rule.OutputType == "Good"))
            throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");

        var hasResidual = rules.Any(rule => rule.Basis == "Residual");
        if ((residualTreatment == "AssignToOutput") != hasResidual
            || (lossTreatment == "AbsorbIntoGoodOutputs"
                && !rules.Any(rule => rule.OutputType == "Good" && rule.Basis == "Residual")))
            throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");
    }

    public static OutputCostAllocationResult Allocate(
        decimal authorizedCost,
        string lossTreatment,
        string residualTreatment,
        IReadOnlyList<OutputCostAllocationRule> rules,
        OutputCostAllocationRule selectedRule,
        decimal previouslyAllocatedValue,
        decimal previouslyReportedBaseQuantity,
        decimal requestedBaseQuantity)
    {
        ValidatePolicy(residualTreatment, lossTreatment, rules);
        if (authorizedCost <= 0m || previouslyAllocatedValue < 0m || previouslyReportedBaseQuantity < 0m || requestedBaseQuantity <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_source_missing");
        if (!rules.Any(rule => rule.Id == selectedRule.Id))
            throw new ManufacturingException("manufacturing.output_allocation_policy_invalid");

        var fixedAndPercentTargets = rules
            .Where(rule => rule.Basis != "Residual" && !(rule.OutputType == "Loss" && lossTreatment == "AbsorbIntoGoodOutputs"))
            .Sum(rule => Target(authorizedCost, rule));
        if (fixedAndPercentTargets > authorizedCost)
            throw new ManufacturingException("manufacturing.output_allocation_exceeds_cost");

        var target = selectedRule.Basis switch
        {
            "FixedValue" => RoundAmount(selectedRule.Value),
            "Percentage" => RoundAmount(authorizedCost * selectedRule.Value / 100m),
            "Residual" when residualTreatment == "AssignToOutput" => RoundAmount(authorizedCost - fixedAndPercentTargets),
            _ => throw new ManufacturingException("manufacturing.output_allocation_policy_invalid")
        };

        if (target < 0m || previouslyAllocatedValue > target)
            throw new ManufacturingException("manufacturing.output_allocation_exceeds_cost");
        if (previouslyReportedBaseQuantity + requestedBaseQuantity > selectedRule.PlannedBaseQuantity)
            throw new ManufacturingException("manufacturing.output_exceeds_order");

        var cumulativeQuantity = previouslyReportedBaseQuantity + requestedBaseQuantity;
        var cumulativeValue = cumulativeQuantity == selectedRule.PlannedBaseQuantity
            ? target
            : RoundAmount(target * cumulativeQuantity / selectedRule.PlannedBaseQuantity);
        var allocatedValue = RoundAmount(cumulativeValue - previouslyAllocatedValue);
        if (allocatedValue <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_precision_insufficient");

        // Inventory persists unit cost and movement value to six decimals. Reject a
        // policy tranche that cannot be represented exactly instead of hiding value in WIP.
        var unitCost = decimal.Round(allocatedValue / requestedBaseQuantity, 6, MidpointRounding.ToEven);
        if (unitCost <= 0m || RoundAmount(unitCost * requestedBaseQuantity) != allocatedValue)
            throw new ManufacturingException("manufacturing.output_cost_precision_insufficient");

        return new OutputCostAllocationResult(allocatedValue, unitCost);
    }

    private static decimal Target(decimal authorizedCost, OutputCostAllocationRule rule) => rule.Basis switch
    {
        "FixedValue" => RoundAmount(rule.Value),
        "Percentage" => RoundAmount(authorizedCost * rule.Value / 100m),
        _ => 0m
    };

    private static decimal RoundAmount(decimal amount) => decimal.Round(amount * AmountPrecision, 0, MidpointRounding.ToEven) / AmountPrecision;
}
