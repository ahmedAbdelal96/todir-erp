using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Banking;

public sealed record InstrumentBankEvidence(Guid TreasuryAccountId, Guid StatementId, Guid StatementLineId,
    long StatementVersion, long LineVersion, DateOnly BookingDate, string Direction, string Classification,
    decimal Amount, string Currency, string Reference);

public interface IInstrumentBankEvidenceReader
{
    Task<InstrumentBankEvidence?> ReadAsync(TenantId tenant, Guid entity, Guid line, CancellationToken ct);
}
