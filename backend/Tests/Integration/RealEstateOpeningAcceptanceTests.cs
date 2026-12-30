using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Invoicing.Entities;
using Modules.Invoicing.Services;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Projects.DTOs;
using Modules.Projects.Services;
using Modules.Subledger.Services;
using Shared.Contracts.Projects;
using Shared.Contracts.Planning;
using Shared.Contracts.Subledger;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task R10FinalizedOpeningReconcilesWithPendingCheque()
    {
        var (runtime,admin)=RequireConnections();
        using var factory=CreateFactory(runtime);
        using var client=factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false,HandleCookies=true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var fixture=await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var (development,_,_,right,_,_)=await SetupReleasedUnitAsync(client,admin,AtlasEntity,"R10");
        var root=$"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        static string Key()=> $"r09-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route,object body,string key)
        {
            using var response=await PostAsync(client,root+route,key,body);
            Assert.True(response.IsSuccessStatusCode,$"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }
        var sale=await Send("/contracts",new
        {
            developmentId=development,propertyRightId=right,contractNumber=$"R10-{Guid.NewGuid():N}"[..20],
            signedOn=today,evidenceReference="Signed R10 possession contract",currencyCode="EGP",
            totalConsideration=1_200_000m,
            parties=new[]{new{partyId=fixture.PartyId,roleCode="Buyer",ownershipShare=100m,liabilityBasis="Individual"}},
            schedule=new object[]
            {
                new{sequence=1,amount=320_000m,currencyCode="EGP",dueDateBasis="FixedDate",dueDate=(DateOnly?)today,componentCode="DOWNPAYMENT"},
                new{sequence=2,amount=880_000m,currencyCode="EGP",dueDateBasis="FixedDate",dueDate=(DateOnly?)today.AddMonths(6),componentCode="INSTALLMENT"}
            }
        },Key());
        var contractId=sale.GetProperty("id").GetGuid();
        var opening=new {sourceSystem="Legacy",cutoff=today,currency="EGP",historicalControl=290000m,arControl=30000m,
            rows=new[]{new{rowKey=contractId.ToString(),contractId,revision=1,buyerId=fixture.PartyId,
                historicalAggregate=290000m,openingAr=30000m,future=880000m,evidence="Legacy balance",
                pendingChequeReference="Unverified future cheque"}}};
        var openingKey=Key();
        var batch=await Send("/opening-batches",opening,openingKey);
        Assert.Equal("Restricted",batch.GetProperty("state").GetString());
        var batchId=batch.GetProperty("id").GetGuid();
        Assert.Equal(batchId,(await Send("/opening-batches",opening,openingKey)).GetProperty("id").GetGuid());
        foreach(var op in new[]{"validate","commit","retry","reconcile"})
            Assert.Equal("Restricted",(await Send($"/opening-batches/{batchId}/{op}",new{},Key())).GetProperty("state").GetString());
        using var conflict=await PostAsync(client,root+"/opening-batches",openingKey,opening with {arControl=0m});
        Assert.Equal(HttpStatusCode.Conflict,conflict.StatusCode);

        var config=(Guid)(await ScalarAsync(admin,AtlasTenant,
            "select active_configuration_version_id from finance_ledger.ledger_entity_configuration where tenant_id=$1 and legal_entity_id=$2",
            fixture.TenantId,AtlasEntity))!;
        var controls=factory.Services.GetRequiredService<Shared.Contracts.Ledger.ILedgerControlBalanceRead>();
        var sub=factory.Services.GetRequiredService<ISubledgerCapabilities>();
        var configuration=$"configuration:{config:D}";
        var owner=await sub.CreateOpeningSubledgerBatchAsync(AtlasTenant,fixture.MembershipId,
            new(new(AtlasEntity),Key(),today,"EGP",configuration,Key(),fixture.ActorId,Guid.NewGuid()));
        var lines=new List<OpeningSubledgerLineCommand>();
        void Add(string row,SubledgerDirectionContract direction,decimal signed)
        {
            if(signed==0) return;
            var amount=Math.Abs(signed).ToString(System.Globalization.CultureInfo.InvariantCulture);
            lines.Add(new(row,fixture.PartyId,direction,(signed>0)==(direction==SubledgerDirectionContract.Receivable)
                ?SubledgerPolarityContract.Debit:SubledgerPolarityContract.Credit,Key(),today,today,"EGP",amount,
                "EGP",amount,direction.ToString(),"role:"+direction,configuration));
        }
        Add(contractId.ToString(),SubledgerDirectionContract.Receivable,30000m);
        foreach(var direction in Enum.GetValues<SubledgerDirectionContract>())
        {
            var balance=await controls.GetControlBalanceAsync(AtlasTenant,new(AtlasEntity),direction.ToString(),config,today);
            Add(Key(),direction,balance.SignedBaseBalance-(direction==SubledgerDirectionContract.Receivable?30000m:0m));
        }
        await sub.AddOpeningSubledgerLinesAsync(AtlasTenant,fixture.MembershipId,new(AtlasEntity),owner,lines,fixture.ActorId,Guid.NewGuid());
        await sub.FinalizeOpeningSubledgerBatchAsync(AtlasTenant,fixture.MembershipId,new(AtlasEntity),owner,fixture.ActorId,Guid.NewGuid());
        var line=(await sub.GetOpeningSubledgerLinesAsync(AtlasTenant,fixture.MembershipId,new(AtlasEntity),owner))
            .Single(l=>l.RowKey==contractId.ToString());
        var series=Guid.NewGuid();
        var face=new ChequeFace(series,fixture.PartyId,"Atlas","Bank","8354",today.AddDays(30),30000m,"EGP",[new(line.OpenItemId!.Value,30000m)]);
        using var paper=await PostAsync(client,$"/api/v1/payments/legal-entities/{AtlasEntity}/instruments/{series}/events",Key(),
            new InstrumentCommand("Received",0,today,"Safe","Legacy cheque",face));
        Assert.True(paper.IsSuccessStatusCode,await paper.Content.ReadAsStringAsync());
        var resolved=new{opening.sourceSystem,opening.cutoff,opening.currency,opening.historicalControl,opening.arControl,
            subledgerBatchId=owner,rows=new[]{new{rowKey=contractId.ToString(),contractId,revision=1,buyerId=fixture.PartyId,
                historicalAggregate=290000m,openingAr=30000m,future=880000m,evidence="Legacy balance",
                pendingChequeReference=series.ToString(),ownerLineId=line.Id}}};
        var ready=await Send("/opening-batches",resolved,Key());
        Assert.True(ready.GetProperty("state").GetString()=="Validated",ready.GetRawText());
        var route="/opening-batches/"+ready.GetProperty("id").GetGuid();
        foreach(var action in new[]{"commit","retry","reconcile"})
            Assert.Equal("Linked",(await Send(route+"/"+action,new{},Key())).GetProperty("state").GetString());
        Assert.Equal(1L,await ScalarAsync(admin,AtlasTenant,"select count(*) from business_real_estate.opening_link where tenant_id=$1 and contract_id=$2",fixture.TenantId,contractId));
        using var report=await client.GetAsync($"{root}/portfolio?asOfDate={today:yyyy-MM-dd}&currencyCode=EGP&developmentId={development}");
        Assert.True(report.IsSuccessStatusCode,await report.Content.ReadAsStringAsync());
        var totals=await ReadJsonAsync(report);
        Assert.Equal(290000m,totals.GetProperty("historicalAggregate").GetDecimal());
        Assert.Equal(30000m,totals.GetProperty("issuedOutstanding").GetDecimal());
        Assert.Equal(880000m,totals.GetProperty("unissuedContractual").GetDecimal());
    }
}
