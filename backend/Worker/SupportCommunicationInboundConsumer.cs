using Core.Messaging;
using MassTransit;
using Modules.Support.Repositories;
using Shared.Contracts.Communication;

namespace Worker;

public sealed class SupportCommunicationInboundConsumer(IInboxStore inboxStore, SupportRepository support) : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "support.communication.inbound";
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (!string.Equals(message.MessageType, "CommunicationInboundAcceptedV1", StringComparison.Ordinal)) return;
        if (!await inboxStore.TryBeginAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken)) return;
        try
        {
            var inbound = System.Text.Json.JsonSerializer.Deserialize<NormalizedInboundCommunication>(message.Payload, JsonOptions)
                ?? throw new InvalidOperationException("support.communication_inbound_payload_invalid");
            await support.ApplyInboundAsync(message.TenantId, inbound, context.CancellationToken);
            await inboxStore.MarkProcessedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        }
        catch
        {
            await inboxStore.AbandonAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
            throw;
        }
    }
}

public sealed class SupportCommunicationInboundConsumerDefinition : ConsumerDefinition<SupportCommunicationInboundConsumer>
{
    public SupportCommunicationInboundConsumerDefinition() => EndpointName = SupportCommunicationInboundConsumer.EndpointName;
}
