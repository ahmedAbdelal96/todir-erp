using System.Security.Cryptography;
using System.Text;
using Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Contracts.Analysis;
using Shared.Contracts.Catalog;
using Shared.Contracts.Purchasing;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

/// <summary>Deterministic inventory decision support over owner-issued facts; it never executes an operational command.</summary>
public sealed class InventoryIntelligenceAnalyzer(IEnumerable<IInventoryIntelligenceReadCapability> inventorySources,
    IEnumerable<IInventoryIntelligenceDemandReadCapability> demandSources, IEnumerable<IInventoryIntelligenceProductionDemandReadCapability> productionDemandSources,
    IEnumerable<IPurchasingInventoryIntelligenceReadSource> purchasingSources,
    IEnumerable<ICatalogCapabilities> catalogSources,
    IConfiguration configuration, ILogger<InventoryIntelligenceAnalyzer>? logger = null,
    ILegalEntityFinancialReadStore? legalEntityReadStore = null)
{
    public const string Code = "inventory-intelligence";
    public const int DefinitionVersion = 2;
    private const int EvidenceLimit = 500;
    private const int DefaultFactLimit = 10_000;

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenant, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        if (request.Code != Code) throw new AnalysisException("analysis.definition_not_found", "The analysis definition is not available.");
        var authorizedSourceModules = claim.AuthorizedSourceModules
            ?? throw new AnalysisException("analysis.source_authorization_missing", "Analysis source authorization could not be verified.");
        var sources = inventorySources.ToArray();
        if (sources.Length != 1) throw new AnalysisException("analysis.inventory_source_unavailable", "Inventory analysis data is not available.");
        var today = await AnalysisBusinessCalendar.TodayAsync(legalEntityReadStore, tenant, request.LegalEntityId, ct);
        var asOf = request.AsOfDate ?? today;
        if (asOf != today) throw new AnalysisException("analysis.inventory_historical_snapshot_unsupported", "Only the current inventory snapshot is supported.");
        var to = request.ToDate ?? today;
        var from = request.FromDate ?? to.AddDays(-29);
        if (from > to || to > today || to.DayNumber - from.DayNumber > 365)
            throw new AnalysisException("analysis.inventory_period_invalid", "The inventory activity period is invalid.");
        var horizon = request.ExpiryHorizonDays ?? 30;
        if (horizon is < 0 or > 365) throw new AnalysisException("analysis.expiry_horizon_invalid", "The selected expiry review period is invalid.");
        var pageSize = Math.Clamp(request.PageSize ?? 250, 1, 500);
        var factLimit = Math.Clamp(configuration.GetValue("TODIR_INVENTORY_ANALYSIS_MAX_FACTS", DefaultFactLimit), 1, 250_000);
        var facts = new List<InventoryIntelligencePositionFact>();
        var periodActivity = new List<InventoryIntelligenceActivityFact>();
        var negativeConditions = new List<InventoryIntelligenceNegativeStockFact>();
        var reservations = new List<InventoryIntelligenceReservationFact>();
        var adjustmentPatterns = new List<InventoryIntelligenceAdjustmentPatternFact>();
        var adjustmentPatternsSupported = true;
        var warnings = new List<string>();
        var metadata = new List<AnalysisSourceMetadataDto>();
        long population = 0;
        string snapshot;
        DateTimeOffset readAt;
        bool boundaryProven;
        bool watermarked;
        await using (var session = await sources[0].BeginReadSessionAsync(tenant,
            new(request.LegalEntityId, request.BranchId, request.WarehouseId, asOf, from, to, pageSize, request.IncludeFinancialValues), ct))
        {
            snapshot = session.SnapshotId;
            var complete = false;
            string? cursor = null;
            do
            {
                var page = await session.ReadPageAsync(cursor, ct);
                population = page.PopulationCount ?? population;
                warnings.AddRange(page.Warnings);
                if (page.IsolationLevel != "RepeatableRead" || !page.ReadOnly) throw new AnalysisException("analysis.inventory_snapshot_invalid", "Inventory did not provide a read-only consistent snapshot.");
                if (!page.PopulationBoundaryProven) throw new AnalysisException("analysis.inventory_population_unproven", "The Inventory population boundary could not be verified.");
                if (population > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The inventory population is larger than the configured analysis limit.");
                facts.AddRange(page.Items);
                if (facts.Count > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The inventory population is larger than the configured analysis limit.");
                cursor = page.NextCursor;
                complete = page.Complete;
                readAt = page.ReadAtUtc;
                boundaryProven = page.PopulationBoundaryProven;
                watermarked = page.WatermarkAvailable;
                if (!complete && string.IsNullOrWhiteSpace(cursor)) throw new AnalysisException("analysis.inventory_cursor_missing", "Inventory returned an incomplete population without a continuation cursor.");
            } while (!complete);

            var activityComplete = false;
            string? activityCursor = null;
            long activityPopulation = 0;
            do
            {
                var page = await session.ReadActivityPageAsync(activityCursor, ct);
                periodActivity.AddRange(page.Items);
                activityPopulation = page.PopulationCount;
                if (population + activityPopulation > factLimit || facts.Count + periodActivity.Count > factLimit)
                    throw new AnalysisException("analysis.inventory_population_limit", "The current stock and activity population exceeds the configured analysis limit.");
                activityCursor = page.NextCursor;
                activityComplete = page.Complete;
                if (!activityComplete && string.IsNullOrWhiteSpace(activityCursor))
                    throw new AnalysisException("analysis.inventory_cursor_missing", "Inventory returned incomplete activity without a continuation cursor.");
            } while (!activityComplete);
            population += activityPopulation;

            var negativeComplete = false;
            string? negativeCursor = null;
            long negativePopulation = 0;
            do
            {
                var page = await session.ReadNegativeStockPageAsync(negativeCursor, ct);
                negativeConditions.AddRange(page.Items);
                negativePopulation = page.PopulationCount;
                if (population + negativePopulation > factLimit || facts.Count + periodActivity.Count + negativeConditions.Count > factLimit)
                    throw new AnalysisException("analysis.inventory_population_limit", "The stock, movement and negative-condition populations exceed the configured analysis limit.");
                negativeCursor = page.NextCursor;
                negativeComplete = page.Complete;
                if (!negativeComplete && string.IsNullOrWhiteSpace(negativeCursor))
                    throw new AnalysisException("analysis.inventory_cursor_missing", "Inventory returned incomplete negative-stock conditions without a continuation cursor.");
            } while (!negativeComplete);
            population += negativePopulation;

            var reservationComplete = false;
            string? reservationCursor = null;
            do
            {
                var page = await session.ReadReservationsPageAsync(reservationCursor, ct);
                reservations.AddRange(page.Items);
                if (population + reservations.Count > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
                reservationCursor = page.NextCursor;
                reservationComplete = page.Complete;
                if (!reservationComplete && string.IsNullOrWhiteSpace(reservationCursor)) throw new AnalysisException("analysis.inventory_cursor_missing", "Inventory returned incomplete reservations without a continuation cursor.");
            } while (!reservationComplete);
            var adjustmentComplete = false;
            string? adjustmentCursor = null;
            do
            {
                var page = await session.ReadAdjustmentPatternsPageAsync(adjustmentCursor, ct);
                if (!page.Supported)
                {
                    adjustmentPatternsSupported = false;
                    break;
                }
                adjustmentPatterns.AddRange(page.Items);
                if (population + reservations.Count + adjustmentPatterns.Count > factLimit)
                    throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured analysis limit.");
                adjustmentCursor = page.NextCursor;
                adjustmentComplete = page.Complete;
                if (!adjustmentComplete && string.IsNullOrWhiteSpace(adjustmentCursor))
                    throw new AnalysisException("analysis.inventory_cursor_missing", "Inventory returned incomplete adjustment history without a continuation cursor.");
            } while (!adjustmentComplete);
            metadata.Add(new("inventory.stock-snapshot", snapshot, readAt, readAt, readAt.AddMinutes(5), "RepeatableRead", true,
                null, boundaryProven, watermarked, population, null, null, [], $"snapshot:{snapshot}"));
        }
        if (!watermarked) warnings.Add("analysis.inventory_durable_watermark_unavailable");
        if (!boundaryProven) warnings.Add("analysis.inventory_population_boundary_unproven");
        if (!adjustmentPatternsSupported) warnings.Add("analysis.inventory_adjustment_history_unavailable");

        var demandFacts = new List<InventoryIntelligenceDemandFact>();
        var demandAvailable = false;
        long salesDemandPopulation = 0;
        var demandProviders = request.WarehouseId is null && authorizedSourceModules.Contains("sales") ? demandSources.ToArray() : [];
        if (demandProviders.Length == 1)
        {
            try
            {
            await using var demandSession = await demandProviders[0].BeginReadSessionAsync(tenant,
                new(request.LegalEntityId, request.BranchId, from, to, pageSize), ct);
            string? demandCursor = null;
            bool demandComplete;
            long? demandPopulation = null;
            DateTimeOffset demandReadAt = DateTimeOffset.UtcNow;
            bool demandBoundary = false;
            do
            {
                var page = await demandSession.ReadPageAsync(demandCursor, ct);
                demandFacts.AddRange(page.Items);
                demandPopulation = page.PopulationCount ?? demandPopulation;
                if (demandPopulation > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
                demandReadAt = page.ReadAtUtc;
                demandBoundary = page.PopulationBoundaryProven;
                warnings.AddRange(page.Warnings);
                if (page.IsolationLevel != "RepeatableRead" || !page.ReadOnly || !page.PopulationBoundaryProven)
                    throw new AnalysisException("analysis.demand_snapshot_invalid", "Sales did not provide a complete read-only demand snapshot.");
                if (population + reservations.Count + (demandPopulation ?? 0) > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
                demandCursor = page.NextCursor;
                demandComplete = page.Complete;
                if (!demandComplete && string.IsNullOrWhiteSpace(demandCursor)) throw new AnalysisException("analysis.demand_cursor_missing", "Sales returned incomplete demand without a continuation cursor.");
            } while (!demandComplete);
            salesDemandPopulation = demandPopulation ?? demandFacts.Count;
            var salesUomCoverageUnknown = warnings.Any(x => x.StartsWith("analysis.sales_demand_uom_snapshot_unavailable:", StringComparison.Ordinal));
            if (salesUomCoverageUnknown)
            {
                demandFacts.Clear();
                demandAvailable = false;
                metadata.RemoveAll(source => source.SourceId == "sales.confirmed-demand");
                warnings.Add("analysis.sales_demand_source_incomplete");
            }
            else
            {
                demandAvailable = true;
                metadata.Add(new("sales.confirmed-demand", demandSession.SnapshotId, demandReadAt, demandReadAt, demandReadAt.AddMinutes(5),
                    "RepeatableRead", true, null, demandBoundary, false, demandPopulation, null, null, [], null));
            }
            }
            catch (Exception exception) when (IsOwnerSourceUnavailable(exception))
            {
                demandFacts.Clear();
                demandAvailable = false;
                metadata.RemoveAll(source => source.SourceId == "sales.confirmed-demand");
                warnings.Add("analysis.sales_demand_source_unavailable");
            }
        }
        else
        {
            warnings.Add(request.WarehouseId is null ? "analysis.sales_demand_source_unavailable" : "analysis.sales_demand_warehouse_scope_unsupported");
        }

        var productionDemandAvailable = false;
        var productionDemandProviders = request.WarehouseId is null && request.BranchId is null && authorizedSourceModules.Contains("manufacturing") ? productionDemandSources.ToArray() : [];
        if (productionDemandProviders.Length == 1)
        {
            var previousDemandCount = demandFacts.Count;
            try
            {
            await using var productionSession = await productionDemandProviders[0].BeginReadSessionAsync(tenant,
                new(request.LegalEntityId, null, from, to, pageSize), ct);
            string? productionCursor = null;
            bool productionComplete;
            long? productionPopulation = null;
            DateTimeOffset productionReadAt = DateTimeOffset.UtcNow;
            bool productionBoundary = false;
            do
            {
                var page = await productionSession.ReadPageAsync(productionCursor, ct);
                demandFacts.AddRange(page.Items);
                productionPopulation = page.PopulationCount ?? productionPopulation;
                productionReadAt = page.ReadAtUtc;
                productionBoundary = page.PopulationBoundaryProven;
                warnings.AddRange(page.Warnings);
                if (page.IsolationLevel != "RepeatableRead" || !page.ReadOnly || !page.PopulationBoundaryProven)
                    throw new AnalysisException("analysis.production_demand_snapshot_invalid", "Manufacturing did not provide a complete read-only demand snapshot.");
                if (productionPopulation > factLimit || population + reservations.Count + salesDemandPopulation + productionPopulation > factLimit)
                    throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
                productionCursor = page.NextCursor;
                productionComplete = page.Complete;
                if (!productionComplete && string.IsNullOrWhiteSpace(productionCursor)) throw new AnalysisException("analysis.production_demand_cursor_missing", "Manufacturing returned incomplete demand without a continuation cursor.");
            } while (!productionComplete);
            var manufacturingUomCoverageUnknown = warnings.Any(x => x.StartsWith("analysis.manufacturing_demand_uom_snapshot_unavailable:", StringComparison.Ordinal));
            if (manufacturingUomCoverageUnknown)
            {
                demandFacts.RemoveRange(previousDemandCount, demandFacts.Count - previousDemandCount);
                productionDemandAvailable = false;
                warnings.Add("analysis.manufacturing_material_demand_source_incomplete");
            }
            else
            {
                productionDemandAvailable = true;
                metadata.Add(new("manufacturing.production-material-demand", productionSession.SnapshotId, productionReadAt, productionReadAt,
                    productionReadAt.AddMinutes(5), "RepeatableRead", true, null, productionBoundary, false, productionPopulation, null, null, [], null));
            }
            }
            catch (Exception exception) when (IsOwnerSourceUnavailable(exception))
            {
                demandFacts.RemoveRange(previousDemandCount, demandFacts.Count - previousDemandCount);
                productionDemandAvailable = false;
                metadata.RemoveAll(source => source.SourceId == "manufacturing.production-material-demand");
                warnings.Add("analysis.manufacturing_material_demand_source_unavailable");
            }
        }
        else warnings.Add(productionDemandProviders.Length == 0
            ? "analysis.manufacturing_material_demand_scope_unsupported"
            : "analysis.manufacturing_material_demand_source_unavailable");

        var allPurchasingProviders = purchasingSources.ToArray();
        var purchasingScopeSupported = request.WarehouseId is null && request.BranchId is null;
        var purchasingProviders = purchasingScopeSupported && authorizedSourceModules.Contains("purchasing") ? allPurchasingProviders : [];
        var openPurchaseLines = new List<InventoryIntelligenceOpenPurchaseOrderLine>();
        var purchasingAvailable = false;
        if (purchasingProviders.Length == 1)
        {
            try
            {
            await using var purchasingSession = await purchasingProviders[0].BeginReadSessionAsync(tenant, request.LegalEntityId, pageSize, ct);
            if (purchasingSession.Boundary.PopulationCount > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
            InventoryIntelligencePurchaseOrderCursor? purchaseCursor = null;
            do
            {
                var page = await purchasingSession.ReadPageAsync(purchaseCursor, ct);
                openPurchaseLines.AddRange(page.Lines);
                if (!page.Complete && page.NextCursor is null) throw new AnalysisException("analysis.purchasing_cursor_missing", "Purchasing returned an incomplete population without a continuation cursor.");
                if (page.Boundary.IsolationLevel != "RepeatableRead" || !page.Boundary.ReadOnly || !page.Boundary.Complete)
                    throw new AnalysisException("analysis.purchasing_snapshot_invalid", "Purchasing did not provide a complete read-only snapshot.");
                if (population + reservations.Count + demandFacts.Count + openPurchaseLines.Count > factLimit) throw new AnalysisException("analysis.inventory_population_limit", "The total analysis population is larger than the configured limit.");
                purchaseCursor = page.NextCursor;
                if (page.HasMore && purchaseCursor is null) throw new AnalysisException("analysis.purchasing_cursor_missing", "Purchasing returned an incomplete population without a continuation cursor.");
                if (!page.HasMore) break;
            } while (true);
            metadata.Add(new("purchasing.open-purchase-orders", purchasingSession.Boundary.SnapshotId,
                purchasingSession.Boundary.SnapshotStartedAtUtc, purchasingSession.Boundary.SnapshotStartedAtUtc,
                purchasingSession.Boundary.SnapshotStartedAtUtc.AddMinutes(5), "RepeatableRead", true, null, true, false,
                purchasingSession.Boundary.PopulationCount, null, null, [], null));
            purchasingAvailable = true;
            warnings.Add("analysis.purchasing_uom_uses_current_catalog_conversion");
            warnings.Add("analysis.purchasing_promised_dates_unavailable");
            }
            catch (Exception exception) when (IsOwnerSourceUnavailable(exception))
            {
                openPurchaseLines.Clear();
                purchasingAvailable = false;
                metadata.RemoveAll(source => source.SourceId == "purchasing.open-purchase-orders");
                warnings.Add("analysis.purchasing_open_supply_source_unavailable");
            }
        }
        else warnings.Add(purchasingScopeSupported ? "analysis.purchasing_open_supply_source_unavailable" : "analysis.purchasing_scope_cannot_be_allocated_to_warehouse_or_branch");

        var catalog = catalogSources.FirstOrDefault();
        var productIds = facts.Select(x => x.ProductVariantId).Concat(periodActivity.Select(x => x.ProductVariantId))
            .Concat(negativeConditions.Select(x => x.ProductVariantId)).Concat(adjustmentPatterns.Select(x => x.ProductVariantId))
            .Concat(demandFacts.Select(x => x.ProductVariantId)).Concat(openPurchaseLines.Select(x => x.ProductVariantId)).Distinct().ToArray();
        var productIdentity = new Dictionary<Guid, CatalogVariantIdentity>();
        var baseUnit = new Dictionary<Guid, string>();
        var conversionByCode = new Dictionary<(Guid ProductId, string UnitCode), (decimal Factor, string BaseCode)>();
        if (catalog is null)
            warnings.Add("analysis.inventory_catalog_unavailable");
        else
        {
            foreach (var batch in productIds.Chunk(500))
            {
                try
                {
                    foreach (var entry in await catalog.FindVariantsBatchAsync(tenant, batch, request.LegalEntityId, ct)) productIdentity[entry.Key] = entry.Value;
                    var uoms = await catalog.GetAllowedUomsBatchAsync(tenant, batch, DateTimeOffset.UtcNow, request.LegalEntityId, ct);
                    foreach (var (productId, allowed) in uoms)
                    {
                        var unit = allowed.SingleOrDefault(x => x.IsBase);
                        if (unit is not null)
                        {
                            baseUnit[productId] = unit.UnitCode;
                            foreach (var allowedUnit in allowed) conversionByCode[(productId, allowedUnit.UnitCode)] = (allowedUnit.FactorToBase, unit.UnitCode);
                        }
                    }
                }
                catch (Exception exception) when (IsOwnerSourceUnavailable(exception))
                {
                    warnings.Add("analysis.inventory_catalog_partial");
                }
            }
        }
        var enrichedList = new List<InventoryIntelligencePositionFact>(facts.Count + periodActivity.Count);
        foreach (var productGroup in facts.GroupBy(x => x.ProductVariantId))
        {
            var activity = periodActivity.FirstOrDefault(x => x.ProductVariantId == productGroup.Key);
            var firstId = productGroup.Min(x => x.BalanceId);
            foreach (var fact in productGroup)
            {
                var updated = fact with { BaseUnitCode = baseUnit.TryGetValue(fact.ProductVariantId, out var unit) ? unit : fact.BaseUnitCode };
                if (activity is not null)
                    updated = updated with
                    {
                        PeriodIssueQuantity = fact.BalanceId == firstId ? activity.GrossIssueQuantity : 0m,
                        PeriodReturnQuantity = fact.BalanceId == firstId ? activity.ReturnQuantity : 0m,
                        PeriodAdjustmentQuantity = fact.BalanceId == firstId ? activity.AdjustmentQuantity : 0m,
                        PeriodIssueMovementCount = fact.BalanceId == firstId ? activity.IssueMovementCount : 0,
                        LastEligibleConsumptionDate = fact.BalanceId == firstId && activity.NetConsumptionQuantity > 0 ? activity.LastIssueDate : null,
                        PeriodNetConsumptionQuantity = fact.BalanceId == firstId ? activity.NetConsumptionQuantity : 0m,
                        PeriodActivityLoaded = true
                    };
                enrichedList.Add(updated);
            }
        }
        foreach (var activity in periodActivity.Where(activity => facts.All(fact => fact.ProductVariantId != activity.ProductVariantId)))
        {
            var unit = baseUnit.GetValueOrDefault(activity.ProductVariantId);
            if (string.IsNullOrWhiteSpace(unit))
            {
                warnings.Add("analysis.inventory_activity_base_unit_unavailable");
                continue;
            }
            enrichedList.Add(new(StableId($"inventory-activity|{activity.ProductVariantId:D}|{from:yyyyMMdd}|{to:yyyyMMdd}"),
                activity.ProductVariantId, Guid.Empty, string.Empty, null, "Available", 0m, 0m, 0m, unit,
                null, null, null, false, null, null, string.Empty, activity.GrossIssueQuantity,
                activity.ReturnQuantity, activity.AdjustmentQuantity, activity.NetConsumptionQuantity > 0 ? activity.LastIssueDate : null,
                0, activity.IssueMovementCount, activity.NetConsumptionQuantity, true, MovementOnly: true));
        }
        var enriched = enrichedList.ToArray();
        var enrichedAdjustmentPatterns = adjustmentPatterns.Select(pattern => pattern with
        { BaseUnitCode = baseUnit.TryGetValue(pattern.ProductVariantId, out var unit) ? unit : pattern.BaseUnitCode }).ToArray();
        if (enriched.Any(x => string.IsNullOrWhiteSpace(x.BaseUnitCode))) warnings.Add("analysis.inventory_base_unit_unavailable");
        var purchaseSupply = NormalizePurchaseSupply(openPurchaseLines, conversionByCode, enriched);
        if (purchaseSupply.Any(x => !x.Converted)) warnings.Add("analysis.purchasing_quantity_not_converted_to_base_unit");
        var entityWide = request.WarehouseId is null && request.BranchId is null;
        var metrics = BuildMetrics(enriched, productIdentity, asOf, entityWide && request.IncludeFinancialValues);
        if (negativeConditions.Count > 0)
            metrics.Add(new("negative-stock-incidents", negativeConditions.Count, "condition", Count: negativeConditions.Count));
        if (adjustmentPatternsSupported) metrics.AddRange(BuildAdjustmentPatternMetrics(enrichedAdjustmentPatterns, productIdentity));
        var coverageMetrics = BuildDaysCoverageMetrics(enriched, productIdentity, from, to);
        metrics.AddRange(coverageMetrics);
        if (entityWide && request.IncludeFinancialValues) metrics.AddRange(BuildProductValueMetrics(enriched, productIdentity));
        if (entityWide) metrics.AddRange(BuildPurchaseSupplyMetrics(purchaseSupply, productIdentity));
        var evaluatedDemand = demandAvailable || productionDemandAvailable ? EvaluateDemand(demandFacts, reservations, enriched) : [];
        if (evaluatedDemand.Any(x => x.Unallocatable)) warnings.Add("analysis.inventory_demand_warehouse_allocation_unproven");
        if (evaluatedDemand.Any(x => x.ConflictingReservation && x.Source.SourceType == "SalesOrder")) warnings.Add("analysis.sales_reservation_exceeds_remaining_demand");
        if (evaluatedDemand.Any(x => x.ConflictingReservation && x.Source.SourceType == "ManufacturingMaterialRequirement")) warnings.Add("analysis.manufacturing_reservation_exceeds_remaining_demand");
        foreach (var demandMetric in BuildDemandMetrics(evaluatedDemand, productIdentity)) metrics.Add(demandMetric);
        var candidates = BuildRecommendations(enriched, reservations, productIdentity, asOf, horizon,
            entityWide, request.IncludeFinancialValues, warnings);
        candidates.AddRange(BuildNegativeStockRecommendations(negativeConditions, productIdentity, baseUnit));
        if (adjustmentPatternsSupported) candidates.AddRange(BuildAdjustmentPatternRecommendations(enrichedAdjustmentPatterns, productIdentity));
        IReadOnlyList<Candidate> redistributionCandidates = [];
        if (entityWide && demandAvailable && productionDemandAvailable
            && demandFacts.All(x => x.SourceType != "ManufacturingMaterialRequirement" || x.BranchId.HasValue))
        {
            redistributionCandidates = BuildRedistributionRecommendations(demandFacts, reservations, enriched, productIdentity);
            candidates.AddRange(redistributionCandidates);
        }
        if (demandAvailable)
            candidates.AddRange(BuildReservationConflictRecommendations(demandFacts, reservations, productIdentity));
        if ((demandAvailable || productionDemandAvailable) && request.WarehouseId is null)
        {
            var transferCoverage = redistributionCandidates.Where(x => x.Evidence.SourceItemId.HasValue)
                .GroupBy(x => x.Evidence.SourceItemId!.Value).ToDictionary(x => x.Key, x => x.Sum(item => item.Quantity));
            var residualDemand = evaluatedDemand.Select(item => transferCoverage.TryGetValue(item.Source.SourceLineId, out var covered)
                ? item with { UncoveredQuantity = Math.Max(0m, item.UncoveredQuantity - covered) }
                : item).ToArray();
            candidates.AddRange(BuildShortageRecommendations(residualDemand, productIdentity));
            if (purchasingAvailable && entityWide)
                candidates.AddRange(BuildPurchaseNeedRecommendations(residualDemand, openPurchaseLines, purchaseSupply, productIdentity));
        }
        if (purchasingAvailable && entityWide)
        {
            candidates.AddRange(BuildOpenPurchaseOrderReviewRecommendations(openPurchaseLines, purchaseSupply, enriched, productIdentity));
        }
        if (candidates.Count > 100)
        {
            var omittedCount = candidates.Count - 100;
            candidates = candidates.OrderByDescending(x => PriorityRank(x.Priority))
                .ThenByDescending(x => x.Amount ?? x.Quantity)
                .ThenBy(x => x.RuleCode, StringComparer.Ordinal)
                .ThenBy(x => x.SubjectLabel, StringComparer.Ordinal)
                .ThenBy(x => EvidenceReference(x.Evidence), StringComparer.Ordinal)
                .Take(100).ToList();
            warnings.Add($"analysis.inventory_recommendations_bounded:{omittedCount}");
        }

        var sampled = new List<AnalysisEvidenceDto>(EvidenceLimit);
        var sampledKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            foreach (var evidence in new[] { candidate.Evidence }.Concat(candidate.RelatedEvidence ?? []))
            {
                var reference = EvidenceReference(evidence);
                if (reference is not null && sampledKeys.Add(reference)) sampled.Add(evidence);
            }
        }
        foreach (var item in enriched.OrderByDescending(x => x.OnHandQuantity).ThenBy(x => x.BalanceId))
        {
            var evidence = ToEvidence(item, productIdentity.GetValueOrDefault(item.ProductVariantId)?.DisplayName);
            var key = EvidenceReference(evidence);
            if (key is null) continue;
            if (sampled.Count >= EvidenceLimit) break;
            if (sampledKeys.Add(key)) sampled.Add(evidence);
        }
        if (sampled.Count > EvidenceLimit) throw new AnalysisException("analysis.evidence_limit_exceeded", "The inventory evidence limit was exceeded.");
        var recommendations = candidates.Select(candidate => ToRecommendation(candidate, claim.RunId, from, to)).ToArray();
        // Inventory is authoritative for current quality-restricted stock quantities; Quality is not a separate demand population.
        var unavailableSources = new List<string>();
        if (!productionDemandAvailable) unavailableSources.Add("manufacturing.material-demand");
        if (!purchasingAvailable) unavailableSources.Add(purchasingScopeSupported ? "purchasing.open-supply" : "purchasing.scope-not-allocatable");
        if (!demandAvailable) unavailableSources.Add("sales.confirmed-demand");
        warnings.AddRange(unavailableSources.Select(source => $"analysis.inventory_owner_source_unavailable:{source}"));
        warnings.Add("analysis.inventory_current_stock_is_not_historical");
        var completeness = warnings.Count == 0 ? "Complete" : "PartialWithWarnings";
        var suppressedMetrics = new List<string> { "turnover", "warehouse_carrying_value", "arrival_timing", "production_material_shortage", "slow_movement_classification" };
        if (!adjustmentPatternsSupported) suppressedMetrics.Add("adjustment_pattern");
        if (coverageMetrics.Count == 0) suppressedMetrics.Add("days_coverage");
        if (!request.IncludeFinancialValues) suppressedMetrics.Add("carrying_value");
        var projections = BuildProjections(enriched, evaluatedDemand, purchaseSupply, negativeConditions, enrichedAdjustmentPatterns, productIdentity, request,
            asOf, horizon, demandAvailable, productionDemandAvailable, purchasingAvailable);
        var details = new InventoryIntelligenceDetailsDto(completeness, asOf, from, to, request.BranchId, request.WarehouseId,
            metadata[0].StartedAtUtc, "RepeatableRead", true, boundaryProven, watermarked,
            suppressedMetrics, metrics, unavailableSources, "inventory-review-policy-v2", horizon, request.IncludeFinancialValues, projections);
        var watermark = $"inventory-snapshot:{snapshot};boundary:{population};watermark:{watermarked}";
        var result = new AnalysisResultDto(claim.RunId, Code, DefinitionVersion, asOf, [], [], warnings.Distinct(StringComparer.Ordinal).ToArray(),
            watermark, DateTimeOffset.UtcNow, SourceMetadata: metadata, Inventory: details);
        if (logger is not null) AnalysisPerformanceLog.Phase(logger, "inventory-aggregation-completed", claim.RunId, DateTimeOffset.UtcNow);
        return new(result, sampled, recommendations);
    }

    private static InventoryIntelligenceProjectionsDto BuildProjections(
        IReadOnlyList<InventoryIntelligencePositionFact> facts,
        IReadOnlyList<EvaluatedDemand> demand,
        IReadOnlyList<NormalizedPurchaseSupply> supply,
        IReadOnlyList<InventoryIntelligenceNegativeStockFact> negativeConditions,
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact> adjustmentPatterns,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities,
        CreateAnalysisRunRequest request,
        DateOnly asOf,
        int expiryHorizonDays,
        bool salesDemandAvailable,
        bool manufacturingDemandAvailable,
        bool purchasingAvailable)
    {
        var entityWide = request.WarehouseId is null && request.BranchId is null;
        var valueVisible = entityWide && request.IncludeFinancialValues;
        var scopeKind = request.WarehouseId.HasValue ? "Warehouse" : "AuthorizedInventoryScope";
        var scopedWarehouse = request.WarehouseId;
        var scopedWarehouseLabel = scopedWarehouse is { } warehouseId
            ? facts.FirstOrDefault(x => x.WarehouseId == warehouseId)?.WarehouseName
            : null;
        var demandSourceCount = (salesDemandAvailable ? 1 : 0) + (manufacturingDemandAvailable ? 1 : 0);
        var demandStatus = demandSourceCount == 0 ? "Unavailable" : salesDemandAvailable && manufacturingDemandAvailable ? "Complete" : "Partial";

        var demandByProduct = demand.Where(x => !x.ConflictingReservation)
            .GroupBy(x => (x.Source.ProductVariantId, x.Source.BaseUnitCode))
            .ToDictionary(group => group.Key, group => new
            {
                Confirmed = group.Sum(x => x.Source.RemainingBaseQuantity),
                Reserved = group.Sum(x => x.ReservedQuantity),
                Uncovered = group.Where(x => !x.Unallocatable).Sum(x => x.UncoveredQuantity),
                HasUnallocatable = group.Any(x => x.Unallocatable)
            });
        var supplyByProduct = supply.GroupBy(x => (x.ProductVariantId, x.UnitCode)).ToDictionary(group => group.Key, group => new
        {
            Quantity = group.Where(x => x.Converted).Sum(x => x.Quantity),
            Incomplete = group.Any(x => !x.Converted)
        });

        var availability = new List<InventoryAvailabilityProjectionDto>();
        var movement = new List<InventoryMovementProjectionDto>();
        var productIds = facts.Select(x => x.ProductVariantId)
            .Concat(demand.Select(x => x.Source.ProductVariantId))
            .Concat(supply.Select(x => x.ProductVariantId))
            .Concat(negativeConditions.Select(x => x.ProductVariantId))
            .Concat(adjustmentPatterns.Select(x => x.ProductVariantId)).Distinct().Order().ToArray();
        var windowDays = request.ToDate.HasValue && request.FromDate.HasValue
            ? request.ToDate.Value.DayNumber - request.FromDate.Value.DayNumber + 1
            : 30;

        foreach (var productId in productIds)
        {
            var identity = identities.GetValueOrDefault(productId);
            var label = identity?.DisplayName ?? "صنف غير متاح الوصف";
            var productFacts = facts.Where(x => x.ProductVariantId == productId && !x.MovementOnly).ToArray();
            var productDemand = demandByProduct.Where(x => x.Key.ProductVariantId == productId).ToArray();
            var productSupply = supplyByProduct.Where(x => x.Key.ProductVariantId == productId).ToArray();
            var units = productFacts.Select(x => x.BaseUnitCode)
                .Concat(productDemand.Select(x => x.Key.BaseUnitCode))
                .Concat(productSupply.Select(x => x.Key.UnitCode))
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();

            foreach (var unit in units)
            {
                var unitFacts = productFacts.Where(x => x.BaseUnitCode == unit).ToArray();
                var unitDemand = productDemand.Where(x => x.Key.BaseUnitCode == unit).Select(x => x.Value).ToArray();
                var unitSupply = productSupply.Where(x => x.Key.UnitCode == unit).Select(x => x.Value).ToArray();
                var hasDemand = demandStatus != "Unavailable";
                var hasUnallocatableDemand = unitDemand.Any(x => x.HasUnallocatable);
                var hasUnconvertedSupply = unitSupply.Any(x => x.Incomplete);
                var confirmedDemand = unitDemand.Length == 0 ? 0m : unitDemand.Sum(x => x.Confirmed);
                var uncoveredDemand = unitDemand.Sum(x => x.Uncovered);
                var comparableDemand = hasDemand && !hasUnallocatableDemand && confirmedDemand > 0m;
                var coveredDemand = comparableDemand ? Math.Max(0m, confirmedDemand - uncoveredDemand) : (decimal?)null;
                decimal? coveredDemandPercentage = comparableDemand
                    ? decimal.Round(coveredDemand!.Value / confirmedDemand * 100m, 2, MidpointRounding.ToEven)
                    : null;
                availability.Add(new(productId, label, identity?.CategoryId, identity?.CategoryName, scopeKind,
                    scopedWarehouse, scopedWarehouseLabel, unit,
                    unitFacts.Where(x => x.StockStatus != "InTransit").Sum(x => x.OnHandQuantity),
                    unitFacts.Where(x => x.StockStatus == "Available").Sum(x => x.ReservedQuantity),
                    unitFacts.Where(x => x.StockStatus == "Available").Sum(x => x.FreeQuantity),
                    hasDemand ? confirmedDemand : null,
                    hasDemand && !hasUnallocatableDemand ? uncoveredDemand : null,
                    demandStatus,
                    purchasingAvailable && entityWide && !hasUnconvertedSupply
                        ? unitSupply.Sum(x => x.Quantity)
                        : null,
                    coveredDemand,
                    coveredDemandPercentage,
                    coveredDemandPercentage.HasValue ? 100m - coveredDemandPercentage.Value : null));
            }

            foreach (var unit in units)
            {
                var unitFacts = facts.Where(x => x.ProductVariantId == productId && x.BaseUnitCode == unit).ToArray();
                var grossIssues = unitFacts.Sum(x => x.PeriodIssueQuantity);
                var netConsumption = unitFacts.Sum(x => x.PeriodActivityLoaded ? x.PeriodNetConsumptionQuantity : x.PeriodIssueQuantity);
                var lastConsumption = unitFacts.Where(x => x.LastEligibleConsumptionDate.HasValue)
                    .Select(x => x.LastEligibleConsumptionDate).Max();
                var currentStock = unitFacts.Where(x => !x.MovementOnly && x.StockStatus != "InTransit").Sum(x => x.OnHandQuantity);
                decimal? daysCoverage = currentStock > 0 && netConsumption > 0 && windowDays > 0
                    ? decimal.Round(unitFacts.Where(x => x.StockStatus == "Available").Sum(x => x.FreeQuantity) / (netConsumption / windowDays), 1, MidpointRounding.ToEven)
                    : null;
                var productValue = valueVisible
                    ? unitFacts.Where(x => !x.MovementOnly && x.IsValuated && x.CarryingValue.HasValue && !string.IsNullOrWhiteSpace(x.CurrencyCode))
                        .GroupBy(x => x.CurrencyCode!, StringComparer.Ordinal)
                        .Select(group => new { Currency = group.Key, Amount = group.OrderBy(x => x.BalanceId).First().CarryingValue!.Value }).ToArray()
                    : [];
                var singleCurrencyValue = productValue.Length == 1 ? productValue[0] : null;
                movement.Add(new(productId, label, identity?.CategoryId, identity?.CategoryName, scopeKind,
                    scopedWarehouse, scopedWarehouseLabel, unit, currentStock, grossIssues, netConsumption,
                    lastConsumption, daysCoverage, singleCurrencyValue?.Amount, singleCurrencyValue?.Currency));
            }
        }

        var productValueRows = valueVisible
            ? facts.Where(x => !x.MovementOnly && x.IsValuated && x.CarryingValue.HasValue && !string.IsNullOrWhiteSpace(x.CurrencyCode))
                .GroupBy(x => (x.ProductVariantId, x.CurrencyCode!)).Select(group =>
                {
                    var source = group.OrderBy(x => x.BalanceId).First();
                    var identity = identities.GetValueOrDefault(group.Key.ProductVariantId);
                    return new InventoryProductValueProjectionDto(group.Key.ProductVariantId, identity?.DisplayName ?? "صنف غير متاح الوصف",
                        identity?.CategoryId, identity?.CategoryName, group.Key.Item2, source.CarryingValue!.Value);
                }).OrderBy(x => x.ProductLabel, StringComparer.Ordinal).ThenBy(x => x.CurrencyCode, StringComparer.Ordinal).ToArray()
            : [];
        var categoryValueRows = valueVisible
            ? productValueRows.Where(x => x.CategoryId.HasValue && !string.IsNullOrWhiteSpace(x.CategoryLabel))
                .GroupBy(x => (x.CategoryId!.Value, x.CategoryLabel!, x.CurrencyCode))
                .Select(group => new InventoryCategoryValueProjectionDto(group.Key.Value, group.Key.Item2,
                    group.Key.CurrencyCode, group.Sum(x => x.CarryingValue))).ToArray()
            : [];

        var productMovements = movement.GroupBy(x => x.ProductVariantId).ToDictionary(x => x.Key, x => new
        {
            CurrentStockQuantity = x.Sum(row => row.CurrentStockQuantity),
            GrossIssueQuantity = x.Sum(row => row.GrossIssueQuantity)
        });
        var nonmovingValue = valueVisible
            ? productValueRows.Where(row => productMovements.TryGetValue(row.ProductVariantId, out var item)
                  && item.CurrentStockQuantity > 0 && item.GrossIssueQuantity == 0)
                .GroupBy(x => x.CurrencyCode, StringComparer.Ordinal)
                .Select(group => new InventoryIntelligenceCurrencyValueDto(group.Key, group.Sum(x => x.CarryingValue))).ToArray()
            : [];
        var carryingByCurrency = valueVisible
            ? productValueRows.GroupBy(x => x.CurrencyCode, StringComparer.Ordinal)
                .Select(group => new InventoryIntelligenceCurrencyValueDto(group.Key, group.Sum(x => x.CarryingValue))).ToArray()
            : [];

        var lotRisks = facts.Where(x => !x.MovementOnly && x.LotId.HasValue && x.ExpiresOn.HasValue)
            .GroupBy(x => (x.ProductVariantId, x.WarehouseId, x.LotId, x.LotNumber, ExpiresOn: x.ExpiresOn!.Value, x.BaseUnitCode))
            .Select(group => new
            {
                group.Key.ProductVariantId, group.Key.WarehouseId, group.Key.LotId, group.Key.LotNumber,
                group.Key.ExpiresOn, group.Key.BaseUnitCode,
                Quantity = group.Sum(x => x.OnHandQuantity),
                WarehouseLabel = group.Select(x => x.WarehouseName).FirstOrDefault() ?? string.Empty
            })
            .Where(x => x.Quantity > 0 && (x.ExpiresOn < asOf || x.ExpiresOn <= asOf.AddDays(expiryHorizonDays)))
            .Select(x =>
            {
                var identity = identities.GetValueOrDefault(x.ProductVariantId);
                return new InventoryLotRiskProjectionDto(x.ProductVariantId, identity?.DisplayName ?? "صنف غير متاح الوصف",
                    identity?.CategoryId, identity?.CategoryName, x.WarehouseId, x.WarehouseLabel, x.LotId!.Value,
                    x.LotNumber, x.ExpiresOn, x.Quantity, x.BaseUnitCode, x.ExpiresOn < asOf ? "Expired" : "NearExpiry");
            }).OrderBy(x => x.ExpiresOn).ThenBy(x => x.ProductLabel, StringComparer.Ordinal).ToArray();

        var operationalRisks = facts.Where(x => !x.MovementOnly && x.OnHandQuantity > 0
                && (x.StockStatus is "QualityHold" or "Quarantine" or "Damaged" or "ReturnsInspection" or "Blocked" or "ScrapPending" or "InTransit"))
            .GroupBy(x => (x.ProductVariantId, x.WarehouseId, x.LotId, x.BaseUnitCode, x.StockStatus))
            .Select(group =>
            {
                var item = group.First();
                var kind = item.StockStatus == "InTransit" ? "InTransit" : "RestrictedStock";
                return new InventoryOperationalRiskProjectionDto(item.ProductVariantId,
                    identities.GetValueOrDefault(item.ProductVariantId)?.DisplayName ?? "صنف غير متاح الوصف",
                    item.WarehouseId, item.WarehouseName, item.LotId, item.BaseUnitCode,
                    group.Sum(x => x.OnHandQuantity), item.StockStatus, kind);
            }).ToList();
        operationalRisks.AddRange(negativeConditions.Select(item => new InventoryOperationalRiskProjectionDto(
            item.ProductVariantId, identities.GetValueOrDefault(item.ProductVariantId)?.DisplayName ?? "صنف غير متاح الوصف",
            item.WarehouseId, item.WarehouseName, item.LotId, facts.FirstOrDefault(x => x.ProductVariantId == item.ProductVariantId)?.BaseUnitCode ?? string.Empty,
            item.ShortfallBaseQuantity, item.StockStatus, "NegativeStock")));
        operationalRisks.AddRange(adjustmentPatterns.Select(item => new InventoryOperationalRiskProjectionDto(
            item.ProductVariantId, identities.GetValueOrDefault(item.ProductVariantId)?.DisplayName ?? "صنف غير متاح الوصف",
            item.WarehouseId, item.WarehouseName, null, item.BaseUnitCode, item.AbsoluteQuantity, "RepeatedAdjustment", "RepeatedAdjustment")));

        var uncoveredProducts = availability.Where(x => x.UncoveredDemandQuantity > 0)
            .Select(x => x.ProductVariantId).Distinct().LongCount();
        var nonmovingProducts = movement.Where(x => x.CurrentStockQuantity > 0 && x.GrossIssueQuantity == 0)
            .Select(x => x.ProductVariantId).Distinct().LongCount();
        var expiredCount = lotRisks.LongCount(x => x.Risk == "Expired");
        var nearExpiryCount = lotRisks.LongCount(x => x.Risk == "NearExpiry");
        return new(new(carryingByCurrency, uncoveredProducts, nonmovingProducts, nonmovingValue, expiredCount,
                nearExpiryCount, operationalRisks.Count),
            availability.OrderBy(x => x.ProductLabel, StringComparer.Ordinal).ThenBy(x => x.UnitCode, StringComparer.Ordinal).ToArray(),
            movement.OrderBy(x => x.ProductLabel, StringComparer.Ordinal).ThenBy(x => x.UnitCode, StringComparer.Ordinal).ToArray(),
            productValueRows, categoryValueRows, lotRisks, operationalRisks);
    }

    private static List<InventoryMetricDto> BuildMetrics(IReadOnlyList<InventoryIntelligencePositionFact> facts,
        Dictionary<Guid, CatalogVariantIdentity> identities, DateOnly asOf, bool entityWide)
    {
        var result = new List<InventoryMetricDto>();
        Add("physical-stock", facts, x => x.OnHandQuantity, x => x.StockStatus is not "InTransit", null);
        Add("reserved-stock", facts, x => x.ReservedQuantity, x => x.StockStatus == "Available", null);
        Add("available-stock", facts, x => x.FreeQuantity, x => x.StockStatus == "Available", null);
        foreach (var status in new[] { "QualityHold", "Quarantine", "Damaged", "ReturnsInspection", "Blocked", "ScrapPending", "InTransit" })
            Add($"stock-status.{status.ToLowerInvariant()}", facts, x => x.OnHandQuantity, x => x.StockStatus == status, null);
        Add("expired-positive-stock", facts, x => x.OnHandQuantity, x => x.LotId.HasValue && x.ExpiresOn < asOf && x.OnHandQuantity > 0, null);
        Add("observed-issues", facts, x => x.PeriodIssueQuantity, _ => true, null, includeMovementOnly: true);
        Add("observed-returns", facts, x => x.PeriodReturnQuantity, _ => true, null, includeMovementOnly: true);
        Add("observed-adjustments", facts, x => x.PeriodAdjustmentQuantity, _ => true, null, includeMovementOnly: true);
        foreach (var product in facts.Where(x => !string.IsNullOrWhiteSpace(x.BaseUnitCode))
                     .GroupBy(x => (x.ProductVariantId, x.BaseUnitCode)))
        {
            if (!identities.TryGetValue(product.Key.ProductVariantId, out var identity)) continue;
            result.Add(new("observed-issues-by-product", product.Sum(x => x.PeriodIssueQuantity), product.Key.BaseUnitCode,
                Count: 1, SubjectLabel: identity.DisplayName, CategoryId: identity.CategoryId, CategoryLabel: identity.CategoryName));
            result.Add(new("issue-movement-frequency", product.Sum(x => x.PeriodIssueMovementCount), "movement", Count: product.Sum(x => x.PeriodIssueMovementCount),
                SubjectLabel: identity.DisplayName, CategoryId: identity.CategoryId, CategoryLabel: identity.CategoryName));
            var lastIssue = product.Where(x => x.LastEligibleConsumptionDate.HasValue).Select(x => x.LastEligibleConsumptionDate).Max();
            if (lastIssue.HasValue)
                result.Add(new("last-eligible-consumption", 0m, "date", Count: 1, SubjectLabel: identity.DisplayName,
                    CategoryId: identity.CategoryId, CategoryLabel: identity.CategoryName, ObservedOn: lastIssue.Value));
        }
        var categorized = facts.Where(x => !x.MovementOnly && !string.IsNullOrWhiteSpace(x.BaseUnitCode) && identities.TryGetValue(x.ProductVariantId, out var identity) &&
                                             identity.CategoryId.HasValue && !string.IsNullOrWhiteSpace(identity.CategoryName))
            .GroupBy(x => (x.BaseUnitCode, CategoryId: identities[x.ProductVariantId].CategoryId!.Value,
                CategoryLabel: identities[x.ProductVariantId].CategoryName!));
        foreach (var group in categorized)
        {
            result.Add(new("category.physical-stock", group.Where(x => x.StockStatus != "InTransit").Sum(x => x.OnHandQuantity), group.Key.BaseUnitCode,
                Count: group.LongCount(), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel));
            result.Add(new("category.reserved-stock", group.Where(x => x.StockStatus == "Available").Sum(x => x.ReservedQuantity), group.Key.BaseUnitCode,
                Count: group.LongCount(), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel));
            result.Add(new("category.available-stock", group.Where(x => x.StockStatus == "Available").Sum(x => x.FreeQuantity), group.Key.BaseUnitCode,
                Count: group.LongCount(), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel));
        }
        if (entityWide)
        {
            foreach (var currency in facts.Where(x => x.IsValuated && x.CarryingValue is not null)
                         .GroupBy(x => x.ProductVariantId).Select(group => group.First())
                         .GroupBy(x => x.CurrencyCode))
                result.Add(new("carrying-value", currency.Sum(x => x.CarryingValue!.Value), "", currency.Key, currency.LongCount()));
        }
        return result;

        void Add(string code, IReadOnlyList<InventoryIntelligencePositionFact> source, Func<InventoryIntelligencePositionFact, decimal> value,
            Func<InventoryIntelligencePositionFact, bool> predicate, string? currency, bool includeMovementOnly = false)
        {
            foreach (var unitGroup in source.Where(x => includeMovementOnly || !x.MovementOnly).Where(predicate)
                         .Where(x => !string.IsNullOrWhiteSpace(x.BaseUnitCode)).GroupBy(x => (x.BaseUnitCode, x.CurrencyCode)))
                result.Add(new(code, unitGroup.Sum(value), unitGroup.Key.BaseUnitCode, currency ?? unitGroup.Key.CurrencyCode, unitGroup.LongCount()));
        }
    }

    private static List<InventoryMetricDto> BuildDaysCoverageMetrics(IReadOnlyList<InventoryIntelligencePositionFact> facts,
        Dictionary<Guid, CatalogVariantIdentity> identities, DateOnly from, DateOnly to)
    {
        var dayCount = to.DayNumber - from.DayNumber + 1;
        if (dayCount <= 0) return [];
        var output = new List<InventoryMetricDto>();
        foreach (var product in facts.Where(x => x.StockStatus == "Available" && !string.IsNullOrWhiteSpace(x.BaseUnitCode))
                     .GroupBy(x => (x.ProductVariantId, x.BaseUnitCode)))
        {
            var free = product.Sum(x => x.FreeQuantity);
            var issues = product.Sum(x => x.PeriodActivityLoaded ? x.PeriodNetConsumptionQuantity : x.PeriodIssueQuantity);
            if (free <= 0 || issues <= 0 || !identities.TryGetValue(product.Key.ProductVariantId, out var identity)) continue;
            var dailyConsumption = issues / dayCount;
            if (dailyConsumption <= 0) continue;
            output.Add(new("days-coverage", decimal.Round(free / dailyConsumption, 1, MidpointRounding.ToEven),
                "day", null, 1, identity.DisplayName, identity.CategoryId, identity.CategoryName));
        }
        return output;
    }

    private static IEnumerable<InventoryMetricDto> BuildProductValueMetrics(IReadOnlyList<InventoryIntelligencePositionFact> facts,
        Dictionary<Guid, CatalogVariantIdentity> identities)
    {
        var products = facts.Where(x => x.IsValuated && x.CarryingValue is not null && !string.IsNullOrWhiteSpace(x.CurrencyCode))
            .GroupBy(x => x.ProductVariantId).Select(group => group.OrderBy(x => x.BalanceId).First())
            .Where(x => identities.ContainsKey(x.ProductVariantId)).ToArray();
        foreach (var currencyGroup in products.GroupBy(x => x.CurrencyCode!, StringComparer.Ordinal))
        {
            var total = currencyGroup.Sum(x => x.CarryingValue!.Value);
            foreach (var product in currencyGroup.OrderBy(x => identities[x.ProductVariantId].DisplayName, StringComparer.Ordinal))
            {
                var label = identities[product.ProductVariantId].DisplayName;
                var identity = identities[product.ProductVariantId];
                yield return new("carrying-value-by-product", product.CarryingValue!.Value, string.Empty, currencyGroup.Key, 1, label, identity.CategoryId, identity.CategoryName);
                if (total > 0)
                    yield return new("observed-value-share", decimal.Round(product.CarryingValue.Value / total * 100m, 1, MidpointRounding.ToEven), "%", currencyGroup.Key, 1, label, identity.CategoryId, identity.CategoryName);
            }
        }
        foreach (var category in facts.Where(x => x.IsValuated && x.CarryingValue is not null && !string.IsNullOrWhiteSpace(x.CurrencyCode))
                     .GroupBy(x => x.ProductVariantId).Select(group => group.OrderBy(x => x.BalanceId).First())
                     .Where(x => identities.TryGetValue(x.ProductVariantId, out var identity) && identity.CategoryId.HasValue && !string.IsNullOrWhiteSpace(identity.CategoryName))
                     .GroupBy(x => (identities[x.ProductVariantId].CategoryId, identities[x.ProductVariantId].CategoryName, x.CurrencyCode)))
            yield return new("category.carrying-value", category.Sum(x => x.CarryingValue!.Value), string.Empty, category.Key.CurrencyCode,
                category.LongCount(), CategoryId: category.Key.CategoryId, CategoryLabel: category.Key.CategoryName);
    }

    private static List<EvaluatedDemand> EvaluateDemand(IReadOnlyList<InventoryIntelligenceDemandFact> demand,
        IReadOnlyList<InventoryIntelligenceReservationFact> reservations, IReadOnlyList<InventoryIntelligencePositionFact> stock)
    {
        var reservedByLine = reservations.Where(x => (x.SourceModule.Equals("sales", StringComparison.OrdinalIgnoreCase)
                || x.SourceModule.Equals("manufacturing", StringComparison.OrdinalIgnoreCase)) && x.SourceLineId is not null)
            .GroupBy(x => (x.SourceDocumentId, x.SourceLineId!.Value)).ToDictionary(g => g.Key, g => g.Sum(x => x.ReservedQuantity));
        var available = stock.Where(x => x.StockStatus == "Available" && !string.IsNullOrWhiteSpace(x.BaseUnitCode))
            .GroupBy(x => (x.ProductVariantId, x.BaseUnitCode, x.BranchId)).ToDictionary(g => g.Key, g => g.Sum(x => x.FreeQuantity));
        var output = new List<EvaluatedDemand>();
        foreach (var group in demand.GroupBy(x => (x.ProductVariantId, x.BaseUnitCode, x.BranchId)))
        {
            var unallocatable = group.Key.BranchId is null && stock.Any(x => x.ProductVariantId == group.Key.ProductVariantId
                && string.Equals(x.BaseUnitCode, group.Key.BaseUnitCode, StringComparison.Ordinal)
                && x.BranchId.HasValue && x.FreeQuantity > 0);
            var freeRemaining = available.GetValueOrDefault(group.Key);
            foreach (var line in group.OrderBy(x => x.NeedDate ?? DateOnly.MaxValue).ThenBy(x => x.SourceLineId))
            {
                var reserved = reservedByLine.GetValueOrDefault((line.SourceDocumentId, line.SourceLineId));
                if (reserved > line.RemainingBaseQuantity)
                {
                    output.Add(new(line, reserved, 0, 0, true, unallocatable));
                    continue;
                }
                if (unallocatable)
                {
                    output.Add(new(line, reserved, 0, 0, false, true));
                    continue;
                }
                var uncoveredBeforeFree = Math.Max(0m, line.RemainingBaseQuantity - reserved);
                var coveredByFree = Math.Min(freeRemaining, uncoveredBeforeFree);
                freeRemaining -= coveredByFree;
                output.Add(new(line, reserved, Math.Max(0m, uncoveredBeforeFree - coveredByFree), coveredByFree, false, false));
            }
        }
        return output;
    }

    private static IEnumerable<InventoryMetricDto> BuildDemandMetrics(IReadOnlyList<EvaluatedDemand> demand,
        Dictionary<Guid, CatalogVariantIdentity> identities)
        => demand.Where(x => !x.ConflictingReservation).GroupBy(x => x.Source.BaseUnitCode).SelectMany(group => new[]
        {
            new InventoryMetricDto("confirmed-demand", group.Sum(x => x.Source.RemainingBaseQuantity), group.Key, Count: group.LongCount()),
            new InventoryMetricDto("reserved-confirmed-demand", group.Sum(x => x.ReservedQuantity), group.Key, Count: group.LongCount(x => x.ReservedQuantity > 0)),
            new InventoryMetricDto("uncovered-demand", group.Where(x => !x.Unallocatable).Sum(x => x.UncoveredQuantity), group.Key,
                Count: group.LongCount(x => !x.Unallocatable && x.UncoveredQuantity > 0)),
            new InventoryMetricDto("unallocated-confirmed-demand", group.Where(x => x.Unallocatable)
                    .Sum(x => Math.Max(0m, x.Source.RemainingBaseQuantity - x.ReservedQuantity)), group.Key,
                Count: group.LongCount(x => x.Unallocatable && x.Source.RemainingBaseQuantity > x.ReservedQuantity))
        }).Concat(demand.Where(x => !x.ConflictingReservation && identities.TryGetValue(x.Source.ProductVariantId, out var identity) &&
                                      identity.CategoryId.HasValue && !string.IsNullOrWhiteSpace(identity.CategoryName))
            .GroupBy(x => (x.Source.BaseUnitCode, CategoryId: identities[x.Source.ProductVariantId].CategoryId!.Value,
                CategoryLabel: identities[x.Source.ProductVariantId].CategoryName!))
            .SelectMany(group => new[]
            {
                new InventoryMetricDto("category.confirmed-demand", group.Sum(x => x.Source.RemainingBaseQuantity), group.Key.BaseUnitCode,
                    Count: group.LongCount(), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel),
                new InventoryMetricDto("category.reserved-demand", group.Sum(x => x.ReservedQuantity), group.Key.BaseUnitCode,
                    Count: group.LongCount(x => x.ReservedQuantity > 0), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel),
                new InventoryMetricDto("category.uncovered-demand", group.Where(x => !x.Unallocatable).Sum(x => x.UncoveredQuantity), group.Key.BaseUnitCode,
                    Count: group.LongCount(x => !x.Unallocatable && x.UncoveredQuantity > 0), CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel),
                new InventoryMetricDto("category.unallocated-confirmed-demand", group.Where(x => x.Unallocatable)
                        .Sum(x => Math.Max(0m, x.Source.RemainingBaseQuantity - x.ReservedQuantity)), group.Key.BaseUnitCode,
                    Count: group.LongCount(x => x.Unallocatable && x.Source.RemainingBaseQuantity > x.ReservedQuantity),
                    CategoryId: group.Key.CategoryId, CategoryLabel: group.Key.CategoryLabel)
            }));

    private static IEnumerable<InventoryMetricDto> BuildPurchaseSupplyMetrics(IReadOnlyList<NormalizedPurchaseSupply> supply,
        Dictionary<Guid, CatalogVariantIdentity> identities)
        => supply.Where(x => identities.ContainsKey(x.ProductVariantId)).GroupBy(x => (x.ProductVariantId, x.UnitCode))
            .Select(group => new InventoryMetricDto("open-purchase-order-supply", group.Sum(x => x.Quantity), group.Key.UnitCode,
                Count: group.LongCount(), SubjectLabel: identities[group.Key.ProductVariantId].DisplayName,
                CategoryId: identities[group.Key.ProductVariantId].CategoryId, CategoryLabel: identities[group.Key.ProductVariantId].CategoryName));

    private static List<NormalizedPurchaseSupply> NormalizePurchaseSupply(IReadOnlyList<InventoryIntelligenceOpenPurchaseOrderLine> lines,
        Dictionary<(Guid ProductId, string UnitCode), (decimal Factor, string BaseCode)> conversionByCode,
        IReadOnlyList<InventoryIntelligencePositionFact> positions)
    {
        var baseUnits = positions.Where(x => !string.IsNullOrWhiteSpace(x.BaseUnitCode)).GroupBy(x => x.ProductVariantId)
            .ToDictionary(x => x.Key, x => x.Select(f => f.BaseUnitCode).Distinct(StringComparer.Ordinal).ToArray());
        return lines.Select(line =>
        {
            if (line.UomCode is not null && conversionByCode.TryGetValue((line.ProductVariantId, line.UomCode), out var conversion))
                return new NormalizedPurchaseSupply(line.ProductVariantId, line.SourceLineId, decimal.Round(line.RemainingQuantity * conversion.Factor, 6, MidpointRounding.ToEven), conversion.BaseCode, true);
            if (line.UomCode is not null && baseUnits.TryGetValue(line.ProductVariantId, out var matchingUnits) && matchingUnits.Length == 1 &&
                string.Equals(line.UomCode, matchingUnits[0], StringComparison.OrdinalIgnoreCase))
                return new NormalizedPurchaseSupply(line.ProductVariantId, line.SourceLineId, line.RemainingQuantity, matchingUnits[0], true);
            return new NormalizedPurchaseSupply(line.ProductVariantId, line.SourceLineId, line.RemainingQuantity, line.UomCode ?? string.Empty, false);
        }).ToList();
    }

    private static List<Candidate> BuildShortageRecommendations(IReadOnlyList<EvaluatedDemand> demand,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities)
        => demand.Where(x => !x.ConflictingReservation && !x.Unallocatable && x.UncoveredQuantity > 0).Select(x =>
        {
            var production = x.Source.SourceType == "ManufacturingMaterialRequirement";
            var evidence = new AnalysisEvidenceDto(production ? "ProductionMaterialDemand" : "ConfirmedSalesDemand", x.Source.SourceReference, x.Source.NeedDate, string.Empty, 0,
                production ? "متطلب إنتاج مؤكد لم يُغطَّ بالكامل بالمخزون المتاح بعد احتساب الحجز المرتبط." : "طلب بيع مؤكد لم يُغطَّ بالكامل بالمخزون المتاح بعد احتساب الحجز المرتبط.", SourceItemId: x.Source.SourceLineId,
                SourceType: production ? "manufacturing.material-requirement" : "sales.order-line", AnalysisPeriod: "as-of", Quantity: x.UncoveredQuantity, UnitCode: x.Source.BaseUnitCode,
                ExplanationEn: production ? "A confirmed production material requirement remains uncovered after linked reservations and eligible available stock are considered." :
                    "A confirmed sales order remains partially uncovered after its linked reservations and eligible available stock are considered.");
            return new Candidate("shortage.review", production ? "مراجعة عجز مواد الإنتاج" : "مراجعة عجز طلب مؤكد", production
                    ? "بعد احتساب الحجز والمخزون المتاح، تبقى كمية من متطلب إنتاج مؤكد بلا تغطية."
                    : "بعد احتساب الحجز والمخزون المتاح، تبقى كمية من طلب بيع مؤكد بلا تغطية.",
                production ? "الإنتاج والمخزون" : "المبيعات والمخزون", production ? "مراجعة متطلبات المواد" : "مراجعة تنفيذ الطلب", "High", identities.GetValueOrDefault(x.Source.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة",
                x.UncoveredQuantity, x.Source.BaseUnitCode, null, null, evidence,
                ExplanationEn: production ? "A confirmed production material requirement remains uncovered after linked reservations and eligible available stock are considered." :
                    "A confirmed sales order remains partially uncovered after its linked reservations and eligible available stock are considered.",
                CategoryId: identities.GetValueOrDefault(x.Source.ProductVariantId)?.CategoryId,
                CategoryLabel: identities.GetValueOrDefault(x.Source.ProductVariantId)?.CategoryName,
                ProductVariantId: x.Source.ProductVariantId);
        }).ToList();

    private static List<Candidate> BuildOpenPurchaseOrderReviewRecommendations(
        IReadOnlyList<InventoryIntelligenceOpenPurchaseOrderLine> lines,
        IReadOnlyList<NormalizedPurchaseSupply> normalized,
        IReadOnlyList<InventoryIntelligencePositionFact> positions,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities)
    {
        var normalizedByLine = normalized.ToDictionary(x => x.SourceLineId);
        var nonmovingStockProducts = positions.Where(x => x.StockStatus == "Available").GroupBy(x => x.ProductVariantId)
            .Where(group => group.Sum(x => x.OnHandQuantity) > 0 && group.Sum(x => x.PeriodIssueQuantity) == 0)
            .Select(group => group.Key).ToHashSet();
        return lines.Where(line => nonmovingStockProducts.Contains(line.ProductVariantId) &&
                                   normalizedByLine.TryGetValue(line.SourceLineId, out var quantity) && quantity.Converted)
            .Select(line =>
            {
                var quantity = normalizedByLine[line.SourceLineId];
                var label = identities.GetValueOrDefault(line.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
                var evidence = new AnalysisEvidenceDto("OpenPurchaseOrderLine", "بند أمر شراء مفتوح", null, string.Empty, 0,
                    "كمية شراء ما زالت مفتوحة؛ تاريخ الوصول ومخزن الوجهة غير متاحين في مصدر المشتريات.",
                    SourceItemId: line.SourceLineId, SourceType: "purchasing.open-order-line", AnalysisPeriod: "as-of",
                    Quantity: quantity.Quantity, UnitCode: quantity.UnitCode,
                    ExplanationEn: "The order line still has an open quantity. The source does not provide a reliable arrival date or destination warehouse.");
                return new Candidate("purchase.open-order.review", "مراجعة توريد قائم قبل إضافة كمية جديدة",
                    "يوجد بند أمر شراء بكمية لم تُستلم أو تُغلق بعد. راجع أمر الشراء القائم قبل إنشاء توريد إضافي؛ لا يتوفر تاريخ وصول أو مخزن وجهة موثوق للتحقق من التغطية.",
                    "المشتريات", "مراجعة أوامر الشراء المفتوحة", "Low", label, quantity.Quantity, quantity.UnitCode, null, null, evidence,
                    ExplanationEn: "An open purchase order line still has an unreceived or unclosed quantity. Review it before adding more supply; the source does not provide a reliable arrival date or destination warehouse.",
                    CategoryId: identities.GetValueOrDefault(line.ProductVariantId)?.CategoryId,
                    CategoryLabel: identities.GetValueOrDefault(line.ProductVariantId)?.CategoryName,
                    ProductVariantId: line.ProductVariantId);
            }).ToList();
    }

    private static List<Candidate> BuildPurchaseNeedRecommendations(
        IReadOnlyList<EvaluatedDemand> demand,
        IReadOnlyList<InventoryIntelligenceOpenPurchaseOrderLine> purchaseLines,
        IReadOnlyList<NormalizedPurchaseSupply> normalizedSupply,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities)
    {
        var normalizedByLine = normalizedSupply.ToDictionary(x => x.SourceLineId);
        var openByProduct = purchaseLines.GroupBy(x => x.ProductVariantId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var output = new List<Candidate>();
        foreach (var shortage in demand.Where(x => !x.ConflictingReservation && x.Source.SourceType == "SalesOrder" && x.UncoveredQuantity > 0))
        {
            var productName = identities.GetValueOrDefault(shortage.Source.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
            var demandEvidence = new AnalysisEvidenceDto("ConfirmedSalesDemand", shortage.Source.SourceReference, shortage.Source.NeedDate,
                string.Empty, 0, "طلب بيع مؤكد ما زال غير مغطى بعد احتساب الحجز والمخزون المؤهل.",
                SourceItemId: shortage.Source.SourceLineId, SourceType: "sales.order-line", AnalysisPeriod: "as-of",
                Quantity: shortage.UncoveredQuantity, UnitCode: shortage.Source.BaseUnitCode,
                ExplanationEn: "Confirmed sales demand remains uncovered after linked reservations and eligible stock are considered.");

            if (openByProduct.TryGetValue(shortage.Source.ProductVariantId, out var outstandingLines))
            {
                var comparable = outstandingLines.Select(line => (Line: line, Supply: normalizedByLine.GetValueOrDefault(line.SourceLineId)))
                    .Where(x => x.Supply is { Converted: true } && x.Supply.UnitCode.Equals(shortage.Source.BaseUnitCode, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x.Line.SourceLineId).ToArray();
                if (comparable.Length == 0) continue;

                var purchaseEvidence = comparable.Select(x => new AnalysisEvidenceDto("OpenPurchaseOrderLine", "بند أمر شراء مفتوح", null,
                    string.Empty, 0, "يوجد بند أمر شراء بكمية غير مغلقة. لا يتوفر تاريخ وصول أو مخزن وجهة موثوق في المصدر.",
                    SourceItemId: x.Line.SourceLineId, SourceType: "purchasing.open-order-line", AnalysisPeriod: "as-of",
                    Quantity: x.Supply!.Quantity, UnitCode: x.Supply.UnitCode,
                    ExplanationEn: "An open purchase order line remains. Its reliable arrival date and destination warehouse are unavailable."))
                    .ToArray();
                output.Add(new("purchase.duplicate.review", "مراجعة أمر شراء قائم قبل طلب توريد إضافي",
                    "يوجد طلب بيع غير مغطى وبند شراء مفتوح للصنف نفسه. راجع الكمية القائمة قبل طلب توريد إضافي؛ لا يفترض التحليل موعد وصول أو جهة استلام.",
                    "المشتريات", "مراجعة أمر الشراء والطلب المرتبط", "Medium", productName, shortage.UncoveredQuantity,
                    shortage.Source.BaseUnitCode, null, null, demandEvidence, purchaseEvidence,
                    "Confirmed demand remains uncovered while an open purchase line exists for this product. Review that order before requesting more supply; no arrival date or destination is assumed.",
                    CategoryId: identities.GetValueOrDefault(shortage.Source.ProductVariantId)?.CategoryId,
                    CategoryLabel: identities.GetValueOrDefault(shortage.Source.ProductVariantId)?.CategoryName,
                    ProductVariantId: shortage.Source.ProductVariantId));
                continue;
            }

            output.Add(new("purchase.need.review", "مراجعة احتياج التوريد لطلب مؤكد",
                "يبقى طلب بيع مؤكد غير مغطى بالمخزون المتاح، ولا يظهر بند أمر شراء مفتوح قابل للمقارنة لهذا الصنف. راجع الاحتياج قبل اتخاذ قرار توريد.",
                "المشتريات", "مراجعة احتياج الصنف", "High", productName, shortage.UncoveredQuantity,
                shortage.Source.BaseUnitCode, null, null, demandEvidence,
                ExplanationEn: "Confirmed sales demand remains uncovered and no comparable open purchase line is recorded. Review the supply need before deciding whether to procure.",
                CategoryId: identities.GetValueOrDefault(shortage.Source.ProductVariantId)?.CategoryId,
                CategoryLabel: identities.GetValueOrDefault(shortage.Source.ProductVariantId)?.CategoryName,
                ProductVariantId: shortage.Source.ProductVariantId));
        }
        return output;
    }

    private static List<Candidate> BuildRedistributionRecommendations(
        IReadOnlyList<InventoryIntelligenceDemandFact> demand,
        IReadOnlyList<InventoryIntelligenceReservationFact> reservations,
        IReadOnlyList<InventoryIntelligencePositionFact> positions,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities)
    {
        var salesDemand = demand.Where(x => x.SourceType == "SalesOrder" && x.BranchId.HasValue && !string.IsNullOrWhiteSpace(x.BaseUnitCode)).ToArray();
        var stock = positions.Where(x => x.StockStatus == "Available" && x.BranchId.HasValue && x.FreeQuantity > 0 &&
                                         !string.IsNullOrWhiteSpace(x.BaseUnitCode)).ToArray();
        if (salesDemand.Length == 0 || stock.Length == 0) return [];

        var reservedByLine = reservations.Where(x => x.Status == "Active" && x.SourceModule.Equals("sales", StringComparison.OrdinalIgnoreCase) && x.SourceLineId is not null)
            .GroupBy(x => (x.SourceDocumentId, x.SourceLineId!.Value)).ToDictionary(x => x.Key, x => x.Sum(row => row.ReservedQuantity));
        var demandGroups = salesDemand.GroupBy(x => (x.ProductVariantId, x.BaseUnitCode));
        var output = new List<Candidate>();
        foreach (var productDemand in demandGroups)
        {
            var productStock = stock.Where(x => x.ProductVariantId == productDemand.Key.ProductVariantId &&
                                                 string.Equals(x.BaseUnitCode, productDemand.Key.BaseUnitCode, StringComparison.Ordinal)).ToArray();
            var demandByBranch = productDemand.GroupBy(x => x.BranchId!.Value)
                .ToDictionary(group => group.Key, group => group.OrderBy(x => x.NeedDate ?? DateOnly.MaxValue).ThenBy(x => x.SourceLineId).ToArray());
            var freeByBranch = productStock.GroupBy(x => x.BranchId!.Value).ToDictionary(group => group.Key, group => group.Sum(x => x.FreeQuantity));
            var targetGaps = new List<(InventoryIntelligenceDemandFact Line, decimal Quantity)>();
            var transferableByBalance = new Dictionary<Guid, decimal>();

            foreach (var (branch, lines) in demandByBranch.OrderBy(x => x.Key))
            {
                var remainingFree = freeByBranch.GetValueOrDefault(branch);
                foreach (var line in lines)
                {
                    var reserved = reservedByLine.GetValueOrDefault((line.SourceDocumentId, line.SourceLineId));
                    if (reserved > line.RemainingBaseQuantity) continue;
                    var need = Math.Max(0m, line.RemainingBaseQuantity - reserved);
                    var covered = Math.Min(remainingFree, need);
                    remainingFree -= covered;
                    var gap = need - covered;
                    if (gap > 0) targetGaps.Add((line, gap));
                }
            }

            foreach (var sourceBranch in productStock.Select(x => x.BranchId!.Value).Distinct().Order())
            {
                var sourceLines = demand.Where(line => line.ProductVariantId == productDemand.Key.ProductVariantId
                    && string.Equals(line.BaseUnitCode, productDemand.Key.BaseUnitCode, StringComparison.Ordinal)
                    && line.BranchId == sourceBranch
                    && line.SourceType is "SalesOrder" or "ManufacturingMaterialRequirement").ToArray();
                var protectOwnDemand = sourceLines.Sum(line =>
                {
                    var reserved = reservedByLine.GetValueOrDefault((line.SourceDocumentId, line.SourceLineId));
                    return reserved > line.RemainingBaseQuantity ? line.RemainingBaseQuantity : Math.Max(0m, line.RemainingBaseQuantity - reserved);
                });
                foreach (var sourceBalance in productStock.Where(x => x.BranchId == sourceBranch).OrderBy(x => x.WarehouseId).ThenBy(x => x.BalanceId))
                {
                    var protectedHere = Math.Min(protectOwnDemand, sourceBalance.FreeQuantity);
                    protectOwnDemand -= protectedHere;
                    transferableByBalance[sourceBalance.BalanceId] = sourceBalance.FreeQuantity - protectedHere;
                }
            }

            foreach (var target in targetGaps)
            {
                var remainingTargetNeed = target.Quantity;
                foreach (var sourceBranch in productStock.Select(x => x.BranchId!.Value).Distinct()
                             .Where(x => x != target.Line.BranchId).Order())
                {
                    var sourceBalances = productStock.Where(x => x.BranchId == sourceBranch)
                        .OrderBy(x => x.WarehouseId).ThenBy(x => x.BalanceId).ToArray();
                    foreach (var sourceBalance in sourceBalances)
                    {
                        var surplus = transferableByBalance.GetValueOrDefault(sourceBalance.BalanceId);
                        if (surplus <= 0 || remainingTargetNeed <= 0) continue;
                        var quantity = Math.Min(surplus, remainingTargetNeed);
                        var label = identities.GetValueOrDefault(target.Line.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
                        var targetEvidence = new AnalysisEvidenceDto("ConfirmedSalesDemand", target.Line.SourceReference, target.Line.NeedDate,
                            string.Empty, 0, "طلب بيع مؤكد غير مغطى بكمية متاحة في فرعه بعد احتساب الحجز المرتبط.",
                            SourceItemId: target.Line.SourceLineId, SourceType: "sales.order-line", AnalysisPeriod: "as-of",
                            Quantity: quantity, UnitCode: target.Line.BaseUnitCode,
                            ExplanationEn: "Confirmed demand remains uncovered by eligible stock in its branch after linked reservations are considered.");
                        var sourceEvidence = new AnalysisEvidenceDto("InventoryPosition", $"{label} · {sourceBalance.WarehouseName}", null,
                            string.Empty, 0, "كمية متاحة فائضة عن الطلب المؤكد المرصود في الفرع المصدر؛ يلزم التحقق التشغيلي قبل النقل.",
                            SourceItemId: sourceBalance.BalanceId, SourceType: "inventory.stock-balance", SourceVersion: sourceBalance.SourceVersion,
                            AnalysisPeriod: "as-of", Quantity: surplus, UnitCode: sourceBalance.BaseUnitCode,
                            WarehouseLabel: sourceBalance.WarehouseName,
                            ExplanationEn: "Eligible quantity remains after protecting confirmed demand observed in the source branch. Verify the operational transfer before creating a document.");
                        output.Add(new("redistribution.review", "مراجعة تحويل داخلي بين الفروع",
                            $"يوجد طلب مؤكد غير مغطى في فرع، مع كمية متاحة في {sourceBalance.WarehouseName} بعد حماية الطلب المؤكد المرصود في الفرع المصدر. راجع صلاحية التحويل وموقع الاستلام قبل إنشاء أي مستند.",
                            "المخازن", "مراجعة التحويلات المخزنية", "Medium", label, quantity, target.Line.BaseUnitCode,
                            null, null, targetEvidence, [sourceEvidence],
                            $"Confirmed demand remains uncovered in one branch, while {sourceBalance.WarehouseName} has eligible quantity remaining after observed demand in the source branch is protected. Verify transfer eligibility and receiving location before creating a document.",
                            CategoryId: identities.GetValueOrDefault(target.Line.ProductVariantId)?.CategoryId,
                            CategoryLabel: identities.GetValueOrDefault(target.Line.ProductVariantId)?.CategoryName,
                            ProductVariantId: target.Line.ProductVariantId,
                            WarehouseId: sourceBalance.WarehouseId));
                        transferableByBalance[sourceBalance.BalanceId] = surplus - quantity;
                        remainingTargetNeed -= quantity;
                        if (remainingTargetNeed <= 0) break;
                    }
                    if (remainingTargetNeed <= 0) break;
                }
            }
        }
        return output;
    }

    private static List<Candidate> BuildReservationConflictRecommendations(
        IReadOnlyList<InventoryIntelligenceDemandFact> demand,
        IReadOnlyList<InventoryIntelligenceReservationFact> reservations,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities)
    {
        var activeByLine = reservations.Where(x => x.Status == "Active" && x.SourceModule.Equals("sales", StringComparison.OrdinalIgnoreCase) && x.SourceLineId is not null)
            .GroupBy(x => (x.SourceDocumentId, x.SourceLineId!.Value)).ToDictionary(x => x.Key, x => x.OrderBy(row => row.ReservationId).ToArray());
        var output = new List<Candidate>();
        foreach (var line in demand.Where(x => x.SourceType == "SalesOrder" && x.SourceLineId != Guid.Empty))
        {
            if (!activeByLine.TryGetValue((line.SourceDocumentId, line.SourceLineId), out var linked) || linked.Length == 0) continue;
            var totalReserved = linked.Sum(x => x.ReservedQuantity);
            if (totalReserved <= line.RemainingBaseQuantity) continue;
            var demandAvailableForReservation = line.RemainingBaseQuantity;
            foreach (var reservation in linked)
            {
                var protectedByThisReservation = Math.Min(demandAvailableForReservation, reservation.ReservedQuantity);
                demandAvailableForReservation -= protectedByThisReservation;
                var affected = reservation.ReservedQuantity - protectedByThisReservation;
                if (affected <= 0) continue;
                var product = identities.GetValueOrDefault(line.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
                var reservationEvidence = new AnalysisEvidenceDto("InventoryReservation", "حجز مرتبط بطلب بيع مؤكد", null, string.Empty, 0,
                    "الكمية المحجوزة تتجاوز المتبقي المسجل في الطلب المرتبط.", SourceItemId: reservation.ReservationId,
                    SourceType: "inventory.reservation", AnalysisPeriod: "as-of", Quantity: reservation.ReservedQuantity,
                    UnitCode: line.BaseUnitCode,
                    ExplanationEn: "The active reservation exceeds the remaining quantity recorded on its linked order.");
                var demandEvidence = new AnalysisEvidenceDto("ConfirmedSalesDemand", line.SourceReference, line.NeedDate, string.Empty, 0,
                    "المتبقي المؤكد في الطلب أقل من إجمالي الحجز النشط المرتبط به.", SourceItemId: line.SourceLineId,
                    SourceType: "sales.order-line", AnalysisPeriod: "as-of", Quantity: line.RemainingBaseQuantity,
                    UnitCode: line.BaseUnitCode,
                    ExplanationEn: "The confirmed remaining order quantity is lower than its linked active reservations.");
                output.Add(new("reservation.review", "مراجعة حجز يتجاوز الطلب المتبقي",
                    "إجمالي الحجز النشط المرتبط يتجاوز الكمية المتبقية في الطلب المؤكد. راجع المستند والحجز قبل أي تعديل؛ لا يغيّر التحليل الكميات.",
                    "المبيعات والمخزون", "مراجعة الطلب والحجوزات المرتبطة", "High", product, affected, line.BaseUnitCode,
                    null, null, reservationEvidence, [demandEvidence],
                    "The active reservation linked to this confirmed order exceeds its remaining quantity. Review the source order and reservation before taking action; analysis does not change stock.",
                    CategoryId: identities.GetValueOrDefault(line.ProductVariantId)?.CategoryId,
                    CategoryLabel: identities.GetValueOrDefault(line.ProductVariantId)?.CategoryName,
                    ProductVariantId: line.ProductVariantId,
                    WarehouseId: linked[0].WarehouseId));
            }
        }
        return output;
    }

    private static List<Candidate> BuildRecommendations(IReadOnlyList<InventoryIntelligencePositionFact> facts,
        IReadOnlyList<InventoryIntelligenceReservationFact> reservations, IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities,
        DateOnly asOf, int horizon, bool entityWide, bool includeFinancialValues, List<string> warnings)
    {
        var output = new List<Candidate>();
        var byProduct = facts.GroupBy(x => x.ProductVariantId).ToDictionary(x => x.Key, x => x.ToArray());
        var firstAvailableBalance = facts.Where(x => x.StockStatus == "Available").GroupBy(x => x.ProductVariantId)
            .ToDictionary(x => x.Key, x => x.MinBy(f => f.BalanceId)!.BalanceId);
        foreach (var fact in facts)
        {
            var productFacts = byProduct[fact.ProductVariantId];
            var name = identities.GetValueOrDefault(fact.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
            if (fact.OnHandQuantity > 0 && fact.LotId is not null && fact.ExpiresOn is { } expires && expires >= asOf && expires <= asOf.AddDays(horizon))
                Add("expiry.review", "مراجعة تشغيلة تقترب من الانتهاء", $"يوجد رصيد موجب لتشغيلة تنتهي في {expires:yyyy-MM-dd}. راجع مسار الجودة والتصرف المعتمد.", "الجودة والمخزون", "فتح بيانات التتبع", "Medium", fact.OnHandQuantity,
                    explanationEn: $"Positive stock remains in a lot expiring on {expires:yyyy-MM-dd}. Review the approved quality disposition workflow.");
            if (fact.OnHandQuantity > 0 && fact.LotId is not null && fact.ExpiresOn is { } expired && expired < asOf)
                Add("expiry.review", "مراجعة تشغيلة منتهية الصلاحية", $"يوجد رصيد موجب لتشغيلة انتهت صلاحيتها في {expired:yyyy-MM-dd}. لا تصرف الكمية؛ راجع مسار الجودة والتصرف المعتمد.", "الجودة والمخزون", "مراجعة بيانات التتبع والجودة", "High", fact.OnHandQuantity,
                    explanationEn: $"Positive stock remains in a lot that expired on {expired:yyyy-MM-dd}. Do not issue it; use the approved quality disposition workflow.");
            if (fact.OnHandQuantity > 0 && fact.StockStatus is "QualityHold" or "Quarantine" or "Damaged" or "ReturnsInspection" or "Blocked" or "ScrapPending")
                Add("restricted.stock.review", "مراجعة مخزون غير متاح للصرف", "الكمية موجودة فعليًا لكنها مقيدة بحالة مخزنية ولا تدخل ضمن المتاح للتنفيذ.", "الجودة والمخزون", "مراجعة حالة المخزون", "Medium", fact.OnHandQuantity,
                    explanationEn: "The quantity is physically present but restricted by its stock status, so it is excluded from eligible availability.");
            if (fact.OnHandQuantity > 0 && fact.StockStatus == "InTransit")
                Add("transfer.custody.review", "متابعة كمية قيد النقل", "توجد كمية ما زالت ضمن عهدة النقل. راجع الاستلام أو حالة التحويل.", "المخازن", "فتح التحويلات", "Medium", fact.OnHandQuantity,
                    explanationEn: "Quantity remains in transfer custody. Review the receipt or current transfer status; no expected arrival date is available here.");
            if (entityWide && includeFinancialValues && fact.IsValuated && fact.StockStatus == "Available" && firstAvailableBalance.GetValueOrDefault(fact.ProductVariantId) == fact.BalanceId)
            {
                var availableProductFacts = productFacts.Where(x => x.StockStatus == "Available").ToArray();
                var productValue = productFacts.Where(x => x.IsValuated && x.CarryingValue is not null).Select(x => (x.CarryingValue, x.CurrencyCode)).FirstOrDefault();
                if (availableProductFacts.Sum(x => x.PeriodIssueMovementCount) == 0 && availableProductFacts.Sum(x => x.OnHandQuantity) > 0 && productValue.CarryingValue is > 0)
                    Add("nonmoving.capital.review", "مراجعة مخزون بلا صرف في الفترة", "لم تُسجل حركات صرف مؤهلة لهذا الصنف في الفترة المحددة؛ القيمة المعروضة هي قيمة دفترية مرصودة.", "المخزون والمالية", "مراجعة سجل الحركات", "Low", availableProductFacts.Sum(x => x.OnHandQuantity), productValue.CarryingValue, productValue.CurrencyCode,
                        availableProductFacts.Where(x => x.BalanceId != fact.BalanceId).Select(x => ToEvidence(x, name)).ToArray(),
                        "No eligible issues were recorded for this product during the selected period. The displayed amount is observed carrying value, not a loss estimate.");
            }
            void Add(string rule, string title, string explanation, string owner, string action, string priority, decimal quantity, decimal? amount = null,
                string? currency = null, IReadOnlyList<AnalysisEvidenceDto>? relatedEvidence = null, string? explanationEn = null)
            {
                var evidence = ToEvidence(fact, name);
                output.Add(new(rule, title, explanation, owner, action, priority, name, quantity, fact.BaseUnitCode,
                    amount, currency, evidence, relatedEvidence, explanationEn,
                    CategoryId: identities.GetValueOrDefault(fact.ProductVariantId)?.CategoryId,
                    CategoryLabel: identities.GetValueOrDefault(fact.ProductVariantId)?.CategoryName,
                    ProductVariantId: fact.ProductVariantId, WarehouseId: fact.WarehouseId, LotId: fact.LotId));
            }
        }
        var expiredReservations = reservations.Where(x => x.Status == "Active" && x.ExpiresAt <= DateTimeOffset.UtcNow).ToArray();
        foreach (var reservation in expiredReservations)
        {
            var fact = facts.FirstOrDefault(x => x.ProductVariantId == reservation.ProductVariantId && x.WarehouseId == reservation.WarehouseId);
            if (fact is null) continue;
            var evidence = new AnalysisEvidenceDto("InventoryReservation", "حجز مخزني تجاوز موعد انتهائه", null, string.Empty, 0,
                "الحجز ما زال نشطًا بعد الموعد المسجل. راجع الطلب المرتبط قبل اتخاذ أي إجراء.", SourceItemId: reservation.ReservationId,
                SourceType: "inventory.reservation", AnalysisPeriod: "as-of", Quantity: reservation.ReservedQuantity,
                UnitCode: fact.BaseUnitCode, WarehouseLabel: fact.WarehouseName,
                ExplanationEn: "This reservation is still active after its recorded expiry time. Review the linked request before acting.");
            output.Add(new("reservation.review", "مراجعة حجز تجاوز موعد انتهائه", "ما زال الحجز نشطًا رغم تجاوز موعد انتهائه المسجل؛ راجع مصدر الطلب قبل أي إجراء.", "المخزون", "مراجعة الحجوزات", "Medium", identities.GetValueOrDefault(fact.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة", reservation.ReservedQuantity, fact.BaseUnitCode, null, null, evidence,
                ExplanationEn: "This reservation is still active after its recorded expiry time. Review the linked request before taking action.",
                CategoryId: identities.GetValueOrDefault(fact.ProductVariantId)?.CategoryId,
                CategoryLabel: identities.GetValueOrDefault(fact.ProductVariantId)?.CategoryName,
                ProductVariantId: reservation.ProductVariantId, WarehouseId: reservation.WarehouseId));
        }
        return output;
    }

    private static IEnumerable<Candidate> BuildNegativeStockRecommendations(
        IReadOnlyList<InventoryIntelligenceNegativeStockFact> conditions,
        IReadOnlyDictionary<Guid, CatalogVariantIdentity> identities,
        IReadOnlyDictionary<Guid, string> baseUnits)
        => conditions.Select(condition =>
        {
            var name = identities.GetValueOrDefault(condition.ProductVariantId)?.DisplayName ?? "صنف يحتاج مراجعة";
            var unitCode = baseUnits.GetValueOrDefault(condition.ProductVariantId) ?? string.Empty;
            var evidence = new AnalysisEvidenceDto("NegativeStockCondition", $"{name} · {condition.WarehouseName}", null,
                string.Empty, 0, "حالة رصيد سالب نشطة مسجلة لدى المخزون؛ راجع الحركات المرتبطة لمعالجة الحالة وفق الإجراء المعتمد.",
                SourceItemId: condition.ConditionId, SourceType: "inventory.negative-stock-condition",
                SourceVersion: 1, AnalysisPeriod: "as-of", Quantity: condition.ShortfallBaseQuantity,
                UnitCode: unitCode, WarehouseLabel: condition.WarehouseName,
                ExplanationEn: "An active negative-stock condition is recorded by Inventory. Review its linked movements and use the governed correction workflow.");
            return new Candidate("negative-stock.review", "مراجعة حالة رصيد مخزون سالب نشطة",
                "سجل المخزون حالة رصيد سالب نشطة لهذا الصنف في المخزن المحدد. راجع الحركات المرتبطة قبل أي تصحيح.",
                "إدارة المخزون", "فتح سجل الحركات", "High", name, condition.ShortfallBaseQuantity, unitCode,
                null, null, evidence, ExplanationEn: "Inventory recorded an active negative-stock condition for this product and warehouse. Review the linked movements before correcting it.",
                CategoryId: identities.GetValueOrDefault(condition.ProductVariantId)?.CategoryId,
                CategoryLabel: identities.GetValueOrDefault(condition.ProductVariantId)?.CategoryName,
                ProductVariantId: condition.ProductVariantId, WarehouseId: condition.WarehouseId, LotId: condition.LotId);
        });

    private static AnalysisEvidenceDto ToEvidence(InventoryIntelligencePositionFact fact, string? productName)
        => new("InventoryPosition", $"{productName ?? "مخزون"} · {fact.WarehouseName}", fact.ExpiresOn, fact.CurrencyCode ?? string.Empty,
            0, $"حالة المخزون: {fact.StockStatus}", SourceItemId: fact.BalanceId, SourceType: "inventory.stock-balance",
            SourceVersion: fact.SourceVersion, AnalysisPeriod: "as-of", Quantity: fact.OnHandQuantity, UnitCode: fact.BaseUnitCode, WarehouseLabel: fact.WarehouseName,
            ExplanationEn: "Inventory position and stock status recorded in the selected scope.");

    private static IEnumerable<InventoryMetricDto> BuildAdjustmentPatternMetrics(
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact> patterns,
        Dictionary<Guid, CatalogVariantIdentity> identities)
    {
        foreach (var pattern in patterns.Where(x => identities.ContainsKey(x.ProductVariantId)))
        {
            var identity = identities[pattern.ProductVariantId];
            yield return new("adjustment-operation-count", pattern.ConfirmedOperationCount, "operation", Count: pattern.ConfirmedOperationCount,
                SubjectLabel: identity.DisplayName, CategoryId: identity.CategoryId, CategoryLabel: identity.CategoryName);
            if (!string.IsNullOrWhiteSpace(pattern.BaseUnitCode))
                yield return new("adjusted-quantity-by-product", pattern.AbsoluteQuantity, pattern.BaseUnitCode, Count: pattern.ConfirmedOperationCount,
                    SubjectLabel: identity.DisplayName, CategoryId: identity.CategoryId, CategoryLabel: identity.CategoryName);
        }
    }

    private static List<Candidate> BuildAdjustmentPatternRecommendations(
        IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact> patterns,
        Dictionary<Guid, CatalogVariantIdentity> identities)
    {
        var output = new List<Candidate>();
        foreach (var pattern in patterns.Where(x => x.ConfirmedOperationCount >= 2 && x.SupportingOperationIds.Count >= 2 && identities.ContainsKey(x.ProductVariantId)))
        {
            var identity = identities[pattern.ProductVariantId];
            var evidence = pattern.SupportingOperationIds.Take(2).Select((operationId, index) => new AnalysisEvidenceDto(
                "InventoryAdjustmentOperation", $"تسوية مخزنية · {pattern.WarehouseName}", null, string.Empty, 0,
                "حركة تسوية مخزنية مؤكدة ضمن الفترة المختارة؛ راجع المستندات والسياق التشغيلي.",
                SourceItemId: operationId, SourceType: "inventory.adjustment-operation", AnalysisPeriod: "activity-period",
                ExplanationEn: "A confirmed stock adjustment operation was recorded during the selected activity period; review the source document and operating context."))
                .ToArray();
            output.Add(new("adjustment.pattern.review", "مراجعة تسويات مخزنية متكررة",
                $"سُجلت {pattern.ConfirmedOperationCount} تسويات مخزنية مؤكدة للصنف في {pattern.WarehouseName} بين {pattern.FirstOperationDate:yyyy-MM-dd} و{pattern.LastOperationDate:yyyy-MM-dd}. راجع أسبابها ومستنداتها؛ لا يشير ذلك وحده إلى مخالفة.",
                "إدارة المخزون", "مراجعة سجل التسويات", "Low", identity.DisplayName, pattern.AbsoluteQuantity, pattern.BaseUnitCode,
                null, null, evidence[0], [evidence[1]],
                $"{pattern.ConfirmedOperationCount} confirmed stock adjustments were recorded for this product at {pattern.WarehouseName} between {pattern.FirstOperationDate:yyyy-MM-dd} and {pattern.LastOperationDate:yyyy-MM-dd}. Review the source documents and operating context; this alone does not indicate misconduct.",
                identity.CategoryId, identity.CategoryName, ProductVariantId: pattern.ProductVariantId, WarehouseId: pattern.WarehouseId));
        }
        return output;
    }

    // A transient owner outage must discard that owner's entire partial population.
    // Contract, authorization, cancellation and population-limit failures still fail the run.
    private static bool IsOwnerSourceUnavailable(Exception exception)
        => exception is TimeoutException or IOException or System.Data.Common.DbException { IsTransient: true };

    private static string? EvidenceReference(AnalysisEvidenceDto evidence)
    {
        var identity = CollectionsAnalysisEvidenceIdentity.For(evidence.SourceType, evidence.SourceItemId);
        return identity is null ? null : $"{identity}|{(evidence.AnalysisPeriod ?? "as-of").ToLowerInvariant()}";
    }

    private static int PriorityRank(string? priority) => priority switch
    {
        "Critical" => 4,
        "High" => 3,
        "Medium" => 2,
        "Low" => 1,
        _ => 0
    };

    private static AnalysisRecommendationDto ToRecommendation(Candidate candidate, Guid runId, DateOnly from, DateOnly to)
    {
        var evidence = new[] { candidate.Evidence }.Concat(candidate.RelatedEvidence ?? []).ToArray();
        var references = evidence.Select(EvidenceReference).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToArray();
        return new(StableId($"{runId:D}|{candidate.RuleCode}|{string.Join("|", references.Order(StringComparer.Ordinal))}"), candidate.RuleCode, "Pending", candidate.Priority,
            null, $"{candidate.Title}. {candidate.Explanation}", 1, SourceReference: candidate.Evidence.SourceReference, Currency: candidate.Currency,
            Amount: candidate.Amount, RuleVersion: 1, Confidence: "Observed", DataQuality: "PartialWithWarnings", EvidenceReferences: references,
            ExplanationEn: candidate.ExplanationEn, PolicyVersion: "inventory-review-policy-v2", SubjectLabel: candidate.SubjectLabel,
            OwnerFunction: candidate.OwnerFunction, SuggestedAction: candidate.Action, Quantity: candidate.Quantity, UnitCode: candidate.UnitCode,
            CategoryId: candidate.CategoryId, CategoryLabel: candidate.CategoryLabel, ProductVariantId: candidate.ProductVariantId,
            WarehouseId: candidate.WarehouseId, LotId: candidate.LotId, SourceType: candidate.Evidence.SourceType,
            SourceItemId: candidate.Evidence.SourceItemId);
    }

    private static Guid StableId(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return new Guid(bytes.AsSpan(0, 16), bigEndian: true);
    }

    private sealed record Candidate(string RuleCode, string Title, string Explanation, string OwnerFunction, string Action,
        string Priority, string SubjectLabel, decimal Quantity, string UnitCode, decimal? Amount, string? Currency, AnalysisEvidenceDto Evidence,
        IReadOnlyList<AnalysisEvidenceDto>? RelatedEvidence = null, string? ExplanationEn = null, Guid? CategoryId = null, string? CategoryLabel = null,
        Guid? ProductVariantId = null, Guid? WarehouseId = null, Guid? LotId = null);
    private sealed record EvaluatedDemand(InventoryIntelligenceDemandFact Source, decimal ReservedQuantity, decimal UncoveredQuantity, decimal CoveredByFree,
        bool ConflictingReservation, bool Unallocatable);
    private sealed record NormalizedPurchaseSupply(Guid ProductVariantId, Guid SourceLineId, decimal Quantity, string UnitCode, bool Converted);
}
