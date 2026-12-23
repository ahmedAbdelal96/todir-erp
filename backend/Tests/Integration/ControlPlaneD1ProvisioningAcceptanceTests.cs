using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.ControlPlane;
using Core.Entitlements;
using Core.Hosting;
using Core.Identity;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ControlPlaneD1ProvisioningAcceptanceTests
{
    private static readonly Guid AtlasTenantId = Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b");

    [Fact]
    public async Task D01ProvisioningRecoversIdentityOwnerFailureAndPreservesTenantIsolation()
    {
        var failure = new FailOnceInitialAdministratorCreation();
        using var factory = CreateFactory(failure);
        var initialPassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? factory.Services.GetRequiredService<IConfiguration>()["Seed:DefaultPassword"]
            ?? throw new InvalidOperationException("The authorized scoped Development Control Plane seed credential is unavailable in process configuration.");
        using var seller = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginOperatorAsync(seller, initialPassword);
        var operatorMfa = await EnrollMfaAsync(seller);

        var tenantBBaseline = await ReadSetupReadinessAsync(seller, AtlasTenantId);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var domain = $"d1-{suffix}.test";
        var key = $"d1-provision:{suffix}";
        var request = new ControlPlaneProvisioningRequest($"d1-{suffix}", $"D1 Acceptance {suffix}", domain,
            $"D1 Acceptance {suffix} LLC", "EG", "EGP", "Africa/Cairo", "ar-EG", "HQ", "المقر الرئيسي",
            "D1 Company Administrator", "administrator");

        using (var stepUp = await SendAsync(seller, HttpMethod.Post, "/api/v1/auth/mfa/step-up", new { code = Totp(operatorMfa, DateTimeOffset.UtcNow) }))
            Assert.Equal(HttpStatusCode.NoContent, stepUp.StatusCode);
        var firstConcurrentProvisioning = SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, key);
        await failure.WaitUntilInjectedAsync().WaitAsync(TimeSpan.FromSeconds(20));
        using var concurrentProvisioning = await SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, key);
        failure.Release();
        using var failed = await firstConcurrentProvisioning;
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, concurrentProvisioning.StatusCode);
        using var failedBody = JsonDocument.Parse(await failed.Content.ReadAsStreamAsync());
        var operationId = failedBody.RootElement.GetProperty("operationId").GetGuid();
        using var concurrentBody = JsonDocument.Parse(await concurrentProvisioning.Content.ReadAsStreamAsync());
        Assert.Equal(operationId, concurrentBody.RootElement.GetProperty("id").GetGuid());
        using var status = await seller.GetAsync($"/api/v1/admin/provisioning/{operationId:D}");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using var statusJson = JsonDocument.Parse(await status.Content.ReadAsStreamAsync());
        Assert.Equal("FailedRecoverable", statusJson.RootElement.GetProperty("status").GetString());
        Assert.False(statusJson.RootElement.TryGetProperty("temporaryPassword", out var unavailablePassword) && unavailablePassword.ValueKind == JsonValueKind.String);
        var steps = statusJson.RootElement.GetProperty("steps").EnumerateArray().ToArray();
        Assert.Contains(steps, step => step.GetProperty("key").GetString() == "TenantOrganization" && step.GetProperty("status").GetString() == "Complete");
        Assert.Contains(steps, step => step.GetProperty("key").GetString() == "InitialAdministrator" && step.GetProperty("status").GetString() == "FailedRecoverable");
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        var partialFacts = await ReadProvisioningFactsAsync(dataSource, statusJson.RootElement.GetProperty("tenantId").GetGuid());
        Assert.Equal("Provisioning", partialFacts.TenantStatus);
        Assert.Equal("CommercialManaged", partialFacts.ModuleEntitlementMode);
        Assert.Equal("[]", partialFacts.LegacyModuleIds);
        Assert.Equal(1, partialFacts.LegalEntityCount);
        Assert.Equal(1, partialFacts.BranchCount);
        Assert.Equal(0, partialFacts.AdministratorCount);

        using var anonymousReset = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using (var deniedReset = await SendAsync(anonymousReset, HttpMethod.Post, $"/api/v1/admin/provisioning/{operationId:D}/administrator/credential-reset", new { }))
            Assert.Equal(HttpStatusCode.Unauthorized, deniedReset.StatusCode);

        using var retry = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/provisioning/{operationId:D}/retry", new { }, operatorMfa);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        using var retryJson = JsonDocument.Parse(await retry.Content.ReadAsStreamAsync());
        Assert.Equal("Ready", retryJson.RootElement.GetProperty("status").GetString());
        var tenantId = retryJson.RootElement.GetProperty("tenantId").GetGuid();
        var entityId = retryJson.RootElement.GetProperty("legalEntityId").GetGuid();
        var branchId = retryJson.RootElement.GetProperty("branchId").GetGuid();

        using var recovery = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/provisioning/{operationId:D}/administrator/credential-reset", new { }, operatorMfa);
        Assert.Equal(HttpStatusCode.OK, recovery.StatusCode);
        using var recoveryJson = JsonDocument.Parse(await recovery.Content.ReadAsStreamAsync());
        var recoveredPassword = recoveryJson.RootElement.GetProperty("temporaryPassword").GetString();
        Assert.False(string.IsNullOrWhiteSpace(recoveredPassword));

        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginTenantAdministratorAsync(administrator, $"administrator@{domain}", recoveredPassword!);
        using var context = await administrator.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.OK, context.StatusCode);
        using var contextJson = JsonDocument.Parse(await context.Content.ReadAsStreamAsync());
        Assert.Equal(tenantId, contextJson.RootElement.GetProperty("tenantId").GetGuid());
        var organization = contextJson.RootElement.GetProperty("context");
        Assert.Contains(organization.GetProperty("legalEntities").EnumerateArray(), entity => entity.GetProperty("id").GetGuid() == entityId);
        Assert.Contains(organization.GetProperty("branches").EnumerateArray(), branch => branch.GetProperty("id").GetGuid() == branchId && branch.GetProperty("legalEntityId").GetGuid() == entityId);

        using (var uncontractedSales = await administrator.GetAsync($"/api/v1/sales/legal-entities/{entityId:D}/quotations?page=1&pageSize=1"))
            Assert.Equal(HttpStatusCode.Forbidden, uncontractedSales.StatusCode);

        using var readiness = await seller.GetAsync($"/api/v1/admin/tenants/{tenantId:D}/setup-readiness");
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);
        using var readinessJson = JsonDocument.Parse(await readiness.Content.ReadAsStreamAsync());
        var readinessRoot = readinessJson.RootElement;
        Assert.Equal("Active", readinessRoot.GetProperty("tenant").GetProperty("status").GetString());
        Assert.Equal(1, readinessRoot.GetProperty("legalEntityCount").GetInt32());
        Assert.Equal(1, readinessRoot.GetProperty("branchCount").GetInt32());
        Assert.Equal("RequiredComplete", readinessRoot.GetProperty("setupReadiness").GetProperty("company").GetProperty("status").GetString());
        Assert.Equal("RequiredComplete", readinessRoot.GetProperty("setupReadiness").GetProperty("identityMembership").GetProperty("status").GetString());
        Assert.Equal("RequiredComplete", readinessRoot.GetProperty("setupReadiness").GetProperty("identity").GetProperty("status").GetString());
        Assert.Equal(1, readinessRoot.GetProperty("setupReadiness").GetProperty("identity").GetProperty("credentialReadyAdministratorCount").GetInt32());
        Assert.Equal("Optional", readinessRoot.GetProperty("setupReadiness").GetProperty("numbering").GetProperty("status").GetString());
        Assert.Equal("Optional", readinessRoot.GetProperty("setupReadiness").GetProperty("ledger")[0].GetProperty("status").GetString());
        var foundations = readinessRoot.GetProperty("moduleInstances").EnumerateArray().ToArray();
        Assert.Contains(foundations, module => module.GetProperty("moduleId").GetString() == "platform-kernel" && module.GetProperty("status").GetString() == "Active");
        Assert.Equal(foundations.Length, foundations.Select(module => (module.GetProperty("moduleId").GetString(), module.GetProperty("scopeType").GetString(), module.GetProperty("scopeId").ToString())).Distinct().Count());
        var expectedFoundationIds = factory.Services.GetRequiredService<IModuleRegistry>().GetAll()
            .Where(module => module.Id == "platform-kernel" || module.Layer == "L1" && module.Type == "foundation" && !module.Purchasable)
            .Select(module => module.Id).Order(StringComparer.Ordinal).ToArray();
        var actualFoundationIds = foundations.Select(module => module.GetProperty("moduleId").GetString()!)
            .Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(expectedFoundationIds, actualFoundationIds);
        var readyFacts = await ReadProvisioningFactsAsync(dataSource, tenantId);
        Assert.Equal("Active", readyFacts.TenantStatus);
        Assert.Equal("CommercialManaged", readyFacts.ModuleEntitlementMode);
        Assert.Equal("[]", readyFacts.LegacyModuleIds);
        Assert.Equal(1, readyFacts.LegalEntityCount);
        Assert.Equal(1, readyFacts.BranchCount);
        Assert.Equal(1, readyFacts.AdministratorCount);
        Assert.Equal("EGP", readyFacts.CurrencyCode);
        Assert.Equal("Africa/Cairo", readyFacts.TimeZone);
        Assert.Equal("ar-EG", readyFacts.Locale);

        using (var rolesResponse = await administrator.GetAsync($"/api/v1/tenants/{tenantId:D}/roles"))
        {
            Assert.Equal(HttpStatusCode.OK, rolesResponse.StatusCode);
            using var rolesJson = JsonDocument.Parse(await rolesResponse.Content.ReadAsStreamAsync());
            Assert.Contains(rolesJson.RootElement.EnumerateArray(), role => role.GetProperty("code").GetString() == "company_administrator");
            Assert.Contains(rolesJson.RootElement.EnumerateArray(), role => role.GetProperty("code").GetString() == "office");
        }

        using var secondRecovery = await SendAsync(seller, HttpMethod.Post, $"/api/v1/admin/provisioning/{operationId:D}/administrator/credential-reset", new { }, operatorMfa);
        Assert.Equal(HttpStatusCode.OK, secondRecovery.StatusCode);
        using var revokedSession = await administrator.GetAsync("/api/v1/session/context");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedSession.StatusCode);

        using var replayOne = await SendAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, operatorMfa, key);
        using var replayTwo = await SendAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, operatorMfa, key);
        Assert.Equal(HttpStatusCode.OK, replayOne.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replayTwo.StatusCode);
        using var replayOneJson = JsonDocument.Parse(await replayOne.Content.ReadAsStreamAsync());
        using var replayTwoJson = JsonDocument.Parse(await replayTwo.Content.ReadAsStreamAsync());
        Assert.Equal(operationId, replayOneJson.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(operationId, replayTwoJson.RootElement.GetProperty("id").GetGuid());
        Assert.False(replayOneJson.RootElement.TryGetProperty("temporaryPassword", out var replayPassword) && replayPassword.ValueKind == JsonValueKind.String);

        var concurrentExact = await Task.WhenAll(
            SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, key),
            SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request, key));
        try
        {
            Assert.All(concurrentExact, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            var concurrentIds = new List<Guid>();
            foreach (var response in concurrentExact)
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
                concurrentIds.Add(body.RootElement.GetProperty("id").GetGuid());
                Assert.Equal(tenantId, body.RootElement.GetProperty("tenantId").GetGuid());
            }
            Assert.All(concurrentIds, id => Assert.Equal(operationId, id));
        }
        finally { foreach (var response in concurrentExact) response.Dispose(); }

        var concurrentConflict = await Task.WhenAll(
            SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request with { TenantName = request.TenantName + " Conflict A" }, key),
            SendWithoutMfaAsync(seller, HttpMethod.Post, "/api/v1/admin/provisioning", request with { TenantName = request.TenantName + " Conflict B" }, key));
        try { Assert.All(concurrentConflict, response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode)); }
        finally { foreach (var response in concurrentConflict) response.Dispose(); }

        var tenantAAfter = await ReadSetupReadinessAsync(seller, tenantId);
        Assert.Equal(tenantId, tenantAAfter.GetProperty("tenant").GetProperty("tenantId").GetGuid());
        var tenantBAfter = await ReadSetupReadinessAsync(seller, AtlasTenantId);
        Assert.Equal(tenantBBaseline.GetProperty("tenant").GetProperty("tenantId").GetGuid(), tenantBAfter.GetProperty("tenant").GetProperty("tenantId").GetGuid());
        Assert.Equal(tenantBBaseline.GetProperty("tenant").GetProperty("status").GetString(), tenantBAfter.GetProperty("tenant").GetProperty("status").GetString());
        Assert.Equal(tenantBBaseline.GetProperty("legalEntityCount").GetInt32(), tenantBAfter.GetProperty("legalEntityCount").GetInt32());
        Assert.Equal(tenantBBaseline.GetProperty("branchCount").GetInt32(), tenantBAfter.GetProperty("branchCount").GetInt32());
        Assert.Equal(tenantBBaseline.GetProperty("moduleInstances").GetArrayLength(), tenantBAfter.GetProperty("moduleInstances").GetArrayLength());

        Assert.True(failure.FailedOnce, "The test-only Identity owner boundary did not inject its controlled one-time failure.");
    }

    private static WebApplicationFactory<Program> CreateFactory(FailOnceInitialAdministratorCreation failure) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
        builder.UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", DevelopmentEntitlementSigning.SigningKey);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUserAccountAdminStore>();
            services.AddSingleton<IUserAccountAdminStore>(provider =>
            {
                var dataSource = provider.GetRequiredService<NpgsqlDataSource>();
                var inner = new NpgsqlUserAccountAdminStore(dataSource, provider.GetRequiredService<IAuditWriter>(),
                    provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IEntitlementVerifier>());
                var proxy = DispatchProxy.Create<IUserAccountAdminStore, FailOnceUserAccountAdminStoreProxy>();
                ((FailOnceUserAccountAdminStoreProxy)(object)proxy).Initialize(inner, failure);
                return proxy;
            });
        });
    });

    private static async Task<JsonElement> ReadSetupReadinessAsync(HttpClient client, Guid tenantId)
    {
        using var response = await client.GetAsync($"/api/v1/admin/tenants/{tenantId:D}/setup-readiness");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return document.RootElement.Clone();
    }

    private static async Task<ProvisioningFacts> ReadProvisioningFactsAsync(NpgsqlDataSource dataSource, Guid tenantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        const string sql = """
            select t.status,
                   t.module_entitlement_mode,
                   t.legacy_module_ids::text,
                   (select count(*)::int from platform.legal_entity le where le.tenant_id=t.id),
                   (select count(*)::int from platform.branch b where b.tenant_id=t.id),
                   (select count(*)::int from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id where i.tenant_id=t.id and i.login_prefix='administrator' and m.status='Active'),
                   (select le.base_currency_code from platform.legal_entity le where le.tenant_id=t.id order by le.id limit 1),
                   (select le.timezone from platform.legal_entity le where le.tenant_id=t.id order by le.id limit 1),
                   (select le.locale from platform.legal_entity le where le.tenant_id=t.id order by le.id limit 1)
            from platform.tenant t where t.id=$1
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow);
        Assert.True(await reader.ReadAsync(), "The owner-scoped Platform tenant row was not persisted.");
        var result = new ProvisioningFacts(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetString(8));
        await reader.DisposeAsync();
        await transaction.CommitAsync();
        return result;
    }

    private static async Task LoginOperatorAsync(HttpClient client, string initialPassword)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email = "control-plane-worker-acceptance@atlas.com", password = initialPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        if (body.RootElement.GetProperty("state").GetString() != "ChangePassword") return;
        using var change = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/password/initial", new
        {
            challengeToken = body.RootElement.GetProperty("challengeToken").GetString(),
            newPassword = $"D1-Operator-{Guid.NewGuid():N}-Abc123!"
        });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
    }

    private static async Task LoginTenantAdministratorAsync(HttpClient client, string email, string temporaryPassword)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email, password = temporaryPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        if (body.RootElement.GetProperty("state").GetString() != "ChangePassword") return;
        using var change = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/password/initial", new
        {
            challengeToken = body.RootElement.GetProperty("challengeToken").GetString(),
            newPassword = $"D1-Tenant-{Guid.NewGuid():N}-Abc123!"
        });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
    }

    private static async Task<string> EnrollMfaAsync(HttpClient client)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/enroll", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        var token = body.RootElement.GetProperty("enrollmentToken").GetString()!;
        var secret = body.RootElement.GetProperty("secretBase32").GetString()!;
        using var confirm = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/confirm", new { enrollmentToken = token, code = Totp(secret, DateTimeOffset.UtcNow) });
        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        return secret;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, string? mfaSecret = null, string? idempotencyKey = null)
    {
        if (mfaSecret is not null)
        {
            using var step = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/mfa/step-up", new { code = Totp(mfaSecret, DateTimeOffset.UtcNow) });
            Assert.Equal(HttpStatusCode.NoContent, step.StatusCode);
        }
        return await SendCoreAsync(client, method, path, body, idempotencyKey);
    }

    private static Task<HttpResponseMessage> SendWithoutMfaAsync(HttpClient client, HttpMethod method, string path, object body, string idempotencyKey) =>
        SendCoreAsync(client, method, path, body, idempotencyKey);

    private static async Task<HttpResponseMessage> SendCoreAsync(HttpClient client, HttpMethod method, string path, object? body, string? idempotencyKey)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStreamAsync());
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "RFC 6238 TOTP uses HMAC-SHA1 for compatibility with the existing MFA owner contract.")]
    private static string Totp(string secret, DateTimeOffset now)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = new StringBuilder();
        foreach (var character in secret.TrimEnd('=')) bits.Append(Convert.ToString(alphabet.IndexOf(character), 2).PadLeft(5, '0'));
        var key = new byte[bits.Length / 8];
        for (var index = 0; index < key.Length; index++) key[index] = Convert.ToByte(bits.ToString(index * 8, 8), 2);
        var counter = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(now.ToUnixTimeSeconds() / 30));
        var digest = HMACSHA1.HashData(key, counter);
        var offset = digest[^1] & 0x0f;
        var binary = ((digest[offset] & 0x7f) << 24) | (digest[offset + 1] << 16) | (digest[offset + 2] << 8) | digest[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record ProvisioningFacts(string TenantStatus, string ModuleEntitlementMode, string LegacyModuleIds, int LegalEntityCount, int BranchCount, int AdministratorCount, string? CurrencyCode, string? TimeZone, string? Locale);
}

public sealed class FailOnceInitialAdministratorCreation
{
    private int remainingFailures = 1;
    private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool FailedOnce => Volatile.Read(ref remainingFailures) == 0;
    public bool TryFail() => Interlocked.Exchange(ref remainingFailures, 0) == 1;
    public Task WaitUntilInjectedAsync() => entered.Task;
    public void Release() => release.TrySetResult();
    public async Task<CreatedUserAccount> FailAtOwnerBoundaryAsync()
    {
        entered.TrySetResult();
        await release.Task;
        throw new InvalidOperationException("test.injected_initial_administrator_owner_failure");
    }
}

public class FailOnceUserAccountAdminStoreProxy : DispatchProxy
{
    private IUserAccountAdminStore? inner;
    private FailOnceInitialAdministratorCreation? failure;

    public void Initialize(IUserAccountAdminStore store, FailOnceInitialAdministratorCreation injectedFailure)
    {
        inner = store;
        failure = injectedFailure;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null || inner is null || failure is null) throw new InvalidOperationException("test.identity_proxy_uninitialized");
        if (targetMethod.Name == nameof(IUserAccountAdminStore.CreateInitialAdministratorAsync) && failure.TryFail())
            return failure.FailAtOwnerBoundaryAsync();
        try { return targetMethod.Invoke(inner, args); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
