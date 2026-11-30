using Core.Communication;
using Modules.Support.Repositories;
using Npgsql;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CommunicationWebhookAcceptanceTests
{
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

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        await command.ExecuteNonQueryAsync();
    }
}
