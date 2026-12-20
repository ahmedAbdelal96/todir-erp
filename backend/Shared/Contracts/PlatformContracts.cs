using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Platform;

public interface IPlatformOrganizationCapabilities
{
    Task<bool> BranchBelongsToLegalEntityAsync(TenantId tenantId, LegalEntityId legalEntityId, Guid branchId, CancellationToken cancellationToken = default);
}

public interface IPlatformMembershipLifecycleCapability
{
    Task<bool> DeactivateMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken = default);
}

/// <summary>A tenant-scoped immutable reference returned by the Platform Files boundary; file bytes remain outside business modules.</summary>
public sealed record VerifiedPlatformFileReference(TenantId TenantId, Guid FileRef, string Sha256, string ContentType, long SizeBytes, string Classification = "internal");
public sealed record SignedPlatformFileDownload(string Url, DateTimeOffset ExpiresAt, string? FileName = null);
public sealed record SignedPlatformFileUpload(Guid FileRef, string Url, IReadOnlyDictionary<string, string> Fields, string ContentType, long SizeBytes, DateTimeOffset ExpiresAt);
public sealed record PlatformFileUploadCompletion(bool Ready, bool Rejected, string? ReasonCode = null);
public sealed class PlatformFileStorageUnavailableException() : Exception("platform.files_storage_unavailable");
public interface IPlatformFileReferenceCapability
{
    Task<VerifiedPlatformFileReference?> VerifyReadyReferenceAsync(TenantId tenantId, Guid fileRef, string ownerModule, string ownerEntityType, Guid ownerEntityId, CancellationToken cancellationToken = default);
    Task<SignedPlatformFileDownload?> CreateReadyDownloadAsync(TenantId tenantId, Guid fileRef, string ownerModule, string ownerEntityType, Guid ownerEntityId, TimeSpan lifetime, CancellationToken cancellationToken = default);
}

public interface IPlatformFileUploadCapability
{
    Task<SignedPlatformFileUpload?> CreateUploadIntentAsync(TenantId tenantId, Guid actorId, Guid membershipId, string ownerModule, string ownerEntityType, Guid ownerEntityId, string originalName, string contentType, long sizeBytes, string classification, CancellationToken cancellationToken = default);
    Task<PlatformFileUploadCompletion?> CompleteUploadAsync(TenantId tenantId, Guid actorId, Guid membershipId, string ownerModule, string ownerEntityType, Guid ownerEntityId, Guid fileRef, CancellationToken cancellationToken = default);
}

public sealed record PlatformApprovalRequestResult(Guid Id, Guid LegalEntityId, string OwnerModule, string OwnerEntityType, Guid OwnerEntityId, long ResourceVersion, Guid? PolicyVersionId, string State, Guid? DecidedBy, string? DecisionReason, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? RequestReason = null, Guid? RequestedBy = null);
public interface IPlatformApprovalCapability
{
    Task<PlatformApprovalRequestResult> RequestAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, string ownerModule, string ownerEntityType, Guid ownerEntityId, long resourceVersion, Guid? policyVersionId, string? reason, string requesterPermission = "platform.approval.request", CancellationToken cancellationToken = default);
    Task<PlatformApprovalRequestResult> DecideAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid requestId, string decision, string? reason, CancellationToken cancellationToken = default);
    Task<PlatformApprovalRequestResult?> GetAsync(TenantId tenantId, Guid requestId, CancellationToken cancellationToken = default);
}

public sealed record ApprovalResponsibilityMember(Guid MembershipId, string DisplayName, bool MembershipActive,
    bool HasApprovalPermission, bool Eligible, string? IneligibleReason);
public sealed record ApprovalResponsibilityConfiguration(Guid LegalEntityId, string OwnerModule, string OwnerEntityType,
    string RoutingStatus, string? AssignmentMode, Guid? PolicyVersionId, long? Version,
    DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo,
    IReadOnlyList<ApprovalResponsibilityMember> Members, long UnroutedPendingCount = 0);
public sealed record SaveApprovalResponsibilityRequest(string AssignmentMode, IReadOnlyList<Guid> MembershipIds,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, long? ExpectedVersion, string? Reason);
public sealed record RevokeApprovalResponsibilityRequest(long ExpectedVersion, string Reason);
public sealed record PlatformNotificationItem(Guid Id, Guid LegalEntityId, string OwnerModule,
    string OwnerEntityType, Guid OwnerEntityId, long ResourceVersion, Guid? PolicyVersionId,
    string TitleKey, string SummaryKey, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
public sealed record PlatformNotificationPage(IReadOnlyList<PlatformNotificationItem> Items,
    DateTimeOffset? NextBefore, Guid? NextBeforeId, long UnreadCount);
public sealed record MarkNotificationsReadRequest(IReadOnlyList<Guid> NotificationIds);
public sealed record NotificationDeviceRegistration(Guid DeviceId, string Platform, string PushToken, string Language);
public sealed record NotificationDeviceReceipt(Guid DeviceId, string Platform, string Language, DateTimeOffset UpdatedAt);
public sealed record NotificationChannelPreferences(Guid LegalEntityId, bool EmailEnabled, bool WhatsAppEnabled,
    bool EmailAvailable = false, bool WhatsAppAvailable = false);
public interface IPlatformNotificationPreferenceStore
{
    Task<NotificationChannelPreferences> GetAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, CancellationToken cancellationToken = default);
    Task<NotificationChannelPreferences> SaveAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId,
        NotificationChannelPreferences preferences, CancellationToken cancellationToken = default);
}
public sealed record PushNotificationEnvelope(Guid NotificationId, string TitleKey, string SummaryKey, string Language);
public interface IPlatformNotificationDeviceRegistry
{
    Task<NotificationDeviceReceipt> RegisterAsync(TenantId tenantId, Guid identityId, Guid membershipId,
        Guid mobileSessionId, NotificationDeviceRegistration registration, CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(TenantId tenantId, Guid identityId, Guid membershipId, Guid deviceId,
        CancellationToken cancellationToken = default);
    Task RevokeSessionAsync(Guid tenantId, Guid sessionId, CancellationToken cancellationToken = default);
    Task RevokeIdentityAsync(Guid tenantId, Guid identityId, CancellationToken cancellationToken = default);
}
public interface IPlatformNotificationInboxCapability
{
    Task<PlatformNotificationPage> GetAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid? legalEntityId, DateTimeOffset? before, Guid? beforeId, int pageSize, bool unreadOnly = false,
        CancellationToken cancellationToken = default);
    Task MarkReadAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, Guid notificationId,
        CancellationToken cancellationToken = default);
    Task MarkReadAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        IReadOnlyList<Guid> notificationIds, CancellationToken cancellationToken = default);
}
public sealed record PlatformNotificationOccurrence(TenantId TenantId, Guid LegalEntityId, string OwnerModule,
    string OwnerEntityType, Guid OwnerEntityId, long ResourceVersion, Guid PolicyVersionId,
    string SemanticKey, string TitleKey, string SummaryKey, DateTimeOffset CreatedAt,
    string? CorrelationId = null, DateTimeOffset? ExpiresAt = null);
public interface IPlatformNotificationOccurrenceWriter
{
    Task CreateAsync(PlatformNotificationOccurrence occurrence, IReadOnlyList<Guid> recipientMembershipIds,
        CancellationToken cancellationToken = default);
    Task CreateInformationalAsync(PlatformInformationalNotificationOccurrence occurrence,
        IReadOnlyList<Guid> recipientIdentityIds, CancellationToken cancellationToken = default);
}
public sealed record PlatformInformationalNotificationOccurrence(TenantId TenantId, Guid LegalEntityId,
    string OwnerModule, string OwnerEntityType, Guid OwnerEntityId, long ResourceVersion, string SemanticKey,
    string TitleKey, string SummaryKey, DateTimeOffset CreatedAt, string? CorrelationId = null,
    DateTimeOffset? ExpiresAt = null);
public sealed record ApprovalResponsibilityCandidatesPage(IReadOnlyList<ApprovalResponsibilityMember> Items,
    int Page, int PageSize, int TotalCount);
public sealed record ApprovalResponsibilityHistoryItem(string Action, string ActorDisplayName, string? Reason,
    long? Version, DateTimeOffset OccurredAt);
public sealed record ApprovalResponsibilityHistoryPage(IReadOnlyList<ApprovalResponsibilityHistoryItem> Items,
    int Page, int PageSize, int TotalCount);

/// <summary>Stores responsibility assignment metadata; it never grants permission or reads owner-module data.</summary>
public interface IPlatformApprovalResponsibilityCapability
{
    Task<ApprovalResponsibilityConfiguration> GetAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, CancellationToken cancellationToken = default);
    Task<ApprovalResponsibilityHistoryPage> GetHistoryAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ApprovalResponsibilityCandidatesPage> GetCandidatesAsync(TenantId tenantId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, string? search, int page, int pageSize,
        CancellationToken cancellationToken = default);
    Task<ApprovalResponsibilityConfiguration> SaveAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid legalEntityId, string ownerModule, string ownerEntityType, SaveApprovalResponsibilityRequest request,
        string? correlationId = null, CancellationToken cancellationToken = default);
    Task RevokeAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        string ownerModule, string ownerEntityType, long expectedVersion, string reason,
        string? correlationId = null, CancellationToken cancellationToken = default);
    Task<bool> RebindPendingToCurrentPolicyAsync(TenantId tenantId, Guid legalEntityId,
        Guid approvalRequestId, long resourceVersion, Guid expectedPolicyVersionId,
        CancellationToken cancellationToken = default);
}
public sealed record PlatformApprovalWorkReference(Guid LegalEntityId, Guid ApprovalRequestId,
    Guid OwnerEntityId, long ResourceVersion, Guid PolicyVersionId, DateTimeOffset RequestedAt);
public sealed record PlatformApprovalWorkPage(IReadOnlyList<PlatformApprovalWorkReference> Items,
    DateTimeOffset? NextBefore, Guid? NextBeforeId);
public interface IPlatformApprovalWorkReadScope : IAsyncDisposable { }
public interface IPlatformApprovalWorkEligibilityCapability
{
    Task<IPlatformApprovalWorkReadScope> AcquirePendingWorkReadScopeAsync(TenantId tenantId, Guid legalEntityId,
        CancellationToken cancellationToken = default);
    Task<PlatformApprovalWorkPage> GetEligiblePendingAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        Guid legalEntityId, int pageSize, DateTimeOffset? before, Guid? beforeId, Guid? ownerEntityId = null,
        CancellationToken cancellationToken = default);
}
