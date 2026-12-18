using System.Text.Json;
using Core.Messaging;
using Core.Services;
using MassTransit;
using Modules.Support.Repositories;
using Shared.Contracts.Platform;

namespace Worker;

public sealed class SupportCaseAssignmentNotificationConsumer(
    SupportRepository support,
    IPlatformNotificationOccurrenceWriter occurrences,
    IInboxStore inboxStore) : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "support-case-assignment-notification-worker";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (message.MessageType != "SupportCaseAssignedV1") return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            var payload = JsonSerializer.Deserialize<AssignmentEvent>(message.Payload, JsonOptions)
                ?? throw new InvalidOperationException("support.assignment_notification_payload_invalid");
            if (payload.AssignmentId == Guid.Empty || payload.CaseId == Guid.Empty || payload.LegalEntityId == Guid.Empty ||
                payload.RecipientIdentityId == Guid.Empty || payload.AssignedActorIdentityId == Guid.Empty || payload.AssignedAt == default)
                throw new InvalidOperationException("support.assignment_notification_payload_invalid");

            var current = await support.ResolveCurrentAssignmentAsync(message.TenantId, payload.AssignmentId, payload.CaseId,
                payload.LegalEntityId, payload.RecipientIdentityId, context.CancellationToken);
            if (current is not null)
            {
                await occurrences.CreateInformationalAsync(new(message.TenantId, current.LegalEntityId, "support", "support_case",
                    current.CaseId, current.UpdatedAt.UtcTicks, $"case-assigned:{current.AssignmentId:D}",
                    "notifications.caseAssigned", "notifications.caseAssignedSummary", current.AssignedAt,
                    message.CorrelationId.ToString("D")), [current.RecipientIdentityId], context.CancellationToken);
            }
            if (!await inboxStore.MarkProcessedFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, context.CancellationToken))
                throw new InvalidOperationException("worker.inbox_claim_lost");
        }
        catch
        {
            await inboxStore.AbandonFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, CancellationToken.None);
            throw;
        }
    }

    private sealed record AssignmentEvent(Guid AssignmentId, Guid CaseId, Guid LegalEntityId, Guid RecipientIdentityId,
        Guid AssignedActorIdentityId, DateTimeOffset AssignedAt);
}

public sealed class SupportCaseAssignmentNotificationConsumerDefinition : ConsumerDefinition<SupportCaseAssignmentNotificationConsumer>
{
    public SupportCaseAssignmentNotificationConsumerDefinition() => EndpointName = SupportCaseAssignmentNotificationConsumer.EndpointName;
}
