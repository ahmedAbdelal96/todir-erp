using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Modules.Analysis.Tests;

public sealed class CollectionsHygieneAnalyzerTests
{
    [Fact]
    public async Task SeparatesCurrencyMetricsAndEmitsEvidenceBasedRecommendations()
    {
        var party = Guid.CreateVersion7();
        var source = new StubSource([
            new(Guid.NewGuid(), party, Guid.NewGuid(), "Invoice", "INV-1", "INV-1", new(2026, 1, 1), new(2026, 1, 1), new(2026, 1, 10), "EGP", 1500, 500, 1000, "EGP", 1500, 500, 1000, "PartiallySettled", 1),
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Invoice", "INV-2", "INV-2", new(2026, 1, 1), new(2026, 1, 1), new(2026, 1, 10), "USD", 200, 0, 200, "USD", 6200, 0, 6200, "Open", 1)
        ]);
        var analyzer = new CollectionsHygieneAnalyzer(source);
        var runId = Guid.CreateVersion7();
        var result = await analyzer.AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), runId, Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 2, 1), 50), CancellationToken.None);

        Assert.Equal(2, result.Result.Metrics.Count(metric => metric.Code == "open_balance"));
        Assert.Contains(result.Result.Metrics, metric => metric.Currency == "EGP" && metric.Amount == 1000);
        Assert.Contains(result.Result.Metrics, metric => metric.Currency == "USD" && metric.Amount == 6200);
        Assert.Contains(result.Recommendations, recommendation => recommendation.RuleCode == "OVERDUE_HIGH_BALANCE");
        Assert.Contains(result.Recommendations, recommendation => recommendation.RuleCode == "PARTIAL_SETTLEMENT_FOLLOW_UP");
        Assert.Equal(2, result.Evidence.Count);
    }

    [Fact]
    public async Task BoundedEmptySourceIsExplicitlyLabelled()
    {
        var analyzer = new CollectionsHygieneAnalyzer(new StubSource([]));
        var result = await analyzer.AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 2, 1), 50), CancellationToken.None);

        Assert.Contains("analysis.no_open_receivables", result.Result.Warnings);
        Assert.Empty(result.Result.Metrics);
        Assert.Empty(result.Recommendations);
    }

    private sealed class StubSource(IReadOnlyList<CollectionsAnalysisFact> facts) : ICollectionsAnalysisReadCapability
    {
        public Task<CollectionsAnalysisPage> ListReceivableFactsAsync(TenantId tenantId, CollectionsAnalysisQuery query, CancellationToken cancellationToken = default) => Task.FromResult(new CollectionsAnalysisPage(facts, null, true, [], "test-watermark"));
    }
}
