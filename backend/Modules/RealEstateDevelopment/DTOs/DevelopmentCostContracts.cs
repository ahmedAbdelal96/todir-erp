namespace Modules.RealEstateDevelopment.DTOs;

public sealed record CreateCostPoolRequest(
    Guid DevelopmentId,
    string PoolCode,
    string DisplayName,
    string ScopeKind,
    Guid? LocationId,
    Guid? PropertyUnitId,
    string AllocationMethod,
    string CurrencyCode,
    string PolicyReference);

public sealed record DevelopmentCostPoolDto(
    Guid Id,
    Guid DevelopmentId,
    string PoolCode,
    string DisplayName,
    string ScopeKind,
    Guid? LocationId,
    Guid? PropertyUnitId,
    string AllocationMethod,
    string CurrencyCode,
    string PolicyReference,
    string State,
    long Version);

public sealed record AttributeProjectCostRequest(
    Guid DevelopmentId,
    Guid ProjectId,
    Guid SourceFactId,
    Guid? PoolId,
    string TargetScopeKind,
    Guid? TargetLocationId,
    Guid? TargetUnitId,
    decimal AttributedAmount,
    Guid? CorrectionOfId,
    string EvidenceReference);

public sealed record CostSourceAttributionDto(
    Guid Id,
    Guid DevelopmentId,
    Guid ProjectId,
    Guid SourceFactId,
    string SourceModule,
    string SourceDocumentId,
    string CostCategory,
    Guid? PoolId,
    string TargetScopeKind,
    Guid? TargetLocationId,
    Guid? TargetUnitId,
    decimal SourceAmount,
    decimal AttributedAmount,
    string CurrencyCode,
    DateOnly FactDate,
    string State,
    Guid? CorrectionOfId,
    string EvidenceReference,
    DateTimeOffset CreatedAt);

public sealed record PreviewCostAllocationRequest(
    Guid PoolId,
    string? DriverBasisOverride,
    string PolicyReference,
    Guid? PriorRunId);

public sealed record CommitCostAllocationRequest(
    Guid PoolId,
    string? DriverBasisOverride,
    string PolicyReference,
    Guid? PriorRunId,
    string RunNumber);

public sealed record CostAllocationLineDto(
    Guid PropertyUnitId,
    string UnitCode,
    decimal Weight,
    decimal RawShare,
    decimal RoundedShare,
    decimal ResidualAdjustment,
    decimal FinalAmount,
    string CurrencyCode);

public sealed record CostAllocationPreviewDto(
    Guid DevelopmentId,
    Guid PoolId,
    string AllocationMethod,
    string DriverBasis,
    string CurrencyCode,
    decimal EligibleAmount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    decimal RoundingResidual,
    decimal TotalWeight,
    bool IsCorrection,
    Guid? PriorRunId,
    string PolicyReference,
    IReadOnlyList<CostAllocationLineDto> Lines,
    IReadOnlyList<string> Issues);

public sealed record CostAllocationRunDto(
    Guid Id,
    Guid DevelopmentId,
    Guid PoolId,
    string RunNumber,
    string AllocationMethod,
    string DriverBasis,
    string CurrencyCode,
    decimal EligibleAmount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    decimal RoundingResidual,
    decimal TotalWeight,
    Guid? PriorRunId,
    bool IsCorrection,
    string PolicyReference,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CostAllocationLineDto> Lines);

public sealed record CreateAssignedCollectionRightRequest(
    Guid DevelopmentId,
    Guid ContractId,
    Guid BeneficiaryPartyId,
    decimal AssignedAmount,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string AuthorityReference,
    string EvidenceReference);

public sealed record AssignedCollectionRightDto(
    Guid Id,
    Guid DevelopmentId,
    Guid ContractId,
    Guid BeneficiaryPartyId,
    decimal AssignedAmount,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string AuthorityReference,
    string EvidenceReference,
    string State,
    long Version);

public sealed record DevelopmentCostSummaryDto(
    Guid DevelopmentId,
    Guid ProjectId,
    string CurrencyCode,
    decimal ProjectActualCost,
    decimal ProjectOpenCommitment,
    decimal ProjectUncommittedEtc,
    decimal ProjectForecastTotalCost,
    decimal DirectAttributedCost,
    decimal SharedAllocatedCost,
    decimal UnallocatedAttributedCost,
    bool ConstructionActive,
    string Coverage,
    IReadOnlyList<string> Issues);

public sealed record UnitCostProfitabilityDto(
    Guid PropertyUnitId,
    string UnitCode,
    string CurrencyCode,
    decimal DirectCost,
    decimal SharedAllocatedCost,
    decimal TotalAllocatedCost,
    decimal? ContractConsideration,
    decimal? OperationalEstimatedMargin,
    bool IsOperationalEstimate,
    bool RecognizedAccountingProfitAvailable);

public sealed record DevelopmentCashForecastDto(
    Guid DevelopmentId,
    DateOnly AsOfDate,
    DateOnly HorizonEndDate,
    string CurrencyCode,
    decimal ExpectedCustomerCollections,
    decimal ConditionalContractualObligations,
    decimal AssignedRightsOutflow,
    decimal NetAvailableExpectedCollections,
    decimal ProjectOpenCommitments,
    decimal EstimatedCostToComplete,
    decimal? OperationalFundingGap,
    string Coverage,
    IReadOnlyList<string> Issues);
