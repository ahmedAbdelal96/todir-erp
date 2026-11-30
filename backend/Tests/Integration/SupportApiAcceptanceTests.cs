using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class SupportApiAcceptanceTests : DatabaseIntegrationTestBase
{
    [Fact]
    public async Task AuthenticatedSupportWorkflowPersistsLifecycleHistoryAndRejectsUnauthorizedAccess()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the support API acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the support API acceptance gate.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var idempotencyKey = $"support-api-acceptance-{Guid.CreateVersion7():N}";
        Guid? caseId = null;

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        using var officeClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });

        try
        {
            await LoginAsync(adminClient, "admin@atlas.com", "TodirDev2026!");
            await LoginAsync(officeClient, "office@atlas.com", "TodirDev2026!");
            Assert.Equal(HttpStatusCode.Forbidden, (await officeClient.GetAsync("/api/v1/support/cases")).StatusCode);

            var initialListResponse = await adminClient.GetAsync("/api/v1/support/cases");
            var initialListBody = await initialListResponse.Content.ReadAsStringAsync();
            Assert.True(initialListResponse.IsSuccessStatusCode, $"Support list failed with {(int)initialListResponse.StatusCode}: {initialListBody}");
            var initialList = JsonSerializer.Deserialize<JsonElement>(initialListBody);
            Assert.True(initialList.GetArrayLength() >= 5);

            var create = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId,
                CustomerPartyId = (Guid?)tenant.CustomerPartyId,
                RequesterContactId = (Guid?)null,
                Subject = "Support API acceptance case",
                Description = "Initial customer report for lifecycle acceptance.",
                Channel = "Manual",
                Priority = "High",
                Severity = "Normal"
            }, ("Idempotency-Key", idempotencyKey));
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var created = await create.Content.ReadFromJsonAsync<JsonElement>();
            caseId = created.GetProperty("case").GetProperty("id").GetGuid();
            Assert.Equal("Open", created.GetProperty("case").GetProperty("status").GetString());

            var replay = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId,
                CustomerPartyId = (Guid?)tenant.CustomerPartyId,
                RequesterContactId = (Guid?)null,
                Subject = "Different text must not create a second case",
                Description = "The original idempotent result is authoritative.",
                Channel = "Manual",
                Priority = "Normal",
                Severity = "Normal"
            }, ("Idempotency-Key", idempotencyKey));
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal(caseId.Value, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid());

            var assignment = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/assignment", new { AgentId = (Guid?)tenant.AdminIdentityId, Reason = "Assigned for acceptance" });
            Assert.Equal(HttpStatusCode.OK, assignment.StatusCode);
            Assert.Equal("InProgress", (await assignment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

            var reply = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/reply", new { Text = "Customer-facing progress update." }, ("Idempotency-Key", $"reply-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
            var note = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/internal-notes", new { Text = "Internal investigation note." }, ("Idempotency-Key", $"note-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, note.StatusCode);

            foreach (var transition in new[] { ("Waiting", "Awaiting customer evidence"), ("Resolved", "Resolution supplied"), ("Closed", "Customer confirmed closure") })
            {
                var response = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/status", new { Status = transition.Item1, Reason = transition.Item2 });
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(transition.Item1, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            }

            var followUp = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/reply", new { Text = "Customer follow-up after closure." }, ("Idempotency-Key", $"follow-up-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, followUp.StatusCode);
            var details = await adminClient.GetFromJsonAsync<JsonElement>($"/api/v1/support/cases/{caseId}");
            Assert.Equal("Open", details.GetProperty("case").GetProperty("status").GetString());
            Assert.Equal(4, details.GetProperty("messages").GetArrayLength());
            Assert.Contains(details.GetProperty("messages").EnumerateArray(), message => message.GetProperty("visibility").GetString() == "Internal");

            var facts = await ReadPersistedFactsAsync(adminConnectionString, tenant.TenantId, caseId.Value);
            Assert.Equal(1, facts.AssignmentCount);
            Assert.Equal(6, facts.StateHistoryCount);
            Assert.Equal("Open", facts.Status);
        }
        finally
        {
            if (caseId is { } createdCase)
                await DeleteCaseAsync(adminConnectionString, tenant.TenantId, createdCase);
        }
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body, params (string Name, string Value)[] headers)
    {
        var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<CsrfResponse>();
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        foreach (var header in headers) request.Headers.Add(header.Name, header.Value);
        return await client.SendAsync(request);
    }

    private static async Task<(Guid TenantId, Guid LegalEntityId, Guid CustomerPartyId, Guid AdminIdentityId)> ReadTenantFactsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select t.id, le.id, p.id, i.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id join platform.identity i on i.tenant_id=t.id and i.login_prefix='admin' where t.slug='atlas-trading' order by le.id,p.id limit 1", connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The Atlas development seed is missing the support acceptance facts.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3));
    }

    private static async Task<(int AssignmentCount, int StateHistoryCount, string Status)> ReadPersistedFactsAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select (select count(*) from business_support.support_case_assignment where tenant_id=$1 and case_id=$2), (select count(*) from business_support.support_case_state_history where tenant_id=$1 and case_id=$2), (select status from business_support.support_case where tenant_id=$1 and id=$2)", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(caseId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("Support acceptance case was not persisted.");
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2));
    }

    private static async Task DeleteCaseAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var table in new[] { "support_message", "support_case_assignment", "support_case_state_history", "support_conversation", "support_case" })
        {
            var predicate = table == "support_case" ? "id=$2" : "case_id=$2";
            await using var command = new NpgsqlCommand($"delete from business_support.{table} where tenant_id=$1 and {predicate}", connection);
            command.Parameters.AddWithValue(tenantId);
            command.Parameters.AddWithValue(caseId);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed record CsrfResponse(string Token);
}
