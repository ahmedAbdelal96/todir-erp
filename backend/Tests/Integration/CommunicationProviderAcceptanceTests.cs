using System.Net;
using System.Net.Http.Headers;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Text;
using Core.Communication;
using Core.Services;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CommunicationProviderAcceptanceTests
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    [Fact]
    public async Task NotificationChannelPreferencesRemainIndependentPerMembershipAndLegalEntity()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication preference acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication preference acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the authorized Development tenant id for the P6 acceptance gate."));
        var entityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_ENTITY_ID") ?? throw new InvalidOperationException("Set the authorized Development legal entity id for the P6 acceptance gate."));
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        await using var members = new NpgsqlCommand("select distinct on(m.identity_id) m.id from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and m.status='Active' and i.status='Active' order by m.identity_id,m.id limit 2", admin);
        members.Parameters.AddWithValue(tenantId); var membershipIds = new List<Guid>();
        await using (var reader = await members.ExecuteReaderAsync()) while (await reader.ReadAsync()) membershipIds.Add(reader.GetGuid(0));
        Assert.Equal(2, membershipIds.Count);
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var store = new NpgsqlPlatformNotificationPreferenceStore(dataSource);
        var firstPrior = await store.GetAsync(new TenantId(tenantId), membershipIds[0], entityId);
        var secondPrior = await store.GetAsync(new TenantId(tenantId), membershipIds[1], entityId);
        try
        {
            await store.SaveAsync(new TenantId(tenantId), membershipIds[0], entityId, new(entityId, true, false));
            await store.SaveAsync(new TenantId(tenantId), membershipIds[1], entityId, new(entityId, false, true));
            Assert.Equal(new NotificationChannelPreferences(entityId, true, false), await store.GetAsync(new TenantId(tenantId), membershipIds[0], entityId));
            Assert.Equal(new NotificationChannelPreferences(entityId, false, true), await store.GetAsync(new TenantId(tenantId), membershipIds[1], entityId));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(new TenantId(tenantId), membershipIds[0], Guid.CreateVersion7(), new(Guid.CreateVersion7(), true, true)));
        }
        finally
        {
            await store.SaveAsync(new TenantId(tenantId), membershipIds[0], entityId, firstPrior);
            await store.SaveAsync(new TenantId(tenantId), membershipIds[1], entityId, secondPrior);
        }
    }

    [Fact]
    public async Task MetaAndTwilioAdaptersPersistAndCompleteThroughTheCommunicationGateway()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication provider acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication provider acceptance gate.");
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var tenantId = (Guid)(await new NpgsqlCommand("select id from platform.tenant where slug='atlas-trading'", admin).ExecuteScalarAsync() ?? throw new InvalidOperationException("Atlas tenant is missing."));
        var entityId = (Guid)(await new NpgsqlCommand("select id from platform.legal_entity where tenant_id=$1 and status='Active' order by code limit 1", admin) { Parameters = { new NpgsqlParameter { Value = tenantId } } }.ExecuteScalarAsync() ?? throw new InvalidOperationException("Atlas active entity is missing."));
        var metaId = Guid.CreateVersion7(); var twilioId = Guid.CreateVersion7();
        var handler = new RecordingProviderHandler();
        try
        {
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,legal_entity_id,usage_module,usage_key) values($1,$2,'WhatsApp','MetaWhatsApp','Meta acceptance','15550000000','meta-ref',127,true,$4,'support','case-update'),($1,$3,'WhatsApp','TwilioWhatsApp','Twilio acceptance','whatsapp:+15550000001','twilio-ref',127,true,$4,'support','case-update')", tenantId, metaId, twilioId, entityId);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var credentials = new AcceptanceCredentials();
            var gateway = new CommunicationGateway(dataSource, [new MetaWhatsAppAdapter(new AcceptanceFactory(handler), credentials), new TwilioWhatsAppAdapter(new AcceptanceFactory(handler), credentials)]);
            var meta = await gateway.SendAsync(new(new TenantId(tenantId), metaId, "201000000000", "Hello", null, null, "provider-meta-" + Guid.CreateVersion7().ToString("N"), LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            var twilio = await gateway.SendAsync(new(new TenantId(tenantId), twilioId, "+201000000001", "", "HX-approved-template", null, "provider-twilio-" + Guid.CreateVersion7().ToString("N"), TemplateLanguage: "{}", LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            var media = await gateway.SendAsync(new(new TenantId(tenantId), twilioId, "+201000000001", "", null, "https://cdn.example.test/file.pdf", "provider-media-" + Guid.CreateVersion7().ToString("N"), LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), meta.OperationId)).Status);
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), twilio.OperationId)).Status);
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), media.OperationId)).Status);
            Assert.Contains(handler.Requests, request => request.Authorization?.Scheme == "Bearer" && request.Body.Contains("\"type\":\"text\"", StringComparison.Ordinal));
            Assert.Contains(handler.Requests, request => request.Authorization?.Scheme == "Basic" && request.Body.Contains("ContentSid=HX-approved-template", StringComparison.Ordinal));
            Assert.Contains(handler.Requests, request => request.Body.Contains("MediaUrl=https%3A%2F%2Fcdn.example.test%2Ffile.pdf", StringComparison.Ordinal));
            Assert.Equal(3, await CountAsync(admin, "select count(*) from platform.communication_outbound_operation where tenant_id=$1 and account_id in ($2,$3) and status='Sent'", tenantId, metaId, twilioId));
        }
        finally
        {
            await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and source_module='communication'", tenantId);
            await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and account_id in ($2,$3)", tenantId, metaId, twilioId);
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id in ($2,$3)", tenantId, metaId, twilioId);
        }
    }

    [Fact]
    public async Task IdempotencyReplayIsSerializedAndConflictingPayloadIsRejected()
    {
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication provider acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the authorized Development tenant id for the P6 acceptance gate."));
        var entityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_ENTITY_ID") ?? throw new InvalidOperationException("Set the authorized Development legal entity id for the P6 acceptance gate."));
        var accountId = Guid.CreateVersion7();
        var request = new SendCommunicationRequest(new TenantId(tenantId), accountId, "201000000000", "same payload", null, null, "communication-replay-" + Guid.CreateVersion7().ToString("N"), LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update");
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var providerHandler = new RecordingProviderHandler();
        var gateway = new CommunicationGateway(dataSource, [new MetaWhatsAppAdapter(new AcceptanceFactory(providerHandler), new AcceptanceCredentials())]);
        var account = new CommunicationAccount(new TenantId(tenantId), accountId, CommunicationChannel.WhatsApp, CommunicationProvider.MetaWhatsApp, "Idempotency acceptance", "15550000000-" + accountId.ToString("N"), "meta-ref", CommunicationCapabilities.SendText, true, null, entityId, "support", "case-update");
        var accountCreated = false;
        try
        {
            await gateway.UpsertAccountAsync(account);
            accountCreated = true;
            var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => gateway.SendAsync(request)));
            Assert.Single(concurrent.Select(result => result.OperationId).Distinct());
            Assert.Single(concurrent, result => !result.AlreadyProcessed);
            var conflict = await Assert.ThrowsAsync<CommunicationException>(() => gateway.SendAsync(request with { Text = "different payload" }));
            Assert.Equal("communication.idempotency_payload_conflict", conflict.Code);
            var operationId = concurrent[0].OperationId;
            var dispatches = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => gateway.ProcessPendingAsync(new TenantId(tenantId), operationId)));
            Assert.All(dispatches, result => Assert.True(result.Status is CommunicationOperationStatus.Pending or CommunicationOperationStatus.Sent));
            Assert.Single(providerHandler.Requests);
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), operationId)).Status);
        }
        finally
        {
            if (accountCreated) await gateway.UpsertAccountAsync(account with { Enabled = false });
        }
    }

    [Fact]
    public async Task NotificationRecipientChannelIdentityDeduplicatesAndRevalidatesPermissionBeforeDelivery()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the P6 notification routing acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the P6 notification routing acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the Development tenant id for the P6 notification routing gate."));
        var entityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_ENTITY_ID") ?? throw new InvalidOperationException("Set the Development entity id for the P6 notification routing gate."));
        var membershipId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_BROWSER_MEMBERSHIP_ID") ?? throw new InvalidOperationException("Provision the dedicated P6 Development recipient fixture first."));
        var identityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_BROWSER_IDENTITY_ID") ?? throw new InvalidOperationException("Provision the dedicated P6 Development recipient fixture first."));
        var roleId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_BROWSER_ROLE_ID") ?? throw new InvalidOperationException("Provision the dedicated P6 Development recipient fixture first."));
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var supportCase = await ReadSupportCaseAsync(admin, tenantId, entityId);
        var firstNotificationId = Guid.CreateVersion7(); var secondNotificationId = Guid.CreateVersion7(); var policyId = Guid.CreateVersion7();
        var accountId = Guid.CreateVersion7(); var firstOperationIds = Array.Empty<Guid>(); Guid? secondOperationId = null; var permissionRemoved = false;
        await using var preferenceDataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var preferences = new NpgsqlPlatformNotificationPreferenceStore(preferenceDataSource);
        var previousPreferences = await preferences.GetAsync(new TenantId(tenantId), membershipId, entityId);
        using var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start(); var port = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var endpoint = $"http://127.0.0.1:{port}/email/";
        using var relay = new HttpListener(); relay.Prefixes.Add(endpoint); relay.Start();
        using var relayCancellation = new CancellationTokenSource(); var providerRequests = 0;
        var relayTask = Task.Run(async () =>
        {
            var context = await relay.GetContextAsync().WaitAsync(relayCancellation.Token);
            Interlocked.Increment(ref providerRequests); context.Response.StatusCode = 202;
            var response = Encoding.UTF8.GetBytes("{\"id\":\"p6-notification-delivery\"}"); context.Response.ContentLength64 = response.Length;
            await context.Response.OutputStream.WriteAsync(response, relayCancellation.Token); context.Response.Close();
        }, relayCancellation.Token);
        var account = new CommunicationAccount(new TenantId(tenantId), accountId, CommunicationChannel.Email, CommunicationProvider.Email,
            "P6 recipient identity fixture", "p6-recipient-owner@example.test", "p6-performance", CommunicationCapabilities.SendText,
            true, null, entityId, "support", "case-update");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TODIR_COMMUNICATION_EMAIL_ENDPOINT"] = endpoint, ["ASPNETCORE_ENVIRONMENT"] = "Development"
        }).Build();
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var gateway = new CommunicationGateway(dataSource, [new EmailCommunicationAdapter(new LoopbackClientFactory(), new AcceptanceCredentials(), configuration)]);
        try
        {
            await preferences.SaveAsync(new TenantId(tenantId), membershipId, entityId, new(entityId, true, false));
            await ExecuteAsync(admin, "insert into platform.notification_occurrence(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,semantic_key,title_key,summary_key) values($1,$2,$3,'support','support_case',$4,$5,$6,$7,'support.notifications.caseAssigned','support.notifications.caseAssignedSummary'),($1,$8,$3,'support','support_case',$4,$5,$6,$9,'support.notifications.caseAssigned','support.notifications.caseAssignedSummary')", tenantId, firstNotificationId, entityId, supportCase.CaseId, supportCase.RowVersion, policyId, $"p6-first-{firstNotificationId:N}", secondNotificationId, $"p6-second-{secondNotificationId:N}");
            await ExecuteAsync(admin, "insert into platform.notification_occurrence_recipient(tenant_id,notification_id,membership_id) values($1,$2,$3),($1,$4,$3)", tenantId, firstNotificationId, membershipId, secondNotificationId);
            await gateway.UpsertAccountAsync(account);

            var replays = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => gateway.SendAsync(new(new TenantId(tenantId), accountId,
                "p6-browser@example.test", "Authorized Support notification", null, null, $"p6-notification-replay-{index}-{Guid.CreateVersion7():N}",
                LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update", NotificationId: firstNotificationId, RecipientMembershipId: membershipId))));
            Assert.Single(replays.Select(item => item.OperationId).Distinct());
            Assert.Single(replays, item => !item.AlreadyProcessed);
            firstOperationIds = [replays[0].OperationId];
            var conflict = await Assert.ThrowsAsync<CommunicationException>(() => gateway.SendAsync(new(new TenantId(tenantId), accountId,
                "p6-browser@example.test", "Changed Support content", null, null, $"p6-notification-conflict-{Guid.CreateVersion7():N}",
                LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update", NotificationId: firstNotificationId, RecipientMembershipId: membershipId)));
            Assert.Equal("communication.notification_operation_payload_conflict", conflict.Code);
            var delivered = await gateway.ProcessPendingAsync(new TenantId(tenantId), replays[0].OperationId);
            Assert.Equal(CommunicationOperationStatus.Sent, delivered.Status);
            var deliveryStatuses = await gateway.ListNotificationDeliveryStatusesAsync(new TenantId(tenantId), membershipId, entityId, [firstNotificationId]);
            var recordedDelivery = Assert.Single(deliveryStatuses);
            Assert.Equal(firstNotificationId, recordedDelivery.NotificationId);
            Assert.Equal(CommunicationChannel.Email, recordedDelivery.Channel);
            Assert.Equal(CommunicationOperationStatus.Sent, recordedDelivery.Status);
            await relayTask.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, providerRequests);

            var second = await gateway.SendAsync(new(new TenantId(tenantId), accountId, "p6-browser@example.test", "Revocation race sample", null, null,
                $"p6-notification-revoke-{Guid.CreateVersion7():N}", LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update",
                NotificationId: secondNotificationId, RecipientMembershipId: membershipId));
            secondOperationId = second.OperationId;
            await ExecuteAsync(admin, "delete from platform.role_permission where tenant_id=$1 and role_id=$2 and permission_code='support.case.read'", tenantId, roleId);
            permissionRemoved = true;
            var denied = await gateway.ProcessPendingAsync(new TenantId(tenantId), second.OperationId);
            Assert.Equal(CommunicationOperationStatus.Failed, denied.Status);
            Assert.Equal("communication.notification_channel_not_eligible", denied.ErrorCode);
            var revokedDeliveryStatuses = await gateway.ListNotificationDeliveryStatusesAsync(new TenantId(tenantId), membershipId, entityId, [secondNotificationId]);
            Assert.Empty(revokedDeliveryStatuses);
            Assert.Equal(1, providerRequests);

            await ExecuteAsync(admin, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'support.case.read') on conflict do nothing", tenantId, roleId);
            permissionRemoved = false;
            var inbox = new NpgsqlPlatformNotificationInboxCapability(dataSource, TimeProvider.System);
            var page = await inbox.GetAsync(new TenantId(tenantId), identityId, membershipId, entityId, null, null, 25);
            Assert.Contains(page.Items, item => item.Id == firstNotificationId);
            Assert.Contains(page.Items, item => item.Id == secondNotificationId);
        }
        finally
        {
            if (permissionRemoved) await ExecuteAsync(admin, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'support.case.read') on conflict do nothing", tenantId, roleId);
            relayCancellation.Cancel();
            try { relay.Stop(); } catch (ObjectDisposedException) { }
            try { await relayTask; } catch (Exception) { }
            var operationIds = secondOperationId is { } secondId ? firstOperationIds.Append(secondId).ToArray() : firstOperationIds;
            if (operationIds.Length > 0)
            {
                await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and source_module='communication' and message_type='CommunicationOutboundRequestedV1' and payload->>'OperationId'=any($2)", tenantId, operationIds.Select(id => id.ToString("D")).ToArray());
                await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and id=any($2)", tenantId, operationIds);
            }
            await ExecuteAsync(admin, "delete from platform.notification_occurrence_recipient where tenant_id=$1 and notification_id=any($2)", tenantId, new[] { firstNotificationId, secondNotificationId });
            await ExecuteAsync(admin, "delete from platform.notification_occurrence where tenant_id=$1 and id=any($2)", tenantId, new[] { firstNotificationId, secondNotificationId });
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id=$2 and display_name='P6 recipient identity fixture'", tenantId, accountId);
            await preferences.SaveAsync(new TenantId(tenantId), membershipId, entityId, previousPreferences);
        }
    }

    [Fact]
    public async Task UnknownProviderOutcomeRemainsNonReplayable()
    {
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication provider acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the authorized Development tenant id for the P6 acceptance gate."));
        var entityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_ENTITY_ID") ?? throw new InvalidOperationException("Set the authorized Development legal entity id for the P6 acceptance gate."));
        var accountId = Guid.CreateVersion7();
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var providerHandler = new RecordingProviderHandler(HttpStatusCode.InternalServerError);
        var gateway = new CommunicationGateway(dataSource, [new MetaWhatsAppAdapter(new AcceptanceFactory(providerHandler), new AcceptanceCredentials())]);
        var account = new CommunicationAccount(new TenantId(tenantId), accountId, CommunicationChannel.WhatsApp, CommunicationProvider.MetaWhatsApp, "Unknown outcome acceptance", "15550000000-" + accountId.ToString("N"), "meta-ref", CommunicationCapabilities.SendText, true, null, entityId, "support", "case-update");
        var accountCreated = false;
        try
        {
            await gateway.UpsertAccountAsync(account);
            accountCreated = true;
            var queued = await gateway.SendAsync(new(new TenantId(tenantId), accountId, "201000000000", "uncertain payload", null, null, "communication-unknown-" + Guid.CreateVersion7().ToString("N"), LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            Assert.Equal(CommunicationOperationStatus.Unknown, (await gateway.ProcessPendingAsync(new TenantId(tenantId), queued.OperationId)).Status);
            Assert.Equal(CommunicationOperationStatus.Unknown, (await gateway.ProcessPendingAsync(new TenantId(tenantId), queued.OperationId)).Status);
            Assert.Single(providerHandler.Requests);
        }
        finally
        {
            if (accountCreated) await gateway.UpsertAccountAsync(account with { Enabled = false });
        }
    }

    [Fact]
    public async Task RepresentativeEmailDispatchBatchRecordsLatencyThroughputCommandsAndErrors()
    {
        const int sampleCount = 50;
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the P6 dispatch performance acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the P6 dispatch performance acceptance gate.");
        var tenantId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_TENANT_ID") ?? throw new InvalidOperationException("Set the Development tenant id for the P6 dispatch performance gate."));
        var entityId = Guid.Parse(Environment.GetEnvironmentVariable("TODIR_P6_TEST_ENTITY_ID") ?? throw new InvalidOperationException("Set the Development entity id for the P6 dispatch performance gate."));
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        using var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start(); var port = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var endpoint = $"http://127.0.0.1:{port}/email/";
        using var relay = new HttpListener(); relay.Prefixes.Add(endpoint); relay.Start();
        using var relayCancellation = new CancellationTokenSource();
        var providerRequests = 0;
        var relayTask = Task.Run(async () =>
        {
            for (var index = 0; index < sampleCount; index++)
            {
                var context = await relay.GetContextAsync().WaitAsync(relayCancellation.Token);
                Interlocked.Increment(ref providerRequests);
                context.Response.StatusCode = 202;
                context.Response.ContentType = "application/json";
                var response = Encoding.UTF8.GetBytes("{\"id\":\"p6-controlled-accepted\"}");
                context.Response.ContentLength64 = response.Length;
                await context.Response.OutputStream.WriteAsync(response, relayCancellation.Token);
                context.Response.Close();
            }
        }, relayCancellation.Token);

        var accountId = Guid.CreateVersion7();
        var account = new CommunicationAccount(new TenantId(tenantId), accountId, CommunicationChannel.Email, CommunicationProvider.Email,
            "P6 dispatch performance fixture", "p6-dispatch@example.test", "p6-performance", CommunicationCapabilities.SendText,
            true, null, entityId, "support", "case-update");
        var sourceBuilder = new NpgsqlDataSourceBuilder(runtimeConnectionString);
        await using var dataSource = sourceBuilder.Build();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TODIR_COMMUNICATION_EMAIL_ENDPOINT"] = endpoint,
            ["ASPNETCORE_ENVIRONMENT"] = "Development"
        }).Build();
        var credentials = new AcceptanceCredentials();
        var gateway = new CommunicationGateway(dataSource, [new EmailCommunicationAdapter(new LoopbackClientFactory(), credentials, configuration)]);
        var operationIds = new List<Guid>(sampleCount);
        var latencies = new double[sampleCount];
        var errors = 0;
        var commandCount = 0;
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = _ => Interlocked.Increment(ref commandCount)
        };
        try
        {
            await gateway.UpsertAccountAsync(account);
            ActivitySource.AddActivityListener(activityListener);
            var total = Stopwatch.StartNew();
            await Task.WhenAll(Enumerable.Range(0, sampleCount).Select(async index =>
            {
                var elapsed = Stopwatch.StartNew();
                try
                {
                    var request = new SendCommunicationRequest(new TenantId(tenantId), accountId, $"p6-recipient-{index}@example.test", "Controlled P6 performance sample", null, null,
                        $"p6-dispatch-perf-{Guid.CreateVersion7():N}", LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update");
                    var queued = await gateway.SendAsync(request);
                    lock (operationIds) operationIds.Add(queued.OperationId);
                    var result = await gateway.ProcessPendingAsync(new TenantId(tenantId), queued.OperationId);
                    elapsed.Stop(); latencies[index] = elapsed.Elapsed.TotalMilliseconds;
                    if (result.Status != CommunicationOperationStatus.Sent) Interlocked.Increment(ref errors);
                }
                catch { elapsed.Stop(); latencies[index] = elapsed.Elapsed.TotalMilliseconds; Interlocked.Increment(ref errors); }
            }));
            total.Stop();
            await relayTask.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(sampleCount, providerRequests);
            Assert.Equal(0, errors);

            Array.Sort(latencies);
            static double Percentile(double[] sorted, double percentile) => sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * percentile) - 1, 0, sorted.Length - 1)];
            var artifact = new
            {
                measuredAtUtc = DateTimeOffset.UtcNow,
                provider = "controlled-local-email-relay",
                sampleCount,
                providerRequests,
                errors,
                totalElapsedMs = Math.Round(total.Elapsed.TotalMilliseconds, 2),
                operationsPerSecond = Math.Round(sampleCount / total.Elapsed.TotalSeconds, 2),
                perOperationMs = new { p50 = Math.Round(Percentile(latencies, .50), 2), p95 = Math.Round(Percentile(latencies, .95), 2), p99 = Math.Round(Percentile(latencies, .99), 2) },
                databaseCommandCount = commandCount,
                databaseCommandsPerOperation = Math.Round((double)commandCount / sampleCount, 2)
            };
            var artifactPath = Environment.GetEnvironmentVariable("TODIR_P6_PERFORMANCE_ARTIFACT") ?? throw new InvalidOperationException("Set TODIR_P6_PERFORMANCE_ARTIFACT to an ignored local artifact path.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(artifactPath))!);
            await File.WriteAllTextAsync(artifactPath, JsonSerializer.Serialize(artifact, IndentedJsonOptions));
            Assert.True(commandCount > 0, "Npgsql command activities must be captured for the measured dispatch batch.");
        }
        finally
        {
            relayCancellation.Cancel();
            try { relay.Stop(); } catch (ObjectDisposedException) { }
            try { await relayTask; } catch (Exception) { }
            if (operationIds.Count > 0)
            {
                var ids = operationIds.ToArray();
                await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and source_module='communication' and message_type='CommunicationOutboundRequestedV1' and payload->>'OperationId'=any($2)", tenantId, ids.Select(x => x.ToString("D")).ToArray());
                await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and id=any($2)", tenantId, ids);
            }
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id=$2 and display_name='P6 dispatch performance fixture'", tenantId, accountId);
        }
    }

    private sealed class AcceptanceCredentials : ICommunicationCredentialResolver
    {
        public CommunicationProviderCredentials? Resolve(string reference, CommunicationProvider provider) => reference switch
        { "meta-ref" => new("meta-token", null, null), "twilio-ref" => new(null, "AC123", "twilio-token"), "p6-performance" => new("local-relay-token", null, null), _ => null };
    }
    private sealed class AcceptanceFactory(HttpMessageHandler handler) : IHttpClientFactory { public HttpClient CreateClient(string _) => new(handler, false) { BaseAddress = new Uri("https://provider.example.test") }; }
    private sealed class LoopbackClientFactory : IHttpClientFactory { public HttpClient CreateClient(string _) => new(); }
    private sealed class RecordingProviderHandler(HttpStatusCode responseStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new(request.Headers.Authorization, body));
            return request.RequestUri?.AbsolutePath.Contains("2010-04-01", StringComparison.Ordinal) == true
                ? new(responseStatus) { Content = new StringContent("{\"sid\":\"SM-acceptance\"}") }
                : new(responseStatus) { Content = new StringContent(responseStatus == HttpStatusCode.OK ? "{\"messages\":[{\"id\":\"wamid-acceptance\"}]}" : "{}") };
        }
    }
    private sealed record CapturedRequest(AuthenticationHeaderValue? Authorization, string Body);
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values) { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); await command.ExecuteNonQueryAsync(); }
    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql, params object[] values) { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); return (long)(await command.ExecuteScalarAsync() ?? 0L); }
    private static async Task<(Guid CaseId, long RowVersion)> ReadSupportCaseAsync(NpgsqlConnection connection, Guid tenantId, Guid entityId)
    {
        await using var command = new NpgsqlCommand("select id,row_version from business_support.support_case where tenant_id=$1 and legal_entity_id=$2 order by created_at desc limit 1", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(entityId); await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The canonical Development support case fixture is unavailable.");
        return (reader.GetGuid(0), reader.GetInt64(1));
    }
}
