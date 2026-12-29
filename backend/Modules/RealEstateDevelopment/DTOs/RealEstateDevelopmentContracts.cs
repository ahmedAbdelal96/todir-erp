using System.Text.Json.Serialization;

namespace Modules.RealEstateDevelopment.DTOs;

public sealed record CreateDevelopmentIdentityRequest(string DevelopmentCode, string DisplayName);

public sealed record DevelopmentIdentityDto(
    Guid Id,
    Guid LegalEntityId,
    string DevelopmentCode,
    string DisplayName,
    string State,
    Guid CreatedBy,
    Guid UpdatedBy,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed class DevelopmentIdentityException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class RealEstateDevelopmentException(string code, int statusCode = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

public sealed record CreateRealEstateDevelopmentRequest(
    Guid ProjectId,
    Guid LegalSellerPartyId,
    string DevelopmentCode,
    string DisplayName,
    string JurisdictionCode,
    string? SellerAuthorityReference,
    string? AuthorityEvidenceReference);

public sealed record RealEstateDevelopmentDto(
    Guid Id,
    Guid LegalEntityId,
    Guid ProjectId,
    Guid LegalSellerPartyId,
    string DevelopmentCode,
    string DisplayName,
    string JurisdictionCode,
    string AuthorityState,
    string State,
    long Version);

public sealed record CreatePropertyUnitRequest(
    string UnitCode,
    string UnitType,
    string Purpose,
    Guid? LocationId,
    decimal? PlannedArea,
    decimal? MeasuredArea,
    string? AreaUnitCode,
    string? MeasurementBasis,
    DateOnly? ExpectedDeliveryDate,
    string PropertyIdentityEvidenceReference);

public sealed record CreatePropertyLocationRequest(
    Guid DevelopmentId,
    Guid? ParentLocationId,
    string LocationKind,
    string LocationCode,
    string DisplayName);

public sealed record PropertyLocationDto(
    Guid Id,
    Guid DevelopmentId,
    Guid? ParentLocationId,
    string LocationKind,
    string LocationCode,
    string DisplayName,
    int SortOrder,
    long Version);

public sealed record PropertyUnitDto(
    Guid Id,
    Guid DevelopmentId,
    string UnitCode,
    string UnitType,
    string Purpose,
    decimal? PlannedArea,
    decimal? MeasuredArea,
    string? AreaUnitCode,
    string? MeasurementBasis,
    DateOnly? ExpectedDeliveryDate,
    string ReleaseState,
    string OperationalState,
    long Version,
    Guid PropertyRightId,
    string AvailabilityStatus = "Unreleased",
    string RightKind = "Unit",
    string RightCode = "",
    Guid? LocationId = null);

public sealed record PropertyUnitRevisionDto(
    Guid Id,
    int Revision,
    string? SpecificationReference,
    decimal? PlannedArea,
    decimal? MeasuredArea,
    string? MeasurementBasis,
    DateOnly? ExpectedDeliveryDate,
    string Reason,
    DateTimeOffset CreatedAt);

public sealed record RevisePropertySpecificationRequest(
    decimal? PlannedArea,
    decimal? MeasuredArea,
    string? AreaUnitCode,
    string? MeasurementBasis,
    DateOnly? ExpectedDeliveryDate,
    string SpecificationReference,
    string Reason,
    long ExpectedVersion);

public sealed record PropertyRightDetailDto(
    Guid PropertyRightId,
    Guid UnitId,
    string RightCode,
    string RightKind,
    bool IsExclusive,
    bool IsIndependenceVerified,
    bool Active,
    string AvailabilityStatus,
    IReadOnlyList<Guid> ConflictAtomIds);

public sealed record PropertyDetailDto(
    PropertyUnitDto Unit,
    IReadOnlyList<PropertyLocationDto> LocationPath,
    IReadOnlyList<PropertyUnitRevisionDto> Revisions,
    IReadOnlyList<PropertyRightDetailDto> Rights);

public sealed record PropertyAvailabilityQuery(
    Guid? DevelopmentId = null,
    Guid? ProjectId = null,
    string? UnitType = null,
    string? ReleaseState = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 50,
    string? AvailabilityStatus = null,
    Guid? LocationId = null,
    decimal? MinArea = null,
    decimal? MaxArea = null,
    string? SortBy = null,
    string? SortDir = null);

public sealed record PropertyAvailabilityPage(
    IReadOnlyList<PropertyUnitDto> Items,
    int Page,
    int PageSize,
    bool HasMore);

public sealed record VerifyPropertyAuthorityRequest(
    string AuthorityReference,
    string EvidenceReference,
    string Reason,
    long ExpectedVersion);

public sealed record ChangePropertyReleaseRequest(
    string TargetState,
    string AuthorityReference,
    string EvidenceReference,
    string Reason,
    long ExpectedVersion);

public sealed record CreatePropertyRightRequest(
    Guid DevelopmentId,
    Guid UnitId,
    string RightCode,
    string RightKind,
    bool IsExclusive,
    bool IndependenceVerified,
    string AuthorityReference,
    string EvidenceReference,
    IReadOnlyList<Guid> ConflictAtomIds);

public sealed record CreatePropertyRightResult(
    Guid PropertyRightId,
    string RightCode,
    int AtomCount,
    long Version);

public sealed record AcquirePropertyClaimRequest(
    Guid DevelopmentId,
    IReadOnlyList<Guid> PropertyRightIds,
    Guid? CustomerPartyId,
    string ClaimKind,
    int? HoldMinutes,
    Guid? InquiryId,
    Guid? OfferId,
    string? SourceReference,
    long ExpectedDevelopmentVersion);

public sealed record PropertyClaimResult(
    Guid ClaimId,
    string ClaimKind,
    string ClaimState,
    DateTimeOffset? ExpiresAt,
    int AtomCount,
    long Version,
    bool Replayed);

public sealed record ReleasePropertyClaimRequest(string Reason, long ExpectedVersion);

public sealed record LinkReservationDepositRequest(Guid PaymentId, long ExpectedVersion);

public sealed record CreateInquiryRequest(
    Guid DevelopmentId,
    Guid? CustomerPartyId,
    string ChannelCode,
    string? SourceReference,
    string? Notes,
    Guid? CrmLeadId = null,
    Guid? CrmOpportunityId = null);

public sealed record InquiryDto(
    Guid Id,
    Guid DevelopmentId,
    Guid? CustomerPartyId,
    string ChannelCode,
    string State,
    string? SourceReference,
    DateTimeOffset CreatedAt,
    Guid? CrmLeadId = null,
    Guid? CrmOpportunityId = null);

public sealed record ConfirmHoldRequest(
    string ReservationNumber,
    Guid? InquiryId,
    Guid? OfferId,
    long ExpectedVersion);

public sealed record CreateHoldRequest(
    Guid DevelopmentId,
    IReadOnlyList<Guid> PropertyRightIds,
    Guid? CustomerPartyId,
    int HoldMinutes,
    Guid? InquiryId,
    Guid? OfferId,
    string? SourceReference,
    long ExpectedDevelopmentVersion);

public sealed record CreateReservationRequest(
    Guid DevelopmentId,
    IReadOnlyList<Guid> PropertyRightIds,
    Guid? CustomerPartyId,
    Guid? InquiryId,
    Guid? OfferId,
    string? SourceReference,
    long ExpectedDevelopmentVersion);

public sealed record ContractPartyInput(
    Guid PartyId,
    string RoleCode,
    decimal? OwnershipShare,
    string LiabilityBasis,
    string? AuthorityReference);

public sealed record ContractScheduleInput(
    int Sequence,
    decimal Amount,
    string CurrencyCode,
    string DueDateBasis,
    DateOnly? DueDate,
    string ComponentCode,
    // Omit absent offsets so legacy command hashes and signed snapshot shapes remain stable.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DaysAfterBasis = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContractCalendarOccurrence? Calendar = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TriggerReference = null);

public sealed record ContractCalendarOccurrence(int MonthsFromSignature, string RollRule);

public sealed record CreateSaleContractRequest(
    Guid DevelopmentId,
    Guid PropertyRightId,
    string ContractNumber,
    Guid? ReservationId,
    Guid? OfferId,
    Guid? OfferRevisionId,
    DateOnly SignedOn,
    string EvidenceReference,
    string CurrencyCode,
    decimal TotalConsideration,
    IReadOnlyList<ContractPartyInput> Parties,
    IReadOnlyList<ContractScheduleInput> Schedule,
    string? CommercialTermsReference);

public sealed record SaleContractPartyDto(
    Guid PartyId,
    string RoleCode,
    decimal? OwnershipShare,
    string LiabilityBasis,
    string PartyNameSnapshot);

public sealed record SaleContractDto(
    Guid Id,
    string ContractNumber,
    Guid DevelopmentId,
    Guid PropertyRightId,
    Guid? ReservationId,
    Guid? OfferId,
    string State,
    string LegalEffectState,
    string FinanceEffectState,
    DateOnly SignedOn,
    DateOnly? EffectiveOn,
    string CurrencyCode,
    decimal TotalConsideration,
    IReadOnlyList<SaleContractPartyDto> Parties,
    IReadOnlyList<ContractScheduleInput> Schedule,
    long Revision,
    Guid? DepositPaymentId = null,
    decimal? DepositAmount = null,
    string? DepositCurrencyCode = null,
    string PossessionState = "NotDelivered");

public sealed record PriceRuleInput(
    string ScopeKind,
    Guid? ScopeReference,
    string? UnitType,
    decimal? FixedPrice,
    decimal? AreaRate,
    string? AreaBasis,
    decimal IncludedPremium = 0);

public sealed record CreatePriceListRequest(
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    IReadOnlyList<PriceRuleInput> Rules);

public sealed record PaymentPlanLineInput(
    int Sequence,
    string AllocationKind,
    decimal? Amount,
    decimal? Percentage,
    string DueDateBasis,
    DateOnly? DueDate,
    int? DaysAfterBasis,
    string ComponentCode = "UnitPrice");

public sealed record CreatePaymentPlanRequest(
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    IReadOnlyList<PaymentPlanLineInput> Lines);

public sealed record OfferPreviewRequest(
    Guid PropertyRightId,
    Guid PriceListVersionId,
    Guid PaymentPlanVersionId,
    Guid? CustomerPartyId,
    DateOnly PriceDate,
    DateOnly ValidUntil,
    decimal DiscountAmount = 0,
    string? DiscountReason = null);

public sealed record OfferScheduleLine(
    int Sequence,
    string ComponentCode,
    string AllocationKind,
    decimal Amount,
    string CurrencyCode,
    DateOnly? DueDate,
    string DueDateBasis);

public sealed record OfferPreviewResult(
    Guid PropertyRightId,
    Guid PropertyUnitId,
    string UnitCode,
    Guid PriceListVersionId,
    Guid PaymentPlanVersionId,
    decimal BasePrice,
    decimal DiscountAmount,
    decimal NegotiatedPrice,
    string CurrencyCode,
    DateOnly PriceDate,
    DateOnly ValidUntil,
    IReadOnlyList<OfferScheduleLine> Schedule,
    string SnapshotFingerprint,
    long PropertyVersion,
    int PriceListRevision,
    int PaymentPlanRevision);

public sealed record CreateOfferRequest(
    OfferPreviewRequest Terms,
    string ExpectedSnapshotFingerprint);

public sealed record OfferDto(
    Guid Id,
    int Revision,
    string State,
    OfferPreviewResult Terms,
    DateTimeOffset CreatedAt);

public sealed record PriceListVersionDto(
    Guid Id,
    int Revision,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string VersionState,
    IReadOnlyList<PriceRuleInput> Rules);

public sealed record PriceListDto(
    Guid Id,
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    string State,
    long Version,
    Guid CurrentVersionId,
    int CurrentRevision,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    IReadOnlyList<PriceListVersionDto> Versions);

public sealed record PriceListSummaryDto(
    Guid Id,
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    string State,
    long Version,
    Guid CurrentVersionId,
    int CurrentRevision,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record PriceListPage(IReadOnlyList<PriceListSummaryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record CreatePriceListRevisionRequest(
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    IReadOnlyList<PriceRuleInput> Rules);

public sealed record PaymentPlanVersionDto(
    Guid Id,
    int Revision,
    string VersionState,
    IReadOnlyList<PaymentPlanLineInput> Lines);

public sealed record PaymentPlanDto(
    Guid Id,
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    string State,
    long Version,
    Guid CurrentVersionId,
    int CurrentRevision,
    IReadOnlyList<PaymentPlanVersionDto> Versions);

public sealed record PaymentPlanSummaryDto(
    Guid Id,
    Guid DevelopmentId,
    string Code,
    string DisplayName,
    string CurrencyCode,
    string State,
    long Version,
    Guid CurrentVersionId,
    int CurrentRevision);

public sealed record PaymentPlanPage(IReadOnlyList<PaymentPlanSummaryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record CreatePaymentPlanRevisionRequest(IReadOnlyList<PaymentPlanLineInput> Lines);

public sealed record OfferSummaryDto(
    Guid Id,
    Guid DevelopmentId,
    Guid PropertyRightId,
    Guid? CustomerPartyId,
    int CurrentRevision,
    string State,
    DateOnly? ValidUntil,
    string CurrencyCode,
    decimal NegotiatedPrice,
    DateTimeOffset CreatedAt);

public sealed record OfferPage(IReadOnlyList<OfferSummaryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record ReviseOfferRequest(
    OfferPreviewRequest Terms,
    string ExpectedSnapshotFingerprint,
    int ExpectedRevision);

public sealed record WithdrawOfferRequest(string Reason, int ExpectedRevision);

public sealed record InquiryPage(IReadOnlyList<InquiryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record QualifyInquiryRequest(Guid? CustomerPartyId = null, string? Notes = null);

public sealed record CloseInquiryRequest(string Reason);

public sealed record ReservationSummaryDto(
    Guid Id,
    Guid ClaimId,
    Guid DevelopmentId,
    string ReservationNumber,
    string State,
    string DepositState,
    Guid? DepositPaymentId,
    decimal? DepositAmount,
    string? DepositCurrencyCode,
    Guid? CustomerPartyId,
    Guid? InquiryId,
    Guid? OfferId,
    long ExpectedVersion,
    DateTimeOffset CreatedAt);

public sealed record ReservationDetailDto(
    Guid Id,
    Guid ClaimId,
    Guid DevelopmentId,
    string ReservationNumber,
    string State,
    string DepositState,
    Guid? DepositPaymentId,
    decimal? DepositAmount,
    string? DepositCurrencyCode,
    Guid? CustomerPartyId,
    Guid? InquiryId,
    Guid? OfferId,
    long ExpectedVersion,
    long ClaimVersion,
    IReadOnlyList<Guid> PropertyRightIds,
    DateTimeOffset CreatedAt);

public sealed record ReservationPage(IReadOnlyList<ReservationSummaryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record DisputeReservationRequest(string Reason, long ExpectedVersion);

public sealed record ExpireHoldsResult(int ExpiredCount);

public sealed record SaleContractSummaryDto(
    Guid Id,
    string ContractNumber,
    Guid DevelopmentId,
    Guid PropertyRightId,
    Guid? ReservationId,
    Guid? OfferId,
    string State,
    string LegalEffectState,
    string FinanceEffectState,
    DateOnly SignedOn,
    DateOnly? EffectiveOn,
    string CurrencyCode,
    decimal TotalConsideration,
    long Revision);

public sealed record SaleContractPage(IReadOnlyList<SaleContractSummaryDto> Items, int Page, int PageSize, bool HasMore);

public sealed record ContractInstallmentsDto(
    Guid ContractId,
    string ContractNumber,
    long Revision,
    string CurrencyCode,
    decimal TotalConsideration,
    Guid? DepositPaymentId,
    decimal? DepositAmount,
    string? DepositCurrencyCode,
    IReadOnlyList<ContractScheduleInput> Installments);
