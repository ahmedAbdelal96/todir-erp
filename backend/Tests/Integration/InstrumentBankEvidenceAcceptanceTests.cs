using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Modules.Payments.DTOs;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task T07ValidatedStatementMatchesOnlyOnePresentedInstrumentAndPreservesReturnEvidence()
    {
        var (runtime, admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin, client, AtlasTenant, "admin@atlas.com");
        var f = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var reference = $"P-{Guid.NewGuid():N}";
        var scope = $"?legalEntityId={AtlasEntity:D}";
        const string banking = "/api/v1/banking";
        static string Key() => Guid.NewGuid().ToString("N");
        static string Route(Guid id) => $"/api/v1/payments/legal-entities/{AtlasEntity:D}/instruments/{id:D}/events";
        async Task<JsonElement> Send(string path, object body, string? key = null)
        {
            using var response = await PostAsync(client,path,key ?? Key(),body);
            Assert.True(response.IsSuccessStatusCode,$"{path} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }
        var account = await Send($"{banking}/treasury-accounts",new
        {
            legalEntityId = AtlasEntity, code = $"CHQ-{Key()[..12]}", name = "Cheque statement acceptance",
            type = "Bank", currencyPolicy = "SingleCurrency", currencyCode = "EGP", purpose = "Acceptance",
            liquidityClass = "Operational", allowedUses = Array.Empty<string>(), maskedIdentifier = "****1234"
        });
        var accountId = account.GetProperty("id").GetGuid();
        var batchPath = $"/api/v1/payments/legal-entities/{AtlasEntity:D}/instruments/batches/";
        var rows = Enumerable.Range(0,20).Select(i => new InstrumentRow(Guid.NewGuid(),
            new("Received",0,today,"Treasury",Key(),new(Guid.NewGuid(),f.PartyId,"Atlas","Bank",
                i==19 ? "bad" : (1000+i).ToString(System.Globalization.CultureInfo.InvariantCulture),today,80000m,"EGP")))).ToArray();
        var envelope = new InstrumentBatch(Guid.NewGuid(),rows);
        for (var retry = 0; retry < 2; retry++)
        {
            var outcome = await Send(batchPath+"incoming",envelope);
            Assert.Equal(19,outcome.GetProperty("accepted").GetInt32());
            Assert.Equal(1,outcome.GetProperty("rejected").GetInt32());
            Assert.Equal(0,outcome.GetProperty("unknown").GetInt32());
            Assert.Equal(0,outcome.GetProperty("remaining").GetInt32());
        }
        var correction = rows[19].Command;
        var corrected = new InstrumentRow(rows[19].RowId,correction with { Face = correction.Face! with { NumberLastFour = "1019" } });
        var fixedRow = await Send(batchPath+"incoming",envelope with { Rows = [corrected] });
        Assert.Equal(1,fixedRow.GetProperty("accepted").GetInt32());
        var outgoing = new ChequeFace(Guid.NewGuid(),f.PartyId,"Supplier","Bank","2001",today,15000m,"EGP",Outgoing:true);
        var issue = new InstrumentBatch(Guid.NewGuid(),[new(Guid.NewGuid(),new("Issued",0,today,"Treasury",Key(),outgoing))]);
        var issued = await Send(batchPath+"outgoing",issue);
        Assert.Equal("Issued",issued.GetProperty("rows")[0].GetProperty("recorded").GetProperty("state").GetString());
        var cancelled = await Send(Route(outgoing.InstrumentId),new InstrumentCommand("Cancelled",1,today,"Treasury",Key()));
        Assert.Equal("Cancelled",cancelled.GetProperty("state").GetString());
        await Send($"{banking}/treasury-accounts/{accountId}/activate{scope}",new { version = account.GetProperty("version").GetInt64() });
        async Task<Guid> Present()
        {
            var id = Guid.NewGuid();
            var face = new ChequeFace(id,f.PartyId,"Atlas","Bank","1001",today,80000m,"EGP");
            await Send(Route(id),new InstrumentCommand("Received",0,today,"Safe",Key(),face));
            await Send(Route(id),new InstrumentCommand("Presented",1,today,"Bank",reference,TreasuryAccountId:accountId));
            return id;
        }
        var series = await Present();
        var statement = await Send($"{banking}/treasury-accounts/{accountId}/statements/import{scope}",new
        {
            statementNumber = Key(), openingDate = today, closingDate = today, currencyCode = "EGP",
            openingBalance = 0m, closingBalance = 0m, sourceType = "Manual", sourceReference = reference,
            lines = new List<string> { "Credit","Debit" }.Select(direction => new
                { externalLineId = Key(), bookingDate = today, direction, amount = 80000m, currencyCode = "EGP", reference })
        });
        var statementPath = $"{banking}/statements/{statement.GetProperty("id").GetGuid()}";
        using var lines = await client.GetAsync($"{statementPath}/lines{scope}");
        lines.EnsureSuccessStatusCode();
        var items = (await ReadJsonAsync(lines)).GetProperty("items");
        Guid Line(string direction) => items.EnumerateArray().Single(i => i.GetProperty("direction").GetString() == direction).GetProperty("id").GetGuid();
        var credit = Line("Credit");
        var debit = Line("Debit");
        async Task Reject(Guid id, InstrumentCommand command)
        {
            using var denied = await PostAsync(client,Route(id),Key(),command);
            Assert.False(denied.IsSuccessStatusCode);
            Assert.Contains("payments.instrument_bank_evidence_invalid",await denied.Content.ReadAsStringAsync());
        }
        var clear = new InstrumentCommand("ClearanceReported",2,today,"Bank",reference,StatementLineId:credit);
        await Reject(series,clear);
        await Send($"{statementPath}/validate{scope}",new { requireBalanceContinuity = true });
        await Reject(series,clear);
        await Send($"{banking}/statement-lines/{credit}/classify{scope}",new { classification = "Receipt" });
        await Send($"{banking}/statement-lines/{debit}/classify{scope}",new { classification = "ReturnedCheque" });
        await Reject(series,clear with { StatementLineId = debit });
        var key = Key();
        var first = await Send(Route(series),clear,key);
        Assert.Equal("ClearanceEvidenceMatched",first.GetProperty("state").GetString());
        Assert.Equal("Restricted",first.GetProperty("financialEffect").GetString());
        Assert.Equal(credit,first.GetProperty("bankEvidence").GetProperty("statementLineId").GetGuid());
        await Reject(await Present(),clear);
        var returned = await Send(Route(series),new InstrumentCommand("Returned",3,today,"Bank",reference,StatementLineId:debit));
        Assert.Equal("Returned",returned.GetProperty("state").GetString());
        Assert.Equal(debit,returned.GetProperty("bankEvidence").GetProperty("statementLineId").GetGuid());
        Assert.Equal("Restricted",returned.GetProperty("financialEffect").GetString());
        Assert.Equal(3,(await Send(Route(series),clear,key)).GetProperty("version").GetInt32());
        using var history = await client.GetAsync(Route(series));
        var events = await ReadJsonAsync(history);
        Assert.Equal(4,events.GetArrayLength());
        Assert.Equal(80000m,events[2].GetProperty("bankEvidence").GetProperty("amount").GetDecimal());
        Assert.Equal("ReturnedCheque",events[3].GetProperty("bankEvidence").GetProperty("classification").GetString());
        var check = $"{Route(series)}/4/bank-evidence";
        using var matched = await client.GetAsync(check);
        Assert.Equal("Verified",(await ReadJsonAsync(matched)).GetProperty("status").GetString());
        await Send($"{banking}/statement-lines/{debit}/classify{scope}",new { classification = "Other" });
        using var changed = await client.GetAsync(check);
        var comparison = await ReadJsonAsync(changed);
        Assert.Equal("ReconciliationRequired",comparison.GetProperty("status").GetString());
        Assert.Equal("ReturnedCheque",comparison.GetProperty("recorded").GetProperty("classification").GetString());
        Assert.Equal("Other",comparison.GetProperty("current").GetProperty("classification").GetString());
    }
}
