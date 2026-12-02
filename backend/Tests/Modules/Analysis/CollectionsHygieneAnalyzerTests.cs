using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Modules.Analysis.Tests;

public sealed class CollectionsHygieneAnalyzerTests
{
    [Fact]
    public async Task SeparatesGrossDebitCreditAndSignedMetricsUsingAnIndependentOracle()
    {
        var party = Guid.CreateVersion7();
        var otherParty = Guid.CreateVersion7();
        var source = new StubSource([
            Fact(party, "Invoice", "INV-1", new(2026, 3, 1), 5000, "Debit", "شركة النور", status: "Open"),
            Fact(party, "CreditNote", "CN-1", new(2026, 1, 15), 1000, "Credit", "شركة النور", status: "Open"),
            Fact(otherParty, "Invoice", "INV-2", new(2026, 1, 1), 2000, "Debit", "شركة الهلال", status: "PartiallySettled"),
            Fact(otherParty, "Invoice", "INV-3", new(2026, 2, 1), 300, "Debit", "شركة الهلال", status: "PartiallySettled"),
            Fact(otherParty, "Invoice", "INV-USD", new(2026, 1, 1), 100, "Debit", "شركة الهلال", currency: "USD", status: "Open")
        ]);

        var result = await Analyze(source, new(2026, 2, 1));

        Assert.Equal(3, result.Result.DefinitionVersion);
        AssertMetric(result, "gross_open_debit", "EGP", 7300, 3);
        AssertMetric(result, "gross_due_debit", "EGP", 2300, 2);
        AssertMetric(result, "gross_overdue_debit", "EGP", 2000, 1);
        AssertMetric(result, "open_credit_balance", "EGP", 1000, 1);
        AssertMetric(result, "signed_net_open_position", "EGP", 6300, 4);
        AssertMetric(result, "signed_net_due_position", "EGP", 1300, 3);
        AssertMetric(result, "gross_open_debit", "USD", 100, 1);
        AssertMetric(result, "gross_due_debit", "USD", 100, 1);
        AssertMetric(result, "gross_overdue_debit", "USD", 100, 1);
        AssertMetric(result, "signed_net_open_position", "USD", 100, 1);
        AssertMetric(result, "signed_net_due_position", "USD", 100, 1);

        var summary = result.Result.PartySummaries.Single(item => item.Label == "شركة النور");
        Assert.Equal(5000m, summary.GrossOpenDebitAmount);
        Assert.Equal(0m, summary.GrossDueDebitAmount);
        Assert.Equal(0m, summary.GrossOverdueDebitAmount);
        Assert.Equal(1000m, summary.OpenCreditAmount);
        Assert.Equal(4000m, summary.SignedNetOpenAmount);
        Assert.Equal(-1000m, summary.SignedNetDueAmount);
        Assert.DoesNotContain(result.Recommendations, item => item.PartyLabel == "شركة النور");
        Assert.Contains(result.Recommendations, item => item.RuleCode == "OVERDUE_HIGH_BALANCE" && item.PartyLabel == "شركة الهلال");
        Assert.Contains(result.Recommendations, item => item.RuleCode == "PARTIAL_SETTLEMENT_FOLLOW_UP" && item.PartyLabel == "شركة الهلال");
        var creditEvidence = Assert.Single(result.Evidence, evidence => evidence.EvidenceType == "available_credit" && evidence.OpenAmount == 1000m && evidence.Polarity == "Credit");
        Assert.Equal("Open credit balance; it is not confirmed cash collection and is not automatically applied to a specific document.", creditEvidence.ExplanationEn);
        Assert.All(result.Recommendations, recommendation => Assert.False(string.IsNullOrWhiteSpace(recommendation.ExplanationEn)));
    }

    [Fact]
    public async Task CreditOnlyProducesZeroGrossDebitMetricsAndNoCollectionRecommendation()
    {
        var result = await Analyze(new StubSource([Fact(Guid.CreateVersion7(), "CreditNote", "CN-ONLY", new(2026, 1, 1), 1000, "Credit", "شركة النور")]), new(2026, 2, 1));

        AssertMetric(result, "gross_open_debit", "EGP", 0, 0);
        AssertMetric(result, "gross_due_debit", "EGP", 0, 0);
        AssertMetric(result, "gross_overdue_debit", "EGP", 0, 0);
        AssertMetric(result, "open_credit_balance", "EGP", 1000, 1);
        AssertMetric(result, "signed_net_open_position", "EGP", -1000, 1);
        AssertMetric(result, "signed_net_due_position", "EGP", -1000, 1);
        Assert.Empty(result.Recommendations);
    }

    [Fact]
    public async Task RecommendationEvidenceUsesStableSourceIdentityWhenDisplayReferencesCollide()
    {
        var party = Guid.CreateVersion7();
        var first = Fact(party, "Invoice", "DUP-1", new(2026, 1, 1), 2000, "Debit", "شركة النور");
        var second = Fact(party, "CreditNote", "DUP-1", new(2026, 1, 1), 1500, "Debit", "شركة النور");
        var result = await Analyze(new StubSource([first, second]), new(2026, 2, 1));

        Assert.Equal(2, result.Recommendations.Count(item => item.RuleCode == "OVERDUE_HIGH_BALANCE"));
        Assert.Equal(2, result.Recommendations.SelectMany(item => item.EvidenceReferences ?? []).Distinct().Count());
        Assert.All(result.Recommendations, item => Assert.Contains('|', Assert.Single(item.EvidenceReferences!)));
    }

    [Fact]
    public async Task BoundedEmptySourceIsExplicitlyLabelled()
    {
        var result = await Analyze(new StubSource([]), new(2026, 2, 1));

        Assert.Contains("analysis.no_open_receivables", result.Result.Warnings);
        Assert.Empty(result.Result.Metrics);
        Assert.Empty(result.Recommendations);
    }

    [Fact]
    public async Task RecommendationEvidenceRemainsBoundedAndContainsEveryRecommendationSource()
    {
        var party = Guid.CreateVersion7();
        var facts = Enumerable.Range(1, 700)
            .Select(index => Fact(party, "Invoice", $"INV-{index}", new(2026, 1, 1), 2000 + index, "Debit", "شركة النور", status: index % 2 == 0 ? "PartiallySettled" : "Open"))
            .ToArray();

        var result = await Analyze(new StubSource(facts), new(2026, 2, 1));

        Assert.True(result.Evidence.Count <= 500);
        var evidenceIdentities = result.Evidence.Select(evidence => $"{evidence.SourceType}|{evidence.SourceItemId}").ToHashSet();
        Assert.All(result.Recommendations, recommendation => Assert.Contains(Assert.Single(recommendation.EvidenceReferences!), evidenceIdentities));
    }

    [Fact]
    public async Task RuleLocalRecommendationSelectionReservesEvidenceUnderSkewAndIsDeterministic()
    {
        var party = StableId(9000);
        var facts = Enumerable.Range(1, 600)
            .Select(index => Fact(party, "Invoice", $"OVERDUE-{index}", new(2026, 1, 1), 100_000m - index, "Debit", "شركة النور", sourceItemId: StableId(index)))
            .Concat(Enumerable.Range(1, 3)
                .Select(index => Fact(party, "Invoice", $"OVERLAP-{index}", new(2026, 1, 1), 200_000m - index, "Debit", "شركة النور", status: "PartiallySettled", sourceItemId: StableId(10_000 + index))))
            .Concat(Enumerable.Range(1, 9)
                .Select(index => Fact(party, "Invoice", $"PARTIAL-{index}", new(2026, 3, 1), 900m - index, "Debit", "شركة النور", status: "PartiallySettled", sourceItemId: StableId(20_000 + index))))
            .ToArray();

        var first = await Analyze(new StubSource(facts), new(2026, 2, 1));
        var second = await Analyze(new StubSource(facts), new(2026, 2, 1));

        Assert.Equal(100, first.Recommendations.Count(item => item.RuleCode == "OVERDUE_HIGH_BALANCE"));
        Assert.Equal(12, first.Recommendations.Count(item => item.RuleCode == "PARTIAL_SETTLEMENT_FOLLOW_UP"));
        Assert.Equal(112, first.Recommendations.Count);
        Assert.True(first.Evidence.Count <= 500);

        var evidenceIdentities = first.Evidence
            .Select(evidence => $"{evidence.SourceType}|{evidence.SourceItemId:D}")
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(first.Recommendations, recommendation =>
            Assert.Contains(Assert.Single(recommendation.EvidenceReferences!), evidenceIdentities));
        Assert.Equal(500, evidenceIdentities.Count);
        Assert.Equal(109, first.Recommendations.SelectMany(item => item.EvidenceReferences!).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            first.Recommendations.Select(item => $"{item.RuleCode}|{item.SourceReference}").ToArray(),
            second.Recommendations.Select(item => $"{item.RuleCode}|{item.SourceReference}").ToArray());
        Assert.Equal(
            first.Evidence.Select(item => $"{item.SourceType}|{item.SourceItemId:D}").ToArray(),
            second.Evidence.Select(item => $"{item.SourceType}|{item.SourceItemId:D}").ToArray());
        Assert.Contains(first.Recommendations, item => item.SourceReference == "PARTIAL-9");
    }

    [Fact]
    public async Task IncompleteSourceCannotProduceAResult()
    {
        var exception = await Assert.ThrowsAsync<AnalysisException>(() => Analyze(new StubSource([Fact(Guid.CreateVersion7(), "Invoice", "INV-INCOMPLETE", new(2026, 1, 1), 2000, "Debit", "شركة النور")], complete: false), new(2026, 2, 1)));

        Assert.Equal("analysis.source_incomplete", exception.Code);
    }

    private static async Task<AnalysisWorkResult> Analyze(StubSource source, DateOnly cutoff)
        => await new CollectionsHygieneAnalyzer(source).AnalyzeAsync(
            new(Guid.NewGuid()),
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.CreateVersion7(), Guid.CreateVersion7()),
            new(Guid.NewGuid(), null, null, new(2026, 2, 1), cutoff, 50),
            CancellationToken.None);

    private static CollectionsAnalysisFact Fact(Guid party, string sourceType, string reference, DateOnly dueDate, decimal amount, string polarity, string name, string currency = "EGP", string status = "Open", Guid? sourceItemId = null)
        => new(Guid.NewGuid(), party, sourceItemId ?? Guid.CreateVersion7(), sourceType, reference, reference, dueDate.AddDays(-30), dueDate.AddDays(-30), dueDate,
            currency, amount, 0, amount, currency, amount, 0, amount, status, 1, polarity, name);

    private static Guid StableId(int value) => Guid.Parse($"00000000-0000-0000-0000-{value:000000000000}");

    private static void AssertMetric(AnalysisWorkResult result, string code, string currency, decimal amount, long count)
    {
        var metric = result.Result.Metrics.Single(item => item.Code == code && item.Currency == currency);
        Assert.Equal(amount, metric.Amount);
        Assert.Equal(count, metric.Count);
    }

    private sealed class StubSource(IReadOnlyList<CollectionsAnalysisFact> facts, bool complete = true) : ICollectionsAnalysisReadCapability
    {
        public Task<ICollectionsAnalysisReadSession> BeginReadSessionAsync(TenantId tenantId, CollectionsAnalysisQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<ICollectionsAnalysisReadSession>(new StubSession(facts, complete));
    }

    private sealed class StubSession(IReadOnlyList<CollectionsAnalysisFact> facts, bool complete) : ICollectionsAnalysisReadSession
    {
        private bool returned;
        public string SourceSnapshotId => "test-snapshot";
        public string SourceWatermark => "test-snapshot";

        public Task<CollectionsAnalysisPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            if (returned) return Task.FromResult(new CollectionsAnalysisPage([], null, true, [], SourceWatermark));
            returned = true;
            return Task.FromResult(new CollectionsAnalysisPage(facts, null, complete, [], SourceWatermark));
        }

        public Task<CollectionsAnalysisPartyIdentityRead> ReadVisiblePartyDisplayNamesAsync(IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken = default)
            => Task.FromResult(new CollectionsAnalysisPartyIdentityRead(
                facts.Where(fact => partyIds.Contains(fact.PartyId) && fact.PartyDisplayName is not null)
                    .GroupBy(fact => fact.PartyId).ToDictionary(group => group.Key, group => group.First().PartyDisplayName!),
                DateTimeOffset.UnixEpoch));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
