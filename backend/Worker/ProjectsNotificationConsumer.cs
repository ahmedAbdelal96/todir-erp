using System.Text.Json;
using Core.Messaging;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using MassTransit;

namespace Worker;

public sealed class ProjectsNotificationConsumer(IPlatformNotificationOccurrenceWriter occurrences, IInboxStore inboxStore)
    : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "projects-notification-worker";

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (!string.Equals(message.MessageType, "ProjectCloseExceptionCreatedV1", StringComparison.Ordinal)) return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;
            if (!TryGuid(root, "legalEntityId", out var entityId) || !TryGuid(root, "projectId", out var projectId) ||
                !TryGuid(root, "exceptionId", out var exceptionId) || !TryOptionalGuid(root, "managerUserId", out var managerIdentityId))
                throw new InvalidOperationException("projects.close_exception_notification_payload_invalid");

            if (managerIdentityId is Guid recipientIdentityId)
                await occurrences.CreateInformationalAsync(new PlatformInformationalNotificationOccurrence(
                    message.TenantId, entityId, "projects", "project", projectId, 1,
                    $"project-close-exception:{exceptionId:D}:created", "notifications.closeExceptionTitle",
                    "notifications.closeExceptionSummary", message.OccurredAt, message.MessageId.ToString("D")),
                    [recipientIdentityId], context.CancellationToken);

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

    private static bool TryGuid(JsonElement root, string name, out Guid value)
    {
        value = Guid.Empty;
        return root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String && property.TryGetGuid(out value);
    }

    private static bool TryOptionalGuid(JsonElement root, string name, out Guid? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var property)) return false;
        if (property.ValueKind == JsonValueKind.Null) return true;
        if (property.ValueKind != JsonValueKind.String || !property.TryGetGuid(out var parsed)) return false;
        value = parsed;
        return true;
    }
}

public sealed class ProjectsNotificationConsumerDefinition : ConsumerDefinition<ProjectsNotificationConsumer>
{
    public ProjectsNotificationConsumerDefinition() => EndpointName = ProjectsNotificationConsumer.EndpointName;

    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<ProjectsNotificationConsumer> consumerConfigurator,
        IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry =>
            retry.Exponential(6, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(6), TimeSpan.FromSeconds(30)));
}
