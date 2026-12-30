using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Support;

public interface IRealEstateSupportCaseReader
{
    Task<bool> IsLinkedToContractAsync(TenantId tenant, Guid legalEntityId, Guid contractId,
        Guid buyerPartyId, Guid caseId, CancellationToken ct);
}
