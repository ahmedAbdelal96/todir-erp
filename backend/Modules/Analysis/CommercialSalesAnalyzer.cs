using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

/// <summary>Combines owner facts without allowing invoice/POS lineage to create a second sale.</summary>
public sealed class CommercialSalesAnalyzer(IEnumerable<ICommercialSalesAnalysisReadCapability> sourceCapabilities, IConfiguration configuration, ILogger<CommercialSalesAnalyzer>? logger = null)
{
    public const string Code = "sales-intelligence";
    public const int DefinitionVersion = 3;
    private const int EvidenceLimit = 500;
    private const int DefaultDatasetSafetyLimit = 10_000;
    private const int MaximumConfigurableDatasetSafetyLimit = 1_000_000;
    private const string PolicyVersion = "sales-policy-v1";
    private static readonly string[] RequiredSourceRegistry = ["invoicing.finalized-receivable", "pos.completed-sales"];
    private static readonly string[] RecommendationRuleCodes = ["SALES_DECLINE", "CHANNEL_DECLINE", "CUSTOMER_DECLINE", "PRODUCT_DECLINE", "PRODUCT_GROWTH", "BRANCH_DECLINE", "CUSTOMER_CONCENTRATION", "RETURN_RATE_INCREASE", "DISCOUNT_CHANGE", "GROWTH_OPPORTUNITY"];

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        if (request.DateBasis != "DocumentDate")
            throw new AnalysisException("analysis.sales_date_basis_invalid", "The sales date basis is not supported.");
        if (request.PartyIds is { Count: > 0 })
            throw new AnalysisException("analysis.sales_party_filter_unsupported", "The sales source does not support a party filter without a scoped source contract.");

        var capabilities = sourceCapabilities.ToArray();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var explicitPeriod = request.FromDate.HasValue || request.ToDate.HasValue || request.AsOfDate.HasValue;
        var cutoff = request.ToDate ?? request.AsOfDate ?? (explicitPeriod ? today : new DateOnly(today.Year, today.Month, 1).AddDays(-1));
        var from = request.FromDate ?? new DateOnly(cutoff.Year, cutoff.Month, 1);
        if (from > cutoff) throw new AnalysisException("analysis.sales_period_invalid", "The sales period is invalid.");

        var currentLength = cutoff.DayNumber - from.DayNumber + 1;
        var previousTo = from.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(currentLength - 1));
        var pageSize = Math.Clamp(request.PageSize ?? 500, 1, 500);
        var datasetSafetyLimit = Math.Clamp(configuration.GetValue("TODIR_SALES_ANALYSIS_MAX_FACTS", DefaultDatasetSafetyLimit), 1, MaximumConfigurableDatasetSafetyLimit);
        var factBudget = new FactBudget(datasetSafetyLimit);
        var current = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, from, cutoff, pageSize, request.DateBasis, "Current", capabilities, factBudget, ct);
        var previous = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, previousFrom, previousTo, pageSize, request.DateBasis, "Previous", capabilities, factBudget, ct);
        if (logger is not null) AnalysisPerformanceLog.Phase(logger, "extraction-completed", claim.RunId, DateTimeOffset.UtcNow);
        var warnings = current.Warnings.Concat(previous.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var observedSources = current.Coverage.Concat(previous.Coverage).Select(x => x.Source).Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var missingSources = RequiredSourceRegistry.Where(x => !observedSources.Contains(x)).ToArray();
        if (missingSources.Length > 0) warnings.Add($"analysis.sales_required_source_missing:{string.Join(',', missingSources)}");
        var completeness = DetermineCompleteness(current, previous, warnings);
        var currentFacts = Deduplicate(current.Facts);
        var previousFacts = Deduplicate(previous.Facts);
        var quality = completeness == "Complete" ? "Complete" : "PartialWithWarnings";
        var currencySummaries = BuildCurrencySummaries(currentFacts, previousFacts, quality);
        var channels = BuildChannels(currentFacts, previousFacts, quality);
        var dimensions = BuildDimensions(currentFacts, previousFacts, quality);
        var performance = BuildPerformance(currencySummaries);
        var diagnostics = BuildDiagnostics(currentFacts, previousFacts, quality);
        if (logger is not null) AnalysisPerformanceLog.Phase(logger, "aggregation-completed", claim.RunId, DateTimeOffset.UtcNow);
        var suppressed = new List<string> { "sales.payment_mix_revenue", "sales.causation", "sales.unapproved_operational_policy" };

        if (currentFacts.Concat(previousFacts).Any(f => f.Channel == "UnknownLegacyOrigin")) warnings.Add("analysis.sales_unknown_legacy_origin_included");
        if (currentFacts.Concat(previousFacts).Any(f => f.SourceType == "invoice" && f.RelatedSourceReference is null)) warnings.Add("analysis.sales_correction_lineage_not_ready");
        if (currencySummaries.Any(x => x.PreviousNetSales <= 0m && previousFacts.Any(f => f.CurrencyCode == x.Currency))) warnings.Add("analysis.sales_comparison_baseline_non_positive");

        var policy = ReadPolicy();
        var candidates = policy.Enabled && policy.Valid && completeness == "Complete"
            ? BuildRecommendationCandidates(currentFacts, previousFacts, currencySummaries, channels, dimensions, policy)
            : [];
        if (policy.Enabled && completeness != "Complete") warnings.Add("analysis.sales_recommendations_suppressed_incomplete_sources");
        else if (policy.Enabled && !policy.Valid) warnings.Add("analysis.sales_recommendations_suppressed_policy_missing");
        else if (!policy.Enabled) warnings.Add("analysis.sales_recommendations_suppressed_policy_disabled");

        var admittedCandidates = AdmitCandidates(candidates, currentFrom: from, currentTo: cutoff);
        if (logger is not null) AnalysisPerformanceLog.Phase(logger, "selection-completed", claim.RunId, DateTimeOffset.UtcNow);
        var mandatory = admittedCandidates.SelectMany(x => x.Facts).Select(x => EvidenceIdentity(x, PeriodFor(x, from, cutoff))).ToHashSet(StringComparer.Ordinal);
        var evidence = BuildEvidence(currentFacts.Concat(previousFacts).ToArray(), mandatory, from, cutoff, out var evidenceIndex);
        if (logger is not null) AnalysisPerformanceLog.Phase(logger, "evidence-completed", claim.RunId, DateTimeOffset.UtcNow);
        var recommendations = policy.Enabled && policy.Valid && completeness == "Complete"
            ? BuildRecommendations(admittedCandidates, evidenceIndex, policy, claim.RunId, from, cutoff)
            : [];
        if (policy.Enabled && policy.Valid && completeness == "Complete" && recommendations.Count == 0) warnings.Add("analysis.sales_recommendations_no_material_observations");

        var details = new SalesAnalysisDetailsDto(
            channels,
            current.Coverage.Concat(previous.Coverage).ToArray(),
            suppressed,
            currencySummaries,
            dimensions,
            completeness,
            request.DateBasis,
            from,
            cutoff.AddDays(1),
            previousFrom,
            from,
            diagnostics,
            performance,
            policy.Version,
            policy.Fingerprint);
        var metadata = current.Metadata.Concat(previous.Metadata).ToArray();
        var legacySourceState = string.Join(";", metadata.Select(x => $"{x.SourceId}:session:{x.SessionId}").OrderBy(x => x, StringComparer.Ordinal));
        var metrics = BuildMetrics(currentFacts, previousFacts);
        var result = new AnalysisResultDto(claim.RunId, Code, DefinitionVersion, cutoff, metrics, [], warnings.Distinct(StringComparer.Ordinal).ToArray(), legacySourceState, DateTimeOffset.UtcNow, details, metadata);
        return new(result, evidence, recommendations);
    }

    private static async Task<ReadResult> ReadFactsAsync(TenantId tenantId, Guid entityId, Guid? branchId, DateOnly from, DateOnly to, int limit, string dateBasis, string period, IReadOnlyList<ICommercialSalesAnalysisReadCapability> capabilities, FactBudget factBudget, CancellationToken ct)
    {
        var facts = new List<CommercialSalesFact>();
        var warnings = new List<string>();
        var coverage = new List<SalesAnalysisCoverageDto>();
        var metadata = new List<AnalysisSourceMetadataDto>();
        foreach (var source in capabilities)
        {
            var sourceFacts = new List<CommercialSalesFact>();
            var sourceWarnings = new List<string>();
            await using var session = await source.BeginReadSessionAsync(tenantId, new(entityId, branchId, from, to, Math.Clamp(limit, 1, 500), null, dateBasis), ct);
            var sourceMetadata = ToDto(session.Metadata);
            metadata.Add(sourceMetadata);
            var populationStatus = sourceMetadata.PopulationBoundaryProven ? "Complete" : "PartialWithWarnings";
            var boundaryProven = sourceMetadata.PopulationBoundaryProven;
            var watermarkAvailable = sourceMetadata.WatermarkAvailable;
            var complete = false;
            string? cursor = null;
            do
            {
                var page = await session.ReadPageAsync(cursor, ct);
                if (page.PopulationStatus == "NotReady")
                {
                    populationStatus = "NotReady";
                    sourceWarnings.AddRange(page.Warnings);
                    complete = true;
                    break;
                }
                if (page.Items.Any(f => !f.SourceComplete)) { sourceWarnings.Add("analysis.sales_source_fact_incomplete"); populationStatus = "PartialWithWarnings"; }
                if (page.PopulationStatus != "Complete") populationStatus = "PartialWithWarnings";
                boundaryProven &= page.PopulationBoundaryProven;
                watermarkAvailable &= page.WatermarkAvailable;
                if (!page.Complete && page.NextCursor is null) throw new AnalysisException("analysis.sales_page_incomplete", "A commercial sales source returned an incomplete page without a continuation cursor.");
                if (page.Complete && page.NextCursor is not null) throw new AnalysisException("analysis.sales_page_cursor_invalid", "A commercial sales source returned a complete page with a continuation cursor.");
                factBudget.Add(page.Items.Count);
                sourceFacts.AddRange(page.Items); sourceWarnings.AddRange(page.Warnings); cursor = page.NextCursor; complete = page.Complete;
            } while (!complete);

            if (populationStatus != "NotReady" && !boundaryProven) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_boundary_unproven"); }
            if (populationStatus != "NotReady" && !watermarkAvailable) sourceWarnings.Add("analysis.sales_source_watermark_unavailable");
            if (sourceMetadata.PopulationDocumentCount.HasValue && sourceMetadata.PopulationDocumentCount.Value != sourceFacts.Select(x => x.SourceDocumentId).Distinct().LongCount()) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_document_reconciliation_failed"); }
            if (sourceMetadata.PopulationLineCount.HasValue && sourceMetadata.PopulationLineCount.Value != sourceFacts.Count) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_line_reconciliation_failed"); }
            if (sourceMetadata.PopulationNetAmounts is not null)
            {
                if (!sourceMetadata.PopulationNetAmounts.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(sourceFacts.Select(x => x.CurrencyCode).ToHashSet(StringComparer.Ordinal)))
                {
                    populationStatus = "PartialWithWarnings";
                    sourceWarnings.Add("analysis.sales_population_currency_reconciliation_failed");
                }
                foreach (var expected in sourceMetadata.PopulationNetAmounts)
                {
                    var actual = sourceFacts.Where(x => x.CurrencyCode == expected.Key).Sum(x => x.NetAmount);
                    if (actual != expected.Value) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_amount_reconciliation_failed"); break; }
                }
            }
            facts.AddRange(sourceFacts); warnings.AddRange(sourceWarnings);
            coverage.Add(new(sourceMetadata.SourceId, period, sourceFacts.Select(x => x.SourceDocumentId).Distinct().LongCount(), sourceFacts.Count, populationStatus, sourceWarnings.Distinct(StringComparer.Ordinal).ToArray(), boundaryProven, watermarkAvailable, sourceMetadata.PopulationDocumentCount, sourceMetadata.PopulationLineCount, sourceMetadata.PopulationNetAmounts, sourceMetadata.Exclusions));
        }
        return new(facts, warnings, coverage, metadata);
    }

    private sealed class FactBudget(int limit)
    {
        private long count;

        public void Add(int amount)
        {
            if (amount < 0 || count > limit - amount)
                throw new AnalysisException("analysis.sales_population_limit", "The commercial sales population exceeded the bounded analysis limit.");
            count += amount;
        }
    }

    private static string DetermineCompleteness(ReadResult current, ReadResult previous, IReadOnlyList<string> warnings)
    {
        var allCoverage = current.Coverage.Concat(previous.Coverage).ToArray();
        var statuses = allCoverage.Select(x => x.Status).ToArray();
        if (statuses.Any(x => x == "NotReady")) return "NotReady";
        var registered = allCoverage.Select(x => x.Source).Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        if (registered.Count == 0 || RequiredSourceRegistry.Any(source => !registered.Contains(source)))
            return "NotReady";
        if (statuses.Any(x => x != "Complete") || warnings.Any(x => x.Contains("reconciliation_failed", StringComparison.OrdinalIgnoreCase))) return "PartialWithWarnings";
        return "Complete";
    }

    private static CommercialSalesFact[] Deduplicate(IEnumerable<CommercialSalesFact> facts)
    {
        var result = new List<CommercialSalesFact>();
        foreach (var group in facts.GroupBy(f => $"{f.EconomicTransactionId:D}|{f.SourceLineId:D}|{f.CurrencyCode}", StringComparer.Ordinal))
        {
            var first = group.First();
            if (group.Any(f => f.NetAmount != first.NetAmount || f.CurrencyCode != first.CurrencyCode)) throw new AnalysisException("analysis.sales_duplicate_identity_conflict", "The source returned conflicting amounts for one commercial identity; publication is not safe.");
            result.Add(group.OrderBy(f => f.SourceType == "invoice" ? 1 : 0).ThenBy(f => f.SourceDocumentId).First());
        }
        return result.OrderBy(f => f.SaleDate).ThenBy(f => f.SourceType, StringComparer.Ordinal).ThenBy(f => f.SourceDocumentId).ThenBy(f => f.SourceLineSequence).ThenBy(f => f.SourceLineId).ToArray();
    }

    private static List<AnalysisMetricDto> BuildMetrics(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous)
    {
        var metrics = new List<AnalysisMetricDto>();
        foreach (var currency in current.Concat(previous).Select(f => f.CurrencyCode).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            var c = current.Where(f => f.CurrencyCode == currency).ToArray(); var p = previous.Where(f => f.CurrencyCode == currency).ToArray();
            metrics.Add(new("sales_net_total", "صافي المبيعات التجارية", currency, c.Sum(f => f.NetAmount), c.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_previous_net_total", "صافي المبيعات التجارية للفترة السابقة", currency, p.Sum(f => f.NetAmount), p.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_gross_total", "إجمالي المبيعات قبل الخصومات والضريبة حسب المصدر", currency, c.Sum(f => f.GrossAmount), c.Length));
            metrics.Add(new("sales_returns", "مرتجعات وتصحيحات المبيعات", currency, -c.Where(f => f.IsReturn).Sum(f => f.NetAmount), c.Where(f => f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_discount_total", "خصومات المبيعات", currency, c.Sum(f => f.DiscountAmount), c.Length));
        }
        return metrics;
    }

    private static SalesAnalysisCurrencySummaryDto[] BuildCurrencySummaries(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous, string quality)
        => current.Concat(previous).Select(f => f.CurrencyCode).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).Select(currency =>
        {
            var c = current.Where(f => f.CurrencyCode == currency).ToArray(); var p = previous.Where(f => f.CurrencyCode == currency).ToArray();
            var currentNet = c.Sum(f => f.NetAmount); var previousNet = p.Sum(f => f.NetAmount); var change = currentNet - previousNet;
            var currentSaleDocs = c.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount(); var previousSaleDocs = p.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount();
            var currentReturn = -c.Where(f => f.IsReturn).Sum(f => f.NetAmount); var previousReturn = -p.Where(f => f.IsReturn).Sum(f => f.NetAmount);
            var currentPositive = c.Where(f => !f.IsReturn).Sum(f => Math.Max(f.NetAmount, 0)); var previousPositive = p.Where(f => !f.IsReturn).Sum(f => Math.Max(f.NetAmount, 0));
            return new SalesAnalysisCurrencySummaryDto(currency, currentNet, previousNet, currentReturn, change, previousNet > 0m ? change / previousNet * 100m : null,
                c.Sum(f => f.GrossAmount), p.Sum(f => f.GrossAmount), currentSaleDocs, previousSaleDocs, c.Sum(f => f.DiscountAmount), p.Sum(f => f.DiscountAmount), currentPositive > 0m ? currentReturn / currentPositive * 100m : null, previousPositive > 0m ? previousReturn / previousPositive * 100m : null, previousReturn, quality);
        }).ToArray();

    private static SalesAnalysisChannelDto[] BuildChannels(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous, string quality)
        => current.Concat(previous).Select(f => (f.Channel, f.CurrencyCode)).Distinct().OrderBy(x => x.Channel, StringComparer.Ordinal).ThenBy(x => x.CurrencyCode, StringComparer.Ordinal).Select(key =>
        {
            var c = current.Where(f => f.Channel == key.Channel && f.CurrencyCode == key.CurrencyCode).ToArray(); var p = previous.Where(f => f.Channel == key.Channel && f.CurrencyCode == key.CurrencyCode).ToArray();
            var currentNet = c.Sum(f => f.NetAmount); var previousNet = p.Sum(f => f.NetAmount); var change = currentNet - previousNet;
            return new SalesAnalysisChannelDto(key.Channel, key.CurrencyCode, currentNet, c.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount(), -c.Where(f => f.IsReturn).Sum(f => f.NetAmount), c.Sum(f => f.DiscountAmount), previousNet, change, previousNet > 0m ? change / previousNet * 100m : null, quality);
        }).ToArray();

    private static SalesAnalysisDimensionDto[] BuildDimensions(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous, string quality)
    {
        var aggregates = new Dictionary<(string Dimension, string Identity, string Currency), DimensionAccumulator>();
        foreach (var fact in current) Add(fact, true);
        foreach (var fact in previous) Add(fact, false);
        var totals = aggregates.GroupBy(x => (x.Key.Dimension, x.Key.Currency)).ToDictionary(x => x.Key, x => (Current: x.Sum(y => y.Value.CurrentAmount), Previous: x.Sum(y => y.Value.PreviousAmount)));
        return aggregates.OrderBy(x => x.Key.Dimension, StringComparer.Ordinal).ThenBy(x => x.Key.Currency, StringComparer.Ordinal).ThenBy(x => x.Key.Identity, StringComparer.Ordinal).Select(x =>
        {
            var total = totals[(x.Key.Dimension, x.Key.Currency)]; var dataQuality = x.Value.Unattributed ? "Unattributed" : x.Value.Incomplete || quality != "Complete" ? "PartialWithWarnings" : "Complete";
            return new SalesAnalysisDimensionDto(x.Key.Dimension, x.Key.Identity, x.Key.Currency, x.Value.CurrentAmount, x.Value.PreviousAmount, x.Value.CurrentAmount - x.Value.PreviousAmount, x.Value.CurrentDocuments.Count, x.Value.PreviousDocuments.Count, dataQuality,
                total.Current == 0m ? null : x.Value.CurrentAmount / total.Current * 100m, total.Previous == 0m ? null : x.Value.PreviousAmount / total.Previous * 100m);
        }).ToArray();

        void Add(CommercialSalesFact fact, bool isCurrent)
        {
            AddOne("channel", fact.Channel, fact); AddOne("customer", fact.PartyId is null ? "unattributed-customer" : $"party:{fact.PartyId:D}", fact); AddOne("product", fact.ProductVariantId is null ? "unattributed-product" : $"product:{fact.ProductVariantId:D}", fact); AddOne("branch", fact.BranchId is null ? "branchless" : $"branch:{fact.BranchId:D}", fact);
            void AddOne(string dimension, string identity, CommercialSalesFact value)
            {
                var key = (dimension, identity, value.CurrencyCode);
                if (!aggregates.TryGetValue(key, out var aggregate)) { aggregate = new DimensionAccumulator(identity.StartsWith("unattributed-", StringComparison.Ordinal)); aggregates[key] = aggregate; }
                aggregate.Add(value, isCurrent);
            }
        }
    }

    private static SalesAnalysisPerformanceMetricDto[] BuildPerformance(IReadOnlyList<SalesAnalysisCurrencySummaryDto> summaries)
    {
        var result = new List<SalesAnalysisPerformanceMetricDto>();
        foreach (var x in summaries)
        {
            Add("gross_sales", x.CurrentGrossSales, x.PreviousGrossSales); Add("net_sales", x.CurrentNetSales, x.PreviousNetSales); Add("sales_document_count", x.CurrentDocumentCount, x.PreviousDocumentCount);
            Add("average_transaction_value", x.CurrentDocumentCount == 0 ? null : x.CurrentNetSales / x.CurrentDocumentCount, x.PreviousDocumentCount == 0 ? null : x.PreviousNetSales / x.PreviousDocumentCount);
            Add("discounts", x.CurrentDiscounts, x.PreviousDiscounts); Add("returns", x.Returns, x.PreviousReturns); Add("return_rate", x.CurrentReturnRate, x.PreviousReturnRate);
            void Add(string code, decimal? current, decimal? previous) => result.Add(new(code, x.Currency, current, previous, current.HasValue && previous.HasValue ? current - previous : null, current.HasValue && previous.HasValue && previous != 0m ? (current - previous) / previous * 100m : null, x.CurrentDocumentCount, x.PreviousDocumentCount, x.DataQuality));
        }
        return result.ToArray();
    }

    private static SalesAnalysisDiagnosticDto[] BuildDiagnostics(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous, string quality)
    {
        var result = new List<SalesAnalysisDiagnosticDto>();
        foreach (var currency in current.Concat(previous).Select(x => x.CurrencyCode).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            var groups = current.Where(x => x.CurrencyCode == currency && !x.IsReturn && x.PartyId.HasValue).GroupBy(x => x.PartyId!.Value).Select(x => x.Sum(f => Math.Max(f.NetAmount, 0))).OrderByDescending(x => x).ToArray();
            var total = groups.Sum(); var hhi = total <= 0m ? 0m : groups.Sum(x => x / total * 100m * (x / total * 100m)); var topFive = total <= 0m ? 0m : groups.Take(5).Sum() / total * 100m;
            result.Add(new("customer_hhi", currency, hhi, quality, quality == "Complete" ? null : "analysis.sales_source_incomplete"));
            result.Add(new("customer_top_five_share", currency, topFive, quality, quality == "Complete" ? null : "analysis.sales_source_incomplete"));
        }
        return result.ToArray();
    }

    private static List<RecommendationCandidate> BuildRecommendationCandidates(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous, IReadOnlyList<SalesAnalysisCurrencySummaryDto> summaries, IReadOnlyList<SalesAnalysisChannelDto> channels, IReadOnlyList<SalesAnalysisDimensionDto> dimensions, RecommendationPolicy policy)
    {
        var result = new List<RecommendationCandidate>();
        foreach (var summary in summaries)
        {
            var rulePolicy = policy.For("SALES_DECLINE", summary.Currency);
            if (!rulePolicy.Valid || summary.PreviousDocumentCount < rulePolicy.MinimumPopulation || !rulePolicy.RelativeChangeMet(summary.ChangeAmount, summary.PreviousNetSales, decrease: true)) continue;
            Add("SALES_DECLINE", $"sales|{summary.Currency}", summary.Currency, summary.ChangeAmount, "High",
                $"انخفض صافي المبيعات بنسبة {Math.Abs(summary.ChangePercent!.Value):0.##}% بعملة {summary.Currency}؛ راجع حركة الفترة المقارنة.",
                $"Net sales declined by {Math.Abs(summary.ChangePercent!.Value):0.##}% in {summary.Currency}; review the comparable-period movement.",
                current.Concat(previous).Where(x => x.CurrencyCode == summary.Currency));
        }
        foreach (var channel in channels)
        {
            var rulePolicy = policy.For("CHANNEL_DECLINE", channel.Currency);
            if (!rulePolicy.Valid || channel.PreviousNetSales <= 0m || !rulePolicy.RelativeChangeMet(channel.ChangeAmount, channel.PreviousNetSales, decrease: true)) continue;
            Add("CHANNEL_DECLINE", $"channel|{channel.Channel}|{channel.Currency}", channel.Currency, channel.ChangeAmount, "Medium",
                $"انخفضت قناة {channel.Channel} بنسبة {Math.Abs(channel.ChangePercent!.Value):0.##}% بعملة {channel.Currency}؛ راجع معاملاتها المؤهلة.",
                $"The {channel.Channel} channel declined by {Math.Abs(channel.ChangePercent!.Value):0.##}% in {channel.Currency}; review its eligible transactions.",
                current.Concat(previous).Where(x => x.Channel == channel.Channel && x.CurrencyCode == channel.Currency));
        }
        foreach (var currency in current.Select(x => x.CurrencyCode).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            var policyRule = policy.For("CUSTOMER_CONCENTRATION", currency);
            var eligible = current.Where(x => x.CurrencyCode == currency && !x.IsReturn && x.PartyId.HasValue && x.NetAmount > 0m).ToArray();
            var unknownIdentity = current.Any(x => x.CurrencyCode == currency && !x.IsReturn && !x.PartyId.HasValue && x.NetAmount > 0m);
            var groups = eligible.GroupBy(x => x.PartyId!.Value).Select(x => new { PartyId = x.Key, Amount = x.Sum(f => f.NetAmount) }).Where(x => x.Amount > 0m).OrderByDescending(x => x.Amount).ThenBy(x => x.PartyId).ToArray();
            var total = groups.Sum(x => x.Amount);
            var topFiveAmount = groups.Take(5).Sum(x => x.Amount);
            var topFiveShare = total <= 0m ? 0m : topFiveAmount / total * 100m;
            var facts = eligible.Where(x => string.IsNullOrWhiteSpace(x.PartyDisplayName) == false).ToArray();
            if (policyRule.Valid && policyRule.ConcentrationPercent is { } threshold && groups.Length >= policyRule.MinimumPopulation && total > 0m && !unknownIdentity && facts.Length == eligible.Length && topFiveShare >= threshold)
                Add("CUSTOMER_CONCENTRATION", $"customer-concentration|{currency}", currency, topFiveAmount, "Medium",
                    $"يمثل أكبر خمسة عملاء مؤهلين {topFiveShare:0.##}% من المبيعات الموجبة بعملة {currency}؛ راجع التركز وتنويع العملاء.",
                    $"The top five eligible customers represent {topFiveShare:0.##}% of positive {currency} sales; review concentration and diversification.",
                    facts);
        }
        foreach (var dimension in dimensions.Where(x => x.Identity is not "unattributed-customer" and not "unattributed-product" && x.Dimension is "customer" or "product" or "branch" && x.PreviousAmount > 0m && x.CurrentAmount < x.PreviousAmount))
        {
            var rule = dimension.Dimension switch { "customer" => "CUSTOMER_DECLINE", "product" => "PRODUCT_DECLINE", _ => "BRANCH_DECLINE" };
            var rulePolicy = policy.For(rule, dimension.Currency);
            if (!rulePolicy.Valid || !rulePolicy.RelativeChangeMet(dimension.ChangeAmount, dimension.PreviousAmount, decrease: true) || dimension.CurrentCount + dimension.PreviousCount < rulePolicy.MinimumPopulation) continue;
            if (rulePolicy.ConcentrationPercent is { } minimumShare && (dimension.PreviousShare ?? 0m) < minimumShare) continue;
            var dimensionFacts = current.Concat(previous).Where(x => x.CurrencyCode == dimension.Currency && DimensionIdentity(x, dimension.Dimension) == dimension.Identity).ToArray();
            // A customer recommendation is identity-dependent. Financial dimensions remain
            // visible, but the action is suppressed when the immutable source snapshot
            // cannot provide a safe historical display label.
            if (dimension.Dimension == "customer" && dimensionFacts.Any(x => string.IsNullOrWhiteSpace(x.PartyDisplayName))) continue;
            var declinePercent = Math.Abs(dimension.ChangeAmount / dimension.PreviousAmount * 100m);
            var arabicDimension = dimension.Dimension switch { "customer" => "العميل", "product" => "المنتج", _ => "الفرع" };
            var identityLabel = dimension.Dimension switch
            {
                "customer" => dimensionFacts.Select(x => x.PartyDisplayName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "العميل",
                "product" => "المنتج",
                _ => "الفرع"
            };
            var englishIdentityLabel = dimension.Dimension switch
            {
                "customer" => dimensionFacts.Select(x => x.PartyDisplayName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "the customer",
                "product" => "the product",
                _ => "the branch"
            };
            Add(rule, $"{dimension.Dimension}|{dimension.Identity}|{dimension.Currency}", dimension.Currency, dimension.ChangeAmount, "Medium",
                $"انخفض {arabicDimension} {identityLabel} بنسبة {declinePercent:0.##}% بعملة {dimension.Currency}؛ راجع المعاملات المرتبطة.",
                $"{englishIdentityLabel} declined by {declinePercent:0.##}% in {dimension.Currency}; review the underlying transactions.",
                dimensionFacts, dimension.Dimension == "customer" ? dimensionFacts.Select(x => x.PartyDisplayName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) : null);
        }
        foreach (var dimension in dimensions.Where(x => x.Dimension == "product" && x.Identity != "unattributed-product" && x.PreviousAmount > 0m && x.CurrentAmount > x.PreviousAmount))
        {
            var rulePolicy = policy.For("PRODUCT_GROWTH", dimension.Currency);
            if (!rulePolicy.Valid || !rulePolicy.RelativeChangeMet(dimension.ChangeAmount, dimension.PreviousAmount, decrease: false) || dimension.CurrentCount + dimension.PreviousCount < rulePolicy.MinimumPopulation) continue;
            if (rulePolicy.ConcentrationPercent is { } minimumShare && (dimension.CurrentShare ?? 0m) < minimumShare) continue;
            var dimensionFacts = current.Concat(previous).Where(x => x.CurrencyCode == dimension.Currency && DimensionIdentity(x, "product") == dimension.Identity).ToArray();
            var growthPercent = dimension.ChangeAmount / dimension.PreviousAmount * 100m;
            Add("PRODUCT_GROWTH", $"product|{dimension.Identity}|{dimension.Currency}", dimension.Currency, dimension.ChangeAmount, "Low",
                $"نما المنتج بنسبة {growthPercent:0.##}% بعملة {dimension.Currency}؛ راجع المعاملات المساهمة وفرصة التكرار.",
                $"The product grew by {growthPercent:0.##}% in {dimension.Currency}; review the contributing transactions and repeatable opportunity.",
                dimensionFacts);
        }
        foreach (var summary in summaries)
        {
            var returnPolicy = policy.For("RETURN_RATE_INCREASE", summary.Currency);
            if (returnPolicy.Valid && summary.PreviousReturnRate.HasValue && summary.CurrentReturnRate > summary.PreviousReturnRate && summary.CurrentDocumentCount >= returnPolicy.MinimumPopulation)
                Add("RETURN_RATE_INCREASE", $"returns|{summary.Currency}", summary.Currency, summary.Returns, "High",
                    $"ارتفع معدل المرتجعات من {summary.PreviousReturnRate:0.##}% إلى {summary.CurrentReturnRate:0.##}% بعملة {summary.Currency}؛ راجع تسلسل المرتجع وأسبابه دون استنتاج علاقة سببية.",
                    $"Return rate increased from {summary.PreviousReturnRate:0.##}% to {summary.CurrentReturnRate:0.##}% in {summary.Currency}; review return lineage and causes without inferring causation.",
                    current.Concat(previous).Where(x => x.CurrencyCode == summary.Currency));
            var discountPolicy = policy.For("DISCOUNT_CHANGE", summary.Currency);
            if (discountPolicy.Valid && summary.PreviousDiscounts > 0m && discountPolicy.RelativeChangeMet(summary.CurrentDiscounts - summary.PreviousDiscounts, summary.PreviousDiscounts, decrease: false))
            {
                var discountPercent = (summary.CurrentDiscounts - summary.PreviousDiscounts) / summary.PreviousDiscounts * 100m;
                Add("DISCOUNT_CHANGE", $"discounts|{summary.Currency}", summary.Currency, summary.CurrentDiscounts - summary.PreviousDiscounts, "Medium",
                    $"ارتفعت الخصومات بنسبة {discountPercent:0.##}% بعملة {summary.Currency}؛ راجع التسعير المعتمد وأدلة الخصم.",
                    $"Discounts increased by {discountPercent:0.##}% in {summary.Currency}; review approved pricing and discount evidence.",
                    current.Concat(previous).Where(x => x.CurrencyCode == summary.Currency));
            }
            var growthPolicy = policy.For("GROWTH_OPPORTUNITY", summary.Currency);
            if (growthPolicy.Valid && summary.PreviousDocumentCount >= growthPolicy.MinimumPopulation && growthPolicy.RelativeChangeMet(summary.ChangeAmount, summary.PreviousNetSales, decrease: false))
                Add("GROWTH_OPPORTUNITY", $"growth|{summary.Currency}", summary.Currency, summary.ChangeAmount, "Low",
                    $"نما صافي المبيعات بنسبة {summary.ChangePercent:0.##}% بعملة {summary.Currency}؛ راجع القنوات والأبعاد المساهمة لتحديد فرصة قابلة للتكرار.",
                    $"Net sales grew by {summary.ChangePercent:0.##}% in {summary.Currency}; review the contributing channels and dimensions for a repeatable opportunity.",
                    current.Concat(previous).Where(x => x.CurrencyCode == summary.Currency));
        }
        return result.OrderBy(x => PriorityRank(x.Priority)).ThenBy(x => x.RuleCode, StringComparer.Ordinal).ThenBy(x => x.Scope, StringComparer.Ordinal).ToList();

        void Add(string rule, string scope, string currency, decimal amount, string priority, string explanation, string explanationEn, IEnumerable<CommercialSalesFact> facts, string? partyLabel = null)
        {
            var all = facts.Distinct().OrderByDescending(x => Math.Abs(x.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).ToArray();
            var selected = all.Where(current.Contains).Take(1).Concat(all.Where(previous.Contains).Take(1)).Concat(all).Distinct().Take(3).ToArray();
            if (selected.Length > 0) result.Add(new(rule, scope, currency, amount, priority, explanation, explanationEn, selected, partyLabel));
        }
    }

    private static int PriorityRank(string priority) => priority switch { "High" => 0, "Medium" => 1, "Low" => 2, _ => 3 };

    private static List<RecommendationCandidate> AdmitCandidates(IReadOnlyList<RecommendationCandidate> candidates, DateOnly currentFrom, DateOnly currentTo)
    {
        var admitted = new List<RecommendationCandidate>();
        var reserved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates.OrderBy(x => PriorityRank(x.Priority)).ThenBy(x => x.RuleCode, StringComparer.Ordinal).ThenBy(x => x.Scope, StringComparer.Ordinal))
        {
            var identities = candidate.Facts.Select(x => EvidenceIdentity(x, PeriodFor(x, currentFrom, currentTo))).Distinct(StringComparer.Ordinal).ToArray();
            if (identities.Any(x => !reserved.Contains(x)) && reserved.Count + identities.Count(x => !reserved.Contains(x)) > EvidenceLimit) continue;
            reserved.UnionWith(identities); admitted.Add(candidate);
        }
        return admitted;
    }

    private static List<AnalysisRecommendationDto> BuildRecommendations(IReadOnlyList<RecommendationCandidate> candidates, Dictionary<string, AnalysisEvidenceDto> evidence, RecommendationPolicy policy, Guid runId, DateOnly currentFrom, DateOnly currentTo)
    {
        var result = new List<AnalysisRecommendationDto>();
        foreach (var candidate in candidates)
        {
            var references = candidate.Facts.Select(x => EvidenceIdentity(x, PeriodFor(x, currentFrom, currentTo))).Distinct(StringComparer.Ordinal).ToArray();
            if (references.Length == 0 || references.Any(x => !evidence.ContainsKey(x))) continue;
            var id = StableRecommendationId(candidate.RuleCode, candidate.Scope, candidate.Currency, policy.Version, runId);
            var partyId = candidate.PartyLabel is null ? null : candidate.Facts.Select(x => x.PartyId).FirstOrDefault(x => x.HasValue);
            result.Add(new(id, candidate.RuleCode, "Open", candidate.Priority, candidate.PartyLabel, candidate.Explanation, 1, partyId, candidate.Scope, candidate.Currency, Math.Abs(candidate.Amount), 1, "Medium", "Complete", references, candidate.ExplanationEn, policy.Version, policy.Fingerprint));
        }
        return result;
    }

    private static List<AnalysisEvidenceDto> BuildEvidence(IReadOnlyList<CommercialSalesFact> facts, HashSet<string> mandatory, DateOnly currentFrom, DateOnly currentTo, out Dictionary<string, AnalysisEvidenceDto> index)
    {
        index = new(StringComparer.Ordinal); var unique = facts.GroupBy(f => EvidenceIdentity(f, PeriodFor(f, currentFrom, currentTo)), StringComparer.Ordinal).Select(g => g.First()).ToArray();
        var ordered = unique.Where(f => mandatory.Contains(EvidenceIdentity(f, PeriodFor(f, currentFrom, currentTo)))).OrderBy(f => EvidenceIdentity(f, PeriodFor(f, currentFrom, currentTo)), StringComparer.Ordinal).Concat(unique.Where(f => !mandatory.Contains(EvidenceIdentity(f, PeriodFor(f, currentFrom, currentTo)))).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(f => EvidenceIdentity(f, PeriodFor(f, currentFrom, currentTo)), StringComparer.Ordinal)).Take(EvidenceLimit);
        var result = new List<AnalysisEvidenceDto>();
        foreach (var fact in ordered) { var period = PeriodFor(fact, currentFrom, currentTo); var item = Evidence(fact, period); result.Add(item); index[EvidenceIdentity(fact, period)] = item; }
        return result;
    }

    private RecommendationPolicy ReadPolicy()
    {
        var enabled = configuration.GetValue("TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED", false);
        var version = configuration["TODIR_SALES_ANALYSIS_RECOMMENDATION_POLICY_VERSION"] ?? PolicyVersion;
        var settings = configuration.AsEnumerable().Where(x => x.Key.StartsWith("TODIR_SALES_ANALYSIS_", StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        var fingerprintInput = settings.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}={x.Value}");
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", fingerprintInput)))).ToLowerInvariant();
        var globalRelative = ParseDecimal(settings, "TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT");
        var globalMinimum = ParseInt(settings, "TODIR_SALES_ANALYSIS_MINIMUM_POPULATION") ?? 2;
        var legacyValid = globalRelative is { } && globalRelative > 0m && globalRelative <= 100m && globalMinimum > 0;
        var hasExplicitPolicies = settings.Keys.Any(x => x.StartsWith("TODIR_SALES_ANALYSIS_POLICY__", StringComparison.OrdinalIgnoreCase));
        var rules = new Dictionary<string, RecommendationRulePolicy>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in RecommendationRuleCodes)
        {
            foreach (var currency in settings.Keys.Where(x => x.StartsWith("TODIR_SALES_ANALYSIS_POLICY__", StringComparison.OrdinalIgnoreCase)).Select(PolicyCurrency).Where(x => x is not null).Distinct(StringComparer.OrdinalIgnoreCase)!)
            {
                var policy = ParseRulePolicy(settings, currency!, rule, null);
                if (policy is not null) rules[$"{currency}|{rule}"] = policy;
            }
            // Once any currency/rule namespace is explicitly configured, an unconfigured
            // currency must remain suppressed. Falling back to the legacy global policy
            // would silently apply one currency's commercial threshold to another.
            var defaultPolicy = ParseRulePolicy(settings, "DEFAULT", rule, !hasExplicitPolicies && legacyValid ? new(true, globalRelative!.Value, 0m, globalMinimum, null) : null);
            if (defaultPolicy is not null) rules[$"DEFAULT|{rule}"] = defaultPolicy;
        }
        return new(enabled, enabled && (rules.Count > 0 || (!hasExplicitPolicies && legacyValid)), version, fingerprint, rules);

        static string? PolicyCurrency(string key)
        {
            var parts = key.Split("__", StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 4 ? parts[1] : null;
        }

        static RecommendationRulePolicy? ParseRulePolicy(IReadOnlyDictionary<string, string?> values, string currency, string rule, RecommendationRulePolicy? fallback)
        {
            var prefix = $"TODIR_SALES_ANALYSIS_POLICY__{currency}__{rule}__";
            var hasSetting = values.Keys.Any(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (!hasSetting) return fallback;
            var relative = ParseDecimal(values, prefix + "RELATIVE_PERCENT");
            var absolute = ParseDecimal(values, prefix + "ABSOLUTE_AMOUNT") ?? 0m;
            var minimum = ParseInt(values, prefix + "MINIMUM_POPULATION");
            var concentration = ParseDecimal(values, prefix + "CONCENTRATION_PERCENT");
            if (relative is null || relative <= 0m || relative > 100m || absolute < 0m || minimum is null or <= 0 || concentration is < 0m or > 100m) return RecommendationRulePolicy.Invalid;
            return new(true, relative.Value, absolute, minimum.Value, concentration);
        }

        static decimal? ParseDecimal(IReadOnlyDictionary<string, string?> values, string key) => values.TryGetValue(key, out var text) && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        static int? ParseInt(IReadOnlyDictionary<string, string?> values, string key) => values.TryGetValue(key, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
    private static string DimensionIdentity(CommercialSalesFact fact, string dimension) => dimension switch { "customer" => fact.PartyId is null ? "unattributed-customer" : $"party:{fact.PartyId:D}", "product" => fact.ProductVariantId is null ? "unattributed-product" : $"product:{fact.ProductVariantId:D}", "branch" => fact.BranchId is null ? "branchless" : $"branch:{fact.BranchId:D}", _ => fact.Channel };
    private static AnalysisEvidenceDto Evidence(CommercialSalesFact f, string period) => new(f.IsReturn ? "sales_return" : "commercial_sale", EvidenceIdentity(f, period), f.SaleDate, f.CurrencyCode, f.NetAmount, $"معاملة مبيعات تجارية مكتملة: {f.SourceReference}.", f.PartyId, null, f.SourceLineId ?? f.SourceDocumentId, f.SourceType, f.IsReturn ? "Credit" : "Debit", 1, f.GrossAmount, f.CurrencyCode, $"{f.Channel} completed commercial fact {f.SourceReference}.", period);
    private static string EvidenceIdentity(CommercialSalesFact f) => $"{f.SourceType}|{(f.SourceLineId ?? f.SourceDocumentId):D}";
    private static string EvidenceIdentity(CommercialSalesFact f, string period) => $"{EvidenceIdentity(f)}|{period.ToLowerInvariant()}";
    private static string PeriodFor(CommercialSalesFact fact, DateOnly currentFrom, DateOnly currentTo) => fact.SaleDate >= currentFrom && fact.SaleDate <= currentTo ? "Current" : "Previous";
    private static Guid StableRecommendationId(string rule, string scope, string currency, string policyVersion, Guid runId)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"sales-intelligence|{runId:D}|{policyVersion}|{rule}|{scope}|{currency}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
    private static AnalysisSourceMetadataDto ToDto(CommercialSalesReadMetadata metadata) => new(metadata.SourceId, metadata.SessionId, metadata.StartedAtUtc, metadata.KnownAtUtc, metadata.ExpiresAtUtc, metadata.IsolationLevel, metadata.ReadOnly, metadata.DurableChangeMarker, metadata.PopulationBoundaryProven, metadata.WatermarkAvailable, metadata.PopulationDocumentCount, metadata.PopulationLineCount, metadata.PopulationNetAmounts, metadata.Exclusions, metadata.BoundedPopulationFingerprint);

    private sealed class DimensionAccumulator(bool unattributed)
    {
        public decimal CurrentAmount; public decimal PreviousAmount; public HashSet<Guid> CurrentDocuments { get; } = []; public HashSet<Guid> PreviousDocuments { get; } = []; public bool Incomplete; public bool Unattributed { get; } = unattributed;
        public void Add(CommercialSalesFact fact, bool current) { if (!fact.SourceComplete) Incomplete = true; if (current) { CurrentAmount += fact.NetAmount; CurrentDocuments.Add(fact.SourceDocumentId); } else { PreviousAmount += fact.NetAmount; PreviousDocuments.Add(fact.SourceDocumentId); } }
    }
    private sealed record RecommendationPolicy(bool Enabled, bool Valid, string Version, string Fingerprint, IReadOnlyDictionary<string, RecommendationRulePolicy> Rules)
    {
        public RecommendationRulePolicy For(string rule, string currency) => Rules.TryGetValue($"{currency}|{rule}", out var exact) ? exact : Rules.TryGetValue($"DEFAULT|{rule}", out var fallback) ? fallback : RecommendationRulePolicy.Invalid;
    }
    private sealed record RecommendationRulePolicy(bool Valid, decimal RelativePercent, decimal AbsoluteAmount, int MinimumPopulation, decimal? ConcentrationPercent)
    {
        public static RecommendationRulePolicy Invalid { get; } = new(false, 0m, 0m, 0, null);
        public bool RelativeChangeMet(decimal change, decimal baseline, bool decrease)
        {
            var relative = baseline == 0m ? 0m : change / baseline * 100m;
            var relativePass = decrease ? relative <= -RelativePercent : relative >= RelativePercent;
            var absolutePass = AbsoluteAmount <= 0m || Math.Abs(change) >= AbsoluteAmount;
            return relativePass && absolutePass;
        }
    }
    private sealed record RecommendationCandidate(string RuleCode, string Scope, string Currency, decimal Amount, string Priority, string Explanation, string ExplanationEn, IReadOnlyList<CommercialSalesFact> Facts, string? PartyLabel = null);
    private sealed record ReadResult(IReadOnlyList<CommercialSalesFact> Facts, IReadOnlyList<string> Warnings, IReadOnlyList<SalesAnalysisCoverageDto> Coverage, IReadOnlyList<AnalysisSourceMetadataDto> Metadata);
}
