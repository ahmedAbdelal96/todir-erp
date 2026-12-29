using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Subledger;

public sealed record ApplicationEvidence(Guid ApplicationId, Guid BatchId, Guid CreditItemId,
    string CreditType, string CreditReference, decimal Applied, DateOnly AppliedOn, DateOnly? ReversedOn,
    decimal CreditRemaining, string CreditCurrency);
public sealed record InvoiceItemEvidence(Guid ItemId, Guid InvoiceId, Guid BuyerId, string Currency,
    decimal Original, decimal Settled, decimal Outstanding, DateOnly DueDate, string? ScheduleReference,
    long Version, string Status, IReadOnlyList<ApplicationEvidence> Applications);
public interface IReceivableEvidenceReader
{
    Task<IReadOnlyList<InvoiceItemEvidence>> ReadAsync(TenantId tenant, Guid entity, Guid[] items, CancellationToken ct);
}
