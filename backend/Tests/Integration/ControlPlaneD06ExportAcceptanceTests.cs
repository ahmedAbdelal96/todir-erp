using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.ControlPlane;
using Core.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Directory.DTOs;
using Modules.Directory.Entities;
using Modules.Directory.Services;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ControlPlaneWorkerLifecycleAcceptanceTests
{
    [Fact(DisplayName = "D-06 tenant export is durable, isolated, protected and reports incomplete owner coverage truthfully")]
    public async Task D06TenantExportPersistsOwnerDataAndRechecksAccessForStatusAndDownload()
    {
        using var factory = CreateFactory();
        var initialPassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? factory.Services.GetRequiredService<IConfiguration>()["Seed:DefaultPassword"]
            ?? throw new InvalidOperationException("Authorized Development Control Plane credentials are unavailable.");
        var sellerPassword = $"D6-{Guid.NewGuid():N}-Seller-Abc123!";
        var administratorPassword = $"D6-{Guid.NewGuid():N}-Admin-Abc123!";
        using var seller = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var approver = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(seller, "control-plane-worker-acceptance@atlas.com", initialPassword, sellerPassword);
        await LoginAsync(approver, "control-plane-operator@atlas.com", initialPassword, administratorPassword);
        var sellerMfa = await EnrollMfaAsync(seller);
        var approverMfa = await EnrollMfaAsync(approver);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var customerA = await CreateCustomerAsync(seller, "d6-export-a-" + suffix);
        var plan = await CreateModulePlanAsync(seller, "d6-export-" + suffix, "projects");
        var tenantA = await ProvisionAsync(seller, sellerMfa, "d6-export-a-" + suffix);
        var subscriptionA = await CreateSubscriptionAsync(seller, customerA.Id, tenantA.Id, plan, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30), "d6-export-sub-a-" + suffix);
        var customerB = await CreateCustomerAsync(seller, "d6-export-b-" + suffix);
        var tenantB = await ProvisionAsync(seller, sellerMfa, "d6-export-b-" + suffix);
        _ = await CreateSubscriptionAsync(seller, customerB.Id, tenantB.Id, plan, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30), "d6-export-sub-b-" + suffix);

        using var tenantAdminA = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var tenantAdminB = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdminA, tenantA.AdministratorEmail, tenantA.TemporaryPassword, administratorPassword);
        await LoginAsync(tenantAdminB, tenantB.AdministratorEmail, tenantB.TemporaryPassword, sellerPassword);
        var tenantMfa = await EnrollMfaAsync(tenantAdminA);
        using (var openApiResponse = await tenantAdminA.GetAsync("/openapi/v1.json"))
        {
            Ensure(openApiResponse, HttpStatusCode.OK, "Development OpenAPI was unavailable for Frontend handoff verification.");
            using var openApi = JsonDocument.Parse(await openApiResponse.Content.ReadAsStreamAsync());
            var paths = openApi.RootElement.GetProperty("paths");
            Assert.True(paths.GetProperty("/api/v1/admin/session").TryGetProperty("get", out _));
            Assert.True(paths.GetProperty("/api/v1/admin/tenants/{tenantId}/setup-readiness").TryGetProperty("get", out _));
            Assert.True(paths.GetProperty("/api/v1/platform/tenant-commercial/{tenantId}/exports").TryGetProperty("post", out _));
            Assert.True(paths.GetProperty("/api/v1/platform/tenant-commercial/{tenantId}/exports/{exportId}/download").TryGetProperty("get", out _));
            Assert.True(paths.GetProperty("/api/v1/auth/mfa/step-up").TryGetProperty("post", out _));
            Assert.True(openApi.RootElement.GetProperty("components").GetProperty("schemas").TryGetProperty("TenantDataExportJob", out _));
        }
        using var rolesResponse = await tenantAdminA.GetAsync($"/api/v1/tenants/{tenantA.Id:D}/roles");
        Ensure(rolesResponse, HttpStatusCode.OK, "Could not inspect tenant roles for export authorization proof.");
        using var roles = JsonDocument.Parse(await rolesResponse.Content.ReadAsStreamAsync());
        var administratorRoleId = roles.RootElement.EnumerateArray()
            .Single(role => role.GetProperty("code").GetString() == "company_administrator").GetProperty("id").GetGuid();
        using var employeeCreation = await SendAsync(tenantAdminA, HttpMethod.Post, $"/api/v1/tenants/{tenantA.Id:D}/users",
            new { name = "D6 Additional Administrator", emailPrefix = "d6admin" + suffix, roleIds = new[] { administratorRoleId } });
        Ensure(employeeCreation, HttpStatusCode.Created, "Could not create a second same-tenant administrator for export authorization proof.");
        using var employeeJson = JsonDocument.Parse(await employeeCreation.Content.ReadAsStreamAsync());
        var employeeEmail = employeeJson.RootElement.GetProperty("user").GetProperty("email").GetString()!;
        var employeePassword = employeeJson.RootElement.GetProperty("temporaryPassword").GetString()!;
        using var additionalAdministrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(additionalAdministrator, employeeEmail, employeePassword, administratorPassword);

        using var tenantContextResponse = await tenantAdminA.GetAsync("/api/v1/session/context");
        Ensure(tenantContextResponse, HttpStatusCode.OK, "Export fixture administrator could not read its authenticated tenant context.");
        using var tenantContext = JsonDocument.Parse(await tenantContextResponse.Content.ReadAsStreamAsync());
        var actorId = tenantContext.RootElement.GetProperty("identityId").GetGuid();
        var membershipId = tenantContext.RootElement.GetProperty("membershipId").GetGuid();
        var legalEntityId = tenantContext.RootElement.GetProperty("context").GetProperty("legalEntities")[0].GetProperty("id").GetGuid();
        var partyName = "D6 Export Party " + suffix;
        var party = await factory.Services.GetRequiredService<DirectoryService>().CreateAsync(new TenantId(tenantA.Id), actorId, membershipId,
            new CreatePartyRequest(PartyType.Organization, partyName, partyName, null, null, partyName, null, null, null, "EG", "ar-EG", [PartyRoleCode.Customer]),
            Guid.CreateVersion7(), null, false, "d6-export-party-" + suffix, CancellationToken.None);

        var key = "d6-export-" + suffix;
        var requestPath = $"/api/v1/platform/tenant-commercial/{tenantA.Id:D}/exports";
        using var request = await SendAsync(tenantAdminA, HttpMethod.Post, requestPath, new TenantDataExportRequest(key), tenantMfa, key);
        Ensure(request, HttpStatusCode.OK, "The authenticated tenant administrator could not request the owner-backed export.");
        var job = await request.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export request did not return its durable job record.");
        Assert.Equal(tenantA.Id, job.TenantId.Value);
        Assert.Equal(actorId, job.RequestedBy);
        Assert.Equal("Requested", job.Status);
        Assert.Null(job.FileId);
        Assert.Equal(0, job.Attempt);
        // Run only the test-owned tenant queue; this is the same consumer path used by Quartz.
        var exports = factory.Services.GetRequiredService<ITenantDataExportOrchestrator>();
        await exports.ProcessTenantPendingAsync(new TenantId(tenantA.Id));
        using (var processed = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}"))
        {
            Ensure(processed, HttpStatusCode.OK, "The queued export status was unavailable after processing.");
            job = await processed.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export status was empty.");
        }
        if (job.Status == "Failed")
        {
            Assert.Equal("export.file_storage_unavailable", job.FailureCode);
            Assert.Null(job.FileId);
            Assert.Equal(1, job.Attempt);
            using (var retry = await SendAsync(tenantAdminA, HttpMethod.Post, $"{requestPath}/{job.Id:D}/retry", new { }, tenantMfa))
            {
                Ensure(retry, HttpStatusCode.OK, "A same-key retry did not return its durable failed job state.");
                var retryJob = await retry.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export retry response was empty.");
                Assert.Equal(job.Id, retryJob.Id);
                Assert.Equal("Requested", retryJob.Status);
                Assert.Equal(1, retryJob.Attempt);
                await exports.ProcessTenantPendingAsync(new TenantId(tenantA.Id));
                using var retryStatus = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}");
                Ensure(retryStatus, HttpStatusCode.OK, "Export retry status was unavailable.");
                var retried = await retryStatus.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export retry status was empty.");
                Assert.Equal(2, retried.Attempt);
                Assert.Equal("export.file_storage_unavailable", retried.FailureCode);
            }
            using var persistedFailure = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}");
            Ensure(persistedFailure, HttpStatusCode.OK, "The file-storage failure was not persisted as an inspectable export state.");
            using var failureStatus = JsonDocument.Parse(await persistedFailure.Content.ReadAsStreamAsync());
            Assert.Equal("Failed", failureStatus.RootElement.GetProperty("status").GetString());
            using var unavailableDownload = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}/download");
            Assert.Equal(HttpStatusCode.NotFound, unavailableDownload.StatusCode);
            using var deniedFailure = await tenantAdminB.GetAsync($"{requestPath}/{job.Id:D}");
            Assert.Equal(HttpStatusCode.Forbidden, deniedFailure.StatusCode);
            await OffboardCustomerAsync(approver, customerA.Id, tenantA.Id, approverMfa);
            Assert.NotNull(await factory.Services.GetRequiredService<DirectoryService>().GetVisibleAsync(new TenantId(tenantA.Id), party.Id, null, CancellationToken.None));
            return;
        }
        Assert.Equal("Partial", job.Status);
        Assert.Contains(job.Coverage, item => item.DatasetCode == "directory.parties" && item.Status == "Included" && item.RecordCount > 0);
        Assert.Contains(job.Coverage, item => item.OwnerModule == "sales" && item.Status == "Unavailable");
        Assert.Contains(job.Coverage, item => item.DatasetCode == "sales.commercial_documents" && item.Status == "Included");

        using (var replay = await SendAsync(tenantAdminA, HttpMethod.Post, requestPath, new TenantDataExportRequest(key), tenantMfa, key))
        {
            Ensure(replay, HttpStatusCode.OK, "The same authorized export idempotency key could not be replayed.");
            var replayed = await replay.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export replay was empty.");
            Assert.Equal(job.Id, replayed.Id);
            Assert.Equal(job.Sha256, replayed.Sha256);
        }
        using (var status = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}"))
        {
            Ensure(status, HttpStatusCode.OK, "The export requester could not read the persisted job status.");
            var persisted = await status.Content.ReadFromJsonAsync<TenantDataExportJob>() ?? throw new InvalidOperationException("Export status was empty.");
            Assert.Equal(job.Id, persisted.Id);
            Assert.Equal(job.Status, persisted.Status);
        }
        using (var otherTenantStatus = await tenantAdminB.GetAsync($"{requestPath}/{job.Id:D}")) Assert.Equal(HttpStatusCode.Forbidden, otherTenantStatus.StatusCode);
        using (var otherTenantDownload = await tenantAdminB.GetAsync($"{requestPath}/{job.Id:D}/download")) Assert.Equal(HttpStatusCode.Forbidden, otherTenantDownload.StatusCode);
        using (var sameTenantStatus = await additionalAdministrator.GetAsync($"{requestPath}/{job.Id:D}"))
            Ensure(sameTenantStatus, HttpStatusCode.OK, "A second authorized same-tenant administrator could not read export status.");
        using (var sameTenantDownload = await additionalAdministrator.GetAsync($"{requestPath}/{job.Id:D}/download"))
            Ensure(sameTenantDownload, HttpStatusCode.OK, "A second authorized same-tenant administrator could not download the export.");

        var downloadPath = $"{requestPath}/{job.Id:D}/download";
        using (var download = await tenantAdminA.GetAsync(downloadPath))
        {
            Ensure(download, HttpStatusCode.OK, "The authorized requester could not download the generated private export.");
            Assert.Equal("application/zip", download.Content.Headers.ContentType?.MediaType);
            var archiveBytes = await download.Content.ReadAsByteArrayAsync();
            Assert.Equal(job.Sha256, Convert.ToHexStringLower(SHA256.HashData(archiveBytes)));
            using var archiveStream = new MemoryStream(archiveBytes, writable: false);
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false);
            Assert.NotNull(archive.GetEntry("datasets/catalog/catalog.product_master_history.jsonl"));
            var partyEntry = archive.GetEntry("datasets/directory/directory.parties.csv");
            Assert.NotNull(partyEntry);
            using var reader = new StreamReader(partyEntry!.Open(), Encoding.UTF8);
            var csv = await reader.ReadToEndAsync();
            Assert.Contains(partyName, csv, StringComparison.Ordinal);
            Assert.DoesNotContain("password_hash", csv, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("security_stamp", csv, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(tenantB.AdministratorEmail, csv, StringComparison.OrdinalIgnoreCase);
            var manifestEntry = archive.GetEntry("manifest.json");
            Assert.NotNull(manifestEntry);
            using var manifestStream = manifestEntry!.Open();
            using var manifest = await JsonDocument.ParseAsync(manifestStream);
            var directoryManifest = manifest.RootElement.GetProperty("datasets").EnumerateArray()
                .Single(item => item.GetProperty("datasetCode").GetString() == "directory.parties");
            Assert.Equal(job.Coverage.Single(item => item.DatasetCode == "directory.parties").RecordCount,
                directoryManifest.GetProperty("recordCount").GetInt64());
            Assert.Equal("Included", directoryManifest.GetProperty("status").GetString());
        }

        using (var ended = await SendAsync(approver, HttpMethod.Post, $"/api/v1/admin/subscriptions/{subscriptionA.Id:D}/end",
            new TransitionControlPlaneSubscriptionRequest(subscriptionA.Version, "D6 expired tenant export authorization proof")))
            Ensure(ended, HttpStatusCode.OK, "Could not end the current agreement for expiry proof.");
        using (var expiredOrdinaryApi = await additionalAdministrator.GetAsync("/api/v1/session/context"))
            Assert.True(expiredOrdinaryApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using (var expiredOrdinaryStatus = await additionalAdministrator.GetAsync($"{requestPath}/{job.Id:D}"))
            Assert.True(expiredOrdinaryStatus.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using (var expiredOrdinaryDownload = await additionalAdministrator.GetAsync(downloadPath))
            Assert.True(expiredOrdinaryDownload.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using (var expiredAdministratorApi = await tenantAdminA.GetAsync("/api/v1/session/context"))
            Assert.True(expiredAdministratorApi.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using (var expiredAdministratorStatus = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}"))
            Ensure(expiredAdministratorStatus, HttpStatusCode.OK, "The designated administrator lost limited export status access after expiry.");
        using (var expiredAdministratorDownload = await tenantAdminA.GetAsync(downloadPath))
            Ensure(expiredAdministratorDownload, HttpStatusCode.OK, "The designated administrator lost limited export download after expiry.");
        using (var expiredAdministratorRequest = await SendAsync(tenantAdminA, HttpMethod.Post, requestPath,
            new TenantDataExportRequest("d6-expired-" + suffix), tenantMfa, "d6-expired-" + suffix))
            Ensure(expiredAdministratorRequest, HttpStatusCode.OK, "The designated administrator lost limited export request access after expiry.");
        using (var block = await SendAsync(approver, HttpMethod.Put, $"/api/v1/admin/tenants/{tenantA.Id:D}/access-restriction",
            new { expectedVersion = 0, blocked = true, reason = "D6 export download hard-block revalidation" }, approverMfa))
        {
            Ensure(block, HttpStatusCode.OK, "The authorized operator could not apply the hard block for export-denial proof.");
            using var blockResult = JsonDocument.Parse(await block.Content.ReadAsStreamAsync());
            Assert.True(blockResult.RootElement.GetProperty("revokedWebSessions").GetInt32() > 0);
        }
        using (var blockedStatus = await tenantAdminA.GetAsync($"{requestPath}/{job.Id:D}")) Assert.True(blockedStatus.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        using (var blockedDownload = await tenantAdminA.GetAsync(downloadPath)) Assert.True(blockedDownload.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        await OffboardCustomerAsync(approver, customerA.Id, tenantA.Id, approverMfa);
        Assert.NotNull(await factory.Services.GetRequiredService<DirectoryService>().GetVisibleAsync(new TenantId(tenantA.Id), party.Id, null, CancellationToken.None));

        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var evidenceConnection = await dataSource.OpenConnectionAsync();
        await using var evidenceTransaction = await evidenceConnection.BeginTransactionAsync();
        await SetTenantContextAsync(evidenceConnection, evidenceTransaction, tenantA.Id);
        await using var evidence = new NpgsqlCommand("select status,requested_by,file_id,file_size,sha256,jsonb_array_length(coverage) from platform.tenant_data_export_job where tenant_id=$1 and id=$2", evidenceConnection, evidenceTransaction);
        evidence.Parameters.AddWithValue(tenantA.Id); evidence.Parameters.AddWithValue(job.Id);
        await using var evidenceReader = await evidence.ExecuteReaderAsync();
        Assert.True(await evidenceReader.ReadAsync());
        Assert.Equal("Partial", evidenceReader.GetString(0));
        Assert.Equal(actorId, evidenceReader.GetGuid(1));
        Assert.Equal(job.FileId, evidenceReader.GetGuid(2));
        Assert.True(evidenceReader.GetInt64(3) > 0);
        Assert.Equal(job.Sha256, evidenceReader.GetString(4));
        Assert.True(evidenceReader.GetInt32(5) > 2);
        await evidenceReader.DisposeAsync();
        await evidenceTransaction.CommitAsync();
        Assert.NotEqual(tenantA.Id, tenantB.Id);
    }

    private static async Task OffboardCustomerAsync(HttpClient operatorClient, Guid customerId, Guid tenantId, string mfaSecret)
    {
        using var profileResponse = await operatorClient.GetAsync($"/api/v1/admin/customers/{customerId:D}");
        Ensure(profileResponse, HttpStatusCode.OK, "Seller operator could not read the customer version for safe offboarding.");
        using var profile = JsonDocument.Parse(await profileResponse.Content.ReadAsStreamAsync());
        var version = profile.RootElement.GetProperty("customer").GetProperty("version").GetInt64();
        using var restrictionBefore = await operatorClient.GetAsync($"/api/v1/admin/tenants/{tenantId:D}/access-restriction");
        using var staleOffboarding = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/customers/{customerId:D}/offboarding",
            new ControlPlaneCustomerOffboardingRequest(version + 1, tenantId, "Reject stale customer version before revocation"), mfaSecret);
        Assert.Equal(HttpStatusCode.Conflict, staleOffboarding.StatusCode);
        using var restrictionAfter = await operatorClient.GetAsync($"/api/v1/admin/tenants/{tenantId:D}/access-restriction");
        Assert.Equal(restrictionBefore.StatusCode, restrictionAfter.StatusCode);
        Assert.Equal(await restrictionBefore.Content.ReadAsStringAsync(), await restrictionAfter.Content.ReadAsStringAsync());
        using var offboarding = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/customers/{customerId:D}/offboarding",
            new ControlPlaneCustomerOffboardingRequest(version, tenantId, "D-06 preserve all records and disable access"), mfaSecret);
        Ensure(offboarding, HttpStatusCode.OK, "Authorized seller could not complete safe non-destructive offboarding.");
        using var result = JsonDocument.Parse(await offboarding.Content.ReadAsStreamAsync());
        Assert.Equal("FormerCustomer", result.RootElement.GetProperty("customer").GetProperty("status").GetString());
        Assert.Equal("Blocked", result.RootElement.GetProperty("accessRestriction").GetProperty("status").GetString());
        Assert.True(result.RootElement.GetProperty("businessDataRetained").GetBoolean());
        Assert.True(result.RootElement.GetProperty("supportGrantsRevoked").GetBoolean());
        var reactivationVersion = result.RootElement.GetProperty("customer").GetProperty("version").GetInt64();
        using var replay = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/customers/{customerId:D}/offboarding",
            new ControlPlaneCustomerOffboardingRequest(version, tenantId, "D-06 preserve all records and disable access"), mfaSecret);
        Ensure(replay, HttpStatusCode.OK, "The same offboarding intent could not be replayed.");
        using var replayResult = JsonDocument.Parse(await replay.Content.ReadAsStreamAsync());
        Assert.Equal(reactivationVersion, replayResult.RootElement.GetProperty("customer").GetProperty("version").GetInt64());
        using var reactivated = await SendAsync(operatorClient, HttpMethod.Post, $"/api/v1/admin/customers/{customerId:D}/reactivate",
            new { expectedVersion = reactivationVersion }, mfaSecret);
        Ensure(reactivated, HttpStatusCode.OK, "Seller CRM reactivation did not preserve the original commercial record.");
        using var access = await operatorClient.GetAsync($"/api/v1/admin/tenants/{tenantId:D}/access-restriction");
        Ensure(access, HttpStatusCode.OK, "Reactivation could not reload the tenant's independent access restriction.");
        using var restriction = JsonDocument.Parse(await access.Content.ReadAsStreamAsync());
        Assert.Equal("Blocked", restriction.RootElement.GetProperty("status").GetString());
    }
}
