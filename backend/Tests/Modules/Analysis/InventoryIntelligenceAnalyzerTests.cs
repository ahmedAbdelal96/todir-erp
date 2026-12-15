using Microsoft.Extensions.Configuration;
using Modules.Analysis;
using Shared.Contracts.Analysis;
using Shared.Contracts.Catalog;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Modules.Analysis.Tests;

public sealed class InventoryIntelligenceAnalyzerTests
{
    private static readonly Guid TenantIdValue = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid EntityId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid ProductId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid WarehouseId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task AvailabilityReconcilesPhysicalReservedFreeAndRestrictedStockWithoutDoubleCounting()
    {
        var facts = new[]
        {
            Fact("Available", 80m, reserved: 20m, free: 60m),
            Fact("QualityHold", 15m),
            Fact("Damaged", 5m)
        };
        var work = await Run(facts);
        var metrics = work.Result.Inventory!.Metrics;

        Assert.Equal(100m, Sum(metrics, "physical-stock"));
        Assert.Equal(20m, Sum(metrics, "reserved-stock"));
        Assert.Equal(60m, Sum(metrics, "available-stock"));
        Assert.Equal(15m, Sum(metrics, "stock-status.qualityhold"));
        Assert.Equal(5m, Sum(metrics, "stock-status.damaged"));
    }

    [Fact]
    public async Task PositiveExpiredLotIsFlaggedButZeroStockDoesNotCreateExposure()
    {
        var facts = new[]
        {
            Fact("Available", 4m, lotId: Guid.NewGuid(), expiry: Today.AddDays(-1)),
            Fact("Available", 0m, lotId: Guid.NewGuid(), expiry: Today.AddDays(-20))
        };
        var work = await Run(facts);

        Assert.Equal(4m, Sum(work.Result.Inventory!.Metrics, "expired-positive-stock"));
        Assert.DoesNotContain(work.Recommendations, x => x.RuleCode == "negative-stock.review");
        var expiredRecommendation = Assert.Single(work.Recommendations, x => x.RuleCode == "expiry.review");
        Assert.Equal(4m, expiredRecommendation.Quantity);
    }

    [Fact]
    public async Task ApproachingExpiryUsesTheSelectedHorizonWithoutAnImplicitSeverityCutoff()
    {
        var lot = Fact("Available", 4m, lotId: Guid.NewGuid(), expiry: Today.AddDays(15));
        var outsideHorizon = await Run([lot], expiryHorizonDays: 14);
        var insideHorizon = await Run([lot], expiryHorizonDays: 30);

        Assert.DoesNotContain(outsideHorizon.Recommendations, x => x.RuleCode == "expiry.review");
        var recommendation = Assert.Single(insideHorizon.Recommendations, x => x.RuleCode == "expiry.review");
        Assert.Equal("Medium", recommendation.Priority);
    }

    [Fact]
    public async Task EntityCarryingValueIsNotAllocatedOrRepeatedAcrossWarehousePositions()
    {
        var facts = new[]
        {
            Fact("Available", 3m, carryingValue: 20m),
            Fact("Available", 7m, carryingValue: 20m) with { BalanceId = Guid.NewGuid(), WarehouseId = Guid.NewGuid(), WarehouseName = "Second" }
        };
        var work = await Run(facts, includeFinancialValues: true, catalog: new StubCatalog());

        Assert.Equal(20m, work.Result.Inventory!.Metrics.Where(x => x.Code == "carrying-value" && x.CurrencyCode == "EGP").Sum(x => x.Amount));
        Assert.Equal(20m, Assert.Single(work.Result.Inventory.Metrics, x => x.Code == "carrying-value-by-product").Amount);
        Assert.Equal(100m, Assert.Single(work.Result.Inventory.Metrics, x => x.Code == "observed-value-share").Amount);
        Assert.Equal(10m, Sum(work.Result.Inventory.Metrics, "physical-stock"));
        var review = Assert.Single(work.Recommendations, x => x.RuleCode == "nonmoving.capital.review");
        Assert.Contains("No eligible issues", review.ExplanationEn);
        Assert.Equal(2, review.EvidenceReferences!.Count);
        var identities = work.Evidence.Select(x => $"{x.SourceType}|{x.SourceItemId:D}|{x.AnalysisPeriod?.ToLowerInvariant()}").ToHashSet(StringComparer.Ordinal);
        Assert.All(review.EvidenceReferences, reference => Assert.Contains(reference, identities));
    }

    [Fact]
    public async Task BranchScopedValuationPermissionDoesNotSuppressNonFinancialStockRecommendations()
    {
        var work = await Run([Fact("Damaged", 2m, carryingValue: 20m)], includeFinancialValues: true, branchId: Guid.NewGuid());

        Assert.Contains(work.Recommendations, x => x.RuleCode == "restricted.stock.review");
        Assert.DoesNotContain(work.Recommendations, x => x.RuleCode == "nonmoving.capital.review");
        Assert.DoesNotContain(work.Result.Inventory!.Metrics, x => x.Code == "carrying-value");
    }

    [Fact]
    public async Task EveryRecommendationResolvesToPersistedCanonicalInventoryEvidence()
    {
        var work = await Run([Fact("Damaged", 2m)]);
        var identities = work.Evidence.Select(e => $"{e.SourceType}|{e.SourceItemId:D}|{e.AnalysisPeriod?.ToLowerInvariant()}").ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(work.Recommendations);
        Assert.All(work.Recommendations, recommendation => Assert.All(recommendation.EvidenceReferences!, reference => Assert.Contains(reference, identities)));
        Assert.True(work.Evidence.Count <= 500);
    }

    [Fact]
    public async Task CategorySnapshotsAndRecommendationsCarryStableCategoryIdentity()
    {
        var categoryId = Guid.Parse("50000000-0000-0000-0000-000000000001");
        var document = Guid.NewGuid();
        var line = Guid.NewGuid();
        var demand = new InventoryIntelligenceDemandFact(document, line, ProductId, null, Today, 12m, "EA", "SalesOrder:SO-CATEGORY", "SalesOrder");
        var stock = Fact("Available", 4m, free: 4m) with { PeriodIssueQuantity = 1m };
        var work = await Run([stock], demand: [demand], catalog: new StubCatalog(categoryId, "مواد خام"));

        var categoryAvailable = Assert.Single(work.Result.Inventory!.Metrics, metric => metric.Code == "category.available-stock");
        var recommendation = Assert.Single(work.Recommendations, item => item.RuleCode == "shortage.review");
        Assert.Equal(categoryId, categoryAvailable.CategoryId);
        Assert.Equal("مواد خام", categoryAvailable.CategoryLabel);
        Assert.Equal(categoryId, recommendation.CategoryId);
        Assert.Equal("مواد خام", recommendation.CategoryLabel);
        Assert.DoesNotContain(categoryId.ToString(), recommendation.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductMovementSummaryShowsEligibleConsumptionAndItsActualDate()
    {
        var issuedOn = Today.AddDays(-7);
        var fact = Fact("Available", 9m, free: 9m) with { PeriodIssueQuantity = 6m, PeriodIssueMovementCount = 3, LastEligibleConsumptionDate = issuedOn };
        var work = await Run([fact], catalog: new StubCatalog());

        var issues = Assert.Single(work.Result.Inventory!.Metrics, metric => metric.Code == "observed-issues-by-product");
        var lastIssue = Assert.Single(work.Result.Inventory.Metrics, metric => metric.Code == "last-eligible-consumption");
        var issueFrequency = Assert.Single(work.Result.Inventory.Metrics, metric => metric.Code == "issue-movement-frequency");
        Assert.Equal(6m, issues.Amount);
        Assert.Equal("Item", issues.SubjectLabel);
        Assert.Equal(issuedOn, lastIssue.ObservedOn);
        Assert.Equal(3m, issueFrequency.Amount);
    }

    [Fact]
    public async Task RepeatedConfirmedAdjustmentsUseTwoStableActivityEvidenceReferencesWithoutFraudClaims()
    {
        var operations = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var pattern = new InventoryIntelligenceAdjustmentPatternFact(ProductId, WarehouseId, null, "Main", 2, 5m, "EA",
            Today.AddDays(-4), Today, operations);
        var work = await Run([Fact("Available", 4m)], catalog: new StubCatalog(), adjustments: [pattern]);

        var recommendation = Assert.Single(work.Recommendations, item => item.RuleCode == "adjustment.pattern.review");
        Assert.Equal(5m, recommendation.Quantity);
        Assert.Equal("Low", recommendation.Priority);
        Assert.Contains("does not indicate misconduct", recommendation.ExplanationEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"inventory.adjustment-operation|{operations[0]:D}|activity-period", recommendation.EvidenceReferences!);
        Assert.Contains($"inventory.adjustment-operation|{operations[1]:D}|activity-period", recommendation.EvidenceReferences!);
        Assert.All(recommendation.EvidenceReferences!, reference => Assert.Contains(work.Evidence,
            evidence => $"{evidence.SourceType}|{evidence.SourceItemId}|{evidence.AnalysisPeriod?.ToLowerInvariant()}" == reference));
    }

    [Fact]
    public async Task ExpiredReservationRecommendationPersistsReservationIdentityAsItsEvidence()
    {
        var reservation = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, WarehouseId, "sales",
            Guid.NewGuid(), Guid.NewGuid(), 3m, "Active", DateTimeOffset.UtcNow.AddDays(-1));
        var work = await Run([Fact("Available", 3m, reserved: 3m)], [reservation]);
        var recommendation = Assert.Single(work.Recommendations, x => x.RuleCode == "reservation.review");
        var evidence = Assert.Single(work.Evidence, x => x.SourceType == "inventory.reservation");

        Assert.Equal(reservation.ReservationId, evidence.SourceItemId);
        Assert.Contains($"inventory.reservation|{reservation.ReservationId:D}|as-of", recommendation.EvidenceReferences!);
    }

    [Fact]
    public async Task ConfirmedDemandSubtractsLinkedReservationBeforeFreeStockAndAvoidsDoubleCounting()
    {
        var document = Guid.NewGuid();
        var line = Guid.NewGuid();
        var demand = new InventoryIntelligenceDemandFact(document, line, ProductId, null, Today, 80m, "EA", "SalesOrder:SO-1", "SalesOrder");
        var reservation = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, WarehouseId, "sales", document, line, 50m, "Active", null);
        var work = await Run([Fact("Available", 60m, reserved: 50m, free: 10m)], [reservation], [demand]);

        Assert.Equal(20m, Sum(work.Result.Inventory!.Metrics, "uncovered-demand"));
        var recommendation = Assert.Single(work.Recommendations, x => x.RuleCode == "shortage.review");
        Assert.Equal(20m, recommendation.Quantity);
        Assert.Equal("EA", recommendation.UnitCode);
        Assert.Contains("confirmed sales order", recommendation.ExplanationEn, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FutureConfirmedDemandOutsideActivityPeriodStillUsesCurrentFreeStock()
    {
        var demand = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), ProductId, null,
            Today.AddDays(5), 100m, "EA", "SalesOrder:SO-FUTURE", "SalesOrder");
        var work = await Run([Fact("Available", 20m, free: 20m)], demand: [demand]);

        Assert.Equal(80m, Sum(work.Result.Inventory!.Metrics, "uncovered-demand"));
        Assert.Equal(80m, Assert.Single(work.Recommendations, item => item.RuleCode == "shortage.review").Quantity);
    }

    [Fact]
    public async Task RedistributionIsBoundedByDestinationNeedAndSourceSurplusAfterProtectingSourceDemand()
    {
        var sourceBranch = Guid.NewGuid();
        var destinationBranch = Guid.NewGuid();
        var sourceWarehouse = Guid.NewGuid();
        var destinationWarehouse = Guid.NewGuid();
        var sourceOrder = Guid.NewGuid();
        var sourceLine = Guid.NewGuid();
        var destinationOrder = Guid.NewGuid();
        var destinationLine = Guid.NewGuid();
        var sourceDemand = new InventoryIntelligenceDemandFact(sourceOrder, sourceLine, ProductId, sourceBranch, Today, 5m, "EA", "SalesOrder:SO-SOURCE", "SalesOrder");
        var destinationDemand = new InventoryIntelligenceDemandFact(destinationOrder, destinationLine, ProductId, destinationBranch, Today, 80m, "EA", "SalesOrder:SO-DEST", "SalesOrder");
        var destinationReservation = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, destinationWarehouse, "sales",
            destinationOrder, destinationLine, 50m, "Active", null);
        var stock = new[]
        {
            Fact("Available", 30m, free: 30m) with { BranchId = sourceBranch, WarehouseId = sourceWarehouse, WarehouseName = "Source" },
            Fact("Available", 60m, reserved: 50m, free: 10m) with { BranchId = destinationBranch, WarehouseId = destinationWarehouse, WarehouseName = "Destination" }
        };
        var work = await Run(stock, [destinationReservation], [sourceDemand, destinationDemand], productionDemand: []);

        var recommendation = Assert.Single(work.Recommendations, x => x.RuleCode == "redistribution.review");
        Assert.Equal(20m, recommendation.Quantity);
        Assert.DoesNotContain(work.Recommendations, x => x.RuleCode == "shortage.review");
        Assert.Equal(2, recommendation.EvidenceReferences!.Count);
        var identities = work.Evidence.Select(x => $"{x.SourceType}|{x.SourceItemId:D}|{x.AnalysisPeriod?.ToLowerInvariant()}").ToHashSet(StringComparer.Ordinal);
        Assert.All(recommendation.EvidenceReferences, reference => Assert.Contains(reference, identities));
    }

    [Fact]
    public async Task RedistributionProtectsUnassignedManufacturingRequirementsAndSuppressesUnprovenSourceSurplus()
    {
        var sourceBranch = Guid.NewGuid();
        var destinationBranch = Guid.NewGuid();
        var sourceWarehouse = Guid.NewGuid();
        var destinationWarehouse = Guid.NewGuid();
        var sourceOrder = Guid.NewGuid();
        var destinationOrder = Guid.NewGuid();
        var destinationLine = Guid.NewGuid();
        var salesSource = new InventoryIntelligenceDemandFact(sourceOrder, Guid.NewGuid(), ProductId, sourceBranch, Today,
            5m, "EA", "SalesOrder:SO-SOURCE", "SalesOrder");
        var manufacturingSource = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), ProductId, sourceBranch,
            Today.AddDays(2), 25m, "EA", "ProductionOrder:PO-SOURCE", "ManufacturingMaterialRequirement");
        var destinationDemand = new InventoryIntelligenceDemandFact(destinationOrder, destinationLine, ProductId, destinationBranch,
            Today.AddDays(5), 80m, "EA", "SalesOrder:SO-DEST", "SalesOrder");
        var stock = new[]
        {
            Fact("Available", 30m, free: 30m) with { BranchId = sourceBranch, WarehouseId = sourceWarehouse },
            Fact("Available", 60m, reserved: 50m, free: 10m) with { BranchId = destinationBranch, WarehouseId = destinationWarehouse }
        };
        var reserved = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, destinationWarehouse, "sales",
            destinationOrder, destinationLine, 50m, "Active", null);
        var work = await Run(stock, [reserved], [salesSource, destinationDemand], productionDemand: [manufacturingSource]);

        Assert.DoesNotContain(work.Recommendations, item => item.RuleCode == "redistribution.review");
        Assert.Contains(work.Recommendations, item => item.RuleCode == "shortage.review" && item.Quantity == 20m);
    }

    [Fact]
    public async Task DepletedLotActivityRemainsVisibleAndReturnsAndReversalsReduceNetConsumption()
    {
        var remainingLot = Fact("Available", 50m, free: 50m) with { LotId = Guid.NewGuid() };
        var activity = new InventoryIntelligenceActivityFact(ProductId, 100m, 0m, 0m, 100m, 0m, 1, Today.AddDays(-1));
        var work = await Run([remainingLot], catalog: new StubCatalog(), activity: [activity]);

        Assert.Equal(100m, Sum(work.Result.Inventory!.Metrics, "observed-issues"));
        Assert.Equal(100m, Sum(work.Result.Inventory.Metrics, "observed-issues-by-product"));
        Assert.DoesNotContain(work.Recommendations, item => item.RuleCode == "nonmoving.capital.review");

        var returned = activity with { ReturnQuantity = 100m, NetConsumptionQuantity = 0m };
        var returnedWork = await Run([remainingLot], catalog: new StubCatalog(), activity: [returned]);
        Assert.Equal(100m, Sum(returnedWork.Result.Inventory!.Metrics, "observed-issues"));
        Assert.Equal(100m, Sum(returnedWork.Result.Inventory.Metrics, "observed-returns"));
        Assert.DoesNotContain(returnedWork.Result.Inventory.Metrics, item => item.Code == "days-coverage");
    }

    [Fact]
    public async Task NegativeStockReviewRequiresAnActiveInventoryConditionAndCarriesBaseUnit()
    {
        var negativeBalance = Fact("Available", -3m, free: -3m);
        var inferredOnly = await Run([negativeBalance], catalog: new StubCatalog());
        Assert.DoesNotContain(inferredOnly.Recommendations, item => item.RuleCode == "negative-stock.review");

        var condition = new InventoryIntelligenceNegativeStockFact(Guid.NewGuid(), ProductId, WarehouseId,
            "Main", null, "Available", null, null, 3m, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1));
        var recorded = await Run([negativeBalance], catalog: new StubCatalog(), negativeConditions: [condition]);
        var recommendation = Assert.Single(recorded.Recommendations, item => item.RuleCode == "negative-stock.review");
        var evidence = Assert.Single(recorded.Evidence, item => item.SourceType == "inventory.negative-stock-condition");
        Assert.Equal(3m, recommendation.Quantity);
        Assert.Equal("EA", recommendation.UnitCode);
        Assert.Equal(condition.ConditionId, evidence.SourceItemId);
        Assert.Equal("EA", evidence.UnitCode);
    }

    [Fact]
    public async Task HighPriorityShortageSurvivesTheRecommendationOutputLimit()
    {
        var positions = Enumerable.Range(0, 101).Select(index => Fact("Available", 1m, lotId: Guid.NewGuid(), expiry: Today.AddDays(2)) with
        {
            ProductVariantId = Guid.NewGuid(),
            BalanceId = Guid.NewGuid(),
            WarehouseId = Guid.NewGuid()
        }).ToList();
        var shortageProduct = Guid.NewGuid();
        positions.Add(Fact("Available", 0m) with { ProductVariantId = shortageProduct, BalanceId = Guid.NewGuid() });
        var demand = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), shortageProduct, null, Today.AddDays(5), 1m,
            "EA", "SalesOrder:SO-PRIORITY", "SalesOrder");
        var work = await Run(positions, demand: [demand], catalog: new StubCatalog());

        Assert.Equal(100, work.Recommendations.Count);
        Assert.Contains(work.Recommendations, item => item.RuleCode == "shortage.review" && item.Priority == "High");
        Assert.Contains(work.Result.Warnings, warning => warning.StartsWith("analysis.inventory_recommendations_bounded:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConflictingReservationSuppressesDemandDecisionInsteadOfHidingOverReservation()
    {
        var document = Guid.NewGuid();
        var line = Guid.NewGuid();
        var demand = new InventoryIntelligenceDemandFact(document, line, ProductId, null, Today, 10m, "EA", "SalesOrder:SO-2", "SalesOrder");
        var reservation = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, WarehouseId, "sales", document, line, 12m, "Active", null);
        var work = await Run([Fact("Available", 20m, reserved: 12m, free: 8m)], [reservation], [demand]);

        Assert.Contains("analysis.sales_reservation_exceeds_remaining_demand", work.Result.Warnings);
        Assert.DoesNotContain(work.Recommendations, x => x.RuleCode == "shortage.review");
        var review = Assert.Single(work.Recommendations, x => x.RuleCode == "reservation.review");
        Assert.Equal(2m, review.Quantity);
        Assert.Equal(2, review.EvidenceReferences!.Count);
        Assert.Contains("active reservation", review.ExplanationEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(work.Result.Inventory!.Metrics, x => x.Code is "confirmed-demand" or "reserved-confirmed-demand" or "uncovered-demand");
    }

    [Fact]
    public async Task ManufacturingMaterialDemandSubtractsItsLinkedReservationOnce()
    {
        var document = Guid.NewGuid();
        var line = Guid.NewGuid();
        var demand = new InventoryIntelligenceDemandFact(document, line, ProductId, null, Today, 80m, "EA", "ProductionOrder:PO-1", "ManufacturingMaterialRequirement");
        var reservation = new InventoryIntelligenceReservationFact(Guid.NewGuid(), ProductId, WarehouseId, "manufacturing", document, line, 50m, "Active", null);
        var work = await Run([Fact("Available", 60m, reserved: 50m, free: 10m)], [reservation], productionDemand: [demand]);

        Assert.Equal(20m, Sum(work.Result.Inventory!.Metrics, "uncovered-demand"));
        Assert.Equal(20m, Assert.Single(work.Recommendations, x => x.RuleCode == "shortage.review").Quantity);
        Assert.Contains(work.Evidence, x => x.SourceType == "manufacturing.material-requirement" && x.SourceItemId == line);
        Assert.DoesNotContain("manufacturing.material-demand", work.Result.Inventory.UnavailableSources);
    }

    [Fact]
    public async Task OpenPurchaseOrderReviewUsesPersistedLineIdentityAndLeavesArrivalUnknown()
    {
        var lineId = Guid.NewGuid();
        var order = new Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine(Guid.NewGuid(), lineId, EntityId, ProductId,
            7m, "EA", "Approved", null, null);
        var work = await Run([Fact("Available", 10m, free: 10m)], purchasing: [order], catalog: new StubCatalog());

        var recommendation = Assert.Single(work.Recommendations, x => x.RuleCode == "purchase.open-order.review");
        Assert.Equal(7m, recommendation.Quantity);
        Assert.Equal("EA", recommendation.UnitCode);
        Assert.Contains("تاريخ وصول أو مخزن وجهة موثوق", recommendation.Explanation);
        var supplyMetric = Assert.Single(work.Result.Inventory!.Metrics, x => x.Code == "open-purchase-order-supply");
        Assert.Equal(7m, supplyMetric.Amount);
        Assert.Equal("Item", supplyMetric.SubjectLabel);
        var evidence = Assert.Single(work.Evidence, x => x.SourceType == "purchasing.open-order-line");
        Assert.Equal(lineId, evidence.SourceItemId);
        Assert.Contains($"purchasing.open-order-line|{lineId:D}|as-of", recommendation.EvidenceReferences!);
    }

    [Fact]
    public async Task PurchaseNeedReviewDistinguishesNoOpenOrderFromExistingComparableSupply()
    {
        var documentId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var demand = new InventoryIntelligenceDemandFact(documentId, lineId, ProductId, null, Today, 80m, "EA", "SalesOrder:SO-3", "SalesOrder");
        var stock = Fact("Available", 60m, reserved: 50m, free: 10m);
        var noOpenOrders = await Run([stock], [new(Guid.NewGuid(), ProductId, WarehouseId, "sales", documentId, lineId, 50m, "Active", null)],
            [demand], purchasing: [], catalog: new StubCatalog());

        var need = Assert.Single(noOpenOrders.Recommendations, x => x.RuleCode == "purchase.need.review");
        Assert.Equal(20m, need.Quantity);
        Assert.Single(need.EvidenceReferences!);
        Assert.Contains(noOpenOrders.Evidence, x => x.SourceType == "sales.order-line" && x.SourceItemId == lineId);

        var purchaseLineId = Guid.NewGuid();
        var openOrder = new Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine(Guid.NewGuid(), purchaseLineId,
            EntityId, ProductId, 25m, "EA", "Approved", null, null);
        var existingSupply = await Run([stock], [new(Guid.NewGuid(), ProductId, WarehouseId, "sales", documentId, lineId, 50m, "Active", null)],
            [demand], purchasing: [openOrder], catalog: new StubCatalog());

        var duplicateReview = Assert.Single(existingSupply.Recommendations, x => x.RuleCode == "purchase.duplicate.review");
        Assert.Equal(20m, duplicateReview.Quantity);
        Assert.Equal(2, duplicateReview.EvidenceReferences!.Count);
        Assert.Contains(existingSupply.Evidence, x => x.SourceType == "purchasing.open-order-line" && x.SourceItemId == purchaseLineId);
        Assert.DoesNotContain(existingSupply.Recommendations, x => x.RuleCode == "purchase.need.review");
    }

    [Fact]
    public async Task CoverageDaysUseObservedConsumptionOnlyForEachProduct()
    {
        var position = Fact("Available", 30m, free: 30m) with { PeriodIssueQuantity = 60m };
        var work = await Run([position], catalog: new StubCatalog());
        var metric = Assert.Single(work.Result.Inventory!.Metrics, x => x.Code == "days-coverage");

        Assert.Equal(15m, metric.Amount);
        Assert.Equal("day", metric.UnitCode);
        Assert.Equal("Item", metric.SubjectLabel);
        Assert.DoesNotContain("days_coverage", work.Result.Inventory.SuppressedMetrics);
    }

    [Fact]
    public async Task UnapprovedOptionalOwnerSourcesAreOmittedWithoutDisablingInventoryFacts()
    {
        var demand = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), ProductId, null, Today, 20m, "EA", "SalesOrder:SO-1", "SalesOrder");
        var purchase = new Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine(Guid.NewGuid(), Guid.NewGuid(), EntityId,
            ProductId, 10m, "EA", "Approved", null, null);
        var work = await Run([Fact("Available", 5m, free: 5m)], demand: [demand], purchasing: [purchase],
            catalog: new StubCatalog(), authorizedSources: new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        Assert.Equal(5m, Sum(work.Result.Inventory!.Metrics, "available-stock"));
        Assert.Contains("sales.confirmed-demand", work.Result.Inventory.UnavailableSources);
        Assert.Contains("purchasing.open-supply", work.Result.Inventory.UnavailableSources);
        Assert.DoesNotContain(work.Result.Inventory.Metrics, x => x.Code is "confirmed-demand" or "open-purchase-order-supply");
        Assert.Empty(work.Recommendations);
        Assert.DoesNotContain(work.Result.SourceMetadata!, x => x.SourceId.StartsWith("sales.", StringComparison.Ordinal) || x.SourceId.StartsWith("purchasing.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("sales", "sales.confirmed-demand", "sales.order-line")]
    [InlineData("manufacturing", "manufacturing.material-demand", "manufacturing.material-requirement")]
    [InlineData("purchasing", "purchasing.open-supply", "purchasing.open-order-line")]
    public async Task OptionalOwnerTimeoutDiscardsItsPartialPopulationAndPreservesOtherOwners(string failingSource, string unavailable, string evidenceType)
    {
        var sales = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), ProductId, null, Today, 80m, "EA", "SalesOrder:SO-1", "SalesOrder");
        var production = new InventoryIntelligenceDemandFact(Guid.NewGuid(), Guid.NewGuid(), ProductId, null, Today, 40m, "EA", "ProductionOrder:PO-1", "ManufacturingMaterialRequirement");
        var purchase = new Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine(Guid.NewGuid(), Guid.NewGuid(), EntityId, ProductId, 10m, "EA", "Approved", null, null);
        var work = await Run([Fact("Available", 5m, free: 5m)], demand: [sales], productionDemand: [production],
            purchasing: [purchase], catalog: new StubCatalog(), failingSource: failingSource);

        Assert.Equal(5m, Sum(work.Result.Inventory!.Metrics, "available-stock"));
        Assert.Contains(unavailable, work.Result.Inventory.UnavailableSources);
        Assert.DoesNotContain(work.Evidence, x => x.SourceType == evidenceType);
        Assert.DoesNotContain(work.Result.SourceMetadata!, x => x.SourceId == unavailable ||
            (failingSource == "purchasing" && x.SourceId == "purchasing.open-purchase-orders"));
        if (failingSource == "purchasing")
            Assert.DoesNotContain(work.Recommendations, x => x.RuleCode is "purchase.need.review" or "purchase.duplicate.review" or "purchase.open-order.review");
        if (failingSource != "sales") Assert.Contains(work.Evidence, x => x.SourceItemId == sales.SourceLineId);
        if (failingSource != "manufacturing") Assert.Contains(work.Evidence, x => x.SourceItemId == production.SourceLineId);
        if (failingSource != "purchasing") Assert.Contains(work.Evidence, x => x.SourceItemId == purchase.SourceLineId);
    }

    private static decimal Sum(IEnumerable<InventoryMetricDto> metrics, string code)
        => metrics.Where(x => x.Code == code && x.UnitCode == "EA").Sum(x => x.Amount);

    private static InventoryIntelligencePositionFact Fact(string status, decimal onHand, decimal reserved = 0, decimal free = 0,
        Guid? lotId = null, DateOnly? expiry = null, decimal? carryingValue = null)
        => new(Guid.NewGuid(), ProductId, WarehouseId, "Main", null, status, onHand, reserved, free, "EA", lotId,
            lotId is null ? null : "LOT-1", expiry, carryingValue is not null, carryingValue, carryingValue is null ? null : "EGP",
            carryingValue is null ? string.Empty : "MovingAverage", 0, 0, 0, null, 1);

    private static Task<AnalysisWorkResult> Run(IReadOnlyList<InventoryIntelligencePositionFact> facts,
        IReadOnlyList<InventoryIntelligenceReservationFact>? reservations = null, IReadOnlyList<InventoryIntelligenceDemandFact>? demand = null,
        bool includeFinancialValues = false, Guid? branchId = null, IReadOnlyList<InventoryIntelligenceDemandFact>? productionDemand = null,
        IReadOnlyList<Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine>? purchasing = null,
        ICatalogCapabilities? catalog = null, IReadOnlySet<string>? authorizedSources = null, int? expiryHorizonDays = null,
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact>? adjustments = null, string? failingSource = null,
        IReadOnlyList<InventoryIntelligenceActivityFact>? activity = null,
        IReadOnlyList<InventoryIntelligenceNegativeStockFact>? negativeConditions = null)
    {
        var capability = new StubInventoryCapability(facts, reservations ?? [], adjustments, activity ?? [], negativeConditions ?? []);
        var salesDemandCapability = new StubDemandCapability(demand ?? [], failingSource == "sales");
        var manufacturingDemandCapability = new StubDemandCapability(productionDemand ?? [], failingSource == "manufacturing");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var analyzer = new InventoryIntelligenceAnalyzer([capability], demand is null ? [] : [salesDemandCapability], productionDemand is null ? [] : [manufacturingDemandCapability],
            purchasing is null ? [] : [new StubPurchasingCapability(purchasing, failingSource == "purchasing")], catalog is null ? [] : [catalog], config);
        var runId = Guid.NewGuid();
        return analyzer.AnalyzeAsync(new TenantId(TenantIdValue), new(TenantIdValue, EntityId, Guid.NewGuid(), runId, Guid.NewGuid(),
                authorizedSources ?? new HashSet<string>(["sales", "manufacturing", "purchasing"], StringComparer.OrdinalIgnoreCase)),
                new(EntityId, branchId, null, Today, null, 100, "inventory-intelligence", Today.AddDays(-29), Today,
                    IncludeFinancialValues: includeFinancialValues, ExpiryHorizonDays: expiryHorizonDays), CancellationToken.None);
    }

    private sealed class StubPurchasingCapability(IReadOnlyList<Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine> lines, bool fail = false)
        : Shared.Contracts.Purchasing.IPurchasingInventoryIntelligenceReadSource
    {
        public Task<Shared.Contracts.Purchasing.IPurchasingInventoryIntelligenceReadSession> BeginReadSessionAsync(TenantId tenantId,
            Guid legalEntityId, int pageSize, CancellationToken cancellationToken = default)
            => Task.FromResult<Shared.Contracts.Purchasing.IPurchasingInventoryIntelligenceReadSession>(new StubPurchaseSession(lines, fail));
    }

    private sealed class StubPurchaseSession(IReadOnlyList<Shared.Contracts.Purchasing.InventoryIntelligenceOpenPurchaseOrderLine> lines, bool fail)
        : Shared.Contracts.Purchasing.IPurchasingInventoryIntelligenceReadSession
    {
        public Shared.Contracts.Purchasing.InventoryIntelligencePurchaseOrderBoundary Boundary => new(lines.Count, null,
            "purchase-snapshot", DateTimeOffset.UtcNow, "RepeatableRead", true, true);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<Shared.Contracts.Purchasing.InventoryIntelligencePurchaseOrderPage> ReadPageAsync(
            Shared.Contracts.Purchasing.InventoryIntelligencePurchaseOrderCursor? after, CancellationToken cancellationToken = default)
            => fail && after is not null ? throw new TimeoutException() : Task.FromResult(new Shared.Contracts.Purchasing.InventoryIntelligencePurchaseOrderPage(
                lines, fail ? new(Guid.NewGuid(), Guid.NewGuid()) : null, fail, !fail, Boundary));
    }

    private sealed class StubCatalog(Guid? categoryId = null, string? categoryName = null) : ICatalogCapabilities
    {
        private CatalogVariantIdentity Identity => new(ProductId, Guid.NewGuid(), "Item", "ITEM-1", "Stock", "Active", categoryId, categoryName);
        public Task<CatalogProductSummary?> GetProductSummaryAsync(TenantId tenantId, Guid productTemplateId, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<CatalogProductSummary?>(null);
        public Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> ResolveProductTemplatesByCodeAsync(TenantId tenantId, IReadOnlyCollection<string> codes, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<Guid>>>(new Dictionary<string, IReadOnlyList<Guid>>());
        public Task<IReadOnlyDictionary<Guid, CatalogProductTemplateReferences>> GetProductTemplateReferencesBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productTemplateIds, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, CatalogProductTemplateReferences>>(new Dictionary<Guid, CatalogProductTemplateReferences>());
        public Task<bool> IsActiveCategoryAsync(TenantId tenantId, Guid categoryId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> IsActiveBrandAsync(TenantId tenantId, Guid brandId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<CatalogVariantIdentity?> FindVariantAsync(TenantId tenantId, Guid productVariantId, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<CatalogVariantIdentity?>(Identity);
        public Task<IReadOnlyDictionary<Guid, CatalogVariantIdentity>> FindVariantsBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productVariantIds, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, CatalogVariantIdentity>>(productVariantIds.ToDictionary(id => id, _ => Identity));
        public Task<CatalogVariantPricingContext?> GetPricingContextAsync(TenantId tenantId, Guid productVariantId, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<CatalogVariantPricingContext?>(null);
        public Task<IReadOnlyDictionary<Guid, CatalogVariantPricingContext>> GetPricingContextsBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productVariantIds, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, CatalogVariantPricingContext>>(new Dictionary<Guid, CatalogVariantPricingContext>());
        public Task<IReadOnlyDictionary<Guid, Guid>> GetBaseUomsBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productVariantIds, DateTimeOffset effectiveAt, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid>());
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<CatalogAllowedUom>>> GetAllowedUomsBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productVariantIds, DateTimeOffset effectiveAt, Guid? legalEntityId, CancellationToken cancellationToken = default)
        {
            var allowed = new CatalogAllowedUom(Guid.NewGuid(), "EA", 1m, true, false, 3, effectiveAt.AddYears(-1), null);
            return Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<CatalogAllowedUom>>>(productVariantIds.ToDictionary(id => id, _ => (IReadOnlyList<CatalogAllowedUom>)[allowed]));
        }
        public Task<CatalogVariantSnapshot?> ResolveVariantAsync(TenantId tenantId, string skuOrBarcode, DateTimeOffset effectiveAt, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<CatalogVariantSnapshot?>(null);
        public Task<IReadOnlyDictionary<string, CatalogVariantIdentity>> ResolveVariantsBySkuAsync(TenantId tenantId, IReadOnlyCollection<string> skus, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, CatalogVariantIdentity>>(new Dictionary<string, CatalogVariantIdentity>());
        public Task<IReadOnlyDictionary<string, IReadOnlyList<CatalogVariantIdentity>>> ResolveVariantsByExternalReferenceAsync(TenantId tenantId, IReadOnlyCollection<string> references, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<CatalogVariantIdentity>>>(new Dictionary<string, IReadOnlyList<CatalogVariantIdentity>>());
        public Task<IReadOnlyDictionary<Guid, CatalogVariantReferences>> GetVariantReferencesBatchAsync(TenantId tenantId, IReadOnlyCollection<Guid> productVariantIds, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, CatalogVariantReferences>>(new Dictionary<Guid, CatalogVariantReferences>());
        public Task<IReadOnlyList<CatalogAllowedUom>> GetAllowedUomsAsync(TenantId tenantId, Guid productVariantId, DateTimeOffset effectiveAt, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<CatalogAllowedUom>>([]);
        public Task<CatalogQuantityConversion?> ConvertAsync(TenantId tenantId, Guid productVariantId, Guid unitId, decimal quantity, DateTimeOffset effectiveAt, Guid? legalEntityId, CancellationToken cancellationToken = default) => Task.FromResult<CatalogQuantityConversion?>(null);
        public Task<CatalogSearchPage> SearchAsync(TenantId tenantId, string? query, Guid? categoryId, Guid? legalEntityId, int page, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult<CatalogSearchPage>(null!);
    }

    private sealed class StubInventoryCapability(IReadOnlyList<InventoryIntelligencePositionFact> facts, IReadOnlyList<InventoryIntelligenceReservationFact> reservations,
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact>? adjustments, IReadOnlyList<InventoryIntelligenceActivityFact> activity,
        IReadOnlyList<InventoryIntelligenceNegativeStockFact> negativeConditions) : IInventoryIntelligenceReadCapability
    {
        public Task<bool> IsScopeValidAsync(TenantId tenantId, Guid legalEntityId, Guid? branchId, Guid? warehouseId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<IInventoryIntelligenceReadSession> BeginReadSessionAsync(TenantId tenantId, InventoryIntelligenceQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IInventoryIntelligenceReadSession>(new StubSession(facts, reservations, adjustments, activity, negativeConditions));
    }

    private sealed class StubSession(IReadOnlyList<InventoryIntelligencePositionFact> facts, IReadOnlyList<InventoryIntelligenceReservationFact> reservations,
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact>? adjustments, IReadOnlyList<InventoryIntelligenceActivityFact> activity,
        IReadOnlyList<InventoryIntelligenceNegativeStockFact> negativeConditions) : IInventoryIntelligenceReadSession
    {
        public string SnapshotId => "snapshot-fixture";
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<InventoryIntelligencePage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => Task.FromResult(new InventoryIntelligencePage(cursor is null ? facts : [], null, true, facts.Count, [], SnapshotId,
                DateTimeOffset.UtcNow, "RepeatableRead", true, true, false, null));
        public Task<InventoryIntelligenceActivityPage> ReadActivityPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => Task.FromResult(new InventoryIntelligenceActivityPage(cursor is null ? activity : [], null, true, activity.Count));
        public Task<InventoryIntelligenceNegativeStockPage> ReadNegativeStockPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => Task.FromResult(new InventoryIntelligenceNegativeStockPage(cursor is null ? negativeConditions : [], null, true, negativeConditions.Count));
        public Task<InventoryIntelligenceReservationPage> ReadReservationsPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => Task.FromResult(new InventoryIntelligenceReservationPage(cursor is null ? reservations : [], null, true));
        public Task<InventoryIntelligenceAdjustmentPatternPage> ReadAdjustmentPatternsPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => Task.FromResult(new InventoryIntelligenceAdjustmentPatternPage(cursor is null ? adjustments ?? [] : [], null, true, adjustments is not null));
    }

    private sealed class StubDemandCapability(IReadOnlyList<InventoryIntelligenceDemandFact> facts, bool fail = false) : IInventoryIntelligenceDemandReadCapability, IInventoryIntelligenceProductionDemandReadCapability
    {
        public Task<IInventoryIntelligenceDemandReadSession> BeginReadSessionAsync(TenantId tenantId, InventoryIntelligenceDemandQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IInventoryIntelligenceDemandReadSession>(new StubDemandSession(facts, fail));
    }

    private sealed class StubDemandSession(IReadOnlyList<InventoryIntelligenceDemandFact> facts, bool fail) : IInventoryIntelligenceDemandReadSession
    {
        public string SnapshotId => "sales-snapshot-fixture";
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<InventoryIntelligenceDemandPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
            => fail && cursor is not null ? throw new TimeoutException() : Task.FromResult(new InventoryIntelligenceDemandPage(cursor is null ? facts : [], fail ? "next" : null, !fail, facts.Count, SnapshotId,
                DateTimeOffset.UtcNow, "RepeatableRead", true, true, false, []));
    }
}
