namespace Modules.RealEstateDevelopment.DTOs;

public sealed record AmendmentTerms(string Kind, int ExpectedRevision, DateOnly EffectiveOn, string Reason,
    string AuthorityReference, string EvidenceReference, IReadOnlyList<int>? Sequences = null,
    IReadOnlyList<ContractScheduleInput>? Replacements = null, decimal Concession = 0,
    Guid? NewBuyerId = null, decimal? PrivateConsideration = null, Guid? TargetRightId = null,
    decimal? ReplacementPrice = null, decimal? RefundRequested = null, Guid? PriorActionId = null);
public sealed record RecordAmendment(AmendmentTerms Terms, string PreviewToken);
public sealed record AmendmentPreview(Guid ContractId, string Currency, AmendmentTerms Terms, string State,
    int ResultRevision, decimal OriginalConsideration, decimal Applied, decimal CommercialRemaining,
    decimal ProposedRemaining, decimal? ConfirmedOpen, IReadOnlyList<ContractScheduleInput> Before,
    IReadOnlyList<ContractScheduleInput> Proposed, IReadOnlyList<CollectionPosition> Issued,
    IReadOnlyList<Guid> Buyers, Guid OriginalRightId, string PreviewToken, string? ProposedBuyerName = null,
    decimal? PriceDifference = null, string? RightsVersion = null);
public sealed record AmendmentRecord(Guid Id, AmendmentPreview Preview);
public sealed record RefundPosition(Guid ReviewId, Guid OriginalPaymentId, string Currency, decimal Requested,
    decimal Paid, decimal Pending, decimal RemainingRequested, string State,
    IReadOnlyList<Shared.Contracts.Payments.RefundEvidence> Payments);
