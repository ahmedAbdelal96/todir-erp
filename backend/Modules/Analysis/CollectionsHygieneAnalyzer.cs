using Shared.Contracts.Analysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class CollectionsHygieneAnalyzer(ICollectionsAnalysisReadCapability source, ILogger<CollectionsHygieneAnalyzer>? logger = null)
{
    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        var perfLogger = logger ?? NullLogger<CollectionsHygieneAnalyzer>.Instance;
        var sourceStartedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "source-extraction-started", claim.RunId, sourceStartedAt);
        var cutoff = request.DueBefore ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var facts = new List<CollectionsAnalysisFact>(); var warnings = new List<string>(); string? cursor = null; var watermark = "";
        do
        {
            var page = await source.ListReceivableFactsAsync(tenantId, new(request.LegalEntityId, request.BranchId, request.PartyIds, request.AsOfDate, Math.Clamp(request.PageSize ?? 200, 1, 500), cutoff, cursor), ct);
            facts.AddRange(page.Items); warnings.AddRange(page.Warnings); watermark = page.SourceWatermark; cursor = page.NextCursor;
            if (facts.Count > 100_000) { warnings.Add("analysis.dataset_limit_reached"); break; }
        } while (cursor is not null);

        var sourceCompletedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "source-extraction-completed", claim.RunId, sourceCompletedAt);
        var calculationStartedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "calculation-started", claim.RunId, calculationStartedAt);
        var metrics = facts.GroupBy(x => x.BaseCurrency, StringComparer.Ordinal).Select(g => new AnalysisMetricDto("open_balance", "الرصيد المفتوح", g.Key, g.Sum(x => x.OpenBaseAmount), g.LongCount())).Concat(
            facts.Where(x => x.DueDate < cutoff).GroupBy(x => x.BaseCurrency, StringComparer.Ordinal).Select(g => new AnalysisMetricDto("overdue_balance", "الرصيد المتأخر", g.Key, g.Sum(x => x.OpenBaseAmount), g.LongCount()))).ToArray();
        var parties = facts.GroupBy(x => new { x.PartyId, x.BaseCurrency }).Select((g, index) => new AnalysisPartySummaryDto($"عميل {index + 1}", g.Key.BaseCurrency, g.Sum(x => x.OpenBaseAmount), g.Where(x => x.DueDate < cutoff).Sum(x => x.OpenBaseAmount), g.LongCount(), g.LongCount(x => x.Status == "PartiallySettled"))).OrderByDescending(x => x.OpenAmount).ToArray();
        var evidence = facts.OrderByDescending(x => x.OpenBaseAmount).Take(500).Select(x => new AnalysisEvidenceDto(x.DueDate < cutoff ? "overdue" : "open_item", x.SourceDisplayNumber ?? x.SourceReference, x.DueDate, x.BaseCurrency, x.OpenBaseAmount, x.DueDate < cutoff ? "استحقاق متأخر يحتاج إلى مراجعة تحصيلية" : "رصيد مفتوح ضمن نطاق التحليل")).ToArray();
        var recommendations = new List<AnalysisRecommendationDto>();
        foreach (var item in facts.Where(x => x.DueDate < cutoff && x.OpenBaseAmount >= 1000).OrderByDescending(x => x.OpenBaseAmount).Take(100))
            recommendations.Add(new(Guid.CreateVersion7(), "OVERDUE_HIGH_BALANCE", "Open", "High", $"عميل {Array.IndexOf(facts.Select(f => f.PartyId).Distinct().ToArray(), item.PartyId) + 1}", "راجع هذا الرصيد المتأخر مع مستند المصدر قبل اتخاذ إجراء تحصيلي.", 1));
        foreach (var item in facts.Where(x => x.Status == "PartiallySettled" && x.OpenBaseAmount > 0).Take(100))
            recommendations.Add(new(Guid.CreateVersion7(), "PARTIAL_SETTLEMENT_FOLLOW_UP", "Open", "Medium", $"عميل {Array.IndexOf(facts.Select(f => f.PartyId).Distinct().ToArray(), item.PartyId) + 1}", "يوجد تسديد جزئي ورصيد متبقٍ؛ راجع حالة التسوية.", 1));
        if (facts.Count == 0) warnings.Add("analysis.no_open_receivables");
        var result = new AnalysisResultDto(claim.RunId, "collections-hygiene", 1, cutoff, metrics, parties, warnings.Distinct().ToArray(), watermark, DateTimeOffset.UtcNow);
        AnalysisPerformanceLog.Phase(perfLogger, "calculation-completed", claim.RunId, DateTimeOffset.UtcNow);
        return new(result, evidence, recommendations);
    }
}
