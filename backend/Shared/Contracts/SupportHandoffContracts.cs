using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Support;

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

public interface IServiceSupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateFromSupportAsync(TenantId tenantId, Guid actorId, SupportHandoffOwnerRequest request, CancellationToken cancellationToken = default);
}

public interface IQualitySupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateFromSupportAsync(TenantId tenantId, Guid actorId, SupportHandoffOwnerRequest request, CancellationToken cancellationToken = default);
}
