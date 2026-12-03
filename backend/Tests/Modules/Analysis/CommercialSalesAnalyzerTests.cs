using Microsoft.Extensions.Configuration;
using Modules.Analysis;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Modules.Analysis.Tests;

public sealed class CommercialSalesAnalyzerTests
{
    [Fact]
    public async Task OracleCountsCompletedCommercialSalesOnceAcrossChannels()
    {
        var namedSale = Guid.Parse("00000000-0000-0000-0000-000000000801");
        var facts = new[]
        {
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000101"), "invoice", 1000m, "Sales"),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000501"), "pos-sale", 500m, "AnonymousPos"),
            Fact(namedSale, "pos-sale", 800m, "NamedPos", economicId: namedSale, lineId: Guid.Parse("00000000-0000-0000-0000-000000008001")),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000802"), "invoice", 800m, "Sales", economicId: namedSale, lineId: Guid.Parse("00000000-0000-0000-0000-000000008001")),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000901"), "pos-return", -100m, "NamedPos", isReturn: true)
        };
        var analyzer = NewAnalyzer(facts, recommendations: true);
        var work = await analyzer.AnalyzeAsync(new(Guid.Parse("00000000-0000-0000-0000-000000000001")),
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
            new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal(2200m, work.Result.Sales!.NetSales);
        Assert.Equal(1200m, work.Result.Sales.Channels.Where(x => x.Channel is "AnonymousPos" or "NamedPos").Sum(x => x.NetSales));
        Assert.Equal(1000m, work.Result.Sales.Channels.Where(x => x.Channel == "Sales").Sum(x => x.NetSales));
        Assert.Single(work.Recommendations);
        Assert.Contains(work.Recommendations[0].EvidenceReferences!, reference => work.Evidence.Any(e => e.SourceReference == reference));
    }

    [Fact]
    public async Task MandatoryEvidenceIsReservedBeforeBoundedSamplingAndIsDeterministic()
    {
        var returnId = Guid.Parse("00000000-0000-0000-0000-000000009999");
        var facts = Enumerable.Range(1, 700).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}"), "pos-sale", 100000m - i, "NamedPos"))
            .Append(Fact(returnId, "pos-return", -25m, "NamedPos", isReturn: true)).ToArray();
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 100, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31));
        var first = await NewAnalyzer(facts, recommendations: true).AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);
        var second = await NewAnalyzer(facts, recommendations: true).AnalyzeAsync(new(Guid.NewGuid()), new(first.Result.RunId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);

        Assert.Equal(500, first.Evidence.Count);
        Assert.Contains(first.Recommendations.Single().EvidenceReferences!.Single(), first.Evidence.Select(x => x.SourceReference));
        Assert.Equal(first.Evidence.Select(x => x.SourceReference), second.Evidence.Select(x => x.SourceReference));
        Assert.Equal(first.Recommendations.Select(x => x.EvidenceReferences!.Single()), second.Recommendations.Select(x => x.EvidenceReferences!.Single()));
    }

    private static CommercialSalesAnalyzer NewAnalyzer(IReadOnlyList<CommercialSalesFact> facts, bool recommendations)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED"] = recommendations.ToString() }).Build();
        return new([new StubSource(facts)], config);
    }

    private static CommercialSalesFact Fact(Guid id, string sourceType, decimal net, string channel, bool isReturn = false, Guid? economicId = null, Guid? lineId = null)
        => new(Guid.NewGuid(), economicId ?? id, id, lineId ?? Guid.NewGuid(), channel, sourceType, $"{sourceType}:{id:D}", new(2026, 3, 10), "EGP", net, net, 0, 0, isReturn);

    private sealed class StubSource(IReadOnlyList<CommercialSalesFact> facts) : ICommercialSalesAnalysisReadCapability
    {
        public Task<ICommercialSalesAnalysisReadSession> BeginReadSessionAsync(TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<ICommercialSalesAnalysisReadSession>(new StubSession(facts.Where(x => x.SaleDate >= query.FromDate && x.SaleDate <= query.ToDate).ToArray()));
    }

    private sealed class StubSession(IReadOnlyList<CommercialSalesFact> facts) : ICommercialSalesAnalysisReadSession
    {
        private bool returned;
        public string SourceSnapshotId => "test";
        public string SourceWatermark => "test";
        public Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            if (returned) return Task.FromResult(new CommercialSalesPage([], null, true, [], SourceWatermark));
            returned = true;
            return Task.FromResult(new CommercialSalesPage(facts, null, true, [], SourceWatermark));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
