using System.Text.Json;
using Core.Messaging;
using MassTransit;
using Shared.Contracts.Communication;

namespace Worker;

public sealed class CommunicationOutboundConsumer(IInboxStore inboxStore, ICommunicationGateway gateway) : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "platform.communication.outbound";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (!string.Equals(message.MessageType, "CommunicationOutboundRequestedV1", StringComparison.Ordinal)) return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            var requested = JsonSerializer.Deserialize<CommunicationOutboundRequested>(message.Payload, JsonOptions)
                ?? throw new InvalidDataException("communication.outbound_event_payload_invalid");
            await gateway.ProcessPendingAsync(message.TenantId, requested.OperationId, context.CancellationToken);
            if (!await inboxStore.MarkProcessedFencedAsync(EndpointName, message.MessageId, message.TenantId,
                    generation, context.CancellationToken))
                throw new InvalidOperationException("worker.inbox_claim_lost");
        }
        catch
        {
            await inboxStore.AbandonFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, CancellationToken.None);
            throw;
        }
    }
}

public sealed class CommunicationOutboundConsumerDefinition : ConsumerDefinition<CommunicationOutboundConsumer>
{
    public CommunicationOutboundConsumerDefinition() => EndpointName = CommunicationOutboundConsumer.EndpointName;

    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator, IConsumerConfigurator<CommunicationOutboundConsumer> consumerConfigurator, IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry => retry.Exponential(6, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(6), TimeSpan.FromSeconds(30)));
}
