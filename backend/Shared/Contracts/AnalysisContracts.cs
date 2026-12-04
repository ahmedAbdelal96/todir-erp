using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Analysis;

public sealed record CollectionsAnalysisQuery(
    Guid LegalEntityId,
    Guid? BranchId,
    IReadOnlyCollection<Guid>? PartyIds,
    DateOnly? AsOfDate,
    int Limit,
    DateOnly? DueBefore,
    string? Cursor);

public sealed record CollectionsAnalysisFact(
    Guid LegalEntityId,
    Guid PartyId,
    Guid SourceItemId,
    string SourceType,
    string SourceReference,
    string? SourceDisplayNumber,
    DateOnly DocumentDate,
    DateOnly PostingDate,
    DateOnly DueDate,
    string TransactionCurrency,
    decimal OriginalTransactionAmount,
    decimal SettledTransactionAmount,
    decimal OpenTransactionAmount,
    string BaseCurrency,
    decimal OriginalBaseAmount,
    decimal SettledBaseAmount,
    decimal OpenBaseAmount,
    string Status,
    long SourceVersion,
    string Polarity = "Debit",
    string? PartyDisplayName = null);

public sealed record CollectionsAnalysisPage(
    IReadOnlyList<CollectionsAnalysisFact> Items,
    string? NextCursor,
    bool Complete,
    IReadOnlyList<string> Warnings,
    string SourceWatermark);

public sealed record CollectionsAnalysisPartyIdentityRead(
    IReadOnlyDictionary<Guid, string> Names,
    DateTimeOffset ReadAt);

public interface ICollectionsAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }

    Task<CollectionsAnalysisPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);

    Task<CollectionsAnalysisPartyIdentityRead> ReadVisiblePartyDisplayNamesAsync(
        IReadOnlyCollection<Guid> partyIds,
        CancellationToken cancellationToken = default);
}

public interface ICollectionsAnalysisReadCapability
{
    Task<ICollectionsAnalysisReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        CollectionsAnalysisQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record CommercialSalesAnalysisQuery(
    Guid LegalEntityId,
    Guid? BranchId,
    DateOnly FromDate,
    DateOnly ToDate,
    int Limit,
    string? Cursor = null,
    string DateBasis = "DocumentDate");

/// <summary>Normalized, owner-issued commercial sale fact. Amounts are tax-exclusive net amounts.</summary>
public sealed record CommercialSalesFact(
    Guid LegalEntityId,
    Guid EconomicTransactionId,
    Guid SourceDocumentId,
    Guid? SourceLineId,
    string Channel,
    string SourceType,
    string SourceReference,
    DateOnly SaleDate,
    string CurrencyCode,
    decimal NetAmount,
    decimal GrossAmount,
    decimal TaxAmount,
    decimal DiscountAmount,
    bool IsReturn,
    Guid? BranchId = null,
    Guid? PartyId = null,
    Guid? ProductVariantId = null,
    string? PaymentMix = null,
    string? RegisterReference = null,
    string? RelatedSourceReference = null,
    bool SourceComplete = true,
    int SourceLineSequence = 0,
    string? PartyDisplayName = null);

public sealed record CommercialSalesReadMetadata(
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

public sealed record CommercialSalesPage(
    IReadOnlyList<CommercialSalesFact> Items,
    string? NextCursor,
    bool Complete,
    IReadOnlyList<string> Warnings,
    string SourceWatermark,
    string PopulationStatus = "Complete",
    bool PopulationBoundaryProven = true,
    bool WatermarkAvailable = false);

public interface ICommercialSalesAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }
    CommercialSalesReadMetadata Metadata => new(
        GetType().Name,
        SourceSnapshotId,
        DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow.AddMinutes(1),
        "RepeatableRead",
        true,
        null,
        true,
        false);
    Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);
}

public interface ICommercialSalesAnalysisReadCapability
{
    Task<ICommercialSalesAnalysisReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        CommercialSalesAnalysisQuery query,
        CancellationToken cancellationToken = default);
}

public static class CollectionsAnalysisEvidenceIdentity
{
    public static string For(string sourceType, Guid sourceItemId) => $"{sourceType}|{sourceItemId:D}";

    public static string? For(string? sourceType, Guid? sourceItemId)
        => sourceType is null || sourceItemId is null ? null : For(sourceType, sourceItemId.Value);
}
