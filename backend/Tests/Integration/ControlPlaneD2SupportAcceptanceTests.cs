using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.ControlPlane;
using Core.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Directory.DTOs;
using Modules.Directory.Entities;
using Modules.Directory.Services;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Modules.Support.Repositories;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ControlPlaneWorkerLifecycleAcceptanceTests
{
    [Fact(DisplayName = "D-05 seller support access is approved, tenant-scoped, read-only and revoked with audit evidence")]
    public async Task D05SellerSupportAccessUsesApprovedTenantScopedSupportRead()
    {
        using var factory = CreateFactory();
        var initialPassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? factory.Services.GetRequiredService<IConfiguration>()["Seed:DefaultPassword"]
            ?? throw new InvalidOperationException("Authorized Development Control Plane credentials are unavailable.");
        var workerPassword = $"D2-{Guid.NewGuid():N}-Worker-Abc123!";
        var approverPassword = $"D2-{Guid.NewGuid():N}-Approver-Abc123!";
        using var supportOperator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var approver = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var commercialOnlyOperator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(supportOperator, "control-plane-worker-acceptance@atlas.com", initialPassword, workerPassword);
        await LoginAsync(approver, "control-plane-operator@atlas.com", initialPassword, approverPassword);
        await LoginAsync(commercialOnlyOperator, "control-plane-commercial-only@atlas.com", initialPassword, workerPassword);
        var supportMfa = await EnrollMfaAsync(supportOperator);
        var approverMfa = await EnrollMfaAsync(approver);

        var suffix = Guid.NewGuid().ToString("N")[..9];
        var customer = await CreateCustomerAsync(supportOperator, "d2-support-" + suffix);
        var plan = await CreateModulePlanAsync(supportOperator, "d2-support-" + suffix, "projects");
        var tenantA = await ProvisionAsync(supportOperator, supportMfa, "d2-support-a-" + suffix);
        _ = await CreateSubscriptionAsync(supportOperator, customer.Id, tenantA.Id, plan, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30), "d2-support-sub-" + suffix);
        var tenantB = await ProvisionAsync(supportOperator, supportMfa, "d2-support-b-" + suffix);

        using var tenantAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdmin, tenantA.AdministratorEmail, tenantA.TemporaryPassword, workerPassword);
        using var contextResponse = await tenantAdmin.GetAsync("/api/v1/session/context");
        Ensure(contextResponse, HttpStatusCode.OK, "Provisioned tenant administrator could not establish its own session context.");
        using var context = JsonDocument.Parse(await contextResponse.Content.ReadAsStreamAsync());
        var contextRoot = context.RootElement;
        var actorId = contextRoot.GetProperty("identityId").GetGuid();
        var membershipId = contextRoot.GetProperty("membershipId").GetGuid();
        var legalEntityId = contextRoot.GetProperty("context").GetProperty("legalEntities")[0].GetProperty("id").GetGuid();
        var tenantId = new TenantId(tenantA.Id);
        var directory = factory.Services.GetRequiredService<DirectoryService>();
        var party = await directory.CreateAsync(tenantId, actorId, membershipId,
            new CreatePartyRequest(PartyType.Organization, $"D2 Support Customer {suffix}", $"D2 Support Customer {suffix}", null, null,
                $"D2 Support Customer {suffix}", null, null, null, "EG", "ar-EG", [PartyRoleCode.Customer]),
            Guid.CreateVersion7(), null, false, $"d2-support-party-{suffix}", CancellationToken.None);
        var supportOwner = factory.Services.GetRequiredService<SupportRepository>();
        var supportCase = await supportOwner.CreateAsync(tenantId, actorId,
            new CreateSupportCaseRequest(legalEntityId, party.Id, null, $"D2 support case {suffix}", "Customer-visible request", SupportChannel.Portal),
            $"d2-support-case-{suffix}", CancellationToken.None);
        await supportOwner.AddMessageAsync(tenantId, actorId, supportCase.Case.Id, SupportMessageVisibility.Internal,
            "private internal support note", $"d2-support-internal-{suffix}", CancellationToken.None);

        var customerPath = $"/api/v1/admin/customers/{customer.Id:D}/support-cases?grantId={Guid.CreateVersion7():D}";
        using (var tenantDenied = await tenantAdmin.GetAsync(customerPath)) Assert.Equal(HttpStatusCode.Forbidden, tenantDenied.StatusCode);
        using (var commercialDenied = await commercialOnlyOperator.GetAsync(customerPath)) Assert.Equal(HttpStatusCode.Forbidden, commercialDenied.StatusCode);
        using (var requestResponse = await SendAsync(supportOperator, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access",
            new ControlPlaneSupportAccessRequest("Customer reported an onboarding issue", DateTimeOffset.UtcNow.AddMinutes(20)), supportMfa))
        {
            Ensure(requestResponse, HttpStatusCode.Created, "Authorized support access request was not persisted.");
            using var requestJson = JsonDocument.Parse(await requestResponse.Content.ReadAsStreamAsync());
            Assert.Equal("customer_support_cases", requestJson.RootElement.GetProperty("accessScope").GetString());
            Assert.Equal("support.case.read", requestJson.RootElement.GetProperty("permissions")[0].GetString());
        }
        using var grantListResponse = await approver.GetAsync($"/api/v1/admin/tenants/{tenantA.Id:D}/support-access");
        Ensure(grantListResponse, HttpStatusCode.OK, "Authorized approver could not inspect the pending grant.");
        using var grantList = JsonDocument.Parse(await grantListResponse.Content.ReadAsStreamAsync());
        var grantId = grantList.RootElement.GetProperty("grants")[0].GetProperty("id").GetGuid();
        using (var selfRequest = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access",
            new ControlPlaneSupportAccessRequest("Self-approval separation-of-duties acceptance", DateTimeOffset.UtcNow.AddMinutes(10)), approverMfa))
        {
            Ensure(selfRequest, HttpStatusCode.Created, "Authorized approver could not submit its own scoped access request.");
            using var selfRequestJson = JsonDocument.Parse(await selfRequest.Content.ReadAsStreamAsync());
            var selfGrantId = selfRequestJson.RootElement.GetProperty("grant").GetProperty("id").GetGuid();
            using var selfApproval = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access/{selfGrantId:D}/approve", null, approverMfa);
            Assert.Equal(HttpStatusCode.Conflict, selfApproval.StatusCode);
        }
        using (var approval = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access/{grantId:D}/approve", null, approverMfa))
            Ensure(approval, HttpStatusCode.OK, "A separate authorized operator could not approve the scoped support request.");

        using (var supportPage = await supportOperator.GetAsync($"/api/v1/admin/customers/{customer.Id:D}/support-cases?grantId={grantId:D}"))
        {
            Ensure(supportPage, HttpStatusCode.OK, "Approved support access did not permit the linked customer's support history.");
            using var page = JsonDocument.Parse(await supportPage.Content.ReadAsStreamAsync());
            Assert.Contains(page.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == supportCase.Case.Id);
        }
        using (var crossTenant = await supportOperator.GetAsync($"/api/v1/admin/tenants/{tenantB.Id:D}/support-cases?grantId={grantId:D}"))
            Assert.Equal(HttpStatusCode.Forbidden, crossTenant.StatusCode);
        using (var supportDetail = await supportOperator.GetAsync($"/api/v1/admin/tenants/{tenantA.Id:D}/support-cases/{supportCase.Case.Id:D}?grantId={grantId:D}"))
        {
            Ensure(supportDetail, HttpStatusCode.OK, "Approved support access could not read the permitted case detail.");
            using var details = JsonDocument.Parse(await supportDetail.Content.ReadAsStreamAsync());
            var messages = details.RootElement.GetProperty("customerVisibleMessages").EnumerateArray().ToArray();
            Assert.DoesNotContain(messages, message => message.GetProperty("text").GetString() == "private internal support note");
        }
        using (var revoked = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access/{grantId:D}/revoke", null, approverMfa))
            Ensure(revoked, HttpStatusCode.NoContent, "Explicit support-grant revocation failed.");
        using (var afterRevoke = await supportOperator.GetAsync($"/api/v1/admin/customers/{customer.Id:D}/support-cases?grantId={grantId:D}"))
            Assert.Equal(HttpStatusCode.Forbidden, afterRevoke.StatusCode);

        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var evidenceConnection = await dataSource.OpenConnectionAsync();
        await using var evidenceTransaction = await evidenceConnection.BeginTransactionAsync();
        await SetTenantContextAsync(evidenceConnection, evidenceTransaction, tenantA.Id);
        await using var evidence = new NpgsqlCommand("select g.status,(select count(*) from platform.audit_entry a where a.tenant_id=g.tenant_id and a.entity_id=g.id and a.action in ('support_access_requested','support_access_approved','support_access_used','support_access_revoked')) from platform.support_access_grant g where g.tenant_id=$1 and g.id=$2", evidenceConnection, evidenceTransaction);
        evidence.Parameters.AddWithValue(tenantA.Id); evidence.Parameters.AddWithValue(grantId);
        await using var evidenceReader = await evidence.ExecuteReaderAsync();
        Assert.True(await evidenceReader.ReadAsync());
        Assert.Equal("Revoked", evidenceReader.GetString(0));
        Assert.True(evidenceReader.GetInt64(1) >= 4, "Request, approval, use and revocation must be represented in tenant-owned audit data.");
        await evidenceReader.DisposeAsync();
        await evidenceTransaction.CommitAsync();

        using (var expiringRequest = await SendAsync(supportOperator, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access",
            new ControlPlaneSupportAccessRequest("Short-lived access expiry acceptance", DateTimeOffset.UtcNow.AddSeconds(6)), supportMfa))
        {
            Ensure(expiringRequest, HttpStatusCode.Created, "Short-lived support access request was not persisted.");
            using var requestJson = JsonDocument.Parse(await expiringRequest.Content.ReadAsStreamAsync());
            var expiringGrantId = requestJson.RootElement.GetProperty("grant").GetProperty("id").GetGuid();
            using (var approval = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access/{expiringGrantId:D}/approve", null, approverMfa))
                Ensure(approval, HttpStatusCode.OK, "Short-lived support request could not be approved by the separate operator.");
            await Task.Delay(TimeSpan.FromSeconds(6.2));
            using (var expiredUse = await supportOperator.GetAsync($"/api/v1/admin/customers/{customer.Id:D}/support-cases?grantId={expiringGrantId:D}"))
                Assert.Equal(HttpStatusCode.Forbidden, expiredUse.StatusCode);
            await using var expiryTransaction = await evidenceConnection.BeginTransactionAsync();
            await SetTenantContextAsync(evidenceConnection, expiryTransaction, tenantA.Id);
            await using var expiredEvidence = new NpgsqlCommand("select g.status,(select count(*) from platform.audit_entry a where a.tenant_id=g.tenant_id and a.entity_id=g.id and a.action='support_access_expired') from platform.support_access_grant g where g.tenant_id=$1 and g.id=$2", evidenceConnection, expiryTransaction);
            expiredEvidence.Parameters.AddWithValue(tenantA.Id); expiredEvidence.Parameters.AddWithValue(expiringGrantId);
            await using var expiredReader = await expiredEvidence.ExecuteReaderAsync();
            Assert.True(await expiredReader.ReadAsync());
            Assert.Equal("Expired", expiredReader.GetString(0));
            Assert.Equal(1L, expiredReader.GetInt64(1));
            await expiredReader.DisposeAsync();
            await expiryTransaction.CommitAsync();
        }

        using var blockGrantRequest = await SendAsync(supportOperator, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access",
            new ControlPlaneSupportAccessRequest("Ensure hard block revokes seller access", DateTimeOffset.UtcNow.AddMinutes(5)), supportMfa);
        Ensure(blockGrantRequest, HttpStatusCode.Created, "Could not create the active support grant for hard-block revocation proof.");
        using var blockGrantJson = JsonDocument.Parse(await blockGrantRequest.Content.ReadAsStreamAsync());
        var blockGrantId = blockGrantJson.RootElement.GetProperty("grant").GetProperty("id").GetGuid();
        using (var approval = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/tenants/{tenantA.Id:D}/support-access/{blockGrantId:D}/approve", null, approverMfa))
            Ensure(approval, HttpStatusCode.OK, "Could not approve the active support grant for hard-block proof.");
        using (var block = await SendAsync(approver, HttpMethod.Put, $"/api/v1/admin/tenants/{tenantA.Id:D}/access-restriction",
            new { expectedVersion = 0, blocked = true, reason = "D2 offboarding safeguard acceptance" }, approverMfa))
            Ensure(block, HttpStatusCode.OK, "Administrative access block failed.");
        using (var blockedSupportUse = await supportOperator.GetAsync($"/api/v1/admin/customers/{customer.Id:D}/support-cases?grantId={blockGrantId:D}"))
            Assert.Equal(HttpStatusCode.Forbidden, blockedSupportUse.StatusCode);
        await using var blockedEvidenceTransaction = await evidenceConnection.BeginTransactionAsync();
        await SetTenantContextAsync(evidenceConnection, blockedEvidenceTransaction, tenantA.Id);
        await using var blockedEvidence = new NpgsqlCommand("select g.status,(select count(*) from platform.audit_entry a where a.tenant_id=g.tenant_id and a.entity_id=g.id and a.action='support_access_revoked_offboarding') from platform.support_access_grant g where g.tenant_id=$1 and g.id=$2", evidenceConnection, blockedEvidenceTransaction);
        blockedEvidence.Parameters.AddWithValue(tenantA.Id); blockedEvidence.Parameters.AddWithValue(blockGrantId);
        await using var blockedReader = await blockedEvidence.ExecuteReaderAsync();
        Assert.True(await blockedReader.ReadAsync());
        Assert.Equal("Revoked", blockedReader.GetString(0));
        Assert.Equal(1L, blockedReader.GetInt64(1));
        await blockedReader.DisposeAsync();
        await blockedEvidenceTransaction.CommitAsync();
    }
}
