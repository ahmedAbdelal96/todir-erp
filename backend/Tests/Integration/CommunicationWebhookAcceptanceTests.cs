extern alias WorkerAssembly;

using System.Diagnostics;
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
        var tenantId = await ReadTenantAsync(admin); var accountId = Guid.CreateVersion7(); Process? worker = null; IBusControl? bus = null;
        try
        {
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled) values($1,$2,'Email','Email','Acceptance email','support@example.test','secret-ref',73,true)", tenantId, accountId);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var gateway = new CommunicationGateway(dataSource, [new EmailCommunicationAdapter()]);
            var requested = await gateway.SendAsync(new(new TenantId(tenantId), accountId, "customer@example.test", "Outbound acceptance", null, null, $"outbound-worker-{Guid.CreateVersion7():N}"));
            Assert.Equal(CommunicationOperationStatus.Pending, requested.Status);
            var outbox = await ReadOutboundMessageAsync(admin, tenantId, requested.OperationId);

            worker = StartWorker(runtimeConnectionString, rabbitHost, rabbitPort, rabbitUser, rabbitPassword, rabbitVHost);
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
                    await ReadStatusAsync(admin, tenantId, requested.OperationId) == "Failed" &&
                    await ReadInboxProcessedAsync(admin, tenantId, outbox.MessageId)) { failed = true; break; }
                await Task.Delay(500);
            }
            var finalOutboxStatus = await ReadOutboxStatusAsync(admin, tenantId, outbox.MessageId);
            var finalBusinessStatus = await ReadStatusAsync(admin, tenantId, requested.OperationId);
            var finalInboxProcessed = await ReadInboxProcessedAsync(admin, tenantId, outbox.MessageId);
            Assert.True(failed, $"Worker did not publish the committed Outbox event and complete Inbox processing. outbox={finalOutboxStatus ?? "missing"}; business={finalBusinessStatus ?? "missing"}; inboxProcessed={finalInboxProcessed}.");
            bus = Bus.Factory.CreateUsingRabbitMq(cfg => cfg.Host(hostUri, h => { h.Username(rabbitUser); h.Password(rabbitPassword); })); await bus.StartAsync();
            await bus.Publish(message);
            await Task.Delay(1000);
            Assert.Equal(1, await ReadInboxCountAsync(admin, tenantId, outbox.MessageId));
        }
        finally
        {
            if (bus is not null) await bus.StopAsync();
            await StopWorkerAsync(worker);
            await ExecuteAsync(admin, "delete from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2", tenantId, CommunicationOutboundConsumer.EndpointName);
            await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and message_type='CommunicationOutboundRequestedV1'", tenantId);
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
        Guid? supportCaseId = null;
        try
        {
            await ExecuteAsync(admin, "select set_config('app.tenant_id',$1::text,true)", tenantId);
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled) values($1,$2,'WhatsApp','MetaWhatsApp','Acceptance account','15550000000','secret-ref',127,true)", tenantId, accountId);
            await ExecuteAsync(admin, "insert into platform.communication_outbound_operation(tenant_id,id,account_id,channel,provider,idempotency_key,recipient,text_body,status,provider_reference,created_at) values($1,$2,$3,'WhatsApp','MetaWhatsApp',$4,'15550000001','hello','Sent',$5,now())", tenantId, Guid.CreateVersion7(), accountId, $"outbound-{Guid.CreateVersion7():N}", outboundReference);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var service = new CommunicationInboundService(dataSource);
            var inbound = new NormalizedInboundCommunication(CommunicationProvider.MetaWhatsApp, "15550000000", inboundEvent, "15550000001", "15550000000", "Customer message", DateTimeOffset.UtcNow, "wamid-inbound");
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
                supportFacts.Parameters.AddWithValue(tenantId); supportFacts.Parameters.AddWithValue($"MetaWhatsApp:15550000000:15550000001"); supportFacts.Parameters.AddWithValue($"communication:MetaWhatsApp:{inboundEvent}"); supportFacts.Parameters.AddWithValue($"inbound:MetaWhatsApp:{inboundEvent}");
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
            Assert.True(deliveryDuplicate.AlreadyAccepted);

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

    private static async Task<long> ReadInboxCountAsync(NpgsqlConnection connection, Guid tenantId, Guid messageId)
    {
        await using var command = new NpgsqlCommand("select count(*) from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", connection); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(CommunicationOutboundConsumer.EndpointName); command.Parameters.AddWithValue(messageId); return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static Process StartWorker(string connectionString, string rabbitHost, int rabbitPort, string rabbitUser, string rabbitPassword, string rabbitVHost)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("The repository root could not be located for the Worker process.");
        var worker = new Process { StartInfo = new ProcessStartInfo("dotnet", "run --project backend/Worker/Worker.csproj --no-build --no-restore --no-launch-profile") { WorkingDirectory = repository.FullName, UseShellExecute = false, RedirectStandardOutput = false, RedirectStandardError = false, CreateNoWindow = true } };
        worker.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development"; worker.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString; worker.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = rabbitHost; worker.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = rabbitPort.ToString(System.Globalization.CultureInfo.InvariantCulture); worker.StartInfo.Environment["TODIR_RABBITMQ_USER"] = rabbitUser; worker.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = rabbitPassword; worker.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = rabbitVHost; worker.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true"; worker.Start(); return worker;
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
