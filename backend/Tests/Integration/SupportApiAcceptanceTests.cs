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
        Guid? splitCaseId = null;
        Guid? knowledgeArticleId = null;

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

            var triage = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/triage", new { CategoryId = tenant.CategoryId, Priority = "High", Severity = "Major", Reason = "Classified during acceptance" });
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
            Assert.Equal("High", (await triage.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("priority").GetString());
            var routingPreview = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/routing/preview", new { CaseId = caseId, QueueId = (Guid?)null });
            Assert.Equal(HttpStatusCode.OK, routingPreview.StatusCode);
            Assert.False((await routingPreview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("committed").GetBoolean());
            var routed = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/route", new { });
            Assert.Equal(HttpStatusCode.OK, routed.StatusCode);
            Assert.True((await routed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("committed").GetBoolean());
            var queues = await adminClient.GetAsync("/api/v1/support/queues");
            Assert.Equal(HttpStatusCode.OK, queues.StatusCode);
            Assert.True((await queues.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength() >= 1);
            var queueWork = await adminClient.GetAsync($"/api/v1/support/queues/{tenant.QueueId}/work");
            Assert.Equal(HttpStatusCode.OK, queueWork.StatusCode);
            Assert.Contains((await queueWork.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray(), item => item.GetProperty("id").GetGuid() == caseId.Value);
            var presence = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/agents/me/presence", new { Presence = "Available", CapacityOverride = 5 });
            Assert.Equal(HttpStatusCode.OK, presence.StatusCode);

            var identity = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/external-identities/resolve", new { Channel = "Email", Address = "Mona.Support@Example.com", DisplayName = "Mona Support", ProviderIdentityReference = "acceptance" });
            Assert.Equal(HttpStatusCode.Created, identity.StatusCode);
            var identityBody = await identity.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("mona.support@example.com", identityBody.GetProperty("normalizedAddress").GetString());
            var identityId = identityBody.GetProperty("id").GetGuid();
            var linkedIdentity = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/external-identities/{identityId}/link", new { PartyId = tenant.CustomerPartyId, ContactId = (Guid?)null, Reason = "Verified by acceptance" });
            Assert.Equal(HttpStatusCode.OK, linkedIdentity.StatusCode);
            Assert.Equal("Verified", (await linkedIdentity.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("verificationState").GetString());
            var sla = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/sla/ensure", new { });
            Assert.Equal(HttpStatusCode.OK, sla.StatusCode);
            Assert.True((await sla.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("resolutionDueAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
            var slaRead = await adminClient.GetAsync($"/api/v1/support/cases/{caseId}/sla");
            Assert.Equal(HttpStatusCode.OK, slaRead.StatusCode);
            Assert.Equal(caseId.Value, (await slaRead.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("caseId").GetGuid());

            var referenceId = Guid.CreateVersion7();
            var reference = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/references", new { SourceModule = "sales", SourceType = "Quotation", SourceId = referenceId, ReferenceLabel = "Related quotation" });
            Assert.Equal(HttpStatusCode.Created, reference.StatusCode);
            var phone = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/phone-interactions", new { Direction = "Inbound", PhoneNumber = "+201001234567", StartedAt = DateTimeOffset.UtcNow, DurationSeconds = 90, Outcome = "Callback requested", RecordingReference = (string?)null, Notes = "Customer requested a callback." });
            Assert.Equal(HttpStatusCode.Created, phone.StatusCode);
            var handoff = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/handoffs", new { TargetCapability = "quality", RequestType = "Investigation", ContextJson = "{\"reason\":\"customer complaint\"}", IdempotencyKey = $"handoff-{Guid.CreateVersion7():N}" });
            Assert.Equal(HttpStatusCode.Created, handoff.StatusCode);
            var handoffBody = await handoff.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Requested", handoffBody.GetProperty("state").GetString());
            var handoffId = handoffBody.GetProperty("id").GetGuid();
            var handoffAccepted = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId}/status", new { State = "Accepted", LinkedObjectType = "QualityIssue", LinkedObjectId = (Guid?)null });
            Assert.Equal(HttpStatusCode.OK, handoffAccepted.StatusCode);
            Assert.Equal("Accepted", (await handoffAccepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
            var escalation = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/escalations", new { EscalationType = "SlaRisk", Reason = "Resolution deadline requires management attention", Trigger = "Acceptance", OwnerAgentId = (Guid?)null });
            Assert.Equal(HttpStatusCode.Created, escalation.StatusCode);
            var escalationId = (await escalation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var escalationUpdate = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/escalations/{escalationId}/status", new { Status = "Acknowledged", OwnerAgentId = tenant.AdminIdentityId });
            Assert.Equal(HttpStatusCode.OK, escalationUpdate.StatusCode);
            Assert.Equal("Acknowledged", (await escalationUpdate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            var csat = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/csat", new { Score = 5, Comment = "Solved quickly", Channel = "Portal" });
            Assert.Equal(HttpStatusCode.Created, csat.StatusCode);
            var knowledge = await adminClient.GetAsync("/api/v1/support/knowledge/search?query=delivery&locale=en");
            Assert.Equal(HttpStatusCode.OK, knowledge.StatusCode);
            Assert.True((await knowledge.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength() > 0);
            var article = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/knowledge/articles", new { Slug = $"acceptance-{Guid.CreateVersion7():N}", Title = "Acceptance troubleshooting", Locale = "en", Body = "Use this troubleshooting guide for acceptance validation.", CategoryId = tenant.CategoryId });
            Assert.Equal(HttpStatusCode.Created, article.StatusCode);
            knowledgeArticleId = (await article.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var version = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/knowledge/articles/{knowledgeArticleId}/versions", new { Title = "Acceptance troubleshooting v2", Body = "Use the approved troubleshooting steps." });
            Assert.Equal(HttpStatusCode.Created, version.StatusCode);
            var versionId = (await version.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/knowledge/versions/{versionId}/review", new { })).StatusCode);
            var publish = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/knowledge/versions/{versionId}/publish", new { });
            Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
            Assert.Equal("Published", (await publish.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

            var assignment = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/assignment", new { AgentId = (Guid?)tenant.AdminIdentityId, Reason = "Assigned for acceptance" });
            Assert.Equal(HttpStatusCode.OK, assignment.StatusCode);
            Assert.Equal("InProgress", (await assignment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

            var reply = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/reply", new { Text = "Customer-facing progress update." }, ("Idempotency-Key", $"reply-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
            var note = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/internal-notes", new { Text = "Internal investigation note." }, ("Idempotency-Key", $"note-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, note.StatusCode);

            foreach (var transition in new[] { ("Waiting", "Awaiting customer evidence", "Customer"), ("Resolved", "Resolution supplied", (string?)null), ("Closed", "Customer confirmed closure", (string?)null) })
            {
                var response = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/status", new { Status = transition.Item1, Reason = transition.Item2, WaitingOn = transition.Item3, ResolutionCode = transition.Item1 == "Resolved" ? "Answered" : null, ResolutionNotes = transition.Item1 == "Resolved" ? "Resolution supplied and confirmed." : null, PublicResolution = transition.Item1 == "Resolved" ? "The issue was resolved." : null });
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
            Assert.Equal(1, facts.SlaPauseCount);
            Assert.Equal(0, facts.OpenSlaPauseCount);
            Assert.Equal("Open", facts.Status);

            var split = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/split", new { Subject = "Separated technical question", Description = "Split from the original case for a distinct technical investigation.", Channel = "Manual", Reason = "Different owner and resolution path" });
            Assert.True(split.StatusCode == HttpStatusCode.Created, await split.Content.ReadAsStringAsync());
            splitCaseId = (await split.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceCaseId").GetGuid();
            var claim = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{splitCaseId}/claim", new { });
            Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
            Assert.Equal("InProgress", (await claim.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            var merge = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{splitCaseId}/merge", new { TargetCaseId = caseId, Reason = "Investigation completed in the original case" });
            Assert.Equal(HttpStatusCode.OK, merge.StatusCode);
        }
        finally
        {
            if (splitCaseId is { } separatedCase)
            {
                await ExecuteDeleteAsync(adminConnectionString, tenant.TenantId, separatedCase);
                await DeleteRelationsAsync(adminConnectionString, tenant.TenantId, separatedCase);
            }
            if (caseId is { } createdCase)
                await DeleteCaseAsync(adminConnectionString, tenant.TenantId, createdCase);
            if (knowledgeArticleId is { } articleId)
                await DeleteKnowledgeArticleAsync(adminConnectionString, tenant.TenantId, articleId);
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

    private static async Task<(Guid TenantId, Guid LegalEntityId, Guid CustomerPartyId, Guid AdminIdentityId, Guid CategoryId, Guid QueueId)> ReadTenantFactsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select t.id, le.id, p.id, i.id, c.id, q.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id join platform.identity i on i.tenant_id=t.id and i.login_prefix='admin' join business_support.support_category c on c.tenant_id=t.id and c.code='TECHNICAL' join business_support.support_queue q on q.tenant_id=t.id and q.name='New / Unassigned' where t.slug='atlas-trading' order by le.id,p.id limit 1", connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The Atlas development seed is missing the support acceptance facts.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetGuid(4), reader.GetGuid(5));
    }

    private static async Task<(int AssignmentCount, int StateHistoryCount, int SlaPauseCount, int OpenSlaPauseCount, string Status)> ReadPersistedFactsAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select (select count(*) from business_support.support_case_assignment where tenant_id=$1 and case_id=$2), (select count(*) from business_support.support_case_state_history where tenant_id=$1 and case_id=$2), (select count(*) from business_support.support_case_sla_pause where tenant_id=$1 and case_id=$2), (select count(*) from business_support.support_case_sla_pause where tenant_id=$1 and case_id=$2 and ended_at is null), (select status from business_support.support_case where tenant_id=$1 and id=$2)", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(caseId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("Support acceptance case was not persisted.");
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetString(4));
    }

    private static async Task DeleteCaseAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var table in new[] { "support_case_sla_pause", "support_case_sla", "support_case_csat", "support_escalation", "support_handoff", "support_phone_interaction", "support_case_reference", "support_case_routing_decision", "support_message", "support_case_assignment", "support_case_state_history", "support_conversation", "support_case" })
        {
            var predicate = table == "support_case" ? "id=$2" : "case_id=$2";
            await using var command = new NpgsqlCommand($"delete from business_support.{table} where tenant_id=$1 and {predicate}", connection);
            command.Parameters.AddWithValue(tenantId);
            command.Parameters.AddWithValue(caseId);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task ExecuteDeleteAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await DeleteRelationsAsync(connectionString, tenantId, caseId);
        await DeleteCaseAsync(connectionString, tenantId, caseId);
    }

    private static async Task DeleteRelationsAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("delete from business_support.support_case_relation where tenant_id=$1 and (source_case_id=$2 or target_case_id=$2)", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(caseId); await command.ExecuteNonQueryAsync();
    }

    private static async Task DeleteKnowledgeArticleAsync(string connectionString, Guid tenantId, Guid articleId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using (var versions = new NpgsqlCommand("delete from business_support.support_knowledge_article_version where tenant_id=$1 and article_id=$2", connection)) { versions.Parameters.AddWithValue(tenantId); versions.Parameters.AddWithValue(articleId); await versions.ExecuteNonQueryAsync(); }
        await using var article = new NpgsqlCommand("delete from business_support.support_knowledge_article where tenant_id=$1 and id=$2", connection); article.Parameters.AddWithValue(tenantId); article.Parameters.AddWithValue(articleId); await article.ExecuteNonQueryAsync();
    }

    private sealed record CsrfResponse(string Token);
}
