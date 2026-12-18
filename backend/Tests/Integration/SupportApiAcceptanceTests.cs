using System.Net;
using System.Security.Claims;
using System.Net.Http.Json;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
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
        var ownsQueueMembership = await EnsureQueueMembershipAsync(adminConnectionString, tenant.TenantId, tenant.QueueId, tenant.AdminIdentityId);
        var idempotencyKey = $"support-api-acceptance-{Guid.CreateVersion7():N}";
        Guid? caseId = null;
        Guid? splitCaseId = null;
        Guid? knowledgeArticleId = null;
        Guid? qualityIssueId = null;
        Guid? serviceRequestId = null;

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        using var officeClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });

        try
        {
            await LoginAsync(adminClient, "admin@atlas.com", SeedPassword());
            await LoginAsync(officeClient, "office@atlas.com", SeedPassword());
            Assert.Equal(HttpStatusCode.Forbidden, (await officeClient.GetAsync("/api/v1/support/cases")).StatusCode);

            var initialListResponse = await adminClient.GetAsync("/api/v1/support/cases");
            var initialListBody = await initialListResponse.Content.ReadAsStringAsync();
            Assert.True(initialListResponse.IsSuccessStatusCode, $"Support list failed with {(int)initialListResponse.StatusCode}: {initialListBody}");
            var initialList = JsonSerializer.Deserialize<JsonElement>(initialListBody);
            Assert.True(initialList.GetProperty("items").GetArrayLength() >= 5);
            Assert.True(initialList.GetProperty("total").GetInt32() >= 5);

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
            var myQueuesResponse = await adminClient.GetAsync($"/api/v1/support/queues/mine?legalEntityId={tenant.LegalEntityId}");
            Assert.Equal(HttpStatusCode.OK, myQueuesResponse.StatusCode);
            Assert.Contains((await myQueuesResponse.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray(), queue => queue.GetProperty("id").GetGuid() == tenant.QueueId);
            var teamWorkResponse = await adminClient.GetAsync($"/api/v1/support/queues/{tenant.QueueId}/work/read?legalEntityId={tenant.LegalEntityId}&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, teamWorkResponse.StatusCode);
            Assert.Contains((await teamWorkResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            var myWork = await adminClient.GetAsync($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId}&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, myWork.StatusCode);
            var myWorkPage = await myWork.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(myWorkPage.TryGetProperty("items", out var myWorkItems));
            Assert.True(myWorkPage.TryGetProperty("nextCursor", out _));
            if (myWorkItems.GetArrayLength() > 0)
            {
                var fields = myWorkItems[0];
                Assert.True(fields.TryGetProperty("caseId", out _));
                Assert.True(fields.TryGetProperty("caseReference", out _));
                Assert.True(fields.TryGetProperty("title", out _));
                Assert.True(fields.TryGetProperty("nextAction", out _));
                Assert.False(fields.TryGetProperty("messages", out _));
            }
            var forbiddenQueue = await adminClient.GetAsync($"/api/v1/support/queues/{Guid.CreateVersion7()}/work/read?legalEntityId={tenant.LegalEntityId}");
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenQueue.StatusCode);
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
            await ForceSlaResolutionDueAsync(adminConnectionString, tenant.TenantId, caseId.Value, DateTimeOffset.UtcNow.AddMinutes(-1));
            var monitor = await SendAsync(adminClient, HttpMethod.Post, "/api/v1/support/sla/monitor", new { });
            Assert.Equal(HttpStatusCode.OK, monitor.StatusCode);
            Assert.True((await monitor.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("resolutionBreaches").GetInt32() >= 1);
            var overrideSla = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/sla/override", new { ResolutionDueAt = DateTimeOffset.UtcNow.AddHours(4), Reason = "Approved customer-impacting exception" });
            Assert.Equal(HttpStatusCode.OK, overrideSla.StatusCode);
            Assert.True((await overrideSla.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("resolutionBreached").GetBoolean());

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
            var handoffAccepted = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId}/status", new { State = "Accepted", LinkedObjectType = (string?)null, LinkedObjectId = (Guid?)null });
            Assert.Equal(HttpStatusCode.OK, handoffAccepted.StatusCode);
            Assert.Equal("Accepted", (await handoffAccepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
            var qualityExecution = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId}/execute", new { });
            Assert.Equal(HttpStatusCode.OK, qualityExecution.StatusCode);
            var qualityExecutionBody = await qualityExecution.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Completed", qualityExecutionBody.GetProperty("state").GetString());
            Assert.Equal("QualityIssue", qualityExecutionBody.GetProperty("linkedObjectType").GetString());
            qualityIssueId = qualityExecutionBody.GetProperty("linkedObjectId").GetGuid();
            var qualityReplay = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId}/execute", new { });
            Assert.Equal(HttpStatusCode.OK, qualityReplay.StatusCode);
            Assert.Equal(qualityIssueId.Value, (await qualityReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("linkedObjectId").GetGuid());
            var serviceHandoff = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/handoffs", new { TargetCapability = "service", RequestType = "WorkRequest", ContextJson = "{\"reason\":\"field service required\"}", IdempotencyKey = $"handoff-service-{Guid.CreateVersion7():N}" });
            Assert.Equal(HttpStatusCode.Created, serviceHandoff.StatusCode);
            var serviceHandoffId = (await serviceHandoff.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var serviceExecution = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{serviceHandoffId}/execute", new { });
            Assert.True(serviceExecution.IsSuccessStatusCode, await serviceExecution.Content.ReadAsStringAsync());
            var serviceExecutionBody = await serviceExecution.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Completed", serviceExecutionBody.GetProperty("state").GetString());
            Assert.Equal("ServiceRequest", serviceExecutionBody.GetProperty("linkedObjectType").GetString());
            serviceRequestId = serviceExecutionBody.GetProperty("linkedObjectId").GetGuid();
            var serviceReplay = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/handoffs/{serviceHandoffId}/execute", new { });
            Assert.Equal(HttpStatusCode.OK, serviceReplay.StatusCode);
            Assert.Equal(serviceRequestId.Value, (await serviceReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("linkedObjectId").GetGuid());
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
            Assert.Equal("Open", (await assignment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            Assert.Equal(1, await ReadSupportAssignmentEventCountAsync(adminConnectionString, tenant.TenantId, caseId.Value));

            var reply = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/reply", new { Text = "Customer-facing progress update." }, ("Idempotency-Key", $"reply-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
            var note = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/internal-notes", new { Text = "Internal investigation note." }, ("Idempotency-Key", $"note-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, note.StatusCode);

            foreach (var transition in new[] { ("Open", "Awaiting customer evidence", "Customer"), ("Resolved", "Resolution supplied", (string?)null), ("Closed", "Customer confirmed closure", (string?)null) })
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
            Assert.Equal(5, facts.StateHistoryCount);
            Assert.Equal(1, facts.SlaPauseCount);
            Assert.Equal(0, facts.OpenSlaPauseCount);
            Assert.Equal("Open", facts.Status);

            var split = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{caseId}/split", new { Subject = "Separated technical question", Description = "Split from the original case for a distinct technical investigation.", Channel = "Manual", Reason = "Different owner and resolution path" });
            Assert.True(split.StatusCode == HttpStatusCode.Created, await split.Content.ReadAsStringAsync());
            splitCaseId = (await split.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceCaseId").GetGuid();
            var claim = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{splitCaseId}/claim", new { });
            Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
            Assert.Equal("Open", (await claim.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            var merge = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/support/cases/{splitCaseId}/merge", new { TargetCaseId = caseId, Reason = "Investigation completed in the original case" });
            Assert.True(merge.StatusCode == HttpStatusCode.OK, await merge.Content.ReadAsStringAsync());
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
            if (ownsQueueMembership)
                await DeleteQueueMembershipAsync(adminConnectionString, tenant.TenantId, tenant.QueueId, tenant.AdminIdentityId);
            if (knowledgeArticleId is { } articleId)
                await DeleteKnowledgeArticleAsync(adminConnectionString, tenant.TenantId, articleId);
            await DeleteOwnerHandoffObjectsAsync(adminConnectionString, tenant.TenantId, qualityIssueId, serviceRequestId);
        }
    }

    [Fact]
    public async Task SupportAssignmentNotificationFlowsThroughWorkerAndReadStateDoesNotCompleteWork()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Support notification acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for Support notification acceptance.");
        var rabbitHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST")
            ?? throw new InvalidOperationException("A RabbitMQ host is required for Support notification acceptance.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        var worker = StartSupportAcceptanceWorker(runtimeConnectionString, rabbitHost);
        Guid? caseId = null;
        try
        {
            await LoginAsync(client, "admin@atlas.com", SeedPassword());
            var created = await SendAsync(client, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId,
                CustomerPartyId = (Guid?)tenant.CustomerPartyId,
                RequesterContactId = (Guid?)null,
                Subject = "Assignment notification acceptance",
                Description = "A current Support assignment must reach the recipient inbox.",
                Channel = "Manual",
                Priority = "High",
                Severity = "Normal"
            }, ("Idempotency-Key", $"support-notification-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            caseId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid();

            var assigned = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment",
                new { AgentId = (Guid?)tenant.AdminIdentityId, Reason = "Assigned for current owner notification" });
            Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

            JsonElement notification = default;
            var arrived = await EventuallyAsync(async () =>
            {
                using var response = await client.GetAsync($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true");
                if (response.StatusCode != HttpStatusCode.OK) return false;
                var page = await response.Content.ReadFromJsonAsync<JsonElement>();
                var match = page.GetProperty("items").EnumerateArray().FirstOrDefault(item =>
                    item.GetProperty("ownerModule").GetString() == "support" &&
                    item.GetProperty("ownerEntityType").GetString() == "support_case" &&
                    item.GetProperty("ownerEntityId").GetGuid() == caseId.Value);
                if (match.ValueKind == JsonValueKind.Undefined) return false;
                notification = match;
                return true;
            }, TimeSpan.FromSeconds(90));
            Assert.True(arrived, "The live Worker did not create a Support assignment notification from the owner outbox event.");
            Assert.True(notification.GetProperty("policyVersionId").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined);
            Assert.Equal(JsonValueKind.Null, notification.GetProperty("readAt").ValueKind);

            using (var workResponse = await client.GetAsync($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId:D}&pageSize=25"))
            {
                Assert.Equal(HttpStatusCode.OK, workResponse.StatusCode);
                Assert.Contains((await workResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            }

            var notificationId = notification.GetProperty("id").GetGuid();
            var failedBatch = await SendAsync(client, HttpMethod.Post,
                $"/api/v1/notifications/read?legalEntityId={tenant.LegalEntityId:D}",
                new { NotificationIds = new[] { notificationId, Guid.CreateVersion7() } });
            Assert.Equal(HttpStatusCode.NotFound, failedBatch.StatusCode);
            using (var unchanged = await client.GetAsync($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true"))
            {
                var page = await unchanged.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Contains(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);
            }

            var marked = await SendAsync(client, HttpMethod.Post,
                $"/api/v1/notifications/read?legalEntityId={tenant.LegalEntityId:D}", new { NotificationIds = new[] { notificationId } });
            Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
            var replay = await SendAsync(client, HttpMethod.Post,
                $"/api/v1/notifications/read?legalEntityId={tenant.LegalEntityId:D}", new { NotificationIds = new[] { notificationId } });
            Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);

            using (var workStillOpen = await client.GetAsync($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId:D}&pageSize=25"))
            {
                var page = await workStillOpen.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Contains(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            }

            var resolved = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/status", new
            {
                Status = "Resolved", Reason = "Closed in notification acceptance", ResolutionCode = "Answered",
                ResolutionNotes = "The notification remains separate from the completed owner work.",
                PublicResolution = "The case has been resolved."
            });
            Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
            using (var completedWork = await client.GetAsync($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId:D}&pageSize=25"))
            {
                var page = await completedWork.Content.ReadFromJsonAsync<JsonElement>();
                Assert.DoesNotContain(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            }
            using (var retainedNotification = await client.GetAsync($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50"))
            {
                var page = await retainedNotification.Content.ReadFromJsonAsync<JsonElement>();
                var retained = Assert.Single(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);
                Assert.NotEqual(JsonValueKind.Null, retained.GetProperty("readAt").ValueKind);
            }
        }
        finally
        {
            StopSupportAcceptanceWorker(worker);
            if (caseId is { } cleanupCase) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, cleanupCase);
        }
    }

    [Fact]
    public async Task SupportQueueAcceptanceCreatesOwnedTeamFixtureAndBrowserContext()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the support queue acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the support queue acceptance gate.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var ownsQueueMembership = false;
        var queueId = Guid.Empty;
        var reference = $"P2-{Guid.CreateVersion7():N}";
        var subject = "P2 team work browser acceptance";
        Guid? caseId = null;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var manager = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        try
        {
            await LoginAsync(manager, "admin@atlas.com", SeedPassword());
            var create = await SendAsync(manager, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId, CustomerPartyId = (Guid?)tenant.CustomerPartyId,
                RequesterContactId = (Guid?)null, Subject = subject,
                Description = "Acceptance-owned open team queue item.", Channel = "Manual",
                Priority = "Normal", Severity = "Normal"
            }, ("Idempotency-Key", $"support-p2-team-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var body = await create.Content.ReadFromJsonAsync<JsonElement>();
            caseId = body.GetProperty("case").GetProperty("id").GetGuid();
            var routed = await SendAsync(manager, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/route", new { });
            Assert.Equal(HttpStatusCode.OK, routed.StatusCode);
            queueId = (await routed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("queueId").GetGuid();
            ownsQueueMembership = await EnsureQueueMembershipAsync(adminConnectionString, tenant.TenantId, queueId, tenant.AdminIdentityId);
            var assigned = await SendAsync(manager, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment",
                new { AgentId = (Guid?)tenant.AdminIdentityId, Reason = "P2 authorized queue fixture" });
            Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

            using var workResponse = await manager.GetAsync($"/api/v1/support/queues/{queueId}/work/read?legalEntityId={tenant.LegalEntityId:D}&pageSize=25");
            Assert.Equal(HttpStatusCode.OK, workResponse.StatusCode);
            var page = await workResponse.Content.ReadFromJsonAsync<JsonElement>();
            var item = Assert.Single(page.GetProperty("items").EnumerateArray(), row => row.GetProperty("caseId").GetGuid() == caseId.Value);
            Assert.Equal("Open", item.GetProperty("status").GetString());

            var contextPath = Environment.GetEnvironmentVariable("TODIR_EOE_BROWSER_CONTEXT_PATH");
            if (!string.IsNullOrWhiteSpace(contextPath))
            {
                var browserContext = new
                {
                    queueId,
                    teamCaseSubject = subject,
                    teamCaseReference = item.GetProperty("caseReference").GetString(),
                    expectedStatus = item.GetProperty("status").GetString(),
                    assignedDisplayName = item.GetProperty("assignedAgentName").GetString(),
                    legalEntityId = tenant.LegalEntityId
                };
                await File.WriteAllTextAsync(contextPath, JsonSerializer.Serialize(browserContext));
            }
        }
        finally
        {
            // The browser phase follows this test in the same owned disposable database and consumes this exact fixture.
            // The acceptance runner destroys that database after the browser phase, including on failure.
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_EOE_BROWSER_CONTEXT_PATH")))
            {
                if (caseId is { } cleanupCase) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, cleanupCase);
                if (ownsQueueMembership) await DeleteQueueMembershipAsync(adminConnectionString, tenant.TenantId, queueId, tenant.AdminIdentityId);
            }
        }
    }

    [Fact]
    public async Task TeamReadPermissionDoesNotAuthorizeSupportCommandsOrCrossScopeReads()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for team authorization acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for team authorization acceptance.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var viewer = await ReadIdentityFactsAsync(adminConnectionString, tenant.TenantId, "support-manager");
        var originalRoleAssignments = await ReadMembershipRoleAssignmentsAsync(adminConnectionString, tenant.TenantId, viewer.MembershipId);
        var roleId = Guid.CreateVersion7();
        var caseId = (Guid?)null;
        var queueMembershipOwned = false;
        var queueId = Guid.Empty;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var manager = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        try
        {
            await using (var connection = new NpgsqlConnection(adminConnectionString))
            {
                await connection.OpenAsync();
                await ExecuteSqlAsync(connection, "delete from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2", tenant.TenantId, viewer.MembershipId);
                await ExecuteSqlAsync(connection, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,$3,'Support team read only',false,true,1)", roleId, tenant.TenantId, $"p2-team-viewer-{roleId:N}");
                await ExecuteSqlAsync(connection, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'support.case.read')", tenant.TenantId, roleId);
                await ExecuteSqlAsync(connection, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,'LegalEntity',$4)", tenant.TenantId, viewer.MembershipId, roleId, tenant.LegalEntityId);
            }
            await LoginAsync(admin, "admin@atlas.com", SeedPassword());
            await LoginAsync(manager, "support-manager@atlas.com", SeedPassword());
            var created = await SendAsync(admin, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId, CustomerPartyId = (Guid?)tenant.CustomerPartyId, RequesterContactId = (Guid?)null,
                Subject = "Team read-only authorization acceptance", Description = "Manager visibility must not grant case commands.",
                Channel = "Manual", Priority = "Normal", Severity = "Normal"
            }, ("Idempotency-Key", $"p2-team-read-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            caseId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid();
            var routed = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/route", new { });
            Assert.Equal(HttpStatusCode.OK, routed.StatusCode);
            queueId = (await routed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("queueId").GetGuid();
            queueMembershipOwned = await EnsureQueueMembershipAsync(adminConnectionString, tenant.TenantId, queueId, viewer.IdentityId);
            var assignment = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)tenant.AdminIdentityId, Reason = "Placed in team work for read-only acceptance" });
            Assert.Equal(HttpStatusCode.OK, assignment.StatusCode);

            using (var teamRead = await manager.GetAsync($"/api/v1/support/queues/{queueId}/work/read?legalEntityId={tenant.LegalEntityId:D}&pageSize=25"))
            {
                Assert.Equal(HttpStatusCode.OK, teamRead.StatusCode);
                Assert.Contains((await teamRead.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            }
            var otherEntityId = await ReadOtherEntityAsync(adminConnectionString, tenant.TenantId)
                ?? throw new InvalidOperationException("Cross-entity Support acceptance requires a second seeded legal entity.");
            Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/v1/support/queues/{queueId}/work/read?legalEntityId={otherEntityId:D}&pageSize=25")).StatusCode);
            var foreignEntity = await ReadForeignEntityAsync(adminConnectionString, tenant.TenantId);
            var foreignRead = await manager.GetAsync($"/api/v1/support/queues/{queueId}/work/read?legalEntityId={foreignEntity:D}&pageSize=25");
            Assert.True(foreignRead.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Cross-tenant team work returned unexpected status {(int)foreignRead.StatusCode}.");
            var commandDenied = await SendAsync(manager, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)viewer.IdentityId, Reason = "Must be denied for read-only team viewer" });
            Assert.Equal(HttpStatusCode.Forbidden, commandDenied.StatusCode);
            var resolveDenied = await SendAsync(manager, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/status", new
            {
                Status = "Resolved", Reason = "Must be denied for read-only team viewer", ResolutionCode = "Answered",
                ResolutionNotes = "Not authorized", PublicResolution = "Not authorized"
            });
            Assert.Equal(HttpStatusCode.Forbidden, resolveDenied.StatusCode);
            await using (var connection = new NpgsqlConnection(adminConnectionString))
            {
                await connection.OpenAsync();
                await ExecuteSqlAsync(connection, "delete from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2 and role_id=$3", tenant.TenantId, viewer.MembershipId, roleId);
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/v1/support/queues/{queueId}/work/read?legalEntityId={tenant.LegalEntityId:D}&pageSize=25")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(manager, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)viewer.IdentityId, Reason = "Permission was revoked while the session remained active" })).StatusCode);
        }
        finally
        {
            if (caseId is { } cleanupCase) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, cleanupCase);
            await using var connection = new NpgsqlConnection(adminConnectionString);
            await connection.OpenAsync();
            await ExecuteSqlAsync(connection, "delete from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2", tenant.TenantId, viewer.MembershipId);
            foreach (var assignment in originalRoleAssignments)
                await ExecuteSqlAsync(connection, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,$4,$5)", tenant.TenantId, viewer.MembershipId, assignment.RoleId, assignment.ScopeType, (object?)assignment.ScopeId ?? DBNull.Value);
            await ExecuteSqlAsync(connection, "delete from platform.role_permission where tenant_id=$1 and role_id=$2", tenant.TenantId, roleId);
            await ExecuteSqlAsync(connection, "delete from platform.role where tenant_id=$1 and id=$2", tenant.TenantId, roleId);
            if (queueMembershipOwned) await DeleteQueueMembershipAsync(adminConnectionString, tenant.TenantId, queueId, viewer.IdentityId);
        }
    }

    [Fact]
    public async Task CancellationWinsConcurrentReassignmentAndRejectsStaleOwnerCommands()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Support lifecycle race acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for Support lifecycle race acceptance.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var firstActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var secondActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var firstOwner = await ReadIdentityFactsAsync(adminConnectionString, tenant.TenantId, "support-agent");
        var nextOwner = await ReadIdentityFactsAsync(adminConnectionString, tenant.TenantId, "support-supervisor");
        using var firstOwnerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var nextOwnerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Guid? caseId = null;
        try
        {
            await LoginAsync(firstActor, "admin@atlas.com", SeedPassword());
            await LoginAsync(secondActor, "support-manager@atlas.com", SeedPassword());
            await LoginAsync(firstOwnerClient, "support-agent@atlas.com", SeedPassword());
            await LoginAsync(nextOwnerClient, "support-supervisor@atlas.com", SeedPassword());
            var created = await SendAsync(firstActor, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId, CustomerPartyId = (Guid?)tenant.CustomerPartyId, RequesterContactId = (Guid?)null,
                Subject = "Support cancellation race acceptance", Description = "Cancellation must fence stale assignments.",
                Channel = "Manual", Priority = "Normal", Severity = "Normal"
            }, ("Idempotency-Key", $"p2-cancel-race-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            caseId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(firstActor, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)firstOwner.IdentityId, Reason = "Initial owner before cancellation race" })).StatusCode);

            var reassignmentTask = SendAsync(firstActor, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)nextOwner.IdentityId, Reason = "Concurrent stale reassignment" });
            var cancelTask = SendAsync(secondActor, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/status", new { Status = "Cancelled", Reason = "Customer withdrew the request during reassignment" });
            using var reassignment = await reassignmentTask;
            using var cancellation = await cancelTask;
            Assert.Equal(HttpStatusCode.OK, cancellation.StatusCode);
            Assert.True(reassignment.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
                $"Concurrent reassignment returned unexpected status {(int)reassignment.StatusCode}: {await reassignment.Content.ReadAsStringAsync()}");

            var staleAssignment = await SendAsync(firstActor, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/assignment", new { AgentId = (Guid?)firstOwner.IdentityId, Reason = "Stale action after cancellation" });
            Assert.Equal(HttpStatusCode.Conflict, staleAssignment.StatusCode);
            var detail = await firstActor.GetFromJsonAsync<JsonElement>($"/api/v1/support/cases/{caseId:D}");
            Assert.Equal("Cancelled", detail.GetProperty("case").GetProperty("status").GetString());
            var firstOwnerWork = await firstOwnerClient.GetFromJsonAsync<JsonElement>($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId:D}&pageSize=50");
            var nextOwnerWork = await nextOwnerClient.GetFromJsonAsync<JsonElement>($"/api/v1/support/work/mine?legalEntityId={tenant.LegalEntityId:D}&pageSize=50");
            Assert.DoesNotContain(firstOwnerWork.GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
            Assert.DoesNotContain(nextOwnerWork.GetProperty("items").EnumerateArray(), item => item.GetProperty("caseId").GetGuid() == caseId.Value);
        }
        finally
        {
            if (caseId is { } cleanupCase) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, cleanupCase);
        }
    }

    [Fact]
    public async Task InformationalRecipientDeduplicationAndMembershipReadStatesAreIndependent()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Support recipient acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for Support recipient acceptance.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var firstRecipient = await ReadIdentityFactsAsync(adminConnectionString, tenant.TenantId, "support-agent");
        var secondRecipient = await ReadIdentityFactsAsync(adminConnectionString, tenant.TenantId, "support-supervisor");
        var roleId = Guid.CreateVersion7(); var notificationId = Guid.Empty; Guid? caseId = null;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var firstClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var secondClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        try
        {
            await using (var connection = new NpgsqlConnection(adminConnectionString))
            {
                await connection.OpenAsync();
                await ExecuteSqlAsync(connection, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,$3,'Additional Support reader role',false,true,1)", roleId, tenant.TenantId, $"p2-multirole-{roleId:N}");
                await ExecuteSqlAsync(connection, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'support.case.read')", tenant.TenantId, roleId);
                await ExecuteSqlAsync(connection, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type) values($1,$2,$3,'Tenant')", tenant.TenantId, firstRecipient.MembershipId, roleId);
            }
            await LoginAsync(firstClient, "support-agent@atlas.com", SeedPassword());
            await LoginAsync(secondClient, "support-supervisor@atlas.com", SeedPassword());
            var created = await SendAsync(firstClient, HttpMethod.Post, "/api/v1/support/cases", new
            {
                tenant.LegalEntityId, CustomerPartyId = (Guid?)tenant.CustomerPartyId, RequesterContactId = (Guid?)null,
                Subject = "Independent Support membership notification acceptance", Description = "Recipient dedupe and per-membership read state.",
                Channel = "Manual", Priority = "Normal", Severity = "Normal"
            }, ("Idempotency-Key", $"p2-membership-read-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            caseId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid();

            var semanticKey = $"membership-read:{Guid.CreateVersion7():D}";
            var writer = factory.Services.GetRequiredService<IPlatformNotificationOccurrenceWriter>();
            await writer.CreateInformationalAsync(new PlatformInformationalNotificationOccurrence(new TenantId(tenant.TenantId), tenant.LegalEntityId,
                "support", "support_case", caseId.Value, 1, semanticKey, "notifications.caseAssigned", "notifications.caseAssignedSummary", DateTimeOffset.UtcNow),
                [firstRecipient.IdentityId, firstRecipient.IdentityId, secondRecipient.IdentityId, firstRecipient.IdentityId]);
            notificationId = await ReadNotificationIdAsync(adminConnectionString, tenant.TenantId, caseId.Value, semanticKey);
            Assert.Equal(2, await ReadNotificationRecipientCountAsync(adminConnectionString, tenant.TenantId, notificationId));

            var firstPage = await firstClient.GetFromJsonAsync<JsonElement>($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true");
            var secondPage = await secondClient.GetFromJsonAsync<JsonElement>($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true");
            Assert.Contains(firstPage.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);
            Assert.Contains(secondPage.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);

            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(firstClient, HttpMethod.Post,
                $"/api/v1/notifications/read?legalEntityId={tenant.LegalEntityId:D}", new { NotificationIds = new[] { notificationId } })).StatusCode);
            var firstUnread = await firstClient.GetFromJsonAsync<JsonElement>($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true");
            var secondStillUnread = await secondClient.GetFromJsonAsync<JsonElement>($"/api/v1/notifications?legalEntityId={tenant.LegalEntityId:D}&pageSize=50&unreadOnly=true");
            Assert.DoesNotContain(firstUnread.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);
            Assert.Contains(secondStillUnread.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == notificationId);
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(secondClient, HttpMethod.Post,
                $"/api/v1/notifications/read?legalEntityId={tenant.LegalEntityId:D}", new { NotificationIds = new[] { notificationId } })).StatusCode);
        }
        finally
        {
            if (caseId is { } cleanupCase) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, cleanupCase);
            if (notificationId != Guid.Empty) await DeleteNotificationFixtureAsync(adminConnectionString, tenant.TenantId, notificationId);
            await using var connection = new NpgsqlConnection(adminConnectionString); await connection.OpenAsync();
            await ExecuteSqlAsync(connection, "delete from platform.membership_role_assignment where tenant_id=$1 and role_id=$2", tenant.TenantId, roleId);
            await ExecuteSqlAsync(connection, "delete from platform.role_permission where tenant_id=$1 and role_id=$2", tenant.TenantId, roleId);
            await ExecuteSqlAsync(connection, "delete from platform.role where tenant_id=$1 and id=$2", tenant.TenantId, roleId);
        }
    }

    [Fact]
    public async Task SupportReportsDrillThroughAndLegacyImportRemainAuthoritativeAndReplaySafe()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the support analytics/import acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the support analytics/import acceptance gate.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var suffix = Guid.CreateVersion7().ToString("N");
        var sourceSystem = $"legacy-{suffix[..8]}";
        var batchReference = $"batch-{suffix[..12]}";
        var originalCreatedAt = DateTimeOffset.UtcNow.AddDays(-10);
        var request = new
        {
            LegalEntityId = tenant.LegalEntityId,
            SourceSystem = sourceSystem,
            BatchReference = batchReference,
            FileSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(suffix))).ToLowerInvariant(),
            Rows = new[]
            {
                new
                {
                    RowReference = "legacy-row-1",
                    ExternalCaseId = $"ticket-{suffix[..10]}",
                    Subject = "Historical delivery issue",
                    Description = "Preserved in import provenance; not synthesized as a message.",
                    State = "Open",
                    Priority = "High",
                    Severity = "Normal",
                    Channel = "Email",
                    RequesterAddress = (string?)null,
                    RequesterDisplayName = "Unknown legacy requester",
                    ExternalAgentReference = (string?)null,
                    WaitingOn = (string?)null,
                    OriginalCreatedAt = originalCreatedAt,
                    OriginalUpdatedAt = originalCreatedAt.AddHours(2),
                    OriginalResolvedAt = (DateTimeOffset?)null,
                    OriginalClosedAt = (DateTimeOffset?)null,
                    Messages = new[]
                    {
                        new { MessageReference = "legacy-message-1", Text = "The delivery arrived damaged.", Visibility = "Customer", Channel = "Email", SenderExternalReference = (string?)null, OriginalCreatedAt = originalCreatedAt.AddMinutes(1) },
                        new { MessageReference = "legacy-note-1", Text = "Imported internal note.", Visibility = "Internal", Channel = "Email", SenderExternalReference = (string?)null, OriginalCreatedAt = originalCreatedAt.AddMinutes(2) }
                    }
                }
            }
        };
        Guid? importedCaseId = null;
        Guid? batchId = null;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        try
        {
            await LoginAsync(client, "admin@atlas.com", SeedPassword());
            var preview = await SendAsync(client, HttpMethod.Post, "/api/v1/support/imports/legacy/preview", request);
            var previewResponseBody = await preview.Content.ReadAsStringAsync();
            Assert.True(preview.StatusCode == HttpStatusCode.OK, previewResponseBody);
            var previewBody = await preview.Content.ReadFromJsonAsync<JsonElement>();
            batchId = previewBody.GetProperty("batchId").GetGuid();
            Assert.Equal("Previewed", previewBody.GetProperty("status").GetString());
            Assert.True(previewBody.GetProperty("unknownRequesterCount").GetInt32() == 1);
            Assert.True(previewBody.GetProperty("historicalSlaUnknownCount").GetInt32() == 1);

            var validation = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/imports/legacy/{batchId:D}/validate", new { });
            Assert.Equal(HttpStatusCode.OK, validation.StatusCode);
            Assert.Equal("Validated", (await validation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
            var commit = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/imports/legacy/{batchId:D}/commit", new { });
            Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
            var commitBody = await commit.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Imported", commitBody.GetProperty("rows")[0].GetProperty("status").GetString());
            importedCaseId = commitBody.GetProperty("rows")[0].GetProperty("importedCaseId").GetGuid();
            Assert.Equal(2, commitBody.GetProperty("messageCount").GetInt32());

            var replay = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/imports/legacy/{batchId:D}/replay", new { });
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            var replayBody = await replay.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Replay", replayBody.GetProperty("operation").GetString());
            Assert.Equal("Imported", replayBody.GetProperty("rows")[0].GetProperty("status").GetString());
            Assert.Equal(importedCaseId.Value, replayBody.GetProperty("rows")[0].GetProperty("importedCaseId").GetGuid());

            var reconciliation = await client.GetAsync($"/api/v1/support/imports/legacy/{batchId:D}/reconciliation");
            Assert.Equal(HttpStatusCode.OK, reconciliation.StatusCode);
            var reconciliationBody = await reconciliation.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, reconciliationBody.GetProperty("sourceCases").GetInt32());
            Assert.Equal(1, reconciliationBody.GetProperty("imported").GetInt32());
            Assert.Equal(2, reconciliationBody.GetProperty("messages").GetInt32());
            Assert.Equal(1, reconciliationBody.GetProperty("unknownRequesterCount").GetInt32());
            Assert.Equal(1, reconciliationBody.GetProperty("historicalSlaUnknownCount").GetInt32());

            var from = Uri.EscapeDataString(originalCreatedAt.AddDays(-1).ToString("O"));
            var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"));
            var report = await client.GetAsync($"/api/v1/support/reports/summary?from={from}&to={to}");
            Assert.Equal(HttpStatusCode.OK, report.StatusCode);
            var reportBody = await report.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains(reportBody.GetProperty("metrics").EnumerateArray(), metric => metric.GetProperty("code").GetString() == "historicalSlaUnknown" && metric.GetProperty("value").GetInt32() >= 1);
            var drill = await client.GetAsync($"/api/v1/support/reports/historicalSlaUnknown/cases?from={from}&to={to}&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, drill.StatusCode);
            var drillBody = await drill.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains(drillBody.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == importedCaseId.Value && item.GetProperty("slaStatus").GetString() == "Unknown / Not Imported");
        }
        finally
        {
            if (batchId is { } importedBatch) await DeleteLegacyBatchAsync(adminConnectionString, tenant.TenantId, importedBatch);
        }
    }

    [Fact]
    public async Task AuthenticatedPortalWorkflowEnforcesScopePublishesKnowledgeAndPreservesPrivacyControls()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the support portal acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the support portal acceptance gate.");
        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var portal = await ReadPortalFactsAsync(adminConnectionString, tenant.TenantId);
        Guid? createdCaseId = null;
        var idempotencyKey = $"portal-acceptance-{Guid.CreateVersion7():N}";
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureTestServices(services => services.AddSingleton<IClaimsTransformation>(new PortalIdentityClaimsTransformation(portal.ExternalIdentityId))));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });

        try
        {
            await LoginAsync(client, "admin@atlas.com", SeedPassword());
            var list = await client.GetAsync("/api/v1/support/portal/cases");
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            var listBody = await list.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains(listBody.EnumerateArray(), item => item.GetProperty("id").GetGuid() == portal.SeededCaseId);

            var seededDetails = await client.GetAsync($"/api/v1/support/portal/cases/{portal.SeededCaseId:D}");
            Assert.Equal(HttpStatusCode.OK, seededDetails.StatusCode);
            var seededBody = await seededDetails.Content.ReadFromJsonAsync<JsonElement>();
            Assert.All(seededBody.GetProperty("messages").EnumerateArray(), message => Assert.DoesNotContain("Internal", message.GetProperty("text").GetString(), StringComparison.OrdinalIgnoreCase));

            var create = await SendAsync(client, HttpMethod.Post, "/api/v1/support/portal/cases", new { LegalEntityId = tenant.LegalEntityId, CustomerPartyId = portal.PartyId, SiteId = (Guid?)null, Subject = "Portal acceptance case", Description = "Customer evidence submitted through the authenticated portal." }, ("Idempotency-Key", idempotencyKey));
            Assert.True(create.StatusCode == HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
            var createdBody = await create.Content.ReadFromJsonAsync<JsonElement>();
            createdCaseId = createdBody.GetProperty("case").GetProperty("id").GetGuid();
            Assert.Equal("Open", createdBody.GetProperty("case").GetProperty("status").GetString());

            var replay = await SendAsync(client, HttpMethod.Post, "/api/v1/support/portal/cases", new { LegalEntityId = tenant.LegalEntityId, CustomerPartyId = portal.PartyId, SiteId = (Guid?)null, Subject = "Changed text must not duplicate", Description = "The original portal case remains authoritative." }, ("Idempotency-Key", idempotencyKey));
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal(createdCaseId.Value, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid());

            var reply = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/portal/cases/{createdCaseId:D}/reply", new { Text = "Additional customer evidence." }, ("Idempotency-Key", $"portal-reply-{idempotencyKey}"));
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);
            var replyId = (await reply.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var replyReplay = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/portal/cases/{createdCaseId:D}/reply", new { Text = "Different retry text." }, ("Idempotency-Key", $"portal-reply-{idempotencyKey}"));
            Assert.Equal(HttpStatusCode.Created, replyReplay.StatusCode);
            Assert.Equal(replyId, (await replyReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

            var csat = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/portal/cases/{createdCaseId:D}/csat", new { Score = 5, Comment = "Helpful response." });
            Assert.Equal(HttpStatusCode.Created, csat.StatusCode);
            var csatId = (await csat.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var csatReplay = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/portal/cases/{createdCaseId:D}/csat", new { Score = 1, Comment = "Changed retry must not overwrite." });
            Assert.Equal(HttpStatusCode.Created, csatReplay.StatusCode);
            var csatReplayBody = await csatReplay.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(csatId, csatReplayBody.GetProperty("id").GetGuid());
            Assert.Equal(5, csatReplayBody.GetProperty("score").GetInt32());

            var knowledge = await client.GetAsync("/api/v1/support/portal/knowledge/search?query=delivery&locale=en");
            Assert.Equal(HttpStatusCode.OK, knowledge.StatusCode);
            var knowledgeBody = await knowledge.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains(knowledgeBody.EnumerateArray(), article => article.GetProperty("title").GetString() == "Delivery delay guidance");

            var hold = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{createdCaseId:D}/privacy/legal-hold", new { Enabled = true, Reason = "Portal privacy acceptance hold." });
            Assert.Equal(HttpStatusCode.OK, hold.StatusCode);
            var export = await client.GetAsync($"/api/v1/support/cases/{createdCaseId:D}/privacy/export");
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
            Assert.True((await export.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("legalHold").GetBoolean());
            var blockedRedaction = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{createdCaseId:D}/privacy/redact", new { Reason = "Must remain blocked under legal hold." });
            Assert.Equal(HttpStatusCode.BadRequest, blockedRedaction.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{createdCaseId:D}/privacy/legal-hold", new { Enabled = false, Reason = "Hold released for controlled acceptance cleanup." })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{createdCaseId:D}/privacy/redact", new { Reason = "Controlled privacy redaction acceptance." })).StatusCode);
            var redactedExport = await client.GetAsync($"/api/v1/support/cases/{createdCaseId:D}/privacy/export");
            Assert.True((await redactedExport.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redacted").GetBoolean());
        }
        finally
        {
            if (createdCaseId is { } caseId) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, caseId);
        }
    }

    [Fact]
    public async Task PortalAttachmentsEnforceMalwareScanningRestartPersistenceAndCustomerIsolation()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the support attachment acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the support attachment acceptance gate.");
        var endpoint = Environment.GetEnvironmentVariable("TODIR_FILES_PUBLIC_ENDPOINT") ?? "http://127.0.0.1:19000";
        var accessKey = Environment.GetEnvironmentVariable("TODIR_FILES_ACCESS_KEY") ?? "todir";
        var secretKey = Environment.GetEnvironmentVariable("TODIR_FILES_SECRET_KEY") ?? "LocalObject-2026-Module28!";
        var scannerHost = Environment.GetEnvironmentVariable("TODIR_FILES_SCANNER_HOST") ?? "127.0.0.1";
        var scannerPort = Environment.GetEnvironmentVariable("TODIR_FILES_SCANNER_PORT") ?? "3310";
        var previousBucket = Environment.GetEnvironmentVariable("TODIR_FILES_BUCKET");
        var bucket = $"support-proof-{Guid.CreateVersion7().ToString("N")[..12]}";
        Environment.SetEnvironmentVariable("TODIR_FILES_BUCKET", bucket);

        var tenant = await ReadTenantFactsAsync(adminConnectionString);
        var portal = await ReadPortalFactsAsync(adminConnectionString, tenant.TenantId);
        var password = SeedPassword();
        var scannerState = new ControlledPortalScannerState();
        Guid? caseAId = null;
        Guid? caseBId = null;
        Guid? uploadedFileRef = null;
        var internalFileId = Guid.CreateVersion7();
        var otherFileId = Guid.CreateVersion7();
        var uploadBytes = System.Text.Encoding.UTF8.GetBytes("Authorized Portal attachment persistence proof 2026");

        try
        {
            using var factory1 = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString);
                builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
                builder.UseSetting("TODIR_FILES_BUCKET", bucket);
                builder.UseSetting("TODIR_FILES_PUBLIC_ENDPOINT", endpoint);
                builder.UseSetting("TODIR_FILES_ACCESS_KEY", accessKey);
                builder.UseSetting("TODIR_FILES_SECRET_KEY", secretKey);
                builder.UseSetting("TODIR_FILES_SCANNER_HOST", scannerHost);
                builder.UseSetting("TODIR_FILES_SCANNER_PORT", scannerPort);
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<Core.Services.IPlatformFileMalwareScanner>(
                        new ControlledPortalMalwareScanner(scannerState)));
            });

            var portalClient = factory1.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await LoginAsync(portalClient, "portal-requester@atlas.com", password);

            var createA = await SendAsync(portalClient, HttpMethod.Post, "/api/v1/support/portal/cases", new
            {
                LegalEntityId = tenant.LegalEntityId,
                CustomerPartyId = portal.PartyId,
                SiteId = (Guid?)null,
                Subject = "Portal attachment security proof",
                Description = "Testing S3 upload, malware scanning, restart, and isolation."
            }, ("Idempotency-Key", $"att-case-a-{Guid.CreateVersion7():N}"));
            Assert.Equal(HttpStatusCode.Created, createA.StatusCode);
            caseAId = (await createA.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid();

            // Seed an Internal attachment & internal note on caseA + another customer's caseB with its own attachment.
            await using (var admin = new NpgsqlConnection(adminConnectionString))
            {
                await admin.OpenAsync();
                await using var tx = await admin.BeginTransactionAsync();
                await using (var intMsg = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,case_id,conversation_id,author_type,visibility,channel,text_body,idempotency_key,created_at) select $1,$2,$3,id,'Agent','Internal','Manual','INTERNAL-ONLY-NOTE-HIDDEN',$4,now() from business_support.support_conversation where tenant_id=$1 and case_id=$3 limit 1", admin, tx))
                {
                    intMsg.Parameters.AddWithValue(tenant.TenantId); intMsg.Parameters.AddWithValue(Guid.CreateVersion7()); intMsg.Parameters.AddWithValue(caseAId.Value); intMsg.Parameters.AddWithValue($"int-note-{Guid.CreateVersion7():N}");
                    await intMsg.ExecuteNonQueryAsync();
                }
                await using (var intFile = new NpgsqlCommand("insert into platform.file_record(id,tenant_id,owner_module,owner_entity_type,owner_entity_id,object_key,original_name,content_type,size,sha256,status,classification,created_by,created_at) values($1,$2,'support','case',$3,$4,'internal-secret.txt','text/plain',12,$5,'Ready','internal',$6,now())", admin, tx))
                {
                    intFile.Parameters.AddWithValue(internalFileId); intFile.Parameters.AddWithValue(tenant.TenantId); intFile.Parameters.AddWithValue(caseAId.Value);
                    intFile.Parameters.AddWithValue($"tenant/{tenant.TenantId:D}/support/case/{caseAId.Value:D}/{internalFileId:D}");
                    intFile.Parameters.AddWithValue(new string('a', 64)); intFile.Parameters.AddWithValue(tenant.AdminIdentityId);
                    await intFile.ExecuteNonQueryAsync();
                }
                await using (var intAtt = new NpgsqlCommand("insert into business_support.support_case_attachment(tenant_id,id,case_id,file_id,visibility,created_by) values($1,$2,$3,$4,'Internal',$5)", admin, tx))
                {
                    intAtt.Parameters.AddWithValue(tenant.TenantId); intAtt.Parameters.AddWithValue(Guid.CreateVersion7()); intAtt.Parameters.AddWithValue(caseAId.Value);
                    intAtt.Parameters.AddWithValue(internalFileId); intAtt.Parameters.AddWithValue(tenant.AdminIdentityId);
                    await intAtt.ExecuteNonQueryAsync();
                }

                // Other customer caseB
                var otherPartyId = Guid.CreateVersion7();
                var otherExtId = Guid.CreateVersion7();
                await using (var otherParty = new NpgsqlCommand("select id from foundation_directory.party where tenant_id=$1 and id<>$2 order by id limit 1", admin, tx))
                {
                    otherParty.Parameters.AddWithValue(tenant.TenantId); otherParty.Parameters.AddWithValue(portal.PartyId);
                    otherPartyId = (Guid)(await otherParty.ExecuteScalarAsync() ?? throw new InvalidOperationException("Second party required."));
                }
                await using (var insExt = new NpgsqlCommand("insert into business_support.support_external_identity(tenant_id,id,channel,normalized_address,display_name,verification_state,linked_party_id) values($1,$2,'Portal',$3,'Other Customer','Verified',$4)", admin, tx))
                {
                    var addr = $"other-{otherExtId:N}@atlas.com".ToUpperInvariant();
                    insExt.Parameters.AddWithValue(tenant.TenantId); insExt.Parameters.AddWithValue(otherExtId); insExt.Parameters.AddWithValue(addr);
                    insExt.Parameters.AddWithValue(otherPartyId);
                    await insExt.ExecuteNonQueryAsync();
                }
                caseBId = Guid.CreateVersion7();
                await using (var insCaseB = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,requester_external_identity_id,subject,channel,status,priority,severity,created_by,creation_idempotency_key) values($1,$2,$3,$4,$5,$6,'Other Customer Private Case','Portal','Open','Normal','Normal',$7,$8)", admin, tx))
                {
                    insCaseB.Parameters.AddWithValue(tenant.TenantId); insCaseB.Parameters.AddWithValue(caseBId.Value); insCaseB.Parameters.AddWithValue(tenant.LegalEntityId);
                    insCaseB.Parameters.AddWithValue($"SUP-OTHER-{caseBId.Value.ToString("N")[^8..].ToUpperInvariant()}");
                    insCaseB.Parameters.AddWithValue(otherPartyId); insCaseB.Parameters.AddWithValue(otherExtId); insCaseB.Parameters.AddWithValue(tenant.AdminIdentityId); insCaseB.Parameters.AddWithValue($"case-b-{Guid.CreateVersion7():N}");
                    await insCaseB.ExecuteNonQueryAsync();
                }
                await using (var otherFile = new NpgsqlCommand("insert into platform.file_record(id,tenant_id,owner_module,owner_entity_type,owner_entity_id,object_key,original_name,content_type,size,sha256,status,classification,created_by,created_at) values($1,$2,'support','case',$3,$4,'other-customer.txt','text/plain',10,$5,'Ready','internal',$6,now())", admin, tx))
                {
                    otherFile.Parameters.AddWithValue(otherFileId); otherFile.Parameters.AddWithValue(tenant.TenantId); otherFile.Parameters.AddWithValue(caseBId.Value);
                    otherFile.Parameters.AddWithValue($"tenant/{tenant.TenantId:D}/support/case/{caseBId.Value:D}/{otherFileId:D}");
                    otherFile.Parameters.AddWithValue(new string('b', 64)); otherFile.Parameters.AddWithValue(tenant.AdminIdentityId);
                    await otherFile.ExecuteNonQueryAsync();
                }
                await using (var otherAtt = new NpgsqlCommand("insert into business_support.support_case_attachment(tenant_id,id,case_id,file_id,visibility,created_by) values($1,$2,$3,$4,'Customer',$5)", admin, tx))
                {
                    otherAtt.Parameters.AddWithValue(tenant.TenantId); otherAtt.Parameters.AddWithValue(Guid.CreateVersion7()); otherAtt.Parameters.AddWithValue(caseBId.Value);
                    otherAtt.Parameters.AddWithValue(otherFileId); otherAtt.Parameters.AddWithValue(tenant.AdminIdentityId);
                    await otherAtt.ExecuteNonQueryAsync();
                }
                await tx.CommitAsync();
            }

            // 1. Clean upload intent -> MinIO presigned POST -> transient scanner failure (503) -> retry succeeds (Ready)
            using var s3Client = new HttpClient();
            var intentRes = await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseAId:D}/attachments/upload-intents", new
            {
                fileName = "portal-proof.txt",
                contentType = "text/plain",
                sizeBytes = uploadBytes.Length
            });
            Assert.Equal(HttpStatusCode.Created, intentRes.StatusCode);
            var intentJson = await intentRes.Content.ReadFromJsonAsync<JsonElement>();
            uploadedFileRef = intentJson.GetProperty("fileRef").GetGuid();
            using (var form = new MultipartFormDataContent())
            {
                foreach (var field in intentJson.GetProperty("fields").EnumerateObject()) form.Add(new StringContent(field.Value.GetString()!), field.Name);
                form.Add(new ByteArrayContent(uploadBytes), "file", "portal-proof.txt");
                using var putRes = await s3Client.PostAsync(intentJson.GetProperty("url").GetString(), form);
                Assert.True(putRes.IsSuccessStatusCode, await putRes.Content.ReadAsStringAsync());
            }

            // Interrupted/unavailable scanner -> 503, file NOT Ready/downloadable yet
            var firstComplete = await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseAId:D}/attachments/uploads/{uploadedFileRef:D}/complete", new { });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, firstComplete.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseAId:D}/attachments/{uploadedFileRef:D}")).StatusCode);

            // Retry succeeds
            var retryComplete = await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseAId:D}/attachments/uploads/{uploadedFileRef:D}/complete", new { });
            Assert.Equal(HttpStatusCode.OK, retryComplete.StatusCode);
            Assert.True((await retryComplete.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ready").GetBoolean());

            // 2. Malware upload -> rejected -> cannot be downloaded
            var eicar = System.Text.Encoding.ASCII.GetBytes("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*");
            var badIntentRes = await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseAId:D}/attachments/upload-intents", new
            {
                fileName = "eicar.txt",
                contentType = "text/plain",
                sizeBytes = eicar.Length
            });
            Assert.Equal(HttpStatusCode.Created, badIntentRes.StatusCode);
            var badIntent = await badIntentRes.Content.ReadFromJsonAsync<JsonElement>();
            var badFileRef = badIntent.GetProperty("fileRef").GetGuid();
            using (var badForm = new MultipartFormDataContent())
            {
                foreach (var field in badIntent.GetProperty("fields").EnumerateObject()) badForm.Add(new StringContent(field.Value.GetString()!), field.Name);
                badForm.Add(new ByteArrayContent(eicar), "file", "eicar.txt");
                using var badPut = await s3Client.PostAsync(badIntent.GetProperty("url").GetString(), badForm);
                Assert.True(badPut.IsSuccessStatusCode);
            }
            var badComplete = await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseAId:D}/attachments/uploads/{badFileRef:D}/complete", new { });
            Assert.Equal(HttpStatusCode.OK, badComplete.StatusCode);
            var badJson = await badComplete.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(badJson.GetProperty("rejected").GetBoolean());
            Assert.Equal("files.malware_detected", badJson.GetProperty("reasonCode").GetString());
            Assert.Equal(HttpStatusCode.NotFound, (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseAId:D}/attachments/{badFileRef:D}")).StatusCode);

            // 3. Internal attachment & internal note hidden from portal customer
            var caseADetail = await (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseAId:D}")).Content.ReadFromJsonAsync<JsonElement>();
            Assert.DoesNotContain("INTERNAL-ONLY-NOTE-HIDDEN", caseADetail.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain(internalFileId.ToString("D"), caseADetail.GetProperty("attachments").GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(HttpStatusCode.NotFound, (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseAId:D}/attachments/{internalFileId:D}")).StatusCode);

            // 4. Real cross-customer isolation against persisted caseB and attachment
            var listJson = await (await portalClient.GetAsync("/api/v1/support/portal/cases")).Content.ReadFromJsonAsync<JsonElement>();
            Assert.DoesNotContain(caseBId.Value.ToString("D"), listJson.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(HttpStatusCode.NotFound, (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseBId:D}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseBId:D}/reply", new { text = "Unauthorized reply" }, ("Idempotency-Key", Guid.NewGuid().ToString()))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(portalClient, HttpMethod.Post, $"/api/v1/support/portal/cases/{caseBId:D}/attachments/upload-intents", new { fileName = "x.txt", contentType = "text/plain", sizeBytes = 1 })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await portalClient.GetAsync($"/api/v1/support/portal/cases/{caseBId:D}/attachments/{otherFileId:D}")).StatusCode);

            // 5. Independent API instance / API restart persistence verification
            using var factory2 = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString);
                builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
                builder.UseSetting("TODIR_FILES_BUCKET", bucket);
                builder.UseSetting("TODIR_FILES_PUBLIC_ENDPOINT", endpoint);
                builder.UseSetting("TODIR_FILES_ACCESS_KEY", accessKey);
                builder.UseSetting("TODIR_FILES_SECRET_KEY", secretKey);
                builder.UseSetting("TODIR_FILES_SCANNER_HOST", scannerHost);
                builder.UseSetting("TODIR_FILES_SCANNER_PORT", scannerPort);
            });
            var portalClient2 = factory2.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await LoginAsync(portalClient2, "portal-requester@atlas.com", password);
            var dlRes = await portalClient2.GetAsync($"/api/v1/support/portal/cases/{caseAId:D}/attachments/{uploadedFileRef:D}");
            Assert.Equal(HttpStatusCode.OK, dlRes.StatusCode);
            var dlUrl = (await dlRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("downloadUrl").GetString();
            Assert.Contains("X-Amz-Signature=", dlUrl, StringComparison.Ordinal);
            var downloaded = await s3Client.GetByteArrayAsync(dlUrl);
            Assert.Equal(uploadBytes, downloaded);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TODIR_FILES_BUCKET", previousBucket);
            if (caseAId is { } aId) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, aId);
            if (caseBId is { } bId) await DeleteCaseAsync(adminConnectionString, tenant.TenantId, bId);
        }
    }

    private sealed class ControlledPortalScannerState { public int Calls; }
    private sealed class ControlledPortalMalwareScanner(ControlledPortalScannerState state) : Core.Services.IPlatformFileMalwareScanner
    {
        public Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref state.Calls);
            if (call == 1) throw new Shared.Contracts.Platform.PlatformFileStorageUnavailableException();
            var text = System.Text.Encoding.ASCII.GetString(content.Span);
            return Task.FromResult(!text.Contains("EICAR-STANDARD-ANTIVIRUS-TEST-FILE", StringComparison.Ordinal));
        }
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email, password });
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static string SeedPassword() => Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD")
        ?? throw new InvalidOperationException("Set SEED_DEFAULT_PASSWORD for the canonical disposable development seed.");

    private static Process StartSupportAcceptanceWorker(string connectionString, string rabbitHost)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("The repository root could not be located for the Worker process.");
        var port = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT") ?? throw new InvalidOperationException("RabbitMQ port is required.");
        var worker = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet", "run --project backend/Worker/Worker.csproj -c Release --no-build --no-restore --no-launch-profile")
            {
                WorkingDirectory = repository.FullName, UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true
            }
        };
        worker.OutputDataReceived += (_, args) => { if (args.Data is not null) Console.WriteLine($"[Support Worker stdout] {args.Data}"); };
        worker.ErrorDataReceived += (_, args) => { if (args.Data is not null) Console.Error.WriteLine($"[Support Worker stderr] {args.Data}"); };
        worker.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development";
        worker.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString;
        worker.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = rabbitHost;
        worker.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = port;
        worker.StartInfo.Environment["TODIR_RABBITMQ_USER"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "eoe_accept";
        worker.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? throw new InvalidOperationException("RabbitMQ password is required.");
        worker.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        worker.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true";
        worker.Start(); worker.BeginOutputReadLine(); worker.BeginErrorReadLine();
        return worker;
    }

    private static void StopSupportAcceptanceWorker(Process worker)
    {
        if (!worker.HasExited) { try { worker.Kill(true); } catch { } worker.WaitForExit(30_000); }
        worker.Dispose();
    }

    private static async Task<bool> EventuallyAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition()) return true;
            await Task.Delay(TimeSpan.FromMilliseconds(400));
        }
        return await condition();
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

    private static async Task<(Guid IdentityId, Guid MembershipId)> ReadIdentityFactsAsync(string connectionString, Guid tenantId, string loginPrefix)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select i.id,m.id from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id and m.status='Active' where i.tenant_id=$1 and i.login_prefix=$2 and i.status='Active'", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(loginPrefix);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException($"The seeded active identity {loginPrefix} is unavailable.");
        return (reader.GetGuid(0), reader.GetGuid(1));
    }

    private static async Task<(Guid RoleId, string ScopeType, Guid? ScopeId)[]> ReadMembershipRoleAssignmentsAsync(string connectionString, Guid tenantId, Guid membershipId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select role_id,scope_type,scope_id from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(membershipId);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<(Guid RoleId, string ScopeType, Guid? ScopeId)>();
        while (await reader.ReadAsync()) rows.Add((reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2)));
        return rows.ToArray();
    }

    private static async Task<Guid?> ReadOtherEntityAsync(string connectionString, Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select id from platform.legal_entity where tenant_id=$1 and id<>(select id from platform.legal_entity where tenant_id=$1 order by id limit 1) order by id limit 1", connection);
        command.Parameters.AddWithValue(tenantId); var value = await command.ExecuteScalarAsync(); return value is Guid id ? id : null;
    }

    private static async Task<Guid> ReadForeignEntityAsync(string connectionString, Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select id from platform.legal_entity where tenant_id<>$1 order by tenant_id,id limit 1", connection);
        command.Parameters.AddWithValue(tenantId); var value = await command.ExecuteScalarAsync();
        return value is Guid id ? id : throw new InvalidOperationException("A second tenant legal entity is required for cross-tenant authorization acceptance.");
    }

    private static async Task<Guid> ReadNotificationIdAsync(string connectionString, Guid tenantId, Guid caseId, string semanticKey)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select id from platform.notification_occurrence where tenant_id=$1 and owner_module='support' and owner_entity_type='support_case' and owner_entity_id=$2 and semantic_key=$3", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(caseId); command.Parameters.AddWithValue(semanticKey);
        return (Guid)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("The Support informational notification occurrence was not persisted."));
    }

    private static async Task ExecuteSqlAsync(NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ReadNotificationRecipientCountAsync(string connectionString, Guid tenantId, Guid notificationId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from platform.notification_occurrence_recipient where tenant_id=$1 and notification_id=$2", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(notificationId); return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task DeleteNotificationFixtureAsync(string connectionString, Guid tenantId, Guid notificationId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var recipients = new NpgsqlCommand("delete from platform.notification_occurrence_recipient where tenant_id=$1 and notification_id=$2", connection, transaction))
        { recipients.Parameters.AddWithValue(tenantId); recipients.Parameters.AddWithValue(notificationId); await recipients.ExecuteNonQueryAsync(); }
        await using (var occurrence = new NpgsqlCommand("delete from platform.notification_occurrence where tenant_id=$1 and id=$2", connection, transaction))
        { occurrence.Parameters.AddWithValue(tenantId); occurrence.Parameters.AddWithValue(notificationId); await occurrence.ExecuteNonQueryAsync(); }
        await transaction.CommitAsync();
    }

    private static async Task<(Guid ExternalIdentityId, Guid PartyId, Guid SiteId, Guid SeededCaseId)> ReadPortalFactsAsync(string connectionString, Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select i.id,i.linked_party_id,c.site_id,c.id from business_support.support_external_identity i join business_support.support_portal_access_scope s on s.tenant_id=i.tenant_id and s.external_identity_id=i.id and s.role='Requester' and s.active join business_support.support_case c on c.tenant_id=i.tenant_id and c.requester_external_identity_id=i.id where i.tenant_id=$1 and i.normalized_address='seed-requester' and c.site_id is not null limit 1", connection);
        command.Parameters.AddWithValue(tenantId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The Support development seed is missing the portal requester scenario.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3));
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

    private static async Task<bool> EnsureQueueMembershipAsync(string connectionString, Guid tenantId, Guid queueId, Guid identityId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("insert into business_support.support_queue_member(tenant_id,queue_id,agent_id,capacity) values($1,$2,$3,5) on conflict do nothing returning 1", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(queueId); command.Parameters.AddWithValue(identityId);
        return await command.ExecuteScalarAsync() is not null;
    }

    private static async Task DeleteQueueMembershipAsync(string connectionString, Guid tenantId, Guid queueId, Guid identityId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("delete from business_support.support_queue_member where tenant_id=$1 and queue_id=$2 and agent_id=$3", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(queueId); command.Parameters.AddWithValue(identityId);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ReadSupportAssignmentEventCountAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from platform.outbox_message where tenant_id=$1 and message_type='SupportCaseAssignedV1' and payload->>'caseId'=$2", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(caseId.ToString("D"));
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task DeleteCaseAsync(string connectionString, Guid tenantId, Guid caseId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var table in new[] { "support_case_privacy_control", "support_case_attachment", "support_case_sla_pause", "support_case_sla_event", "support_case_sla", "support_case_csat", "support_escalation", "support_handoff", "support_phone_interaction", "support_case_reference", "support_case_routing_decision", "support_message", "support_case_assignment", "support_case_state_history", "support_conversation", "support_case" })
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

    private static async Task DeleteOwnerHandoffObjectsAsync(string connectionString, Guid tenantId, Guid? qualityIssueId, Guid? serviceRequestId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        if (qualityIssueId is { } issueId) { await using var issue = new NpgsqlCommand("delete from business_quality.quality_issue where tenant_id=$1 and id=$2", connection); issue.Parameters.AddWithValue(tenantId); issue.Parameters.AddWithValue(issueId); await issue.ExecuteNonQueryAsync(); }
        if (serviceRequestId is { } requestId) { await using var reference = new NpgsqlCommand("delete from business_service.service_external_reference where tenant_id=$1 and entity_id=$2", connection); reference.Parameters.AddWithValue(tenantId); reference.Parameters.AddWithValue(requestId); await reference.ExecuteNonQueryAsync(); await using var request = new NpgsqlCommand("delete from business_service.service_request where tenant_id=$1 and id=$2", connection); request.Parameters.AddWithValue(tenantId); request.Parameters.AddWithValue(requestId); await request.ExecuteNonQueryAsync(); }
    }

    private static async Task ForceSlaResolutionDueAsync(string connectionString, Guid tenantId, Guid caseId, DateTimeOffset dueAt)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("update business_support.support_case_sla set resolution_due_at=$1 where tenant_id=$2 and case_id=$3", connection);
        command.Parameters.AddWithValue(dueAt); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(caseId); await command.ExecuteNonQueryAsync();
    }

    private static async Task DeleteLegacyBatchAsync(string connectionString, Guid tenantId, Guid batchId)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select case_id from business_support.support_legacy_case_reference where tenant_id=$1 and batch_id=$2", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(batchId);
        var cases = new List<Guid>(); await using (var reader = await command.ExecuteReaderAsync()) while (await reader.ReadAsync()) cases.Add(reader.GetGuid(0));
        foreach (var sql in new[] { "delete from business_support.support_legacy_message_reference where tenant_id=$1 and batch_id=$2", "delete from business_support.support_legacy_case_reference where tenant_id=$1 and batch_id=$2" })
        {
            await using var references = new NpgsqlCommand(sql, connection); references.Parameters.AddWithValue(tenantId); references.Parameters.AddWithValue(batchId); await references.ExecuteNonQueryAsync();
        }
        foreach (var caseId in cases) await DeleteCaseAsync(connectionString, tenantId, caseId);
        foreach (var sql in new[] { "delete from business_support.support_legacy_import_row where tenant_id=$1 and batch_id=$2", "delete from business_support.support_legacy_import_batch where tenant_id=$1 and id=$2", "delete from platform.import_batch where tenant_id=$1 and id=$2" })
        {
            await using var cleanup = new NpgsqlCommand(sql, connection); cleanup.Parameters.AddWithValue(tenantId); cleanup.Parameters.AddWithValue(batchId); await cleanup.ExecuteNonQueryAsync();
        }
    }

    private sealed record CsrfResponse(string Token);

    private sealed class PortalIdentityClaimsTransformation(Guid externalIdentityId) : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (principal.Identity is ClaimsIdentity identity && !principal.HasClaim("external_identity_id", externalIdentityId.ToString("D")))
                identity.AddClaim(new Claim("external_identity_id", externalIdentityId.ToString("D")));
            return Task.FromResult(principal);
        }
    }
}
