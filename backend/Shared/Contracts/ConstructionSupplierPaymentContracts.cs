using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Payments;

public sealed record ConstructionSupplierPaymentRequest(Guid LegalEntityId, Guid? BranchId, Guid SupplierPartyId,
    Guid SupplierInvoiceId, Guid PaymentAccountId, string Method, decimal Amount, string CurrencyCode,
    DateOnly PaymentDate, DateOnly PostingDate, string SupplierReference, string IdempotencyKey,
    IReadOnlyList<Guid>? PayableOpenItemIds = null);
public sealed record ConstructionSupplierPaymentResult(Guid PaymentId, string PaymentState, Guid SupplierInvoiceId,
    string ApplicationState, decimal Amount, string CurrencyCode);

/// <summary>Payments-owned supplier settlement that links a completed payment to its authoritative payable invoice.</summary>
public interface IConstructionSupplierPaymentCapability
{
    Task<ConstructionSupplierPaymentResult> PayInvoiceAsync(TenantId tenant, Guid actorId, Guid membershipId,
        Guid correlationId, ConstructionSupplierPaymentRequest request, CancellationToken cancellationToken = default);
}
