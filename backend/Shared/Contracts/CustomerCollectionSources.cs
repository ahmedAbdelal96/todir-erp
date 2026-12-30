using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Payments;

public sealed record CustomerInstrument(Guid SeriesId, Guid InstrumentId, int Version, string State,
    DateOnly Maturity, string Currency, decimal Amount, bool PreviouslyReturned, IReadOnlyList<InstrumentAllocation>? Allocations = null);
public sealed record InstrumentAllocation(Guid OpenItemId, decimal Amount);
public sealed record InstrumentCoverage(Guid SeriesId, Guid InstrumentId, Guid OpenItemId, Guid BuyerId,
    string Currency, string State, DateOnly Maturity, decimal FaceAllocation, decimal ActiveCoverage);
public sealed record CustomerCredit(Guid? PaymentId, Guid CreditItemId, string Currency, decimal Original, decimal Remaining, string SourceReference, decimal Reserved);
public sealed record CreditHold(Guid Id, Guid ContractId, int Revision, int Sequence, Guid PaymentId, decimal Amount);
public sealed record CreditHoldStatus(CreditHold Hold, string State, Guid? ApplicationBatchId);
public sealed record ReceiptStatus(Guid PaymentId, Guid PartyId, string PaymentNumber, DateOnly PaymentDate,
    string State, string Method, decimal Amount, string Currency, Guid? CreditItemId, bool RefundRestricted);
public sealed record RefundEvidence(Guid RefundPaymentId,string PaymentNumber,decimal Amount,string Currency,
    string State,DateOnly PaymentDate);
public interface IReceiptStatusReader
{
    Task<IReadOnlyList<ReceiptStatus>> ReadReceiptsAsync(TenantId tenant, Guid entity, Guid[] ids, CancellationToken ct);
    Task<IReadOnlyList<RefundEvidence>> ReadRefundsAsync(TenantId tenant,Guid entity,Guid receipt,Guid review,CancellationToken ct);
}
public interface ICustomerInstrumentReader
{
    Task<IReadOnlyList<InstrumentCoverage>> CoverageAsync(TenantId tenant, Guid entity, Guid[] items, CancellationToken ct);
    Task<IReadOnlyList<CustomerInstrument>> ReadAsync(TenantId tenant, Guid entity, Guid buyer, int offset, int limit, CancellationToken ct);
}
public interface ICustomerCreditReader
{
    Task<bool> HasReservationAsync(TenantId tenant, Guid entity, Guid contractId, CancellationToken ct);
    Task<CreditHoldStatus?> ChangeAsync(TenantId tenant, Guid entity, Guid actor, string key, CreditHold hold,
        Guid buyer, string currency, decimal ceiling, bool release, CancellationToken ct);
    Task<IReadOnlyList<CreditHoldStatus>> HoldsAsync(TenantId tenant, Guid entity, Guid contract, CancellationToken ct);
    Task<IReadOnlyList<CustomerCredit>> ReadAsync(TenantId tenant, Guid entity, Guid buyer, int offset, int limit, CancellationToken ct);
}
