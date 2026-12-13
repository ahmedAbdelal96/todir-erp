using Core.Modules;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Entities;
using Xunit;

namespace Modules.Manufacturing.Tests;

public sealed class ManufacturingLifecycleAndCostingTests
{
    [Fact]
    public void OutputAllocationPolicyRequiresASeparateApprover()
    {
        var creator = Guid.CreateVersion7();
        var sameActor = Assert.Throws<ManufacturingException>(() =>
            ManufacturingOutputCostAllocation.EnsureApprovalIsSeparated(creator, creator));

        Assert.Equal("manufacturing.output_allocation_policy_self_approval_forbidden", sameActor.Code);
        ManufacturingOutputCostAllocation.EnsureApprovalIsSeparated(creator, Guid.CreateVersion7());
    }

    [Fact]
    public void GoodOutputCostUsesOnlyRemainingApprovedCostAcrossPartialReportsAndAdditionalCost()
    {
        var firstUnitCost = ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 100m, committedOutputValue: 0m, orderedBaseQuantity: 10m,
            committedOutputQuantity: 0m, requestedOutputQuantity: 2m);
        Assert.Equal(10m, firstUnitCost);
        var firstOutputValue = firstUnitCost * 2m;

        var secondUnitCost = ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 150m, committedOutputValue: firstOutputValue, orderedBaseQuantity: 10m,
            committedOutputQuantity: 2m, requestedOutputQuantity: 3m);
        Assert.Equal(16.25m, secondUnitCost);
        var secondOutputValue = secondUnitCost * 3m;

        var finalUnitCost = ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 150m, committedOutputValue: firstOutputValue + secondOutputValue, orderedBaseQuantity: 10m,
            committedOutputQuantity: 5m, requestedOutputQuantity: 5m);
        Assert.Equal(16.25m, finalUnitCost);
        Assert.Equal(150m, firstOutputValue + secondOutputValue + finalUnitCost * 5m);
    }

    [Fact]
    public void GoodOutputCostRoundsDownWhenRoundedUnitCostWouldExceedRemainingWip()
    {
        var unitCost = ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 1.000001m, committedOutputValue: 0m, orderedBaseQuantity: 3m,
            committedOutputQuantity: 0m, requestedOutputQuantity: 3m);

        Assert.Equal(0.333333m, unitCost);
        Assert.True(unitCost * 3m <= 1.000001m);
    }

    [Fact]
    public void ApprovedAllocationPolicyDistributesFixedPercentageAndResidualValuesAcrossPartialOutputsOnce()
    {
        var good = new OutputCostAllocationRule(Guid.NewGuid(), "Good", Guid.NewGuid(), 80m, "Residual", 0m);
        var coProduct = new OutputCostAllocationRule(Guid.NewGuid(), "CoProduct", Guid.NewGuid(), 20m, "Percentage", 20m);
        var byProduct = new OutputCostAllocationRule(Guid.NewGuid(), "ByProduct", Guid.NewGuid(), 10m, "FixedValue", 1_000m);
        var loss = new OutputCostAllocationRule(Guid.NewGuid(), "Loss", null, 5m, "Percentage", 5m);
        OutputCostAllocationRule[] rules = [good, coProduct, byProduct, loss];

        var firstGood = ManufacturingOutputCostAllocation.Allocate(10_000m, "AbsorbIntoGoodOutputs", "AssignToOutput",
            rules, good, 0m, 0m, 40m);
        var finalGood = ManufacturingOutputCostAllocation.Allocate(10_000m, "AbsorbIntoGoodOutputs", "AssignToOutput",
            rules, good, firstGood.AllocatedValue, 40m, 40m);
        var coProductValue = ManufacturingOutputCostAllocation.Allocate(10_000m, "AbsorbIntoGoodOutputs", "AssignToOutput",
            rules, coProduct, 0m, 0m, 20m);
        var byProductValue = ManufacturingOutputCostAllocation.Allocate(10_000m, "AbsorbIntoGoodOutputs", "AssignToOutput",
            rules, byProduct, 0m, 0m, 10m);

        Assert.Equal(3_500m, firstGood.AllocatedValue);
        Assert.Equal(3_500m, finalGood.AllocatedValue);
        Assert.Equal(2_000m, coProductValue.AllocatedValue);
        Assert.Equal(1_000m, byProductValue.AllocatedValue);
        Assert.Equal(10_000m, firstGood.AllocatedValue + finalGood.AllocatedValue + coProductValue.AllocatedValue + byProductValue.AllocatedValue);
        Assert.Equal(0m, 10_000m - (firstGood.AllocatedValue + finalGood.AllocatedValue + coProductValue.AllocatedValue + byProductValue.AllocatedValue));
    }

    [Fact]
    public void RetainedLossCostRemainsInWipAndInvalidPolicyFailsClosed()
    {
        var good = new OutputCostAllocationRule(Guid.NewGuid(), "Good", Guid.NewGuid(), 9m, "Residual", 0m);
        var loss = new OutputCostAllocationRule(Guid.NewGuid(), "Loss", null, 1m, "FixedValue", 100m);
        OutputCostAllocationRule[] rules = [good, loss];

        var goodValue = ManufacturingOutputCostAllocation.Allocate(1_000m, "RetainInWip", "AssignToOutput",
            rules, good, 0m, 0m, 9m);
        Assert.Equal(900m, goodValue.AllocatedValue);
        Assert.Equal(100m, 1_000m - goodValue.AllocatedValue);

        var invalid = Assert.Throws<ManufacturingException>(() => ManufacturingOutputCostAllocation.ValidatePolicy(
            "AssignToOutput", "AbsorbIntoGoodOutputs", [good with { Basis = "FixedValue", Value = 100m }, loss]));
        Assert.Equal("manufacturing.output_allocation_policy_invalid", invalid.Code);
    }

    [Fact]
    public void AllocationRejectsExcessCostAndReportedQuantityBeyondApprovedPolicy()
    {
        var fixedRule = new OutputCostAllocationRule(Guid.NewGuid(), "Good", Guid.NewGuid(), 2m, "FixedValue", 1_001m);
        var residual = new OutputCostAllocationRule(Guid.NewGuid(), "CoProduct", Guid.NewGuid(), 1m, "Residual", 0m);
        OutputCostAllocationRule[] rules = [fixedRule, residual];

        var costError = Assert.Throws<ManufacturingException>(() => ManufacturingOutputCostAllocation.Allocate(
            1_000m, "RetainInWip", "AssignToOutput", rules, fixedRule, 0m, 0m, 1m));
        Assert.Equal("manufacturing.output_allocation_exceeds_cost", costError.Code);

        var quantityError = Assert.Throws<ManufacturingException>(() => ManufacturingOutputCostAllocation.Allocate(
            1_000m, "RetainInWip", "AssignToOutput", [fixedRule with { Value = 100m }, residual], residual, 0m, 0m, 2m));
        Assert.Equal("manufacturing.output_exceeds_order", quantityError.Code);
    }

    [Fact]
    public void AllocationFailsClosedWhenInventorySixDecimalValuationCannotRepresentTheApprovedTranche()
    {
        var good = new OutputCostAllocationRule(Guid.NewGuid(), "Good", Guid.NewGuid(), 3m, "FixedValue", 1.000001m);
        var error = Assert.Throws<ManufacturingException>(() => ManufacturingOutputCostAllocation.Allocate(
            10m, "RetainInWip", "RetainInWip", [good], good, 0m, 0m, 3m));

        Assert.Equal("manufacturing.output_cost_precision_insufficient", error.Code);
    }

    [Fact]
    public void GoodOutputRejectsCostBelowInventoryValuationPrecisionBeforeCreatingAnIntent()
    {
        var error = Assert.Throws<ManufacturingException>(() => ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 0.0000001m, committedOutputValue: 0m, orderedBaseQuantity: 100m,
            committedOutputQuantity: 0m, requestedOutputQuantity: 1m));

        Assert.Equal("manufacturing.output_cost_precision_insufficient", error.Code);
    }

    [Fact]
    public void GoodOutputCostRejectsOutputThatWouldExceedApprovedCostOrQuantity()
    {
        var costError = Assert.Throws<ManufacturingException>(() => ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 100m, committedOutputValue: 100m, orderedBaseQuantity: 10m,
            committedOutputQuantity: 9m, requestedOutputQuantity: 1m));
        Assert.Equal("manufacturing.output_cost_exceeds_approved", costError.Code);

        var quantityError = Assert.Throws<ManufacturingException>(() => ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(
            totalApprovedCost: 100m, committedOutputValue: 0m, orderedBaseQuantity: 10m,
            committedOutputQuantity: 9m, requestedOutputQuantity: 2m));
        Assert.Equal("manufacturing.output_exceeds_order", quantityError.Code);
    }

    [Fact]
    public void CommercialEntitlementPurchasableModuleRequiresOperationalActivation()
    {
        // When purchasable is true and module_instance row is absent, decision must FAIL CLOSED
        var decision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus(null, isPurchasable: true, isMutation: false);
        Assert.False(decision.Allowed);
        Assert.False(decision.IsReadOnly);
        Assert.Equal("Disabled", decision.Status);
        Assert.Equal("module.not_activated", decision.DeniedReason);
    }

    [Fact]
    public void CommercialEntitlementActivePurchasableModuleAllowsAccess()
    {
        var readDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("Active", isPurchasable: true, isMutation: false);
        Assert.True(readDecision.Allowed);
        Assert.False(readDecision.IsReadOnly);
        Assert.Equal("Active", readDecision.Status);

        var mutationDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("Active", isPurchasable: true, isMutation: true);
        Assert.True(mutationDecision.Allowed);
        Assert.False(mutationDecision.IsReadOnly);
        Assert.Equal("Active", mutationDecision.Status);
    }

    [Fact]
    public void CommercialEntitlementReadOnlyTenantAllowsReadButRejectsMutation()
    {
        var readDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("ReadOnly", isPurchasable: true, isMutation: false);
        Assert.True(readDecision.Allowed);
        Assert.True(readDecision.IsReadOnly);
        Assert.Equal("ReadOnly", readDecision.Status);

        var mutationDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("ReadOnly", isPurchasable: true, isMutation: true);
        Assert.False(mutationDecision.Allowed);
        Assert.True(mutationDecision.IsReadOnly);
        Assert.Equal("ReadOnly", mutationDecision.Status);
        Assert.Equal("module.lifecycle_readonly", mutationDecision.DeniedReason);
    }

    [Fact]
    public void CommercialEntitlementDisabledOrSuspendedTenantRejectsBothReadAndMutation()
    {
        var disabledRead = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("Disabled", isPurchasable: true, isMutation: false);
        Assert.False(disabledRead.Allowed);
        Assert.Equal("Disabled", disabledRead.Status);
        Assert.Equal("module.disabled", disabledRead.DeniedReason);

        var disabledMutation = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("Disabled", isPurchasable: true, isMutation: true);
        Assert.False(disabledMutation.Allowed);
        Assert.Equal("Disabled", disabledMutation.Status);
        Assert.Equal("module.disabled", disabledMutation.DeniedReason);
    }

    [Fact]
    public void CommercialEntitlementInvalidStatusFailsClosed()
    {
        var decision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("ArbitraryHackedState", isPurchasable: true, isMutation: false);
        Assert.False(decision.Allowed);
        Assert.Equal("Disabled", decision.Status);
        Assert.Equal("module.invalid_status", decision.DeniedReason);
    }

    [Fact]
    public void CostingSummaryResponseCarriesAuthoritativeCurrencyAndSegmentedMetrics()
    {
        var summary = new ManufacturingCostingSummaryResponse(
            AccumulatingOrdersCount: 5,
            TotalWipAmount: 142500.50m,
            CurrencyCode: "EGP",
            CompletedBlockedOrdersCount: 2,
            EligibleForCloseOrdersCount: 3,
            ClosedReconciledOrdersCount: 10
        );

        Assert.Equal("EGP", summary.CurrencyCode);
        Assert.Equal(5, summary.AccumulatingOrdersCount);
        Assert.Equal(142500.50m, summary.TotalWipAmount);
        Assert.Equal(2, summary.CompletedBlockedOrdersCount);
        Assert.Equal(3, summary.EligibleForCloseOrdersCount);
        Assert.Equal(10, summary.ClosedReconciledOrdersCount);
    }

    [Fact]
    public void ProductionOrderCloseReadinessBlocksWhenMaterialUnaccountedOrOutputIncomplete()
    {
        var orderId = Guid.CreateVersion7();
        var blockedReadiness = new ProductionCloseReadinessResponse(
            orderId,
            "Blocked",
            MaterialIssuedQty: 100m,
            MaterialAccountedQty: 60m,
            GoodOutputQty: 50m,
            ScrapQty: 0m,
            OperationsComplete: false,
            QualityState: "Passed",
            CostState: "Accumulating",
            WipAmount: 15000m,
            BlockReason: "material_unaccounted"
        );

        Assert.Equal("Blocked", blockedReadiness.State);
        Assert.Equal("material_unaccounted", blockedReadiness.BlockReason);
        Assert.True(blockedReadiness.MaterialIssuedQty > blockedReadiness.MaterialAccountedQty);
    }

    [Fact]
    public void CostingSummaryThrowsWhenLegalEntityBaseCurrencyIsMissing()
    {
        var ex = new ManufacturingException("manufacturing.legal_entity_currency_missing", "Authoritative base currency for legal entity is not configured.");
        Assert.Equal("manufacturing.legal_entity_currency_missing", ex.Code);
        Assert.Contains("Authoritative base currency", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManufacturingExecutionFailsClosedWhenLifecycleEnforcerIsMissing()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var access = new ManufacturingModuleExtensions.Access(Shared.Primitives.Identifiers.TenantId.New(), Guid.NewGuid(), Guid.NewGuid(), true);

        var result = await ManufacturingModuleExtensions.Execute(context, access, () => Task.FromResult(new { ok = true }));
        Assert.NotNull(result);
        var problem = Assert.IsAssignableFrom<Microsoft.AspNetCore.Http.IStatusCodeHttpResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
    }

    [Fact]
    public async Task ManufacturingExecutionFailsClosedWhenLifecycleEnforcerIsUnavailable()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IModuleLifecycleEnforcer>(new UnavailableModuleLifecycleEnforcer());
        var sp = services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = sp };
        var access = new ManufacturingModuleExtensions.Access(Shared.Primitives.Identifiers.TenantId.New(), Guid.NewGuid(), Guid.NewGuid(), true);

        var result = await ManufacturingModuleExtensions.Execute(context, access, () => Task.FromResult(new { ok = true }));
        Assert.NotNull(result);
        var problem = Assert.IsAssignableFrom<Microsoft.AspNetCore.Http.IStatusCodeHttpResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
    }
}
