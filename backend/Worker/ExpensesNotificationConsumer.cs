using System.Text.Json;
using Core.Messaging;
using Shared.Contracts.Hr;
using Shared.Contracts.Platform;
using MassTransit;

namespace Worker;

public sealed class ExpensesNotificationConsumer(IPlatformNotificationOccurrenceWriter occurrences,
    IHumanResourcesPayrollCapability humanResources, IInboxStore inboxStore) : IConsumer<OutboxPublishedMessage>
{
    public const string EndpointName = "expenses-notification-worker";

    public async Task Consume(ConsumeContext<OutboxPublishedMessage> context)
    {
        var message = context.Message;
        if (message.MessageType is not ("ExpenseFinalizedV1" or "ExpenseReimbursementRequestedV1" or
            "ExpenseMissingReceiptDeclaredV1" or "ExpenseApprovalDecidedV1")) return;
        var claim = await inboxStore.TryClaimFencedAsync(EndpointName, message.MessageId, message.TenantId, context.CancellationToken);
        if (claim.Status == InboxClaimStatus.AlreadyProcessed) return;
        if (claim.Status == InboxClaimStatus.LeaseHeld) throw new InboxLeaseHeldException(EndpointName, message.MessageId);
        var generation = claim.Generation ?? throw new InvalidOperationException("worker.inbox_claim_generation_missing");
        try
        {
            using var document = JsonDocument.Parse(message.Payload);
            var root = document.RootElement;
            if (!TryGuid(root, "LegalEntityId", out var entityId) || !TryGuid(root, "ExpenseId", out var expenseId) ||
                !TryOptionalGuid(root, "EmployeeId", out var employeeId))
                throw new InvalidOperationException("expenses.notification_event_payload_invalid");

            if (employeeId is Guid employee)
            {
                var identityId = await humanResources.ResolveEmployeeIdentityAsync(message.TenantId, employee,
                    entityId, context.CancellationToken);
                if (identityId is Guid recipientIdentityId)
                {
                    var (titleKey, summaryKey) = message.MessageType switch
                    {
                        "ExpenseFinalizedV1" => ("notifications.expenseFinalizedTitle", "notifications.expenseFinalizedSummary"),
                        "ExpenseReimbursementRequestedV1" => ("notifications.reimbursementRequestedTitle", "notifications.reimbursementRequestedSummary"),
                        "ExpenseApprovalDecidedV1" when TryString(root, "Decision", out var decision) && decision == "Approved" => ("notifications.expenseApprovedTitle", "notifications.expenseApprovedSummary"),
                        "ExpenseApprovalDecidedV1" => ("notifications.expenseDecisionTitle", "notifications.expenseDecisionSummary"),
                        _ => ("notifications.receiptDeclaredTitle", "notifications.receiptDeclaredSummary")
                    };
                    await occurrences.CreateInformationalAsync(new(message.TenantId, entityId, "expenses", "expense",
                        expenseId, 1, $"expense-event:{message.MessageId:D}", titleKey, summaryKey,
                        message.OccurredAt, message.MessageId.ToString("D")), [recipientIdentityId], context.CancellationToken);
                }
            }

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
        return TryProperty(root, name, out var property) && property.ValueKind == JsonValueKind.String && property.TryGetGuid(out value);
    }

    private static bool TryString(JsonElement root, string name, out string value)
    {
        value = string.Empty;
        if (!TryProperty(root, name, out var property) || property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryOptionalGuid(JsonElement root, string name, out Guid? value)
    {
        value = null;
        if (!TryProperty(root, name, out var property)) return false;
        if (property.ValueKind == JsonValueKind.Null) return true;
        if (property.ValueKind != JsonValueKind.String || !property.TryGetGuid(out var parsed)) return false;
        value = parsed;
        return true;
    }

    private static bool TryProperty(JsonElement root, string name, out JsonElement value)
    {
        if (root.TryGetProperty(name, out value)) return true;
        foreach (var property in root.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        value = default;
        return false;
    }
}

public sealed class ExpensesNotificationConsumerDefinition : ConsumerDefinition<ExpensesNotificationConsumer>
{
    public ExpensesNotificationConsumerDefinition() => EndpointName = ExpensesNotificationConsumer.EndpointName;

    protected override void ConfigureConsumer(IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<ExpensesNotificationConsumer> consumerConfigurator,
        IRegistrationContext context)
        => endpointConfigurator.UseMessageRetry(retry =>
            retry.Exponential(6, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(6), TimeSpan.FromSeconds(30)));
}
