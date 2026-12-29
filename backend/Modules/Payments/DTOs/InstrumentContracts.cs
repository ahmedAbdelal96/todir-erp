namespace Modules.Payments.DTOs;

public sealed record ChequeFace(Guid InstrumentId, Guid PartyId, string Beneficiary, string Bank,
    string NumberLastFour, DateOnly Maturity, decimal Amount, string Currency);
public sealed record InstrumentCommand(string EventType, int ExpectedVersion, DateOnly OccurredOn,
    string Custodian, string EvidenceReference, ChequeFace? Face = null);
public sealed record InstrumentEvent(Guid SeriesId, int Version, string EventType, string State, DateOnly OccurredOn,
    string Custodian, string EvidenceReference, ChequeFace Face, Guid? ReplacedInstrumentId, string FinancialEffect);
