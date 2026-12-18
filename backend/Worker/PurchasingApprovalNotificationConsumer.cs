using System.Text.Json;
using Core.Messaging;
using Core.Services;
using MassTransit;
using Shared.Contracts.Platform;

namespace Worker;

public sealed class PurchasingApprovalNotificationConsumer(
    IPlatformApprovalResponsibilityCapability responsibilities,
    IPlatformApprovalCapability approvals,
    IPlatformNotificationOccurrenceWriter occurrences,
    IInboxStore inboxStore) : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "purchasing-approval-notification-worker";

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (message.MessageType is not ("PurchaseRequisitionApprovalRequestedV1" or "PlatformApprovalRoutedV1")) return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;
            if (!TryGuid(root, "legalEntityId", out var entityId) ||
                !TryGuid(root, "purchaseRequisitionId", out var requisitionId) ||
                !TryGuid(root, "approvalRequestId", out var approvalId) ||
                !root.TryGetProperty("resourceVersion", out var versionNode) || !versionNode.TryGetInt64(out var resourceVersion) ||
                !TryOptionalGuid(root, "policyVersionId", out var scheduledPolicyId))
                throw new InvalidOperationException("purchasing.approval_notification_payload_invalid");

            var approval = await approvals.GetAsync(message.TenantId, approvalId, context.CancellationToken);
            if (approval is null || approval.LegalEntityId != entityId || approval.OwnerModule != "purchasing" ||
                approval.OwnerEntityType != "purchase_requisition" || approval.OwnerEntityId != requisitionId ||
                approval.ResourceVersion != resourceVersion || approval.State != "Pending")
            {
                await MarkProcessedAsync(message, generation, context.CancellationToken);
                return;
            }

            var routing = await responsibilities.GetAsync(message.TenantId, entityId, "purchasing", "purchase_requisition", context.CancellationToken);
            if (message.MessageType == "PlatformApprovalRoutedV1")
            {
                if (scheduledPolicyId is null || routing.RoutingStatus != "Configured" ||
                    routing.PolicyVersionId != scheduledPolicyId ||
                    (approval.PolicyVersionId != scheduledPolicyId &&
                     !await responsibilities.RebindPendingToCurrentPolicyAsync(message.TenantId, entityId,
                         approvalId, resourceVersion, scheduledPolicyId.Value, context.CancellationToken)))
                {
                    await MarkProcessedAsync(message, generation, context.CancellationToken);
                    return;
                }
                approval = await approvals.GetAsync(message.TenantId, approvalId, context.CancellationToken);
                if (approval is null || approval.State != "Pending" || approval.ResourceVersion != resourceVersion)
                {
                    await MarkProcessedAsync(message, generation, context.CancellationToken);
                    return;
                }
            }
            if (routing.RoutingStatus == "Configured" && routing.PolicyVersionId is { } currentPolicyId && approval.PolicyVersionId == currentPolicyId)
            {
                var recipients = routing.Members.Where(member => member.Eligible).Select(member => member.MembershipId).Distinct().ToArray();
                if (recipients.Length > 0)
                    await occurrences.CreateAsync(new(message.TenantId, entityId, "purchasing", "purchase_requisition",
                        requisitionId, resourceVersion, currentPolicyId, $"approval-requested:{approvalId:D}",
                        "purchasing.approval_requested", "purchasing.approval_requested_summary", message.OccurredAt,
                        message.CorrelationId.ToString("D")), recipients, context.CancellationToken);
            }
            await MarkProcessedAsync(message, generation, context.CancellationToken);
        }
        catch
        {
            await inboxStore.AbandonFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, CancellationToken.None);
            throw;
        }
    }

    private async Task MarkProcessedAsync(OutboxPublishedMessage message, long generation, CancellationToken cancellationToken)
    {
        if (!await inboxStore.MarkProcessedFencedAsync(EndpointName, message.MessageId, message.TenantId, generation, cancellationToken))
            throw new InvalidOperationException("worker.inbox_claim_lost");
    }

    private static bool TryGuid(JsonElement root, string name, out Guid value)
    {
        value = Guid.Empty;
        return root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String && property.TryGetGuid(out value);
    }

    private static bool TryOptionalGuid(JsonElement root, string name, out Guid? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null) return true;
        if (property.ValueKind != JsonValueKind.String || !property.TryGetGuid(out var parsed)) return false;
        value = parsed;
        return true;
    }
}

public sealed class PurchasingApprovalNotificationConsumerDefinition : ConsumerDefinition<PurchasingApprovalNotificationConsumer>
{
    public PurchasingApprovalNotificationConsumerDefinition() => EndpointName = PurchasingApprovalNotificationConsumer.EndpointName;

    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<PurchasingApprovalNotificationConsumer> consumerConfigurator,
        IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry =>
            retry.Exponential(6, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(6), TimeSpan.FromSeconds(30)));
}
