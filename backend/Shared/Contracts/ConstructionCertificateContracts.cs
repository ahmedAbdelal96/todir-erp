using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Construction;

public sealed record ConstructionAwardSource(Guid EstimateId, Guid LegalEntityId, int Revision,
    Guid CustomerPartyId, string Name, string CurrencyCode, decimal AwardedValue, DateOnly AwardedOn);

public interface IConstructionAwardSourceReader
{
    Task<ConstructionAwardSource?> GetAwardSourceAsync(TenantId tenant, Guid legalEntityId, Guid estimateId,
        CancellationToken cancellationToken = default);
}

// Only the Construction owner can establish a certified commercial source. The
// finance owners consume this snapshot and independently validate their effects.
public sealed record ConstructionCertificateSource(
    Guid CertificateId, Guid LegalEntityId, Guid ProjectId, Guid ContractId, int ContractRevision,
    string Direction, Guid PartyId, string CurrencyCode, DateOnly CertifiedOn, string? ExternalReference,
    string Fingerprint, IReadOnlyList<ConstructionCertificateSourceLine> Lines, Guid? PurchaseOrderId = null);

public sealed record ConstructionCertificateSourceLine(
    Guid ContractLineId, decimal GrossAmount, decimal NetAmount, decimal Quantity, string Description,
    string? UnitCode = null, decimal? UnitRate = null, Guid? PurchaseOrderLineId = null);

public interface IConstructionCertificateSourceReader
{
    Task<ConstructionCertificateSource?> GetCertificateSourceAsync(TenantId tenant, Guid legalEntityId,
        Guid certificateId, CancellationToken cancellationToken = default);
}
