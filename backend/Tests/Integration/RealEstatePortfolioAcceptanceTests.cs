using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task R10PortfolioExportObservesSignatureCutoffAndEntityScope()
    {
        var (runtime,admin)=RequireConnections();
        using var factory=CreateFactory(runtime);
        using var client=factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false,HandleCookies=true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var (development,_,_,right,_,buyer)=await SetupReleasedUnitAsync(client,admin,AtlasEntity,"R10");
        var root=$"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        using var created=await PostAsync(client,root+"/contracts",Guid.NewGuid().ToString("N"),new
        {
            developmentId=development,propertyRightId=right,contractNumber=$"R10-{Guid.NewGuid():N}"[..20],
            signedOn=today,evidenceReference="Portfolio contract",currencyCode="EGP",totalConsideration=250000m,
            parties=new[]{new{partyId=buyer,roleCode="Buyer",ownershipShare=100m,liabilityBasis="Individual"}},
            schedule=new[]{new{sequence=1,amount=250000m,currencyCode="EGP",dueDateBasis="ContractDate",componentCode="INSTALLMENT"}}
        });
        created.EnsureSuccessStatusCode();
        var id=(await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        string Query(DateOnly date)=>$"?developmentId={development:D}&currencyCode=EGP&asOfDate={date:yyyy-MM-dd}";
        using var prior=await client.GetAsync(root+"/portfolio"+Query(today.AddDays(-1)));
        prior.EnsureSuccessStatusCode();
        Assert.Equal(0,(await ReadJsonAsync(prior)).GetProperty("contractCount").GetInt32());
        using var export=await client.GetAsync(root+"/portfolio/export"+Query(today));
        export.EnsureSuccessStatusCode();
        Assert.Equal("attachment",export.Content.Headers.ContentDisposition?.DispositionType);
        var result=await ReadJsonAsync(export);
        Assert.Equal(250000m,result.GetProperty("unissuedContractual").GetDecimal());
        Assert.Equal(0m,result.GetProperty("issuedOriginal").GetDecimal());
        Assert.Equal(id,Assert.Single(result.GetProperty("sources").EnumerateArray()).GetProperty("contractId").GetGuid());
        using var denied=await client.GetAsync($"/api/v1/real-estate-development/legal-entities/{DeltaEntity:D}/portfolio/export"+Query(today));
        Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
    }
}
