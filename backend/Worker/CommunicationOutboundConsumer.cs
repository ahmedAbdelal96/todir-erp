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
        if (!await inboxStore.TryBeginAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken)) return;
        try
        {
            var requested = JsonSerializer.Deserialize<CommunicationOutboundRequested>(message.Payload, JsonOptions)
                ?? throw new InvalidDataException("communication.outbound_event_payload_invalid");
            await gateway.ProcessPendingAsync(message.TenantId, requested.OperationId, context.CancellationToken);
            await inboxStore.MarkProcessedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        }
        catch
        {
            await inboxStore.AbandonAsync(EndpointName, message.MessageId, message.TenantId, CancellationToken.None);
            throw;
        }
    }
}

public sealed class CommunicationOutboundConsumerDefinition : ConsumerDefinition<CommunicationOutboundConsumer>
{
    public CommunicationOutboundConsumerDefinition() => EndpointName = CommunicationOutboundConsumer.EndpointName;

    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator, IConsumerConfigurator<CommunicationOutboundConsumer> consumerConfigurator, IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry => retry.Exponential(3, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(250)));
}
