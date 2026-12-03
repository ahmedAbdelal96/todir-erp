using System.Text.Json;

namespace Modules.Analysis;

public sealed record AnalysisDefinitionDto(string Code, int Version, string DisplayNameAr, string DisplayNameEn, string Status);
public sealed record CreateAnalysisRunRequest(Guid LegalEntityId, Guid? BranchId, IReadOnlyCollection<Guid>? PartyIds, DateOnly? AsOfDate, DateOnly? DueBefore, int? PageSize,
    string Code = "collections-hygiene", DateOnly? FromDate = null, DateOnly? ToDate = null, string DateBasis = "PostingDate");
public sealed record AnalysisRunDto(Guid Id, string Code, string Status, Guid LegalEntityId, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt, IReadOnlyList<string> Warnings, string? FailureCode = null);
public sealed record AnalysisRunPage(IReadOnlyList<AnalysisRunDto> Items, string? NextCursor);
public sealed record AnalysisResultDto(Guid RunId, string Code, int DefinitionVersion, DateOnly CutoffDate, IReadOnlyList<AnalysisMetricDto> Metrics, IReadOnlyList<AnalysisPartySummaryDto> PartySummaries, IReadOnlyList<string> Warnings, string SourceWatermark, DateTimeOffset PublishedAt, SalesAnalysisDetailsDto? Sales = null, IReadOnlyList<AnalysisSourceMetadataDto>? SourceMetadata = null);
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
    string? ExplanationEn = null);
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
    string? ExplanationEn = null);
public sealed record ReviewRecommendationRequest(string Decision, string? Note, long ExpectedVersion);
public sealed record AnalysisJobClaim(Guid TenantId, Guid LegalEntityId, Guid JobId, Guid RunId, Guid LeaseId);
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
    bool WatermarkAvailable);

public sealed record SalesAnalysisAmountDto(string Currency, decimal Amount);
public sealed record SalesAnalysisCurrencySummaryDto(string Currency, decimal CurrentNetSales, decimal PreviousNetSales, decimal Returns, decimal ChangeAmount, decimal? ChangePercent);
public sealed record SalesAnalysisDimensionDto(string Dimension, string Identity, string Currency, decimal CurrentAmount, decimal PreviousAmount, decimal ChangeAmount, long CurrentCount, long PreviousCount, string DataQuality = "Complete");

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
    DateOnly ComparisonToExclusive);
public sealed record SalesAnalysisChannelDto(string Channel, string Currency, decimal NetSales, long SaleCount, decimal Returns, decimal DiscountAmount);
public sealed record SalesAnalysisCoverageDto(string Source, string Period, long IncludedDocuments, long IncludedLines, string Status, IReadOnlyList<string> Warnings, bool PopulationBoundaryProven = false, bool WatermarkAvailable = false);
