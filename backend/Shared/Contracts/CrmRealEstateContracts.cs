using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Crm;

public sealed record CrmRealEstateContext(Guid LegalEntityId, Guid SourceId, string SourceKind, Guid? PartyId, string State);

public interface ICrmRealEstateContextReader
{
    Task<CrmRealEstateContext?> ReadLeadContextAsync(TenantId tenant, Guid legalEntityId, Guid leadId, Guid actorId, CancellationToken cancellationToken);
    Task<CrmRealEstateContext?> ReadOpportunityContextAsync(TenantId tenant, Guid legalEntityId, Guid opportunityId, Guid actorId, CancellationToken cancellationToken);
}
