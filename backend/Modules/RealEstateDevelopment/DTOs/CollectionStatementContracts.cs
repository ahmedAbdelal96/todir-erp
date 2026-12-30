namespace Modules.RealEstateDevelopment.DTOs;

public sealed record ScheduleEvent(int Revision, int Sequence, DateOnly OccurrenceDate, string TriggerReference, string EvidenceReference);

public sealed record StatementInstallment(Guid ContractId, string ContractNumber, int Revision, int Sequence,
    string Component, decimal ContractAmount, string Currency, DateOnly? DueDate, string Maturity,
    string Coverage, decimal? Outstanding, CollectionPosition? Source,
    IReadOnlyList<Shared.Contracts.Payments.InstrumentCoverage> Instruments,
    Guid PropertyRightId, string? UnitCode, IReadOnlyList<Guid> Buyers);
public sealed record CollectionStatement(DateOnly AgingDate, IReadOnlyList<StatementInstallment> Items,
    bool HasMore, string Coverage, IReadOnlyList<Shared.Contracts.Payments.ReceiptStatus> Receipts);
public sealed record CreditPosition(Guid? PaymentId, Guid CreditItemId, string Currency, decimal Original,
    decimal? Remaining, string SourceReference, string State, decimal Reserved, decimal? Available);
public sealed record CustomerCollectionSources(IReadOnlyList<CreditPosition> Credits,
    bool MoreCredits, IReadOnlyList<Shared.Contracts.Payments.CustomerInstrument> Instruments, bool MoreInstruments);
public sealed record CollectionScheduleRow(Guid ContractId, string Number, int Revision, DateOnly SignedOn,
    ContractScheduleInput Line, IssuedObligation? Link, Guid PropertyRightId, string? UnitCode, Guid[] Buyers);
