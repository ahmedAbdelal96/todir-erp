using System.Globalization;
using Microsoft.Extensions.Configuration;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

/// <summary>Combines owner facts without allowing invoice/POS lineage to create a second sale.</summary>
public sealed class CommercialSalesAnalyzer(IEnumerable<ICommercialSalesAnalysisReadCapability> sourceCapabilities, IConfiguration configuration)
{
    public const string Code = "sales-intelligence";
    public const int DefinitionVersion = 3;
    private const int EvidenceLimit = 500;
    private const int DatasetSafetyLimit = 100_000;
    private const string PolicyVersion = "sales-policy-v1";

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        if (request.DateBasis is not ("DocumentDate" or "PostingDate"))
            throw new AnalysisException("analysis.sales_date_basis_invalid", "The sales date basis is not supported.");
        if (request.PartyIds is { Count: > 0 })
            throw new AnalysisException("analysis.sales_party_filter_unsupported", "The sales source does not support a party filter without a scoped source contract.");

        var capabilities = sourceCapabilities.ToArray();
        if (capabilities.Length == 0) throw new AnalysisException("analysis.source_unavailable", "No commercial sales owner capability is registered.");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var explicitPeriod = request.FromDate.HasValue || request.ToDate.HasValue || request.AsOfDate.HasValue;
        var cutoff = request.ToDate ?? request.AsOfDate ?? (explicitPeriod ? today : new DateOnly(today.Year, today.Month, 1).AddDays(-1));
        var from = request.FromDate ?? new DateOnly(cutoff.Year, cutoff.Month, 1);
        if (from > cutoff) throw new AnalysisException("analysis.sales_period_invalid", "The sales period is invalid.");

        var currentLength = cutoff.DayNumber - from.DayNumber + 1;
        var previousTo = from.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(currentLength - 1));
        var pageSize = Math.Clamp(request.PageSize ?? 500, 1, 500);
        var current = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, from, cutoff, pageSize, request.DateBasis, "Current", capabilities, ct);
        var previous = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, previousFrom, previousTo, pageSize, request.DateBasis, "Previous", capabilities, ct);
        var warnings = current.Warnings.Concat(previous.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var completeness = DetermineCompleteness(current, previous, warnings);
        var currentFacts = Deduplicate(current.Facts);
        var previousFacts = Deduplicate(previous.Facts);
        var quality = completeness == "Complete" ? "Complete" : "PartialWithWarnings";
        var currencySummaries = BuildCurrencySummaries(currentFacts, previousFacts, quality);
        var channels = BuildChannels(currentFacts, previousFacts, quality);
        var dimensions = BuildDimensions(currentFacts, previousFacts, quality);
        var performance = BuildPerformance(currencySummaries);
        var diagnostics = BuildDiagnostics(currentFacts, previousFacts, quality);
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

        var mandatory = candidates.SelectMany(x => x.Facts).Select(EvidenceIdentity).ToHashSet(StringComparer.Ordinal);
        var evidence = BuildEvidence(currentFacts, mandatory, out var evidenceIndex);
        var recommendations = policy.Enabled && policy.Valid && completeness == "Complete"
            ? BuildRecommendations(candidates, evidenceIndex, policy, claim.RunId)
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
            policy.Version);
        var metadata = current.Metadata.Concat(previous.Metadata).ToArray();
        var legacySourceState = string.Join(";", metadata.Select(x => $"{x.SourceId}:session:{x.SessionId}").OrderBy(x => x, StringComparer.Ordinal));
        var metrics = BuildMetrics(currentFacts, previousFacts);
        var result = new AnalysisResultDto(claim.RunId, Code, DefinitionVersion, cutoff, metrics, [], warnings.Distinct(StringComparer.Ordinal).ToArray(), legacySourceState, DateTimeOffset.UtcNow, details, metadata);
        return new(result, evidence, recommendations);
    }

    private static async Task<ReadResult> ReadFactsAsync(TenantId tenantId, Guid entityId, Guid? branchId, DateOnly from, DateOnly to, int limit, string dateBasis, string period, IReadOnlyList<ICommercialSalesAnalysisReadCapability> capabilities, CancellationToken ct)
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
            var populationStatus = sourceMetadata.PopulationBoundaryProven && sourceMetadata.WatermarkAvailable ? "Complete" : "PartialWithWarnings";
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
                sourceFacts.AddRange(page.Items); sourceWarnings.AddRange(page.Warnings); cursor = page.NextCursor; complete = page.Complete;
                if (sourceFacts.Count > DatasetSafetyLimit) throw new AnalysisException("analysis.sales_population_limit", "The commercial sales population exceeded the bounded analysis limit.");
            } while (!complete);

            if (!boundaryProven) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_boundary_unproven"); }
            if (!watermarkAvailable) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_source_watermark_unavailable"); }
            if (sourceMetadata.PopulationDocumentCount.HasValue && sourceMetadata.PopulationDocumentCount.Value != sourceFacts.Select(x => x.SourceDocumentId).Distinct().LongCount()) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_document_reconciliation_failed"); }
            if (sourceMetadata.PopulationLineCount.HasValue && sourceMetadata.PopulationLineCount.Value != sourceFacts.Count) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_line_reconciliation_failed"); }
            if (sourceMetadata.PopulationNetAmounts is not null)
            {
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

    private static string DetermineCompleteness(ReadResult current, ReadResult previous, IReadOnlyList<string> warnings)
    {
        var statuses = current.Coverage.Concat(previous.Coverage).Select(x => x.Status).ToArray();
        if (statuses.Any(x => x == "NotReady")) return "NotReady";
        if (statuses.Any(x => x != "Complete") || warnings.Any(x => x.Contains("unavailable", StringComparison.OrdinalIgnoreCase) || x.Contains("reconciliation_failed", StringComparison.OrdinalIgnoreCase))) return "PartialWithWarnings";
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
            Add("average_transaction_value", x.CurrentDocumentCount == 0 ? 0 : x.CurrentNetSales / x.CurrentDocumentCount, x.PreviousDocumentCount == 0 ? 0 : x.PreviousNetSales / x.PreviousDocumentCount);
            Add("discounts", x.CurrentDiscounts, x.PreviousDiscounts); Add("returns", x.Returns, x.PreviousReturns); Add("return_rate", x.CurrentReturnRate ?? 0, x.PreviousReturnRate ?? 0);
            void Add(string code, decimal current, decimal previous) => result.Add(new(code, x.Currency, current, previous, current - previous, previous > 0m ? (current - previous) / previous * 100m : null, x.CurrentDocumentCount, x.PreviousDocumentCount, x.DataQuality));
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
        foreach (var summary in summaries.Where(x => x.PreviousDocumentCount >= policy.MinimumPopulation && x.ChangePercent <= -policy.MaterialityPercent))
            Add("SALES_DECLINE", $"sales|{summary.Currency}", summary.Currency, summary.ChangeAmount, "High", $"Net sales declined by {Math.Abs(summary.ChangePercent!.Value):0.##}% in {summary.Currency}; review the comparable-period movement.", current.Where(x => x.CurrencyCode == summary.Currency));
        foreach (var channel in channels.Where(x => x.PreviousNetSales > 0m && x.ChangePercent <= -policy.MaterialityPercent))
            Add("CHANNEL_DECLINE", $"channel|{channel.Channel}|{channel.Currency}", channel.Currency, channel.ChangeAmount, "Medium", $"The {channel.Channel} channel declined by {Math.Abs(channel.ChangePercent!.Value):0.##}% in {channel.Currency}; review its eligible transactions.", current.Where(x => x.Channel == channel.Channel && x.CurrencyCode == channel.Currency));
        foreach (var dimension in dimensions.Where(x => x.Dimension is "customer" or "product" or "branch" && x.PreviousAmount > 0m && x.CurrentAmount < x.PreviousAmount && x.ChangeAmount / x.PreviousAmount * 100m <= -policy.MaterialityPercent && x.CurrentCount + x.PreviousCount >= policy.MinimumPopulation))
        {
            var rule = dimension.Dimension switch { "customer" => "CUSTOMER_DECLINE", "product" => "PRODUCT_DECLINE", _ => "BRANCH_DECLINE" };
            Add(rule, $"{dimension.Dimension}|{dimension.Identity}|{dimension.Currency}", dimension.Currency, dimension.ChangeAmount, "Medium", $"{dimension.Dimension} {dimension.Identity} declined by {Math.Abs(dimension.ChangeAmount / dimension.PreviousAmount * 100m):0.##}% in {dimension.Currency}; review the underlying transactions.", current.Where(x => x.CurrencyCode == dimension.Currency && DimensionIdentity(x, dimension.Dimension) == dimension.Identity));
        }
        foreach (var summary in summaries.Where(x => x.PreviousReturnRate.HasValue && x.CurrentReturnRate > x.PreviousReturnRate && x.CurrentDocumentCount >= policy.MinimumPopulation))
            Add("RETURN_RATE_INCREASE", $"returns|{summary.Currency}", summary.Currency, summary.Returns, "High", $"Return rate increased from {summary.PreviousReturnRate:0.##}% to {summary.CurrentReturnRate:0.##}% in {summary.Currency}; review return lineage and causes without inferring causation.", current.Where(x => x.CurrencyCode == summary.Currency && x.IsReturn));
        foreach (var summary in summaries.Where(x => x.PreviousDiscounts > 0m && (x.CurrentDiscounts - x.PreviousDiscounts) / x.PreviousDiscounts * 100m >= policy.MaterialityPercent))
            Add("DISCOUNT_CHANGE", $"discounts|{summary.Currency}", summary.Currency, summary.CurrentDiscounts - summary.PreviousDiscounts, "Medium", $"Discounts increased by {((summary.CurrentDiscounts - summary.PreviousDiscounts) / summary.PreviousDiscounts * 100m):0.##}% in {summary.Currency}; review approved pricing and discount evidence.", current.Where(x => x.CurrencyCode == summary.Currency));
        foreach (var summary in summaries.Where(x => x.PreviousDocumentCount >= policy.MinimumPopulation && x.ChangePercent >= policy.MaterialityPercent))
            Add("GROWTH_OPPORTUNITY", $"growth|{summary.Currency}", summary.Currency, summary.ChangeAmount, "Low", $"Net sales grew by {summary.ChangePercent:0.##}% in {summary.Currency}; review the contributing channels and dimensions for a repeatable opportunity.", current.Where(x => x.CurrencyCode == summary.Currency));
        return result.OrderBy(x => x.RuleCode, StringComparer.Ordinal).ThenBy(x => x.Scope, StringComparer.Ordinal).ToList();

        void Add(string rule, string scope, string currency, decimal amount, string priority, string explanation, IEnumerable<CommercialSalesFact> facts)
        {
            var selected = facts.OrderByDescending(x => Math.Abs(x.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).Take(3).ToArray();
            if (selected.Length > 0) result.Add(new(rule, scope, currency, amount, priority, explanation, selected));
        }
    }

    private static List<AnalysisRecommendationDto> BuildRecommendations(IReadOnlyList<RecommendationCandidate> candidates, IReadOnlyDictionary<string, AnalysisEvidenceDto> evidence, RecommendationPolicy policy, Guid runId)
    {
        var result = new List<AnalysisRecommendationDto>();
        foreach (var candidate in candidates)
        {
            var references = candidate.Facts.Select(EvidenceIdentity).Where(evidence.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
            if (references.Length == 0) continue;
            var id = StableRecommendationId(candidate.RuleCode, candidate.Scope, candidate.Currency, policy.Version, runId);
            result.Add(new(id, candidate.RuleCode, "Open", candidate.Priority, null, candidate.Explanation, 1, null, candidate.Scope, candidate.Currency, Math.Abs(candidate.Amount), 1, "Medium", "Complete", references, candidate.Explanation, policy.Version));
        }
        return result;
    }

    private static List<AnalysisEvidenceDto> BuildEvidence(IReadOnlyList<CommercialSalesFact> facts, HashSet<string> mandatory, out Dictionary<string, AnalysisEvidenceDto> index)
    {
        index = new(StringComparer.Ordinal); var unique = facts.GroupBy(EvidenceIdentity, StringComparer.Ordinal).Select(g => g.First()).ToArray();
        var ordered = unique.Where(f => mandatory.Contains(EvidenceIdentity(f))).OrderBy(EvidenceIdentity, StringComparer.Ordinal).Concat(unique.Where(f => !mandatory.Contains(EvidenceIdentity(f))).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal)).Take(EvidenceLimit);
        var result = new List<AnalysisEvidenceDto>();
        foreach (var fact in ordered) { var item = Evidence(fact); result.Add(item); index[EvidenceIdentity(fact)] = item; }
        return result;
    }

    private RecommendationPolicy ReadPolicy()
    {
        var enabled = configuration.GetValue("TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED", false);
        var version = configuration["TODIR_SALES_ANALYSIS_RECOMMENDATION_POLICY_VERSION"] ?? PolicyVersion;
        var percent = TryDecimal("TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT"); var minimum = configuration.GetValue("TODIR_SALES_ANALYSIS_MINIMUM_POPULATION", 2);
        return new(enabled, percent.HasValue && percent.Value > 0m && percent.Value <= 100m && minimum > 0, percent ?? 0m, minimum, version);
    }

    private decimal? TryDecimal(string key) => decimal.TryParse(configuration[key], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    private static string DimensionIdentity(CommercialSalesFact fact, string dimension) => dimension switch { "customer" => fact.PartyId is null ? "unattributed-customer" : $"party:{fact.PartyId:D}", "product" => fact.ProductVariantId is null ? "unattributed-product" : $"product:{fact.ProductVariantId:D}", "branch" => fact.BranchId is null ? "branchless" : $"branch:{fact.BranchId:D}", _ => fact.Channel };
    private static AnalysisEvidenceDto Evidence(CommercialSalesFact f) => new(f.IsReturn ? "sales_return" : "commercial_sale", EvidenceIdentity(f), f.SaleDate, f.CurrencyCode, f.NetAmount, $"{f.Channel} completed commercial fact {f.SourceReference}.", f.PartyId, null, f.SourceLineId ?? f.SourceDocumentId, f.SourceType, f.IsReturn ? "Credit" : "Debit", 1, f.GrossAmount, f.CurrencyCode, "Completed commercial sale fact.");
    private static string EvidenceIdentity(CommercialSalesFact f) => $"{f.SourceType}|{(f.SourceLineId ?? f.SourceDocumentId):D}";
    private static Guid StableRecommendationId(string rule, string scope, string currency, string policyVersion, Guid runId)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"sales-intelligence|{runId:D}|{policyVersion}|{rule}|{scope}|{currency}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
    private static AnalysisSourceMetadataDto ToDto(CommercialSalesReadMetadata metadata) => new(metadata.SourceId, metadata.SessionId, metadata.StartedAtUtc, metadata.KnownAtUtc, metadata.ExpiresAtUtc, metadata.IsolationLevel, metadata.ReadOnly, metadata.DurableChangeMarker, metadata.PopulationBoundaryProven, metadata.WatermarkAvailable, metadata.PopulationDocumentCount, metadata.PopulationLineCount, metadata.PopulationNetAmounts, metadata.Exclusions);

    private sealed class DimensionAccumulator(bool unattributed)
    {
        public decimal CurrentAmount; public decimal PreviousAmount; public HashSet<Guid> CurrentDocuments { get; } = []; public HashSet<Guid> PreviousDocuments { get; } = []; public bool Incomplete; public bool Unattributed { get; } = unattributed;
        public void Add(CommercialSalesFact fact, bool current) { if (!fact.SourceComplete) Incomplete = true; if (current) { CurrentAmount += fact.NetAmount; CurrentDocuments.Add(fact.SourceDocumentId); } else { PreviousAmount += fact.NetAmount; PreviousDocuments.Add(fact.SourceDocumentId); } }
    }
    private sealed record RecommendationPolicy(bool Enabled, bool Valid, decimal MaterialityPercent, int MinimumPopulation, string Version);
    private sealed record RecommendationCandidate(string RuleCode, string Scope, string Currency, decimal Amount, string Priority, string Explanation, IReadOnlyList<CommercialSalesFact> Facts);
    private sealed record ReadResult(IReadOnlyList<CommercialSalesFact> Facts, IReadOnlyList<string> Warnings, IReadOnlyList<SalesAnalysisCoverageDto> Coverage, IReadOnlyList<AnalysisSourceMetadataDto> Metadata);
}
