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

        Assert.Equal(2200m, work.Result.Sales!.CurrencySummaries.Single(x => x.Currency == "EGP").CurrentNetSales);
        Assert.Equal("PartialWithWarnings", work.Result.Sales.Completeness);
        Assert.Equal(1200m, work.Result.Sales.Channels.Where(x => x.Channel is "AnonymousPos" or "NamedPos").Sum(x => x.NetSales));
        Assert.Equal(1000m, work.Result.Sales.Channels.Where(x => x.Channel == "Sales").Sum(x => x.NetSales));
        Assert.Empty(work.Recommendations);
        Assert.Contains("analysis.sales_source_watermark_unavailable", work.Result.Warnings);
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
        Assert.Empty(first.Recommendations);
        Assert.Equal(first.Evidence.Select(x => x.SourceReference), second.Evidence.Select(x => x.SourceReference));
        Assert.Equal(first.Result.Sales!.Dimensions.Select(x => $"{x.Dimension}|{x.Identity}|{x.Currency}|{x.CurrentAmount}"), second.Result.Sales!.Dimensions.Select(x => $"{x.Dimension}|{x.Identity}|{x.Currency}|{x.CurrentAmount}"));
    }

    [Fact]
    public async Task ArbitraryDateRangesUseEqualLengthComparablePeriodsAndExplicitCurrencies()
    {
        var facts = new[]
        {
            Fact(Guid.Parse("00000000-0000-0000-0000-000000001001"), "invoice", 100m, "Sales", date: new(2026, 3, 10)),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000001002"), "invoice", 50m, "Sales", date: new(2026, 3, 11), currency: "USD"),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000901"), "invoice", -25m, "Sales", isReturn: true, date: new(2026, 3, 12)),
            Fact(Guid.Parse("00000000-0000-0000-0000-000000000902"), "invoice", 80m, "Sales", date: new(2026, 3, 8))
        };
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 12), 50, "sales-intelligence", new(2026, 3, 10), new(2026, 3, 12), "DocumentDate");
        var work = await NewAnalyzer(facts, recommendations: false, completeMetadata: true).AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);

        Assert.Equal(new(2026, 3, 10), work.Result.Sales!.CurrentFrom);
        Assert.Equal(new(2026, 3, 13), work.Result.Sales.CurrentToExclusive);
        Assert.Equal(new(2026, 3, 7), work.Result.Sales.ComparisonFrom);
        Assert.Equal(new(2026, 3, 10), work.Result.Sales.ComparisonToExclusive);
        Assert.Equal("DocumentDate", work.Result.Sales.DateBasis);
        Assert.Equal(2, work.Result.Sales.CurrencySummaries.Count);
        Assert.Equal(75m, work.Result.Sales.CurrencySummaries.Single(x => x.Currency == "EGP").CurrentNetSales);
        Assert.Equal(50m, work.Result.Sales.CurrencySummaries.Single(x => x.Currency == "USD").CurrentNetSales);
        Assert.Equal("Complete", work.Result.Sales.Completeness);
    }

    [Fact]
    public async Task ConflictingDuplicateIdentityFailsClosed()
    {
        var id = Guid.Parse("00000000-0000-0000-0000-000000007001");
        var lineId = Guid.Parse("00000000-0000-0000-0000-000000007002");
        var facts = new[] { Fact(id, "invoice", 100m, "Sales", economicId: id, lineId: lineId), Fact(Guid.NewGuid(), "invoice", 101m, "Sales", economicId: id, lineId: lineId) };
        await Assert.ThrowsAsync<AnalysisException>(() => NewAnalyzer(facts, recommendations: false, completeMetadata: true).AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None));
    }

    [Fact]
    public async Task UnsupportedPartyFilterFailsClosedInsteadOfBeingIgnored()
    {
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, [Guid.NewGuid()], null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31));
        var error = await Assert.ThrowsAsync<AnalysisException>(() => NewAnalyzer([], recommendations: false, completeMetadata: true).AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None));
        Assert.Equal("analysis.sales_party_filter_unsupported", error.Code);
    }

    [Fact]
    public async Task UnsupportedPostingDateFailsClosedForNewSalesRuns()
    {
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31), "PostingDate");
        var error = await Assert.ThrowsAsync<AnalysisException>(() => NewAnalyzer([], recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None));
        Assert.Equal("analysis.sales_date_basis_invalid", error.Code);
    }

    [Fact]
    public async Task EnabledPolicyPublishesDeterministicRecommendationsWithEvidence()
    {
        var current = Enumerable.Range(1, 4).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}"), "invoice", 50m, "Sales", date: new(2026, 3, 10))).ToArray();
        var previous = Enumerable.Range(11, 4).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}"), "invoice", 100m, "Sales", date: new(2026, 2, 10))).ToArray();
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31));
        var first = await NewAnalyzer(current.Concat(previous).ToArray(), recommendations: true, completeMetadata: true, materiality: "10", minimumPopulation: "2").AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);
        var second = await NewAnalyzer(current.Concat(previous).ToArray(), recommendations: true, completeMetadata: true, materiality: "10", minimumPopulation: "2").AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);

        Assert.Equal("Complete", first.Result.Sales!.Completeness);
        Assert.NotEmpty(first.Recommendations);
        Assert.All(first.Recommendations, recommendation =>
        {
            Assert.Equal("sales-policy-v1", recommendation.PolicyVersion);
            Assert.Contains(recommendation.Explanation, character => character is >= '\u0600' and <= '\u06ff');
            Assert.False(string.IsNullOrWhiteSpace(recommendation.ExplanationEn));
            Assert.NotNull(recommendation.EvidenceReferences);
            Assert.NotEmpty(recommendation.EvidenceReferences!);
            Assert.All(recommendation.EvidenceReferences!, reference => Assert.Contains(first.Evidence, evidence => evidence.SourceReference == reference));
        });
        Assert.All(first.Evidence, evidence => Assert.Contains(evidence.Explanation, character => character is >= '\u0600' and <= '\u06ff'));
        Assert.Equal(first.Evidence.Select(x => x.SourceReference), second.Evidence.Select(x => x.SourceReference));
        Assert.Equal(
            first.Recommendations.Select(x => $"{x.RuleCode}|{x.SourceReference}|{string.Join(',', x.EvidenceReferences ?? [])}"),
            second.Recommendations.Select(x => $"{x.RuleCode}|{x.SourceReference}|{string.Join(',', x.EvidenceReferences ?? [])}"));
    }

    [Fact]
    public async Task SkewedPopulationReservesCurrentAndPreviousEvidenceBeforeSampling()
    {
        var party = Guid.Parse("00000000-0000-0000-0000-00000000a001");
        var highValueCurrent = Enumerable.Range(1, 600).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}"), "pos-sale", 100000m - i, "AnonymousPos", date: new(2026, 3, 10))).ToArray();
        var currentCustomer = Fact(Guid.Parse("00000000-0000-0000-0000-00000000a002"), "invoice", 100m, "Sales", date: new(2026, 3, 10), partyId: party);
        var previousCustomer = Enumerable.Range(1, 3).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{(9000 + i):000000000000}"), "invoice", 1000m, "Sales", date: new(2026, 2, 10), partyId: party)).ToArray();
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 500, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31));

        var work = await NewAnalyzer(highValueCurrent.Concat([currentCustomer]).Concat(previousCustomer).ToArray(), recommendations: true, completeMetadata: true, materiality: "10", minimumPopulation: "2")
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None);

        Assert.Equal(500, work.Evidence.Count);
        Assert.Contains(work.Evidence, x => x.AnalysisPeriod == "Previous");
        Assert.NotEmpty(work.Recommendations);
        Assert.All(work.Recommendations, recommendation => Assert.All(recommendation.EvidenceReferences ?? [], reference => Assert.Contains(work.Evidence, evidence => evidence.SourceReference == reference)));
    }

    [Fact]
    public async Task ConfiguredFactLimitSpansAllSourcesAndBothPeriods()
    {
        var currentInvoicing = Fact(Guid.NewGuid(), "invoice", 100m, "Sales", date: new(2026, 3, 10));
        var previousInvoicing = Fact(Guid.NewGuid(), "invoice", 80m, "Sales", date: new(2026, 2, 10));
        var currentPos = Fact(Guid.NewGuid(), "pos-sale", 50m, "AnonymousPos", date: new(2026, 3, 10));
        var request = new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31));

        var error = await Assert.ThrowsAsync<AnalysisException>(() => NewAnalyzer(
                [currentInvoicing, previousInvoicing],
                recommendations: false,
                completeMetadata: true,
                posFacts: [currentPos],
                maxFacts: 2)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), request, CancellationToken.None));

        Assert.Equal("analysis.sales_population_limit", error.Code);
    }

    [Fact]
    public async Task DefaultFactLimitIsTenThousand()
    {
        var facts = Enumerable.Range(0, 10_001)
            .Select(index => Fact(Guid.NewGuid(), $"invoice-{index}", 1m, "Sales", date: new(2026, 3, 10)))
            .ToArray();

        var error = await Assert.ThrowsAsync<AnalysisException>(() => NewAnalyzer(facts, recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new CreateAnalysisRunRequest(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None));

        Assert.Equal("analysis.sales_population_limit", error.Code);
    }

    [Fact]
    public async Task MissingRequiredSourceCannotBePublishedComplete()
    {
        var work = await NewAnalyzer([], recommendations: false, completeMetadata: true, includePosSource: false)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal("NotReady", work.Result.Sales!.Completeness);
        Assert.Contains("analysis.sales_required_source_missing:pos.completed-sales", work.Result.Warnings);
    }

    [Fact]
    public async Task NotReadySourceStatusIsNotDowngradedByBoundaryFlags()
    {
        var work = await NewAnalyzer([], recommendations: false, completeMetadata: true, posNotReady: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal("NotReady", work.Result.Sales!.Completeness);
        Assert.Contains(work.Result.Sales.Coverage, coverage => coverage.Source == "pos.completed-sales" && coverage.Status == "NotReady");
    }

    [Fact]
    public async Task AllMissingRecognizedSourcesCannotBePublishedComplete()
    {
        var work = await NewAnalyzer([], recommendations: false, completeMetadata: true, includePosSource: false, includeInvoicingSource: false)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal("NotReady", work.Result.Sales!.Completeness);
        Assert.Contains("analysis.sales_required_source_missing:invoicing.finalized-receivable,pos.completed-sales", work.Result.Warnings);
    }

    [Fact]
    public async Task MissingCurrencyPolicySuppressesOnlyThatCurrency()
    {
        var current = Enumerable.Range(1, 2).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{(5000 + i):000000000000}"), "invoice", 50m, "Sales", date: new(2026, 3, 10), currency: i == 1 ? "EGP" : "USD")).ToArray();
        var previous = Enumerable.Range(1, 2).Select(i => Fact(Guid.Parse($"00000000-0000-0000-0000-{(6000 + i):000000000000}"), "invoice", 100m, "Sales", date: new(2026, 2, 10), currency: i == 1 ? "EGP" : "USD")).ToArray();
        var settings = new Dictionary<string, string?>
        {
            ["TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT"] = "10",
            ["TODIR_SALES_ANALYSIS_MINIMUM_POPULATION"] = "1",
            ["TODIR_SALES_ANALYSIS_POLICY__EGP__SALES_DECLINE__RELATIVE_PERCENT"] = "10",
            ["TODIR_SALES_ANALYSIS_POLICY__EGP__SALES_DECLINE__MINIMUM_POPULATION"] = "1"
        };
        var work = await NewAnalyzer(current.Concat(previous).ToArray(), recommendations: true, completeMetadata: true, policySettings: settings)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.NotEmpty(work.Recommendations);
        Assert.All(work.Recommendations, recommendation => Assert.Equal("EGP", recommendation.Currency));
        Assert.NotNull(work.Result.Sales!.RecommendationPolicyFingerprint);
    }

    [Fact]
    public async Task DiscountTaxAndGrossValuesRemainIndependentAndTaxExclusiveNetIsUsed()
    {
        var work = await NewAnalyzer(
            [Fact(Guid.NewGuid(), "invoice", 90m, "Sales", gross: 120m, tax: 30m, discount: 10m)],
            recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var summary = Assert.Single(work.Result.Sales!.CurrencySummaries);
        Assert.Equal(90m, summary.CurrentNetSales);
        Assert.Equal(120m, summary.CurrentGrossSales);
        Assert.Equal(10m, summary.CurrentDiscounts);
        Assert.Equal(30m, summary.CurrentGrossSales - summary.CurrentNetSales);
    }

    [Fact]
    public async Task MissingProductIdentityRetainsAmountsInTheUnattributedProductBucket()
    {
        var work = await NewAnalyzer([Fact(Guid.NewGuid(), "invoice", 90m, "Sales")], recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var product = Assert.Single(work.Result.Sales!.Dimensions, x => x.Dimension == "product" && x.Identity == "unattributed-product");
        Assert.Equal(90m, product.CurrentAmount);
        Assert.Equal(1, product.CurrentCount);
    }

    [Fact]
    public async Task SignedCorrectionsCrossPeriodsAndDecimalRoundingRemainExact()
    {
        var facts = new[]
        {
            Fact(Guid.NewGuid(), "invoice", 100.10m, "Sales", date: new(2026, 3, 10)),
            Fact(Guid.NewGuid(), "credit-note", -0.05m, "Sales", date: new(2026, 3, 11), isReturn: true),
            Fact(Guid.NewGuid(), "debit-note", 0.01m, "Sales", date: new(2026, 3, 12)),
            Fact(Guid.NewGuid(), "invoice", 80m, "Sales", date: new(2026, 2, 10))
        };
        var work = await NewAnalyzer(facts, recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var summary = Assert.Single(work.Result.Sales!.CurrencySummaries);
        Assert.Equal(100.06m, summary.CurrentNetSales);
        Assert.Equal(80m, summary.PreviousNetSales);
        Assert.Equal(2, summary.CurrentDocumentCount);
        Assert.Equal(1, summary.PreviousDocumentCount);
    }

    [Fact]
    public async Task MissingHistoricalCustomerLabelRetainsAmountsButSuppressesIdentityRecommendation()
    {
        var party = Guid.Parse("00000000-0000-0000-0000-00000000b001");
        var current = Enumerable.Range(1, 2).Select(_ => Fact(Guid.NewGuid(), "invoice", 50m, "Sales", date: new(2026, 3, 10), partyId: party)).ToArray();
        var previous = Enumerable.Range(1, 2).Select(_ => Fact(Guid.NewGuid(), "invoice", 100m, "Sales", date: new(2026, 2, 10), partyId: party)).ToArray();
        var work = await NewAnalyzer(current.Concat(previous).ToArray(), recommendations: true, completeMetadata: true, materiality: "10", minimumPopulation: "1")
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var dimension = Assert.Single(work.Result.Sales!.Dimensions, x => x.Dimension == "customer" && x.Identity == $"party:{party:D}");
        Assert.Equal(100m, dimension.CurrentAmount);
        Assert.Equal(200m, dimension.PreviousAmount);
        Assert.DoesNotContain(work.Recommendations, x => x.RuleCode == "CUSTOMER_DECLINE");
        Assert.All(work.Evidence.Where(x => x.PartyId == party), x => Assert.Null(x.PartyLabel));
    }

    [Fact]
    public async Task ConcentrationDiagnosticsUsePositiveKnownCustomerNetByCurrency()
    {
        var amounts = new[] { 400m, 200m, 150m, 100m, 80m, 70m };
        var allPartyFacts = amounts.Select((amount, index) => Fact(
            Guid.Parse($"00000000-0000-0000-0000-{(0xC0DE00000000L + index):x12}"),
            "invoice", amount, "Sales", partyId: Guid.Parse($"00000000-0000-0000-0000-{(0xD00D00000000L + index):x12}"),
            partyDisplayName: $"Customer {index + 1}", date: new(2026, 3, 10))).ToArray();
        for (var count = 1; count <= allPartyFacts.Length; count++)
        {
            var facts = allPartyFacts[..count];
            var work = await NewAnalyzer(facts, recommendations: false, completeMetadata: true)
                .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                    new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);
            var total = facts.Sum(x => x.NetAmount);
            var expectedHhi = facts.Sum(x => (x.NetAmount / total * 100m) * (x.NetAmount / total * 100m));
            var diagnostics = work.Result.Sales!.Diagnostics!;
            Assert.Equal(expectedHhi, Assert.Single(diagnostics, x => x.Code == "customer_hhi").Value);
            var expectedTopFive = facts.OrderByDescending(x => x.NetAmount).Take(5).Sum(x => x.NetAmount) / total * 100m;
            Assert.Equal(expectedTopFive, Assert.Single(diagnostics, x => x.Code == "customer_top_five_share").Value);
        }
        var firstParty = Guid.Parse("00000000-0000-0000-0000-d00d00000000");
        var full = await NewAnalyzer(allPartyFacts, recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);
        Assert.Equal(400m / 1000m * 100m, full.Result.Sales!.Dimensions.Single(x => x.Identity == $"party:{firstParty:D}").CurrentShare);
    }

    [Fact]
    public async Task ConcentrationRecommendationRequiresConfiguredPopulationAndSharePolicy()
    {
        var facts = new[]
        {
            Fact(Guid.NewGuid(), "invoice", 700m, "Sales", partyId: Guid.Parse("00000000-0000-0000-0000-00000000e001"), partyDisplayName: "A"),
            Fact(Guid.NewGuid(), "invoice", 200m, "Sales", partyId: Guid.Parse("00000000-0000-0000-0000-00000000e002"), partyDisplayName: "B"),
            Fact(Guid.NewGuid(), "invoice", 100m, "Sales", partyId: Guid.Parse("00000000-0000-0000-0000-00000000e003"), partyDisplayName: "C")
        };
        var settings = new Dictionary<string, string?>
        {
            ["TODIR_SALES_ANALYSIS_POLICY__EGP__CUSTOMER_CONCENTRATION__RELATIVE_PERCENT"] = "1",
            ["TODIR_SALES_ANALYSIS_POLICY__EGP__CUSTOMER_CONCENTRATION__MINIMUM_POPULATION"] = "3",
            ["TODIR_SALES_ANALYSIS_POLICY__EGP__CUSTOMER_CONCENTRATION__CONCENTRATION_PERCENT"] = "60"
        };
        var work = await NewAnalyzer(facts, recommendations: true, completeMetadata: true, policySettings: settings)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var recommendation = Assert.Single(work.Recommendations, item => item.RuleCode == "CUSTOMER_CONCENTRATION");
        Assert.Equal(1000m, recommendation.Amount);
        Assert.Contains(work.Evidence, evidence => recommendation.EvidenceReferences!.Contains(evidence.SourceReference));
    }

    [Fact]
    public async Task MultiLevelCorrectionFactsRemainSignedAndEvidenceLinked()
    {
        var root = Guid.NewGuid();
        var firstCorrection = Guid.NewGuid();
        var secondCorrection = Guid.NewGuid();
        var facts = new[]
        {
            Fact(root, "invoice", 1000m, "Sales", economicId: root, relatedSourceReference: "invoice:root", date: new(2026, 3, 10)),
            Fact(firstCorrection, "debit-note", 100m, "Sales", economicId: firstCorrection, relatedSourceReference: $"invoice:{root:D}", date: new(2026, 3, 11)),
            Fact(secondCorrection, "credit-note", -40m, "Sales", isReturn: true, economicId: secondCorrection, relatedSourceReference: $"debit-note:{firstCorrection:D}", date: new(2026, 3, 12))
        };
        var work = await NewAnalyzer(facts, recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal(1060m, work.Result.Sales!.CurrencySummaries.Single().CurrentNetSales);
        Assert.Equal(3, work.Evidence.Count);
        Assert.DoesNotContain("analysis.sales_correction_lineage_not_ready", work.Result.Warnings);
        var sourceTypes = work.Evidence.Select(x => x.SourceType).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.True(sourceTypes.SequenceEqual(["credit-note", "debit-note", "invoice"], StringComparer.Ordinal));
    }

    [Fact]
    public async Task ProductGrowthUsesItsOwnConfiguredDimensionPolicy()
    {
        var product = Guid.Parse("00000000-0000-0000-0000-00000000c001");
        var current = Fact(Guid.NewGuid(), "invoice", 1500m, "Sales", date: new(2026, 3, 10), productVariantId: product);
        var previous = Fact(Guid.NewGuid(), "invoice", 1000m, "Sales", date: new(2026, 2, 10), productVariantId: product);
        var work = await NewAnalyzer([current, previous], recommendations: true, completeMetadata: true, materiality: "10", minimumPopulation: "1")
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        var recommendation = Assert.Single(work.Recommendations, item => item.RuleCode == "PRODUCT_GROWTH");
        Assert.Equal($"product|product:{product:D}|EGP", recommendation.SourceReference);
        Assert.Equal(500m, recommendation.Amount);
        Assert.DoesNotContain(product.ToString("D"), recommendation.Explanation);
        Assert.DoesNotContain(product.ToString("D"), recommendation.ExplanationEn);
        Assert.Contains(work.Evidence, evidence => recommendation.EvidenceReferences!.Contains(evidence.SourceReference));
    }

    [Fact]
    public async Task PartialCreditKeepsOriginalAndAppliesOnlyTheSignedCorrection()
    {
        var original = Guid.NewGuid();
        var credit = Guid.NewGuid();
        var work = await NewAnalyzer(
            [
                Fact(original, "invoice", 100m, "Sales", date: new(2026, 3, 10), relatedSourceReference: "invoice:root"),
                Fact(credit, "credit-note", -20m, "Sales", isReturn: true, date: new(2026, 3, 11), relatedSourceReference: $"invoice:{original:D}")
            ], recommendations: false, completeMetadata: true)
            .AnalyzeAsync(new(Guid.NewGuid()), new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                new(Guid.NewGuid(), null, null, null, new(2026, 3, 31), 50, "sales-intelligence", new(2026, 3, 1), new(2026, 3, 31)), CancellationToken.None);

        Assert.Equal(80m, work.Result.Sales!.CurrencySummaries.Single().CurrentNetSales);
        Assert.Equal(1, work.Result.Sales.CurrencySummaries.Single().CurrentDocumentCount);
        Assert.Contains(work.Evidence, evidence => evidence.SourceType == "credit-note" && evidence.Polarity == "Credit");
    }

    private static CommercialSalesAnalyzer NewAnalyzer(IReadOnlyList<CommercialSalesFact> facts, bool recommendations, bool completeMetadata = false, string? materiality = null, string? minimumPopulation = null, bool includePosSource = true, bool posNotReady = false, bool includeInvoicingSource = true, IReadOnlyDictionary<string, string?>? policySettings = null, IReadOnlyList<CommercialSalesFact>? posFacts = null, int? maxFacts = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED"] = recommendations.ToString(),
            ["TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT"] = materiality,
            ["TODIR_SALES_ANALYSIS_MINIMUM_POPULATION"] = minimumPopulation,
            ["TODIR_SALES_ANALYSIS_MAX_FACTS"] = maxFacts?.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (policySettings is not null) foreach (var setting in policySettings) values[setting.Key] = setting.Value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var sources = new List<ICommercialSalesAnalysisReadCapability>();
        if (includeInvoicingSource) sources.Add(new StubSource(facts, completeMetadata, "invoicing.finalized-receivable"));
        if (includePosSource) sources.Add(new StubSource(posFacts ?? [], completeMetadata, "pos.completed-sales", posNotReady));
        return new(sources, config);
    }

    private static CommercialSalesFact Fact(Guid id, string sourceType, decimal net, string channel, bool isReturn = false, Guid? economicId = null, Guid? lineId = null, DateOnly? date = null, string currency = "EGP", Guid? partyId = null, decimal? gross = null, decimal? tax = null, decimal discount = 0m, string? partyDisplayName = null, string? relatedSourceReference = null, Guid? productVariantId = null)
        => new(Guid.NewGuid(), economicId ?? id, id, lineId ?? Guid.NewGuid(), channel, sourceType, $"{sourceType}:{id:D}", date ?? new(2026, 3, 10), currency, net, gross ?? net, tax ?? 0m, discount, isReturn, null, partyId, productVariantId, RelatedSourceReference: relatedSourceReference, PartyDisplayName: partyDisplayName);

    private sealed class StubSource(IReadOnlyList<CommercialSalesFact> facts, bool completeMetadata, string sourceId, bool notReady = false) : ICommercialSalesAnalysisReadCapability
    {
        public Task<ICommercialSalesAnalysisReadSession> BeginReadSessionAsync(TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<ICommercialSalesAnalysisReadSession>(new StubSession(facts.Where(x => x.SaleDate >= query.FromDate && x.SaleDate <= query.ToDate).ToArray(), completeMetadata, sourceId, notReady));
    }

    private sealed class StubSession(IReadOnlyList<CommercialSalesFact> facts, bool completeMetadata, string sourceId, bool notReady) : ICommercialSalesAnalysisReadSession
    {
        private bool returned;
        public string SourceSnapshotId => "test";
        public string SourceWatermark => "test";
        public CommercialSalesReadMetadata Metadata => new(sourceId, "test-session", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(1), "RepeatableRead", true, completeMetadata ? "change-1" : null, true, completeMetadata);
        public Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            if (notReady) return Task.FromResult(new CommercialSalesPage([], null, true, ["analysis.test_not_ready"], SourceWatermark, "NotReady", false, false));
            if (returned) return Task.FromResult(new CommercialSalesPage([], null, true, [], SourceWatermark, "Complete", completeMetadata, completeMetadata));
            returned = true;
            return Task.FromResult(new CommercialSalesPage(facts, null, true, [], SourceWatermark, "Complete", completeMetadata, completeMetadata));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
