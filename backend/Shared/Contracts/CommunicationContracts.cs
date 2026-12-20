using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Communication;

[Flags]
public enum CommunicationCapabilities
{
    None = 0,
    SendText = 1,
    SendTemplate = 2,
    SendMedia = 4,
    ReceiveMessage = 8,
    DeliveryCallback = 16,
    ReadReceipt = 32,
    VerifyConnection = 64
}

public enum CommunicationChannel { WhatsApp, Email, Sms }
public enum CommunicationProvider { MetaWhatsApp, TwilioWhatsApp, Email }
public enum CommunicationOperationStatus { Pending, Sent, Delivered, Read, Failed, Unknown }

public sealed record CommunicationProviderDefinition(
    CommunicationProvider Provider,
    CommunicationChannel Channel,
    CommunicationCapabilities Capabilities,
    bool Available);

public sealed record CommunicationAccount(
    TenantId TenantId,
    Guid Id,
    CommunicationChannel Channel,
    CommunicationProvider Provider,
    string DisplayName,
    string SenderReference,
    string CredentialReference,
    CommunicationCapabilities Capabilities,
    bool Enabled,
    DateTimeOffset? LastVerifiedAt,
    Guid? LegalEntityId = null,
    string? UsageModule = null,
    string? UsageKey = null);

public sealed record SendCommunicationRequest(
    TenantId TenantId,
    Guid AccountId,
    string Recipient,
    string Text,
    string? TemplateName,
    string? MediaUrl,
    string IdempotencyKey,
    Guid? CorrelationId = null,
    string? TemplateLanguage = null,
    Guid? LegalEntityId = null,
    string? UsageModule = null,
    string? UsageKey = null,
    Guid? NotificationId = null,
    Guid? RecipientMembershipId = null);

public sealed record SendCommunicationResult(
    Guid OperationId,
    CommunicationOperationStatus Status,
    string? ProviderReference,
    string? ErrorCode,
    bool AlreadyProcessed);

public sealed record CommunicationNotificationDeliveryStatus(
    Guid NotificationId,
    CommunicationChannel Channel,
    CommunicationOperationStatus Status,
    DateTimeOffset UpdatedAt);

public sealed record CommunicationOutboundRequested(Guid OperationId);

public sealed record NormalizedInboundCommunication(
    CommunicationProvider Provider,
    string ProviderAccountReference,
    string ProviderEventReference,
    string Sender,
    string? Recipient,
    string? Text,
    DateTimeOffset OccurredAt,
    string? ProviderMessageReference,
    IReadOnlyCollection<string>? MediaReferences = null);

public interface ICommunicationGateway
{
    IReadOnlyCollection<CommunicationProviderDefinition> GetProviderDefinitions();
    Task<IReadOnlyCollection<CommunicationAccount>> ListAccountsAsync(TenantId tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<CommunicationNotificationDeliveryStatus>> ListNotificationDeliveryStatusesAsync(
        TenantId tenantId, Guid membershipId, Guid legalEntityId, IReadOnlyCollection<Guid> notificationIds,
        CancellationToken cancellationToken = default);
    Task<CommunicationAccount> UpsertAccountAsync(CommunicationAccount account, CancellationToken cancellationToken = default);
    Task<SendCommunicationResult> SendAsync(SendCommunicationRequest request, CancellationToken cancellationToken = default);
    Task<SendCommunicationResult> ProcessPendingAsync(TenantId tenantId, Guid operationId, CancellationToken cancellationToken = default);
}
