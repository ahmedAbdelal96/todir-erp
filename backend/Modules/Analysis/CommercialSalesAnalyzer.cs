using Microsoft.Extensions.Configuration;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

/// <summary>Combines owner facts without allowing invoice/POS lineage to create a second sale.</summary>
public sealed class CommercialSalesAnalyzer(IEnumerable<ICommercialSalesAnalysisReadCapability> sources, IConfiguration configuration)
{
    public const string Code = "sales-intelligence";
    public const int DefinitionVersion = 1;
    private const int EvidenceLimit = 500;

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        var cutoff = request.ToDate ?? request.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var from = request.FromDate ?? new DateOnly(cutoff.Year, cutoff.Month, 1);
        if (from > cutoff) throw new AnalysisException("analysis.sales_period_invalid", "The sales period is invalid.");
        var previousTo = from.AddDays(-1);
        var previousFrom = new DateOnly(previousTo.Year, previousTo.Month, 1);
        var current = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, from, cutoff, request.PageSize ?? 500, ct);
        var previous = await ReadFactsAsync(tenantId, request.LegalEntityId, request.BranchId, previousFrom, previousTo, request.PageSize ?? 500, ct);
        var currentWarnings = current.Warnings.ToList();
        var previousWarnings = previous.Warnings.ToList();
        var currentFacts = Deduplicate(current.Facts, currentWarnings);
        var previousFacts = Deduplicate(previous.Facts, previousWarnings);
        var warnings = currentWarnings.Concat(previousWarnings).Distinct(StringComparer.Ordinal).ToList();
        var registeredSources = sources.ToArray();
        if (registeredSources.Length == 0) throw new AnalysisException("analysis.source_unavailable", "No commercial sales owner capability is registered.");

        var metrics = BuildMetrics(currentFacts, previousFacts);
        var channels = currentFacts.GroupBy(f => (f.Channel, f.CurrencyCode))
            .Select(g => new SalesAnalysisChannelDto(g.Key.Channel, g.Key.CurrencyCode, g.Sum(f => f.NetAmount), g.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount(), -g.Where(f => f.IsReturn).Sum(f => f.NetAmount), g.Sum(f => f.DiscountAmount)))
            .OrderBy(x => x.Channel, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal).ToArray();
        var coverage = current.Coverage.Concat(previous.Coverage).GroupBy(x => x.Source, StringComparer.Ordinal)
            .Select(g => new SalesAnalysisCoverageDto(g.Key, g.Sum(x => x.Documents), g.Sum(x => x.Lines), g.All(x => x.Complete) ? "Complete" : "Incomplete", g.SelectMany(x => x.Warnings).Distinct(StringComparer.Ordinal).ToArray())).ToArray();
        var currentNet = Net(currentFacts, "EGP");
        var previousNet = Net(previousFacts, "EGP");
        var change = currentNet - previousNet;
        decimal? percent = previousNet == 0m ? null : change / Math.Abs(previousNet) * 100m;
        var suppressed = new List<string> { "sales.payment_mix_revenue", "sales.causation", "sales.unapproved_operational_policy" };
        if (currentFacts.Concat(previousFacts).Any(f => f.Channel == "UnknownLegacyOrigin")) warnings.Add("analysis.sales_unknown_legacy_origin_included");
        if (currentFacts.Concat(previousFacts).Any(f => f.SourceType == "invoice" && f.IsReturn && f.RelatedSourceReference is null)) warnings.Add("analysis.sales_correction_lineage_not_ready");
        var candidates = currentFacts.Where(f => f.IsReturn).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).Take(3).ToArray();
        var evidence = BuildEvidence(currentFacts, candidates.Select(EvidenceIdentity).ToHashSet(StringComparer.Ordinal), out var evidenceIndex);
        var recommendations = configuration.GetValue("TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED", false)
            ? BuildRecommendations(candidates, evidenceIndex)
            : [];
        if (recommendations.Count == 0) warnings.Add("analysis.sales_recommendations_suppressed_pending_policy_approval");
        var details = new SalesAnalysisDetailsDto(channels, coverage, suppressed, currentNet, previousNet, currentFacts.Where(f => f.IsReturn && f.CurrencyCode == "EGP").Sum(f => -f.NetAmount), change, percent);
        var result = new AnalysisResultDto(claim.RunId, Code, DefinitionVersion, cutoff, metrics, [], warnings.Distinct().ToArray(), string.Join(";", current.Watermarks.Concat(previous.Watermarks).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)), DateTimeOffset.UtcNow, details);
        return new(result, evidence, recommendations);
    }

    private async Task<ReadResult> ReadFactsAsync(TenantId tenantId, Guid entityId, Guid? branchId, DateOnly from, DateOnly to, int limit, CancellationToken ct)
    {
        var facts = new List<CommercialSalesFact>(); var warnings = new List<string>(); var coverage = new List<Coverage>(); var watermarks = new List<string>();
        foreach (var source in sources.ToArray())
        {
            var sourceFacts = new List<CommercialSalesFact>(); var sourceWarnings = new List<string>();
            await using var session = await source.BeginReadSessionAsync(tenantId, new(entityId, branchId, from, to, Math.Clamp(limit, 1, 500)), ct);
            watermarks.Add(session.SourceWatermark);
            string? cursor = null; var complete = false;
            do
            {
                var page = await session.ReadPageAsync(cursor, ct);
                if (page.Items.Any(f => !f.SourceComplete)) sourceWarnings.Add("analysis.sales_source_fact_incomplete");
                if (!page.Complete && page.NextCursor is null) throw new AnalysisException("analysis.sales_page_incomplete", "A commercial sales source returned an incomplete page without a continuation cursor.");
                if (page.Complete && page.NextCursor is not null) throw new AnalysisException("analysis.sales_page_cursor_invalid", "A commercial sales source returned a complete page with a continuation cursor.");
                sourceFacts.AddRange(page.Items); sourceWarnings.AddRange(page.Warnings); cursor = page.NextCursor; complete = page.Complete;
                if (sourceFacts.Count > 100_000) throw new AnalysisException("analysis.sales_population_limit", "The commercial sales population exceeded the bounded analysis limit.");
            } while (!complete);
            facts.AddRange(sourceFacts); warnings.AddRange(sourceWarnings);
            coverage.Add(new(source.GetType().Name, sourceFacts.Select(x => x.SourceDocumentId).Distinct().LongCount(), sourceFacts.Count, complete, sourceWarnings));
        }
        return new(facts, warnings, coverage, watermarks);
    }

    private static CommercialSalesFact[] Deduplicate(IEnumerable<CommercialSalesFact> facts, List<string> warnings)
    {
        var result = new List<CommercialSalesFact>();
        foreach (var group in facts.GroupBy(f => $"{f.EconomicTransactionId:D}|{f.SourceLineId:D}|{f.CurrencyCode}", StringComparer.Ordinal))
        {
            var first = group.First();
            if (group.Any(f => f.NetAmount != first.NetAmount || f.CurrencyCode != first.CurrencyCode))
            {
                warnings.Add("analysis.sales_duplicate_identity_mismatch_suppressed");
                continue;
            }
            result.Add(group.OrderBy(f => f.SourceType == "invoice" ? 1 : 0).ThenBy(f => f.SourceDocumentId).First());
        }
        return result.OrderBy(f => f.SaleDate).ThenBy(f => f.SourceType, StringComparer.Ordinal).ThenBy(f => f.SourceDocumentId).ThenBy(f => f.SourceLineId).ToArray();
    }

    private static List<AnalysisMetricDto> BuildMetrics(IReadOnlyList<CommercialSalesFact> current, IReadOnlyList<CommercialSalesFact> previous)
    {
        var metrics = new List<AnalysisMetricDto>();
        foreach (var group in current.Concat(previous).GroupBy(f => f.CurrencyCode, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var c = current.Where(f => f.CurrencyCode == group.Key).ToArray(); var p = previous.Where(f => f.CurrencyCode == group.Key).ToArray();
            metrics.Add(new("sales_net_total", "صافي المبيعات التجارية", group.Key, c.Sum(f => f.NetAmount), c.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_previous_net_total", "صافي المبيعات التجارية للفترة السابقة", group.Key, p.Sum(f => f.NetAmount), p.Where(f => !f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_returns", "مرتجعات وتصحيحات المبيعات", group.Key, -c.Where(f => f.IsReturn).Sum(f => f.NetAmount), c.Where(f => f.IsReturn).Select(f => f.SourceDocumentId).Distinct().LongCount()));
            metrics.Add(new("sales_discount_total", "خصومات المبيعات", group.Key, c.Sum(f => f.DiscountAmount), c.Length));
        }
        return metrics;
    }

    private static decimal Net(IEnumerable<CommercialSalesFact> facts, string currency) => facts.Where(f => f.CurrencyCode == currency).Sum(f => f.NetAmount);

    private static List<AnalysisEvidenceDto> BuildEvidence(IReadOnlyList<CommercialSalesFact> facts, HashSet<string> mandatory, out Dictionary<string, AnalysisEvidenceDto> index)
    {
        index = new(StringComparer.Ordinal); var unique = facts.GroupBy(EvidenceIdentity, StringComparer.Ordinal).Select(g => g.First()).ToArray();
        var ordered = unique.Where(f => mandatory.Contains(EvidenceIdentity(f))).OrderBy(EvidenceIdentity, StringComparer.Ordinal)
            .Concat(unique.Where(f => !mandatory.Contains(EvidenceIdentity(f))).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal))
            .Take(EvidenceLimit);
        var result = new List<AnalysisEvidenceDto>();
        foreach (var fact in ordered)
        {
            var item = Evidence(fact); result.Add(item); index[EvidenceIdentity(fact)] = item;
        }
        return result;
    }

    private static List<AnalysisRecommendationDto> BuildRecommendations(IReadOnlyList<CommercialSalesFact> facts, Dictionary<string, AnalysisEvidenceDto> evidence)
    {
        var returns = facts.Where(f => f.IsReturn).OrderByDescending(f => Math.Abs(f.NetAmount)).ThenBy(EvidenceIdentity, StringComparer.Ordinal).ToArray();
        var result = new List<AnalysisRecommendationDto>();
        foreach (var fact in returns.Take(3))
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
    private sealed record ReadResult(IReadOnlyList<CommercialSalesFact> Facts, IReadOnlyList<string> Warnings, IReadOnlyList<Coverage> Coverage, IReadOnlyList<string> Watermarks);
    private sealed record Coverage(string Source, long Documents, long Lines, bool Complete, IReadOnlyList<string> Warnings);
}
