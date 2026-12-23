using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Support;

public sealed record ControlPlaneSupportCaseSummary(Guid Id, string Number, string Subject, string Status, string Priority, string Severity, Guid? CustomerPartyId, Guid? AssignedAgentId, string? AssignedAgentName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record ControlPlaneSupportCasePage(IReadOnlyCollection<ControlPlaneSupportCaseSummary> Items, int TotalCount, int Page, int PageSize);
public sealed record ControlPlaneSupportMessage(Guid Id, string Visibility, string AuthorType, string? AuthorName, string Text, DateTimeOffset CreatedAt);
public sealed record ControlPlaneSupportCaseDetails(ControlPlaneSupportCaseSummary Case, IReadOnlyCollection<ControlPlaneSupportMessage> CustomerVisibleMessages);

/// <summary>Read-only, privacy-minimal seller support projection backed by Support-owned case records.</summary>
public interface ISupportControlPlaneReadCapability
{
    Task<ControlPlaneSupportCasePage> ListCustomerCasesAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneSupportCaseDetails?> GetCustomerCaseAsync(TenantId tenantId, Guid caseId, CancellationToken cancellationToken = default);
}

public sealed record SupportHandoffOwnerRequest(
    Guid HandoffId,
    Guid LegalEntityId,
    Guid? CustomerPartyId,
    string Title,
    string Description,
    string IdempotencyKey,
    string ContextJson);

public sealed record SupportHandoffOwnerResult(
    Guid OwnerObjectId,
    string OwnerObjectType,
    string OwnerState,
    bool IdempotentReplay);

public sealed record SupportHandoffOwnerStatus(
    string? OwnerReference,
    string? OwnerStatus);

public interface IServiceSupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateFromSupportAsync(TenantId tenantId, Guid actorId, SupportHandoffOwnerRequest request, CancellationToken cancellationToken = default);
    Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default);
}

public interface IQualitySupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateFromSupportAsync(TenantId tenantId, Guid actorId, SupportHandoffOwnerRequest request, CancellationToken cancellationToken = default);
    Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default);
}
