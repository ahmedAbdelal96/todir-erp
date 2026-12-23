using System.Text.Json;
using Core.Messaging;
using MassTransit;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;

namespace Worker;

public sealed class InvoiceComplianceConsumer(ComplianceService compliance, IInboxStore inboxStore) : IConsumer<OutboxPublishedMessage>
{
    // Keep the durable Inbox identity stable while moving the broker queue to
    // a new quorum declaration; the existing classic queue is retained intact.
    public const string EndpointName = "compliance.invoice-submission";
    public const string QueueEndpointName = "compliance.invoice-submission.v2";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
        => await ConsumePublishedMessageAsync(context.Message, context.CancellationToken);

    // Integration tests call the same durable message path used by MassTransit without a broker transport.
    public async Task ConsumePublishedMessageAsync(OutboxPublishedMessage message, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(message.MessageType, "InvoiceComplianceRequestedV1", StringComparison.Ordinal)) return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, cancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            var request = JsonSerializer.Deserialize<InvoiceComplianceRequestedV1>(message.Payload, JsonOptions)
                ?? throw new InvalidDataException("compliance.invoice_event_payload_invalid");
            await compliance.PrepareAndSubmitAsync(message.TenantId, request.LegalEntityId, request.InvoiceId, cancellationToken);
            if (!await inboxStore.MarkProcessedFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, cancellationToken))
                throw new InvalidOperationException("worker.inbox_claim_lost");
        }
        catch
        {
            await inboxStore.AbandonFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, CancellationToken.None);
            throw;
        }
    }
}

public sealed class InvoiceComplianceConsumerDefinition : ConsumerDefinition<InvoiceComplianceConsumer>
{
    public InvoiceComplianceConsumerDefinition() => EndpointName = InvoiceComplianceConsumer.QueueEndpointName;
    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator, IConsumerConfigurator<InvoiceComplianceConsumer> consumerConfigurator, IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry => retry.Exponential(5, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(30)));
}

public sealed record InvoiceComplianceRequestedV1(Guid InvoiceId, Guid LegalEntityId, string DocumentNumber, int SchemaVersion, string IdempotencyKey);
