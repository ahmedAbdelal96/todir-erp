using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Invoicing.Entities;
using Modules.Invoicing.Services;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    [Fact]
    public async Task T07IssuedObligationsKeepT12RefundAndReleaseSeparate()
    {
        var (runtime,admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var f = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var (dev,version,_,right,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T12");
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var payments = $"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        static string Key() => $"t12-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route,object payload,string? key = null)
        {
            using var response = await PostAsync(client,route,key ?? Key(),payload);
            Assert.True(response.IsSuccessStatusCode,$"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }
        var hold = await Send(url + "/holds",new { developmentId = dev,propertyRightIds = new[] { right },customerPartyId = f.PartyId,
            holdMinutes = 60,sourceReference = "T12",expectedDevelopmentVersion = version });
        await Send($"{url}/holds/{hold.GetProperty("claimId").GetGuid()}/confirm",new { reservationNumber = Key(),expectedVersion = 1L });
        using var list = await client.GetAsync($"{url}/reservations?developmentId={dev}");
        var reservationId = (await ReadJsonAsync(list)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var draft = await Send(payments + "/incoming",new CreatePaymentRequest(AtlasEntity,null,PaymentType.CustomerReceipt,f.PartyId,
            "20000.00","EGP",PaymentMethod.BankTransfer,f.PaymentAccountId,today,today,null,null,null,null,null,null));
        var receipt = draft.GetProperty("id").GetGuid();
        await Send($"{payments}/{receipt}/complete",new {});
        await Send($"{url}/reservations/{reservationId}/deposit",new { paymentId = receipt,expectedVersion = 1L });
        var sale = await Send(url + "/contracts",new
        {
            developmentId = dev,propertyRightId = right,reservationId,contractNumber = Key(),signedOn = today,evidenceReference = "T12 contract",
            currencyCode = "EGP",totalConsideration = 900000m,
            parties = new[] { new { partyId = f.PartyId,roleCode = "Buyer",ownershipShare = 100m,liabilityBasis = "Individual" } },
            schedule = new[] { new { sequence = 1,amount = 900000m,currencyCode = "EGP",dueDateBasis = "FixedDate",
                dueDate = today.AddDays(90),componentCode = "INSTALLMENT" } }
        });
        var contract = $"{url}/contracts/{sale.GetProperty("id").GetGuid()}";
        var path = contract + "/amendments";
        async Task<Guid> Record(string kind,Guid? priorActionId = null,decimal? refundRequested = null)
        {
            var terms = new { kind,priorActionId,refundRequested,expectedRevision = 1,effectiveOn = today,
                reason = "Customer request",authorityReference = "REVIEW-T12",evidenceReference = "REQUEST-T12" };
            var preview = await Send(path + "/preview",terms);
            var command = new { terms,previewToken = preview.GetProperty("previewToken").GetString() };
            var key = Key();
            var saved = await Send(path,command,key);
            Assert.Equal(kind == "Cancellation" ? "PendingReview" : "Restricted",saved.GetProperty("preview").GetProperty("state").GetString());
            var id = saved.GetProperty("id").GetGuid();
            Assert.Equal(id,(await Send(path,command,key)).GetProperty("id").GetGuid());
            using var duplicate = await PostAsync(client,path,Key(),command);
            Assert.Equal(HttpStatusCode.Conflict,duplicate.StatusCode);
            return id;
        }
        var cancellation = await Record("Cancellation");
        var termination = await Record("Termination",cancellation);
        await Record("Release",termination);
        var review = await Record("Refund",cancellation,18000m);
        async Task<JsonElement> Status()
        {
            using var result = await client.GetAsync($"{path}/{review}/refund");
            result.EnsureSuccessStatusCode();
            return await ReadJsonAsync(result);
        }
        Assert.Equal(18000m,(await Status()).GetProperty("remainingRequested").GetDecimal());
        var refund = new CreateRefundRequest(f.PaymentAccountId,PaymentMethod.BankTransfer,"10000.00",today,today,null,$"RE-{review:N}",null);
        var refundKey = Key();
        var refundPath = $"{payments}/{receipt}/refunds";
        var payoutId = (await Send(refundPath,refund,refundKey)).GetProperty("id").GetGuid();
        Assert.Equal(payoutId,(await Send(refundPath,refund,refundKey)).GetProperty("id").GetGuid());
        var pending = await Status();
        Assert.Equal(0m,pending.GetProperty("paid").GetDecimal());
        Assert.Equal(10000m,pending.GetProperty("pending").GetDecimal());
        var completeKey = Key();
        await Send($"{payments}/{payoutId}/complete",new {},completeKey);
        await Send($"{payments}/{payoutId}/complete",new {},completeKey);
        var paid = await Status();
        Assert.Equal(10000m,paid.GetProperty("paid").GetDecimal());
        Assert.Equal(8000m,paid.GetProperty("remainingRequested").GetDecimal());
        Assert.Equal(1,paid.GetProperty("payments").GetArrayLength());
        using var current = await client.GetAsync(contract);
        Assert.Equal("Recorded",(await ReadJsonAsync(current)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task T07IssuedObligationsStayWithOriginalPartyAndRightDuringT10T11Review()
    {
        var (runtime,admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var buyer = (await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin)).PartyId;
        var nextBuyer = (Guid)(await ScalarAsync(admin,AtlasTenant,
            "select party_id from foundation_directory.party_role where tenant_id=$1 and role_code='Customer' and status='Active' and party_id<>$2 limit 1",
            AtlasTenant.Value,buyer))!;
        var (dev,_,_,right,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T10");
        var (targetDev,_,_,target,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T11");
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        static string Key() => $"t10-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route,object payload)
        {
            using var response = await PostAsync(client,route,Key(),payload);
            Assert.True(response.IsSuccessStatusCode,$"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }
        object Sale(Guid developmentId,Guid propertyRightId,Guid partyId) => new
        {
            developmentId,propertyRightId,contractNumber = Key(),signedOn = today,evidenceReference = "Signed agreement",
            currencyCode = "EGP",totalConsideration = 900000m,
            parties = new[] { new { partyId,roleCode = "Buyer",ownershipShare = 100m,liabilityBasis = "Individual" } },
            schedule = new[] { new { sequence = 1,amount = 900000m,currencyCode = "EGP",dueDateBasis = "FixedDate",
                dueDate = today.AddDays(90),componentCode = "INSTALLMENT" } }
        };
        var sale = await Send(url + "/contracts",Sale(dev,right,buyer));
        var contract = $"{url}/contracts/{sale.GetProperty("id").GetGuid()}";
        var path = contract + "/amendments";
        var assignment = new { kind = "Assignment",expectedRevision = 1,effectiveOn = today,reason = "Private transfer proposal",
            authorityReference = "AUTH-T10",evidenceReference = "TRANSFER-T10",newBuyerId = nextBuyer,privateConsideration = 350000m };
        var proposed = await Send(path + "/preview",assignment);
        var recorded = await Send(path,new { terms = assignment,previewToken = proposed.GetProperty("previewToken").GetString() });
        Assert.Equal("PendingReview",recorded.GetProperty("preview").GetProperty("state").GetString());
        Assert.Equal(900000m,proposed.GetProperty("proposedRemaining").GetDecimal());
        Assert.Equal(0m,proposed.GetProperty("applied").GetDecimal());
        var swap = new { kind = "Swap",expectedRevision = 1,effectiveOn = today,reason = "Request replacement apartment",
            authorityReference = "AUTH-T11",evidenceReference = "SWAP-T11",targetRightId = target,replacementPrice = 950000m };
        var preview = await Send(path + "/preview",swap);
        Assert.Equal(50000m,preview.GetProperty("priceDifference").GetDecimal());
        var request = new { terms = swap,previewToken = preview.GetProperty("previewToken").GetString() };
        var reviewed = await Send(path,request);
        Assert.Equal("PendingReview",reviewed.GetProperty("preview").GetProperty("state").GetString());
        var competing = await Send(url + "/contracts",Sale(targetDev,target,nextBuyer));
        Assert.Equal("Recorded",competing.GetProperty("state").GetString());
        using var lost = await PostAsync(client,path,Key(),request);
        Assert.Equal(HttpStatusCode.Conflict,lost.StatusCode);
        using var unchanged = await client.GetAsync(contract);
        var original = await ReadJsonAsync(unchanged);
        Assert.Equal(right,original.GetProperty("propertyRightId").GetGuid());
        Assert.Equal(buyer,original.GetProperty("parties")[0].GetProperty("partyId").GetGuid());
        Assert.Equal("Recorded",original.GetProperty("state").GetString());
        var collision = await Send(url + "/contracts",Sale(dev,right,nextBuyer));
        Assert.Equal("Disputed",collision.GetProperty("state").GetString());
    }

    [Fact]
    public async Task T07IssuedObligationsSurviveT08RescheduleAndT09ConcessionReview()
    {
        var (runtime,admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var f = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var buyer = (Guid)(await ScalarAsync(admin,AtlasTenant,"""
            select i.party_id from business_invoicing.invoice i
            join foundation_directory.party_role r on i.tenant_id=r.tenant_id and r.party_id=i.party_id and r.role_code='Customer' and r.status='Active'
            where i.tenant_id=$1 and i.legal_entity_id=$2 and i.lifecycle_state='Draft' and i.direction='Receivable'
              and i.party_id<>$3 order by i.party_id limit 1
            """,f.TenantId,AtlasEntity,f.PartyId))!;
        var (development,_,_,right,_,_) = await SetupReleasedUnitAsync(client,admin,AtlasEntity,"T08");
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var paymentUrl = $"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ct = CancellationToken.None;
        static string Key() => $"t08-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route, object body, string? key = null)
        {
            using var response = await PostAsync(client,route,key ?? Key(),body);
            Assert.True(response.IsSuccessStatusCode,$"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }
        object Row(int sequence,decimal amount,int days) => new { sequence,amount,currencyCode = "EGP",
            dueDateBasis = "FixedDate",dueDate = today.AddDays(days),componentCode = "INSTALLMENT" };
        var sale = await Send(url + "/contracts",new
        {
            developmentId = development,propertyRightId = right,contractNumber = Key(),signedOn = today,
            evidenceReference = "T08 Signed agreement",currencyCode = "EGP",totalConsideration = 1200000m,
            parties = new[] { new { partyId = buyer,roleCode = "Buyer",ownershipShare = 100m,liabilityBasis = "Individual" } },
            schedule = new[] { Row(1,240000m,0),Row(2,80000m,0),Row(3,880000m,365) }
        });
        var contractId = sale.GetProperty("id").GetGuid();
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var product = await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin,f.TenantId,buyer);
        var term = (Guid)(await ScalarAsync(admin,AtlasTenant,
            "select id from foundation_finbase.payment_term where tenant_id=$1 and code='CASH' and status='Active'",f.TenantId))!;
        async Task Issue(int sequence,string amount)
        {
            var draftId = await invoicing.CreateDraftAsync(AtlasTenant,f.ActorId,f.MembershipId,
                new(AtlasEntity,null,buyer,null,today,today,today,null,"EGP",term,null,
                    [new(product.ProductVariantId,product.UnitOfMeasureId,product.UnitCode,"Issued agreement","1",amount,"0",null,"Approved price")]),
                InvoiceDirection.Receivable,Guid.NewGuid(),ct);
            var draft = await invoicing.GetDraftAsync(AtlasTenant,AtlasEntity,draftId,ct);
            var invoice = await invoicing.FinalizeAsync(AtlasTenant,f.ActorId,f.MembershipId,draftId,AtlasEntity,
                new(draft.Version,Key()),Guid.NewGuid(),ct);
            await Send(url + "/issued-obligations",new { contractId,revision = 1,sequence,invoiceId = draftId,
                openItemId = Assert.Single(invoice.OpenItemIds),buyerId = buyer,evidence = "Signed T08 invoice reconciliation" });
        }
        await Issue(1,"240000.00");
        await Issue(2,"80000.00");
        var receipt = await Send(paymentUrl + "/incoming",new CreatePaymentRequest(AtlasEntity,null,PaymentType.CustomerReceipt,buyer,
            "290000.00","EGP",PaymentMethod.BankTransfer,f.PaymentAccountId,today,today,null,null,null,null,null,null));
        var paymentId = receipt.GetProperty("id").GetGuid();
        await Send($"{paymentUrl}/{paymentId}/complete",new {});
        await Send(url + "/receipt-applications",new { paymentId,applicationDate = today,settlementDate = today,
            lines = new[] { new { contractId,revision = 1,sequence = 1,amount = 240000m },new { contractId,revision = 1,sequence = 2,amount = 50000m } } });
        var path = $"{url}/contracts/{contractId}/amendments";
        var protectedRow = new { kind = "Reschedule",expectedRevision = 1,effectiveOn = today,reason = "Issued row protection",
            authorityReference = "Agreement-01",evidenceReference = "Signed-01",sequences = new[] { 2 },
            replacements = new[] { Row(4,80000m,30) } };
        var denied = await Send(path + "/preview",protectedRow);
        Assert.Equal("Restricted",denied.GetProperty("state").GetString());
        var terms = new { kind = "Reschedule",expectedRevision = 1,effectiveOn = today,reason = "Customer requested monthly schedule",
            authorityReference = "Agreement-01",evidenceReference = "Signed-01",sequences = new[] { 3 },
            replacements = Enumerable.Range(1,8).Select(i => Row(3+i,110000m,i*30)) };
        var preview = await Send(path + "/preview",terms);
        Assert.Equal("CommercialRevision",preview.GetProperty("state").GetString());
        Assert.Equal(290000m,preview.GetProperty("applied").GetDecimal());
        Assert.Equal(30000m,preview.GetProperty("confirmedOpen").GetDecimal());
        var key = Key();
        var command = new { terms,previewToken = preview.GetProperty("previewToken").GetString() };
        var change = await Send(path,command,key);
        var replay = await Send(path,command,key);
        Assert.Equal(change.GetProperty("id").GetGuid(),replay.GetProperty("id").GetGuid());
        using var stale = await PostAsync(client,path,Key(),command);
        Assert.Equal(HttpStatusCode.Conflict,stale.StatusCode);
        var early = new { kind = "EarlySettlement",expectedRevision = 2,effectiveOn = today,reason = "Review settlement offer",
            authorityReference = "Review-02",evidenceReference = "Offer-02",concession = 20000m };
        var offer = await Send(path + "/preview",early);
        Assert.Equal(890000m,offer.GetProperty("proposedRemaining").GetDecimal());
        Assert.Equal(30000m,offer.GetProperty("confirmedOpen").GetDecimal());
        var pending = await Send(path,new { terms = early,previewToken = offer.GetProperty("previewToken").GetString() });
        Assert.Equal("PendingReview",pending.GetProperty("preview").GetProperty("state").GetString());
        using var current = await client.GetAsync($"{url}/contracts/{contractId}");
        var latest = await ReadJsonAsync(current);
        Assert.Equal(2,latest.GetProperty("revision").GetInt32());
        Assert.Equal(10,latest.GetProperty("schedule").GetArrayLength());
        Assert.All(latest.GetProperty("schedule").EnumerateArray().Skip(2),l => Assert.Equal(110000m,l.GetProperty("amount").GetDecimal()));
        using var history = await client.GetAsync(path);
        var records = await ReadJsonAsync(history);
        Assert.Equal(2,records.GetArrayLength());
        Assert.Equal(880000m,records[1].GetProperty("preview").GetProperty("before")[2].GetProperty("amount").GetDecimal());
        using var evidence = await client.GetAsync($"{url}/collections?contractId={contractId}&agingDate={today:yyyy-MM-dd}");
        var statement = await ReadJsonAsync(evidence);
        Assert.Equal(1,statement.GetProperty("receipts").GetArrayLength());
        Assert.Equal(290000m,statement.GetProperty("receipts")[0].GetProperty("amount").GetDecimal());
        Assert.Equal(30000m,statement.GetProperty("items")[1].GetProperty("outstanding").GetDecimal());
    }
}
