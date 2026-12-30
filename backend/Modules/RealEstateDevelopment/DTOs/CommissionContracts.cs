namespace Modules.RealEstateDevelopment.DTOs;

public sealed record CreateCommissionAgreementRequest(
    string AgreementCode,
    string Title,
    string BeneficiaryKind,
    Guid? PartyId,
    Guid? EmploymentId,
    Guid? DevelopmentId,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    decimal RatePercent,
    decimal? FixedAmount,
    decimal? MaxCapAmount,
    IReadOnlyList<string>? ExcludedComponents,
    string EarningTrigger,
    decimal? CollectionThresholdPercent,
    decimal? SigningSharePercent,
    bool ClawbackOnCancellation,
    string PolicyReference);

public sealed record CreateCommissionAgreementVersionRequest(
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    decimal RatePercent,
    decimal? FixedAmount,
    decimal? MaxCapAmount,
    IReadOnlyList<string>? ExcludedComponents,
    string EarningTrigger,
    decimal? CollectionThresholdPercent,
    decimal? SigningSharePercent,
    bool ClawbackOnCancellation,
    string PolicyReference,
    long ExpectedVersion);

public sealed record CommissionAgreementVersionDto(
    Guid Id,
    int VersionNumber,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    decimal RatePercent,
    decimal? FixedAmount,
    decimal? MaxCapAmount,
    IReadOnlyList<string> ExcludedComponents,
    string EarningTrigger,
    decimal? CollectionThresholdPercent,
    decimal? SigningSharePercent,
    bool ClawbackOnCancellation,
    string PolicyReference,
    DateTimeOffset CreatedAt);

public sealed record CommissionAgreementDto(
    Guid Id,
    Guid LegalEntityId,
    string AgreementCode,
    string Title,
    string BeneficiaryKind,
    Guid? PartyId,
    Guid? EmploymentId,
    Guid? DevelopmentId,
    string CurrencyCode,
    string State,
    long Version,
    IReadOnlyList<CommissionAgreementVersionDto> Versions);

public sealed record AttributionSplitInput(
    Guid AgreementId,
    decimal SplitPercent,
    string RoleLabel);

public sealed record RecordContractAttributionRequest(
    string AttributionMode,
    string? CrmReference,
    string EvidenceReference,
    bool MarkDisputed,
    string? DisputeReason,
    IReadOnlyList<AttributionSplitInput> Splits);

public sealed record ContractAttributionSplitDto(
    Guid Id,
    Guid AgreementId,
    Guid AgreementVersionId,
    string BeneficiaryKind,
    Guid? PartyId,
    Guid? EmploymentId,
    decimal SplitPercent,
    string RoleLabel);

public sealed record ContractAttributionDto(
    Guid Id,
    Guid ContractId,
    int ContractRevision,
    string? CrmReference,
    string AttributionMode,
    string State,
    string? DisputeReason,
    string EvidenceReference,
    long Version,
    IReadOnlyList<ContractAttributionSplitDto> Splits,
    DateTimeOffset CreatedAt);

public sealed record CalculateCommissionRequest(
    string EvidenceReference);

public sealed record ProgressCommissionRequest(
    string EvidenceReference);

public sealed record RequestCommissionSettlementRequest(
    DateOnly DocumentDate,
    string EvidenceReference);

public sealed record RecordCommissionClawbackRequest(
    decimal ClawbackAmount,
    string EvidenceReference);

public sealed record RecordCommissionRecoveryRequest(
    decimal RecoveredAmount,
    Guid? OwnerReceiptId,
    string EvidenceReference);
public sealed record ConfirmCommissionPaymentRequest(Guid PaymentId,string EvidenceReference);

public sealed record CommissionEventDto(
    Guid Id,
    string EventKind,
    decimal AmountDelta,
    string CurrencyCode,
    string? OwnerModule,
    string? OwnerReference,
    string EvidenceReference,
    DateTimeOffset CreatedAt);

public sealed record CommissionEntitlementDto(
    Guid Id,
    Guid ContractId,
    Guid AttributionId,
    Guid SplitId,
    Guid AgreementId,
    Guid AgreementVersionId,
    string StageCode,
    decimal CommissionBaseAmount,
    decimal ExcludedAmount,
    decimal CalculatedAmount,
    decimal EarnedAmount,
    decimal PayableAmount,
    decimal PaidAmount,
    decimal RecoverableAmount,
    decimal RecoveredAmount,
    string CurrencyCode,
    decimal QualifiedCollectedAmount,
    string? OwnerSettlementModule,
    string? OwnerSettlementRef,
    string EvidenceReference,
    long Version,
    IReadOnlyList<CommissionEventDto> Events);
