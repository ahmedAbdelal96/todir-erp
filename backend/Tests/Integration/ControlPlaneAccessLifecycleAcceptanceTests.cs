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
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ControlPlaneAccessLifecycleAcceptanceTests
{
    private static readonly string[] DashboardPermission = ["control_plane.dashboard.read"];
    private static readonly string[] NewOperatorPermissions = ["control_plane.dashboard.read", "control_plane.customer.read"];

    [Fact]
    public async Task A01TenantAdministratorIsDeniedFromAdminApi()
    {
        using var factory = CreateFactory();
        var password = GetSeedPassword(factory.Services.GetRequiredService<IConfiguration>());

        using var tenantClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantClient, "admin@atlas.com", password, password);
        using var tenantSession = await tenantClient.GetAsync("/api/v1/admin/session");
        Assert.Equal(HttpStatusCode.Forbidden, tenantSession.StatusCode);
    }

    [Fact]
    public async Task A01ActiveControlPlaneOperatorCanReadAdminSession()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var password = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD") ?? GetSeedPassword(configuration);
        using var operatorClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(operatorClient, "control-plane-operator@atlas.com", password, password);
        using var operatorSession = await operatorClient.GetAsync("/api/v1/admin/session");
        Assert.Equal(HttpStatusCode.OK, operatorSession.StatusCode);
        using var operatorPayload = JsonDocument.Parse(await operatorSession.Content.ReadAsStreamAsync());
        Assert.True(operatorPayload.RootElement.GetProperty("permissions").GetArrayLength() > 0);
        using var noJobRun = await operatorClient.GetAsync("/api/v1/admin/operations/jobs/control-plane-expiry");
        Assert.Equal(HttpStatusCode.NoContent, noJobRun.StatusCode);
    }

    [Fact]
    public async Task A11OwnerCreatesOperatorAndControlsItsPermissionLifecycle()
    {
        using var factory = CreateFactory();
        var password = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? GetSeedPassword(factory.Services.GetRequiredService<IConfiguration>());
        using var owner = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(owner, "control-plane-operator@atlas.com", password, password);
        var mfaSecret = await EnrollMfaAsync(owner);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var prefix = $"cpnew{suffix}";
        // An invalid authority grant must roll back the new identity. Reusing the exact
        // email prefix with a valid grant below proves no orphan identity was committed.
        using var invalidCreate = await SendOperatorAsync(owner, HttpMethod.Post, "/api/v1/admin/operators", new
        {
            name = $"Operator {suffix}", emailPrefix = prefix,
            permissionCodes = new[] { "control_plane.invalid_permission_for_acceptance" },
            reason = "Verify atomic operator creation"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        using var create = await SendOperatorAsync(owner, HttpMethod.Post, "/api/v1/admin/operators", new
        {
            name = $"Operator {suffix}", emailPrefix = prefix,
            permissionCodes = NewOperatorPermissions,
            reason = "Add a scoped operator for acceptance"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStreamAsync());
        var identityId = created.RootElement.GetProperty("id").GetGuid();
        var email = created.RootElement.GetProperty("email").GetString()!;
        var temporaryPassword = created.RootElement.GetProperty("temporaryPassword").GetString()!;
        Assert.False(created.RootElement.GetProperty("assignmentPending").GetBoolean());
        Assert.EndsWith("@atlas.com", email, StringComparison.Ordinal);

        using var employee = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(employee, email, temporaryPassword, temporaryPassword);
        using var employeeSession = await employee.GetAsync("/api/v1/admin/session");
        Assert.Equal(HttpStatusCode.OK, employeeSession.StatusCode);

        using var narrow = await SendOperatorAsync(owner, HttpMethod.Put, $"/api/v1/admin/operators/{identityId}/permissions", new
        {
            expectedVersion = 1, permissionCodes = DashboardPermission, status = "Active", reason = "Narrow role after onboarding"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.OK, narrow.StatusCode);
        using var staleSession = await employee.GetAsync("/api/v1/admin/session");
        Assert.True(staleSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using var narrowedEmployee = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(narrowedEmployee, email, temporaryPassword, temporaryPassword);
        using var deniedCustomer = await narrowedEmployee.GetAsync("/api/v1/admin/customers?page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.Forbidden, deniedCustomer.StatusCode);
        using var deniedAssignees = await narrowedEmployee.GetAsync("/api/v1/admin/operators/assignees?search=control&page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.Forbidden, deniedAssignees.StatusCode);

        using var suspend = await SendOperatorAsync(owner, HttpMethod.Put, $"/api/v1/admin/operators/{identityId}/permissions", new
        {
            expectedVersion = 2, permissionCodes = DashboardPermission, status = "Suspended", reason = "Suspend operator for acceptance"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        using var suspendedSession = await narrowedEmployee.GetAsync("/api/v1/admin/session");
        Assert.True(suspendedSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        using var reactivate = await SendOperatorAsync(owner, HttpMethod.Put, $"/api/v1/admin/operators/{identityId}/permissions", new
        {
            expectedVersion = 3, permissionCodes = DashboardPermission, status = "Active", reason = "Reactivate operator for acceptance"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        using var employeeAgain = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(employeeAgain, email, temporaryPassword, temporaryPassword);
        using var activeSession = await employeeAgain.GetAsync("/api/v1/admin/session");
        Assert.Equal(HttpStatusCode.OK, activeSession.StatusCode);
        using var history = await owner.GetAsync($"/api/v1/admin/operators/history?targetIdentityId={identityId}&page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        using var historyPayload = JsonDocument.Parse(await history.Content.ReadAsStreamAsync());
        var events = historyPayload.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Contains(events, entry => entry.GetProperty("action").GetString() == "Granted");
        Assert.Contains(events, entry => entry.GetProperty("beforePermissions").EnumerateArray().Any(permission => permission.GetString() == "control_plane.customer.read") &&
            !entry.GetProperty("afterPermissions").EnumerateArray().Any(permission => permission.GetString() == "control_plane.customer.read"));
        Assert.DoesNotContain(events, entry => entry.TryGetProperty("temporaryPassword", out _));
        using var deniedHistory = await employeeAgain.GetAsync("/api/v1/admin/operators/history?page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.Forbidden, deniedHistory.StatusCode);
        // The legacy account is deliberately created through its Identity owner without
        // granting operator authority. The seller administrator can link it later.
        using var ownerSession = await owner.GetAsync("/api/v1/admin/session");
        using var ownerSessionPayload = JsonDocument.Parse(await ownerSession.Content.ReadAsStreamAsync());
        var ownerIdentityId = ownerSessionPayload.RootElement.GetProperty("operatorId").GetGuid();
        var sellerTenantId = await factory.Services.GetRequiredService<IControlPlaneOperatorAuthority>().LoadManagingTenantAsync(ownerIdentityId)
            ?? throw new InvalidOperationException("Seller tenant was not resolved.");
        var legacyPrefix = $"cplegacy{suffix}";
        var legacy = await factory.Services.GetRequiredService<Core.Identity.IUserAccountAdminStore>().CreateAsync(
            new Shared.Primitives.Identifiers.TenantId(sellerTenantId), $"Legacy employee {suffix}", legacyPrefix, []);
        var candidatePath = $"/api/v1/admin/operators/identity-candidates?search={legacyPrefix}&page=1&pageSize=20";
        using var candidates = await owner.GetAsync(candidatePath);
        Assert.Equal(HttpStatusCode.OK, candidates.StatusCode);
        using var candidatePayload = JsonDocument.Parse(await candidates.Content.ReadAsStreamAsync());
        Assert.Contains(candidatePayload.RootElement.GetProperty("items").EnumerateArray().ToArray(), item => item.GetProperty("identityId").GetGuid() == legacy.User.Id);
        using var unauthorizedCandidates = await employeeAgain.GetAsync(candidatePath);
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedCandidates.StatusCode);
        using var link = await SendOperatorAsync(owner, HttpMethod.Put, $"/api/v1/admin/operators/{legacy.User.Id}/permissions", new
        {
            expectedVersion = 0, permissionCodes = DashboardPermission, status = "Active", reason = "Link existing seller employee"
        }, mfaSecret);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        using var candidatesAfterLink = await owner.GetAsync(candidatePath);
        Assert.Equal(HttpStatusCode.OK, candidatesAfterLink.StatusCode);
        using var afterLinkPayload = JsonDocument.Parse(await candidatesAfterLink.Content.ReadAsStreamAsync());
        Assert.Empty(afterLinkPayload.RootElement.GetProperty("items").EnumerateArray().ToArray());
    }

    [Fact]
    public async Task A02ThroughA09ProvisionedTenantLifecycleUsesAuthenticatedOwnerApis()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var password = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD") ?? GetSeedPassword(configuration);
        var normalPassword = GetSeedPassword(configuration);
        using var operatorClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(operatorClient, "control-plane-operator@atlas.com", password, password);
        var mfaSecret = await EnrollMfaAsync(operatorClient);
        using var tenantB = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantB, "admin@atlas.com", normalPassword, normalPassword);
        using var tenantBContextResponse = await tenantB.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.OK, tenantBContextResponse.StatusCode);
        using var tenantBContext = JsonDocument.Parse(await tenantBContextResponse.Content.ReadAsStreamAsync());
        var tenantBId = tenantBContext.RootElement.GetProperty("tenantId").GetGuid();
        using var tenantBBaseline = await tenantB.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.OK, tenantBBaseline.StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..12];
        using var provision = await SendOperatorAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/provisioning", new
        {
            tenantSlug = $"mission-a-{suffix}", tenantName = $"Mission A {suffix}", loginDomain = $"m{suffix}.test",
            legalName = $"Mission A {suffix} Ltd", countryCode = "EG", currencyCode = "EGP", timeZone = "Africa/Cairo", locale = "ar-EG",
            branchCode = "HQ", branchName = "المقر الرئيسي", administratorName = "Mission A Administrator", administratorEmailPrefix = "administrator"
        }, mfaSecret, idempotencyKey: $"mission-a:{suffix}");
        var provisionBody = await provision.Content.ReadAsStringAsync();
        Assert.True(provision.IsSuccessStatusCode, $"Authorized provisioning API failed: HTTP {(int)provision.StatusCode}; {provisionBody}");
        using var provisionJson = JsonDocument.Parse(provisionBody);
        var tenantId = provisionJson.RootElement.GetProperty("tenantId").GetGuid();
        var operationId = provisionJson.RootElement.GetProperty("id").GetGuid();
        var adminPassword = provisionJson.RootElement.GetProperty("temporaryPassword").GetString()!;

        var customersResponse = await SendOperatorAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/customers", new
        {
            contactName = "Mission A Contact", companyName = $"Mission A {suffix}", email = $"contact-{suffix}@example.test", phone = (string?)null,
            acquisitionSource = "Development", note = "Dedicated access lifecycle acceptance"
        });
        var customersBody = await customersResponse.Content.ReadAsStringAsync();
        Assert.True(customersResponse.IsSuccessStatusCode, $"Customer creation API failed: HTTP {(int)customersResponse.StatusCode}; {customersBody}");
        using var customerJson = JsonDocument.Parse(customersBody);
        var customerId = customerJson.RootElement.GetProperty("id").GetGuid();

        object[] grants = [new { type = "Limit", key = "users", limit = 10 }];
        var planResponse = await SendOperatorAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/plans", new
        {
            code = $"mission-a-{suffix}", name = $"Mission A {suffix}", visibility = "Private", active = true, price = 1m, currencyCode = "EGP",
            periodUnit = "Month", periodCount = 1, grants,
            expectedVersion = 0, nameAr = $"اختبار {suffix}", descriptionEn = "Acceptance plan", descriptionAr = "باقة اختبار القبول", displayOrder = 0
        });
        var planBody = await planResponse.Content.ReadAsStringAsync();
        Assert.True(planResponse.IsSuccessStatusCode, $"Plan creation API failed: HTTP {(int)planResponse.StatusCode}; {planBody}");
        using var planJson = JsonDocument.Parse(planBody);
        var planId = planJson.RootElement.GetProperty("id").GetGuid();
        var planVersion = planJson.RootElement.GetProperty("version").GetInt32();
        var publish = await SendOperatorAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/plans/{planId}/publish", new { expectedVersion = planVersion });
        var publishBody = await publish.Content.ReadAsStringAsync();
        Assert.True(publish.IsSuccessStatusCode, $"Plan publish API failed: HTTP {(int)publish.StatusCode}; {publishBody}");
        using var publishedJson = JsonDocument.Parse(publishBody);
        var publishedVersion = publishedJson.RootElement.GetProperty("version").GetInt32();

        using var tenantAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdmin, $"administrator@m{suffix}.test", adminPassword, normalPassword);
        using var tenantRoles = await tenantAdmin.GetAsync($"/api/v1/tenants/{tenantId}/roles");
        Assert.Equal(HttpStatusCode.OK, tenantRoles.StatusCode);
        using var tenantRolesJson = JsonDocument.Parse(await tenantRoles.Content.ReadAsStreamAsync());
        var officeRoleId = tenantRolesJson.RootElement.EnumerateArray()
            .Single(role => role.GetProperty("code").GetString() == "office").GetProperty("id").GetGuid();
        var ordinaryPrefix = $"employee{suffix}";
        using var ordinaryCreation = await SendJsonAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenantId}/users", new { name = "Mission A Employee", emailPrefix = ordinaryPrefix, roleIds = new[] { officeRoleId } });
        var ordinaryCreationBody = await ordinaryCreation.Content.ReadAsStringAsync();
        Assert.True(ordinaryCreation.IsSuccessStatusCode, $"Test-owned ordinary tenant identity creation failed: HTTP {(int)ordinaryCreation.StatusCode}; {ordinaryCreationBody}");
        using var ordinaryJson = JsonDocument.Parse(ordinaryCreationBody);
        var ordinaryEmail = ordinaryJson.RootElement.GetProperty("user").GetProperty("email").GetString()!;
        var ordinaryPassword = ordinaryJson.RootElement.GetProperty("temporaryPassword").GetString()!;
        using var ordinaryClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(ordinaryClient, ordinaryEmail, ordinaryPassword, normalPassword);
        using var mobileApi = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var mobileToken = await CreateMobileAccessTokenAsync(ordinaryClient, factory.Services);
        mobileApi.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", mobileToken.Value);
        using var adminContextResponse = await tenantAdmin.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.OK, adminContextResponse.StatusCode);
        using var adminContext = JsonDocument.Parse(await adminContextResponse.Content.ReadAsStreamAsync());
        var administratorIdentityId = adminContext.RootElement.GetProperty("identityId").GetGuid();
        var start = DateTimeOffset.UtcNow.AddSeconds(-1);
        var expiry = DateTimeOffset.UtcNow.AddSeconds(30);
        var issueResponse = await SendOperatorAsync(operatorClient, HttpMethod.Post, "/api/v1/admin/subscriptions", new
        {
            customerId, tenantId, planId, planVersion = publishedVersion, startsAt = start, validUntil = expiry,
            agreedAmount = 1m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = $"mission-a-issue:{suffix}"
        });
        var issueBody = await issueResponse.Content.ReadAsStringAsync();
        Assert.True(issueResponse.IsSuccessStatusCode, $"Subscription issue API failed: HTTP {(int)issueResponse.StatusCode}; {issueBody}");
        using var activeMobileBusinessApi = await mobileApi.GetAsync("/api/v1/directory/parties?page=1&pageSize=1");
        var activeMobileBody = await activeMobileBusinessApi.Content.ReadAsStringAsync();
        var activeMobileStatus = activeMobileBusinessApi.StatusCode;

        using var activeSummary = await tenantAdmin.GetAsync("/api/v1/platform/tenant-commercial/subscription");
        Assert.Equal(HttpStatusCode.OK, activeSummary.StatusCode);
        using var activeBusinessSession = await tenantAdmin.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.OK, activeBusinessSession.StatusCode);
        using var activeOrdinaryBusinessSession = await ordinaryClient.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.OK, activeOrdinaryBusinessSession.StatusCode);
        using var activeOrdinaryBusinessApi = await ordinaryClient.GetAsync("/api/v1/directory/parties?page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, activeOrdinaryBusinessApi.StatusCode);
        await Task.Delay(TimeSpan.FromSeconds(31));
        using var expiredOrdinary = await ordinaryClient.GetAsync("/api/v1/session/context");
        Assert.True(expiredOrdinary.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Expired subscription permitted an ordinary API request: HTTP {(int)expiredOrdinary.StatusCode}");
        using var reauthenticatedOrdinary = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(reauthenticatedOrdinary, ordinaryEmail, normalPassword, normalPassword);
        using var expiredDirectApi = await reauthenticatedOrdinary.GetAsync("/api/v1/session/context");
        Assert.True(expiredDirectApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"A newly authenticated ordinary user bypassed subscription expiry through direct API access: HTTP {(int)expiredDirectApi.StatusCode}");
        using var expiredAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(expiredAdmin, $"administrator@m{suffix}.test", normalPassword, normalPassword);
        using var expiredAdminOrdinaryApi = await expiredAdmin.GetAsync("/api/v1/session");
        Assert.True(expiredAdminOrdinaryApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "Expired administrator retained ordinary ERP API access.");
        using var expiredAdminDirectBusinessApi = await expiredAdmin.GetAsync("/api/v1/directory/parties?page=1&pageSize=1");
        Assert.True(expiredAdminDirectBusinessApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Expired administrator retained direct ordinary business API access: HTTP {(int)expiredAdminDirectBusinessApi.StatusCode}");
        using var expiredMobileBusinessApi = await mobileApi.GetAsync("/api/v1/directory/parties?page=1&pageSize=1");
        Assert.True(expiredMobileBusinessApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Expired subscription permitted a previously authenticated mobile session: HTTP {(int)expiredMobileBusinessApi.StatusCode}");
        using var expiredAdminRestricted = await expiredAdmin.GetAsync("/api/v1/platform/tenant-commercial/subscription");
        var expiredRestrictedBody = await expiredAdminRestricted.Content.ReadAsStringAsync();
        var limitedPolicy = await factory.Services.GetRequiredService<IControlPlaneTenantAccessPolicy>().IsRequestAllowedAsync(tenantId, administratorIdentityId, true);
        var policyEvidence = await ReadPolicyEvidenceAsync(factory.Services.GetRequiredService<NpgsqlDataSource>(), tenantId, administratorIdentityId);
        Assert.True(expiredAdminRestricted.StatusCode == HttpStatusCode.OK, $"Provisioned administrator lost limited self-service access after expiry: HTTP {(int)expiredAdminRestricted.StatusCode}; policy={limitedPolicy}; data={policyEvidence}; {expiredRestrictedBody}");
        using var expiredAdminContact = await expiredAdmin.GetAsync("/api/v1/platform/tenant-commercial/contact");
        Assert.Equal(HttpStatusCode.OK, expiredAdminContact.StatusCode);
        using var blockOrdinary = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(blockOrdinary, ordinaryEmail, normalPassword, normalPassword);
        using var unrestrictedRead = await operatorClient.GetAsync($"/api/v1/admin/tenants/{tenantId}/access-restriction");
        Assert.Equal(HttpStatusCode.NoContent, unrestrictedRead.StatusCode);
        var block = await SendOperatorAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/tenants/{tenantId}/access-restriction", new { expectedVersion = 0, blocked = true, reason = "Mission A access restriction proof" }, mfaSecret);
        var blockBody = await block.Content.ReadAsStringAsync();
        Assert.True(block.IsSuccessStatusCode, $"Manual block API failed: HTTP {(int)block.StatusCode}; {blockBody}");
        using var blockedRead = await operatorClient.GetAsync($"/api/v1/admin/tenants/{tenantId}/access-restriction");
        Assert.Equal(HttpStatusCode.OK, blockedRead.StatusCode);
        using (var blockedReadBody = JsonDocument.Parse(await blockedRead.Content.ReadAsStringAsync()))
            Assert.Equal("Blocked", blockedReadBody.RootElement.GetProperty("status").GetString());
        using var blockedAdminSession = await expiredAdmin.GetAsync("/api/v1/session");
        Assert.True(blockedAdminSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Blocked company administrator remained authorized: HTTP {(int)blockedAdminSession.StatusCode}");
        using var blockedOrdinarySession = await blockOrdinary.GetAsync("/api/v1/session/context");
        Assert.True(blockedOrdinarySession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Blocked company ordinary user remained authorized: HTTP {(int)blockedOrdinarySession.StatusCode}");
        using var blockedRestricted = await expiredAdmin.GetAsync("/api/v1/platform/tenant-commercial/subscription");
        Assert.True(blockedRestricted.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Blocked company administrator retained restricted access: HTTP {(int)blockedRestricted.StatusCode}");

        using var renewJson = JsonDocument.Parse(issueBody);
        var subscriptionId = renewJson.RootElement.GetProperty("id").GetGuid();
        var renewVersion = renewJson.RootElement.GetProperty("version").GetInt64();
        var originalValidUntil = renewJson.RootElement.GetProperty("validUntil").GetDateTimeOffset();
        var renewed = await SendOperatorAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/subscriptions/{subscriptionId}/renewals", new
        {
            expectedVersion = renewVersion, startsAt = originalValidUntil, validUntil = DateTimeOffset.UtcNow.AddMonths(1),
            agreedAmount = 1m, currencyCode = "EGP", periodUnit = "Month", periodCount = 1, idempotencyKey = $"mission-a-renew:{suffix}", reason = "Renew while testing the independent manual block"
        }, mfaSecret);
        var renewedBody = await renewed.Content.ReadAsStringAsync();
        Assert.True(renewed.IsSuccessStatusCode, $"Subscription renewal API failed: HTTP {(int)renewed.StatusCode}; {renewedBody}");
        using var renewedJson = JsonDocument.Parse(renewedBody);
        var restoreVersion = 1L;
        using var blockedAfterRenewal = await expiredAdmin.GetAsync("/api/v1/session");
        Assert.True(blockedAfterRenewal.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "Renewal cleared an explicit manual block.");
        var restore = await SendOperatorAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/tenants/{tenantId}/access-restriction", new { expectedVersion = restoreVersion, blocked = false, reason = "Restore current valid subscription for acceptance" }, mfaSecret);
        var restoreBody = await restore.Content.ReadAsStringAsync();
        Assert.True(restore.IsSuccessStatusCode, $"Explicit access restoration API failed: HTTP {(int)restore.StatusCode}; {restoreBody}");
        using var staleAdminSession = await expiredAdmin.GetAsync("/api/v1/session");
        Assert.True(staleAdminSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "Company lifecycle restriction failed to revoke the pre-existing session.");
        using var restoredClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(restoredClient, $"administrator@m{suffix}.test", adminPassword, normalPassword);
        using var restoredAdminSession = await restoredClient.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.OK, restoredAdminSession.StatusCode);
        using var restoredOrdinaryClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(restoredOrdinaryClient, ordinaryEmail, normalPassword, normalPassword);
        using var restoredOrdinarySession = await restoredOrdinaryClient.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.OK, restoredOrdinarySession.StatusCode);

        using var operationEvidence = await operatorClient.GetAsync($"/api/v1/admin/provisioning/{operationId}");
        Assert.Equal(HttpStatusCode.OK, operationEvidence.StatusCode);
        using var tenantBAfterLifecycle = await tenantB.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.OK, tenantBAfterLifecycle.StatusCode);

        var secondaryPrefix = $"missiona{suffix}";
        var secondaryUser = await SendJsonAsync(tenantB, HttpMethod.Post, $"/api/v1/tenants/{tenantBId}/users", new { name = "Mission A Secondary Operator", emailPrefix = secondaryPrefix, roleIds = (Guid[]?)null });
        var secondaryUserBody = await secondaryUser.Content.ReadAsStringAsync();
        Assert.True(secondaryUser.IsSuccessStatusCode, $"Authorized tenant identity creation failed: HTTP {(int)secondaryUser.StatusCode}; {secondaryUserBody}");
        using var secondaryUserJson = JsonDocument.Parse(secondaryUserBody);
        var secondaryIdentityId = secondaryUserJson.RootElement.GetProperty("user").GetProperty("id").GetGuid();
        var secondaryEmail = secondaryUserJson.RootElement.GetProperty("user").GetProperty("email").GetString()!;
        var secondaryPassword = secondaryUserJson.RootElement.GetProperty("temporaryPassword").GetString()!;
        using var secondaryIdentityEvidence = await tenantB.GetAsync($"/api/v1/tenants/{tenantBId}/users/{secondaryIdentityId}");
        Assert.Equal(HttpStatusCode.OK, secondaryIdentityEvidence.StatusCode);
        var grantSecondary = await SendOperatorAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/operators/{secondaryIdentityId}/permissions", new
        {
            expectedVersion = 0, permissionCodes = DashboardPermission, status = "Active", reason = "Mission A scoped operator session acceptance"
        }, mfaSecret);
        var grantBody = await grantSecondary.Content.ReadAsStringAsync();
        Assert.True(grantSecondary.IsSuccessStatusCode, $"Audited operator grant failed for test-owned active identity {secondaryIdentityId:D}: HTTP {(int)grantSecondary.StatusCode}; {grantBody}");
        using var secondaryOperator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(secondaryOperator, secondaryEmail, secondaryPassword, normalPassword);
        using var secondaryDashboard = await secondaryOperator.GetAsync("/api/v1/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, secondaryDashboard.StatusCode);
        var revokeSecondary = await SendOperatorAsync(operatorClient, HttpMethod.Put, $"/api/v1/admin/operators/{secondaryIdentityId}/permissions", new
        {
            expectedVersion = 1, permissionCodes = Array.Empty<string>(), status = "Revoked", reason = "Mission A existing operator session revocation acceptance"
        }, mfaSecret);
        var revokeBody = await revokeSecondary.Content.ReadAsStringAsync();
        Assert.True(revokeSecondary.IsSuccessStatusCode, $"Audited operator revocation failed: HTTP {(int)revokeSecondary.StatusCode}; {revokeBody}");
        using var revokedOperatorSession = await secondaryOperator.GetAsync("/api/v1/admin/dashboard");
        Assert.True(revokedOperatorSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Revoked operator session retained dashboard access: HTTP {(int)revokedOperatorSession.StatusCode}");
        Assert.True(activeMobileStatus == HttpStatusCode.OK, $"Active mobile session could not access an authorized business API: HTTP {(int)activeMobileStatus}; OpenIddict authenticated={mobileToken.Authenticated}; mobileStoreValid={mobileToken.MobileStoreValid}; claims={mobileToken.ClaimNames}; {activeMobileBody}");
    }

    [Fact]
    public async Task A10AuthenticatedRuntimeFailsClosedWhenAccessPersistenceAuthorityIsUnavailable()
    {
        var policy = new NoControlPlaneTenantAccessPolicy();
        Assert.False(await policy.IsRequestAllowedAsync(Guid.NewGuid(), Guid.NewGuid(), false));
        Assert.False(await policy.IsRequestAllowedAsync(Guid.NewGuid(), Guid.NewGuid(), true));

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IControlPlaneTenantAccessPolicy>();
                services.AddSingleton<IControlPlaneTenantAccessPolicy, NoControlPlaneTenantAccessPolicy>();
            });
        });
        var defaultPassword = GetSeedPassword(factory.Services.GetRequiredService<IConfiguration>());
        using var tenantClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantClient, "admin@atlas.com", defaultPassword, defaultPassword);
        using var unauthorizedSession = await tenantClient.GetAsync("/api/v1/session");
        Assert.True(unauthorizedSession.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Authenticated API remained available with access persistence unavailable: HTTP {(int)unauthorizedSession.StatusCode}");
    }

    private static WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
    });

    private static string GetSeedPassword(IConfiguration configuration) =>
        Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD")
        ?? configuration["Seed:DefaultPassword"]
        ?? throw new InvalidOperationException("The approved Development authentication secret is unavailable.");

    private static async Task<string> EnrollMfaAsync(HttpClient client)
    {
        using var response = await client.SendAsync(await CreateJsonRequestAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/enroll", null));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"MFA enrollment API failed: HTTP {(int)response.StatusCode}; {body}");
        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("enrollmentToken").GetString()!;
        var secret = json.RootElement.GetProperty("secretBase32").GetString()!;
        using var confirmation = await SendJsonAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/confirm", new { enrollmentToken = token, code = Totp(secret, DateTimeOffset.UtcNow) });
        Assert.Equal(HttpStatusCode.NoContent, confirmation.StatusCode);
        return secret;
    }

    private static async Task<HttpResponseMessage> SendOperatorAsync(HttpClient client, HttpMethod method, string path, object? body = null, string? mfaSecret = null, string? idempotencyKey = null)
    {
        if (mfaSecret is not null)
        {
            using var stepUp = await SendJsonAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/step-up", new { code = Totp(mfaSecret, DateTimeOffset.UtcNow) });
            var stepUpBody = await stepUp.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.NoContent, stepUp.StatusCode);
        }
        var request = await CreateJsonRequestAsync(client, method, path, body);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(HttpClient client, HttpMethod method, string path, object body) =>
        await client.SendAsync(await CreateJsonRequestAsync(client, method, path, body));

    private static async Task<HttpRequestMessage> CreateJsonRequestAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        csrfResponse.EnsureSuccessStatusCode();
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        return request;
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

    private static async Task<string> ReadPolicyEvidenceAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid identityId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            context.Parameters.AddWithValue(tenantId.ToString("D"));
            await context.ExecuteNonQueryAsync();
        }
        const string sql = """
            select exists(select 1 from platform.control_plane_subscription where tenant_id=$1) or exists(select 1 from platform.control_plane_trial where tenant_id=$1),
                   exists(select 1 from platform.control_plane_subscription where tenant_id=$1 and status in ('Active','Scheduled') and starts_at<=now() and valid_until>now()) or exists(select 1 from platform.control_plane_trial where tenant_id=$1 and status in ('Active','Scheduled') and starts_at<=now() and expires_at>now()) or exists(select 1 from platform.control_plane_subscription_renewal r join platform.control_plane_subscription s on s.id=r.subscription_id where s.tenant_id=$1 and r.status='Scheduled' and r.starts_at<=now() and r.valid_until>now()),
                   exists(select 1 from platform.control_plane_access_restriction where tenant_id=$1 and status='Blocked'),
                   exists(select 1 from platform.control_plane_provisioning p join platform.control_plane_provisioning_audit a on a.provisioning_id=p.id and a.action='AdministratorReady' join platform.membership m on m.tenant_id=p.tenant_id and m.identity_id=$2 and m.status='Active' join platform.membership_role_assignment assignment on assignment.tenant_id=m.tenant_id and assignment.membership_id=m.id join platform.role r on r.tenant_id=assignment.tenant_id and r.id=assignment.role_id and r.code='company_administrator' and r.is_active where p.tenant_id=$1 and p.status='Ready' and (a.details->>'identityId')::uuid=$2)
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(identityId);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? $"record={reader.GetBoolean(0)}; current={reader.GetBoolean(1)}; blocked={reader.GetBoolean(2)}; designated={reader.GetBoolean(3)}" : "no-policy-row";
    }

    private static async Task LoginAsync(HttpClient client, string email, string password, string initialPassword)
    {
        var response = await SendLoginAsync(client, email, password);
        if (response.StatusCode == HttpStatusCode.Unauthorized && !string.Equals(password, initialPassword, StringComparison.Ordinal))
        {
            response.Dispose();
            response = await SendLoginAsync(client, email, initialPassword);
        }
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Control Plane acceptance login failed for the configured Development identity: HTTP {(int)response.StatusCode}; {body}");
        }

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        response.Dispose();
        var nextStep = payload.RootElement.GetProperty("state").GetString();
        if (string.Equals(nextStep, "Authenticated", StringComparison.Ordinal)) return;
        if (!string.Equals(nextStep, "ChangePassword", StringComparison.Ordinal))
            throw new InvalidOperationException($"The configured Development identity requires unsupported authentication step '{nextStep}'.");

        var challengeToken = payload.RootElement.GetProperty("challengeToken").GetString()
            ?? throw new InvalidOperationException("The initial-password challenge token was missing.");
        using var freshCsrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        freshCsrfResponse.EnsureSuccessStatusCode();
        using var freshCsrf = JsonDocument.Parse(await freshCsrfResponse.Content.ReadAsStreamAsync());
        using var changeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/password/initial")
        {
            Content = JsonContent.Create(new { challengeToken, newPassword = initialPassword })
        };
        changeRequest.Headers.Add("X-CSRF-TOKEN", freshCsrf.RootElement.GetProperty("token").GetString());
        using var change = await client.SendAsync(changeRequest);
        if (change.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException($"The configured Development identity initial-password flow failed with HTTP {(int)change.StatusCode}: {await change.Content.ReadAsStringAsync()}");
    }

    private static async Task<HttpResponseMessage> SendLoginAsync(HttpClient client, string email, string password)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        csrfResponse.EnsureSuccessStatusCode();
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        login.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        return await client.SendAsync(login);
    }

    private static async Task<MobileAccessToken> CreateMobileAccessTokenAsync(HttpClient authenticatedClient, IServiceProvider services)
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var authorizePath = "/connect/authorize?client_id=todir-mobile&redirect_uri=com.todir.app%3A%2Foauth2redirect&response_type=code&scope=openid%20tenant.read&code_challenge_method=S256&code_challenge=" + Uri.EscapeDataString(challenge);
        using var authorization = await authenticatedClient.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        var redirected = new Uri(authorization.Headers.Location!.ToString(), UriKind.RelativeOrAbsolute);
        if (!redirected.IsAbsoluteUri) redirected = new Uri("https://localhost" + redirected);
        var code = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(redirected.Query)["code"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(code), "Mobile authorization did not return an authorization code.");
        using var token = await authenticatedClient.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "todir-mobile",
            ["redirect_uri"] = "com.todir.app:/oauth2redirect",
            ["code"] = code,
            ["code_verifier"] = verifier
        }));
        var tokenBody = await token.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        using var tokenJson = JsonDocument.Parse(tokenBody);
        var value = tokenJson.RootElement.GetProperty("access_token").GetString()!;
        using var scope = services.CreateScope();
        var principal = await scope.ServiceProvider.GetRequiredService<OpenIddict.Validation.OpenIddictValidationService>().ValidateAccessTokenAsync(value);
        var claimNames = string.Join(',', principal.Claims.Select(claim => claim.Type).Distinct().Order(StringComparer.Ordinal));
        var mobileStoreValid = Guid.TryParse(principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? principal.FindFirst("sub")?.Value, out var identityId)
            && Guid.TryParse(principal.FindFirst("tenant_id")?.Value, out var tenantId)
            && Guid.TryParse(principal.FindFirst("mobile_session_id")?.Value, out var sessionId)
            && Guid.TryParse(principal.FindFirst("security_stamp")?.Value, out var securityStamp)
            && await scope.ServiceProvider.GetRequiredService<Core.Identity.IMobileSessionService>().ValidateAsync(sessionId, new(identityId), new(tenantId), securityStamp);
        return new(value, true, mobileStoreValid, claimNames);
    }

    private sealed record MobileAccessToken(string Value, bool Authenticated, bool MobileStoreValid, string ClaimNames);
}
