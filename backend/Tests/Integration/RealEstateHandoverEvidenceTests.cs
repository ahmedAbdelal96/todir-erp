using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task R09HandoverEvidenceRejectsUnverifiedDocumentAndUnknownDownload()
    {
        var (runtime,admin)=RequireConnections();
        using var factory=CreateFactory(runtime);
        using var client=factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false,HandleCookies=true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var root=$"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}/contracts";
        using var response=await client.GetAsync(root+"?state=Recorded");
        response.EnsureSuccessStatusCode();
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        var sale=(await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()
            .First(s=>s.GetProperty("signedOn").Deserialize<DateOnly>()<=today &&
                s.GetProperty("legalEffectState").GetString() is not ("Blocked" or "Rejected"));
        var url=$"{root}/{sale.GetProperty("id").GetGuid()}/handover";
        using var before=await client.GetAsync(url);
        before.EnsureSuccessStatusCode();
        var position=await ReadJsonAsync(before);
        using var attempt=await PostAsync(client,url+"/events",Guid.NewGuid().ToString("D"),new
        {
            eventKind="ReadinessEvidence",occurredOn=today,evidenceReference="External inspection",fileRef=Guid.NewGuid()
        });
        Assert.Equal(HttpStatusCode.Conflict,attempt.StatusCode);
        Assert.Equal("realestate.handover_file_unavailable",(await ReadJsonAsync(attempt)).GetProperty("code").GetString());
        using var after=await client.GetAsync(url);
        after.EnsureSuccessStatusCode();
        Assert.Equal(position.GetProperty("events").GetRawText(),(await ReadJsonAsync(after)).GetProperty("events").GetRawText());
        using var download=await client.GetAsync($"{url}/events/{Guid.NewGuid()}/download");
        Assert.Equal(HttpStatusCode.NotFound,download.StatusCode);
    }
}
