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
using Shared.Contracts.Projects;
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
                new { sequence = 1, amount = 240_000m, currencyCode = "EGP", dueDateBasis = "ContractDate", componentCode = "DOWNPAYMENT" },
                new { sequence = 2, amount = 960_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)today.AddMonths(3), componentCode = "INSTALLMENT" },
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
            earningTrigger = "CollectionThreshold",
            collectionThresholdPercent = 20.0m,
            signingSharePercent = (decimal?)null,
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
            earningTrigger = "CollectionThreshold",
            collectionThresholdPercent = 20.0m,
            signingSharePercent = (decimal?)null,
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
            earningTrigger = "CollectionThreshold",
            collectionThresholdPercent = 20.0m,
            signingSharePercent = (decimal?)null,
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
        Assert.Equal("Calculated", primary.GetProperty("stageCode").GetString());
        Assert.Equal(0m, primary.GetProperty("earnedAmount").GetDecimal());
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
                [new(product.ProductVariantId, product.UnitOfMeasureId, product.UnitCode, "T13 downpayment", "1", "240000.00", "0", null, "T13 agreement")]),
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

        var receipt = await Send(paymentUrl + "/incoming",
            new CreatePaymentRequest(AtlasEntity, null, PaymentType.CustomerReceipt, fixture.PartyId, "240000.00", "EGP",
                PaymentMethod.BankTransfer, fixture.PaymentAccountId, today, today, null, null, null, null, null, null), Key());
        var paymentId = receipt.GetProperty("id").GetGuid();
        await Send($"{paymentUrl}/{paymentId}/complete", new { }, Key());

        await Send("/receipt-applications", new
        {
            paymentId,
            applicationDate = today,
            settlementDate = today,
            lines = new[] { new { contractId, revision = 1, sequence = 1, amount = 240_000m } }
        }, Key());

        // 6. Progress entitlement -> 20% threshold met -> EligibleEarned (14,400)
        var progressed = await Send($"/commissions/entitlements/{primaryId}/progress", new { evidenceReference = "20% threshold verified" }, Key());
        Assert.Equal("EligibleEarned", progressed.GetProperty("stageCode").GetString());
        Assert.Equal(14_400m, progressed.GetProperty("earnedAmount").GetDecimal());
        Assert.Equal(240_000m, progressed.GetProperty("qualifiedCollectedAmount").GetDecimal());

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

        // 8. Record clawback & recovery without erasing historical earned/payable amounts
        var clawed = await Send($"/commissions/entitlements/{primaryId}/clawback", new
        {
            clawbackAmount = 4_400m,
            evidenceReference = "Partial cancellation clawback"
        }, Key());
        Assert.Equal(4_400m, clawed.GetProperty("recoverableAmount").GetDecimal());
        Assert.Equal(14_400m, clawed.GetProperty("earnedAmount").GetDecimal());

        var recovered = await Send($"/commissions/entitlements/{primaryId}/recover", new
        {
            recoveredAmount = 1_000m,
            ownerReceiptId = (Guid?)null,
            evidenceReference = "Broker offset recovery"
        }, Key());
        Assert.Equal(1_000m, recovered.GetProperty("recoveredAmount").GetDecimal());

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

        // 1. Create a Project + Development + 3 equal-area (100m2) units
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var project = await projects.CreateAsync(AtlasTenant, fixture.ActorId, fixture.MembershipId,
            new CreateProjectRequest(AtlasEntity, $"RE-R08-{Guid.CreateVersion7():N}"[..20], "InternalProject", null, null, today, null, CurrencyCode: "EGP"),
            Guid.NewGuid(), ct);

        await projects.RecordCostFactAsync(AtlasTenant, fixture.ActorId,
            new(project.Id, null, "purchasing", "SupplierInvoice", $"r08-act-{project.Id:N}", null, "DirectCost",
                "EGP", 100_000m, "EGP", 100_000m, 1m, today, $"r08-act-key-{project.Id:N}", null, AtlasEntity),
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

        var unitIds = new List<Guid>(3);
        Guid firstRightId = Guid.Empty;
        for (int i = 1; i <= 3; i++)
        {
            var unit = await Send($"/developments/{devId}/properties", new
            {
                unitCode = $"U-{i:00}",
                unitType = "Apartment",
                purpose = "Residential",
                locationId = (Guid?)null,
                plannedArea = 100m,
                measuredArea = 100m,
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

        // 2. Create Shared Pool (MeasuredArea) & attribute 90,000 + 10,000 direct from real Projects source fact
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
            attributedAmount = 90_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Allocate 90k to infra pool"
        }, Key());
        var attrId = attr.GetProperty("id").GetGuid();

        // Over-allocation rejection (90k + 20k > 100k source fact) -> 409
        using var overResp = await PostAsync(client, url + "/costs/attributions", Key(), new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId = (Guid?)null,
            targetScopeKind = "Unit",
            targetLocationId = (Guid?)null,
            targetUnitId = unitIds[0],
            attributedAmount = 20_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Should fail over-allocation"
        });
        Assert.Equal(HttpStatusCode.Conflict, overResp.StatusCode);

        // Direct unit attribution of remaining 10,000
        await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId = (Guid?)null,
            targetScopeKind = "Unit",
            targetLocationId = (Guid?)null,
            targetUnitId = unitIds[0],
            attributedAmount = 10_000m,
            correctionOfId = (Guid?)null,
            evidenceReference = "Direct 10k to U-01"
        }, Key());

        // 3. Preview & commit allocation run 1 (90,000) + signed delta correction run 2 (80,000 -> -10,000 delta)
        var preview1 = await Send("/allocations/preview", new
        {
            poolId,
            driverBasisOverride = (string?)null,
            policyReference = "POL-ALLOC-01",
            priorRunId = (Guid?)null
        }, Key());
        Assert.Equal(90_000m, preview1.GetProperty("allocatedAmount").GetDecimal());
        Assert.Equal(3, preview1.GetProperty("lines").GetArrayLength());

        var run1 = await Send("/allocations/commit", new
        {
            poolId,
            driverBasisOverride = (string?)null,
            policyReference = "POL-ALLOC-01",
            priorRunId = (Guid?)null,
            runNumber = "RUN-001"
        }, Key());
        var run1Id = run1.GetProperty("id").GetGuid();
        Assert.Equal(90_000m, run1.GetProperty("allocatedAmount").GetDecimal());

        await Send("/costs/attributions", new
        {
            developmentId = devId,
            projectId = project.Id,
            sourceFactId = sourceFact.Id,
            poolId,
            targetScopeKind = "Development",
            targetLocationId = (Guid?)null,
            targetUnitId = (Guid?)null,
            attributedAmount = 80_000m,
            correctionOfId = attrId,
            evidenceReference = "Correct pool attribution to 80k"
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
        Assert.Equal(-10_000m, run2.GetProperty("allocatedAmount").GetDecimal());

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
                new { sequence = 1, amount = 200_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)today.AddDays(10), componentCode = "INSTALLMENT" },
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

        using var summaryResp = await client.GetAsync($"{url}/developments/{devId}/cost-summary?currencyCode=EGP");
        summaryResp.EnsureSuccessStatusCode();
        var summary = await ReadJsonAsync(summaryResp);
        Assert.Equal(100_000m, summary.GetProperty("projectActualCost").GetDecimal());
        Assert.Equal(50_000m, summary.GetProperty("projectOpenCommitment").GetDecimal());
        Assert.Equal(25_000m, summary.GetProperty("projectUncommittedEtc").GetDecimal());
        Assert.Equal(10_000m, summary.GetProperty("directAttributedCost").GetDecimal());
        Assert.Equal(80_000m, summary.GetProperty("sharedAllocatedCost").GetDecimal());

        using var profResp = await client.GetAsync($"{url}/developments/{devId}/unit-profitability?currencyCode=EGP");
        profResp.EnsureSuccessStatusCode();
        var profList = await ReadJsonAsync(profResp);
        Assert.Equal(3, profList.GetArrayLength());
        var u1Prof = profList.EnumerateArray().Single(u => u.GetProperty("propertyUnitId").GetGuid() == unitIds[0]);
        Assert.True(u1Prof.GetProperty("isOperationalEstimate").GetBoolean());
        Assert.False(u1Prof.GetProperty("recognizedAccountingProfitAvailable").GetBoolean());
        Assert.Equal(10_000m, u1Prof.GetProperty("directCost").GetDecimal());

        using var forecastResp = await client.GetAsync($"{url}/developments/{devId}/cash-forecast?asOfDate={today:yyyy-MM-dd}&horizonEndDate={today.AddDays(30):yyyy-MM-dd}&currencyCode=EGP");
        forecastResp.EnsureSuccessStatusCode();
        var forecast = await ReadJsonAsync(forecastResp);
        Assert.Equal(200_000m, forecast.GetProperty("expectedCustomerCollections").GetDecimal());
        Assert.Equal(300_000m, forecast.GetProperty("conditionalContractualObligations").GetDecimal());
        Assert.Equal(40_000m, forecast.GetProperty("assignedRightsOutflow").GetDecimal());
        Assert.Equal(160_000m, forecast.GetProperty("netAvailableExpectedCollections").GetDecimal());
    }
}
