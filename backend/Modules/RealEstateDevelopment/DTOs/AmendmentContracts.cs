using System.Text.Json.Serialization;

namespace Modules.RealEstateDevelopment.DTOs;

public sealed record AmendmentTerms(string Kind, int ExpectedRevision, DateOnly EffectiveOn, string Reason,
    string AuthorityReference, string EvidenceReference, IReadOnlyList<int>? Sequences = null,
    IReadOnlyList<ContractScheduleInput>? Replacements = null, decimal Concession = 0,
    Guid? NewBuyerId = null, decimal? PrivateConsideration = null, Guid? TargetRightId = null,
    decimal? ReplacementPrice = null, decimal? RefundRequested = null, Guid? PriorActionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RefundReceiptId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ProposedCarry = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ObligationTreatment = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ConcessionComponent = null);
public sealed record RecordAmendment(AmendmentTerms Terms, string PreviewToken,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Execute = false);
public sealed record AmendmentPreview(Guid ContractId, string Currency, AmendmentTerms Terms, string State,
    int ResultRevision, decimal OriginalConsideration, decimal Applied, decimal CommercialRemaining,
    decimal ProposedRemaining, decimal? ConfirmedOpen, IReadOnlyList<ContractScheduleInput> Before,
    IReadOnlyList<ContractScheduleInput> Proposed, IReadOnlyList<CollectionPosition> Issued,
    IReadOnlyList<Guid> Buyers, Guid OriginalRightId, string PreviewToken, string? ProposedBuyerName = null,
    decimal? PriceDifference = null, string? RightsVersion = null, AmendmentImpact? Impact = null);
public sealed record AmendmentImpact(string ContractState, string PossessionState, string PropertyEffect,
    string FinancialEffect, string? Restriction, bool HasReservedCredit,
    IReadOnlyList<Shared.Contracts.Payments.InstrumentCoverage> Instruments,
    Shared.Contracts.Payments.ReceiptStatus? RefundSource, decimal? AttributedReceiptAmount,
    IReadOnlyList<SettlementComponent>? SettlementComponents = null);
public sealed record SettlementComponent(string Component, decimal Scheduled, decimal Applied, decimal IssuedOpen,
    decimal ProposedConcession, decimal ProposedRemaining);
public sealed record AmendmentRecord(Guid Id, AmendmentPreview Preview);
public sealed record AmendmentReconciliation(AmendmentRecord Recorded, long CurrentRevision, string ContractState,
    string LegalEffectState, string PossessionState, Guid CurrentRightId, string ReviewState,
    bool OwnerBalancesChanged, IReadOnlyList<CollectionPosition> CurrentIssued, RefundPosition? Refund);
public sealed record RefundPosition(Guid ReviewId, Guid OriginalPaymentId, string Currency, decimal Requested,
    decimal Paid, decimal Pending, decimal RemainingRequested, string State,
    IReadOnlyList<Shared.Contracts.Payments.RefundEvidence> Payments, decimal UncommittedRequest);
