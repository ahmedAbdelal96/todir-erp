using Microsoft.Extensions.Configuration;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

/// <summary>Combines owner facts without allowing invoice/POS lineage to create a second sale.</summary>
public sealed class CommercialSalesAnalyzer(IEnumerable<ICommercialSalesAnalysisReadCapability> sources, IConfiguration configuration)
{
    public const string Code = "sales-intelligence";
    public const int DefinitionVersion = 2;
    private const int EvidenceLimit = 500;
    private const int DatasetSafetyLimit = 100_000;

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        if (request.DateBasis is not ("DocumentDate" or "PostingDate"))
            throw new AnalysisException("analysis.sales_date_basis_invalid", "The sales date basis is not supported.");
        if (request.PartyIds is { Count: > 0 })
            throw new AnalysisException("analysis.sales_party_filter_unsupported", "The sales source does not support a party filter without a scoped source contract.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var hasExplicitPeriod = request.FromDate.HasValue || request.ToDate.HasValue || request.AsOfDate.HasValue;
        var cutoff = request.ToDate ?? request.AsOfDate ?? (hasExplicitPeriod ? today : new DateOnly(today.Year, today.Month, 1).AddDays(-1));
        var from = request.FromDate ?? new DateOnly(cutoff.Year, cutoff.Month, 1);
        if (from > cutoff) throw new AnalysisException("analysis.sales_period_invalid", "The sales period is invalid.");

        var currentLength = cutoff.DayNumber - from.DayNumber + 1;
        var previousTo = from.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(currentLength - 1));
        var pageSize = Math.Clamp(request.PageSize ?? 500, 1, 500);

        var current = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, from, cutoff, pageSize, request.DateBasis, "Current", ct);
        var previous = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, previousFrom, previousTo, pageSize, request.DateBasis, "Previous", ct);
        var warnings = current.Warnings.Concat(previous.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var currentFacts = Deduplicate(current.Facts);
        var previousFacts = Deduplicate(previous.Facts);
        var registeredSources = sources.ToArray();
        if (registeredSources.Length == 0) throw new AnalysisException("analysis.source_unavailable", "No commercial sales owner capability is registered.");

        if (!registeredSources.Any(x => x.GetType().Name.Contains("Projects", StringComparison.OrdinalIgnoreCase)))
            warnings.Add("analysis.sales_projects_source_contract_unavailable");
        if (!registeredSources.Any(x => x.GetType().Name.Contains("Service", StringComparison.OrdinalIgnoreCase)))
            warnings.Add("analysis.sales_service_source_contract_unavailable");

        var completeness = DetermineCompleteness(current, previous, warnings);
        var metrics = BuildMetrics(currentFacts, previousFacts);
        var channels = currentFacts.GroupBy(f => (f.Channel, f.CurrencyCode))
            .Select(g => new SalesAnalysisChannelDto(g.Key.Channel, g.Key.CurrencyCode, g.Sum(f => f.NetAmount), g.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount(), -g.Where(f => f.IsReturn).Sum(f => f.NetAmount), g.Sum(f => f.DiscountAmount)))
            .OrderBy(x => x.Channel, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal).ToArray();
        var currencySummaries = BuildCurrencySummaries(currentFacts, previousFacts);
        var dimensions = BuildDimensions(currentFacts, previousFacts);
        var suppressed = new List<string>
        {
            "sales.payment_mix_revenue",
            "sales.causation",
            "sales.unapproved_operational_policy",
            "sales.concentration_recommendation_pending_policy"
        };
        if (currentFacts.Concat(previousFacts).Any(f => f.Channel == "UnknownLegacyOrigin")) warnings.Add("analysis.sales_unknown_legacy_origin_included");
        if (currentFacts.Concat(previousFacts).Any(f => f.SourceType == "invoice" && f.IsReturn && f.RelatedSourceReference is null)) warnings.Add("analysis.sales_correction_lineage_not_ready");
        if (previousFacts.Length != 0 && currencySummaries.Any(x => x.PreviousNetSales <= 0m)) warnings.Add("analysis.sales_comparison_baseline_non_positive");

        var candidates = currentFacts.Where(f => f.IsReturn).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).Take(3).ToArray();
        var evidence = BuildEvidence(currentFacts, candidates.Select(EvidenceIdentity).ToHashSet(StringComparer.Ordinal), out var evidenceIndex);
        var recommendations = configuration.GetValue("TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED", false) && completeness == "Complete"
            ? BuildRecommendations(candidates, evidenceIndex)
            : [];
        if (recommendations.Count == 0) warnings.Add(completeness == "Complete" ? "analysis.sales_recommendations_suppressed_pending_policy_approval" : "analysis.sales_recommendations_suppressed_incomplete_sources");

        var details = new SalesAnalysisDetailsDto(channels, current.Coverage.Concat(previous.Coverage).ToArray(), suppressed, currencySummaries, dimensions, completeness, request.DateBasis,
            from, cutoff.AddDays(1), previousFrom, from);
        var metadata = current.Metadata.Concat(previous.Metadata).ToArray();
        var legacySourceState = string.Join(";", metadata.Select(x => $"{x.SourceId}:session:{x.SessionId}").OrderBy(x => x, StringComparer.Ordinal));
        var result = new AnalysisResultDto(claim.RunId, Code, DefinitionVersion, cutoff, metrics, [], warnings.Distinct().ToArray(), legacySourceState, DateTimeOffset.UtcNow, details, metadata);
        return new(result, evidence, recommendations);
    }

    private async Task<ReadResult> ReadFactsAsync(TenantId tenantId, Guid entityId, Guid? branchId, DateOnly from, DateOnly to, int limit, string dateBasis, string period, CancellationToken ct)
    {
        var facts = new List<CommercialSalesFact>();
        var warnings = new List<string>();
        var coverage = new List<SalesAnalysisCoverageDto>();
        var metadata = new List<AnalysisSourceMetadataDto>();
        foreach (var source in sources.ToArray())
        {
            var sourceFacts = new List<CommercialSalesFact>();
            var sourceWarnings = new List<string>();
            await using var session = await source.BeginReadSessionAsync(tenantId, new(entityId, branchId, from, to, Math.Clamp(limit, 1, 500), null, dateBasis), ct);
            metadata.Add(ToDto(session.Metadata));
            var populationStatus = "Complete";
            var boundaryProven = session.Metadata.PopulationBoundaryProven;
            var watermarkAvailable = session.Metadata.WatermarkAvailable;
            string? cursor = null;
            var complete = false;
            do
            {
                var page = await session.ReadPageAsync(cursor, ct);
                if (page.Items.Any(f => !f.SourceComplete)) { sourceWarnings.Add("analysis.sales_source_fact_incomplete"); populationStatus = "PartialWithWarnings"; }
                if (page.PopulationStatus is "NotReady") throw new AnalysisException("analysis.sales_source_not_ready", $"The {session.Metadata.SourceId} source is not ready for publication.");
                if (page.PopulationStatus is not "Complete") populationStatus = "PartialWithWarnings";
                boundaryProven &= page.PopulationBoundaryProven;
                watermarkAvailable &= page.WatermarkAvailable;
                if (!page.Complete && page.NextCursor is null) throw new AnalysisException("analysis.sales_page_incomplete", "A commercial sales source returned an incomplete page without a continuation cursor.");
                if (page.Complete && page.NextCursor is not null) throw new AnalysisException("analysis.sales_page_cursor_invalid", "A commercial sales source returned a complete page with a continuation cursor.");
                sourceFacts.AddRange(page.Items); sourceWarnings.AddRange(page.Warnings); cursor = page.NextCursor; complete = page.Complete;
                if (sourceFacts.Count > DatasetSafetyLimit) throw new AnalysisException("analysis.sales_population_limit", "The commercial sales population exceeded the bounded analysis limit.");
            } while (!complete);

            if (!boundaryProven) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_population_boundary_unproven"); }
            if (!watermarkAvailable) { populationStatus = "PartialWithWarnings"; sourceWarnings.Add("analysis.sales_source_watermark_unavailable"); }
            facts.AddRange(sourceFacts); warnings.AddRange(sourceWarnings);
            coverage.Add(new(session.Metadata.SourceId, period, sourceFacts.Select(x => x.SourceDocumentId).Distinct().LongCount(), sourceFacts.Count, populationStatus, sourceWarnings.Distinct(StringComparer.Ordinal).ToArray(), boundaryProven, watermarkAvailable));
        }
        return new(facts, warnings, coverage, metadata);
    }

    private static string DetermineCompleteness(ReadResult current, ReadResult previous, List<string> warnings)
    {
        var statuses = current.Coverage.Concat(previous.Coverage).Select(x => x.Status).ToArray();
        if (statuses.Any(x => x == "NotReady")) return "NotReady";
        if (statuses.Any(x => x != "Complete") || warnings.Any(x => x.Contains("unavailable", StringComparison.OrdinalIgnoreCase))) return "PartialWithWarnings";
        return "Complete";
    }

    private static CommercialSalesFact[] Deduplicate(IEnumerable<CommercialSalesFact> facts)
    {
        var result = new List<CommercialSalesFact>();
        foreach (var group in facts.GroupBy(f => $"{f.EconomicTransactionId:D}|{f.SourceLineId:D}|{f.CurrencyCode}", StringComparer.Ordinal))
        {
            var first = group.First();
            if (group.Any(f => f.NetAmount != first.NetAmount || f.CurrencyCode != first.CurrencyCode))
                throw new AnalysisException("analysis.sales_duplicate_identity_conflict", "The source returned conflicting amounts for one commercial identity; publication is not safe.");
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
            metrics.Add(new("sales_returns", "مرتجعات وتصحيحات المبيعات", currency, -c.Where(f => f.IsReturn).Sum(f => f.NetAmount), c.Where(f => f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_discount_total", "خصومات المبيعات", currency, c.Sum(f => f.DiscountAmount), c.Length));
        }
        return metrics;
    }

    private static SalesAnalysisCurrencySummaryDto[] BuildCurrencySummaries(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous)
        => current.Concat(previous).Select(f => f.CurrencyCode).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).Select(currency =>
        {
            var currentNet = current.Where(f => f.CurrencyCode == currency).Sum(f => f.NetAmount);
            var previousNet = previous.Where(f => f.CurrencyCode == currency).Sum(f => f.NetAmount);
            var change = currentNet - previousNet;
            return new SalesAnalysisCurrencySummaryDto(currency, currentNet, previousNet, -current.Where(f => f.CurrencyCode == currency && f.IsReturn).Sum(f => f.NetAmount), change, previousNet > 0m ? change / previousNet * 100m : null);
        }).ToArray();

    private static SalesAnalysisDimensionDto[] BuildDimensions(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous)
    {
        var result = new List<SalesAnalysisDimensionDto>();
        Add("channel", current, previous, f => f.Channel);
        Add("customer", current, previous, f => f.PartyId is null ? "unattributed-customer" : $"party:{f.PartyId:D}");
        Add("product", current, previous, f => f.ProductVariantId is null ? "unattributed-product" : $"product:{f.ProductVariantId:D}");
        Add("branch", current, previous, f => f.BranchId is null ? "branchless" : $"branch:{f.BranchId:D}");
        return result.OrderBy(x => x.Dimension, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal).ThenBy(x => x.Identity, StringComparer.Ordinal).ToArray();

        void Add(string dimension, IReadOnlyList<CommercialSalesFact> now, IReadOnlyList<CommercialSalesFact> before, Func<CommercialSalesFact, string> key)
        {
            foreach (var group in now.Concat(before).GroupBy(f => (Identity: key(f), f.CurrencyCode)))
            {
                var currentGroup = now.Where(f => key(f) == group.Key.Identity && f.CurrencyCode == group.Key.CurrencyCode).ToArray();
                var previousGroup = before.Where(f => key(f) == group.Key.Identity && f.CurrencyCode == group.Key.CurrencyCode).ToArray();
                result.Add(new(dimension, group.Key.Identity, group.Key.CurrencyCode, currentGroup.Sum(f => f.NetAmount), previousGroup.Sum(f => f.NetAmount), currentGroup.Sum(f => f.NetAmount) - previousGroup.Sum(f => f.NetAmount), currentGroup.Select(f => f.SourceDocumentId).Distinct().LongCount(), previousGroup.Select(f => f.SourceDocumentId).Distinct().LongCount(), "Complete"));
            }
        }
    }

    private static List<AnalysisEvidenceDto> BuildEvidence(IReadOnlyList<CommercialSalesFact> facts, HashSet<string> mandatory, out Dictionary<string, AnalysisEvidenceDto> index)
    {
        index = new(StringComparer.Ordinal); var unique = facts.GroupBy(EvidenceIdentity, StringComparer.Ordinal).Select(g => g.First()).ToArray();
        var ordered = unique.Where(f => mandatory.Contains(EvidenceIdentity(f))).OrderBy(EvidenceIdentity, StringComparer.Ordinal)
            .Concat(unique.Where(f => !mandatory.Contains(EvidenceIdentity(f))).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal)).Take(EvidenceLimit);
        var result = new List<AnalysisEvidenceDto>();
        foreach (var fact in ordered) { var item = Evidence(fact); result.Add(item); index[EvidenceIdentity(fact)] = item; }
        return result;
    }

    private static List<AnalysisRecommendationDto> BuildRecommendations(IReadOnlyList<CommercialSalesFact> facts, Dictionary<string, AnalysisEvidenceDto> evidence)
    {
        var result = new List<AnalysisRecommendationDto>();
        foreach (var fact in facts.Where(f => f.IsReturn).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).Take(3))
        {
            var key = EvidenceIdentity(fact); if (!evidence.ContainsKey(key)) continue;
            result.Add(new(StableRecommendationId(key), "RETURN_REVIEW", "Open", "Medium", null, "Review the completed return against its source sale; this is an evidence-backed observation, not a causal conclusion.", 1, null, fact.SourceReference, fact.CurrencyCode, Math.Abs(fact.NetAmount), 1, "High", "Complete", [key], "Review completed return against its source sale."));
        }
        return result;
    }

    private static AnalysisEvidenceDto Evidence(CommercialSalesFact f) => new(f.IsReturn ? "sales_return" : "commercial_sale", EvidenceIdentity(f), f.SaleDate, f.CurrencyCode, f.NetAmount, $"{f.Channel} completed commercial fact {f.SourceReference}.", f.PartyId, null, f.SourceLineId ?? f.SourceDocumentId, f.SourceType, f.IsReturn ? "Credit" : "Debit", 1, f.GrossAmount, f.CurrencyCode, "Completed commercial sale fact.");
    private static string EvidenceIdentity(CommercialSalesFact f) => $"{f.SourceType}|{(f.SourceLineId ?? f.SourceDocumentId):D}";
    private static Guid StableRecommendationId(string identity)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"sales-intelligence|RETURN_REVIEW|{identity}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
    private static AnalysisSourceMetadataDto ToDto(CommercialSalesReadMetadata metadata) => new(metadata.SourceId, metadata.SessionId, metadata.StartedAtUtc, metadata.KnownAtUtc, metadata.ExpiresAtUtc, metadata.IsolationLevel, metadata.ReadOnly, metadata.DurableChangeMarker, metadata.PopulationBoundaryProven, metadata.WatermarkAvailable);
    private sealed record ReadResult(IReadOnlyList<CommercialSalesFact> Facts, IReadOnlyList<string> Warnings, IReadOnlyList<SalesAnalysisCoverageDto> Coverage, IReadOnlyList<AnalysisSourceMetadataDto> Metadata);
}
