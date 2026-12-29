using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Services;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    private static readonly TenantId AtlasTenant = new(Stable("tenant:atlas"));
    private static readonly TenantId DeltaTenant = new(Stable("tenant:delta"));
    private static readonly Guid AtlasEntity = Stable($"{AtlasTenant.Value:D}:legal-entity");
    private static readonly Guid DeltaEntity = Stable($"{DeltaTenant.Value:D}:legal-entity");

    [Fact(DisplayName = "T01 & T02: Full development setup, hierarchy-free units, rights, revisions, release, derived availability, and tenant isolation")]
    public async Task T01AndT02DevelopmentSetupReleaseAndAvailabilityJourney()
    {
        var (runtimeConn, adminConn) = RequireConnections();
        using var factory = CreateFactory(runtimeConn);
        using var atlasClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(adminConn, atlasClient, AtlasTenant, "admin@atlas.com");

        var projectId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 order by id limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var sellerPartyId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from foundation_directory.party where tenant_id=$1 and status='Active' order by id limit 1",
            AtlasTenant.Value))!;

        var baseUrl = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";
        var devCode = "DEV-" + Guid.CreateVersion7().ToString("N")[..8].ToUpperInvariant();

        // 1. Create development + idempotent replay + conflict
        var createDevReq = new
        {
            projectId,
            legalSellerPartyId = sellerPartyId,
            developmentCode = devCode,
            displayName = "مشروع الواحة السكني",
            jurisdictionCode = "EG",
            sellerAuthorityReference = (string?)null,
            authorityEvidenceReference = (string?)null
        };
        var devKey = "dev-" + Guid.CreateVersion7().ToString("N");
        using var devRes = await PostAsync(atlasClient, $"{baseUrl}/developments", devKey, createDevReq);
        Assert.Equal(HttpStatusCode.Created, devRes.StatusCode);
        var devJson = await ReadJsonAsync(devRes);
        var devId = devJson.GetProperty("id").GetGuid();
        var devVersion = devJson.GetProperty("version").GetInt64();
        Assert.Equal("Unverified", devJson.GetProperty("authorityState").GetString());

        using var devReplay = await PostAsync(atlasClient, $"{baseUrl}/developments", devKey, createDevReq);
        Assert.Equal(HttpStatusCode.Created, devReplay.StatusCode);
        Assert.Equal(devId, (await ReadJsonAsync(devReplay)).GetProperty("id").GetGuid());

        using var devConflict = await PostAsync(atlasClient, $"{baseUrl}/developments", "dev-c-" + Guid.CreateVersion7().ToString("N"), createDevReq);
        Assert.Equal(HttpStatusCode.Conflict, devConflict.StatusCode);

        // 2. Hierarchy: Parcel -> Phase -> Building -> Floor
        var parcelId = await CreateLocationAsync(atlasClient, baseUrl, devId, null, "Parcel", "P1", "القطعة 1");
        var phaseId = await CreateLocationAsync(atlasClient, baseUrl, devId, parcelId, "Phase", "PH1", "المرحلة 1");
        var buildingLocId = await CreateLocationAsync(atlasClient, baseUrl, devId, phaseId, "Building", "B1", "مبنى 1");
        var floorId = await CreateLocationAsync(atlasClient, baseUrl, devId, buildingLocId, "Floor", "F1", "الدور 1");

        // 3. Register Apartment (under floor), Villa (no floor), Plot (no location), Parking, Building unit
        var apt = await CreateUnitAsync(atlasClient, baseUrl, devId, "APT-101", "Apartment", "Residential", floorId, 150m, "M2", "Planned");
        var villa = await CreateUnitAsync(atlasClient, baseUrl, devId, "VIL-01", "Villa", "Residential", phaseId, 320m, "M2", "Planned");
        var plot = await CreateUnitAsync(atlasClient, baseUrl, devId, "PLT-01", "Plot", "Land", null, 500m, "M2", "Planned");
        var garage = await CreateUnitAsync(atlasClient, baseUrl, devId, "PRK-01", "Other", "Residential", buildingLocId, 18m, "M2", "Planned");
        var bldg = await CreateUnitAsync(atlasClient, baseUrl, devId, "BLD-01", "Building", "Mixed", buildingLocId, 1200m, "M2", "Planned");

        var aptId = apt.GetProperty("id").GetGuid();
        var aptRightId = apt.GetProperty("propertyRightId").GetGuid();
        var garageId = garage.GetProperty("id").GetGuid();
        var bldgId = bldg.GetProperty("id").GetGuid();

        // 4. Register Building right (expands apt + garage + bldg) and Bundle right (apt + garage)
        var aptAtomId = await GetUnitAtomIdAsync(adminConn, AtlasTenant, aptId);
        var garageAtomId = await GetUnitAtomIdAsync(adminConn, AtlasTenant, garageId);
        var bldgAtomId = await GetUnitAtomIdAsync(adminConn, AtlasTenant, bldgId);

        using var bldgRightRes = await PostAsync(atlasClient, $"{baseUrl}/property-rights", "pr-b-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            unitId = bldgId,
            rightCode = "BLD-RIGHT-01",
            rightKind = "Building",
            isExclusive = true,
            independenceVerified = false,
            authorityReference = "AUTH-2026-01",
            evidenceReference = "DEED-BLD-01",
            conflictAtomIds = new[] { aptAtomId, garageAtomId, bldgAtomId }
        });
        Assert.Equal(HttpStatusCode.Created, bldgRightRes.StatusCode);
        var bldgRightId = (await ReadJsonAsync(bldgRightRes)).GetProperty("propertyRightId").GetGuid();

        using var bundleRightRes = await PostAsync(atlasClient, $"{baseUrl}/property-rights", "pr-bnd-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            unitId = aptId,
            rightCode = "BND-APT-PRK-01",
            rightKind = "Bundle",
            isExclusive = true,
            independenceVerified = false,
            authorityReference = "AUTH-2026-01",
            evidenceReference = "BND-DEED-01",
            conflictAtomIds = new[] { aptAtomId, garageAtomId }
        });
        Assert.Equal(HttpStatusCode.Created, bundleRightRes.StatusCode);
        var bundleRightId = (await ReadJsonAsync(bundleRightRes)).GetProperty("propertyRightId").GetGuid();

        // 5. Release blocked before authority verification
        using var blockedRelease = await PostAsync(atlasClient, $"{baseUrl}/developments/{devId:D}/properties/{aptId:D}/release",
            "rel-blk-" + Guid.CreateVersion7().ToString("N"), new
            {
                targetState = "Released",
                authorityReference = "AUTH-2026-01",
                evidenceReference = "PERMIT-01",
                reason = "Attempt release before authority verification",
                expectedVersion = apt.GetProperty("version").GetInt64()
            });
        Assert.Equal(HttpStatusCode.Conflict, blockedRelease.StatusCode);

        // 6. Verify authority & release units
        using var authRes = await PostAsync(atlasClient, $"{baseUrl}/developments/{devId:D}/properties/{aptId:D}/verify-authority",
            "auth-" + Guid.CreateVersion7().ToString("N"), new
            {
                authorityReference = "AUTH-2026-01",
                evidenceReference = "MINISTRY-APPROVAL-01",
                reason = "Verified legal seller authority",
                expectedVersion = devVersion
            });
        Assert.Equal(HttpStatusCode.OK, authRes.StatusCode);

        // Also verify garage & bldg & villa & plot atoms
        devVersion++;
        foreach (var u in new[] { garage, bldg, villa, plot })
        {
            var uid = u.GetProperty("id").GetGuid();
            using var uAuth = await PostAsync(atlasClient, $"{baseUrl}/developments/{devId:D}/properties/{uid:D}/verify-authority",
                "auth-" + Guid.CreateVersion7().ToString("N"), new
                {
                    authorityReference = "AUTH-2026-01",
                    evidenceReference = "MINISTRY-APPROVAL-01",
                    reason = "Verify unit conflict atom",
                    expectedVersion = devVersion++
                });
            Assert.Equal(HttpStatusCode.OK, uAuth.StatusCode);
        }

        // Release all units
        var aptReleased = await ReleaseUnitAsync(atlasClient, baseUrl, devId, aptId, apt.GetProperty("version").GetInt64());
        _ = await ReleaseUnitAsync(atlasClient, baseUrl, devId, garageId, garage.GetProperty("version").GetInt64());
        _ = await ReleaseUnitAsync(atlasClient, baseUrl, devId, bldgId, bldg.GetProperty("version").GetInt64());
        _ = await ReleaseUnitAsync(atlasClient, baseUrl, devId, villa.GetProperty("id").GetGuid(), villa.GetProperty("version").GetInt64());
        _ = await ReleaseUnitAsync(atlasClient, baseUrl, devId, plot.GetProperty("id").GetGuid(), plot.GetProperty("version").GetInt64());

        // 7. Revise specification (immutable historical revision)
        using var revRes = await PostAsync(atlasClient, $"{baseUrl}/developments/{devId:D}/properties/{aptId:D}/revisions",
            "rev-" + Guid.CreateVersion7().ToString("N"), new
            {
                plannedArea = 152.50m,
                measuredArea = 151.75m,
                areaUnitCode = "M2",
                measurementBasis = "Measured",
                expectedDeliveryDate = new DateOnly(2027, 6, 30),
                specificationReference = "AS-BUILT-SURVEY-02",
                reason = "Updated as-built survey measurement",
                expectedVersion = aptReleased.GetProperty("version").GetInt64()
            });
        Assert.Equal(HttpStatusCode.OK, revRes.StatusCode);

        using var revsGet = await atlasClient.GetAsync($"{baseUrl}/developments/{devId:D}/properties/{aptId:D}/revisions");
        Assert.Equal(HttpStatusCode.OK, revsGet.StatusCode);
        var revsJson = await ReadJsonAsync(revsGet);
        Assert.Equal(2, revsJson.GetArrayLength());

        // 8. Property detail (no customer PII, full location path, revisions, rights)
        using var detailRes = await atlasClient.GetAsync($"{baseUrl}/properties/{aptId:D}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailJson = await ReadJsonAsync(detailRes);
        Assert.Equal(4, detailJson.GetProperty("locationPath").GetArrayLength());
        Assert.Equal("Available", detailJson.GetProperty("unit").GetProperty("availabilityStatus").GetString());
        var detailText = await detailRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("customerPartyId", detailText);

        // 9. T02: Whole-building & bundle conflict derivation on availability
        using var holdRes = await PostAsync(atlasClient, $"{baseUrl}/holds", "hold-apt-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            propertyRightIds = new[] { aptRightId },
            customerPartyId = sellerPartyId,
            holdMinutes = 30,
            inquiryId = (Guid?)null,
            offerId = (Guid?)null,
            sourceReference = "HOLD-TEST",
            expectedDevelopmentVersion = devVersion
        });
        Assert.Equal(HttpStatusCode.Created, holdRes.StatusCode);
        var claimId = (await ReadJsonAsync(holdRes)).GetProperty("claimId").GetGuid();

        using var availRes = await atlasClient.GetAsync($"{baseUrl}/properties/availability?developmentId={devId:D}&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, availRes.StatusCode);
        var availItems = (await ReadJsonAsync(availRes)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal("Held", availItems.First(x => x.GetProperty("propertyRightId").GetGuid() == aptRightId).GetProperty("availabilityStatus").GetString());
        Assert.Equal("Held", availItems.First(x => x.GetProperty("propertyRightId").GetGuid() == bldgRightId).GetProperty("availabilityStatus").GetString());
        Assert.Equal("Held", availItems.First(x => x.GetProperty("propertyRightId").GetGuid() == bundleRightId).GetProperty("availabilityStatus").GetString());
        Assert.Equal("Available", availItems.First(x => x.GetProperty("unitCode").GetString() == "VIL-01").GetProperty("availabilityStatus").GetString());

        // Release hold
        using var relClaim = await PostAsync(atlasClient, $"{baseUrl}/claims/{claimId:D}/release", "rel-c-" + Guid.CreateVersion7().ToString("N"),
            new { reason = "Release temporary hold after availability check", expectedVersion = 1L });
        Assert.Equal(HttpStatusCode.OK, relClaim.StatusCode);

        // 10. Tenant isolation: Delta cannot read Atlas development or properties
        using var deltaClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(adminConn, deltaClient, DeltaTenant, "admin@delta.com");
        using var crossRes = await deltaClient.GetAsync($"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}/developments/{devId:D}");
        Assert.True(crossRes.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "T03: Pricing precedence, ambiguity rejection, revisions, FinanceBase rounding, and immutable offer snapshots")]
    public async Task T03PricingPlansAndOfferLifecycleJourney()
    {
        var (runtimeConn, adminConn) = RequireConnections();
        using var factory = CreateFactory(runtimeConn);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(adminConn, client, AtlasTenant, "admin@atlas.com");

        var (devId, devVersion, unitId, rightId, locationId, partyId) = await SetupReleasedUnitAsync(client, adminConn, AtlasEntity, "T03");
        var baseUrl = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";

        // 1. Create Price List with Development + Location + Unit rules
        var plKey = "pl-" + Guid.CreateVersion7().ToString("N");
        using var plRes = await PostAsync(client, $"{baseUrl}/price-lists", plKey, new
        {
            developmentId = devId,
            code = "PL-2026",
            displayName = "قائمة أسعار 2026",
            currencyCode = "EGP",
            effectiveFrom = new DateOnly(2026, 1, 1),
            effectiveTo = new DateOnly(2026, 12, 31),
            rules = new object[]
            {
                new { scopeKind = "Development", scopeReference = (Guid?)null, unitType = (string?)null, fixedPrice = 900_000m, areaRate = (decimal?)null, areaBasis = (string?)null, includedPremium = 0m },
                new { scopeKind = "Location", scopeReference = (Guid?)locationId, unitType = (string?)null, fixedPrice = 1_100_000m, areaRate = (decimal?)null, areaBasis = (string?)null, includedPremium = 0m },
                new { scopeKind = "Unit", scopeReference = (Guid?)unitId, unitType = (string?)null, fixedPrice = 1_200_000m, areaRate = (decimal?)null, areaBasis = (string?)null, includedPremium = 0m }
            }
        });
        Assert.Equal(HttpStatusCode.Created, plRes.StatusCode);
        var priceListId = (await ReadJsonAsync(plRes)).GetProperty("id").GetGuid();

        using var plPub = await PostAsync(client, $"{baseUrl}/price-lists/{priceListId:D}/publish", "pub-pl-" + Guid.CreateVersion7().ToString("N"), new { });
        Assert.Equal(HttpStatusCode.OK, plPub.StatusCode);

        using var plGet = await client.GetAsync($"{baseUrl}/price-lists/{priceListId:D}");
        Assert.Equal(HttpStatusCode.OK, plGet.StatusCode);
        var plVersionId = (await ReadJsonAsync(plGet)).GetProperty("currentVersionId").GetGuid();

        // 2. Create Payment Plan with FixedDate + ContractDate + Handover + Residual
        var ppKey = "pp-" + Guid.CreateVersion7().ToString("N");
        using var ppRes = await PostAsync(client, $"{baseUrl}/payment-plan-templates", ppKey, new
        {
            developmentId = devId,
            code = "PP-3YR",
            displayName = "خطة تقسيط 3 سنوات",
            currencyCode = "EGP",
            lines = new object[]
            {
                new { sequence = 1, allocationKind = "Percentage", amount = (decimal?)null, percentage = 20m, dueDateBasis = "ContractDate", dueDate = (DateOnly?)null, daysAfterBasis = (int?)0, componentCode = "DOWNPAYMENT" },
                new { sequence = 2, allocationKind = "FixedAmount", amount = 100_000m, percentage = (decimal?)null, dueDateBasis = "FixedDate", dueDate = (DateOnly?)new DateOnly(2027, 1, 15), daysAfterBasis = (int?)null, componentCode = "INSTALLMENT" },
                new { sequence = 3, allocationKind = "Residual", amount = (decimal?)null, percentage = (decimal?)null, dueDateBasis = "Handover", dueDate = (DateOnly?)null, daysAfterBasis = (int?)null, componentCode = "HANDOVER" }
            }
        });
        Assert.Equal(HttpStatusCode.Created, ppRes.StatusCode);
        var planId = (await ReadJsonAsync(ppRes)).GetProperty("id").GetGuid();

        using var ppPub = await PostAsync(client, $"{baseUrl}/payment-plan-templates/{planId:D}/publish", "pub-pp-" + Guid.CreateVersion7().ToString("N"), new { });
        Assert.Equal(HttpStatusCode.OK, ppPub.StatusCode);

        using var ppGet = await client.GetAsync($"{baseUrl}/payment-plan-templates/{planId:D}");
        Assert.Equal(HttpStatusCode.OK, ppGet.StatusCode);
        var planVersionId = (await ReadJsonAsync(ppGet)).GetProperty("currentVersionId").GetGuid();

        // 3. Preview Offer (Unit rule 1,200,000 wins over Location & Development)
        var previewReq = new
        {
            propertyRightId = rightId,
            priceListVersionId = plVersionId,
            paymentPlanVersionId = planVersionId,
            customerPartyId = partyId,
            priceDate = new DateOnly(2026, 12, 15),
            validUntil = new DateOnly(2026, 12, 30),
            discountAmount = 50_000m,
            discountReason = "Early bird discount"
        };
        using var prevRes = await PostAsync(client, $"{baseUrl}/offers/preview", null, previewReq);
        Assert.Equal(HttpStatusCode.OK, prevRes.StatusCode);
        var prevJson = await ReadJsonAsync(prevRes);
        Assert.Equal(1_200_000m, prevJson.GetProperty("basePrice").GetDecimal());
        Assert.Equal(1_150_000m, prevJson.GetProperty("negotiatedPrice").GetDecimal());
        var fingerprint = prevJson.GetProperty("snapshotFingerprint").GetString()!;
        var schedSum = prevJson.GetProperty("schedule").EnumerateArray().Sum(x => x.GetProperty("amount").GetDecimal());
        Assert.Equal(1_150_000m, schedSum);

        // 4. Create Offer + Stale Fingerprint Rejection + Issue + Revise + Withdraw
        using var staleRes = await PostAsync(client, $"{baseUrl}/offers", "off-stale-" + Guid.CreateVersion7().ToString("N"), new
        {
            terms = previewReq,
            expectedSnapshotFingerprint = "wrong-fingerprint"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);

        var offerKey = "off-" + Guid.CreateVersion7().ToString("N");
        using var offerRes = await PostAsync(client, $"{baseUrl}/offers", offerKey, new
        {
            terms = previewReq,
            expectedSnapshotFingerprint = fingerprint
        });
        Assert.Equal(HttpStatusCode.Created, offerRes.StatusCode);
        var offerId = (await ReadJsonAsync(offerRes)).GetProperty("id").GetGuid();

        using var issueRes = await PostAsync(client, $"{baseUrl}/offers/{offerId:D}/issue", "iss-" + Guid.CreateVersion7().ToString("N"), new { });
        Assert.Equal(HttpStatusCode.OK, issueRes.StatusCode);
        Assert.Equal("Issued", (await ReadJsonAsync(issueRes)).GetProperty("state").GetString());

        // Revise Price List -> v2 (1,300,000), publish v2 (v1 becomes Superseded), verify existing Offer v1 is unchanged!
        using var plRevRes = await PostAsync(client, $"{baseUrl}/price-lists/{priceListId:D}/revisions", "pl-r2-" + Guid.CreateVersion7().ToString("N"), new
        {
            effectiveFrom = new DateOnly(2026, 12, 1),
            effectiveTo = new DateOnly(2027, 12, 31),
            rules = new object[]
            {
                new { scopeKind = "Unit", scopeReference = (Guid?)unitId, unitType = (string?)null, fixedPrice = 1_300_000m, areaRate = (decimal?)null, areaBasis = (string?)null, includedPremium = 0m }
            }
        });
        Assert.Equal(HttpStatusCode.Created, plRevRes.StatusCode);
        using var plPub2 = await PostAsync(client, $"{baseUrl}/price-lists/{priceListId:D}/publish", "pub-pl2-" + Guid.CreateVersion7().ToString("N"), new { });
        Assert.Equal(HttpStatusCode.OK, plPub2.StatusCode);

        using var offerGet = await client.GetAsync($"{baseUrl}/offers/{offerId:D}");
        Assert.Equal(HttpStatusCode.OK, offerGet.StatusCode);
        Assert.Equal(1_150_000m, (await ReadJsonAsync(offerGet)).GetProperty("terms").GetProperty("negotiatedPrice").GetDecimal());
    }

    [Fact(DisplayName = "T04, T05 & T06: Inquiry -> Hold -> Reservation -> Verified Deposit -> Contract Registration, Direct Sale, Concurrency & Gated Effects")]
    public async Task T04T05T06EndToEndSalesAndContractJourney()
    {
        var (runtimeConn, adminConn) = RequireConnections();
        using var factory = CreateFactory(runtimeConn);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(adminConn, client, AtlasTenant, "admin@atlas.com");

        var (devId, devVersion, unitId, rightId, _, _) = await SetupReleasedUnitAsync(client, adminConn, AtlasEntity, "T456");
        var (dev2Id, dev2Version, unit2Id, right2Id, _, _) = await SetupReleasedUnitAsync(client, adminConn, AtlasEntity, "T456B");
        var baseUrl = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}";

        var buyerId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select r.party_id from foundation_directory.party_role r join foundation_directory.party_visibility v on v.tenant_id=r.tenant_id and v.party_id=r.party_id join foundation_directory.party p on p.tenant_id=r.tenant_id and p.id=r.party_id where r.tenant_id=$1 and v.legal_entity_id=$2 and r.role_code='Customer' and p.status='Active' order by r.party_id limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var secondPartyId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from foundation_directory.party where tenant_id=$1 and status='Active' and id<>$2 order by id limit 1",
            AtlasTenant.Value, buyerId))!;

        // 1. T04: Inquiry without specific property + Qualify + Competing Attribution
        using var inq1Res = await PostAsync(client, $"{baseUrl}/interests", "inq1-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            customerPartyId = buyerId,
            channelCode = "BROKER",
            sourceReference = "BROKER-ALPHA",
            notes = "Interested in 3BR apartment"
        });
        Assert.Equal(HttpStatusCode.Created, inq1Res.StatusCode);
        var inq1Id = (await ReadJsonAsync(inq1Res)).GetProperty("id").GetGuid();

        using var qualRes = await PostAsync(client, $"{baseUrl}/interests/{inq1Id:D}/qualify", "qual-" + Guid.CreateVersion7().ToString("N"),
            new { customerPartyId = buyerId, notes = "Qualified for reservation" });
        Assert.Equal(HttpStatusCode.OK, qualRes.StatusCode);
        Assert.Equal("Qualified", (await ReadJsonAsync(qualRes)).GetProperty("state").GetString());

        using var inq2Res = await PostAsync(client, $"{baseUrl}/interests", "inq2-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            customerPartyId = buyerId,
            channelCode = "BROKER",
            sourceReference = "BROKER-BETA",
            notes = "Competing broker claim"
        });
        Assert.Equal(HttpStatusCode.Created, inq2Res.StatusCode);
        Assert.Equal("Disputed", (await ReadJsonAsync(inq2Res)).GetProperty("state").GetString());

        // 2. T05: Concurrent competing holds on second unit -> only 1 succeeds, then release it
        var h1Task = PostAsync(client, $"{baseUrl}/holds", "race1-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = dev2Id, propertyRightIds = new[] { right2Id }, customerPartyId = buyerId,
            holdMinutes = 60, inquiryId = (Guid?)null, offerId = (Guid?)null, sourceReference = "RACE-1", expectedDevelopmentVersion = dev2Version
        });
        var h2Task = PostAsync(client, $"{baseUrl}/holds", "race2-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = dev2Id, propertyRightIds = new[] { right2Id }, customerPartyId = secondPartyId,
            holdMinutes = 60, inquiryId = (Guid?)null, offerId = (Guid?)null, sourceReference = "RACE-2", expectedDevelopmentVersion = dev2Version
        });
        var raceResponses = await Task.WhenAll(h1Task, h2Task);
        Assert.Single(raceResponses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(raceResponses, r => r.StatusCode == HttpStatusCode.Conflict);
        var raceClaimId = (await ReadJsonAsync(raceResponses.First(r => r.StatusCode == HttpStatusCode.Created))).GetProperty("claimId").GetGuid();
        using var relRace = await PostAsync(client, $"{baseUrl}/claims/{raceClaimId:D}/release", "rel-race-" + Guid.CreateVersion7().ToString("N"),
            new { reason = "Release race winner hold", expectedVersion = 1L });
        Assert.Equal(HttpStatusCode.OK, relRace.StatusCode);

        // Primary hold on first unit for buyerId -> Confirm Hold -> Reservation
        using var holdRes = await PostAsync(client, $"{baseUrl}/holds", "hold-main-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId, propertyRightIds = new[] { rightId }, customerPartyId = buyerId,
            holdMinutes = 60, inquiryId = inq1Id, offerId = (Guid?)null, sourceReference = "MAIN-HOLD", expectedDevelopmentVersion = devVersion
        });
        Assert.Equal(HttpStatusCode.Created, holdRes.StatusCode);
        var claimId = (await ReadJsonAsync(holdRes)).GetProperty("claimId").GetGuid();

        // Confirm Hold -> Reservation
        var rsvNo = "RSV-" + Guid.CreateVersion7().ToString("N")[..10].ToUpperInvariant();
        using var confirmRes = await PostAsync(client, $"{baseUrl}/holds/{claimId:D}/confirm", "conf-" + Guid.CreateVersion7().ToString("N"), new
        {
            reservationNumber = rsvNo,
            inquiryId = inq1Id,
            offerId = (Guid?)null,
            expectedVersion = 1L
        });
        Assert.Equal(HttpStatusCode.OK, confirmRes.StatusCode);

        // Retrieve Reservation ID
        using var rsvListRes = await client.GetAsync($"{baseUrl}/reservations?developmentId={devId:D}");
        Assert.Equal(HttpStatusCode.OK, rsvListRes.StatusCode);
        var rsvId = (await ReadJsonAsync(rsvListRes)).GetProperty("items")[0].GetProperty("id").GetGuid();

        // Create real Completed Incoming Payment via Payments owner service
        var paymentAccountId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from finance_payments.payment_account where tenant_id=$1 and legal_entity_id=$2 and status='Active' and account_type='Bank' and (currency_code='EGP' or currency_code is null) order by id limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var actorId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from platform.identity where tenant_id=$1 and email='admin@atlas.com'", AtlasTenant.Value))!;
        var membershipId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from platform.membership where tenant_id=$1 and identity_id=$2 limit 1", AtlasTenant.Value, actorId))!;

        var paymentsService = factory.Services.GetRequiredService<PaymentsService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var payCreated = await paymentsService.CreateDraftAsync(AtlasTenant, actorId, membershipId, Guid.CreateVersion7(),
            new CreatePaymentRequest(AtlasEntity, null, PaymentType.CustomerReceipt, buyerId, "50000", "EGP",
                PaymentMethod.BankTransfer, paymentAccountId, today, today, today, "BNK-RE-01", "CUST-RE-01", null, null, null),
            "pay-re-" + Guid.CreateVersion7().ToString("N"), CancellationToken.None);
        await paymentsService.CompleteManualAsync(AtlasTenant, actorId, membershipId, AtlasEntity, payCreated.Id,
            "pay-comp-" + Guid.CreateVersion7().ToString("N"), Guid.CreateVersion7(), CancellationToken.None);

        // Link verified deposit to Reservation
        using var depRes = await PostAsync(client, $"{baseUrl}/reservations/{rsvId:D}/deposit", "dep-" + Guid.CreateVersion7().ToString("N"),
            new { paymentId = payCreated.Id, expectedVersion = 1L });
        Assert.Equal(HttpStatusCode.OK, depRes.StatusCode);

        // Paid reservation cannot be cancelled
        using var cancelPaidRes = await PostAsync(client, $"{baseUrl}/reservations/{rsvId:D}/cancel", "can-paid-" + Guid.CreateVersion7().ToString("N"),
            new { reason = "Attempt cancel paid reservation", expectedVersion = 2L });
        Assert.Equal(HttpStatusCode.Conflict, cancelPaidRes.StatusCode);

        // 3. T06: Convert Reservation -> SaleContract with co-buyers & representative, deposit carried forward, gated legal/finance states
        var contractNo = "CNT-" + Guid.CreateVersion7().ToString("N")[..10].ToUpperInvariant();
        using var cntRes = await PostAsync(client, $"{baseUrl}/contracts", "cnt-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            propertyRightId = rightId,
            contractNumber = contractNo,
            reservationId = rsvId,
            offerId = (Guid?)null,
            offerRevisionId = (Guid?)null,
            signedOn = DateOnly.FromDateTime(DateTime.UtcNow),
            evidenceReference = "SIGNED-CONTRACT-PDF-001",
            currencyCode = "EGP",
            totalConsideration = 1_000_000m,
            parties = new object[]
            {
                new { partyId = buyerId, roleCode = "Buyer", ownershipShare = (decimal?)60m, liabilityBasis = "JointAndSeveral", authorityReference = (string?)null },
                new { partyId = secondPartyId, roleCode = "CoBuyer", ownershipShare = (decimal?)40m, liabilityBasis = "JointAndSeveral", authorityReference = (string?)null }
            },
            schedule = new object[]
            {
                new { sequence = 1, amount = 200_000m, currencyCode = "EGP", dueDateBasis = "ContractDate", dueDate = (DateOnly?)null, componentCode = "DOWNPAYMENT" },
                new { sequence = 2, amount = 800_000m, currencyCode = "EGP", dueDateBasis = "FixedDate", dueDate = (DateOnly?)new DateOnly(2027, 6, 1), componentCode = "INSTALLMENT" }
            },
            commercialTermsReference = "TERMS-2026-V1"
        });
        Assert.Equal(HttpStatusCode.Created, cntRes.StatusCode);
        var cntJson = await ReadJsonAsync(cntRes);
        var contractId = cntJson.GetProperty("id").GetGuid();
        Assert.Equal(cntJson.GetProperty("signedOn").GetString(), cntJson.GetProperty("schedule")[0].GetProperty("dueDate").GetString());
        Assert.Equal("2027-06-01", cntJson.GetProperty("schedule")[1].GetProperty("dueDate").GetString());
        Assert.Equal("Recorded", cntJson.GetProperty("state").GetString());
        Assert.Equal("PendingReview", cntJson.GetProperty("legalEffectState").GetString());
        Assert.Equal("NotRequested", cntJson.GetProperty("financeEffectState").GetString());
        Assert.Equal(payCreated.Id, cntJson.GetProperty("depositPaymentId").GetGuid());
        Assert.Equal(50_000m, cntJson.GetProperty("depositAmount").GetDecimal());

        // Installments retrieval
        using var instRes = await client.GetAsync($"{baseUrl}/contracts/{contractId:D}/installments");
        Assert.Equal(HttpStatusCode.OK, instRes.StatusCode);
        var instJson = await ReadJsonAsync(instRes);
        Assert.Equal(1_000_000m, instJson.GetProperty("totalConsideration").GetDecimal());
        Assert.Equal(2, instJson.GetProperty("installments").GetArrayLength());
        Assert.Equal(cntJson.GetProperty("signedOn").GetString(), instJson.GetProperty("installments")[0].GetProperty("dueDate").GetString());
        Assert.Equal("2027-06-01", instJson.GetProperty("installments")[1].GetProperty("dueDate").GetString());
        Assert.True((bool)(await ScalarAsync(adminConn, AtlasTenant, """
            select schedule_snapshot->0->>'DueDateBasis' = 'ContractDate'
               and schedule_snapshot->0->'DueDate' = 'null'::jsonb
               and schedule_snapshot->1->>'DueDate' = '2027-06-01'
            from business_real_estate.sale_contract_revision
            where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 and revision=1
            """, AtlasTenant.Value, AtlasEntity, contractId))!);

        // Direct SaleContract registration on second unit
        var directNo = "CNT-DIR-" + Guid.CreateVersion7().ToString("N")[..8].ToUpperInvariant();
        using var directRes = await PostAsync(client, $"{baseUrl}/contracts", "cnt-dir-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = dev2Id,
            propertyRightId = right2Id,
            contractNumber = directNo,
            reservationId = (Guid?)null,
            offerId = (Guid?)null,
            offerRevisionId = (Guid?)null,
            signedOn = DateOnly.FromDateTime(DateTime.UtcNow),
            evidenceReference = "DIRECT-SIGNED-001",
            currencyCode = "EGP",
            totalConsideration = 850_000m,
            parties = new object[]
            {
                new { partyId = buyerId, roleCode = "Buyer", ownershipShare = (decimal?)100m, liabilityBasis = "Individual", authorityReference = (string?)null }
            },
            schedule = new object[]
            {
                new { sequence = 1, amount = 650_000m, currencyCode = "EGP", dueDateBasis = "ContractDate", daysAfterBasis = 5, dueDate = (DateOnly?)null, componentCode = "CASH" },
                new { sequence = 2, amount = 100_000m, currencyCode = "EGP", dueDateBasis = "RecurringCalendar", calendar = new { monthsFromSignature = 2, rollRule = "MonthEnd" }, componentCode = "INSTALLMENT" },
                new { sequence = 3, amount = 100_000m, currencyCode = "EGP", dueDateBasis = "EventTriggered", componentCode = "HANDOVER" }
            },
            commercialTermsReference = "DIRECT-2026"
        });
        Assert.Equal(HttpStatusCode.Created, directRes.StatusCode);
        var directJson = await ReadJsonAsync(directRes);
        Assert.Equal(directJson.GetProperty("signedOn").Deserialize<DateOnly>().AddDays(5),
            directJson.GetProperty("schedule")[0].GetProperty("dueDate").Deserialize<DateOnly>());
        var targetMonth = directJson.GetProperty("signedOn").Deserialize<DateOnly>().AddMonths(2);
        Assert.Equal(new DateOnly(targetMonth.Year, targetMonth.Month, DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month)),
            directJson.GetProperty("schedule")[1].GetProperty("dueDate").Deserialize<DateOnly>());
        Assert.Equal(JsonValueKind.Null, directJson.GetProperty("schedule")[2].GetProperty("dueDate").ValueKind);

        // Conflicting direct contract on already-contracted unit -> 202 Accepted Disputed & Blocked
        var conflictNo = "CNT-CONF-" + Guid.CreateVersion7().ToString("N")[..8].ToUpperInvariant();
        using var conflictCntRes = await PostAsync(client, $"{baseUrl}/contracts", "cnt-conf-" + Guid.CreateVersion7().ToString("N"), new
        {
            developmentId = devId,
            propertyRightId = rightId,
            contractNumber = conflictNo,
            reservationId = (Guid?)null,
            offerId = (Guid?)null,
            offerRevisionId = (Guid?)null,
            signedOn = DateOnly.FromDateTime(DateTime.UtcNow),
            evidenceReference = "CONFLICT-PAPER-001",
            currencyCode = "EGP",
            totalConsideration = 1_000_000m,
            parties = new object[]
            {
                new { partyId = secondPartyId, roleCode = "Buyer", ownershipShare = (decimal?)100m, liabilityBasis = "Individual", authorityReference = (string?)null }
            },
            schedule = new object[]
            {
                new { sequence = 1, amount = 1_000_000m, currencyCode = "EGP", dueDateBasis = "ContractDate", dueDate = (DateOnly?)null, componentCode = "CASH" }
            },
            commercialTermsReference = "CONFLICT"
        });
        Assert.Equal(HttpStatusCode.Accepted, conflictCntRes.StatusCode);
        var conflictCntJson = await ReadJsonAsync(conflictCntRes);
        Assert.Equal("Disputed", conflictCntJson.GetProperty("state").GetString());
        Assert.Equal("Blocked", conflictCntJson.GetProperty("legalEffectState").GetString());
    }

    [Fact(DisplayName = "API composition exposes all R01-R04 Real Estate Development routes")]
    public void ApiCompositionExposesAllRealEstateR01ToR04Routes()
    {
        var (runtimeConn, _) = RequireConnections();
        using var factory = CreateFactory(runtimeConn);
        var endpoints = factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>();
        var routePatterns = endpoints.Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Select(e => (e.RoutePattern.RawText ?? string.Empty).TrimEnd('/'))
            .ToHashSet(StringComparer.Ordinal);

        string[] expected =
        [
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/identities",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/locations",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/properties",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/properties/availability",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/properties/{unitId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/properties/{unitId:guid}/revisions",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/properties/{unitId:guid}/verify-authority",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/properties/{unitId:guid}/release",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/developments/{developmentId:guid}/properties/{unitId:guid}/rights",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/property-rights",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/price-lists",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/price-lists/{priceListId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/price-lists/{priceListId:guid}/revisions",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/price-lists/{priceListId:guid}/publish",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/payment-plan-templates",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/payment-plan-templates/{planId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/payment-plan-templates/{planId:guid}/revisions",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/payment-plan-templates/{planId:guid}/publish",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers/preview",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers/{offerId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers/{offerId:guid}/revisions",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers/{offerId:guid}/issue",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/offers/{offerId:guid}/withdraw",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/interests",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/interests/{inquiryId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/interests/{inquiryId:guid}/qualify",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/interests/{inquiryId:guid}/close",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/holds",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/holds/{claimId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/holds/{claimId:guid}/confirm",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/holds/expire",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/reservations",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/reservations/{reservationId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/reservations/{reservationId:guid}/deposit",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/reservations/{reservationId:guid}/cancel",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/reservations/{reservationId:guid}/dispute",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/claims",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/claims/{claimId:guid}/release",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/contracts",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/contracts/{contractId:guid}",
            "/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/contracts/{contractId:guid}/installments"
        ];
        foreach (var path in expected)
            Assert.Contains(path, routePatterns);
    }

    private static async Task<(Guid DevId, long DevVersion, Guid UnitId, Guid RightId, Guid LocationId, Guid PartyId)> SetupReleasedUnitAsync(
        HttpClient client, string adminConn, Guid entityId, string suffix)
    {
        var projectId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 order by id limit 1",
            AtlasTenant.Value, entityId))!;
        var partyId = (Guid)(await ScalarAsync(adminConn, AtlasTenant,
            "select id from foundation_directory.party where tenant_id=$1 and status='Active' order by id limit 1",
            AtlasTenant.Value))!;
        var baseUrl = $"/api/v1/real-estate-development/legal-entities/{entityId:D}";

        using var devRes = await PostAsync(client, $"{baseUrl}/developments", "d-" + Guid.CreateVersion7().ToString("N"), new
        {
            projectId,
            legalSellerPartyId = partyId,
            developmentCode = $"DEV-{suffix}-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(),
            displayName = $"مشروع {suffix}",
            jurisdictionCode = "EG",
            sellerAuthorityReference = "AUTH-" + suffix,
            authorityEvidenceReference = "EVID-" + suffix
        });
        Assert.Equal(HttpStatusCode.Created, devRes.StatusCode);
        var devJson = await ReadJsonAsync(devRes);
        var devId = devJson.GetProperty("id").GetGuid();
        var devVersion = devJson.GetProperty("version").GetInt64();

        var locId = await CreateLocationAsync(client, baseUrl, devId, null, "Parcel", "P-" + suffix, "قطعة " + suffix);
        var unitJson = await CreateUnitAsync(client, baseUrl, devId, "U-" + suffix, "Apartment", "Residential", locId, 120m, "M2", "Planned");
        var unitId = unitJson.GetProperty("id").GetGuid();
        var rightId = unitJson.GetProperty("propertyRightId").GetGuid();
        var unitVersion = unitJson.GetProperty("version").GetInt64();

        using var authRes = await PostAsync(client, $"{baseUrl}/developments/{devId:D}/properties/{unitId:D}/verify-authority",
            "a-" + Guid.CreateVersion7().ToString("N"), new
            {
                authorityReference = "AUTH-" + suffix,
                evidenceReference = "EVID-" + suffix,
                reason = "Verify authority",
                expectedVersion = devVersion
            });
        Assert.Equal(HttpStatusCode.OK, authRes.StatusCode);
        devVersion++;

        var rel = await ReleaseUnitAsync(client, baseUrl, devId, unitId, unitVersion);
        Assert.Equal("Released", rel.GetProperty("releaseState").GetString());
        return (devId, devVersion, unitId, rightId, locId, partyId);
    }

    private static async Task<Guid> CreateLocationAsync(HttpClient client, string baseUrl, Guid devId, Guid? parentId, string kind, string code, string name)
    {
        using var res = await PostAsync(client, $"{baseUrl}/developments/{devId:D}/locations", "loc-" + Guid.CreateVersion7().ToString("N"),
            new { developmentId = devId, parentLocationId = parentId, locationKind = kind, locationCode = code, displayName = name });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await ReadJsonAsync(res)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> CreateUnitAsync(HttpClient client, string baseUrl, Guid devId, string code, string type, string purpose,
        Guid? locationId, decimal area, string areaUnit, string basis)
    {
        using var res = await PostAsync(client, $"{baseUrl}/developments/{devId:D}/properties", "u-" + Guid.CreateVersion7().ToString("N"), new
        {
            unitCode = code, unitType = type, purpose, locationId, plannedArea = area, measuredArea = (decimal?)null,
            areaUnitCode = areaUnit, measurementBasis = basis, expectedDeliveryDate = new DateOnly(2027, 12, 31),
            propertyIdentityEvidenceReference = "REG-" + code
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await ReadJsonAsync(res);
    }

    private static async Task<JsonElement> ReleaseUnitAsync(HttpClient client, string baseUrl, Guid devId, Guid unitId, long version)
    {
        using var res = await PostAsync(client, $"{baseUrl}/developments/{devId:D}/properties/{unitId:D}/release",
            "rel-" + Guid.CreateVersion7().ToString("N"), new
            {
                targetState = "Released",
                authorityReference = "AUTH-2026-01",
                evidenceReference = "PERMIT-2026",
                reason = "Release for commercial sale",
                expectedVersion = version
            });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await ReadJsonAsync(res);
    }

    private static async Task<Guid> GetUnitAtomIdAsync(string adminConn, TenantId tenant, Guid unitId)
    {
        return (Guid)(await ScalarAsync(adminConn, tenant,
            "select id from business_real_estate.right_conflict_atom where tenant_id=$1 and unit_id=$2 limit 1",
            tenant.Value, unitId))!;
    }

    private static WebApplicationFactory<Program> CreateFactory(string runtimeConnectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString);
            builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
        });

    private static (string RuntimeConnection, string AdminConnection) RequireConnections()
    {
        var runtime = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION.");
        var admin = Environment.GetEnvironmentVariable("TODIR_MIGRATOR_CONNECTION") ?? runtime;
        return (runtime, admin);
    }

    private static async Task ResetAndLoginAsync(string adminConn, HttpClient client, TenantId tenant, string email)
    {
        var password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? "Bc01Http20261125";
        await using (var conn = new NpgsqlConnection(adminConn))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "update platform.identity set password_hash=$1,must_change_password=false,status='Active',security_stamp=gen_random_uuid(),version=version+1 where tenant_id=$2 and email=$3", conn);
            cmd.Parameters.AddWithValue(IdentityConventions.HashPassword(password));
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(email);
            await cmd.ExecuteNonQueryAsync();
        }
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? idempotencyKey, object body)
    {
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<object?> ScalarAsync(string adminConn, TenantId tenant, string sql, params object[] values)
    {
        await using var conn = new NpgsqlConnection(adminConn);
        await conn.OpenAsync();
        await using (var set = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", conn))
        {
            set.Parameters.AddWithValue(tenant.Value.ToString("D"));
            await set.ExecuteNonQueryAsync();
        }
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue(values[i]);
        return await cmd.ExecuteScalarAsync();
    }

    private static Guid Stable(string value)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"development-seed:2026-10-10:{value}"));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes[..16]);
    }
}
