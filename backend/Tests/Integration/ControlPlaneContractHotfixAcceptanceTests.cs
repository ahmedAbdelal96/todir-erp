using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ControlPlaneContractHotfixAcceptanceTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task PlansDraftRecoveryCustomerProvisioningDurabilityAndCollectionsProjectionAreEnforced()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var defaultPassword = configuration["Seed:DefaultPassword"] ?? "TodirDev2026!";
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();

        const string workerEmail = "control-plane-operator@atlas.com";
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        await using (var conn = await dataSource.OpenConnectionAsync())
        await using (var cmd = new NpgsqlCommand("update platform.identity set mfa_enabled=false, mfa_secret_protected=null, security_stamp=gen_random_uuid() where lower(email)=$1", conn))
        {
            cmd.Parameters.AddWithValue(workerEmail);
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {

            await LoginAsync(client, workerEmail, defaultPassword);
            var mfaSecret = await EnrollMfaAsync(client);
            var suffix = Guid.NewGuid().ToString("N")[..8];

            // 1. Persistent commercial plan management: draft & inactive recovery + public isolation
            var draftCode = $"hotfix-draft-{suffix}";
            var inactiveCode = $"hotfix-inactive-{suffix}";
            var draftCreate = await PostJsonAsync(client, "/api/v1/admin/plans", new
            {
                code = draftCode,
                name = $"Draft Plan {suffix}",
                nameAr = $"باقة مسودة {suffix}",
                descriptionEn = "Draft desc",
                descriptionAr = "وصف مسودة",
                visibility = "Public",
                displayOrder = 910,
                active = true,
                price = 750m,
                currencyCode = "EGP",
                periodUnit = "Month",
                periodCount = 1,
                grants = new object[] { new { type = "Feature", key = "core_reports" }, new { type = "Limit", key = "users", limit = 7 } },
                expectedVersion = 0
            });
            Assert.Equal(HttpStatusCode.OK, draftCreate.StatusCode);
            using var draftJson = JsonDocument.Parse(await draftCreate.Content.ReadAsStreamAsync());
            var draftPlanId = draftJson.RootElement.GetProperty("id").GetGuid();
            var draftVersion = draftJson.RootElement.GetProperty("version").GetInt64();
            Assert.Equal(JsonValueKind.Null, draftJson.RootElement.GetProperty("publishedVersion").ValueKind);

            var inactiveCreate = await PostJsonAsync(client, "/api/v1/admin/plans", new
            {
                code = inactiveCode,
                name = $"Inactive Private {suffix}",
                visibility = "Private",
                displayOrder = 911,
                active = false,
                price = 999m,
                currencyCode = "EGP",
                periodUnit = "Month",
                periodCount = 1,
                grants = new object[] { new { type = "Limit", key = "users", limit = 5 } },
                expectedVersion = 0
            });
            Assert.Equal(HttpStatusCode.OK, inactiveCreate.StatusCode);

            using (var adminListRes = await client.GetAsync($"/api/v1/admin/plans?search={Uri.EscapeDataString(suffix)}&page=1&pageSize=20"))
            {
                Assert.Equal(HttpStatusCode.OK, adminListRes.StatusCode);
                using var adminListDoc = JsonDocument.Parse(await adminListRes.Content.ReadAsStreamAsync());
                var items = adminListDoc.RootElement.EnumerateArray().ToArray();
                var draftItem = items.Single(x => x.GetProperty("code").GetString() == draftCode);
                Assert.Equal(750m, draftItem.GetProperty("price").GetDecimal());
                Assert.Equal(2, draftItem.GetProperty("grants").GetArrayLength());
                Assert.Contains(items, x => x.GetProperty("code").GetString() == inactiveCode && !x.GetProperty("active").GetBoolean());
            }

            using (var publicListRes = await client.GetAsync("/api/v1/public/plans"))
            {
                Assert.Equal(HttpStatusCode.OK, publicListRes.StatusCode);
                using var pubDoc = JsonDocument.Parse(await publicListRes.Content.ReadAsStreamAsync());
                var pubNames = pubDoc.RootElement.EnumerateArray().Select(x => x.GetProperty("nameEn").GetString()).ToArray();
                Assert.DoesNotContain($"Draft Plan {suffix}", pubNames);
                Assert.DoesNotContain($"Inactive Private {suffix}", pubNames);
            }

            // Publish draft, then edit draft terms and verify immutable v1 snapshot vs editable draft
            var publishRes = await PostJsonAsync(client, $"/api/v1/admin/plans/{draftPlanId}/publish", new { expectedVersion = draftVersion });
            Assert.Equal(HttpStatusCode.OK, publishRes.StatusCode);
            var updateRes = await PutJsonAsync(client, $"/api/v1/admin/plans/{draftPlanId}", new
            {
                code = draftCode,
                name = $"Draft Plan Edited {suffix}",
                visibility = "Public",
                displayOrder = 910,
                active = true,
                price = 850m,
                currencyCode = "EGP",
                periodUnit = "Month",
                periodCount = 1,
                grants = new object[] { new { type = "Limit", key = "users", limit = 5 } },
                expectedVersion = draftVersion + 1
            });
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
            using (var singlePlanRes = await client.GetAsync($"/api/v1/admin/plans/{draftPlanId}"))
            {
                Assert.Equal(HttpStatusCode.OK, singlePlanRes.StatusCode);
                using var singleDoc = JsonDocument.Parse(await singlePlanRes.Content.ReadAsStreamAsync());
                Assert.Equal(850m, singleDoc.RootElement.GetProperty("price").GetDecimal());
                Assert.Equal(1, singleDoc.RootElement.GetProperty("publishedVersion").GetInt32());
            }
            using (var v1Res = await client.GetAsync($"/api/v1/admin/plans/{draftPlanId}/versions/1"))
            {
                Assert.Equal(HttpStatusCode.OK, v1Res.StatusCode);
                using var v1Doc = JsonDocument.Parse(await v1Res.Content.ReadAsStreamAsync());
                Assert.Equal(750m, v1Doc.RootElement.GetProperty("price").GetDecimal());
            }

            // 2. Durable customer provisioning relationship
            var custRes = await PostJsonAsync(client, "/api/v1/admin/customers", new
            {
                contactName = $"Hotfix Contact {suffix}",
                companyName = $"Hotfix Co {suffix}",
                email = $"hotfix.{suffix}@example.test",
                acquisitionSource = "Direct"
            });
            Assert.Equal(HttpStatusCode.Created, custRes.StatusCode);
            using var custDoc = JsonDocument.Parse(await custRes.Content.ReadAsStreamAsync());
            var customerId = custDoc.RootElement.GetProperty("id").GetGuid();

            await StepUpMfaAsync(client, mfaSecret);
            var provPayload = new
            {
                customerId,
                tenantSlug = $"hf-{suffix}",
                tenantName = $"Hotfix Co {suffix}",
                loginDomain = $"hf-{suffix}.todir.local",
                legalName = $"Hotfix Co {suffix}",
                countryCode = "EG",
                currencyCode = "EGP",
                timeZone = "Africa/Cairo",
                locale = "ar-EG",
                branchCode = "HQ",
                branchName = "Main Branch",
                administratorName = $"Hotfix Admin {suffix}",
                administratorEmailPrefix = "admin"
            };
            var provRes = await PostJsonAsync(client, "/api/v1/admin/provisioning", provPayload, $"hf-prov-{suffix}");
            Assert.Equal(HttpStatusCode.OK, provRes.StatusCode);
            using var provDoc = JsonDocument.Parse(await provRes.Content.ReadAsStreamAsync());
            var operationId = provDoc.RootElement.GetProperty("id").GetGuid();
            var tenantId = provDoc.RootElement.GetProperty("tenantId").GetGuid();
            Assert.Equal("Ready", provDoc.RootElement.GetProperty("status").GetString());
            Assert.Equal(customerId, provDoc.RootElement.GetProperty("customerId").GetGuid());
            Assert.False(string.IsNullOrWhiteSpace(provDoc.RootElement.GetProperty("temporaryPassword").GetString()));

            // Recover provisioning from Customer 360 BEFORE any trial or subscription exists (no credentials returned)
            using (var profileRes = await client.GetAsync($"/api/v1/admin/customers/{customerId}"))
            {
                Assert.Equal(HttpStatusCode.OK, profileRes.StatusCode);
                using var profileDoc = JsonDocument.Parse(await profileRes.Content.ReadAsStreamAsync());
                var provSummary = profileDoc.RootElement.GetProperty("provisioning");
                Assert.Equal(operationId, provSummary.GetProperty("operationId").GetGuid());
                Assert.Equal(tenantId, provSummary.GetProperty("tenantId").GetGuid());
                Assert.Equal("Ready", provSummary.GetProperty("status").GetString());
                Assert.False(provSummary.TryGetProperty("temporaryPassword", out _));
            }

            // Duplicate provisioning for the same customer with a different idempotency key must conflict
            var dupProvRes = await PostJsonAsync(client, "/api/v1/admin/provisioning", provPayload, $"hf-prov-dup-{suffix}");
            Assert.Equal(HttpStatusCode.Conflict, dupProvRes.StatusCode);

            // 3. Commercial collections projection: aggregate PartiallyPaid + next unpaid installment date
            var startsAt = DateTimeOffset.UtcNow.AddDays(-1);
            var validUntil = DateTimeOffset.UtcNow.AddDays(60);
            var subRes = await PostJsonAsync(client, "/api/v1/admin/subscriptions", new
            {
                customerId,
                tenantId,
                planId = draftPlanId,
                planVersion = 1,
                startsAt,
                validUntil,
                agreedAmount = 1500m,
                currencyCode = "EGP",
                periodUnit = "Month",
                periodCount = 1,
                idempotencyKey = $"hf-sub-{suffix}"
            });
            Assert.Equal(HttpStatusCode.OK, subRes.StatusCode);
            using var subDoc = JsonDocument.Parse(await subRes.Content.ReadAsStreamAsync());
            var subscriptionId = subDoc.RootElement.GetProperty("id").GetGuid();

            var due1 = DateTimeOffset.UtcNow.AddDays(10);
            var due2 = DateTimeOffset.UtcNow.AddDays(30);
            var schedRes = await PostJsonAsync(client, $"/api/v1/admin/subscriptions/{subscriptionId}/installments", new
            {
                installments = new[]
                {
                    new { dueAt = due1, amount = 1000m },
                    new { dueAt = due2, amount = 500m }
                }
            });
            Assert.Equal(HttpStatusCode.OK, schedRes.StatusCode);
            using var schedDoc = JsonDocument.Parse(await schedRes.Content.ReadAsStreamAsync());
            var instIds = schedDoc.RootElement.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToArray();

            var rcpt1Res = await PostJsonAsync(client, $"/api/v1/admin/subscriptions/{subscriptionId}/receipts", new
            {
                amount = 1000m,
                currencyCode = "EGP",
                receivedAt = DateTimeOffset.UtcNow,
                paymentMethod = "BankTransfer",
                reference = $"HF-R1-{suffix}",
                allocations = new[] { new { installmentId = instIds[0], amount = 1000m } },
                idempotencyKey = $"hf-rcpt1-{suffix}"
            });
            Assert.Equal(HttpStatusCode.OK, rcpt1Res.StatusCode);

            using (var colPartialRes = await client.GetAsync("/api/v1/admin/collections?status=PartiallyPaid&page=1&pageSize=100"))
            {
                Assert.Equal(HttpStatusCode.OK, colPartialRes.StatusCode);
                using var colDoc = JsonDocument.Parse(await colPartialRes.Content.ReadAsStreamAsync());
                var row = colDoc.RootElement.EnumerateArray().Single(x => x.GetProperty("subscriptionId").GetGuid() == subscriptionId);
                Assert.Equal("PartiallyPaid", row.GetProperty("status").GetString());
                Assert.Equal(1000m, row.GetProperty("collectedAmount").GetDecimal());
                Assert.Equal(500m, row.GetProperty("outstandingAmount").GetDecimal());
                var returnedDue = row.GetProperty("dueAt").GetDateTimeOffset();
                Assert.True(Math.Abs((returnedDue - due2).TotalSeconds) < 2, $"Expected next unpaid dueAt {due2:O}, got {returnedDue:O}");
            }

            // Settle remaining 500 EGP -> Paid with null dueAt
            var rcpt2Res = await PostJsonAsync(client, $"/api/v1/admin/subscriptions/{subscriptionId}/receipts", new
            {
                amount = 500m,
                currencyCode = "EGP",
                receivedAt = DateTimeOffset.UtcNow,
                paymentMethod = "Cash",
                reference = $"HF-R2-{suffix}",
                allocations = new[] { new { installmentId = instIds[1], amount = 500m } },
                idempotencyKey = $"hf-rcpt2-{suffix}"
            });
            Assert.Equal(HttpStatusCode.OK, rcpt2Res.StatusCode);

            using (var colPaidRes = await client.GetAsync("/api/v1/admin/collections?status=Paid&page=1&pageSize=100"))
            {
                Assert.Equal(HttpStatusCode.OK, colPaidRes.StatusCode);
                using var colPaidDoc = JsonDocument.Parse(await colPaidRes.Content.ReadAsStreamAsync());
                var row = colPaidDoc.RootElement.EnumerateArray().Single(x => x.GetProperty("subscriptionId").GetGuid() == subscriptionId);
                Assert.Equal("Paid", row.GetProperty("status").GetString());
                Assert.Equal(1500m, row.GetProperty("collectedAmount").GetDecimal());
                Assert.Equal(0m, row.GetProperty("outstandingAmount").GetDecimal());
                Assert.Equal(JsonValueKind.Null, row.GetProperty("dueAt").ValueKind);
            }
        }
        finally
        {
            await using var conn = await dataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand("update platform.identity set mfa_enabled=false, mfa_secret_protected=null, security_stamp=gen_random_uuid() where lower(email)=$1", conn);
            cmd.Parameters.AddWithValue(workerEmail);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static WebApplicationFactory<Program> CreateFactory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "backend", "Api")))
        {
            dir = dir.Parent;
        }
        var apiRoot = Path.Combine((dir ?? throw new DirectoryNotFoundException("Repository root not found")).FullName, "backend", "Api");
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseContentRoot(apiRoot);
        });
    }

    private static async Task<string> GetCsrfAsync(HttpClient client)
    {
        using var res = await client.GetAsync("/api/v1/auth/csrf");
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync());
        return doc.RootElement.GetProperty("token").GetString()!;
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var csrf = await GetCsrfAsync(client);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        using var res = await client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync());
        var state = doc.RootElement.TryGetProperty("state", out var stateEl) ? stateEl.GetString() : null;
        if (state == "Authenticated") return;
        if (state == "ChangePassword")
        {
            var token = doc.RootElement.GetProperty("challengeToken").GetString()!;
            var changeCsrf = await GetCsrfAsync(client);
            using var changeReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/password/initial")
            {
                Content = JsonContent.Create(new { challengeToken = token, newPassword = password })
            };
            changeReq.Headers.Add("X-CSRF-TOKEN", changeCsrf);
            using var changeRes = await client.SendAsync(changeReq);
            changeRes.EnsureSuccessStatusCode();
            return;
        }
        throw new InvalidOperationException($"Unexpected login state '{state}': {doc.RootElement.GetRawText()}");
    }

    private static async Task<string> EnrollMfaAsync(HttpClient client)
    {
        var csrf = await GetCsrfAsync(client);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/mfa/enroll");
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        using var res = await client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync());
        var token = doc.RootElement.GetProperty("enrollmentToken").GetString()!;
        var secret = doc.RootElement.GetProperty("secretBase32").GetString()!;
        var confirmCsrf = await GetCsrfAsync(client);
        using var confirmReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/mfa/confirm")
        {
            Content = JsonContent.Create(new { enrollmentToken = token, code = GenerateTotp(secret) })
        };
        confirmReq.Headers.Add("X-CSRF-TOKEN", confirmCsrf);
        using var confirmRes = await client.SendAsync(confirmReq);
        confirmRes.EnsureSuccessStatusCode();
        return secret;
    }

    private static async Task StepUpMfaAsync(HttpClient client, string secret)
    {
        var csrf = await GetCsrfAsync(client);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/mfa/step-up")
        {
            Content = JsonContent.Create(new { code = GenerateTotp(secret) })
        };
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        using var res = await client.SendAsync(req);
        res.EnsureSuccessStatusCode();
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string url, object body, string? idempotencyKey = null)
    {
        var csrf = await GetCsrfAsync(client);
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: WebJson) };
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        if (!string.IsNullOrWhiteSpace(idempotencyKey)) req.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(req);
    }

    private static async Task<HttpResponseMessage> PutJsonAsync(HttpClient client, string url, object body)
    {
        var csrf = await GetCsrfAsync(client);
        var req = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body, options: WebJson) };
        req.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(req);
    }

    private static string GenerateTotp(string base32Secret)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = base32Secret.Trim().TrimEnd('=').ToUpperInvariant();
        var bytes = new List<byte>();
        int bits = 0, value = 0;
        foreach (var ch in cleaned)
        {
            var idx = alphabet.IndexOf(ch);
            if (idx < 0) continue;
            value = (value << 5) | idx;
            bits += 5;
            if (bits >= 8) { bytes.Add((byte)((value >> (bits - 8)) & 0xff)); bits -= 8; }
        }
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);
#pragma warning disable CA5350 // RFC 6238 TOTP requires HMAC-SHA1
        using var hmac = new HMACSHA1(bytes.ToArray());
#pragma warning restore CA5350
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
