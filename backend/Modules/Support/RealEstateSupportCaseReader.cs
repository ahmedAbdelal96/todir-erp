using Modules.Support.Repositories;
using Shared.Contracts.Support;
using Shared.Primitives.Identifiers;

namespace Modules.Support;

public sealed class RealEstateSupportCaseReader(SupportOperationalRepository references) : IRealEstateSupportCaseReader
{
    public Task<bool> IsLinkedToContractAsync(TenantId tenant, Guid legalEntityId,
        Guid contractId, Guid buyerPartyId, Guid caseId, CancellationToken ct) =>
        references.HasContractReferenceAsync(tenant, legalEntityId, contractId, buyerPartyId, caseId, ct);
}
