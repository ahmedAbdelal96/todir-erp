using Shared.Contracts.Banking;
using System.Text.Json.Serialization;

namespace Modules.Payments.DTOs;

public sealed record ChequeFace(Guid InstrumentId, Guid PartyId, string Beneficiary, string Bank,
    string NumberLastFour, DateOnly Maturity, decimal Amount, string Currency,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<Shared.Contracts.Payments.InstrumentAllocation>? Allocations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Outgoing = false);
public sealed record InstrumentRow(Guid RowId, InstrumentCommand Command);
public sealed record InstrumentBatch(Guid BatchId, IReadOnlyList<InstrumentRow> Rows);
public sealed record InstrumentRowResult(Guid RowId, string Status, string? ErrorCode, InstrumentEvent? Recorded);
public sealed record InstrumentBatchResult(Guid BatchId, int Accepted, int Rejected, int Unknown, int Remaining,
    IReadOnlyList<InstrumentRowResult> Rows);
public sealed record InstrumentCommand(string EventType, int ExpectedVersion, DateOnly OccurredOn,
    string Custodian, string EvidenceReference, ChequeFace? Face = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TreasuryAccountId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? StatementLineId = null);
public sealed record InstrumentEvent(Guid SeriesId, int Version, string EventType, string State, DateOnly OccurredOn,
    string Custodian, string EvidenceReference, ChequeFace Face, Guid? ReplacedInstrumentId, string FinancialEffect,
    Guid? TreasuryAccountId = null, InstrumentBankEvidence? BankEvidence = null);
public sealed record InstrumentEvidenceReconciliation(Guid SeriesId, int Version, string Status,
    InstrumentBankEvidence Recorded, InstrumentBankEvidence? Current);
