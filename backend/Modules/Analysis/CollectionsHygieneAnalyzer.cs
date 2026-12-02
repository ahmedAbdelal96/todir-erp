using Shared.Contracts.Analysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class CollectionsHygieneAnalyzer(ICollectionsAnalysisReadCapability source, ILogger<CollectionsHygieneAnalyzer>? logger = null)
{
    private const int DefinitionVersion = 3;
    private const decimal HighOverdueBalanceThreshold = 1000m;
    private const int EvidenceSampleLimit = 500;
    private const int RecommendationLimit = 100;
    private const int DatasetSafetyLimit = 100_000;

    public async Task<AnalysisWorkResult> AnalyzeAsync(TenantId tenantId, AnalysisJobClaim claim, CreateAnalysisRunRequest request, CancellationToken ct)
    {
        var perfLogger = logger ?? NullLogger<CollectionsHygieneAnalyzer>.Instance;
        var asOfDate = request.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var cutoff = request.DueBefore ?? asOfDate;
        var sourceStartedAt = DateTimeOffset.UtcNow;
        AnalysisPerformanceLog.Phase(perfLogger, "source-extraction-started", claim.RunId, sourceStartedAt);

        var query = new CollectionsAnalysisQuery(claim.LegalEntityId, request.BranchId, request.PartyIds, request.AsOfDate, Math.Clamp(request.PageSize ?? 200, 1, 500), cutoff, null);
        var facts = new List<CollectionsAnalysisFact>();
        var warnings = new List<string> { "analysis.source_current_only", "analysis.cash_metrics_unsupported" };
        string? cursor = null;
        string watermark;
        var sourceComplete = false;

        await using (var extraction = await source.BeginReadSessionAsync(tenantId, query, ct))
        {
            watermark = extraction.SourceWatermark;
            do
            {
                var page = await extraction.ReadPageAsync(cursor, ct);
                facts.AddRange(page.Items);
                warnings.AddRange(page.Warnings);
                watermark = page.SourceWatermark;
                cursor = page.NextCursor;
                sourceComplete = page.Complete;
                if (facts.Count > DatasetSafetyLimit)
                    throw new AnalysisException("analysis.dataset_limit_reached", "The analysis dataset exceeded the safe publication limit.");
            } while (cursor is not null);

            if (!sourceComplete) throw new AnalysisException("analysis.source_incomplete", "The source did not confirm a complete snapshot before publication.");

            if (facts.Count > 0)
            {
                var identity = await extraction.ReadVisiblePartyDisplayNamesAsync(facts.Select(fact => fact.PartyId).Distinct().ToArray(), ct);
                facts = facts.Select(fact => identity.Names.TryGetValue(fact.PartyId, out var name)
                    ? fact with { PartyDisplayName = name }
                    : fact).ToList();
                watermark = $"{watermark};directory-read-at:{identity.ReadAt:O}";
            }
        }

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
            .Select(group =>
            {
                var groupFacts = group.ToArray();
                var signedNetOpen = SignedSum(groupFacts);
                var signedNetDue = SignedSum(groupFacts.Where(x => x.DueDate <= cutoff));
                return new AnalysisPartySummaryDto(
                    groupFacts[0].PartyDisplayName ?? "عميل غير مُسمى",
                    group.Key.BaseCurrency,
                    signedNetOpen,
                    SignedSum(groupFacts.Where(x => x.DueDate < cutoff)),
                    groupFacts.LongLength,
                    groupFacts.LongCount(x => x.Status == "PartiallySettled" && x.Polarity == "Debit"),
                    group.Key.PartyId,
                    dataQuality,
                    groupFacts.Where(x => x.Polarity == "Debit").Sum(x => x.OpenBaseAmount),
                    groupFacts.Where(x => x.Polarity == "Debit" && x.DueDate <= cutoff).Sum(x => x.OpenBaseAmount),
                    groupFacts.Where(x => x.Polarity == "Debit" && x.DueDate < cutoff).Sum(x => x.OpenBaseAmount),
                    groupFacts.Where(x => x.Polarity == "Credit").Sum(x => x.OpenBaseAmount),
                    signedNetOpen,
                    signedNetDue);
            })
            .OrderByDescending(x => Math.Abs(x.SignedNetOpenAmount))
            .ToArray();

        var overdueRecommendationFacts = SelectRecommendations(facts.Where(x =>
            x.Polarity == "Debit" && x.DueDate < cutoff && x.OpenBaseAmount >= HighOverdueBalanceThreshold));
        var partialRecommendationFacts = SelectRecommendations(facts.Where(x =>
            x.Polarity == "Debit" && x.Status == "PartiallySettled" && x.OpenBaseAmount > 0));
        var recommendationFacts = overdueRecommendationFacts.Concat(partialRecommendationFacts).ToArray();

        // Recommendation selection is rule-local. Reserving evidence from this exact selection prevents a
        // skewed high-value rule from displacing lower-value items selected by another approved rule.
        var mandatoryEvidence = recommendationFacts
            .Select(fact => (Fact: fact, Identity: CollectionsAnalysisEvidenceIdentity.For(fact.SourceType, fact.SourceItemId)))
            .GroupBy(item => item.Identity, StringComparer.Ordinal)
            .Select(group => group.First().Fact)
            .ToArray();
        var usedEvidenceKeys = mandatoryEvidence
            .Select(EvidenceKey)
            .ToHashSet(StringComparer.Ordinal);
        var sampledEvidence = new List<CollectionsAnalysisFact>(Math.Max(0, EvidenceSampleLimit - mandatoryEvidence.Length));
        foreach (var fact in facts.OrderByDescending(x => Math.Abs(SignedAmount(x))).ThenBy(EvidenceKey, StringComparer.Ordinal))
        {
            if (sampledEvidence.Count >= EvidenceSampleLimit - mandatoryEvidence.Length) break;
            if (usedEvidenceKeys.Add(EvidenceKey(fact))) sampledEvidence.Add(fact);
        }
        var evidenceFacts = mandatoryEvidence.Concat(sampledEvidence).Take(EvidenceSampleLimit).ToArray();
        var evidence = evidenceFacts.Select(x => ToEvidence(x, cutoff)).ToArray();

        var recommendations = new List<AnalysisRecommendationDto>();
        foreach (var item in overdueRecommendationFacts)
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
                [CollectionsAnalysisEvidenceIdentity.For(item.SourceType, item.SourceItemId)],
                $"Overdue balance of {item.OpenBaseAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {item.BaseCurrency} exceeded the review threshold; review the source document before taking a collection action."));
        }

        foreach (var item in partialRecommendationFacts)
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
                [CollectionsAnalysisEvidenceIdentity.For(item.SourceType, item.SourceItemId)],
                $"A remaining balance of {item.OpenBaseAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {item.BaseCurrency} remains after a partial settlement; review the settlement activity and source document."));
        }

        var result = new AnalysisResultDto(claim.RunId, "collections-hygiene", DefinitionVersion, cutoff, metrics, parties, warnings.Distinct().ToArray(), watermark, DateTimeOffset.UtcNow);
        AnalysisPerformanceLog.Phase(perfLogger, "calculation-completed", claim.RunId, DateTimeOffset.UtcNow);
        return new(result, evidence, recommendations);
    }

    private static CollectionsAnalysisFact[] SelectRecommendations(IEnumerable<CollectionsAnalysisFact> candidates)
        => candidates
            .OrderByDescending(x => x.OpenBaseAmount)
            .ThenBy(x => x.SourceType, StringComparer.Ordinal)
            .ThenBy(x => x.SourceItemId)
            .Take(RecommendationLimit)
            .ToArray();

    private static string EvidenceKey(CollectionsAnalysisFact fact)
        => CollectionsAnalysisEvidenceIdentity.For(fact.SourceType, fact.SourceItemId);

    private static List<AnalysisMetricDto> BuildMetrics(IReadOnlyList<CollectionsAnalysisFact> facts, DateOnly cutoff)
    {
        var metrics = new List<AnalysisMetricDto>();
        foreach (var currency in facts.Select(x => x.BaseCurrency).Distinct(StringComparer.Ordinal))
        {
            var group = facts.Where(x => string.Equals(x.BaseCurrency, currency, StringComparison.Ordinal)).ToArray();
            AddMetric(metrics, "gross_open_debit", "إجمالي المديونيات المفتوحة", currency, group.Where(x => x.Polarity == "Debit"));
            AddMetric(metrics, "gross_due_debit", "المديونيات المستحقة", currency, group.Where(x => x.Polarity == "Debit" && x.DueDate <= cutoff));
            AddMetric(metrics, "gross_overdue_debit", "المديونيات المتأخرة", currency, group.Where(x => x.Polarity == "Debit" && x.DueDate < cutoff));
            AddMetric(metrics, "open_credit_balance", "الأرصدة الدائنة المفتوحة", currency, group.Where(x => x.Polarity == "Credit"));
            AddMetric(metrics, "signed_net_open_position", "صافي الرصيد المفتوح", currency, group);
            AddMetric(metrics, "signed_net_due_position", "صافي الرصيد المستحق", currency, group.Where(x => x.DueDate <= cutoff));
        }
        return metrics;
    }

    private static void AddMetric(List<AnalysisMetricDto> metrics, string code, string label, string currency, IEnumerable<CollectionsAnalysisFact> facts)
    {
        var values = facts.ToArray();
        metrics.Add(new(code, label, currency, values.Sum(SignedAmountForMetric(code)), values.LongLength));
    }

    private static Func<CollectionsAnalysisFact, decimal> SignedAmountForMetric(string code) => code switch
    {
        "gross_open_debit" or "gross_due_debit" or "gross_overdue_debit" or "open_credit_balance" => fact => fact.OpenBaseAmount,
        _ => SignedAmount
    };

    private static decimal SignedSum(IEnumerable<CollectionsAnalysisFact> facts) => facts.Sum(SignedAmount);

    private static decimal SignedAmount(CollectionsAnalysisFact fact) => fact.Polarity == "Credit" ? -fact.OpenBaseAmount : fact.OpenBaseAmount;

    private static AnalysisEvidenceDto ToEvidence(CollectionsAnalysisFact fact, DateOnly cutoff)
    {
        var isCredit = fact.Polarity == "Credit";
        var isOverdue = fact.DueDate < cutoff;
        var type = isCredit ? "available_credit" : isOverdue ? "overdue_receivable" : "open_receivable";
        var explanation = isCredit
            ? "رصيد دائن مفتوح؛ لا يُعرض كتحصيل نقدي مؤكد ولا يُطبّق تلقائياً على مستند بعينه."
            : isOverdue
                ? "ذمة مدينة مفتوحة تجاوزت تاريخ الاستحقاق وتحتاج إلى مراجعة تحصيلية."
                : "ذمة مدينة مفتوحة ضمن نطاق التحليل الحالي.";
        var explanationEn = isCredit
            ? "Open credit balance; it is not confirmed cash collection and is not automatically applied to a specific document."
            : isOverdue
                ? "Open receivable past its due date and requiring collection review."
                : "Open receivable within the current analysis scope.";
        return new(type, fact.SourceDisplayNumber ?? fact.SourceReference, fact.DueDate, fact.BaseCurrency, isCredit ? fact.OpenBaseAmount : SignedAmount(fact), explanation,
            fact.PartyId, fact.PartyDisplayName, fact.SourceItemId, fact.SourceType, fact.Polarity, fact.SourceVersion,
            fact.OpenTransactionAmount, fact.TransactionCurrency, explanationEn);
    }
}
