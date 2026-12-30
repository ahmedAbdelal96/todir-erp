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
    private static readonly string[] R07R08PostRoutes =
    [
        "/commissions/agreements",
        "/commissions/agreements/{agreementId}/versions",
        "/contracts/{contractId}/attributions",
        "/contracts/{contractId}/commissions/calculate",
        "/commissions/entitlements/{entitlementId}/progress",
        "/commissions/entitlements/{entitlementId}/request-settlement",
        "/commissions/entitlements/{entitlementId}/confirm-payment",
        "/commissions/entitlements/{entitlementId}/clawback",
        "/commissions/entitlements/{entitlementId}/recover",
        "/costs/pools",
        "/costs/attributions",
        "/allocations/preview",
        "/allocations/commit",
        "/assigned-rights",
        "/assigned-rights/{rightId}/release"
    ];

    private static readonly string[] R07R08GetRoutes =
    [
        "/commissions/agreements",
        "/commissions/agreements/{agreementId}",
        "/contracts/{contractId}/attributions",
        "/commissions/entitlements",
        "/commissions/entitlements/{entitlementId}",
        "/costs/pools",
        "/costs/attributions",
        "/allocations/runs",
        "/allocations/runs/{runId}",
        "/assigned-rights",
        "/developments/{developmentId}/cost-summary",
        "/developments/{developmentId}/unit-profitability",
        "/developments/{developmentId}/cash-forecast"
    ];

    private static readonly string[] ExcludedMaintenanceComponents = ["MaintenanceDeposit"];

    [Fact]
    public async Task R07AndR08RoutesHaveOpenApiContractsAndRequireAuthentication()
    {
        var (runtime, _) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        using var anonComm = await client.GetAsync($"/api/v1/real-estate-development/legal-entities/{AtlasEntity}/commissions/agreements");
        Assert.Equal(HttpStatusCode.Unauthorized, anonComm.StatusCode);

        using var anonCost = await client.GetAsync($"/api/v1/real-estate-development/legal-entities/{AtlasEntity}/costs/pools");
        Assert.Equal(HttpStatusCode.Unauthorized, anonCost.StatusCode);

        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var paths = (await ReadJsonAsync(response)).GetProperty("paths");
        const string root = "/api/v1/real-estate-development/legal-entities/{legalEntityId}";

        foreach (var route in R07R08PostRoutes)
            Assert.True(paths.GetProperty(root + route).TryGetProperty("post", out _), $"Missing POST {route}");

        foreach (var route in R07R08GetRoutes)
            Assert.True(paths.GetProperty(root + route).GetProperty("get").GetProperty("responses").TryGetProperty("200", out _), $"Missing GET {route}");
    }

    [Fact]
    public async Task T13CommissionAgreementAttributionSplitCalculationThresholdSettlementAndClawback()
    {
        var (runtime, admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin, client, AtlasTenant, "admin@atlas.com");

        var fixture = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var (development, _, _, right, _, _) = await SetupReleasedUnitAsync(client, admin, AtlasEntity, "T13");
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var paymentUrl = $"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ct = CancellationToken.None;
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var product = await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin, fixture.TenantId, fixture.PartyId);

        static string Key() => $"t13-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route, object payload, string key)
        {
            using var response = await PostAsync(client, route.StartsWith("/api/", StringComparison.Ordinal) ? route : url + route, key, payload);
            Assert.True(response.IsSuccessStatusCode, $"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }

        // 1. Create sale contract: 1,200,000 eligible + 100,000 MaintenanceDeposit = 1,300,000 total
        var sale = await Send("/contracts", new
        {
            developmentId = development,
            propertyRightId = right,
            contractNumber = $"T13-{Guid.NewGuid():N}"[..20],
            signedOn = today,
            evidenceReference = "Signed T13 contract",
            currencyCode = "EGP",
            totalConsideration = 1_300_000m,
            parties = new[] { new { partyId = fixture.PartyId, roleCode = "Buyer", ownershipShare = 100m, liabilityBasis = "Individual" } },
            schedule = new object[]
            {
                new { sequence = 1, amount = 360_000m, currencyCode = "EGP", dueDateBasis = "ContractDate", componentCode = "DOWNPAYMENT" },
                new { sequence = 2, amount = 840_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)today.AddMonths(3), componentCode = "INSTALLMENT" },
                new { sequence = 3, amount = 100_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)today.AddMonths(6), componentCode = "MaintenanceDeposit" }
            }
        }, Key());
        var contractId = sale.GetProperty("id").GetGuid();

        // 2. Create two ExternalBroker agreements (2% rate, 20% collection threshold, exclude MaintenanceDeposit)
        var ag1 = await Send("/commissions/agreements", new
        {
            agreementCode = $"BRK1-{Guid.NewGuid():N}"[..16],
            title = "Primary Broker",
            beneficiaryKind = "ExternalBroker",
            partyId = fixture.PartyId,
            employmentId = (Guid?)null,
            developmentId = development,
            currencyCode = "EGP",
            effectiveFrom = today.AddDays(-10),
            effectiveTo = (DateOnly?)null,
            ratePercent = 2.0m,
            fixedAmount = (decimal?)null,
            maxCapAmount = (decimal?)null,
            excludedComponents = ExcludedMaintenanceComponents,
            earningTrigger = "SigningAndCollectionThreshold",
            collectionThresholdPercent = 30.0m,
            signingSharePercent = 50.0m,
            clawbackOnCancellation = true,
            policyReference = "POL-T13-01"
        }, Key());
        var ag1Id = ag1.GetProperty("id").GetGuid();

        var ag2 = await Send("/commissions/agreements", new
        {
            agreementCode = $"BRK2-{Guid.NewGuid():N}"[..16],
            title = "Co-Broker",
            beneficiaryKind = "ExternalBroker",
            partyId = fixture.PartyId,
            employmentId = (Guid?)null,
            developmentId = development,
            currencyCode = "EGP",
            effectiveFrom = today.AddDays(-10),
            effectiveTo = (DateOnly?)null,
            ratePercent = 2.0m,
            fixedAmount = (decimal?)null,
            maxCapAmount = (decimal?)null,
            excludedComponents = ExcludedMaintenanceComponents,
            earningTrigger = "SigningAndCollectionThreshold",
            collectionThresholdPercent = 30.0m,
            signingSharePercent = 50.0m,
            clawbackOnCancellation = true,
            policyReference = "POL-T13-02"
        }, Key());
        var ag2Id = ag2.GetProperty("id").GetGuid();

        // Version agreement 1 (confirming optimistic concurrency & immutable versioning)
        var ag1v2 = await Send($"/commissions/agreements/{ag1Id}/versions", new
        {
            effectiveFrom = today.AddDays(-5),
            effectiveTo = (DateOnly?)null,
            ratePercent = 2.0m,
            fixedAmount = (decimal?)null,
            maxCapAmount = (decimal?)null,
            excludedComponents = ExcludedMaintenanceComponents,
            earningTrigger = "SigningAndCollectionThreshold",
            collectionThresholdPercent = 30.0m,
            signingSharePercent = 50.0m,
            clawbackOnCancellation = true,
            policyReference = "POL-T13-01-V2",
            expectedVersion = 1L
        }, Key());
        Assert.Equal(2, ag1v2.GetProperty("versions").GetArrayLength());

        // 3. Record a disputed attribution first, then an active 60/40 shared attribution
        var disputed = await Send($"/contracts/{contractId}/attributions", new
        {
            attributionMode = "ExternalBroker",
            crmReference = "CRM-DISP-01",
            evidenceReference = "Competing claim evidence",
            markDisputed = true,
            disputeReason = "Competing referral claim",
            splits = new[] { new { agreementId = ag2Id, splitPercent = 100m, roleLabel = "Claimant" } }
        }, Key());
        Assert.Equal("Disputed", disputed.GetProperty("state").GetString());

        var activeAttr = await Send($"/contracts/{contractId}/attributions", new
        {
            attributionMode = "Shared",
            crmReference = "CRM-REF-T13",
            evidenceReference = "Signed 60/40 broker split",
            markDisputed = false,
            disputeReason = (string?)null,
            splits = new[]
            {
                new { agreementId = ag1Id, splitPercent = 60m, roleLabel = "LeadBroker" },
                new { agreementId = ag2Id, splitPercent = 40m, roleLabel = "CoBroker" }
            }
        }, Key());
        Assert.Equal("Active", activeAttr.GetProperty("state").GetString());

        // 4. Calculate commission: 2% of 1,200,000 = 24,000 -> 14,400 / 9,600; MaintenanceDeposit 100,000 excluded; threshold 20% not met -> Calculated (0 earned)
        var calc1 = await Send($"/contracts/{contractId}/commissions/calculate", new { evidenceReference = "Calc T13" }, Key());
        Assert.Equal(2, calc1.GetArrayLength());
        var primary = calc1.EnumerateArray().Single(x => x.GetProperty("calculatedAmount").GetDecimal() == 14_400m);
        _ = calc1.EnumerateArray().Single(x => x.GetProperty("calculatedAmount").GetDecimal() == 9_600m);
        Assert.Equal(1_200_000m, primary.GetProperty("commissionBaseAmount").GetDecimal());
        Assert.Equal(100_000m, primary.GetProperty("excludedAmount").GetDecimal());
        Assert.Equal("EligibleEarned", primary.GetProperty("stageCode").GetString());
        Assert.Equal(7_200m, primary.GetProperty("earnedAmount").GetDecimal());
        Assert.Equal(4_800m,calc1.EnumerateArray().Single(x => x.GetProperty("calculatedAmount").GetDecimal() == 9_600m)
            .GetProperty("earnedAmount").GetDecimal());
        var primaryId = primary.GetProperty("id").GetGuid();

        // Replay calculate with a DIFFERENT idempotency key -> no duplicate entitlement!
        var calcReplay = await Send($"/contracts/{contractId}/commissions/calculate", new { evidenceReference = "Calc T13 replay" }, Key());
        Assert.Equal(2, calcReplay.GetArrayLength());
        using var allEntResp = await client.GetAsync($"{url}/commissions/entitlements?contractId={contractId}");
        allEntResp.EnsureSuccessStatusCode();
        Assert.Equal(2, (await ReadJsonAsync(allEntResp)).GetArrayLength());

        // 5. Link sequence 1 (240,000 = 20% of 1,200,000) to a real Invoicing + Subledger open item and apply a real Payments receipt
        var immediateTerm = (Guid)(await ScalarAsync(admin, AtlasTenant,
            "select pt.id from foundation_finbase.payment_term pt join foundation_finbase.payment_term_version ptv on ptv.payment_term_id = pt.id where pt.tenant_id=$1 and pt.status='Active' group by pt.id having count(*) >= 1 limit 1",
            fixture.TenantId))!;
        var singleTerm = await ScalarAsync(admin, AtlasTenant,
            "select pt.id from foundation_finbase.payment_term pt where pt.tenant_id=$1 and pt.status='Active' and pt.code in ('IMMEDIATE','NET30','NET_30','CASH') order by pt.code limit 1",
            fixture.TenantId);
        var draftId = await invoicing.CreateDraftAsync(AtlasTenant, fixture.ActorId, fixture.MembershipId,
            new(AtlasEntity, null, fixture.PartyId, null, today, today, today, null, "EGP", (Guid?)singleTerm ?? immediateTerm, null,
                [new(product.ProductVariantId, product.UnitOfMeasureId, product.UnitCode, "T13 downpayment", "1", "360000.00", "0", null, "T13 agreement")]),
            InvoiceDirection.Receivable, Guid.NewGuid(), ct);
        var draft = await invoicing.GetDraftAsync(AtlasTenant, AtlasEntity, draftId, ct);
        var invoice = await invoicing.FinalizeAsync(AtlasTenant, fixture.ActorId, fixture.MembershipId, draftId, AtlasEntity,
            new(draft.Version, Key()), Guid.NewGuid(), ct);
        var openItemId = invoice.OpenItemIds[0];
        await Send("/issued-obligations", new
        {
            contractId,
            revision = 1,
            sequence = 1,
            invoiceId = draftId,
            openItemId,
            buyerId = fixture.PartyId,
            evidence = "Issued downpayment"
        }, Key());

        var series = Guid.NewGuid();
        var paperRoute = $"{paymentUrl}/instruments/{series}/events";
        var face = new ChequeFace(series,fixture.PartyId,"Atlas","Bank","7342",today,360_000m,"EGP",[new(openItemId,360_000m)]);
        await Send(paperRoute,new InstrumentCommand("Received",0,today,"Safe","T13 receipt",face),Key());
        var pending = await Send($"/commissions/entitlements/{primaryId}/progress",new { evidenceReference="Cheque in custody" },Key());
        Assert.Equal(0m,pending.GetProperty("qualifiedCollectedAmount").GetDecimal());
        Assert.Equal(7_200m,pending.GetProperty("earnedAmount").GetDecimal());
        await Send(paperRoute,new InstrumentCommand("Presented",1,today,"Bank","T13 presentation"),Key());
        await Send(paperRoute,new InstrumentCommand("Returned",2,today,"Safe","T13 return"),Key());
        var receipt = await Send(paymentUrl + "/incoming",
            new CreatePaymentRequest(AtlasEntity, null, PaymentType.CustomerReceipt, fixture.PartyId, "360000.00", "EGP",
                PaymentMethod.BankTransfer, fixture.PaymentAccountId, today, today, null, null, null, null, null, null), Key());
        var paymentId = receipt.GetProperty("id").GetGuid();
        await Send($"{paymentUrl}/{paymentId}/complete", new { }, Key());

        await Send("/receipt-applications", new
        {
            paymentId,
            applicationDate = today,
            settlementDate = today,
            lines = new[] { new { contractId, revision = 1, sequence = 1, amount = 360_000m } }
        }, Key());

        // 6. Progress entitlement -> 20% threshold met -> EligibleEarned (14,400)
        var progressed = await Send($"/commissions/entitlements/{primaryId}/progress", new { evidenceReference = "20% threshold verified" }, Key());
        Assert.Equal("EligibleEarned", progressed.GetProperty("stageCode").GetString());
        Assert.Equal(14_400m, progressed.GetProperty("earnedAmount").GetDecimal());
        Assert.Equal(360_000m, progressed.GetProperty("qualifiedCollectedAmount").GetDecimal());
        var secondaryId = calc1.EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()!=primaryId).GetProperty("id").GetGuid();
        var secondary = await Send($"/commissions/entitlements/{secondaryId}/progress",new { evidenceReference="Threshold reached" },Key());
        Assert.Equal(9_600m,secondary.GetProperty("earnedAmount").GetDecimal());

        // 7. Request settlement -> creates Invoicing AP Draft, preserves RE-G05 (PaidAmount == 0)
        var settledReq = await Send($"/commissions/entitlements/{primaryId}/request-settlement", new
        {
            documentDate = today,
            evidenceReference = "AP draft request for broker"
        }, Key());
        Assert.Equal("ApprovedPayable", settledReq.GetProperty("stageCode").GetString());
        Assert.Equal(14_400m, settledReq.GetProperty("payableAmount").GetDecimal());
        Assert.Equal(0m, settledReq.GetProperty("paidAmount").GetDecimal());
        Assert.Equal("invoicing", settledReq.GetProperty("ownerSettlementModule").GetString());
        Assert.False(string.IsNullOrWhiteSpace(settledReq.GetProperty("ownerSettlementRef").GetString()));

        // 8. Confirm owner payout, then preserve the distinction between clawback and actual recovery.
        var brokerPayout = await Send(paymentUrl + "/outgoing",
            new CreatePaymentRequest(AtlasEntity,null,PaymentType.SupplierPayment,fixture.PartyId,"12000.00","EGP",
                PaymentMethod.BankTransfer,fixture.PaymentAccountId,today,today,null,null,null,null,null,null),Key());
        var brokerPaymentId = brokerPayout.GetProperty("id").GetGuid();
        await Send($"{paymentUrl}/{brokerPaymentId}/complete",new { },Key());
        var payoutCommand = new
        {
            paymentId = brokerPaymentId,
            evidenceReference = "Verified broker payment"
        };
        var payoutKey=Key();
        var payoutRace=await Task.WhenAll(
            Send($"/commissions/entitlements/{primaryId}/confirm-payment",payoutCommand,payoutKey),
            Send($"/commissions/entitlements/{primaryId}/confirm-payment",payoutCommand,payoutKey));
        var paid=payoutRace[0];
        Assert.Equal(paid.GetRawText(),payoutRace[1].GetRawText());
        Assert.Equal(12_000m,paid.GetProperty("paidAmount").GetDecimal());
        using var duplicatePayout = await PostAsync(client,$"{url}/commissions/entitlements/{primaryId}/confirm-payment",Key(),new
        {
            paymentId = brokerPaymentId,
            evidenceReference = "Duplicate payout"
        });
        Assert.Equal(HttpStatusCode.Conflict,duplicatePayout.StatusCode);
        var clawed = await Send($"/commissions/entitlements/{primaryId}/clawback", new
        {
            clawbackAmount = 12_000m,
            evidenceReference = "Partial cancellation clawback"
        }, Key());
        Assert.Equal(12_000m, clawed.GetProperty("recoverableAmount").GetDecimal());
        Assert.Equal(14_400m, clawed.GetProperty("earnedAmount").GetDecimal());

        using var unsupportedRecovery = await PostAsync(client,$"{url}/commissions/entitlements/{primaryId}/recover",Key(),new
        {
            recoveredAmount = 5_000m,
            ownerReceiptId = (Guid?)null,
            evidenceReference = "Broker offset recovery"
        });
        Assert.Equal(HttpStatusCode.Conflict,unsupportedRecovery.StatusCode);
        var ownerRecovery = await Send(paymentUrl + "/incoming",
            new CreatePaymentRequest(AtlasEntity,null,PaymentType.CustomerReceipt,fixture.PartyId,"5000.00","EGP",
                PaymentMethod.BankTransfer,fixture.PaymentAccountId,today,today,null,null,null,null,null,null),Key());
        var ownerRecoveryId = ownerRecovery.GetProperty("id").GetGuid();
        await Send($"{paymentUrl}/{ownerRecoveryId}/complete",new { },Key());
        var recoveryCommand = new
        {
            recoveredAmount = 5_000m,
            ownerReceiptId = ownerRecoveryId,
            evidenceReference = "Broker recovery received"
        };
        var recoveryKey = Key();
        var recoveryRace = await Task.WhenAll(
            Send($"/commissions/entitlements/{primaryId}/recover",recoveryCommand,recoveryKey),
            Send($"/commissions/entitlements/{primaryId}/recover",recoveryCommand,recoveryKey));
        var recovered = recoveryRace[0];
        Assert.Equal(recovered.GetRawText(),recoveryRace[1].GetRawText());
        using var changedRecovery = await PostAsync(client,$"{url}/commissions/entitlements/{primaryId}/recover",recoveryKey,
            recoveryCommand with { evidenceReference="Changed evidence" });
        Assert.Equal(HttpStatusCode.Conflict,changedRecovery.StatusCode);
        Assert.Equal(5_000m, recovered.GetProperty("recoveredAmount").GetDecimal());
        Assert.Equal(7_000m,recovered.GetProperty("recoverableAmount").GetDecimal()
            - recovered.GetProperty("recoveredAmount").GetDecimal());
        using var duplicateRecovery = await PostAsync(client,$"{url}/commissions/entitlements/{primaryId}/recover",Key(),new
        {
            recoveredAmount = 5_000m,
            ownerReceiptId = ownerRecoveryId,
            evidenceReference = "Duplicate broker recovery"
        });
        Assert.Equal(HttpStatusCode.Conflict,duplicateRecovery.StatusCode);
        Assert.Equal("realestate.owner_receipt_already_used",
            (await ReadJsonAsync(duplicateRecovery)).GetProperty("code").GetString());

        // 9. Cross-entity isolation check
        var otherEntityUrl = url.Replace(AtlasEntity.ToString(), DeltaEntity.ToString(), StringComparison.Ordinal);
        using var forbidden = await client.GetAsync($"{otherEntityUrl}/commissions/entitlements?contractId={contractId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task R08DevelopmentCostAttributionAllocationRoundingCorrectionAndForecast()
    {
        var (runtime, admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin, client, AtlasTenant, "admin@atlas.com");

        var fixture = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var url = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ct = CancellationToken.None;
        static string Key() => $"r08-{Guid.NewGuid():N}";
        async Task<JsonElement> Send(string route, object payload, string key)
        {
            using var response = await PostAsync(client, url + route, key, payload);
            Assert.True(response.IsSuccessStatusCode, $"{route} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return await ReadJsonAsync(response);
        }

        // 1. Create a Project + Development + two units with a 1:2 measured-area driver.
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var project = await projects.CreateAsync(AtlasTenant, fixture.ActorId, fixture.MembershipId,
            new CreateProjectRequest(AtlasEntity, $"RE-R08-{Guid.CreateVersion7():N}"[..20], "InternalProject", null, null, today, null, CurrencyCode: "EGP"),
            Guid.NewGuid(), ct);

        await projects.RecordCostFactAsync(AtlasTenant, fixture.ActorId,
            new(project.Id, null, "purchasing", "SupplierInvoice", $"r08-act-{project.Id:N}", null, "DirectCost",
                "EGP", 1_030_000m, "EGP", 1_030_000m, 1m, today, $"r08-act-key-{project.Id:N}", null, AtlasEntity),
            Guid.NewGuid(), ct);
        await projects.RecordCommitmentAsync(AtlasTenant,
            new(project.Id, "purchasing", $"r08-po-{project.Id:N}", today, "EGP", 50_000m, 0m,
                $"r08-po-key-{project.Id:N}", AtlasEntity), ct);
        await projects.CreateForecastAsync(AtlasTenant, fixture.ActorId, project.Id,
            new CreateForecastRequest(25_000m, false, "Additional finishing"), ct);

        var sourceReader = factory.Services.GetRequiredService<IProjectStatementReader>();
        var sources = await sourceReader.ReadStatementSourcesAsync(AtlasTenant, AtlasEntity, project.Id,
            fixture.ActorId, fixture.MembershipId, "ActualCost", "DirectCost", "EGP", 1, 25, ct);
        Assert.NotNull(sources);
        var sourceFact = Assert.Single(sources.Items);

        var dev = await Send("/developments", new
        {
            projectId = project.Id,
            legalSellerPartyId = fixture.PartyId,
            developmentCode = $"DEV-R08-{Guid.NewGuid():N}"[..16],
            displayName = "R08 Cost Development",
            jurisdictionCode = "EG"
        }, Key());
        var devId = dev.GetProperty("id").GetGuid();
        var devVersion = dev.GetProperty("version").GetInt64();

        var unitIds = new List<Guid>(2);
        Guid firstRightId = Guid.Empty;
        for (int i = 1; i <= 2; i++)
        {
            var unit = await Send($"/developments/{devId}/properties", new
            {
                unitCode = $"U-{i:00}",
                unitType = "Apartment",
                purpose = "Residential",
                locationId = (Guid?)null,
                plannedArea = i == 1 ? 100m : 200m,
                measuredArea = i == 1 ? 100m : 200m,
                areaUnitCode = "M2",
                measurementBasis = "Measured",
                expectedDeliveryDate = new DateOnly(2027, 12, 31),
                propertyIdentityEvidenceReference = $"REG-U-{i:00}"
            }, Key());
            var unitId = unit.GetProperty("id").GetGuid();
            unitIds.Add(unitId);
            if (i == 1)
            {
                await Send($"/developments/{devId}/properties/{unitId}/verify-authority", new
                {
                    authorityReference = "AUTH-R08",
                    evidenceReference = "EVID-R08",
                    reason = "Verify authority",
                    expectedVersion = devVersion
                }, Key());
                await Send($"/developments/{devId}/properties/{unitId}/release", new
                {
                    targetState = "Released",
                    authorityReference = "AUTH-R08",
                    evidenceReference = "R08 release",
                    reason = "Release for commercial sale",
                    expectedVersion = unit.GetProperty("version").GetInt64()
                }, Key());
                firstRightId = unit.GetProperty("propertyRightId").GetGuid();
            }
        }

        // 2. Attribute 900,000 shared and 130,000 direct from the authoritative Projects cost fact.
        var pool = await Send("/costs/pools", new
        {
            developmentId = devId,
            poolCode = "POOL-INFRA",
            displayName = "Infrastructure Pool",
            scopeKind = "Development",
            locationId = (Guid?)null,
            propertyUnitId = (Guid?)null,
            allocationMethod = "MeasuredArea",
            currencyCode = "EGP",
            policyReference = "POL-R08-01"
        }, Key());
        var poolId = pool.GetProperty("id").GetGuid();

        var attr = await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId,
            targetScopeKind = "Development",
            targetLocationId = (Guid?)null,
            targetUnitId = (Guid?)null,
            attributedAmount = 900_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Allocate 900k to infra pool"
        }, Key());
        var attrId = attr.GetProperty("id").GetGuid();

        // Over-allocation rejection must use the same source fact and owner amount.
        using var overResp = await PostAsync(client, url + "/costs/attributions", Key(), new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId = (Guid?)null,
            targetScopeKind = "Unit",
            targetLocationId = (Guid?)null,
            targetUnitId = unitIds[0],
            attributedAmount = 140_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Should fail over-allocation"
        });
        Assert.Equal(HttpStatusCode.Conflict, overResp.StatusCode);

        // Direct costs of 50,000 and 80,000 produce 350,000 and 680,000 unit totals.
        await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId = (Guid?)null,
            targetScopeKind = "Unit",
            targetLocationId = (Guid?)null,
            targetUnitId = unitIds[0],
            attributedAmount = 50_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Direct 50k to U-01"
        }, Key());

        await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId = (Guid?)null,
            targetScopeKind = "Unit",
            targetLocationId = (Guid?)null,
            targetUnitId = unitIds[1],
            attributedAmount = 80_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Direct 80k to U-02"
        }, Key());

        // 3. Immutable 900,000 allocation followed by a -90,000 correction.
        var preview1 = await Send("/allocations/preview", new
        {
            poolId,
            driverBasisOverride = (string?)null,
            policyReference = "POL-ALLOC-01",
            priorRunId = (Guid?)null
        }, Key());
        Assert.Equal(900_000m, preview1.GetProperty("allocatedAmount").GetDecimal());
        Assert.Equal(2, preview1.GetProperty("lines").GetArrayLength());

        var run1 = await Send("/allocations/commit", new
        {
            poolId,
            driverBasisOverride = (string?)null,
            policyReference = "POL-ALLOC-01",
            priorRunId = (Guid?)null,
            runNumber = "RUN-001"
        }, Key());
        var run1Id = run1.GetProperty("id").GetGuid();
        Assert.Equal(900_000m, run1.GetProperty("allocatedAmount").GetDecimal());
        Assert.Equal(300_000m,run1.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("propertyUnitId").GetGuid()==unitIds[0]).GetProperty("finalAmount").GetDecimal());
        Assert.Equal(600_000m,run1.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("propertyUnitId").GetGuid()==unitIds[1]).GetProperty("finalAmount").GetDecimal());
        using (var beforeCorrectionResponse = await client.GetAsync($"{url}/developments/{devId}/unit-profitability?currencyCode=EGP"))
        {
            beforeCorrectionResponse.EnsureSuccessStatusCode();
            var beforeCorrection = await ReadJsonAsync(beforeCorrectionResponse);
            Assert.Equal(350_000m,beforeCorrection.EnumerateArray().Single(x => x.GetProperty("propertyUnitId").GetGuid()==unitIds[0]).GetProperty("totalAllocatedCost").GetDecimal());
            Assert.Equal(680_000m,beforeCorrection.EnumerateArray().Single(x => x.GetProperty("propertyUnitId").GetGuid()==unitIds[1]).GetProperty("totalAllocatedCost").GetDecimal());
        }

        await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId,
            targetScopeKind = "Development",
            targetLocationId = (Guid?)null,
            targetUnitId = (Guid?)null,
            attributedAmount = 810_000m,
            correctionOfId = attrId,
            evidenceReference = "Correct pool attribution to 810k"
        }, Key());

        var run2 = await Send("/allocations/commit", new
        {
            poolId,
            driverBasisOverride = (string?)null,
            policyReference = "POL-ALLOC-02",
            priorRunId = run1Id,
            runNumber = "RUN-002"
        }, Key());
        Assert.True(run2.GetProperty("isCorrection").GetBoolean());
        Assert.Equal(-90_000m, run2.GetProperty("allocatedAmount").GetDecimal());

        // 4. Sale contract + Assigned Collection Right -> cost summary, unit profitability & cash forecast
        var sale = await Send("/contracts", new
        {
            developmentId = devId,
            propertyRightId = firstRightId,
            contractNumber = $"R08-C-{Guid.NewGuid():N}"[..16],
            signedOn = today,
            evidenceReference = "Signed R08 contract",
            currencyCode = "EGP",
            totalConsideration = 500_000m,
            parties = new[] { new { partyId = fixture.PartyId, roleCode = "Buyer", ownershipShare = 100m, liabilityBasis = "Individual" } },
            schedule = new object[]
            {
                new { sequence = 1, amount = 200_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)today, componentCode = "INSTALLMENT" },
                new { sequence = 2, amount = 300_000m, currencyCode = "EGP", dueDateBasis = "EventTriggered", triggerReference = "HANDOVER", componentCode = "INSTALLMENT" }
            }
        }, Key());
        var contractId = sale.GetProperty("id").GetGuid();

        var assignedRight = await Send("/assigned-rights", new
        {
            developmentId = devId,
            contractId,
            beneficiaryPartyId = fixture.PartyId,
            assignedAmount = 40_000m,
            currencyCode = "EGP",
            effectiveFrom = today,
            effectiveTo = (DateOnly?)null,
            authorityReference = "ESCROW-R08-01",
            evidenceReference = "Lender assignment"
        }, Key());
        Assert.Equal("Active", assignedRight.GetProperty("state").GetString());

        var soldPreview=await Send("/allocations/preview",new {poolId,priorRunId=run2.GetProperty("id").GetGuid(),
            policyReference="POL-ALLOC-02"},Key());
        Assert.Contains(soldPreview.GetProperty("issues").EnumerateArray(),x=>x.GetString()=="SOLD_UNIT_PERIOD_POLICY_REQUIRED");

        // The Banking/Planning owner projection is backed by the issued Subledger open item.
        var paymentTerm=(Guid)(await ScalarAsync(admin,AtlasTenant,
            "select pt.id from foundation_finbase.payment_term pt where pt.tenant_id=$1 and pt.status='Active' order by pt.code limit 1",
            fixture.TenantId))!;
        var invoiceProduct=await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin,fixture.TenantId,fixture.PartyId);
        var invoicing=factory.Services.GetRequiredService<InvoicingService>();
        var invoiceDraftId=await invoicing.CreateDraftAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
            new(AtlasEntity,null,fixture.PartyId,null,today,today,today,null,"EGP",paymentTerm,null,
                [new(invoiceProduct.ProductVariantId,invoiceProduct.UnitOfMeasureId,invoiceProduct.UnitCode,
                    "R08 issued installment","1","200000.00","0",null,"R08 owner source")]),
            InvoiceDirection.Receivable,Guid.NewGuid(),ct);
        var invoiceDraft=await invoicing.GetDraftAsync(AtlasTenant,AtlasEntity,invoiceDraftId,ct);
        var issuedInvoice=await invoicing.FinalizeAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
            invoiceDraftId,AtlasEntity,new(invoiceDraft.Version,Key()),Guid.NewGuid(),ct);
        await Send("/issued-obligations",new
        { contractId,revision=1,sequence=1,invoiceId=invoiceDraftId,openItemId=issuedInvoice.OpenItemIds[0],
          buyerId=fixture.PartyId,evidence="R08 issued owner receivable" },Key());
        using var bankingResponse=await client.GetAsync($"/api/v1/banking/cash-forecast/owner-sources?legalEntityId={AtlasEntity:D}&asOfDate={today:yyyy-MM-dd}&horizonEndDate={today.AddDays(30):yyyy-MM-dd}");
        bankingResponse.EnsureSuccessStatusCode();
        var ownerLines=await ReadJsonAsync(bankingResponse);
        var ownerLine=Assert.Single(ownerLines.EnumerateArray());
        Assert.Equal("real-estate-development",ownerLine.GetProperty("sourceModule").GetString());
        Assert.Equal(issuedInvoice.OpenItemIds[0].ToString("D"),ownerLine.GetProperty("sourceLineId").GetString());
        Assert.Equal(200_000m,ownerLine.GetProperty("amount").GetDecimal());
        Assert.Equal("AssignedRightRestricted",ownerLine.GetProperty("coverage").GetString());
        var planningSource=factory.Services.GetServices<IPlanningOwnerReconciliationSource>()
            .Single(x=>x.SourceModule=="real-estate-development");
        var planningFact=Assert.Single(await planningSource.ListFinancialFactsAsync(AtlasTenant,AtlasEntity,ct),
            x=>x.SourceLineId==issuedInvoice.OpenItemIds[0].ToString("D"));
        Assert.Equal(200_000m,planningFact.Amount);
        Assert.Contains("AssignedRightRestricted",planningFact.DimensionKeyJson,StringComparison.Ordinal);

        using var summaryResp = await client.GetAsync($"{url}/developments/{devId}/cost-summary?currencyCode=EGP");
        summaryResp.EnsureSuccessStatusCode();
        var summary = await ReadJsonAsync(summaryResp);
        Assert.Equal(1_030_000m, summary.GetProperty("projectActualCost").GetDecimal());
        Assert.Equal(50_000m, summary.GetProperty("projectOpenCommitment").GetDecimal());
        Assert.Equal(25_000m, summary.GetProperty("projectUncommittedEtc").GetDecimal());
        Assert.Equal(130_000m, summary.GetProperty("directAttributedCost").GetDecimal());
        Assert.Equal(810_000m, summary.GetProperty("sharedAllocatedCost").GetDecimal());

        using var profResp = await client.GetAsync($"{url}/developments/{devId}/unit-profitability?currencyCode=EGP");
        profResp.EnsureSuccessStatusCode();
        var profList = await ReadJsonAsync(profResp);
        Assert.Equal(2, profList.GetArrayLength());
        var u1Prof = profList.EnumerateArray().Single(u => u.GetProperty("propertyUnitId").GetGuid() == unitIds[0]);
        Assert.True(u1Prof.GetProperty("isOperationalEstimate").GetBoolean());
        Assert.False(u1Prof.GetProperty("recognizedAccountingProfitAvailable").GetBoolean());
        Assert.Equal(50_000m, u1Prof.GetProperty("directCost").GetDecimal());
        Assert.Equal(320_000m,u1Prof.GetProperty("totalAllocatedCost").GetDecimal());
        var u2Prof = profList.EnumerateArray().Single(u => u.GetProperty("propertyUnitId").GetGuid() == unitIds[1]);
        Assert.Equal(620_000m,u2Prof.GetProperty("totalAllocatedCost").GetDecimal());

        using var forecastResp = await client.GetAsync($"{url}/developments/{devId}/cash-forecast?asOfDate={today:yyyy-MM-dd}&horizonEndDate={today.AddDays(30):yyyy-MM-dd}&currencyCode=EGP");
        forecastResp.EnsureSuccessStatusCode();
        var forecast = await ReadJsonAsync(forecastResp);
        Assert.Equal(200_000m, forecast.GetProperty("expectedCustomerCollections").GetDecimal());
        Assert.Equal(300_000m, forecast.GetProperty("conditionalContractualObligations").GetDecimal());
        Assert.Equal(40_000m, forecast.GetProperty("assignedRightsOutflow").GetDecimal());
        Assert.Equal(160_000m, forecast.GetProperty("netAvailableExpectedCollections").GetDecimal());

        // RE3-A27: three equal-count units conserve the 0.01 rounding remainder.
        var thirdUnit=await Send($"/developments/{devId}/properties",new
        {
            unitCode="U-03",unitType="Apartment",purpose="Residential",locationId=(Guid?)null,
            plannedArea=100m,measuredArea=100m,areaUnitCode="M2",measurementBasis="Measured",
            expectedDeliveryDate=new DateOnly(2027,12,31),propertyIdentityEvidenceReference="REG-U-03"
        },Key());
        var roundingFact=await projects.RecordCostFactAsync(AtlasTenant,fixture.ActorId,
            new(project.Id,null,"purchasing","SupplierInvoice",$"r08-round-{project.Id:N}",null,"DirectCost",
                "EGP",100_000m,"EGP",100_000m,1m,today,$"r08-round-key-{project.Id:N}",null,AtlasEntity),
            Guid.NewGuid(),ct);
        var roundingPool=await Send("/costs/pools",new
        {
            developmentId=devId,poolCode="POOL-ROUND",displayName="Rounding pool",scopeKind="Development",
            locationId=(Guid?)null,propertyUnitId=(Guid?)null,allocationMethod="EqualCount",
            currencyCode="EGP",policyReference="POL-R08-ROUND"
        },Key());
        var roundingPoolId=roundingPool.GetProperty("id").GetGuid();
        await Send("/costs/attributions",new
        {
            developmentId=devId,projectId=project.Id,sourceFactId=roundingFact.Id,poolId=roundingPoolId,
            targetScopeKind="Development",targetLocationId=(Guid?)null,targetUnitId=(Guid?)null,
            attributedAmount=100_000m,correctionOfId=(Guid?)null,evidenceReference="Rounding source"
        },Key());
        var roundingRun=await Send("/allocations/commit",new
        { poolId=roundingPoolId,driverBasisOverride=(string?)null,policyReference="POL-R08-ROUND",
          priorRunId=(Guid?)null,runNumber="ROUND-001" },Key());
        var rounded=roundingRun.GetProperty("lines").EnumerateArray().Select(x=>x.GetProperty("finalAmount").GetDecimal()).OrderBy(x=>x).ToArray();
        Assert.Equal(3,rounded.Length);
        Assert.Equal(33_333.33m,rounded[0]);
        Assert.Equal(33_333.33m,rounded[1]);
        Assert.Equal(33_333.34m,rounded[2]);
        Assert.Equal(100_000m,rounded.Sum());
        Assert.Contains(roundingRun.GetProperty("lines").EnumerateArray(),x=>
            x.GetProperty("propertyUnitId").GetGuid()==thirdUnit.GetProperty("id").GetGuid());
        await Send($"/developments/{devId}/properties",new
        {
            unitCode="U-04",unitType="Apartment",purpose="Residential",locationId=(Guid?)null,
            plannedArea=100m,measuredArea=100m,areaUnitCode="M2",measurementBasis="Measured",
            expectedDeliveryDate=new DateOnly(2027,12,31),propertyIdentityEvidenceReference="REG-U-04"
        },Key());
        using var frozenResponse=await client.GetAsync($"{url}/allocations/runs/{roundingRun.GetProperty("id").GetGuid()}");
        frozenResponse.EnsureSuccessStatusCode();
        var frozen=await ReadJsonAsync(frozenResponse);
        Assert.Equal(3,frozen.GetProperty("lines").GetArrayLength());
        Assert.Equal(100_000m,frozen.GetProperty("lines").EnumerateArray().Sum(x=>x.GetProperty("finalAmount").GetDecimal()));

        // RE3-A28: the Projects owner gives the same 2.7m EAC under both ETC meanings.
        foreach (var inclusive in new[] { false, true })
        {
            var eacProject = await projects.CreateAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
                new CreateProjectRequest(AtlasEntity,$"EAC-{Guid.CreateVersion7():N}"[..20],"InternalProject",null,null,today,null,CurrencyCode:"EGP"),
                Guid.NewGuid(),ct);
            await projects.RecordCostFactAsync(AtlasTenant,fixture.ActorId,
                new(eacProject.Id,null,"purchasing","SupplierInvoice",$"eac-act-{eacProject.Id:N}",null,"DirectCost",
                    "EGP",1_000_000m,"EGP",1_000_000m,1m,today,$"eac-act-key-{eacProject.Id:N}",null,AtlasEntity),
                Guid.NewGuid(),ct);
            await projects.RecordCommitmentAsync(AtlasTenant,
                new(eacProject.Id,"purchasing",$"eac-po-{eacProject.Id:N}",today,"EGP",1_200_000m,0m,
                    $"eac-po-key-{eacProject.Id:N}",AtlasEntity),ct);
            await projects.CreateForecastAsync(AtlasTenant,fixture.ActorId,eacProject.Id,
                new CreateForecastRequest(inclusive ? 1_700_000m : 500_000m,inclusive,"RE3-A28"),ct);
            var eacDevelopment = await Send("/developments",new
            {
                projectId=eacProject.Id,
                legalSellerPartyId=fixture.PartyId,
                developmentCode=$"EAC-{Guid.NewGuid():N}"[..16],
                displayName="EAC semantics",
                jurisdictionCode="EG"
            },Key());
            using var eacResponse = await client.GetAsync($"{url}/developments/{eacDevelopment.GetProperty("id").GetGuid()}/cost-summary?currencyCode=EGP");
            eacResponse.EnsureSuccessStatusCode();
            var eacSummary = await ReadJsonAsync(eacResponse);
            Assert.Equal(1_000_000m,eacSummary.GetProperty("projectActualCost").GetDecimal());
            Assert.Equal(1_200_000m,eacSummary.GetProperty("projectOpenCommitment").GetDecimal());
            Assert.Equal(500_000m,eacSummary.GetProperty("projectUncommittedEtc").GetDecimal());
            Assert.Equal(2_700_000m,eacSummary.GetProperty("projectForecastTotalCost").GetDecimal());
        }

        // RE3-A29: an absent allocation denominator is disclosed as unallocated coverage.
        var emptyDevelopment=await Send("/developments",new
        {
            projectId=project.Id,legalSellerPartyId=fixture.PartyId,
            developmentCode=$"EMPTY-{Guid.NewGuid():N}"[..16],displayName="No eligible units",
            jurisdictionCode="EG"
        },Key());
        var emptyDevId=emptyDevelopment.GetProperty("id").GetGuid();
        var noWeightFact=await projects.RecordCostFactAsync(AtlasTenant,fixture.ActorId,
            new(project.Id,null,"purchasing","SupplierInvoice",$"r08-noweight-{project.Id:N}",null,"DirectCost",
                "EGP",50_000m,"EGP",50_000m,1m,today,$"r08-noweight-key-{project.Id:N}",null,AtlasEntity),
            Guid.NewGuid(),ct);
        var noWeightPool=await Send("/costs/pools",new
        {
            developmentId=emptyDevId,poolCode="POOL-NOWEIGHT",displayName="No denominator",
            scopeKind="Development",locationId=(Guid?)null,propertyUnitId=(Guid?)null,
            allocationMethod="RelativeValue",currencyCode="EGP",policyReference="POL-NOWEIGHT"
        },Key());
        var noWeightPoolId=noWeightPool.GetProperty("id").GetGuid();
        await Send("/costs/attributions",new
        {
            developmentId=emptyDevId,projectId=project.Id,sourceFactId=noWeightFact.Id,poolId=noWeightPoolId,
            targetScopeKind="Development",targetLocationId=(Guid?)null,targetUnitId=(Guid?)null,
            attributedAmount=50_000m,correctionOfId=(Guid?)null,evidenceReference="Unallocated owner source"
        },Key());
        var missingWeight=await Send("/allocations/preview",new
        { poolId=noWeightPoolId,driverBasisOverride=(string?)null,policyReference="POL-NOWEIGHT",priorRunId=(Guid?)null },Key());
        Assert.Equal(0m,missingWeight.GetProperty("allocatedAmount").GetDecimal());
        Assert.Equal(50_000m,missingWeight.GetProperty("unallocatedAmount").GetDecimal());
        Assert.Contains(missingWeight.GetProperty("issues").EnumerateArray(),x=>x.GetString()=="NO_ELIGIBLE_WEIGHT");
        using var absentSource=await PostAsync(client,url+"/costs/attributions",Key(),new
        {
            developmentId=emptyDevId,projectId=project.Id,sourceFactId=Guid.NewGuid(),poolId=noWeightPoolId,
            targetScopeKind="Development",targetLocationId=(Guid?)null,targetUnitId=(Guid?)null,
            attributedAmount=1m,correctionOfId=(Guid?)null,evidenceReference="Missing source rejected"
        });
        Assert.Equal(HttpStatusCode.NotFound,absentSource.StatusCode);
    }

    [Fact]
    public async Task R08OutsourcedSupplierCostPaidAndPayableReconcileToOneProjectFact()
    {
        var (runtime,admin)=RequireConnections();
        await using var constructionScope=await DisableConstructionForAcceptanceAsync(admin);
        using var factory=CreateFactory(runtime);
        using var client=factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false,HandleCookies=true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var fixture=await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var supplier=(Guid)(await ScalarAsync(admin,AtlasTenant,"""
            select p.id from foundation_directory.party p join foundation_directory.party_role r
              on r.tenant_id=p.tenant_id and r.party_id=p.id
            where p.tenant_id=$1 and r.role_code='Supplier' and r.status='Active'
            order by p.id limit 1
            """,fixture.TenantId))!;
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        static string Key()=> $"r08-outsourced-{Guid.NewGuid():N}";
        var term=(Guid)(await ScalarAsync(admin,AtlasTenant,
            "select id from foundation_finbase.payment_term where tenant_id=$1 and status='Active' order by code limit 1",fixture.TenantId))!;
        var product=await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin,fixture.TenantId,fixture.PartyId);
        var invoices=factory.Services.GetRequiredService<InvoicingService>();
        var draftId=await invoices.CreateDraftAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
            new(AtlasEntity,null,supplier,null,today,today,today,null,"EGP",term,$"SUP-{Guid.NewGuid():N}",
                [new(product.ProductVariantId,product.UnitOfMeasureId,product.UnitCode,
                    "Outsourced developer service","1","120000.00","0",null,"RE3-A25")]),
            InvoiceDirection.Payable,Guid.NewGuid(),CancellationToken.None);
        var draft=await invoices.GetDraftAsync(AtlasTenant,AtlasEntity,draftId,CancellationToken.None);
        var invoice=await invoices.FinalizeAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,draftId,AtlasEntity,
            new(draft.Version,Key()),Guid.NewGuid(),CancellationToken.None);
        var payableItem=invoice.OpenItemIds[0];
        var projects=factory.Services.GetRequiredService<ProjectService>();
        var project=await projects.CreateAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
            new CreateProjectRequest(AtlasEntity,$"OUT-{Guid.CreateVersion7():N}"[..20],"InternalProject",
                null,null,today,null,CurrencyCode:"EGP"),Guid.NewGuid(),CancellationToken.None);
        await projects.RecordCostFactAsync(AtlasTenant,fixture.ActorId,
            new(project.Id,null,"invoicing","SupplierInvoice",draftId.ToString("D"),null,"DirectCost",
                "EGP",120_000m,"EGP",120_000m,1m,today,$"out-cost-{project.Id:N}",null,AtlasEntity),
            Guid.NewGuid(),CancellationToken.None);
        using var developmentResponse=await PostAsync(client,$"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}/developments",Key(),new
        { projectId=project.Id,legalSellerPartyId=fixture.PartyId,developmentCode=$"OUT-{Guid.NewGuid():N}"[..16],
          displayName="Outsourced development",jurisdictionCode="EG" });
        developmentResponse.EnsureSuccessStatusCode();
        var developmentId=(await ReadJsonAsync(developmentResponse)).GetProperty("id").GetGuid();
        var paymentRoot=$"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        using var payoutResponse=await PostAsync(client,paymentRoot+"/outgoing",Key(),
            new CreatePaymentRequest(AtlasEntity,null,PaymentType.SupplierPayment,supplier,"100000.00","EGP",
                PaymentMethod.BankTransfer,fixture.PaymentAccountId,today,today,null,null,null,null,null,null));
        payoutResponse.EnsureSuccessStatusCode();
        var paymentId=(await ReadJsonAsync(payoutResponse)).GetProperty("id").GetGuid();
        using var complete=await PostAsync(client,$"{paymentRoot}/{paymentId}/complete",Key(),new{});
        complete.EnsureSuccessStatusCode();
        var paymentItem=(Guid)(await ScalarAsync(admin,AtlasTenant,"""
            select id from finance_subledger.party_open_item where tenant_id=$1 and legal_entity_id=$2
              and source_type='Payment' and source_reference=$3 and direction='Payable'
            """,fixture.TenantId,AtlasEntity,paymentId.ToString("D")))!;
        var subledger=factory.Services.GetRequiredService<SubledgerService>();
        await subledger.ApplyAsync(AtlasTenant,fixture.MembershipId,
            new(new(AtlasEntity),supplier,SubledgerDirectionContract.Payable,Key(),today,today,
                [new ApplicationLineCommand(paymentItem,payableItem,"100000.00")],fixture.ActorId,Guid.NewGuid()),
            CancellationToken.None);
        var open=await subledger.GetOpenItemAsync(AtlasTenant,new(AtlasEntity),payableItem,CancellationToken.None);
        Assert.NotNull(open);
        Assert.Equal(20_000m,decimal.Parse(open.OpenTransactionAmount,System.Globalization.CultureInfo.InvariantCulture));
        using var summaryResponse=await client.GetAsync($"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}/developments/{developmentId}/cost-summary?currencyCode=EGP");
        summaryResponse.EnsureSuccessStatusCode();
        var summary=await ReadJsonAsync(summaryResponse);
        Assert.Equal(120_000m,summary.GetProperty("projectActualCost").GetDecimal());
        Assert.Equal(0m,summary.GetProperty("sharedAllocatedCost").GetDecimal());
        Assert.Equal("Complete",summary.GetProperty("coverage").GetString());
        Assert.False(summary.GetProperty("constructionActive").GetBoolean());
    }

    [Fact]
    public async Task R09ActualKeysBeforeClearancePreservesFutureScheduleAndHistory()
    {
        var (runtime,admin)=RequireConnections();
        using var factory=CreateFactory(runtime);
        using var client=factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false,HandleCookies=true });
        await ResetAndLoginAsync(admin,client,AtlasTenant,"admin@atlas.com");
        var fixture=await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var (development,_,_,right,_,_)=await SetupReleasedUnitAsync(client,admin,AtlasEntity,"R09");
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
            developmentId=development,propertyRightId=right,contractNumber=$"R09-{Guid.NewGuid():N}"[..20],
            signedOn=today,evidenceReference="Signed R09 possession contract",currencyCode="EGP",
            totalConsideration=1_200_000m,
            parties=new[]{new{partyId=fixture.PartyId,roleCode="Buyer",ownershipShare=100m,liabilityBasis="Individual"}},
            schedule=new object[]
            {
                new{sequence=1,amount=900_000m,currencyCode="EGP",dueDateBasis="FixedDate",dueDate=(DateOnly?)today,componentCode="DOWNPAYMENT"},
                new{sequence=2,amount=300_000m,currencyCode="EGP",dueDateBasis="FixedDate",dueDate=(DateOnly?)today.AddMonths(6),componentCode="INSTALLMENT"}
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
        var term=(Guid)(await ScalarAsync(admin,AtlasTenant,
            "select id from foundation_finbase.payment_term where tenant_id=$1 and status='Active' order by code limit 1",fixture.TenantId))!;
        var product=await PaymentsPostgresIntegrationTests.ReadInvoiceLineFixtureAsync(admin,fixture.TenantId,fixture.PartyId);
        var invoices=factory.Services.GetRequiredService<InvoicingService>();
        var draftId=await invoices.CreateDraftAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,
            new(AtlasEntity,null,fixture.PartyId,null,today,today,today,null,"EGP",term,null,
                [new(product.ProductVariantId,product.UnitOfMeasureId,product.UnitCode,
                    "R09 downpayment","1","900000.00","0",null,"R09 owner settlement")]),
            InvoiceDirection.Receivable,Guid.NewGuid(),CancellationToken.None);
        var draft=await invoices.GetDraftAsync(AtlasTenant,AtlasEntity,draftId,CancellationToken.None);
        var invoice=await invoices.FinalizeAsync(AtlasTenant,fixture.ActorId,fixture.MembershipId,draftId,AtlasEntity,
            new(draft.Version,Key()),Guid.NewGuid(),CancellationToken.None);
        await Send("/issued-obligations",new
        { contractId,revision=1,sequence=1,invoiceId=draftId,openItemId=invoice.OpenItemIds[0],
          buyerId=fixture.PartyId,evidence="R09 issued downpayment" },Key());
        var paymentRoot=$"/api/v1/payments/legal-entities/{AtlasEntity:D}";
        using var receiptResponse=await PostAsync(client,paymentRoot+"/incoming",Key(),
            new CreatePaymentRequest(AtlasEntity,null,PaymentType.CustomerReceipt,fixture.PartyId,"900000.00","EGP",
                PaymentMethod.BankTransfer,fixture.PaymentAccountId,today,today,null,null,null,null,null,null));
        receiptResponse.EnsureSuccessStatusCode();
        var receiptId=(await ReadJsonAsync(receiptResponse)).GetProperty("id").GetGuid();
        using var receiptCompletion=await PostAsync(client,$"{paymentRoot}/{receiptId}/complete",Key(),new{});
        receiptCompletion.EnsureSuccessStatusCode();
        await Send("/receipt-applications",new
        { paymentId=receiptId,applicationDate=today,settlementDate=today,
          lines=new[]{new{contractId,revision=1,sequence=1,amount=900_000m}} },Key());
        var eventRoute=$"/contracts/{contractId}/handover/events";
        var appointment=await Send(eventRoute,new
        { eventKind="AppointmentScheduled",occurredOn=today,appointmentOn=today.AddDays(1),evidenceReference="Buyer appointment notice" },Key());
        Assert.Equal(today.AddDays(1),DateOnly.Parse(appointment.GetProperty("appointmentOn").GetString()!,
            System.Globalization.CultureInfo.InvariantCulture));
        var actual=new{eventKind="KeysDelivered",occurredOn=today,evidenceReference="Signed keys receipt",
            supportCaseId=(Guid?)null,recipientPartyId=fixture.PartyId,checklistReference="KEYS-METERS-R09",
            authorityReference=(string?)null};
        var eventKey=Key();
        var delivered=await Send(eventRoute,actual,eventKey);
        Assert.Equal("KeysDelivered",delivered.GetProperty("eventKind").GetString());
        Assert.Equal(delivered.GetProperty("id").GetGuid(),(await Send(eventRoute,actual,eventKey)).GetProperty("id").GetGuid());
        using var positionResponse=await client.GetAsync($"{root}/contracts/{contractId}/handover");
        positionResponse.EnsureSuccessStatusCode();
        var position=await ReadJsonAsync(positionResponse);
        Assert.Equal("Delivered",position.GetProperty("possessionState").GetString());
        Assert.False(position.GetProperty("clearanceRecorded").GetBoolean());
        Assert.Equal(0m,position.GetProperty("issuedOutstanding").GetDecimal());
        Assert.Equal(300_000m,position.GetProperty("unissuedFutureAmount").GetDecimal());
        Assert.Equal("Partial",position.GetProperty("financialCoverage").GetString());
        using var portfolioResponse=await client.GetAsync($"{root}/portfolio/collections?asOfDate={today:yyyy-MM-dd}&currencyCode=EGP&developmentId={development:D}");
        portfolioResponse.EnsureSuccessStatusCode();
        var portfolio=await ReadJsonAsync(portfolioResponse);
        Assert.Equal(1_200_000m,portfolio.GetProperty("contractConsideration").GetDecimal());
        Assert.Equal(900_000m,portfolio.GetProperty("issuedSettled").GetDecimal());
        Assert.Equal(0m,portfolio.GetProperty("issuedOutstanding").GetDecimal());
        Assert.Equal(300_000m,portfolio.GetProperty("unissuedContractual").GetDecimal());
        Assert.Equal("CurrentOwnerBalancesNotHistoricalAsOf",portfolio.GetProperty("coverage").GetString());
        Assert.Equal(2,position.GetProperty("events").GetArrayLength());
        using var duplicate=await PostAsync(client,root+eventRoute,Key(),actual);
        Assert.Equal(HttpStatusCode.Conflict,duplicate.StatusCode);
        var clearance=await Send(eventRoute,new
        { eventKind="ClearanceRecorded",occurredOn=today,evidenceReference="Later independent clearance evidence",supportCaseId=(Guid?)null },Key());
        Assert.Equal("ClearanceRecorded",clearance.GetProperty("eventKind").GetString());
        using var unknownCase=await PostAsync(client,root+eventRoute,Key(),new
        { eventKind="DefectReported",occurredOn=today,evidenceReference="Unlinked case",supportCaseId=Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict,unknownCase.StatusCode);
        using var caseResponse=await PostAsync(client,"/api/v1/support/cases",Key(),new
        {
            legalEntityId=AtlasEntity,customerPartyId=fixture.PartyId,requesterContactId=(Guid?)null,
            subject="Handover snag",description="Door defect recorded after keys",channel="Manual",
            priority="Normal",severity="Minor"
        });
        Assert.Equal(HttpStatusCode.Created,caseResponse.StatusCode);
        var supportCaseId=(await ReadJsonAsync(caseResponse)).GetProperty("case").GetProperty("id").GetGuid();
        using var linkResponse=await PostAsync(client,$"/api/v1/support/cases/{supportCaseId}/references",Key(),new
        { sourceModule="real-estate-development",sourceType="Contract",sourceId=contractId,referenceLabel="Handover snag" });
        Assert.Equal(HttpStatusCode.Created,linkResponse.StatusCode);
        var defect=await Send(eventRoute,new
        { eventKind="DefectReported",occurredOn=today,evidenceReference="Buyer reported door snag",supportCaseId },Key());
        Assert.Equal(supportCaseId,defect.GetProperty("supportCaseId").GetGuid());
        await Send(eventRoute,new{eventKind="KeysReturned",occurredOn=today,evidenceReference="Keys returned for repair"},Key());
        using var returnedResponse=await client.GetAsync($"{root}/contracts/{contractId}/handover");
        returnedResponse.EnsureSuccessStatusCode();
        Assert.Equal("Returned",(await ReadJsonAsync(returnedResponse)).GetProperty("possessionState").GetString());
        await Send(eventRoute,new{eventKind="KeysDelivered",occurredOn=today,evidenceReference="Signed redelivery receipt",
            recipientPartyId=fixture.PartyId,checklistReference="REDELIVERY-R09"},Key());
        using var contractResponse=await client.GetAsync($"{root}/contracts/{contractId}");
        contractResponse.EnsureSuccessStatusCode();
        var unchanged=await ReadJsonAsync(contractResponse);
        Assert.Equal(1_200_000m,unchanged.GetProperty("totalConsideration").GetDecimal());
    }
}
