using System.Text.Json;

namespace Modules.Analysis;

public sealed record AnalysisDefinitionDto(string Code, int Version, string DisplayNameAr, string DisplayNameEn, string Status);
public sealed record CreateAnalysisRunRequest(Guid LegalEntityId, Guid? BranchId, IReadOnlyCollection<Guid>? PartyIds, DateOnly? AsOfDate, DateOnly? DueBefore, int? PageSize,
    string Code = "collections-hygiene", DateOnly? FromDate = null, DateOnly? ToDate = null, string DateBasis = "DocumentDate",
    Guid? WarehouseId = null, int? ExpiryHorizonDays = null, bool IncludeFinancialValues = false);
public sealed record AnalysisRunDto(
    Guid Id,
    string Code,
    string Status,
    Guid LegalEntityId,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<string> Warnings,
    string? FailureCode = null,
    Guid? BranchId = null,
    string? FromDate = null,
    string? ToDate = null,
    string? DueBefore = null,
    string? DateBasis = null,
    string? WarehouseId = null,
    string? AsOfDate = null,
    int? ExpiryHorizonDays = null,
    bool IncludeFinancialValues = false);
public sealed record AnalysisRunPage(IReadOnlyList<AnalysisRunDto> Items, string? NextCursor);
public sealed record AnalysisResultDto(Guid RunId, string Code, int DefinitionVersion, DateOnly CutoffDate, IReadOnlyList<AnalysisMetricDto> Metrics, IReadOnlyList<AnalysisPartySummaryDto> PartySummaries, IReadOnlyList<string> Warnings, string SourceWatermark, DateTimeOffset PublishedAt, SalesAnalysisDetailsDto? Sales = null, IReadOnlyList<AnalysisSourceMetadataDto>? SourceMetadata = null, InventoryIntelligenceDetailsDto? Inventory = null);
public sealed record AnalysisMetricDto(string Code, string LabelAr, string Currency, decimal Amount, long Count);
public sealed record AnalysisPartySummaryDto(
    string Label,
    string Currency,
    decimal OpenAmount,
    decimal OverdueAmount,
    long OpenItemCount,
    long PartialItemCount,
    Guid? PartyId = null,
    string DataQuality = "Complete",
    decimal GrossOpenDebitAmount = 0,
    decimal GrossDueDebitAmount = 0,
    decimal GrossOverdueDebitAmount = 0,
    decimal OpenCreditAmount = 0,
    decimal SignedNetOpenAmount = 0,
    decimal SignedNetDueAmount = 0);
public sealed record AnalysisEvidenceDto(
    string EvidenceType,
    string SourceReference,
    DateOnly? DueDate,
    string Currency,
    decimal OpenAmount,
    string Explanation,
    Guid? PartyId = null,
    string? PartyLabel = null,
    Guid? SourceItemId = null,
    string? SourceType = null,
    string? Polarity = null,
    long SourceVersion = 0,
    decimal? TransactionAmount = null,
    string? TransactionCurrency = null,
    string? ExplanationEn = null,
    string? AnalysisPeriod = null,
    decimal? Quantity = null,
    string? UnitCode = null,
    string? WarehouseLabel = null);
public sealed record AnalysisEvidencePage(IReadOnlyList<AnalysisEvidenceDto> Items, string? NextCursor);
public sealed record AnalysisRecommendationDto(
    Guid Id,
    string RuleCode,
    string Status,
    string Priority,
    string? PartyLabel,
    string Explanation,
    long Version,
    Guid? PartyId = null,
    string? SourceReference = null,
    string? Currency = null,
    decimal? Amount = null,
    int RuleVersion = 1,
    string Confidence = "High",
    string DataQuality = "Complete",
    IReadOnlyList<string>? EvidenceReferences = null,
    string? ExplanationEn = null,
    string PolicyVersion = "sales-policy-v1",
    string? PolicyFingerprint = null,
    string? SubjectLabel = null,
    string? OwnerFunction = null,
    string? SuggestedAction = null,
    decimal? Quantity = null,
    string? UnitCode = null,
    Guid? CategoryId = null,
    string? CategoryLabel = null);

internal static class AnalysisPermissionNames
{
    public static string ForDefinition(string code, string genericPermission)
        => code is CommercialSalesAnalyzer.Code or InventoryIntelligenceAnalyzer.Code && genericPermission.StartsWith("analysis.", StringComparison.Ordinal)
            ? $"analysis.{(code == CommercialSalesAnalyzer.Code ? "sales-intelligence" : "inventory-intelligence")}.{genericPermission[9..]}"
            : genericPermission;
}

public sealed record InventoryMetricDto(string Code, decimal Amount, string UnitCode, string? CurrencyCode = null, long Count = 0,
    string? SubjectLabel = null, Guid? CategoryId = null, string? CategoryLabel = null, DateOnly? ObservedOn = null);
public sealed record InventoryIntelligenceDetailsDto(string Completeness, DateOnly SnapshotDate, DateOnly ActivityFrom, DateOnly ActivityTo,
    Guid? BranchId, Guid? WarehouseId, DateTimeOffset SourceReadAtUtc, string IsolationLevel, bool ReadOnly,
    bool PopulationBoundaryProven, bool WatermarkAvailable, IReadOnlyList<string> SuppressedMetrics,
    IReadOnlyList<InventoryMetricDto> Metrics, IReadOnlyList<string> UnavailableSources, string PolicyVersion,
    int ExpiryHorizonDays = 30, bool IncludeFinancialValues = false);
public sealed record ReviewRecommendationRequest(string Decision, string? Note, long ExpectedVersion);
public sealed record AnalysisJobClaim(Guid TenantId, Guid LegalEntityId, Guid JobId, Guid RunId, Guid LeaseId,
    IReadOnlySet<string>? AuthorizedSourceModules = null);
public sealed record AnalysisWorkResult(AnalysisResultDto Result, IReadOnlyList<AnalysisEvidenceDto> Evidence, IReadOnlyList<AnalysisRecommendationDto> Recommendations);
public sealed class AnalysisException(string code, string message) : Exception(message) { public string Code { get; } = code; }

public sealed record AnalysisSourceMetadataDto(
    string SourceId,
    string SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset KnownAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string IsolationLevel,
    bool ReadOnly,
    string? DurableChangeMarker,
    bool PopulationBoundaryProven,
    bool WatermarkAvailable,
    long? PopulationDocumentCount = null,
    long? PopulationLineCount = null,
    IReadOnlyDictionary<string, decimal>? PopulationNetAmounts = null,
    IReadOnlyList<string>? Exclusions = null,
    string? BoundedPopulationFingerprint = null);

public sealed record SalesAnalysisAmountDto(string Currency, decimal Amount);
public sealed record SalesAnalysisCurrencySummaryDto(
    string Currency,
    decimal CurrentNetSales,
    decimal PreviousNetSales,
    decimal Returns,
    decimal ChangeAmount,
    decimal? ChangePercent,
    decimal CurrentGrossSales = 0,
    decimal PreviousGrossSales = 0,
    long CurrentDocumentCount = 0,
    long PreviousDocumentCount = 0,
    decimal CurrentDiscounts = 0,
    decimal PreviousDiscounts = 0,
    decimal? CurrentReturnRate = null,
    decimal? PreviousReturnRate = null,
    decimal PreviousReturns = 0,
    string DataQuality = "Complete");
public sealed record SalesAnalysisDimensionDto(string Dimension, string Identity, string Currency, decimal CurrentAmount, decimal PreviousAmount, decimal ChangeAmount, long CurrentCount, long PreviousCount, string DataQuality = "Complete", decimal? CurrentShare = null, decimal? PreviousShare = null);
public sealed record SalesAnalysisDiagnosticDto(string Code, string Currency, decimal Value, string DataQuality, string? SuppressionReason = null);

public sealed record SalesAnalysisDetailsDto(
    IReadOnlyList<SalesAnalysisChannelDto> Channels,
    IReadOnlyList<SalesAnalysisCoverageDto> Coverage,
    IReadOnlyList<string> SuppressedMetrics,
    IReadOnlyList<SalesAnalysisCurrencySummaryDto> CurrencySummaries,
    IReadOnlyList<SalesAnalysisDimensionDto> Dimensions,
    string Completeness,
    string DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    IReadOnlyList<SalesAnalysisDiagnosticDto>? Diagnostics = null,
    IReadOnlyList<SalesAnalysisPerformanceMetricDto>? Performance = null,
    string RecommendationPolicyVersion = "disabled",
    string? RecommendationPolicyFingerprint = null);
public sealed record SalesAnalysisPerformanceMetricDto(string Code, string Currency, decimal? CurrentValue, decimal? PreviousValue, decimal? ChangeAmount, decimal? ChangePercent, long CurrentDocumentCount, long PreviousDocumentCount, string DataQuality = "Complete");
public sealed record SalesAnalysisChannelDto(string Channel, string Currency, decimal NetSales, long SaleCount, decimal Returns, decimal DiscountAmount, decimal PreviousNetSales = 0, decimal ChangeAmount = 0, decimal? ChangePercent = null, string DataQuality = "Complete");
public sealed record SalesAnalysisCoverageDto(string Source, string Period, long IncludedDocuments, long IncludedLines, string Status, IReadOnlyList<string> Warnings, bool PopulationBoundaryProven = false, bool WatermarkAvailable = false, long? PopulationDocumentCount = null, long? PopulationLineCount = null, IReadOnlyDictionary<string, decimal>? PopulationNetAmounts = null, IReadOnlyList<string>? Exclusions = null);
