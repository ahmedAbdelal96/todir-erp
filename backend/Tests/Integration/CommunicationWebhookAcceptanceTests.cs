extern alias WorkerAssembly;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Core.Communication;
using Core.Messaging;
using MassTransit;
using Modules.Support.Repositories;
using Npgsql;
using RabbitMQ.Client;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;
using WorkerAssembly::Worker;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CommunicationWebhookAcceptanceTests
{
    [Fact]
    public async Task OutboundCommunicationFlowsThroughBrokerInboxAndBusinessOutcome()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication acceptance gate.");
        var rabbitHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "127.0.0.1";
        var rabbitPort = int.TryParse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT"), out var port) ? port : 5672;
        var rabbitUser = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var rabbitPassword = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? "todir-dev-only";
        var rabbitVHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var tenantId = await ReadTenantAsync(admin); var entityId = await ReadEntityAsync(admin, tenantId); var accountId = Guid.CreateVersion7(); Process? worker = null; IBusControl? bus = null; Guid? outboxMessageId = null;
        using var relay = new HttpListener();
        using var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start(); var relayPort = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var relayEndpoint = $"http://127.0.0.1:{relayPort}/email/"; relay.Prefixes.Add(relayEndpoint); relay.Start();
        using var relayCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var relayTask = Task.Run(async () =>
        {
            var context = await relay.GetContextAsync().WaitAsync(relayCancellation.Token);
            if (context.Request.Headers["Authorization"] != "Bearer p6-controlled-relay-token") throw new InvalidOperationException("Controlled Email relay authorization was not supplied.");
            using var body = new StreamReader(context.Request.InputStream);
            var payload = await body.ReadToEndAsync(relayCancellation.Token);
            if (!payload.Contains("customer@example.test", StringComparison.Ordinal)) throw new InvalidOperationException("Controlled Email relay payload omitted its recipient.");
            context.Response.StatusCode = (int)HttpStatusCode.Accepted; context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"id\":\"p6-email-accepted\"}"), relayCancellation.Token); context.Response.Close();
        }, relayCancellation.Token);
        try
        {
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,legal_entity_id,usage_module,usage_key) values($1,$2,'Email','Email','Acceptance email','support@example.test','secret-ref',1,true,$3,'support','case-update')", tenantId, accountId, entityId);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var gateway = new CommunicationGateway(dataSource, [new EmailCommunicationAdapter()]);
            var requested = await gateway.SendAsync(new(new TenantId(tenantId), accountId, "customer@example.test", "Outbound acceptance", null, null, $"outbound-worker-{Guid.CreateVersion7():N}", LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            Assert.Equal(CommunicationOperationStatus.Pending, requested.Status);
            var outbox = await ReadOutboundMessageAsync(admin, tenantId, requested.OperationId);
            outboxMessageId = outbox.MessageId;

            worker = StartWorker(runtimeConnectionString, rabbitHost, rabbitPort, rabbitUser, rabbitPassword, rabbitVHost, relayEndpoint, "p6-controlled-relay-token");
            var rabbitFactory = new ConnectionFactory { HostName = rabbitHost, Port = rabbitPort, VirtualHost = rabbitVHost, UserName = rabbitUser, Password = rabbitPassword };
            await using (var rabbitConnection = await rabbitFactory.CreateConnectionAsync())
            {
                var declared = false;
                for (var attempt = 0; attempt < 40; attempt++)
                {
                    try { await using var channel = await rabbitConnection.CreateChannelAsync(); await channel.QueueDeclarePassiveAsync(CommunicationOutboundConsumer.EndpointName); declared = true; break; }
                    catch { await Task.Delay(500); }
                }
                Assert.True(declared, "Worker failed to declare the Communication outbound queue within 20 seconds.");
            }
            var hostUri = new UriBuilder("rabbitmq", rabbitHost) { Port = rabbitPort, Path = $"/{Uri.EscapeDataString(rabbitVHost.StartsWith('/') ? rabbitVHost : "/" + rabbitVHost)}" }.Uri;
            var message = new OutboxPublishedMessage(outbox.MessageId, "CommunicationOutboundRequestedV1", outbox.Payload, new TenantId(tenantId), outbox.OccurredAt, outbox.CorrelationId, outbox.CausationId, "communication", null);
            var failed = false;
            for (var attempt = 0; attempt < 240; attempt++)
            {
                if (await ReadOutboxStatusAsync(admin, tenantId, outbox.MessageId) == "Published" &&
                    await ReadStatusAsync(admin, tenantId, requested.OperationId) == "Sent" &&
                    await ReadInboxProcessedAsync(admin, tenantId, outbox.MessageId)) { failed = true; break; }
                await Task.Delay(500);
            }
            var finalOutboxStatus = await ReadOutboxStatusAsync(admin, tenantId, outbox.MessageId);
            var finalBusinessStatus = await ReadStatusAsync(admin, tenantId, requested.OperationId);
            var finalInboxProcessed = await ReadInboxProcessedAsync(admin, tenantId, outbox.MessageId);
            Assert.True(failed, $"Worker did not publish the committed Outbox event, deliver through the controlled Email relay and complete Inbox processing. outbox={finalOutboxStatus ?? "missing"}; business={finalBusinessStatus ?? "missing"}; inboxProcessed={finalInboxProcessed}.");
            Assert.Equal("Sent", finalBusinessStatus);
            await relayTask;
            bus = Bus.Factory.CreateUsingRabbitMq(cfg => cfg.Host(hostUri, h => { h.Username(rabbitUser); h.Password(rabbitPassword); })); await bus.StartAsync();
            await bus.Publish(message);
            await Task.Delay(1000);
            Assert.Equal(1, await ReadInboxCountAsync(admin, tenantId, outbox.MessageId));
        }
        finally
        {
            if (bus is not null) await bus.StopAsync();
            await StopWorkerAsync(worker);
            relayCancellation.Cancel();
            if (outboxMessageId is { } messageId)
            {
                await ExecuteAsync(admin, "delete from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", tenantId, CommunicationOutboundConsumer.EndpointName, messageId);
                await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and id=$2", tenantId, messageId);
            }
            await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2", tenantId, accountId);
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id=$2", tenantId, accountId);
        }
    }

    [Fact]
    public async Task WorkerCrashAfterInboxClaimRedeliversAndDoesNotRepeatUncertainProviderCall()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication recovery acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication recovery acceptance gate.");
        var rabbitHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "127.0.0.1";
        var rabbitPort = int.TryParse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT"), out var port) ? port : 5672;
        var rabbitUser = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var rabbitPassword = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? throw new InvalidOperationException("The configured Development RabbitMQ credential is required.");
        var rabbitVHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var tenantId = await ReadTenantAsync(admin); var entityId = await ReadEntityAsync(admin, tenantId); var accountId = Guid.CreateVersion7();
        Process? worker = null; Process? recoveryWorker = null; Guid? outboxMessageId = null;
        using var relay = new HttpListener();
        using var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start(); var relayPort = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var relayEndpoint = $"http://127.0.0.1:{relayPort}/email/"; relay.Prefixes.Add(relayEndpoint); relay.Start();
        using var relayCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var providerEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var relayTask = Task.Run(async () =>
        {
            try
            {
                var context = await relay.GetContextAsync().WaitAsync(relayCancellation.Token);
                if (context.Request.Headers["Authorization"] != "Bearer p6-crash-relay-token") throw new InvalidOperationException("Controlled Email relay authorization was not supplied.");
                providerEntered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, relayCancellation.Token);
            }
            catch (OperationCanceledException) when (relayCancellation.IsCancellationRequested) { }
            catch (HttpListenerException) when (relayCancellation.IsCancellationRequested) { }
        }, relayCancellation.Token);
        try
        {
            var requestId = Guid.CreateVersion7();
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,legal_entity_id,usage_module,usage_key) values($1,$2,'Email','Email','Crash recovery acceptance','support@example.test','secret-ref',1,true,$3,'support','case-update')", tenantId, accountId, entityId);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var gateway = new CommunicationGateway(dataSource, [new EmailCommunicationAdapter()]);
            var requested = await gateway.SendAsync(new(new TenantId(tenantId), accountId, "customer@example.test", "Crash recovery acceptance", null, null, $"outbound-crash-{Guid.CreateVersion7():N}", LegalEntityId: entityId, UsageModule: "support", UsageKey: "case-update"));
            var outbox = await ReadOutboundMessageAsync(admin, tenantId, requested.OperationId); outboxMessageId = outbox.MessageId;
            worker = StartWorker(runtimeConnectionString, rabbitHost, rabbitPort, rabbitUser, rabbitPassword, rabbitVHost, relayEndpoint, "p6-crash-relay-token");
            await providerEntered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await WaitUntilAsync(async () => await ReadInboxClaimedAsync(admin, tenantId, outbox.MessageId), TimeSpan.FromSeconds(15));
            Assert.Equal("Pending", await ReadStatusAsync(admin, tenantId, requested.OperationId));
            Assert.Equal("ExternalAttempted", await ReadDispatchStateAsync(admin, tenantId, requested.OperationId));
            await StopWorkerAsync(worker); worker = null;

            await ExecuteAsync(admin, "update platform.inbox_message set lease_until=now()-interval '1 second' where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3 and processed_at is null", tenantId, CommunicationOutboundConsumer.EndpointName, outbox.MessageId);
            await ExecuteAsync(admin, "update platform.communication_outbound_operation set dispatch_lease_until=now()-interval '1 second' where tenant_id=$1 and id=$2 and dispatch_state='ExternalAttempted'", tenantId, requested.OperationId);
            recoveryWorker = StartWorker(runtimeConnectionString, rabbitHost, rabbitPort, rabbitUser, rabbitPassword, rabbitVHost, relayEndpoint, "p6-crash-relay-token");
            await WaitUntilAsync(async () => await ReadInboxProcessedAsync(admin, tenantId, outbox.MessageId) && await ReadStatusAsync(admin, tenantId, requested.OperationId) == "Unknown", TimeSpan.FromSeconds(30));
            Assert.Equal(1, await CountAsync(admin, "select attempt_count from platform.communication_outbound_operation where tenant_id=$1 and id=$2", tenantId, requested.OperationId));
            Assert.Equal(1, await CountAsync(admin, "select count(*) from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2", tenantId, accountId));
        }
        finally
        {
            relayCancellation.Cancel();
            await StopWorkerAsync(worker); await StopWorkerAsync(recoveryWorker);
            try { await relayTask; } catch (OperationCanceledException) { }
            if (outboxMessageId is { } messageId)
            {
                await ExecuteAsync(admin, "delete from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", tenantId, CommunicationOutboundConsumer.EndpointName, messageId);
                await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and id=$2", tenantId, messageId);
            }
            await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2", tenantId, accountId);
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id=$2", tenantId, accountId);
        }
    }

    [Fact]
    public async Task InboundAndDeliveryEventsAreDurableIdempotentAndMonotonic()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication acceptance gate.");
        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync();
        var tenantId = await ReadTenantAsync(admin);
        var accountId = Guid.CreateVersion7();
        var inboundEvent = $"communication-test-event-{Guid.CreateVersion7():N}";
        var deliveryEvent = $"communication-test-delivery-{Guid.CreateVersion7():N}";
        var outboundReference = $"wamid-test-{Guid.CreateVersion7():N}";
        var sender = $"1555{accountId.ToString("N")[..10]}";
        Guid? supportCaseId = null;
        try
        {
            await ExecuteAsync(admin, "select set_config('app.tenant_id',$1::text,true)", tenantId);
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled) values($1,$2,'WhatsApp','MetaWhatsApp','Acceptance account','15550000000','secret-ref',127,true)", tenantId, accountId);
            await ExecuteAsync(admin, "insert into platform.communication_outbound_operation(tenant_id,id,account_id,channel,provider,idempotency_key,recipient,text_body,status,provider_reference,created_at) values($1,$2,$3,'WhatsApp','MetaWhatsApp',$4,'15550000001','hello','Sent',$5,now())", tenantId, Guid.CreateVersion7(), accountId, $"outbound-{Guid.CreateVersion7():N}", outboundReference);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var service = new CommunicationInboundService(dataSource);
            var inbound = new NormalizedInboundCommunication(CommunicationProvider.MetaWhatsApp, "15550000000", inboundEvent, sender, "15550000000", "Customer message", DateTimeOffset.UtcNow, "wamid-inbound");
            var first = await service.AcceptAsync(new TenantId(tenantId), accountId, inbound, CancellationToken.None);
            var duplicate = await service.AcceptAsync(new TenantId(tenantId), accountId, inbound, CancellationToken.None);
            Assert.False(first.AlreadyAccepted);
            Assert.True(duplicate.AlreadyAccepted);
            Assert.Equal(first.EventId, duplicate.EventId);
            var support = new SupportRepository(dataSource);
            await support.ApplyInboundAsync(new TenantId(tenantId), inbound, CancellationToken.None);
            await support.ApplyInboundAsync(new TenantId(tenantId), inbound, CancellationToken.None);
            await using (var supportFacts = new NpgsqlCommand("select c.id, (select count(*) from business_support.support_conversation where tenant_id=$1 and external_thread_key=$2), (select count(*) from business_support.support_message where tenant_id=$1 and idempotency_key=$3) from business_support.support_case c where c.tenant_id=$1 and c.creation_idempotency_key=$4", admin))
            {
                supportFacts.Parameters.AddWithValue(tenantId); supportFacts.Parameters.AddWithValue($"MetaWhatsApp:15550000000:{sender}"); supportFacts.Parameters.AddWithValue($"communication:MetaWhatsApp:{inboundEvent}"); supportFacts.Parameters.AddWithValue($"inbound:MetaWhatsApp:{inboundEvent}");
                await using var supportReader = await supportFacts.ExecuteReaderAsync();
                Assert.True(await supportReader.ReadAsync());
                supportCaseId = supportReader.GetGuid(0);
                Assert.Equal(1, supportReader.GetInt64(1));
                Assert.Equal(1, supportReader.GetInt64(2));
            }

            var delivered = await service.ApplyDeliveryAsync(new TenantId(tenantId), accountId, CommunicationProvider.MetaWhatsApp, deliveryEvent, outboundReference, CommunicationOperationStatus.Delivered, DateTimeOffset.UtcNow, CancellationToken.None);
            var stale = await service.ApplyDeliveryAsync(new TenantId(tenantId), accountId, CommunicationProvider.MetaWhatsApp, $"{deliveryEvent}-older", outboundReference, CommunicationOperationStatus.Sent, DateTimeOffset.UtcNow.AddMinutes(-1), CancellationToken.None);
            var deliveryDuplicate = await service.ApplyDeliveryAsync(new TenantId(tenantId), accountId, CommunicationProvider.MetaWhatsApp, deliveryEvent, outboundReference, CommunicationOperationStatus.Delivered, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(CommunicationOperationStatus.Delivered, delivered.Status);
            Assert.Equal(CommunicationOperationStatus.Delivered, stale.Status);
            Assert.True(deliveryDuplicate.AlreadyAccepted, $"Duplicate delivery result was not accepted: status={deliveryDuplicate.Status}; operationFound={deliveryDuplicate.OperationFound}.");

            await using var facts = new NpgsqlCommand("select (select count(*) from platform.communication_inbound_event where tenant_id=$1 and provider_event_reference=$2), (select count(*) from platform.communication_delivery_event where tenant_id=$1 and provider_message_reference=$3), (select count(*) from platform.outbox_message where tenant_id=$1 and message_type='CommunicationInboundAcceptedV1' and correlation_id=$4), (select status from platform.communication_outbound_operation where tenant_id=$1 and provider_reference=$3)", admin);
            facts.Parameters.AddWithValue(tenantId); facts.Parameters.AddWithValue(inboundEvent); facts.Parameters.AddWithValue(outboundReference); facts.Parameters.AddWithValue(first.EventId);
            await using var reader = await facts.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt64(0));
            Assert.Equal(2, reader.GetInt64(1));
            Assert.Equal(1, reader.GetInt64(2));
            Assert.Equal("Delivered", reader.GetString(3));
        }
        finally
        {
            if (supportCaseId is { } caseId)
            {
                foreach (var table in new[] { "support_message", "support_case_state_history", "support_conversation", "support_case" })
                    await ExecuteAsync(admin, $"delete from business_support.{table} where tenant_id=$1 and {(table == "support_case" ? "id" : "case_id")}=$2", tenantId, caseId);
            }
            await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and message_type='CommunicationInboundAcceptedV1' and payload->>'providerEventReference'=$2", tenantId, inboundEvent);
            await ExecuteAsync(admin, "delete from platform.communication_delivery_event where tenant_id=$1 and account_id=$2", tenantId, accountId);
            await ExecuteAsync(admin, "delete from platform.communication_inbound_event where tenant_id=$1 and account_id=$2", tenantId, accountId);
            await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and account_id=$2", tenantId, accountId);
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id=$2", tenantId, accountId);
        }
    }

    private static async Task<Guid> ReadTenantAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("select id from platform.tenant where slug='atlas-trading'", connection);
        return (Guid)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Atlas tenant is missing."));
    }

    private static async Task<Guid> ReadEntityAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = new NpgsqlCommand("select id from platform.legal_entity where tenant_id=$1 and status='Active' order by code limit 1", connection);
        command.Parameters.AddWithValue(tenantId);
        return (Guid)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Atlas active legal entity is missing."));
    }

    private static async Task<(Guid MessageId, string Payload, DateTimeOffset OccurredAt, Guid CorrelationId, Guid CausationId)> ReadOutboundMessageAsync(NpgsqlConnection connection, Guid tenantId, Guid operationId)
    {
        await using var command = new NpgsqlCommand("select m.id,m.payload::text,m.occurred_at,m.correlation_id,m.causation_id from platform.outbox_message m where m.tenant_id=$1 and m.message_type='CommunicationOutboundRequestedV1' and m.payload->>'OperationId'=$2 order by m.occurred_at desc limit 1", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(operationId.ToString("D")); await using var reader = await command.ExecuteReaderAsync(); if (!await reader.ReadAsync()) throw new InvalidOperationException("Communication outbound outbox message is missing."); return (reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetGuid(3), reader.GetGuid(4));
    }

    private static async Task<string?> ReadStatusAsync(NpgsqlConnection connection, Guid tenantId, Guid operationId)
    {
        await using var command = new NpgsqlCommand("select status from platform.communication_outbound_operation where tenant_id=$1 and id=$2", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(operationId); return await command.ExecuteScalarAsync() as string;
    }

    private static async Task<string?> ReadOutboxStatusAsync(NpgsqlConnection connection, Guid tenantId, Guid messageId)
    {
        await using var command = new NpgsqlCommand("select status from platform.outbox_message where tenant_id=$1 and id=$2", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(messageId); return await command.ExecuteScalarAsync() as string;
    }

    private static async Task<bool> ReadInboxProcessedAsync(NpgsqlConnection connection, Guid tenantId, Guid messageId)
    {
        await using var command = new NpgsqlCommand("select processed_at is not null from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(CommunicationOutboundConsumer.EndpointName); command.Parameters.AddWithValue(messageId); return (bool?)await command.ExecuteScalarAsync() == true;
    }

    private static async Task<bool> ReadInboxClaimedAsync(NpgsqlConnection connection, Guid tenantId, Guid messageId)
    {
        await using var command = new NpgsqlCommand("select exists(select 1 from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3 and processed_at is null and lease_until>now())", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(CommunicationOutboundConsumer.EndpointName); command.Parameters.AddWithValue(messageId);
        return (bool?)await command.ExecuteScalarAsync() == true;
    }

    private static async Task<string?> ReadDispatchStateAsync(NpgsqlConnection connection, Guid tenantId, Guid operationId)
    {
        await using var command = new NpgsqlCommand("select dispatch_state from platform.communication_outbound_operation where tenant_id=$1 and id=$2", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(operationId); return await command.ExecuteScalarAsync() as string;
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            if (await predicate()) return;
            await Task.Delay(100);
        }
        Assert.Fail($"Condition was not met within {timeout}.");
    }

    private static async Task<long> ReadInboxCountAsync(NpgsqlConnection connection, Guid tenantId, Guid messageId)
    {
        await using var command = new NpgsqlCommand("select count(*) from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(CommunicationOutboundConsumer.EndpointName); command.Parameters.AddWithValue(messageId); return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static Process StartWorker(string connectionString, string rabbitHost, int rabbitPort, string rabbitUser, string rabbitPassword, string rabbitVHost, string emailEndpoint, string emailToken)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("The repository root could not be located for the Worker process.");
        var worker = new Process { StartInfo = new ProcessStartInfo("dotnet", "run --project backend/Worker/Worker.csproj --no-build --no-restore --no-launch-profile") { WorkingDirectory = repository.FullName, UseShellExecute = false, RedirectStandardOutput = false, RedirectStandardError = false, CreateNoWindow = true } };
        worker.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development"; worker.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString; worker.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = rabbitHost; worker.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = rabbitPort.ToString(System.Globalization.CultureInfo.InvariantCulture); worker.StartInfo.Environment["TODIR_RABBITMQ_USER"] = rabbitUser; worker.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = rabbitPassword; worker.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = rabbitVHost; worker.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true"; worker.StartInfo.Environment["TODIR_COMMUNICATION_EMAIL_ENDPOINT"] = emailEndpoint; worker.StartInfo.Environment["TODIR_COMMUNICATION_EMAIL_CREDENTIAL"] = System.Text.Json.JsonSerializer.Serialize(new CommunicationProviderCredentials(emailToken, null, null)); worker.Start(); return worker;
    }

    private static async Task StopWorkerAsync(Process? worker)
    {
        if (worker is null) return; if (!worker.HasExited) { try { worker.Kill(true); } catch { } await worker.WaitForExitAsync(); }
        worker.Dispose();
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        await command.ExecuteNonQueryAsync();
    }
}
