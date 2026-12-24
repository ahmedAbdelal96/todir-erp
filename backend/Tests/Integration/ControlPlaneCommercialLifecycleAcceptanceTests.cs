using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.ControlPlane;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ControlPlaneCommercialLifecycleAcceptanceTests
{
    private static readonly object[] TrialOverrideGrants = [new { type = "Limit", key = "users", limit = 4 }];
    private static readonly string[] TransferOperatorPermissions = ["control_plane.customer.assign"];
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task B01ThroughB10CommercialLifecycleUsesAuthenticatedOwnerApisAndPersistedRecords()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var defaultPassword = SeedPassword(configuration);
        var acceptancePassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD") ?? defaultPassword;
        var tenantSeedPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? defaultPassword;
        using var operatorClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(operatorClient, "control-plane-operator@atlas.com", acceptancePassword, acceptancePassword);
        var mfaSecret = await EnrollMfaAsync(operatorClient);
        using var operatorSession = await operatorClient.GetAsync("/api/v1/admin/session");
        EnsureStatus(operatorSession, HttpStatusCode.OK, "The Development operator did not authenticate for commercial acceptance.");
        using var operatorJson = JsonDocument.Parse(await operatorSession.Content.ReadAsStreamAsync());
        var operatorId = operatorJson.RootElement.GetProperty("operatorId").GetGuid();

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var customer = await CreateCustomerAsync(operatorClient, suffix);
        var basicPlan = await CreatePlanAsync(operatorClient, suffix, "basic", "Public", 100m, 8, 8800);
        var nextBasicPlan = await CreatePlanAsync(operatorClient, suffix, "basic-next", "Public", 110m, 9, 8801);
        var privatePlan = await CreatePlanAsync(operatorClient, suffix, "private", "Private", 250m, 6, 8810);
        using (var publicCatalogResponse = await operatorClient.GetAsync("/api/v1/public/plans"))
        {
            EnsureStatus(publicCatalogResponse, HttpStatusCode.OK, "Public package catalog could not be read.");
            using var catalog = JsonDocument.Parse(await publicCatalogResponse.Content.ReadAsStreamAsync());
            var items = catalog.RootElement.EnumerateArray().ToArray();
            var basic = items.Single(item => item.GetProperty("nameEn").GetString() == basicPlan.NameEn);
            Assert.Equal(basicPlan.NameAr, basic.GetProperty("nameAr").GetString());
            Assert.Equal(basicPlan.DisplayOrder, basic.GetProperty("displayOrder").GetInt32());
            Assert.DoesNotContain(items, item => item.GetProperty("nameEn").GetString() == privatePlan.NameEn);
            Assert.True(Array.FindIndex(items, item => item.GetProperty("nameEn").GetString() == basicPlan.NameEn) < Array.FindIndex(items, item => item.GetProperty("nameEn").GetString() == nextBasicPlan.NameEn), "Published basic packages did not respect configured display order.");
        }

        // Editing the draft to public is not a publication of the already accepted private version.
        var privateDraft = await SavePlanAsync(operatorClient, privatePlan with { Visibility = "Public" }, privatePlan.RowVersion);
        using (var catalogResponse = await operatorClient.GetAsync("/api/v1/public/plans"))
        {
            EnsureStatus(catalogResponse, HttpStatusCode.OK, "Public catalog could not be read after a draft visibility edit.");
            using var catalog = JsonDocument.Parse(await catalogResponse.Content.ReadAsStreamAsync());
            Assert.DoesNotContain(catalog.RootElement.EnumerateArray(), item => item.GetProperty("nameEn").GetString() == privatePlan.NameEn);
        }
        privatePlan = (await SavePlanAsync(operatorClient, privateDraft with { Visibility = "Private" }, privateDraft.RowVersion)) with { PublishedVersion = privatePlan.PublishedVersion };

        var mainTenant = await ProvisionTenantAsync(operatorClient, suffix, mfaSecret);
        var directSubscription = await IssueSubscriptionAsync(operatorClient, customer.Id, mainTenant.Id, basicPlan, 87.50m, DateTimeOffset.UtcNow.AddDays(50), $"b01-direct-{suffix}");
        Assert.Equal("Active", directSubscription.Status);
        Assert.Equal(87.50m, directSubscription.AgreedAmount);
        Assert.Equal(1, directSubscription.PlanVersion);
        var differentCustomer = await CreateCustomerAsync(operatorClient, suffix + "wrongtenant");
        using (var wrongTenant = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/trials", new
        {
            customerId = differentCustomer.Id, tenantId = mainTenant.Id, planId = privatePlan.Id, planVersion = privatePlan.PublishedVersion,
            startsAt = DateTimeOffset.UtcNow.AddMinutes(-1), expiresAt = DateTimeOffset.UtcNow.AddDays(5), idempotencyKey = $"b01-wrong-customer-{suffix}"
        }))
            Assert.Equal(HttpStatusCode.BadRequest, wrongTenant.StatusCode);

        var directReceipt = new
        {
            amount = 12.50m, currencyCode = "EGP", receivedAt = DateTimeOffset.UtcNow,
            paymentMethod = "Cash", reference = (string?)null, note = (string?)null,
            allocations = Array.Empty<object>(), idempotencyKey = $"b01-direct-receipt-{suffix}"
        };
        using (var received = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{directSubscription.Id}/receipts", directReceipt))
            EnsureStatus(received, HttpStatusCode.OK, "Direct partial receipt without due schedule could not be saved.");
        using (var detail = await operatorClient.GetAsync($"/api/v1/admin/subscriptions/{directSubscription.Id}/collections"))
        {
            EnsureStatus(detail, HttpStatusCode.OK, "Direct receipt balance could not be read.");
            using var readback = JsonDocument.Parse(await detail.Content.ReadAsStreamAsync());
            Assert.Equal(12.50m, readback.RootElement.GetProperty("collectedAmount").GetDecimal());
            Assert.Equal(75m, readback.RootElement.GetProperty("outstandingAmount").GetDecimal());
            Assert.Empty(readback.RootElement.GetProperty("installments").EnumerateArray());
        }
        using (var overpayment = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{directSubscription.Id}/receipts", new
        {
            amount = 76m, directReceipt.currencyCode, directReceipt.receivedAt, directReceipt.paymentMethod,
            directReceipt.reference, directReceipt.note, directReceipt.allocations, idempotencyKey = $"b01-overpayment-{suffix}"
        }))
            Assert.Equal(HttpStatusCode.BadRequest, overpayment.StatusCode);

        var editedPlan = await SavePlanAsync(operatorClient, basicPlan with { Price = 125m, NameEn = basicPlan.NameEn + " revised", NameAr = basicPlan.NameAr + " محدث", DisplayOrder = 8802 }, basicPlan.RowVersion);
        var versionTwo = await PublishPlanAsync(operatorClient, editedPlan.Id, editedPlan.RowVersion);
        using (var oldPlanVersion = await operatorClient.GetAsync($"/api/v1/admin/plans/{basicPlan.Id}/versions/1"))
        {
            EnsureStatus(oldPlanVersion, HttpStatusCode.OK, "The original accepted package version was not retained.");
            using var historical = JsonDocument.Parse(await oldPlanVersion.Content.ReadAsStreamAsync());
            Assert.Equal(100m, historical.RootElement.GetProperty("price").GetDecimal());
            Assert.Equal(basicPlan.NameAr, historical.RootElement.GetProperty("nameAr").GetString());
        }
        using (var subscriptionList = await operatorClient.GetAsync($"/api/v1/admin/subscriptions?customerId={customer.Id}"))
        {
            EnsureStatus(subscriptionList, HttpStatusCode.OK, "The accepted agreement could not be read after package versioning.");
            using var subscriptions = JsonDocument.Parse(await subscriptionList.Content.ReadAsStreamAsync());
            var agreement = subscriptions.RootElement.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == directSubscription.Id);
            Assert.Equal(1, agreement.GetProperty("planVersion").GetInt32());
            Assert.Equal(87.50m, agreement.GetProperty("agreedAmount").GetDecimal());
            Assert.Equal(basicPlan.Id, agreement.GetProperty("planId").GetGuid());
            Assert.Equal(basicPlan.NameEn, agreement.GetProperty("planName").GetString());
            Assert.Equal(basicPlan.NameAr, agreement.GetProperty("planNameAr").GetString());
        }
        using (var exactAgreement = await operatorClient.GetAsync($"/api/v1/admin/subscriptions/{directSubscription.Id}"))
        {
            EnsureStatus(exactAgreement, HttpStatusCode.OK, "The accepted agreement could not be retrieved by its exact ID.");
            using var agreement = JsonDocument.Parse(await exactAgreement.Content.ReadAsStreamAsync());
            Assert.Equal(basicPlan.NameEn, agreement.RootElement.GetProperty("planName").GetString());
        }
        using (var hidden = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/plans/{basicPlan.Id}", PlanBody(editedPlan with { Active = false }, editedPlan.RowVersion + 1)))
            EnsureStatus(hidden, HttpStatusCode.OK, "Hiding a package failed.");
        using (var publicCatalogResponse = await operatorClient.GetAsync("/api/v1/public/plans"))
        {
            EnsureStatus(publicCatalogResponse, HttpStatusCode.OK, "Public catalog failed after hiding a package.");
            using var catalog = JsonDocument.Parse(await publicCatalogResponse.Content.ReadAsStreamAsync());
            Assert.DoesNotContain(catalog.RootElement.EnumerateArray(), item => item.GetProperty("nameEn").GetString() == editedPlan.NameEn);
            Assert.DoesNotContain(catalog.RootElement.EnumerateArray(), item => item.GetProperty("nameEn").GetString() == privatePlan.NameEn);
        }
        var renewedPlan = editedPlan with { PublishedVersion = versionTwo, RowVersion = editedPlan.RowVersion + 1 };

        var settings = await GetTrialSettingsAsync(operatorClient);
        using (var configuredTrial = await SendAsync(operatorClient, HttpMethod.Put, "/api/v1/admin/trial-settings", new { defaultDurationDays = 45, expectedVersion = settings.Version }))
            if (configuredTrial.StatusCode != HttpStatusCode.OK) throw new InvalidOperationException($"Operator-configured trial duration could not be saved at version {settings.Version}. Observed {(int)configuredTrial.StatusCode}: {await configuredTrial.Content.ReadAsStringAsync()}");
        var trialTenant = await ProvisionTenantAsync(operatorClient, suffix + "trial", mfaSecret);
        var trialCustomer = await CreateCustomerAsync(operatorClient, suffix + "trial");
        var trialStart = DateTimeOffset.UtcNow.AddMinutes(-1);
        var trialExpiry = DateTimeOffset.UtcNow.AddDays(11);
        var activeTrial = await IssueTrialAsync(operatorClient, trialCustomer.Id, trialTenant.Id, privatePlan, trialStart, trialExpiry, $"b03-trial-{suffix}", TrialOverrideGrants);
        Assert.Equal("Active", activeTrial.Status);
        var persistedTrial = await ReadTrialStateAsync(factory.Services.GetRequiredService<NpgsqlDataSource>(), activeTrial.Id);
        Assert.Equal(activeTrial.Version, persistedTrial.Version);
        Assert.Equal("Active", persistedTrial.Status);
        Assert.Equal(trialExpiry, activeTrial.ExpiresAt, TimeSpan.FromSeconds(2));
        var extendedExpiry = trialExpiry.AddDays(7);
        using (var extend = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/trials/{activeTrial.Id}/extend", new { expectedVersion = activeTrial.Version, expiresAt = extendedExpiry, reason = "Authorized customer evaluation extension" }))
        {
            if (extend.StatusCode != HttpStatusCode.OK) throw new InvalidOperationException($"Trial extension for {activeTrial.Id:D} at version {activeTrial.Version} was not accepted. Persisted version/status {persistedTrial.Version}/{persistedTrial.Status}; observed {(int)extend.StatusCode}: {await extend.Content.ReadAsStringAsync()}");
            using var body = JsonDocument.Parse(await extend.Content.ReadAsStreamAsync());
            Assert.Equal(extendedExpiry, body.RootElement.GetProperty("expiresAt").GetDateTimeOffset(), TimeSpan.FromSeconds(2));
        }
        var endedTenant = await ProvisionTenantAsync(operatorClient, suffix + "ended", mfaSecret);
        var endedCustomer = await CreateCustomerAsync(operatorClient, suffix + "ended");
        var endedTrial = await IssueTrialAsync(operatorClient, endedCustomer.Id, endedTenant.Id, privatePlan, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(8), $"b03-ended-{suffix}");
        using (var end = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/trials/{endedTrial.Id}/end", new { expectedVersion = endedTrial.Version, reason = "Customer declined further evaluation" }))
        {
            EnsureStatus(end, HttpStatusCode.OK, "Early trial termination was not accepted.");
            using var body = JsonDocument.Parse(await end.Content.ReadAsStreamAsync());
            Assert.Equal("Ended", body.RootElement.GetProperty("status").GetString());
        }

        var conversion = new
        {
            customerId = trialCustomer.Id, tenantId = trialTenant.Id, planId = privatePlan.Id, planVersion = privatePlan.PublishedVersion,
            startsAt = DateTimeOffset.UtcNow.AddMinutes(-1), validUntil = DateTimeOffset.UtcNow.AddDays(35), agreedAmount = 64m,
            currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = $"b04-convert-{suffix}"
        };
        ControlPlaneSubscription convertedSubscription;
        using (var convert = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/trials/{activeTrial.Id}/convert", new { expectedVersion = activeTrial.Version + 1, subscription = conversion }))
        {
            EnsureStatus(convert, HttpStatusCode.OK, "Active trial could not convert to a paid agreement.");
            convertedSubscription = await convert.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Trial conversion response was empty.");
        }
        using (var replayConversion = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/trials/{activeTrial.Id}/convert", new { expectedVersion = activeTrial.Version + 1, subscription = conversion }))
        {
            EnsureStatus(replayConversion, HttpStatusCode.OK, "Same-key trial conversion replay did not return the committed agreement.");
            var replayed = await replayConversion.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Trial conversion replay response was empty.");
            Assert.Equal(convertedSubscription.Id, replayed.Id);
        }
        using (var trialList = await operatorClient.GetAsync($"/api/v1/admin/trials?customerId={trialCustomer.Id}"))
        {
            EnsureStatus(trialList, HttpStatusCode.OK, "Converted trial was not persisted.");
            using var rows = JsonDocument.Parse(await trialList.Content.ReadAsStreamAsync());
            Assert.Equal("Converted", rows.RootElement.EnumerateArray().Single().GetProperty("status").GetString());
        }
        using (var conversionCollections = await operatorClient.GetAsync($"/api/v1/admin/subscriptions/{convertedSubscription.Id}/collections"))
        {
            EnsureStatus(conversionCollections, HttpStatusCode.OK, "Converted agreement collection record could not be read.");
            using var detail = JsonDocument.Parse(await conversionCollections.Content.ReadAsStreamAsync());
            Assert.Empty(detail.RootElement.GetProperty("receipts").EnumerateArray());
        }
        RestoreTrialSettings(operatorClient, settings, 45);

        var directCustomer = await CreateCustomerAsync(operatorClient, suffix + "negotiated");
        var negotiatedTenant = await ProvisionTenantAsync(operatorClient, suffix + "negotiated", mfaSecret);
        var negotiated = await IssueSubscriptionAsync(operatorClient, directCustomer.Id, negotiatedTenant.Id, privatePlan, 73.25m, DateTimeOffset.UtcNow.AddDays(37), $"b05-negotiated-{suffix}");
        Assert.Equal(73.25m, negotiated.AgreedAmount);
        Assert.Equal("Active", negotiated.Status);

        var nextTermStart = negotiated.ValidUntil;
        var scheduledRenewalBody = new
        {
            expectedVersion = negotiated.Version, startsAt = nextTermStart, validUntil = nextTermStart.AddDays(31), agreedAmount = 69m,
            currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = $"b06-scheduled-{suffix}", reason = "Renew before current paid term expires"
        };
        ControlPlaneSubscription scheduledRenewal;
        using (var renewal = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{negotiated.Id}/renewals", scheduledRenewalBody, mfaSecret))
        {
            EnsureStatus(renewal, HttpStatusCode.OK, "Early renewal could not be scheduled.");
            scheduledRenewal = await renewal.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Scheduled renewal response was empty.");
        }
        AssertDateClose(negotiated.ValidUntil, scheduledRenewal.ValidUntil);
        AssertDateClose(negotiated.StartsAt, scheduledRenewal.StartsAt);
        AssertDateClose(nextTermStart, scheduledRenewal.NextRenewalStartsAt!.Value);
        using (var replay = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{negotiated.Id}/renewals", scheduledRenewalBody, mfaSecret))
        {
            EnsureStatus(replay, HttpStatusCode.OK, "Scheduled renewal idempotency replay failed.");
            var replayed = await replay.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Scheduled renewal replay response was empty.");
            Assert.Equal(scheduledRenewal.Id, replayed.Id);
            Assert.Equal(scheduledRenewal.Version, replayed.Version);
            AssertDateClose(scheduledRenewal.ValidUntil, replayed.ValidUntil);
        }
        using (var secondRenewal = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{negotiated.Id}/renewals", new
        {
            expectedVersion = scheduledRenewal.Version, scheduledRenewalBody.startsAt, scheduledRenewalBody.validUntil,
            scheduledRenewalBody.agreedAmount, scheduledRenewalBody.currencyCode, scheduledRenewalBody.periodUnit, scheduledRenewalBody.periodCount,
            idempotencyKey = $"b06-overlapping-{suffix}", scheduledRenewalBody.reason
        }, mfaSecret))
            Assert.Equal(HttpStatusCode.Conflict, secondRenewal.StatusCode);

        using (var persisted = await operatorClient.GetAsync($"/api/v1/admin/subscriptions?customerId={directCustomer.Id}"))
        {
            EnsureStatus(persisted, HttpStatusCode.OK, "Scheduled renewal state was not readable.");
            using var rows = JsonDocument.Parse(await persisted.Content.ReadAsStreamAsync());
            var row = rows.RootElement.EnumerateArray().Single();
            AssertDateClose(negotiated.ValidUntil, row.GetProperty("validUntil").GetDateTimeOffset());
            Assert.Equal("Active", row.GetProperty("status").GetString());
            AssertDateClose(nextTermStart, row.GetProperty("nextRenewalStartsAt").GetDateTimeOffset());
        }
        using (var exactRenewal = await operatorClient.GetAsync($"/api/v1/admin/subscriptions/{negotiated.Id}"))
        {
            EnsureStatus(exactRenewal, HttpStatusCode.OK, "Scheduled renewal could not be retrieved by exact subscription ID.");
            using var row = JsonDocument.Parse(await exactRenewal.Content.ReadAsStreamAsync());
            AssertDateClose(nextTermStart, row.RootElement.GetProperty("nextRenewalStartsAt").GetDateTimeOffset());
        }
        var scheduledHistory = await ReadRenewalStateAsync(factory.Services.GetRequiredService<NpgsqlDataSource>(), negotiated.Id, $"b06-scheduled-{suffix}");
        Assert.Equal("Scheduled", scheduledHistory.Status);
        AssertDateClose(nextTermStart, scheduledHistory.StartsAt);

        var expiredCustomer = await CreateCustomerAsync(operatorClient, suffix + "expired");
        var expiredTenant = await ProvisionTenantAsync(operatorClient, suffix + "expired", mfaSecret);
        var expiredStarts = DateTimeOffset.UtcNow.AddDays(-40);
        var expiredUntil = DateTimeOffset.UtcNow.AddDays(-2);
        var expiredAgreement = await IssueSubscriptionAsync(operatorClient, expiredCustomer.Id, expiredTenant.Id, privatePlan, 120m, expiredUntil, $"b07-expired-{suffix}", expiredStarts);
        var revivalBody = new
        {
            expectedVersion = expiredAgreement.Version, startsAt = expiredAgreement.ValidUntil, validUntil = DateTimeOffset.UtcNow.AddDays(30),
            agreedAmount = 105m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1,
            idempotencyKey = $"b07-revival-{suffix}", reason = "Renew expired commercial agreement"
        };
        ControlPlaneSubscription revived;
        using (var renewal = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{expiredAgreement.Id}/renewals", revivalBody, mfaSecret))
        {
            EnsureStatus(renewal, HttpStatusCode.OK, "Expired agreement renewal failed.");
            revived = await renewal.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Expired renewal response was empty.");
        }
        var amendmentPlan = await CreatePlanAsync(operatorClient, suffix, "amend", "Private", 145m, 14, 8910);
        var amendmentBody = new { expectedVersion = revived.Version, planId = amendmentPlan.Id, planVersion = amendmentPlan.PublishedVersion, agreedAmount = 99m, currencyCode = "EGP", periodUnit = "Month", periodCount = 2, reason = "Approved amended package and term" };
        using (var amendment = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{revived.Id}/amendments", amendmentBody, mfaSecret))
        {
            if (amendment.StatusCode != HttpStatusCode.OK) throw new InvalidOperationException($"Subscription amendment failed. Observed {(int)amendment.StatusCode}: {await amendment.Content.ReadAsStringAsync()}");
            using var body = JsonDocument.Parse(await amendment.Content.ReadAsStreamAsync());
            Assert.Equal(amendmentPlan.PublishedVersion, body.RootElement.GetProperty("planVersion").GetInt32());
            Assert.Equal(99m, body.RootElement.GetProperty("agreedAmount").GetDecimal());
        }
        using (var stale = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{revived.Id}/amendments", amendmentBody, mfaSecret))
            Assert.True(stale.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest, $"Stale amendment was not rejected; HTTP {(int)stale.StatusCode}.");
        using (var history = await operatorClient.GetAsync($"/api/v1/admin/plans/{privatePlan.Id}/versions/{privatePlan.PublishedVersion}"))
        {
            EnsureStatus(history, HttpStatusCode.OK, "Accepted package grant/version evidence was not retained.");
            using var version = JsonDocument.Parse(await history.Content.ReadAsStreamAsync());
            Assert.Equal(250m, version.RootElement.GetProperty("price").GetDecimal());
        }

        var collectionCustomer = await CreateCustomerAsync(operatorClient, suffix + "collection");
        var collectionTenant = await ProvisionTenantAsync(operatorClient, suffix + "collection", mfaSecret);
        var collectionAgreement = await IssueSubscriptionAsync(operatorClient, collectionCustomer.Id, collectionTenant.Id, privatePlan, 600m, DateTimeOffset.UtcNow.AddDays(60), $"b08-collection-{suffix}");
        var originalSchedule = new[]
        {
            new { dueAt = DateTimeOffset.UtcNow.AddDays(-2), amount = 200m },
            new { dueAt = DateTimeOffset.UtcNow.AddDays(4), amount = 200m },
            new { dueAt = DateTimeOffset.UtcNow.AddDays(8), amount = 200m }
        };
        using (var schedule = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/installments", new { installments = originalSchedule }))
            EnsureStatus(schedule, HttpStatusCode.OK, "Exact installment schedule was not saved.");
        var firstInstallmentId = await FirstInstallmentIdAsync(operatorClient, collectionAgreement.Id);
        var secondInstallmentId = await SecondInstallmentIdAsync(operatorClient, collectionAgreement.Id);
        var partialReceiptBody = new
        {
            amount = 75m, currencyCode = "EGP", receivedAt = DateTimeOffset.UtcNow.AddMinutes(-1), paymentMethod = "BankTransfer",
            reference = $"b08-partial-{suffix}", note = "Partial installment collection", allocations = new[] { new { installmentId = firstInstallmentId, amount = 75m } }, idempotencyKey = $"b08-receipt-one-{suffix}"
        };
        using (var unallocated = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/receipts", new
        {
            amount = 80m, partialReceiptBody.currencyCode, partialReceiptBody.receivedAt, partialReceiptBody.paymentMethod,
            partialReceiptBody.reference, partialReceiptBody.note, partialReceiptBody.allocations, idempotencyKey = $"b08-unallocated-{suffix}"
        }))
            Assert.Equal(HttpStatusCode.BadRequest, unallocated.StatusCode);
        Guid partialReceiptId;
        using (var receipt = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/receipts", partialReceiptBody))
        {
            EnsureStatus(receipt, HttpStatusCode.OK, "Partial collection could not be recorded.");
            using var body = JsonDocument.Parse(await receipt.Content.ReadAsStreamAsync());
            partialReceiptId = body.RootElement.GetProperty("id").GetGuid();
        }
        using (var replay = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/receipts", partialReceiptBody))
        {
            EnsureStatus(replay, HttpStatusCode.OK, "Receipt replay failed.");
            using var body = JsonDocument.Parse(await replay.Content.ReadAsStreamAsync());
            Assert.Equal(partialReceiptId, body.RootElement.GetProperty("id").GetGuid());
        }
        var splitReceiptBody = new
        {
            amount = 125m, currencyCode = "EGP", receivedAt = DateTimeOffset.UtcNow, paymentMethod = "Cash", reference = (string?)null, note = "Split installment collection",
            allocations = new[] { new { installmentId = firstInstallmentId, amount = 50m }, new { installmentId = secondInstallmentId, amount = 75m } }, idempotencyKey = $"b08-split-{suffix}"
        };
        Guid splitReceiptId;
        using (var split = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/receipts", splitReceiptBody))
        {
            EnsureStatus(split, HttpStatusCode.OK, "Split collection allocation failed.");
            using var body = JsonDocument.Parse(await split.Content.ReadAsStreamAsync());
            splitReceiptId = body.RootElement.GetProperty("id").GetGuid();
        }
        using (var replay = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/receipts", splitReceiptBody))
        {
            EnsureStatus(replay, HttpStatusCode.OK, "Split collection idempotency replay failed.");
            using var body = JsonDocument.Parse(await replay.Content.ReadAsStreamAsync());
            Assert.Equal(splitReceiptId, body.RootElement.GetProperty("id").GetGuid());
        }
        using (var amendment = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/subscriptions/{collectionAgreement.Id}/installments", new
        {
            expectedVersion = collectionAgreement.Version, reason = "Reschedule outstanding balances after partial collections",
            installments = new[]
            {
                new { dueAt = DateTimeOffset.UtcNow.AddDays(-1), amount = 200m },
                new { dueAt = DateTimeOffset.UtcNow.AddDays(5), amount = 100m },
                new { dueAt = DateTimeOffset.UtcNow.AddDays(10), amount = 100m }
            }
        }))
        {
            EnsureStatus(amendment, HttpStatusCode.OK, "Partial collection installment amendment failed.");
            using var body = JsonDocument.Parse(await amendment.Content.ReadAsStreamAsync());
            var rows = body.RootElement.EnumerateArray().ToArray();
            Assert.Equal(600m, rows.Sum(row => row.GetProperty("amount").GetDecimal()));
            Assert.Equal(200m, rows.Sum(row => row.GetProperty("paidAmount").GetDecimal()));
        }
        using (var reversal = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/receipts/{splitReceiptId}/reversals", new { expectedVersion = 1, reason = "Reverse duplicated bank settlement" }, mfaSecret))
            EnsureStatus(reversal, HttpStatusCode.NoContent, "Authorized receipt reversal failed.");
        using (var collections = await operatorClient.GetAsync($"/api/v1/admin/subscriptions/{collectionAgreement.Id}/collections"))
        {
            EnsureStatus(collections, HttpStatusCode.OK, "Adjusted collection history could not be read.");
            using var body = JsonDocument.Parse(await collections.Content.ReadAsStreamAsync());
            Assert.Contains(body.RootElement.GetProperty("receipts").EnumerateArray(), receipt => receipt.GetProperty("id").GetGuid() == splitReceiptId && receipt.GetProperty("status").GetString() == "Reversed");
            var first = body.RootElement.GetProperty("installments")[0];
            Assert.Equal(325m, first.GetProperty("amount").GetDecimal());
            Assert.Equal(75m, first.GetProperty("paidAmount").GetDecimal());
        }
        using (var reminder = await operatorClient.GetAsync("/api/v1/admin/collections/reminder-policy"))
        {
            EnsureStatus(reminder, HttpStatusCode.OK, "Durable collection reminder contract could not be read.");
            using var body = JsonDocument.Parse(await reminder.Content.ReadAsStreamAsync());
            Assert.NotEmpty(body.RootElement.GetProperty("reminderDaysBeforeDue").EnumerateArray());
        }

        var limitedCustomer = await CreateCustomerAsync(operatorClient, suffix + "limit");
        var limitedTenant = await ProvisionTenantAsync(operatorClient, suffix + "limit", mfaSecret);
        var limitedPlan = await CreatePlanAsync(operatorClient, suffix, "limited", "Private", 30m, 4, 8920);
        var limitedAgreement = await IssueSubscriptionAsync(operatorClient, limitedCustomer.Id, limitedTenant.Id, limitedPlan, 30m, DateTimeOffset.UtcNow.AddDays(30), $"b09-limit-{suffix}");
        using var limitedAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(limitedAdmin, limitedTenant.AdministratorEmail, limitedTenant.TemporaryPassword, defaultPassword);
        var userOne = await CreateTenantUserAsync(limitedAdmin, limitedTenant.Id, $"one{suffix}");
        var userTwo = await CreateTenantUserAsync(limitedAdmin, limitedTenant.Id, $"two{suffix}");
        var concurrentUsers = await Task.WhenAll(
            CreateTenantUserResponseAsync(limitedAdmin, limitedTenant.Id, $"racea{suffix}"),
            CreateTenantUserResponseAsync(limitedAdmin, limitedTenant.Id, $"raceb{suffix}"));
        Assert.Single(concurrentUsers, status => status == HttpStatusCode.Created);
        Assert.Single(concurrentUsers, status => status == HttpStatusCode.Conflict);
        using (var deactivate = await SendAsync(limitedAdmin, HttpMethod.Post, $"/api/v1/tenants/{limitedTenant.Id}/users/{userOne}/deactivate"))
            EnsureStatus(deactivate, HttpStatusCode.NoContent, "User deactivation failed before membership-limit reactivation proof.");
        using (var reactivate = await SendAsync(limitedAdmin, HttpMethod.Post, $"/api/v1/tenants/{limitedTenant.Id}/users/{userOne}/reactivate"))
            EnsureStatus(reactivate, HttpStatusCode.NoContent, "Reactivation under the available users limit failed.");
        using (var unsupported = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/plans", new
        {
            code = $"unsupported-{suffix}", name = "Unsupported limit", visibility = "Private", active = true, price = 1m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1,
            grants = new[] { new { type = "Limit", key = "storage", limit = 10 } }, expectedVersion = 0, nameAr = "حد غير مدعوم", descriptionEn = "Unsupported acceptance input", descriptionAr = "اختبار حد غير مدعوم", displayOrder = 9999
        }))
            Assert.True(unsupported.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict, "Unsupported commercial limit was accepted.");
        Assert.NotEqual(Guid.Empty, userTwo);
        Assert.NotEqual(Guid.Empty, limitedAgreement.Id);

        var websiteInquiry = new { contactName = "Mission B Website Lead", companyName = $"Mission B {suffix}", email = $"website-{suffix}@example.test", phone = (string?)null, requestType = "Demo", note = "Authenticated lifecycle acceptance" };
        using (var inquiry = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/public/inquiries", websiteInquiry, idempotencyKey: $"b10-inquiry-{suffix}"))
            EnsureStatus(inquiry, HttpStatusCode.Accepted, "Anonymous website inquiry was not accepted.");
        using (var inquiryReplay = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/public/inquiries", websiteInquiry, idempotencyKey: $"b10-inquiry-{suffix}"))
            EnsureStatus(inquiryReplay, HttpStatusCode.Accepted, "Exact public inquiry replay was not idempotent.");
        using (var duplicateInquiry = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/public/inquiries", new { websiteInquiry.contactName, websiteInquiry.companyName, websiteInquiry.email, websiteInquiry.phone, requestType = "Contact", note = "Follow-up from the same company" }, idempotencyKey: $"b10-inquiry-followup-{suffix}"))
            EnsureStatus(duplicateInquiry, HttpStatusCode.Accepted, "A second inquiry for the same customer could not be captured.");
        using var inquiries = await operatorClient.GetAsync($"/api/v1/admin/inquiries?search=website-{suffix}%40example.test&pageSize=20");
        EnsureStatus(inquiries, HttpStatusCode.OK, "Website inquiry was not visible in seller inbox.");
        using var inquiryRows = JsonDocument.Parse(await inquiries.Content.ReadAsStreamAsync());
        var capturedInquiries = inquiryRows.RootElement.GetProperty("items").EnumerateArray().ToArray();
        var prospectId = capturedInquiries[0].GetProperty("customerId").GetGuid();
        Assert.Equal(2, inquiryRows.RootElement.GetProperty("totalCount").GetInt32());
        Assert.All(capturedInquiries, item => Assert.Equal(prospectId, item.GetProperty("customerId").GetGuid()));
        using var sellerAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(sellerAdmin, "admin@atlas.com", tenantSeedPassword, tenantSeedPassword);
        using var sellerContextResponse = await sellerAdmin.GetAsync("/api/v1/session/context");
        EnsureStatus(sellerContextResponse, HttpStatusCode.OK, "Seller tenant development administrator could not be loaded.");
        using var sellerContext = JsonDocument.Parse(await sellerContextResponse.Content.ReadAsStreamAsync());
        var sellerTenantId = sellerContext.RootElement.GetProperty("tenantId").GetGuid();
        var transferOperatorId = await CreateTenantUserAsync(sellerAdmin, sellerTenantId, $"btransfer{suffix}");
        using (var grantTransfer = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/operators/{transferOperatorId}/permissions", new { expectedVersion = 0, permissionCodes = TransferOperatorPermissions, status = "Active", reason = "Mission B customer assignment transfer acceptance" }, mfaSecret))
            EnsureStatus(grantTransfer, HttpStatusCode.OK, "Test-owned secondary seller operator could not be granted scoped assignment authority.");
        using var prospectProfile = await operatorClient.GetAsync($"/api/v1/admin/customers/{prospectId}");
        EnsureStatus(prospectProfile, HttpStatusCode.OK, "Customer 360 profile was not available.");
        using var prospectJson = JsonDocument.Parse(await prospectProfile.Content.ReadAsStreamAsync());
        var prospect = prospectJson.RootElement.GetProperty("customer");
        var customerVersion = prospect.GetProperty("version").GetInt64();
        using (var assign = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/customers/{prospectId}/assignment", new { expectedVersion = customerVersion, assignedOperatorId = operatorId, note = "Assign website lead" }))
            EnsureStatus(assign, HttpStatusCode.OK, "Website inquiry assignment failed.");
        using (var transfer = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/customers/{prospectId}/assignment", new { expectedVersion = customerVersion + 1, assignedOperatorId = transferOperatorId, note = "Transfer website lead to a second seller operator" }))
            EnsureStatus(transfer, HttpStatusCode.OK, "Website prospect could not transfer between seller operators.");
        using (var reassign = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/customers/{prospectId}/assignment", new { expectedVersion = customerVersion + 2, assignedOperatorId = operatorId, note = "Return customer to the primary seller operator" }))
            EnsureStatus(reassign, HttpStatusCode.OK, "Website prospect could not be reassigned to its primary owner.");
        using (var convert = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/customers/{prospectId}/convert", new { expectedVersion = customerVersion + 3 }))
            EnsureStatus(convert, HttpStatusCode.OK, "Website prospect could not convert without duplicating its customer identity.");
        using (var finalProfile = await operatorClient.GetAsync($"/api/v1/admin/customers/{prospectId}"))
        {
            EnsureStatus(finalProfile, HttpStatusCode.OK, "Converted Customer 360 record was not available.");
            using var profile = JsonDocument.Parse(await finalProfile.Content.ReadAsStreamAsync());
            Assert.Equal("Customer", profile.RootElement.GetProperty("customer").GetProperty("status").GetString());
            Assert.Equal(operatorId, profile.RootElement.GetProperty("customer").GetProperty("assignedOperatorId").GetGuid());
            Assert.Equal(2, profile.RootElement.GetProperty("inquiryCount").GetInt32());
        }
        // A shared phone belongs to multiple real contacts; it is only a possible duplicate.
        var sharedPhone = "+2010" + string.Concat(suffix.Take(8).Select(character => (char)('0' + (character % 10))));
        var requestOne = new { contactName = $"First {suffix}", companyName = "Shared office one", email = (string?)null, phone = sharedPhone, requestType = "Contact", note = (string?)null };
        var requestTwo = new { contactName = $"Second {suffix}", companyName = "Shared office two", email = (string?)null, phone = sharedPhone, requestType = "Demo", note = (string?)null };
        using (var first = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/public/inquiries", requestOne, idempotencyKey: $"b10-shared-a-{suffix}"))
            EnsureStatus(first, HttpStatusCode.Accepted, "First shared-contact inquiry failed.");
        using (var second = await SendAsync(operatorClient, HttpMethod.Post, "/api/v1/public/inquiries", requestTwo, idempotencyKey: $"b10-shared-b-{suffix}"))
            EnsureStatus(second, HttpStatusCode.Accepted, "Second shared-contact inquiry failed.");
        using (var shared = await operatorClient.GetAsync($"/api/v1/admin/inquiries?search={Uri.EscapeDataString(sharedPhone)}"))
        {
            EnsureStatus(shared, HttpStatusCode.OK, "Shared contact inquiries were not readable.");
            using var rows = JsonDocument.Parse(await shared.Content.ReadAsStreamAsync());
            var items = rows.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(2, items.Select(item => item.GetProperty("customerId").GetGuid()).Distinct().Count());
            Assert.Contains(items, item => item.GetProperty("duplicateCandidateCount").GetInt32() == 1);
        }
        using (var revokeTransfer = await SendAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/operators/{transferOperatorId}/permissions", new { expectedVersion = 1, permissionCodes = Array.Empty<string>(), status = "Revoked", reason = "Mission B test-owned operator fixture cleanup" }, mfaSecret))
            EnsureStatus(revokeTransfer, HttpStatusCode.OK, "Test-owned transfer operator could not be revoked after use.");

        var usdTenant = await ProvisionTenantAsync(operatorClient, suffix + "currency", mfaSecret);
        var usdPlan = await CreatePlanAsync(operatorClient, suffix, "currency", "Private", 35m, 5, 8930, "USD");
        var usdAgreement = await IssueSubscriptionAsync(operatorClient, customer.Id, usdTenant.Id, usdPlan, 35m, DateTimeOffset.UtcNow.AddDays(30), $"b10-usd-{suffix}", currencyCode: "USD");
        using (var usdSchedule = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{usdAgreement.Id}/installments", new { installments = new[] { new { dueAt = DateTimeOffset.UtcNow.AddDays(-1), amount = 35m } } }))
            EnsureStatus(usdSchedule, HttpStatusCode.OK, "USD collection schedule could not be persisted for currency-separated dashboard evidence.");

        using (var dashboard = await operatorClient.GetAsync("/api/v1/admin/dashboard"))
        {
            EnsureStatus(dashboard, HttpStatusCode.OK, "Seller commercial dashboard read model failed.");
            using var summary = JsonDocument.Parse(await dashboard.Content.ReadAsStreamAsync());
            Assert.True(summary.RootElement.GetProperty("newInquiries30Days").GetInt32() >= 1);
            var overdue = summary.RootElement.GetProperty("overdueByCurrency").EnumerateArray().ToArray();
            Assert.Contains(overdue, amount => amount.GetProperty("currencyCode").GetString() == "EGP" && amount.GetProperty("outstandingAmount").GetDecimal() > 0);
            Assert.Contains(overdue, amount => amount.GetProperty("currencyCode").GetString() == "USD" && amount.GetProperty("outstandingAmount").GetDecimal() == 35m);
            Assert.Equal(overdue.Length, overdue.Select(amount => amount.GetProperty("currencyCode").GetString()).Distinct(StringComparer.Ordinal).Count());
        }

        _ = renewedPlan;
    }

    private static WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
        builder.UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Core.Entitlements.DevelopmentEntitlementSigning.SigningKey);
    });

    private static string SeedPassword(IConfiguration configuration) => configuration["Seed:DefaultPassword"] ?? throw new InvalidOperationException("Approved Development authentication settings are unavailable.");

    private static async Task<(Guid Id, int Version)> CreateCustomerAsync(HttpClient client, string suffix)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/customers", new { contactName = $"Mission B {suffix}", companyName = $"B {suffix}", email = $"b-{suffix}@example.test", phone = (string?)null, acquisitionSource = "Development", note = "Commercial acceptance fixture" });
        EnsureStatus(response, HttpStatusCode.Created, "Seller customer fixture creation failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return (body.RootElement.GetProperty("id").GetGuid(), body.RootElement.GetProperty("version").GetInt32());
    }

    private static async Task<PlanRef> CreatePlanAsync(HttpClient client, string suffix, string kind, string visibility, decimal price, int userLimit, int displayOrder, string currencyCode = "EGP")
    {
        var name = $"Mission B {kind} {suffix}";
        var created = await SavePlanAsync(client, new PlanRef(Guid.Empty, name, $"باقة {kind} {suffix}", visibility, true, price, userLimit, displayOrder, 0, 0, currencyCode), 0);
        var publishedVersion = await PublishPlanAsync(client, created.Id, created.RowVersion);
        return created with { PublishedVersion = publishedVersion, RowVersion = created.RowVersion + 1 };
    }

    private static async Task<PlanRef> SavePlanAsync(HttpClient client, PlanRef plan, long expectedVersion)
    {
        using var response = await SendAsync(client, plan.Id == Guid.Empty ? HttpMethod.Post : HttpMethod.Put, plan.Id == Guid.Empty ? "/api/v1/admin/plans" : $"/api/v1/admin/plans/{plan.Id}", PlanBody(plan, expectedVersion));
        EnsureStatus(response, HttpStatusCode.OK, "Package draft could not be saved.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return plan with { Id = body.RootElement.GetProperty("id").GetGuid(), RowVersion = body.RootElement.GetProperty("version").GetInt64() };
    }

    private static object PlanBody(PlanRef plan, long expectedVersion) => new
    {
        code = $"{plan.NameEn.Replace(' ', '-').ToLowerInvariant()}", name = plan.NameEn, visibility = plan.Visibility, active = plan.Active,
        price = plan.Price, currencyCode = plan.CurrencyCode, periodUnit = "Month", periodCount = 1,
        grants = new[] { new { type = "Limit", key = "users", limit = plan.UserLimit } }, expectedVersion,
        nameAr = plan.NameAr, descriptionEn = $"English description {plan.NameEn}", descriptionAr = $"وصف عربي {plan.NameAr}", displayOrder = plan.DisplayOrder
    };

    private static async Task<int> PublishPlanAsync(HttpClient client, Guid planId, long rowVersion)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/admin/plans/{planId}/publish", new { expectedVersion = rowVersion });
        EnsureStatus(response, HttpStatusCode.OK, "Package publication failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return body.RootElement.GetProperty("version").GetInt32();
    }

    private static async Task<TenantRef> ProvisionTenantAsync(HttpClient client, string suffix, string mfaSecret)
    {
        var id = Guid.NewGuid().ToString("N")[..10];
        var domain = $"b{id}.test";
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/provisioning", new
        {
            tenantSlug = $"mission-b-{id}", tenantName = $"Mission B {id}", loginDomain = domain, legalName = $"Mission B {id} Ltd",
            countryCode = "EG", currencyCode = "EGP", timeZone = "Africa/Cairo", locale = "ar-EG", branchCode = "HQ", branchName = "المقر الرئيسي",
            administratorName = "Mission B Administrator", administratorEmailPrefix = "administrator"
        }, mfaSecret, $"mission-b-provision-{suffix}-{id}");
        EnsureStatus(response, HttpStatusCode.OK, "Authorized tenant provisioning API failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return new(body.RootElement.GetProperty("tenantId").GetGuid(), $"administrator@{domain}", body.RootElement.GetProperty("temporaryPassword").GetString()!);
    }

    private static async Task<ControlPlaneSubscription> IssueSubscriptionAsync(HttpClient client, Guid customerId, Guid tenantId, PlanRef plan, decimal amount, DateTimeOffset end, string idempotencyKey, DateTimeOffset? start = null, string currencyCode = "EGP")
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/subscriptions", new
        {
            customerId, tenantId, planId = plan.Id, planVersion = plan.PublishedVersion, startsAt = start ?? DateTimeOffset.UtcNow.AddMinutes(-1), validUntil = end,
            agreedAmount = amount, currencyCode, periodUnit = "Month", periodCount = 1, idempotencyKey
        });
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var detail = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Direct negotiated subscription API failed. Expected 200; observed {(int)response.StatusCode}: {detail}");
        }
        return await response.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Subscription response was empty.");
    }

    private static async Task<ControlPlaneTrial> IssueTrialAsync(HttpClient client, Guid customerId, Guid tenantId, PlanRef plan, DateTimeOffset start, DateTimeOffset expiry, string key, object[]? grants = null)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/trials", new { customerId, tenantId, planId = plan.Id, planVersion = plan.PublishedVersion, startsAt = start, expiresAt = expiry, overrideGrants = grants, idempotencyKey = key });
        EnsureStatus(response, HttpStatusCode.OK, "Authorized trial issue API failed.");
        return await response.Content.ReadFromJsonAsync<ControlPlaneTrial>() ?? throw new InvalidOperationException("Trial response was empty.");
    }

    private static async Task<ControlPlaneTrialSettings> GetTrialSettingsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/admin/trial-settings");
        EnsureStatus(response, HttpStatusCode.OK, "Trial settings read failed.");
        var payload = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(payload) ? new(14, 0, Guid.Empty, DateTimeOffset.MinValue) : JsonSerializer.Deserialize<ControlPlaneTrialSettings>(payload, WebJson) ?? new(14, 0, Guid.Empty, DateTimeOffset.MinValue);
    }

    private static async Task<(long Version, string Status)> ReadTrialStateAsync(NpgsqlDataSource dataSource, Guid trialId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("select version,status from platform.control_plane_trial where id=$1", connection);
        command.Parameters.AddWithValue(trialId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("Persisted trial was not found.");
        return (reader.GetInt64(0), reader.GetString(1));
    }

    private static async Task<(string Status, DateTimeOffset StartsAt)> ReadRenewalStateAsync(NpgsqlDataSource dataSource, Guid subscriptionId, string idempotencyKey)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("select status,starts_at from platform.control_plane_subscription_renewal where subscription_id=$1 and idempotency_key=$2", connection);
        command.Parameters.AddWithValue(subscriptionId); command.Parameters.AddWithValue(idempotencyKey);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("Persisted scheduled renewal was not found.");
        return (reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1));
    }

    private static void RestoreTrialSettings(HttpClient client, ControlPlaneTrialSettings previous, int temporaryDuration)
    {
        using var response = SendAsync(client, HttpMethod.Put, "/api/v1/admin/trial-settings", new { defaultDurationDays = previous.DefaultDurationDays, expectedVersion = previous.Version == 0 ? 1 : previous.Version + 1 }).GetAwaiter().GetResult();
        EnsureStatus(response, HttpStatusCode.OK, "The trial duration setting could not be restored after acceptance.");
        _ = temporaryDuration;
    }

    private static async Task<Guid> FirstInstallmentIdAsync(HttpClient client, Guid subscriptionId) => await InstallmentIdAsync(client, subscriptionId, 0);
    private static async Task<Guid> SecondInstallmentIdAsync(HttpClient client, Guid subscriptionId) => await InstallmentIdAsync(client, subscriptionId, 1);

    private static async Task<Guid> InstallmentIdAsync(HttpClient client, Guid subscriptionId, int index)
    {
        using var response = await client.GetAsync($"/api/v1/admin/subscriptions/{subscriptionId}/collections");
        EnsureStatus(response, HttpStatusCode.OK, "Collection schedule read failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return body.RootElement.GetProperty("installments")[index].GetProperty("id").GetGuid();
    }

    private static async Task<HttpStatusCode> CreateTenantUserResponseAsync(HttpClient client, Guid tenantId, string prefix)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/tenants/{tenantId}/users", new { name = $"Mission B {prefix}", emailPrefix = prefix, roleIds = (Guid[]?)null });
        return response.StatusCode;
    }

    private static async Task<Guid> CreateTenantUserAsync(HttpClient client, Guid tenantId, string prefix)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/tenants/{tenantId}/users", new { name = $"Mission B {prefix}", emailPrefix = prefix, roleIds = (Guid[]?)null });
        EnsureStatus(response, HttpStatusCode.Created, "Test-owned tenant user creation failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return body.RootElement.GetProperty("user").GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null, string? mfaSecret = null, string? idempotencyKey = null)
    {
        if (mfaSecret is not null)
        {
            using var stepUp = await SendJsonAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/step-up", new { code = Totp(mfaSecret, DateTimeOffset.UtcNow) });
            EnsureStatus(stepUp, HttpStatusCode.NoContent, "Control Plane MFA step-up failed.");
        }
        var request = await CreateRequestAsync(client, method, path, body);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(HttpClient client, HttpMethod method, string path, object body) => await client.SendAsync(await CreateRequestAsync(client, method, path, body));

    private static async Task<HttpRequestMessage> CreateRequestAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        csrfResponse.EnsureSuccessStatusCode();
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        return request;
    }

    private static async Task<string> EnrollMfaAsync(HttpClient client)
    {
        using var response = await client.SendAsync(await CreateRequestAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/enroll", null));
        EnsureStatus(response, HttpStatusCode.OK, "Control Plane MFA enrollment failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var token = body.RootElement.GetProperty("enrollmentToken").GetString()!;
        var secret = body.RootElement.GetProperty("secretBase32").GetString()!;
        using var confirmation = await SendJsonAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/confirm", new { enrollmentToken = token, code = Totp(secret, DateTimeOffset.UtcNow) });
        EnsureStatus(confirmation, HttpStatusCode.NoContent, "Control Plane MFA enrollment confirmation failed.");
        return secret;
    }

    private static async Task LoginAsync(HttpClient client, string email, string password, string initialPassword)
    {
        var response = await SendLoginAsync(client, email, password);
        if (response.StatusCode == HttpStatusCode.Unauthorized && !string.Equals(password, initialPassword, StringComparison.Ordinal))
        {
            response.Dispose();
            response = await SendLoginAsync(client, email, initialPassword);
        }
        var status = response.StatusCode;
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        response.Dispose();
        EnsureStatusCode(status, HttpStatusCode.OK, "Development authentication failed.");
        var state = payload.RootElement.GetProperty("state").GetString();
        if (state == "Authenticated") return;
        if (state != "ChangePassword") throw new InvalidOperationException("A Development identity requires an unsupported authentication step.");
        var challenge = payload.RootElement.GetProperty("challengeToken").GetString()!;
        using var change = await SendJsonAsync(client, HttpMethod.Post, "/api/v1/auth/password/initial", new { challengeToken = challenge, newPassword = initialPassword });
        EnsureStatus(change, HttpStatusCode.OK, "Initial Development password change failed.");
    }

    private static async Task<HttpResponseMessage> SendLoginAsync(HttpClient client, string email, string password)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        csrfResponse.EnsureSuccessStatusCode();
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "RFC 6238 TOTP uses HMAC-SHA1 for compatibility with the existing MFA owner contract.")]
    private static string Totp(string secret, DateTimeOffset now)
    {
        var alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = new StringBuilder();
        foreach (var character in secret.TrimEnd('=')) bits.Append(Convert.ToString(alphabet.IndexOf(character), 2).PadLeft(5, '0'));
        var key = new byte[bits.Length / 8];
        for (var index = 0; index < key.Length; index++) key[index] = Convert.ToByte(bits.ToString(index * 8, 8), 2);
        var counter = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(now.ToUnixTimeSeconds() / 30));
        var digest = HMACSHA1.HashData(key, counter);
        var offset = digest[^1] & 0x0f;
        var binary = ((digest[offset] & 0x7f) << 24) | (digest[offset + 1] << 16) | (digest[offset + 2] << 8) | digest[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void EnsureStatus(HttpResponseMessage response, HttpStatusCode expected, string message) => EnsureStatusCode(response.StatusCode, expected, message);
    private static void EnsureStatusCode(HttpStatusCode actual, HttpStatusCode expected, string message) { if (actual != expected) throw new InvalidOperationException($"{message} Expected {(int)expected}; observed {(int)actual}."); }
    private static void AssertDateClose(DateTimeOffset expected, DateTimeOffset actual) => Assert.InRange(Math.Abs((expected - actual).TotalMilliseconds), 0, 1);

    private sealed record PlanRef(Guid Id, string NameEn, string NameAr, string Visibility, bool Active, decimal Price, int UserLimit, int DisplayOrder, long RowVersion, int PublishedVersion, string CurrencyCode = "EGP");
    private sealed record TenantRef(Guid Id, string AdministratorEmail, string TemporaryPassword);
}
