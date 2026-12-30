using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Invoicing.Entities;
using Modules.Invoicing.Services;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Shared.Contracts.Subledger;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task CollectionRoutesHaveOpenApiContractsAndRequireAuthentication()
    {
        var (runtime,_) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var anonymous = await client.GetAsync($"/api/v1/real-estate-development/legal-entities/{AtlasEntity}/collections?agingDate=2026-12-29");
        Assert.Equal(HttpStatusCode.Unauthorized,anonymous.StatusCode);
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var paths = (await ReadJsonAsync(response)).GetProperty("paths");
        const string root = "/api/v1/real-estate-development/legal-entities/{legalEntityId}";
        foreach (var route in new[] { "/credit-reservations/reserve","/credit-reservations/release","/issued-obligations","/receipt-applications","/contracts/{contractId}/schedule-events",
            "/contracts/{contractId}/amendments/preview","/contracts/{contractId}/amendments" })
            Assert.True(paths.GetProperty(root + route).GetProperty("post").TryGetProperty("requestBody",out _));
        foreach (var route in new[] { "/collections","/collections/customers/{buyerId}/sources","/contracts/{contractId}/issued-obligations",
            "/contracts/{contractId}/credit-reservations","/contracts/{contractId}/amendments/{reviewId}",
            "/contracts/{contractId}/amendments","/contracts/{contractId}/amendments/{reviewId}/refund" })
            Assert.True(paths.GetProperty(root + route).GetProperty("get").GetProperty("responses").TryGetProperty("200",out _));
        Assert.True(paths.GetProperty("/api/v1/payments/legal-entities/{entityId}/instruments/{seriesId}/events").TryGetProperty("post",out _));
        Assert.True(paths.GetProperty("/api/v1/payments/legal-entities/{entityId}/instruments/{seriesId}/events/{version}/bank-evidence").TryGetProperty("get",out _));
        foreach (var direction in new[] { "incoming","outgoing" })
            Assert.True(paths.GetProperty("/api/v1/payments/legal-entities/{entityId}/instruments/batches/"+direction).TryGetProperty("post",out _));
    }

    [Fact]
    public async Task T07IssuedObligationsExcludeUnprovenEventsFromAging()
    {
        var (runtime,admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var (development,_,_,right,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"EVENT");
        var buyer = (await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin)).PartyId;
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        using var sale = await PostAsync(client,url + "/contracts",Guid.NewGuid().ToString(),new
        {
            developmentId = development,propertyRightId = right,contractNumber = $"EV-{Guid.NewGuid():N}",
            signedOn = today,evidenceReference = "Signed trigger agreement",currencyCode = "EGP",totalConsideration = 80000m,
            parties = new[] { new { partyId = buyer,roleCode = "Buyer",ownershipShare = 100m,liabilityBasis = "Individual" } },
            schedule = new[] { new { sequence = 1,amount = 80000m,currencyCode = "EGP",dueDateBasis = "EventTriggered",
                componentCode = "INSTALLMENT",triggerReference = "CERTIFICATE-07" } }
        });
        sale.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(sale)).GetProperty("id").GetGuid();
        var path = $"{url}/contracts/{id}/schedule-events";
        using var before = await client.GetAsync($"{url}/collections?contractId={id}&agingDate={today.AddDays(30):yyyy-MM-dd}");
        var row = (await ReadJsonAsync(before)).GetProperty("items")[0];
        Assert.Equal("Conditional",row.GetProperty("maturity").GetString());
        Assert.Equal(JsonValueKind.Null,row.GetProperty("outstanding").ValueKind);
        var key = Guid.NewGuid().ToString();
        object Occurrence(string trigger) => new { revision = 1,sequence = 1,occurrenceDate = today,triggerReference = trigger,evidenceReference = "Signed certificate 07" };
        using var invalid = await PostAsync(client,path,key,Occurrence("CERTIFICATE-08"));
        Assert.Equal(HttpStatusCode.Conflict,invalid.StatusCode);
        using var valid = await PostAsync(client,path,key,Occurrence("CERTIFICATE-07"));
        valid.EnsureSuccessStatusCode();
        using var replay = await PostAsync(client,path,key,Occurrence("CERTIFICATE-07"));
        replay.EnsureSuccessStatusCode();
        using var after = await client.GetAsync($"{url}/contracts/{id}/installments");
        Assert.Equal(today,(await ReadJsonAsync(after)).GetProperty("installments")[0].GetProperty("dueDate").Deserialize<DateOnly>());
        using var other = await client.GetAsync(url.Replace(AtlasEntity.ToString(),DeltaEntity.ToString(),StringComparison.Ordinal) +
            $"/collections?contractId={id}&agingDate={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.Forbidden,other.StatusCode);
    }

    [Theory]
    [InlineData(false,"F03")]
    [InlineData(true,"F03")]
    [InlineData(false,"F04")]
    [InlineData(false,"F05")]
    public async Task T07IssuedObligationsReconcileWithOneSplitReceiptAndRetainedCredit(bool separateContracts,string scenario)
    {
        var (runtime, admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin, client, AtlasTenant, "admin@atlas.com");
        var f = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        Assert.Equal(AtlasEntity, f.LegalEntityId);
        var (development, version, _, right, _, _) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T07");
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ct = CancellationToken.None;
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var paymentUrl = $"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        var ledger = factory.Services.GetRequiredService<ISubledgerCapabilities>();
        var product = await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin,f.TenantId,f.PartyId);
        var term = (Guid)(await ScalarAsync(admin,AtlasTenant,
            "select id from foundation_finbase.payment_term where tenant_id=$1 and code='SPLIT50' and status='Active'",f.TenantId))!;
        static string Key() => $"t07-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route, object payload, string key)
        {
            using var response = await PostAsync(client,route.StartsWith("/api/",StringComparison.Ordinal) ? route : url + route,key,payload);
            Assert.True(response.IsSuccessStatusCode, $"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }

        var claim = await Send("/holds",new { developmentId = development, propertyRightIds = new[] { right },
            customerPartyId = f.PartyId, holdMinutes = 60, sourceReference = "T07", expectedDevelopmentVersion = version },Key());
        await Send($"/holds/{claim.GetProperty("claimId").GetGuid()}/confirm",new { reservationNumber = Key(), expectedVersion = 1L },Key());
        using var reservations = await client.GetAsync($"{url}/reservations?developmentId={development}");
        var reservationId = (await ReadJsonAsync(reservations)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var deposit = await Receive("20000.00");
        await Send($"/reservations/{reservationId}/deposit",new { paymentId = deposit,expectedVersion = 1L },Key());
        var contract = await Send("/contracts",new
        {
            reservationId,
            developmentId = development, propertyRightId = right, contractNumber = Key(), signedOn = today,
            evidenceReference = "SIGNED-T07", currencyCode = "EGP", totalConsideration = separateContracts ? 80000m : 160000m,
            parties = new[] { new { partyId = f.PartyId, roleCode = "Buyer", ownershipShare = 100m, liabilityBasis = "Individual" } },
            schedule = Enumerable.Range(1,separateContracts ? 1 : 2).Select(i => new { sequence = i, amount = 80000m, currencyCode = "EGP",
                dueDateBasis = "FixedDate", dueDate = today.AddDays((i-1)*30), componentCode = "INSTALLMENT" })
        },Key());
        var contractId = contract.GetProperty("id").GetGuid();
        var secondContractId = contractId;
        if (separateContracts)
        {
            var (otherDev,_,_,otherRight,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T07B");
            var second = await Send("/contracts",new
            {
                developmentId = otherDev,propertyRightId = otherRight,contractNumber = Key(),signedOn = today,
                evidenceReference = "SIGNED-T07B",currencyCode = "EGP",totalConsideration = 80000m,
                parties = new[] { new { partyId = f.PartyId,roleCode = "Buyer",ownershipShare = 100m,liabilityBasis = "Individual" } },
                schedule = new[] { new { sequence = 1,amount = 80000m,currencyCode = "EGP",dueDateBasis = "FixedDate",
                    dueDate = today.AddDays(30),componentCode = "INSTALLMENT" } }
            },Key());
            secondContractId = second.GetProperty("id").GetGuid();
            Assert.NotEqual(contractId,secondContractId);
        }
        Assert.Equal(deposit,contract.GetProperty("depositPaymentId").GetGuid());
        var first = await Receive("50000.00");
        var hold = new Shared.Contracts.Payments.CreditHold(Guid.NewGuid(),contractId,1,1,first,50000m);
        var reserveKey = Key();
        const string reserve = "/credit-reservations/reserve";
        const string release = "/credit-reservations/release";
        if (separateContracts)
        {
            using var limited = factory.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await ResetAndLoginAsync(admin,limited,AtlasTenant,"sales@atlas.com");
            using var unauthorized = await PostAsync(limited,url+reserve,Key(),hold);
            Assert.Equal(HttpStatusCode.Forbidden,unauthorized.StatusCode);
            using var foreign = await PostAsync(client,url.Replace(AtlasEntity.ToString(),DeltaEntity.ToString(),StringComparison.Ordinal)+reserve,Key(),hold);
            Assert.Equal(HttpStatusCode.Forbidden,foreign.StatusCode);
            using var wrongContract = await PostAsync(client,url+reserve,Key(),hold with { ContractId = secondContractId, PaymentId = deposit, Amount = 20000m });
            Assert.Equal(HttpStatusCode.Conflict,wrongContract.StatusCode);
        }
        var candidates = new[] { hold, hold with { Id = Guid.NewGuid() } };
        var attempts = await Task.WhenAll(candidates.Select(c => PostAsync(client,url+reserve,Key(),c)));
        Assert.Single(attempts,r => r.StatusCode == HttpStatusCode.Conflict);
        var winner = Assert.Single(attempts,r => r.IsSuccessStatusCode);
        var locked = candidates[Array.IndexOf(attempts,winner)];
        foreach (var response in attempts) response.Dispose();
        using var reversal = await PostAsync(client,$"{paymentUrl}/{first}/reverse",Key(),new ReversePaymentRequest(today,today,"Held receipt"));
        Assert.Equal(HttpStatusCode.Conflict,reversal.StatusCode);
        var releaseKey = Key();
        for (var n = 0; n < 2; n++)
            Assert.Equal("Released",(await Send(release,locked,releaseKey)).GetProperty("state").GetString());
        hold = hold with { Id = Guid.NewGuid() };
        for (var n = 0; n < 2; n++)
            Assert.Equal("Reserved",(await Send(reserve,hold,reserveKey)).GetProperty("state").GetString());
        using var changedHold = await PostAsync(client,url+reserve,reserveKey,hold with { Amount = 1m });
        Assert.Equal(HttpStatusCode.Conflict,changedHold.StatusCode);
        var draftId = await invoicing.CreateDraftAsync(AtlasTenant,f.ActorId,f.MembershipId,
            new(AtlasEntity,null,f.PartyId,null,today,today,today,null,"EGP",term,null,
                [new(product.ProductVariantId,product.UnitOfMeasureId,product.UnitCode,"T07 issued invoice","1","160000.00","0",null,"T07 agreement")]),
            InvoiceDirection.Receivable,Guid.NewGuid(),ct);
        var draft = await invoicing.GetDraftAsync(AtlasTenant,AtlasEntity,draftId,ct);
        var invoice = await invoicing.FinalizeAsync(AtlasTenant,f.ActorId,f.MembershipId,draftId,AtlasEntity,
            new(draft.Version,Key()),Guid.NewGuid(),ct);
        Assert.Equal(2, invoice.OpenItemIds.Count);
        foreach (var id in invoice.OpenItemIds)
        {
            var item = (await ledger.GetOpenItemAsync(AtlasTenant,new(AtlasEntity),id,ct))!;
            var link = new { contractId = item.DueDate == today ? contractId : secondContractId, revision = 1,
                sequence = item.DueDate == today || separateContracts ? 1 : 2, invoiceId = draftId,
                openItemId = id, buyerId = f.PartyId, evidence = "Signed invoice schedule reconciliation" };
            var key = Key();
            await Send("/issued-obligations",link,key);
            await Send("/issued-obligations",link,key);
            using var duplicate = await PostAsync(client,url + "/issued-obligations",Key(),link);
            Assert.Equal(HttpStatusCode.Conflict,duplicate.StatusCode);
        }

        async Task<Guid> Receive(string amount)
        {
            var receipt = await Send(paymentUrl + "/incoming",
                new CreatePaymentRequest(AtlasEntity,null,PaymentType.CustomerReceipt,f.PartyId,amount,"EGP",PaymentMethod.BankTransfer,
                    f.PaymentAccountId,today,today,null,null,null,null,null,null),Key());
            var id = receipt.GetProperty("id").GetGuid();
            await Send($"{paymentUrl}/{id}/complete",new {},Key());
            return id;
        }
        object Target(int sequence,decimal amount) => new { contractId = sequence == 1 ? contractId : secondContractId,
            revision = 1,sequence = separateContracts ? 1 : sequence,amount };
        async Task<JsonElement> Positions()
        {
            using var response = await client.GetAsync($"{url}/contracts/{contractId}/issued-obligations");
            response.EnsureSuccessStatusCode();
            return await ReadJsonAsync(response);
        }
        if (scenario != "F03")
        {
            await Send(release,hold,Key());
            var pair = scenario == "F04";
            var receiptId = await Receive(pair ? "100000.00" : "80000.00");
            var allocation = new { paymentId = receiptId,applicationDate = today,settlementDate = today,
                lines = pair ? new[] { Target(1,50000m),Target(2,40000m) } : new[] { Target(1,60000m) } };
            var allocationKey = Key();
            await Send("/receipt-applications",allocation,allocationKey);
            Assert.True((await Send("/receipt-applications",allocation,allocationKey)).GetProperty("alreadyApplied").GetBoolean());
            var balances = await Positions();
            Assert.Equal(pair ? 30000m : 20000m,balances[0].GetProperty("outstanding").GetDecimal());
            Assert.Equal(pair ? 40000m : 80000m,balances[1].GetProperty("outstanding").GetDecimal());
            var apps = balances.EnumerateArray().SelectMany(r => r.GetProperty("applications").EnumerateArray()).ToArray();
            Assert.Equal(pair ? 2 : 1,apps.Length);
            Assert.All(apps,a =>
            {
                Assert.Equal(receiptId,a.GetProperty("creditReference").GetGuid());
                Assert.Equal(pair ? 10000m : 20000m,a.GetProperty("creditRemaining").GetDecimal());
            });
            return;
        }
        var ordinary = new { paymentId = first,applicationDate = today,settlementDate = today,lines = new[] { Target(1,50000m) } };
        using var blocked = await PostAsync(client,url+"/receipt-applications",Key(),ordinary);
        Assert.Equal(HttpStatusCode.Conflict,blocked.StatusCode);
        var spend = new { ordinary.paymentId,ordinary.applicationDate,ordinary.settlementDate,ordinary.lines,reservationId = hold.Id };
        var spendKey = Key();
        var batch = await Send("/receipt-applications",spend,spendKey);
        Assert.True((await Send("/receipt-applications",spend,spendKey)).GetProperty("alreadyApplied").GetBoolean());
        using var afterSpend = await PostAsync(client,url+release,Key(),hold);
        Assert.Equal(HttpStatusCode.Conflict,afterSpend.StatusCode);
        using var snapshots = await client.GetAsync($"{url}/contracts/{contractId}/credit-reservations");
        snapshots.EnsureSuccessStatusCode();
        var holds = await ReadJsonAsync(snapshots);
        Assert.Equal(2,holds.GetArrayLength());
        Assert.Contains(holds.EnumerateArray(),r => r.GetProperty("state").GetString()=="Consumed" &&
            r.GetProperty("applicationBatchId").GetGuid()==batch.GetProperty("batchId").GetGuid());
        Assert.Equal(30000m,(await Positions())[0].GetProperty("outstanding").GetDecimal());
        var split = await Receive("100000.00");
        using var excess = await PostAsync(client,url+"/receipt-applications",Key(),new
            { paymentId = split,applicationDate = today,settlementDate = today,lines = new[] { Target(1,50000m) } });
        Assert.Equal(HttpStatusCode.Conflict,excess.StatusCode);
        Assert.Equal(30000m,(await Positions())[0].GetProperty("outstanding").GetDecimal());
        var command = new { paymentId = split,applicationDate = today,settlementDate = today,lines = new[] { Target(1,30000m),Target(2,60000m) } };
        var operation = Key();
        var race = await Task.WhenAll(Send("/receipt-applications",command,operation),Send("/receipt-applications",command,operation));
        var applied = race.Single(r => !r.GetProperty("alreadyApplied").GetBoolean());
        var retry = race.Single(r => r.GetProperty("alreadyApplied").GetBoolean());
        Assert.Equal(applied.GetProperty("batchId").GetGuid(),retry.GetProperty("batchId").GetGuid());
        Assert.True(retry.GetProperty("alreadyApplied").GetBoolean());
        using var changed = await PostAsync(client,url + "/receipt-applications",operation,
            new { paymentId = split,applicationDate = today,settlementDate = today,lines = new[] { Target(2,1m) } });
        Assert.Equal(HttpStatusCode.Conflict,changed.StatusCode);
        using var overdraw = await PostAsync(client,url + "/receipt-applications",Key(),
            new { paymentId = split,applicationDate = today,settlementDate = today,lines = new[] { Target(2,10001m) } });
        Assert.Equal(HttpStatusCode.Conflict,overdraw.StatusCode);
        var rows = await Positions();
        Assert.Equal(0m,rows[0].GetProperty("outstanding").GetDecimal());
        if (separateContracts)
        {
            using var secondRead = await client.GetAsync($"{url}/contracts/{secondContractId}/issued-obligations");
            var other = await ReadJsonAsync(secondRead);
            Assert.Equal(20000m,other[0].GetProperty("outstanding").GetDecimal());
            var linked = new[] { rows[0],other[0] }.SelectMany(r => r.GetProperty("applications").EnumerateArray())
                .Where(a => a.GetProperty("creditReference").GetGuid() == split).ToArray();
            Assert.Equal(2,linked.Length);
            Assert.Single(linked.Select(a => a.GetProperty("creditItemId").GetGuid()).Distinct());
            Assert.Equal(90000m,linked.Sum(a => a.GetProperty("applied").GetDecimal()));
            Assert.All(linked,a => Assert.Equal(10000m,a.GetProperty("creditRemaining").GetDecimal()));
            return;
        }
        Assert.Equal(20000m,rows[1].GetProperty("outstanding").GetDecimal());
        var sources = rows.EnumerateArray().SelectMany(r => r.GetProperty("applications").EnumerateArray())
            .Where(a => a.GetProperty("creditReference").GetGuid() == split).ToArray();
        Assert.Equal(2,sources.Length);
        Assert.Equal(90000m,sources.Sum(a => a.GetProperty("applied").GetDecimal()));
        Assert.Single(sources.Select(a => a.GetProperty("creditItemId").GetGuid()).Distinct());
        Assert.All(sources,a => Assert.Equal(10000m,a.GetProperty("creditRemaining").GetDecimal()));
        var firstApplication = rows[0].GetProperty("applications").EnumerateArray()
            .Single(a => a.GetProperty("creditReference").GetGuid() == first).GetProperty("applicationId").GetGuid();
        var reversalKey = Key();
        await Send($"/api/v1/subledger/applications/{firstApplication}/reverse",
            new ReverseApplicationCommand(new(AtlasEntity),firstApplication,reversalKey,today,"T07 correction",f.ActorId,Guid.NewGuid()),reversalKey);
        await Send($"{paymentUrl}/{first}/reverse",new ReversePaymentRequest(today,today,"T07 correction"),Key());
        var corrected = (await Positions())[0];
        Assert.Equal(50000m,corrected.GetProperty("outstanding").GetDecimal());
        Assert.Contains(corrected.GetProperty("applications").EnumerateArray(),
            a => a.GetProperty("applicationId").GetGuid() == firstApplication && a.GetProperty("reversedOn").Deserialize<DateOnly>() == today);
        var carry = new { paymentId = deposit, applicationDate = today, settlementDate = today, lines = new[] { Target(1,20000m) } };
        var carryKey = Key();
        await Send("/receipt-applications",carry,carryKey);
        Assert.True((await Send("/receipt-applications",carry,carryKey)).GetProperty("alreadyApplied").GetBoolean());
        var final = (await Positions())[0];
        Assert.Equal(30000m,final.GetProperty("outstanding").GetDecimal());
        Assert.Single(final.GetProperty("applications").EnumerateArray(),a => a.GetProperty("creditReference").GetGuid() == deposit);

        var series = Guid.NewGuid();
        var instrumentRoute = $"{paymentUrl}/instruments/{series}/events";
        var debt = final.GetProperty("obligation").GetProperty("openItemId").GetGuid();
        var face = new ChequeFace(series,f.PartyId,"Atlas","Bank","1001",today,30000m,"EGP",[new(debt,30000m)]);
        async Task CheckPaper(string state, decimal amount)
        {
            using var response = await client.GetAsync($"{url}/collections?contractId={contractId}&buyerId={f.PartyId}&agingDate={today:yyyy-MM-dd}");
            response.EnsureSuccessStatusCode();
            var items = (await ReadJsonAsync(response)).GetProperty("items");
            Assert.Equal(30000m,items[0].GetProperty("outstanding").GetDecimal());
            var instrument = Assert.Single(items[0].GetProperty("instruments").EnumerateArray());
            Assert.Equal(series,instrument.GetProperty("seriesId").GetGuid());
            Assert.Equal(state,instrument.GetProperty("state").GetString());
            Assert.Equal(amount,instrument.GetProperty("activeCoverage").GetDecimal());
            Assert.Empty(items[1].GetProperty("instruments").EnumerateArray());
        }
        var received = new InstrumentCommand("Received",0,today.AddDays(-1),"Safe A","receipt-1",face);
        foreach (var invalid in new[] { face with { Allocations = [new(debt,30001m)] },
            face with { Allocations = [new(Guid.NewGuid(),30000m)] },
            face with { Allocations = [new(debt,10000m),new(debt,20000m)] } })
        {
            using var rejected = await PostAsync(client,instrumentRoute,Key(),received with { Face = invalid });
            Assert.False(rejected.IsSuccessStatusCode);
            Assert.Contains("payments.instrument_allocation_invalid",await rejected.Content.ReadAsStringAsync());
        }
        var receiptKey = Key();
        var paper = await Send(instrumentRoute,received,receiptKey);
        Assert.Equal("PendingMaturity",paper.GetProperty("state").GetString());
        await CheckPaper("PendingMaturity",30000m);
        var competing = Guid.NewGuid();
        using var duplicateCoverage = await PostAsync(client,$"{paymentUrl}/instruments/{competing}/events",Key(),
            received with { Face = face with { InstrumentId = competing,NumberLastFour = "4001" } });
        Assert.Contains("payments.instrument_allocation_invalid",await duplicateCoverage.Content.ReadAsStringAsync());
        using var early = await PostAsync(client,instrumentRoute,Key(),new InstrumentCommand("Presented",1,today.AddDays(-1),"Bank","early"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity,early.StatusCode);
        await Send(instrumentRoute,new InstrumentCommand("Transferred",1,today,"Treasury","handoff-1"),Key());
        await Send(instrumentRoute,new InstrumentCommand("Presented",2,today,"Bank","submission-1"),Key());
        await Send(instrumentRoute,new InstrumentCommand("Returned",3,today,"Treasury","return-1"),Key());
        await CheckPaper("Returned",0m);
        var replacement = face with { InstrumentId = Guid.NewGuid(),NumberLastFour = "1002" };
        var replaced = await Send(instrumentRoute,new InstrumentCommand("Replaced",4,today,"Treasury","replacement-1",replacement),Key());
        Assert.Equal(series,replaced.GetProperty("replacedInstrumentId").GetGuid());
        await Send(instrumentRoute,new InstrumentCommand("Presented",5,today,"Bank","submission-2"),Key());
        var reported = await Send(instrumentRoute,new InstrumentCommand("ClearanceReported",6,today,"Bank","bank-reference-2"),Key());
        await CheckPaper("AwaitingBankVerification",30000m);
        Assert.Equal("AwaitingBankVerification",reported.GetProperty("state").GetString());
        Assert.Equal("Restricted",reported.GetProperty("financialEffect").GetString());
        Assert.Equal(1,(await Send(instrumentRoute,received,receiptKey)).GetProperty("version").GetInt32());
        using var stale = await PostAsync(client,instrumentRoute,Key(),new InstrumentCommand("Returned",6,today,"Treasury","stale"));
        Assert.Equal(HttpStatusCode.Conflict,stale.StatusCode);
        using var history = await client.GetAsync(instrumentRoute);
        Assert.Equal(7,(await ReadJsonAsync(history)).GetArrayLength());
        Assert.Equal(final.GetRawText(),(await Positions())[0].GetRawText());
        using var statement = await client.GetAsync($"{url}/collections?contractId={contractId}&buyerId={f.PartyId}&agingDate={today:yyyy-MM-dd}");
        statement.EnsureSuccessStatusCode();
        var report = await ReadJsonAsync(statement);
        Assert.Equal("VerifiedPage",report.GetProperty("coverage").GetString());
        Assert.Contains(report.GetProperty("receipts").EnumerateArray(),p => p.GetProperty("paymentId").GetGuid() == first &&
            p.GetProperty("state").GetString() == "Reversed");
        var lines = report.GetProperty("items");
        Assert.Equal(2,lines.GetArrayLength());
        Assert.Equal("Due",lines[0].GetProperty("maturity").GetString());
        Assert.Equal("Future",lines[1].GetProperty("maturity").GetString());
        var unitCode = lines[0].GetProperty("unitCode").GetString()!;
        Assert.Equal(right,lines[0].GetProperty("propertyRightId").GetGuid());
        Assert.Contains(lines[0].GetProperty("buyers").EnumerateArray(),p => p.GetGuid()==f.PartyId);
        var query = $"{url}/collections?agingDate={today:yyyy-MM-dd}&propertyRightId={right}&search={Uri.EscapeDataString(unitCode)}";
        using var window = await client.GetAsync($"{query}&dueFrom={today:yyyy-MM-dd}&dueTo={today:yyyy-MM-dd}&maturity=Due");
        window.EnsureSuccessStatusCode();
        var due = Assert.Single((await ReadJsonAsync(window)).GetProperty("items").EnumerateArray());
        Assert.Equal(30000m,due.GetProperty("outstanding").GetDecimal());
        using var invalidWindow = await client.GetAsync($"{query}&dueFrom={today:yyyy-MM-dd}&dueTo={today.AddDays(-1):yyyy-MM-dd}");
        Assert.False(invalidWindow.IsSuccessStatusCode);
        Assert.Contains("realestate.collection_filter_invalid",await invalidWindow.Content.ReadAsStringAsync());
        Assert.Equal(50000m,lines.EnumerateArray().Sum(l => l.GetProperty("outstanding").GetDecimal()));
        using var customer = await client.GetAsync($"{url}/collections/customers/{f.PartyId}/sources?pageSize=100");
        customer.EnsureSuccessStatusCode();
        var overview = await ReadJsonAsync(customer);
        Assert.DoesNotContain(overview.GetProperty("credits").EnumerateArray(),c =>
            c.GetProperty("paymentId").Deserialize<Guid?>() == first && c.GetProperty("remaining").ValueKind != JsonValueKind.Null);
        Assert.Contains(overview.GetProperty("credits").EnumerateArray(),c =>
            c.GetProperty("paymentId").Deserialize<Guid?>() == split && c.GetProperty("remaining").GetDecimal() == 10000m);
        Assert.Contains(overview.GetProperty("credits").EnumerateArray(),c =>
            c.GetProperty("paymentId").ValueKind == JsonValueKind.Null && c.GetProperty("sourceReference").GetString() == "PAY-DEV-1001");
        Assert.Contains(overview.GetProperty("instruments").EnumerateArray(),i =>
            i.GetProperty("seriesId").GetGuid() == series && i.GetProperty("previouslyReturned").GetBoolean());
    }
}
