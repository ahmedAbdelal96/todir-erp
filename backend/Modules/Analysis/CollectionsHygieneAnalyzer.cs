using Shared.Contracts.Analysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class CollectionsHygieneAnalyzer(ICollectionsAnalysisReadCapability source, ILogger<CollectionsHygieneAnalyzer>? logger = null)
{
    private const int DefinitionVersion = 2;
    private const decimal HighOverdueBalanceThreshold = 1000m;
    private const int EvidenceSampleLimit = 500;
    private const int DatasetSafetyLimit = 100_000;

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        var perfLogger = logger ?? NullLogger<CollectionsHygieneAnalyzer>.Instance;
        var asOfDate = request.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var cutoff = request.DueBefore ?? asOfDate;
        var sourceStartedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "source-extraction-started", claim.RunId, sourceStartedAt);

        var facts = new List<CollectionsAnalysisFact>();
        var warnings = new List<string> { "analysis.source_current_only", "analysis.cash_metrics_unsupported" };
        string? cursor = null;
        var watermark = string.Empty;
        do
        {
            var page = await source.ListReceivableFactsAsync(tenantId,
                new(request.LegalEntityId, request.BranchId, request.PartyIds, request.AsOfDate, Math.Clamp(request.PageSize ?? 200, 1, 500), cutoff, cursor), ct);
            facts.AddRange(page.Items);
            warnings.AddRange(page.Warnings);
            watermark = page.SourceWatermark;
            cursor = page.NextCursor;
            if (facts.Count > DatasetSafetyLimit)
                throw new AnalysisException("analysis.dataset_limit_reached", "The analysis dataset exceeded the safe publication limit.");
        } while (cursor is not null);

        var sourceCompletedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "source-extraction-completed", claim.RunId, sourceCompletedAt);
        var calculationStartedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "calculation-started", claim.RunId, calculationStartedAt);

        if (facts.Count == 0) warnings.Add("analysis.no_open_receivables");
        if (facts.Count > EvidenceSampleLimit) warnings.Add("analysis.evidence_sampled");
        if (facts.Any(fact => fact.PartyDisplayName is null)) warnings.Add("analysis.party_identity_unavailable");

        var dataQuality = facts.Count > EvidenceSampleLimit ? "Sampled" : "Complete";
        var metrics = BuildMetrics(facts, cutoff);
        var parties = facts
            .GroupBy(x => new { x.PartyId, x.BaseCurrency })
            .Select(group => new AnalysisPartySummaryDto(
                group.First().PartyDisplayName ?? "عميل غير مُسمى",
                group.Key.BaseCurrency,
                SignedSum(group),
                SignedSum(group.Where(x => x.DueDate < cutoff)),
                group.LongCount(),
                group.LongCount(x => x.Status == "PartiallySettled" && x.Polarity == "Debit"),
                group.Key.PartyId,
                dataQuality))
            .OrderByDescending(x => Math.Abs(x.OpenAmount))
            .ToArray();

        var evidence = facts
            .OrderByDescending(x => Math.Abs(SignedAmount(x)))
            .Take(EvidenceSampleLimit)
            .Select(x => ToEvidence(x, cutoff))
            .ToArray();

        var recommendations = new List<AnalysisRecommendationDto>();
        foreach (var item in facts.Where(x => x.Polarity == "Debit" && x.DueDate < cutoff && x.OpenBaseAmount >= HighOverdueBalanceThreshold)
                     .OrderByDescending(x => x.OpenBaseAmount).Take(100))
        {
            recommendations.Add(new(
                Guid.CreateVersion7(),
                "OVERDUE_HIGH_BALANCE",
                "Open",
                "High",
                item.PartyDisplayName ?? "عميل غير مُسمى",
                $"الرصيد المتأخر {item.OpenBaseAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {item.BaseCurrency} تجاوز حد المراجعة المحدد؛ راجع مستند المصدر قبل اتخاذ إجراء تحصيلي.",
                1,
                item.PartyId,
                item.SourceDisplayNumber ?? item.SourceReference,
                item.BaseCurrency,
                item.OpenBaseAmount,
                1,
                "High",
                dataQuality,
                [item.SourceDisplayNumber ?? item.SourceReference]));
        }

        foreach (var item in facts.Where(x => x.Polarity == "Debit" && x.Status == "PartiallySettled" && x.OpenBaseAmount > 0)
                     .OrderByDescending(x => x.OpenBaseAmount).Take(100))
        {
            recommendations.Add(new(
                Guid.CreateVersion7(),
                "PARTIAL_SETTLEMENT_FOLLOW_UP",
                "Open",
                "Medium",
                item.PartyDisplayName ?? "عميل غير مُسمى",
                $"تبقى رصيد قدره {item.OpenBaseAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {item.BaseCurrency} بعد تسوية جزئية؛ راجع حركة التسوية ومستند المصدر.",
                1,
                item.PartyId,
                item.SourceDisplayNumber ?? item.SourceReference,
                item.BaseCurrency,
                item.OpenBaseAmount,
                1,
                "High",
                dataQuality,
                [item.SourceDisplayNumber ?? item.SourceReference]));
        }

        var result = new AnalysisResultDto(claim.RunId, "collections-hygiene", DefinitionVersion, cutoff, metrics, parties, warnings.Distinct().ToArray(), watermark, DateTimeOffset.UtcNow);
        AnalysisPerformanceLog.Phase(perfLogger, "calculation-completed", claim.RunId, DateTimeOffset.UtcNow);
        return new(result, evidence, recommendations);
    }

    private static List<AnalysisMetricDto> BuildMetrics(IReadOnlyList<CollectionsAnalysisFact> facts, DateOnly cutoff)
    {
        var metrics = new List<AnalysisMetricDto>();
        AddMetric(metrics, "open_balance", "إجمالي الرصيد المفتوح", facts, _ => true);
        AddMetric(metrics, "due_balance", "الرصيد المستحق حتى تاريخ التحليل", facts, item => item.DueDate <= cutoff);
        AddMetric(metrics, "overdue_balance", "الرصيد المتأخر", facts, item => item.DueDate < cutoff);
        AddMetric(metrics, "available_credit", "الأرصدة الدائنة المتاحة", facts, item => item.Polarity == "Credit", signed: false);
        return metrics;
    }

    private static void AddMetric(List<AnalysisMetricDto> metrics, string code, string label, IReadOnlyList<CollectionsAnalysisFact> facts, Func<CollectionsAnalysisFact, bool> predicate, bool signed = true)
    {
        foreach (var group in facts.Where(predicate).GroupBy(x => x.BaseCurrency, StringComparer.Ordinal))
            metrics.Add(new(code, label, group.Key, signed ? SignedSum(group) : group.Sum(x => x.OpenBaseAmount), group.LongCount()));
    }

    private static decimal SignedSum(IEnumerable<CollectionsAnalysisFact> facts) => facts.Sum(SignedAmount);

    private static decimal SignedAmount(CollectionsAnalysisFact fact) => fact.Polarity == "Credit" ? -fact.OpenBaseAmount : fact.OpenBaseAmount;

    private static AnalysisEvidenceDto ToEvidence(CollectionsAnalysisFact fact, DateOnly cutoff)
    {
        var isCredit = fact.Polarity == "Credit";
        var isOverdue = fact.DueDate < cutoff;
        var type = isCredit ? "available_credit" : isOverdue ? "overdue_receivable" : "open_receivable";
        var explanation = isCredit
            ? "رصيد دائن متاح للتوزيع؛ لا يُعرض كتحصيل نقدي مؤكد."
            : isOverdue
                ? "ذمة مدينة مفتوحة تجاوزت تاريخ الاستحقاق وتحتاج إلى مراجعة تحصيلية."
                : "ذمة مدينة مفتوحة ضمن نطاق التحليل الحالي.";
        return new(type, fact.SourceDisplayNumber ?? fact.SourceReference, fact.DueDate, fact.BaseCurrency, isCredit ? fact.OpenBaseAmount : SignedAmount(fact), explanation,
            fact.PartyId, fact.PartyDisplayName, fact.SourceItemId, fact.SourceType, fact.Polarity, fact.SourceVersion,
            fact.OpenTransactionAmount, fact.TransactionCurrency);
    }
}
