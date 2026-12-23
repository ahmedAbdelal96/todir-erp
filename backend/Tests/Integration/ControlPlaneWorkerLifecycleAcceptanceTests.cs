extern alias WorkerAssembly;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.ControlPlane;
using Core.Hosting;
using Core.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Quartz;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Catalog;
using Xunit;
using ExpiryJob = WorkerAssembly::Worker.ControlPlaneExpiryJob;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed partial class ControlPlaneWorkerLifecycleAcceptanceTests
{
    private static readonly Guid AtlasTenantId = Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b");
    private static readonly Guid AtlasEntityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly int[] ReminderDays = [0, 1];
    private static readonly string[] CustomerRoles = ["Customer"];
    private static readonly string[] RequiredSetupStatuses = ["RequiredComplete", "RequiredIncomplete"];
    private static readonly string[] RequiredSetupOwners = ["banking", "catalog", "directory", "finbase", "ledger"];

    [Fact]
    public async Task D02ExplicitLegacyPlatformModePreservesPreviouslyAuthorizedTradeModuleAccess()
    {
        using var factory = CreateFactory();
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var role = new NpgsqlCommand("select current_user", connection))
            Assert.Equal("erp_app", await role.ExecuteScalarAsync());
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(AtlasTenantId.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        await using (var mode = new NpgsqlCommand("select module_entitlement_mode,legacy_module_ids ? 'sales',legacy_module_ids ? 'banking',legacy_module_ids ? 'projects',legacy_module_ids ? 'module-added-after-cutover' from platform.tenant where id=$1", connection, transaction))
        {
            mode.Parameters.AddWithValue(AtlasTenantId);
            await using var reader = await mode.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("LegacyGrandfathered", reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.True(reader.GetBoolean(2));
            Assert.True(reader.GetBoolean(3));
            Assert.False(reader.GetBoolean(4));
        }
        await transaction.CommitAsync();

        await using (var setContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            setContext.Parameters.AddWithValue(AtlasTenantId.ToString("D"));
            await setContext.ExecuteNonQueryAsync();
        }
        await using (var selfAssignment = new NpgsqlCommand("update platform.tenant set module_entitlement_mode='CommercialManaged' where id=$1", connection))
        {
            selfAssignment.Parameters.AddWithValue(AtlasTenantId);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => selfAssignment.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        }

        var lifecycle = factory.Services.GetRequiredService<IModuleLifecycleEnforcer>();
        var legacyAccess = await lifecycle.EvaluateAccessAsync(new TenantId(AtlasTenantId), "sales", AtlasEntityId, isMutation: true);
        Assert.True(legacyAccess.Allowed, legacyAccess.DeniedReason);
        Assert.Equal("Active", legacyAccess.Status);

        var crossTenantEntity = await lifecycle.EvaluateAccessAsync(new TenantId(AtlasTenantId), "sales", Guid.CreateVersion7(), isMutation: true);
        Assert.False(crossTenantEntity.Allowed);
        Assert.Equal("scope.invalid", crossTenantEntity.DeniedReason);
    }

    [Fact]
    public async Task D02ProvisionedTenantActivatesOnlyGrantedModulesThroughPlatformLifecycle()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var initialPassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? configuration["Seed:DefaultPassword"]
            ?? throw new InvalidOperationException("Development authentication settings are unavailable.");
        using var seller = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(seller, "control-plane-worker-acceptance@atlas.com", initialPassword, $"Mission-D-{Guid.NewGuid():N}-Seller-Abc123!");
        var operatorMfa = await EnrollMfaAsync(seller);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var customer = await CreateCustomerAsync(seller, "d02-" + suffix);
        using (var missingDependencyPlan = await SendAsync(seller, HttpMethod.Post, "/api/v1/admin/plans", new
        {
            code = $"mission-d-{suffix}-invalid", name = $"Mission D invalid {suffix}", nameAr = $"باقة غير مكتملة {suffix}", visibility = "Private", active = true,
            price = 125m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1,
            grants = new object[] { new { type = "Module", key = "sales" } }, expectedVersion = 0L
        }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missingDependencyPlan.StatusCode);
            using var error = JsonDocument.Parse(await missingDependencyPlan.Content.ReadAsStreamAsync());
            Assert.Equal("control_plane.plan_dependency_missing", error.RootElement.GetProperty("code").GetString());
        }
        var plan = await CreateModulePlanAsync(seller, suffix, "projects", "invoicing", "sales", "banking");
        var tenant = await ProvisionAsync(seller, operatorMfa, "d02-" + suffix, verifyReplay: true);
        var subscription = await CreateSubscriptionAsync(seller, customer.Id, tenant.Id, plan, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30), "d02-subscription-" + suffix);
        Assert.Equal("Active", subscription.Status);

        using var tenantAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdmin, tenant.AdministratorEmail, tenant.TemporaryPassword, $"Mission-D-{suffix}-Tenant-Abc123!");
        var tenantMfa = await EnrollMfaAsync(tenantAdmin);
        var moduleRequest = new ModuleInstanceRequest("projects", "tenant", null);
        using var requested = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules", moduleRequest, tenantMfa, "d02-module-request-" + suffix);
        Ensure(requested, HttpStatusCode.Created, "A granted module could not be requested through the Platform owner contract.");
        var first = await requested.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>() ?? throw new InvalidOperationException("Module request response was empty.");
        Assert.Equal("Requested", first.ModuleStatus);
        using (var replay = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules", moduleRequest, tenantMfa, "d02-module-request-" + suffix))
        {
            Ensure(replay, HttpStatusCode.Created, "An exact module request replay was not idempotent.");
            var repeated = await replay.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>() ?? throw new InvalidOperationException("Module request replay response was empty.");
            Assert.Equal(first.OperationId, repeated.OperationId);
            Assert.Equal(first.ModuleInstanceId, repeated.ModuleInstanceId);
        }

        using (var ungranted = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules", new ModuleInstanceRequest("accounting", "tenant", null), tenantMfa, "d02-module-ungranted-" + suffix))
            Assert.Equal(HttpStatusCode.Forbidden, ungranted.StatusCode);
        using (var activated = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules/{first.ModuleInstanceId:D}/activate", new { }, tenantMfa, "d02-module-activate-" + suffix))
        {
            Ensure(activated, HttpStatusCode.OK, "Granted module activation did not use the existing durable lifecycle command.");
            var value = await activated.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>() ?? throw new InvalidOperationException("Activation response was empty.");
            Assert.Equal("AwaitingGoLive", value.ModuleStatus);
        }
        using (var goLive = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules/{first.ModuleInstanceId:D}/go-live", new { }, tenantMfa, "d02-module-golive-" + suffix))
        {
            Ensure(goLive, HttpStatusCode.OK, "Granted module could not complete the existing go-live contract.");
            var value = await goLive.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>() ?? throw new InvalidOperationException("Go-live response was empty.");
            Assert.Equal("Active", value.ModuleStatus);
        }

        using var project = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/projects/legal-entities/{tenant.LegalEntityId:D}", new
        {
            legalEntityId = tenant.LegalEntityId, name = $"Mission D {suffix}", projectType = "InternalProject", customerPartyId = (Guid?)null,
            projectManagerEmployeeId = (Guid?)null, startDate = DateOnly.FromDateTime(DateTime.UtcNow), billingModel = "NonBillable"
        });
        Ensure(project, HttpStatusCode.Created, "The activated, entitled project module did not authorize a real owner write.");
        using var projectJson = JsonDocument.Parse(await project.Content.ReadAsStreamAsync());
        var projectId = projectJson.RootElement.GetProperty("id").GetGuid();
        using (var readback = await tenantAdmin.GetAsync($"/api/v1/projects/{projectId:D}")) Ensure(readback, HttpStatusCode.OK, "The created project could not be read back through its owner API.");

        foreach (var moduleId in new[] { "invoicing", "sales", "banking" })
        {
            if (moduleId == "sales" || moduleId == "banking")
            {
                using var beforeActivation = await tenantAdmin.GetAsync(moduleId == "sales"
                    ? $"/api/v1/sales/legal-entities/{tenant.LegalEntityId:D}/quotations?page=1&pageSize=1"
                    : $"/api/v1/banking/treasury-accounts?legalEntityId={tenant.LegalEntityId:D}&page=1&pageSize=1");
                Assert.Equal(HttpStatusCode.Forbidden, beforeActivation.StatusCode);
            }
            if (moduleId == "banking")
            {
                using var paymentCompatibilityBeforeActivation = await tenantAdmin.GetAsync($"/api/v1/payments/legal-entities/{tenant.LegalEntityId:D}/accounts");
                Assert.Equal(HttpStatusCode.Forbidden, paymentCompatibilityBeforeActivation.StatusCode);
            }
            using var moduleRequestResponse = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules",
                new ModuleInstanceRequest(moduleId, "tenant", null), tenantMfa, $"d02-module-{moduleId}-{suffix}");
            Ensure(moduleRequestResponse, HttpStatusCode.Created, $"Granted {moduleId} module request was rejected.");
            var requestedModule = await moduleRequestResponse.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>()
                ?? throw new InvalidOperationException($"{moduleId} module request response was empty.");
            using var activation = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules/{requestedModule.ModuleInstanceId:D}/activate", new { }, tenantMfa, $"d02-module-activate-{moduleId}-{suffix}");
            Ensure(activation, HttpStatusCode.OK, $"Granted {moduleId} could not be activated.");
            var activatedModule = await activation.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>()
                ?? throw new InvalidOperationException($"Granted {moduleId} activation response was empty.");
            if (activatedModule.ModuleStatus == "AwaitingGoLive")
            {
                using var goLive = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules/{requestedModule.ModuleInstanceId:D}/go-live", new { }, tenantMfa, $"d02-module-golive-{moduleId}-{suffix}");
                Ensure(goLive, HttpStatusCode.OK, $"Granted {moduleId} could not complete go-live.");
            }
            else Assert.Equal("Active", activatedModule.ModuleStatus);
        }

        using (var salesReadback = await tenantAdmin.GetAsync($"/api/v1/sales/legal-entities/{tenant.LegalEntityId:D}/quotations?page=1&pageSize=1"))
            Ensure(salesReadback, HttpStatusCode.OK, "The granted Sales package module did not authorize its owner API.");
        using (var bankingReadback = await tenantAdmin.GetAsync($"/api/v1/banking/treasury-accounts?legalEntityId={tenant.LegalEntityId:D}&page=1&pageSize=1"))
            Ensure(bankingReadback, HttpStatusCode.OK, "The granted Banking package module did not authorize ordinary treasury account readback.");
        using (var paymentAccountReadback = await tenantAdmin.GetAsync($"/api/v1/payments/legal-entities/{tenant.LegalEntityId:D}/accounts"))
            Ensure(paymentAccountReadback, HttpStatusCode.OK, "The Payments compatibility account route did not honor the granted Banking owner lifecycle.");

        var catalogFacts = await factory.Services.GetRequiredService<ICatalogCapabilities>()
            .GetSetupReadinessAsync(new TenantId(tenant.Id), tenant.LegalEntityId);
        Assert.False(catalogFacts.Ready);
        using var readiness = await seller.GetAsync($"/api/v1/admin/tenants/{tenant.Id:D}/setup-readiness");
        Ensure(readiness, HttpStatusCode.OK, "Control Plane setup-readiness could not read actual Platform module state.");
        using var readinessJson = JsonDocument.Parse(await readiness.Content.ReadAsStreamAsync());
        var moduleInstances = readinessJson.RootElement.GetProperty("moduleInstances").EnumerateArray().ToArray();
        Assert.Contains(moduleInstances, item => item.GetProperty("moduleId").GetString() == "projects" && item.GetProperty("status").GetString() == "Active");
        Assert.Contains(moduleInstances, item => item.GetProperty("moduleId").GetString() == "platform-kernel" && item.GetProperty("status").GetString() == "Active");
        var numberingSetup = readinessJson.RootElement.GetProperty("setupReadiness").GetProperty("numbering");
        Assert.Equal("Required", numberingSetup.GetProperty("applicability").GetString());
        var configuredSequenceCount = numberingSetup.GetProperty("configuredSequenceCount").GetInt32();
        Assert.Equal(configuredSequenceCount > 0 ? "RequiredComplete" : "RequiredIncomplete", numberingSetup.GetProperty("status").GetString());
        Assert.Equal("RequiredComplete", readinessJson.RootElement.GetProperty("setupReadiness").GetProperty("identity").GetProperty("status").GetString());
        var ownerSetup = readinessJson.RootElement.GetProperty("setupReadiness").GetProperty("byLegalEntity")[0].GetProperty("owners").EnumerateArray().ToArray();
        var expectedOwners = new[] { "ledger", "finbase", "directory", "catalog", "inventory", "banking" };
        Assert.Equal(expectedOwners.Order(StringComparer.Ordinal), ownerSetup.Select(item => item.GetProperty("owner").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(RequiredSetupOwners, ownerSetup
            .Where(item => item.GetProperty("applicability").GetString() == "Required")
            .Select(item => item.GetProperty("owner").GetString()!).Order(StringComparer.Ordinal).ToArray());
        foreach (var owner in ownerSetup)
        {
            var status = owner.GetProperty("status").GetString();
            var configuredCount = owner.GetProperty("configuredRecordCount").GetInt32();
            var missing = owner.GetProperty("missing").EnumerateArray().ToArray();
            if (owner.GetProperty("applicability").GetString() == "Optional")
            {
                Assert.Equal("Optional", status);
                Assert.Equal(0, configuredCount);
                Assert.Empty(missing);
                continue;
            }
            Assert.True(RequiredSetupStatuses.Contains(status), $"{owner.GetProperty("owner").GetString()} returned setup readiness status {status}.");
            Assert.Equal(status == "RequiredComplete", missing.Length == 0);
            if (status == "RequiredComplete") Assert.True(configuredCount > 0, $"{owner.GetProperty("owner").GetString()} reported complete without persisted owner records.");
            else Assert.NotEmpty(missing);
        }
    }

    [Fact]
    public async Task D02GeneratedOpenApiDescribesTenantModuleLifecycleContract()
    {
        using var factory = CreateFactory();
        using var response = await factory.CreateClient().GetAsync("/openapi/v1.json");
        Ensure(response, HttpStatusCode.OK, "The Development OpenAPI document was unavailable.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var paths = document.RootElement.GetProperty("paths");
        var requestPath = paths.GetProperty("/api/v1/tenants/{tenantId}/modules").GetProperty("post");
        Assert.Contains("201", requestPath.GetProperty("responses").EnumerateObject().Select(item => item.Name));
        Assert.Contains("403", requestPath.GetProperty("responses").EnumerateObject().Select(item => item.Name));
        Assert.Contains("409", requestPath.GetProperty("responses").EnumerateObject().Select(item => item.Name));
        var requestSchema = requestPath.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        var schemaName = requestSchema.GetProperty("$ref").GetString()!.Split('/').Last();
        var properties = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schemaName).GetProperty("properties");
        Assert.True(properties.TryGetProperty("moduleId", out _));
        Assert.True(properties.TryGetProperty("scopeType", out _));
        Assert.True(properties.TryGetProperty("scopeId", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/tenants/{tenantId}/setup-readiness", out _));
    }

    [Fact]
    public async Task C01ThroughC08WorkerMessagingAndScheduledLifecycleUseRealDevelopmentRuntime()
    {
        var workerUrl = Environment.GetEnvironmentVariable("TODIR_WORKER_ACCEPTANCE_URL");
        Assert.False(string.IsNullOrWhiteSpace(workerUrl), "C-01 requires the authorized Development Worker process and TODIR_WORKER_ACCEPTANCE_URL.");
        using var readiness = await new HttpClient().GetAsync($"{workerUrl.TrimEnd('/')}/health/ready");
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);

        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        var initialPassword = configuration["Seed:DefaultPassword"] ?? throw new InvalidOperationException("Development authentication settings are unavailable.");
        using var seller = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(seller, "control-plane-worker-acceptance@atlas.com", initialPassword, initialPassword);
        var mfaSecret = await EnrollMfaAsync(seller);
        using var session = await seller.GetAsync("/api/v1/admin/session");
        Ensure(session, HttpStatusCode.OK, "The authorized seller operator did not authenticate.");
        using var sessionJson = JsonDocument.Parse(await session.Content.ReadAsStreamAsync());
        var operatorId = sessionJson.RootElement.GetProperty("operatorId").GetGuid();

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var customer = await CreateCustomerAsync(seller, suffix);
        var plan = await CreatePlanAsync(seller, suffix);
        var policy = await ReadReminderPolicyAsync(seller);
        Guid[] reminderRecipients = [operatorId];
        using (var savePolicy = await SendAsync(seller, HttpMethod.Put, "/api/v1/admin/collections/reminder-policy", new
        {
            expectedVersion = policy.Version, reminderDaysBeforeDue = ReminderDays, recipientOperatorIds = reminderRecipients, reason = "Mission C controlled lifecycle acceptance"
        }, mfaSecret)) Ensure(savePolicy, HttpStatusCode.OK, "The configured lifecycle reminder policy could not be saved.");

        var expiredTenant = await ProvisionAsync(seller, mfaSecret, suffix + "expired");
        var expiredTrial = await CreateTrialAsync(seller, customer.Id, expiredTenant.Id, plan, DateTimeOffset.UtcNow.AddDays(-3), DateTimeOffset.UtcNow.AddDays(-1), $"c03-trial-{suffix}");
        var expiredAgreement = await CreateSubscriptionAsync(seller, customer.Id, expiredTenant.Id, plan, DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow.AddMinutes(-2), $"c03-sub-{suffix}");

        var renewalTenant = await ProvisionAsync(seller, mfaSecret, suffix + "renewal");
        var renewalCustomer = await CreateCustomerAsync(seller, suffix + "renewal");
        var renewalStart = DateTimeOffset.UtcNow.AddMinutes(-2);
        var renewalAgreement = await CreateSubscriptionAsync(seller, renewalCustomer.Id, renewalTenant.Id, plan, renewalStart.AddDays(-30), renewalStart, $"c04-sub-{suffix}");
        var renewalRequest = new { expectedVersion = renewalAgreement.Version, startsAt = renewalStart, validUntil = DateTimeOffset.UtcNow.AddDays(30), agreedAmount = 51m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = $"c04-renewal-{suffix}", reason = "Recover the prepaid term after a missed scheduled scan" };
        using (var schedule = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/subscriptions/{renewalAgreement.Id}/renewals", renewalRequest, mfaSecret)) Ensure(schedule, HttpStatusCode.OK, "The supported early renewal contract could not be scheduled.");
        using var renewalAdministrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(renewalAdministrator, renewalTenant.AdministratorEmail, renewalTenant.TemporaryPassword, $"Mission-C-{suffix}-Renewal-Abc123!");
        using (var contractedAccess = await renewalAdministrator.GetAsync("/api/v1/session/context")) Ensure(contractedAccess, HttpStatusCode.OK, "C-05 due prepaid renewal did not preserve authorized access across a missed Worker boundary.");

        var upcomingTenant = await ProvisionAsync(seller, mfaSecret, suffix + "upcoming");
        var upcomingTrial = await CreateTrialAsync(seller, customer.Id, upcomingTenant.Id, plan, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddHours(20), $"c06-trial-{suffix}");
        var upcomingCustomer = await CreateCustomerAsync(seller, suffix + "upcoming");
        var upcomingAgreement = await CreateSubscriptionAsync(seller, upcomingCustomer.Id, upcomingTenant.Id, plan, DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddHours(36), $"c06-sub-{suffix}");
        var dueInstallmentAt = DateTimeOffset.UtcNow.AddDays(-1);
        var upcomingInstallmentAt = DateTimeOffset.UtcNow.AddHours(24);
        using (var installments = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/subscriptions/{upcomingAgreement.Id}/installments", new
        {
            installments = new[] { new { dueAt = dueInstallmentAt, amount = 25m }, new { dueAt = upcomingInstallmentAt, amount = 30m } }
        })) Ensure(installments, HttpStatusCode.OK, "C-06 collection installments could not be configured for the test-owned subscription.");
        var installmentIds = await ReadInstallmentIdsAsync(dataSource, upcomingAgreement.Id);
        using (var activity = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/customers/{customer.Id}/activities", new { expectedVersion = customer.Version, activityType = "FollowUpScheduled", note = "Mission C due follow-up", followUpAt = DateTimeOffset.UtcNow.AddHours(-1) }, mfaSecret)) Ensure(activity, HttpStatusCode.OK, "The authorized customer follow-up could not be recorded.");

        await using var schedulerHost = CreateSchedulerHost(configuration, dataSource);
        var scheduler = await schedulerHost.GetRequiredService<ISchedulerFactory>().GetScheduler();
        var firstRun = await TriggerExpiryJobAsync(scheduler, dataSource);
        Assert.Equal("Expired", await ReadStatusAsync(dataSource, "platform.control_plane_trial", expiredTrial.Id));
        Assert.Equal("Expired", await ReadStatusAsync(dataSource, "platform.control_plane_subscription", expiredAgreement.Id));
        Assert.Equal(("Active", "Applied"), await ReadRenewalAsync(dataSource, renewalAgreement.Id, $"c04-renewal-{suffix}"));
        Assert.True(await HasAlertAsync(dataSource, operatorId, "TrialExpired", expiredTrial.Id), "C-03 expected the persisted trial-expired operator alert.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "SubscriptionExpired", expiredAgreement.Id), "C-03 expected the persisted subscription-expired operator alert.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "TrialExpiring:1", upcomingTrial.Id), "C-06 expected the configured upcoming-trial alert.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "SubscriptionExpiring:1", upcomingAgreement.Id), "C-06 expected the configured upcoming-subscription alert.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "CollectionReminder:0", installmentIds[0]), "C-06 expected an overdue collection reminder.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "CollectionReminder:1", installmentIds[1]), "C-06 expected an upcoming installment reminder.");
        Assert.True(await HasAlertAsync(dataSource, operatorId, "FollowUpReminder:0", await ReadActivityIdAsync(dataSource, customer.Id)), "C-06 expected the due-follow-up operator alert.");
        using (var alertResponse = await seller.GetAsync("/api/v1/admin/alerts?page=1&pageSize=100"))
        {
            Ensure(alertResponse, HttpStatusCode.OK, "C-06 seller notification read model failed.");
            using var alertPage = JsonDocument.Parse(await alertResponse.Content.ReadAsStreamAsync());
            var alerts = alertPage.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Contains(alerts, alert => alert.GetProperty("type").GetString() == "TrialExpiring:1" && alert.GetProperty("messageKey").GetString() == "control_plane.alert.trial_expiring");
            Assert.Contains(alerts, alert => alert.GetProperty("type").GetString() == "FollowUpReminder:0" && alert.GetProperty("messageKey").GetString() == "control_plane.alert.customer_follow_up_due");
        }
        var renewalHistory = await ReadRenewalHistoryAsync(dataSource, renewalAgreement.Id, $"c04-renewal-{suffix}");
        Assert.True(renewalHistory.PreviousValidUntil <= renewalHistory.StartsAt, "C-04 did not preserve the previous contracted term before applying the renewed term.");
        Assert.True(await ReadEntitlementValidityAsync(dataSource, renewalTenant.Id) >= renewalHistory.ValidUntil, "C-04 did not issue the current entitlement for the applied paid renewal.");
        using (var recoveredAccess = await renewalAdministrator.GetAsync("/api/v1/session/context")) Ensure(recoveredAccess, HttpStatusCode.OK, "C-05 Worker catch-up incorrectly removed valid prepaid tenant access.");

        var duplicateRuns = await Task.WhenAll(TriggerExpiryJobAsync(scheduler, dataSource), TriggerExpiryJobAsync(scheduler, dataSource));
        Assert.All(duplicateRuns, run => Assert.Equal("Succeeded", run.Status));
        Assert.Equal(("Active", "Applied"), await ReadRenewalAsync(dataSource, renewalAgreement.Id, $"c04-renewal-{suffix}"));
        Assert.Equal(1, await CountAlertsAsync(dataSource, operatorId, "TrialExpiring:1", upcomingTrial.Id));
        Assert.Equal(1, await CountAlertsAsync(dataSource, operatorId, "SubscriptionExpired", expiredAgreement.Id));
        await WaitForJobIdleAsync(dataSource);
        Assert.True(firstRun.LastCompletedAt.HasValue, "C-08 did not persist a scheduler completion timestamp.");
        using (var jobRead = await seller.GetAsync("/api/v1/admin/operations/jobs/control-plane-expiry"))
        {
            Ensure(jobRead, HttpStatusCode.OK, "C-08 authorized operational read model failed.");
            using var job = JsonDocument.Parse(await jobRead.Content.ReadAsStreamAsync());
            Assert.Equal("Succeeded", job.RootElement.GetProperty("status").GetString());
            Assert.True(job.RootElement.GetProperty("lastCompletedAt").ValueKind == JsonValueKind.String);
            Assert.True(job.RootElement.GetProperty("lastSucceededAt").ValueKind == JsonValueKind.String);
            Assert.Equal(0, job.RootElement.GetProperty("consecutiveFailures").GetInt32());
        }

        var runtime = await ReadBrokerAcceptanceAsync(configuration);
        Assert.Equal("quorum", runtime.CurrentQueueType);
        Assert.Equal(1, runtime.CurrentQueueConsumers);
        Assert.False(runtime.LegacyPublisherBinding, "C-02 legacy queue still receives new publisher traffic.");
        Assert.True(runtime.LegacyQueueCount >= 253, "C-02 legacy messages were lost during non-destructive quarantine.");
        Assert.Equal(15, runtime.CurrentQueueReady + runtime.CurrentQueueUnacked + runtime.ErrorQueueReady + runtime.ErrorQueueUnacked);
        Assert.Equal("compliance.invoice-submission", InvoiceConsumerEndpoint());

        var eventTenant = await ProvisionAsync(seller, mfaSecret, suffix + "event");
        using var tenantAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdmin, eventTenant.AdministratorEmail, eventTenant.TemporaryPassword, $"Mission-C-{suffix}-Abc123!");
        using (var sellerAlerts = await tenantAdmin.GetAsync("/api/v1/admin/alerts")) Assert.True(sellerAlerts.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "C-06 seller alerts leaked into a tenant workspace.");
        using var party = await SendAsync(tenantAdmin, HttpMethod.Post, "/api/v1/directory/parties", new { partyType = "Organization", displayName = $"Mission C event {suffix}", legalName = $"Mission C event {suffix}", countryCode = "EG", primaryLanguage = "ar", roles = CustomerRoles });
        Assert.True(party.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, $"C-01 authenticated owner API did not create the test event source: HTTP {(int)party.StatusCode}.");
        using var partyBody = JsonDocument.Parse(await party.Content.ReadAsStreamAsync());
        var partyId = partyBody.RootElement.GetProperty("id").GetGuid();
        var eventId = await WaitForOutboxInboxAsync(dataSource, eventTenant.Id, partyId);
        Assert.NotEqual(Guid.Empty, eventId);
        Assert.True(await IsPublishedAndProcessedAsync(dataSource, eventTenant.Id, eventId), "C-01 expected the real Directory Outbox event to be published and processed by the Worker Inbox.");
        Assert.Equal(runtime.LegacyQueueCount, (await ReadBrokerAcceptanceAsync(configuration)).LegacyQueueCount);

    }

    private static WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
        builder.UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Core.Entitlements.DevelopmentEntitlementSigning.SigningKey);
    });

    private static ServiceProvider CreateSchedulerHost(IConfiguration configuration, NpgsqlDataSource dataSource)
    {
        var services = new ServiceCollection();
        services.AddLogging(); services.AddSingleton(dataSource); services.AddSingleton(configuration);
        services.AddQuartz(options =>
        {
            options.SchedulerName = "TODIR persistent scheduler";
            options.SchedulerId = $"MissionCAcceptance-{Guid.NewGuid():N}";
            options.SetProperty("quartz.serializer.type", "newtonsoft");
            options.UsePersistentStore(store =>
            {
                store.UseProperties = true;
                store.UsePostgres(postgres => { postgres.ConnectionString = configuration.GetRuntimeConnectionString()!; postgres.TablePrefix = "platform.qrtz_"; });
                store.UseClustering();
            });
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
        return services.BuildServiceProvider();
    }

    private static async Task<(string Status, DateTimeOffset LastStartedAt, DateTimeOffset? LastCompletedAt)> TriggerExpiryJobAsync(IScheduler scheduler, NpgsqlDataSource dataSource)
    {
        Assert.True(await scheduler.CheckExists(ExpiryJob.Key), "The Worker has not registered the durable Control Plane expiry job.");
        var baseline = await ReadJobStatusAsync(dataSource);
        await scheduler.TriggerJob(ExpiryJob.Key);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var status = await ReadJobStatusAsync(dataSource);
            if (status.Status == "Succeeded" && status.LastStartedAt > baseline.LastStartedAt && status.LastCompletedAt is { } completed && completed >= status.LastStartedAt) return status;
            await Task.Delay(250);
        }
        throw new TimeoutException("The registered Control Plane lifecycle job did not persist successful completion within 30 seconds.");
    }

    private static async Task<CustomerRef> CreateCustomerAsync(HttpClient client, string suffix)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/customers", new { contactName = $"Mission C {suffix}", companyName = $"Mission C {suffix}", email = $"c-{suffix}@example.test", acquisitionSource = "Development", note = "Worker lifecycle acceptance" });
        Ensure(response, HttpStatusCode.Created, "Seller customer could not be created.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return new(body.RootElement.GetProperty("id").GetGuid(), body.RootElement.GetProperty("version").GetInt32());
    }

    private static async Task<PlanRef> CreatePlanAsync(HttpClient client, string suffix)
    {
        var name = $"Mission C {suffix}";
        using var draft = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/plans", new { code = $"mission-c-{suffix}", name, nameAr = $"باقة المهمة ج {suffix}", visibility = "Private", active = true, price = 55m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1, grants = new[] { new { type = "Limit", key = "users", limit = 5 } }, expectedVersion = 0L });
        Ensure(draft, HttpStatusCode.OK, "A test-owned private package could not be saved.");
        using var draftJson = JsonDocument.Parse(await draft.Content.ReadAsStreamAsync());
        var id = draftJson.RootElement.GetProperty("id").GetGuid(); var version = draftJson.RootElement.GetProperty("version").GetInt64();
        using var publish = await SendAsync(client, HttpMethod.Post, $"/api/v1/admin/plans/{id}/publish", new { expectedVersion = version });
        Ensure(publish, HttpStatusCode.OK, "A test-owned package could not be published.");
        using var published = JsonDocument.Parse(await publish.Content.ReadAsStreamAsync());
        return new(id, published.RootElement.GetProperty("version").GetInt32());
    }

    private static async Task<PlanRef> CreateModulePlanAsync(HttpClient client, string suffix, params string[] moduleIds)
    {
        using var draft = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/plans", new
        {
            code = $"mission-d-{suffix}", name = $"Mission D {suffix}", nameAr = $"باقة المهمة د {suffix}", visibility = "Private", active = true,
            price = 125m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1,
            grants = moduleIds.Select(moduleId => (object)new { type = "Module", key = moduleId }).Append(new { type = "Limit", key = "users", limit = 5 }).ToArray(), expectedVersion = 0L
        });
        Ensure(draft, HttpStatusCode.OK, "A test-owned module package could not be saved.");
        using var draftJson = JsonDocument.Parse(await draft.Content.ReadAsStreamAsync());
        var id = draftJson.RootElement.GetProperty("id").GetGuid(); var version = draftJson.RootElement.GetProperty("version").GetInt64();
        using var publish = await SendAsync(client, HttpMethod.Post, $"/api/v1/admin/plans/{id}/publish", new { expectedVersion = version });
        Ensure(publish, HttpStatusCode.OK, "A test-owned module package could not be published.");
        using var published = JsonDocument.Parse(await publish.Content.ReadAsStreamAsync());
        return new(id, published.RootElement.GetProperty("version").GetInt32());
    }

    private static async Task<TenantRef> ProvisionAsync(HttpClient client, string mfaSecret, string suffix, bool verifyReplay = false)
    {
        var id = Guid.NewGuid().ToString("N")[..10]; var domain = $"c{id}.test"; var key = $"mission-c-provision-{suffix}-{id}";
        var request = new { tenantSlug = $"mission-c-{id}", tenantName = $"Mission C {id}", loginDomain = domain, legalName = $"Mission C {id} Ltd", countryCode = "EG", currencyCode = "EGP", timeZone = "Africa/Cairo", locale = "ar-EG", branchCode = "HQ", branchName = "المقر الرئيسي", administratorName = "Mission C Administrator", administratorEmailPrefix = "administrator" };
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/provisioning", request, mfaSecret, key);
        Ensure(response, HttpStatusCode.OK, "Authorized operator provisioning failed for a test-owned lifecycle fixture.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var result = new TenantRef(body.RootElement.GetProperty("tenantId").GetGuid(), body.RootElement.GetProperty("legalEntityId").GetGuid(), $"administrator@{domain}", body.RootElement.GetProperty("temporaryPassword").GetString()!);
        if (verifyReplay)
        {
            using var replay = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/provisioning", request, mfaSecret, key);
            Ensure(replay, HttpStatusCode.OK, "An exact provisioning replay did not return the existing operation.");
            using var replayBody = JsonDocument.Parse(await replay.Content.ReadAsStreamAsync());
            Assert.Equal(result.Id, replayBody.RootElement.GetProperty("tenantId").GetGuid());
            Assert.False(replayBody.RootElement.TryGetProperty("temporaryPassword", out var replayPassword) && replayPassword.ValueKind == JsonValueKind.String, "A provisioning replay disclosed temporary credentials.");
            using var conflict = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/provisioning", new { tenantSlug = request.tenantSlug, tenantName = request.tenantName + " conflict", request.loginDomain, request.legalName, request.countryCode, request.currencyCode, request.timeZone, request.locale, request.branchCode, request.branchName, request.administratorName, request.administratorEmailPrefix }, mfaSecret, key);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }
        return result;
    }

    private static async Task<ControlPlaneTrial> CreateTrialAsync(HttpClient client, Guid customerId, Guid tenantId, PlanRef plan, DateTimeOffset starts, DateTimeOffset ends, string key)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/trials", new { customerId, tenantId, planId = plan.Id, planVersion = plan.Version, startsAt = starts, expiresAt = ends, overrideGrants = (object[]?)null, idempotencyKey = key });
        Ensure(response, HttpStatusCode.OK, "The authorized operator could not create the test-owned trial.");
        return await response.Content.ReadFromJsonAsync<ControlPlaneTrial>() ?? throw new InvalidOperationException("Trial response was empty.");
    }

    private static async Task<ControlPlaneSubscription> CreateSubscriptionAsync(HttpClient client, Guid customerId, Guid tenantId, PlanRef plan, DateTimeOffset starts, DateTimeOffset ends, string key)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/admin/subscriptions", new { customerId, tenantId, planId = plan.Id, planVersion = plan.Version, startsAt = starts, validUntil = ends, agreedAmount = 55m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = key });
        Ensure(response, HttpStatusCode.OK, "The authorized operator could not create the test-owned subscription.");
        return await response.Content.ReadFromJsonAsync<ControlPlaneSubscription>() ?? throw new InvalidOperationException("Subscription response was empty.");
    }

    private static async Task<ControlPlaneReminderPolicy> ReadReminderPolicyAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/admin/collections/reminder-policy"); Ensure(response, HttpStatusCode.OK, "Current reminder policy could not be read.");
        return await response.Content.ReadFromJsonAsync<ControlPlaneReminderPolicy>() ?? new([0], [], 0, Guid.Empty, DateTimeOffset.MinValue);
    }

    private static async Task<(string Status, DateTimeOffset LastStartedAt, DateTimeOffset? LastCompletedAt)> ReadJobStatusAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("select status,last_started_at,last_completed_at from platform.control_plane_job_status where job_key='control-plane-expiry'", connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return ("Missing", DateTimeOffset.MinValue, null);
        return (reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2));
    }

    private static async Task WaitForJobIdleAsync(NpgsqlDataSource dataSource)
    {
        DateTimeOffset? lastCompletion = null; var stableReads = 0; var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var status = await ReadJobStatusAsync(dataSource);
            if (status.Status == "Succeeded" && status.LastCompletedAt is { } completed)
            {
                if (lastCompletion == completed) stableReads++; else { lastCompletion = completed; stableReads = 0; }
                if (stableReads >= 8) return;
            }
            else { lastCompletion = null; stableReads = 0; }
            await Task.Delay(250);
        }
        throw new TimeoutException("The overlapping Control Plane lifecycle executions did not settle to a durable successful state.");
    }

    private static async Task<string> ReadStatusAsync(NpgsqlDataSource ds, string table, Guid id)
    {
        if (table is not ("platform.control_plane_trial" or "platform.control_plane_subscription")) throw new ArgumentOutOfRangeException(nameof(table));
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand($"select status from {table} where id=$1", connection); command.Parameters.AddWithValue(id);
        return (string)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Lifecycle record was not persisted."));
    }

    private static async Task<(string SubscriptionStatus, string RenewalStatus)> ReadRenewalAsync(NpgsqlDataSource ds, Guid subscriptionId, string key)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand("select s.status,r.status from platform.control_plane_subscription s join platform.control_plane_subscription_renewal r on r.subscription_id=s.id where s.id=$1 and r.idempotency_key=$2", connection); command.Parameters.AddWithValue(subscriptionId); command.Parameters.AddWithValue(key);
        await using var reader = await command.ExecuteReaderAsync(); if (!await reader.ReadAsync()) throw new InvalidOperationException("Scheduled renewal was not persisted."); return (reader.GetString(0), reader.GetString(1));
    }

    private static async Task<(DateTimeOffset PreviousValidUntil, DateTimeOffset StartsAt, DateTimeOffset ValidUntil)> ReadRenewalHistoryAsync(NpgsqlDataSource ds, Guid subscriptionId, string key)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand("select previous_valid_until,starts_at,valid_until from platform.control_plane_subscription_renewal where subscription_id=$1 and idempotency_key=$2", connection); command.Parameters.AddWithValue(subscriptionId); command.Parameters.AddWithValue(key);
        await using var reader = await command.ExecuteReaderAsync(); if (!await reader.ReadAsync()) throw new InvalidOperationException("Immutable renewal history was not persisted."); return (reader.GetFieldValue<DateTimeOffset>(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetFieldValue<DateTimeOffset>(2));
    }

    private static async Task<DateTimeOffset> ReadEntitlementValidityAsync(NpgsqlDataSource ds, Guid tenantId)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { context.Parameters.AddWithValue(tenantId.ToString("D")); await context.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("select max(valid_until) from platform.entitlement_snapshot where tenant_id=$1", connection, transaction); command.Parameters.AddWithValue(tenantId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.IsDBNull(0)) throw new InvalidOperationException("The renewed tenant has no signed entitlement snapshot in its authorized RLS scope.");
        var validUntil = reader.GetFieldValue<DateTimeOffset>(0);
        await reader.DisposeAsync();
        await transaction.CommitAsync(); return validUntil;
    }

    private static async Task<Guid> ReadActivityIdAsync(NpgsqlDataSource ds, Guid customerId)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand("select id from platform.control_plane_customer_activity where customer_id=$1 and activity_type='FollowUpScheduled' order by created_at desc limit 1", connection); command.Parameters.AddWithValue(customerId);
        return (Guid)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("The follow-up activity was not persisted."));
    }

    private static async Task<Guid[]> ReadInstallmentIdsAsync(NpgsqlDataSource ds, Guid subscriptionId)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand("select id from platform.control_plane_collection_installment where subscription_id=$1 order by due_at,id", connection); command.Parameters.AddWithValue(subscriptionId);
        await using var reader = await command.ExecuteReaderAsync(); var ids = new List<Guid>(); while (await reader.ReadAsync()) ids.Add(reader.GetGuid(0));
        if (ids.Count != 2) throw new InvalidOperationException("Test-owned collection installments were not persisted."); return ids.ToArray();
    }

    private static async Task<bool> HasAlertAsync(NpgsqlDataSource ds, Guid operatorId, string type, Guid subject) => await CountAlertsAsync(ds, operatorId, type, subject) > 0;
    private static async Task<int> CountAlertsAsync(NpgsqlDataSource ds, Guid operatorId, string type, Guid subject)
    {
        await using var connection = await ds.OpenConnectionAsync(); await using var command = new NpgsqlCommand("select count(*) from platform.control_plane_operator_alert where operator_identity_id=$1 and alert_type=$2 and subject_id=$3", connection); command.Parameters.AddWithValue(operatorId); command.Parameters.AddWithValue(type); command.Parameters.AddWithValue(subject); return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<BrokerState> ReadBrokerAcceptanceAsync(IConfiguration config)
    {
        using var http = new HttpClient(); var user = config["TODIR_RABBITMQ_USER"] ?? config["TODIR_RABBITMQ_USERNAME"] ?? "todir"; var password = config["TODIR_RABBITMQ_PASSWORD"] ?? throw new InvalidOperationException("Authorized local RabbitMQ management credentials are unavailable.");
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        var baseUrl = $"http://127.0.0.1:{config["TODIR_RABBITMQ_MANAGEMENT_PORT"] ?? "15672"}/api";
        using var currentResponse = await http.GetAsync($"{baseUrl}/queues/%2Ferp-dev/compliance.invoice-submission.v2"); Ensure(currentResponse, HttpStatusCode.OK, "Current quorum queue could not be inspected."); using var current = JsonDocument.Parse(await currentResponse.Content.ReadAsStreamAsync());
        using var legacyResponse = await http.GetAsync($"{baseUrl}/queues/%2Ferp-dev/compliance.invoice-submission"); Ensure(legacyResponse, HttpStatusCode.OK, "Legacy queue could not be inspected."); using var legacy = JsonDocument.Parse(await legacyResponse.Content.ReadAsStreamAsync());
        using var errorResponse = await http.GetAsync($"{baseUrl}/queues/%2Ferp-dev/compliance.invoice-submission.v2_error");
        JsonDocument? error = errorResponse.StatusCode == HttpStatusCode.OK ? JsonDocument.Parse(await errorResponse.Content.ReadAsStreamAsync()) : null;
        using var bindingsResponse = await http.GetAsync($"{baseUrl}/bindings/%2Ferp-dev"); Ensure(bindingsResponse, HttpStatusCode.OK, "RabbitMQ binding list could not be inspected."); using var bindings = JsonDocument.Parse(await bindingsResponse.Content.ReadAsStreamAsync());
        var legacyBinding = bindings.RootElement.EnumerateArray().Any(item => item.GetProperty("source").GetString() == "Core.Messaging:OutboxPublishedMessage" && item.GetProperty("destination").GetString() == "compliance.invoice-submission" && item.GetProperty("destination_type").GetString() == "exchange");
        var result = new BrokerState(current.RootElement.GetProperty("type").GetString()!, current.RootElement.GetProperty("consumers").GetInt32(), legacy.RootElement.GetProperty("messages").GetInt32(), legacyBinding,
            current.RootElement.GetProperty("messages_ready").GetInt32(), current.RootElement.GetProperty("messages_unacknowledged").GetInt32(),
            error?.RootElement.GetProperty("messages_ready").GetInt32() ?? 0, error?.RootElement.GetProperty("messages_unacknowledged").GetInt32() ?? 0);
        error?.Dispose();
        return result;
    }

    private static async Task<Guid> WaitForOutboxInboxAsync(NpgsqlDataSource ds, Guid tenantId, Guid partyId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var connection = await ds.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
            await SetTenantContextAsync(connection, transaction, tenantId);
            await using var command = new NpgsqlCommand("select id from platform.outbox_message where message_type='DirectoryPartyCreatedV1' and payload->>'partyId'=$1 order by occurred_at desc limit 1", connection, transaction); command.Parameters.AddWithValue(partyId.ToString("D"));
            if (await command.ExecuteScalarAsync() is Guid id) return id;
            await Task.Delay(250);
        }
        throw new TimeoutException("Directory owner did not persist the acceptance Outbox message.");
    }

    private static async Task<bool> IsPublishedAndProcessedAsync(NpgsqlDataSource ds, Guid tenantId, Guid id)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var connection = await ds.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
            await SetTenantContextAsync(connection, transaction, tenantId);
            await using var command = new NpgsqlCommand("select o.status='Published' and exists(select 1 from platform.inbox_message i where i.consumer_endpoint='platform-outbox-probe' and i.message_id=o.id and i.processed_at is not null) from platform.outbox_message o where o.id=$1", connection, transaction); command.Parameters.AddWithValue(id);
            if ((bool)(await command.ExecuteScalarAsync() ?? false)) return true;
            await Task.Delay(250);
        }
        return false;
    }

    private static async Task SetTenantContextAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId)
    {
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        context.Parameters.AddWithValue(tenantId.ToString("D")); await context.ExecuteNonQueryAsync();
    }

    private static string InvoiceConsumerEndpoint() => "compliance.invoice-submission";

    private static async Task LoginAsync(HttpClient client, string email, string password, string initialPassword)
    {
        var response = await SendLoginAsync(client, email, password);
        if (response.StatusCode == HttpStatusCode.Unauthorized && !string.Equals(password, initialPassword, StringComparison.Ordinal))
        {
            response.Dispose(); response = await SendLoginAsync(client, email, initialPassword);
        }
        var status = response.StatusCode; using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync()); response.Dispose();
        EnsureCode(status, HttpStatusCode.OK, "Development authentication failed.");
        if (body.RootElement.GetProperty("state").GetString() == "Authenticated") return;
        if (body.RootElement.GetProperty("state").GetString() != "ChangePassword") throw new InvalidOperationException("Development authentication returned an unsupported state.");
        var challenge = body.RootElement.GetProperty("challengeToken").GetString()!;
        using var change = await SendRawAsync(client, HttpMethod.Post, "/api/v1/auth/password/initial", new { challengeToken = challenge, newPassword = initialPassword }); Ensure(change, HttpStatusCode.OK, "Initial Development password setup failed.");
    }

    private static async Task<HttpResponseMessage> SendLoginAsync(HttpClient client, string email, string password)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf"); csrfResponse.EnsureSuccessStatusCode(); using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) }; request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString()); return await client.SendAsync(request);
    }

    private static async Task<string> EnrollMfaAsync(HttpClient client)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/enroll", null); Ensure(response, HttpStatusCode.OK, "Operator MFA enrollment failed."); using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var token = body.RootElement.GetProperty("enrollmentToken").GetString()!; var secret = body.RootElement.GetProperty("secretBase32").GetString()!;
        using var confirm = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/confirm", new { enrollmentToken = token, code = Totp(secret, DateTimeOffset.UtcNow) }); Ensure(confirm, HttpStatusCode.NoContent, "Operator MFA confirmation failed."); return secret;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, string? mfaSecret = null, string? idempotencyKey = null)
    {
        if (mfaSecret is not null) using (var step = await SendRawAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/step-up", new { code = Totp(mfaSecret, DateTimeOffset.UtcNow) })) Ensure(step, HttpStatusCode.NoContent, "Operator fresh MFA step-up failed.");
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf"); csrfResponse.EnsureSuccessStatusCode(); using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        var request = new HttpRequestMessage(method, path); if (body is not null) request.Content = JsonContent.Create(body); request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString()); if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey); return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendRawAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf"); csrfResponse.EnsureSuccessStatusCode(); using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync()); var request = new HttpRequestMessage(method, path); if (body is not null) request.Content = JsonContent.Create(body); request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString()); return await client.SendAsync(request);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "RFC 6238 TOTP uses HMAC-SHA1 for compatibility with the existing MFA owner contract.")]
    private static string Totp(string secret, DateTimeOffset now)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"; var bits = new StringBuilder(); foreach (var character in secret.TrimEnd('=')) bits.Append(Convert.ToString(alphabet.IndexOf(character), 2).PadLeft(5, '0'));
        var key = new byte[bits.Length / 8]; for (var index = 0; index < key.Length; index++) key[index] = Convert.ToByte(bits.ToString(index * 8, 8), 2);
        var counter = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(now.ToUnixTimeSeconds() / 30)); var digest = HMACSHA1.HashData(key, counter); var offset = digest[^1] & 0x0f; var binary = ((digest[offset] & 0x7f) << 24) | (digest[offset + 1] << 16) | (digest[offset + 2] << 8) | digest[offset + 3]; return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Ensure(HttpResponseMessage response, HttpStatusCode expected, string message) => EnsureCode(response.StatusCode, expected, $"{message} {response.Content.ReadAsStringAsync().GetAwaiter().GetResult()}");
    private static void EnsureCode(HttpStatusCode actual, HttpStatusCode expected, string message) { if (actual != expected) throw new InvalidOperationException($"{message} Expected {(int)expected}; observed {(int)actual}."); }
    private sealed record CustomerRef(Guid Id, int Version);
    private sealed record PlanRef(Guid Id, int Version);
    private sealed record TenantRef(Guid Id, Guid LegalEntityId, string AdministratorEmail, string TemporaryPassword);
    private sealed record BrokerState(string CurrentQueueType, int CurrentQueueConsumers, int LegacyQueueCount, bool LegacyPublisherBinding, int CurrentQueueReady, int CurrentQueueUnacked, int ErrorQueueReady, int ErrorQueueUnacked);
}
