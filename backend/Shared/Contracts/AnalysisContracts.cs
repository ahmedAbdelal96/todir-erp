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

public sealed record InventoryIntelligenceQuery(Guid LegalEntityId, Guid? BranchId, Guid? WarehouseId, DateOnly AsOfDate, DateOnly FromDate, DateOnly ToDate, int PageSize = 250, bool IncludeValuation = false);
public sealed record InventoryIntelligencePositionFact(
    Guid BalanceId, Guid ProductVariantId, Guid WarehouseId, string WarehouseName, Guid? BranchId,
    string StockStatus, decimal OnHandQuantity, decimal ReservedQuantity, decimal FreeQuantity,
    string BaseUnitCode, Guid? LotId, string? LotNumber, DateOnly? ExpiresOn,
    bool IsValuated, decimal? CarryingValue, string? CurrencyCode, string CostingMethod,
    decimal PeriodIssueQuantity, decimal PeriodReturnQuantity, decimal PeriodAdjustmentQuantity,
    DateOnly? LastEligibleConsumptionDate, long SourceVersion, long PeriodIssueMovementCount = 0,
    decimal PeriodNetConsumptionQuantity = 0, bool PeriodActivityLoaded = false, bool MovementOnly = false);
public sealed record InventoryIntelligencePage(IReadOnlyList<InventoryIntelligencePositionFact> Items, string? NextCursor,
    bool Complete, long? PopulationCount, IReadOnlyList<string> Warnings, string SnapshotId, DateTimeOffset ReadAtUtc,
    string IsolationLevel, bool ReadOnly, bool PopulationBoundaryProven, bool WatermarkAvailable, string? DurableChangeMarker);
public sealed record InventoryIntelligenceActivityFact(Guid ProductVariantId, decimal GrossIssueQuantity, decimal ReturnQuantity,
    decimal ReversedIssueQuantity, decimal NetConsumptionQuantity, decimal AdjustmentQuantity, long IssueMovementCount,
    DateOnly? LastIssueDate);
public sealed record InventoryIntelligenceActivityPage(IReadOnlyList<InventoryIntelligenceActivityFact> Items,
    string? NextCursor, bool Complete, long PopulationCount);
public sealed record InventoryIntelligenceNegativeStockFact(Guid ConditionId, Guid ProductVariantId,
    Guid WarehouseId, string WarehouseName, Guid? BranchId, string StockStatus, Guid? LotId, Guid? SerialId,
    decimal ShortfallBaseQuantity, Guid OpenedByMovementId, DateTimeOffset OpenedAt);
public sealed record InventoryIntelligenceNegativeStockPage(IReadOnlyList<InventoryIntelligenceNegativeStockFact> Items,
    string? NextCursor, bool Complete, long PopulationCount);
public sealed record InventoryIntelligenceReservationFact(Guid ReservationId, Guid ProductVariantId, Guid WarehouseId,
    string SourceModule, Guid SourceDocumentId, Guid? SourceLineId, decimal ReservedQuantity, string Status, DateTimeOffset? ExpiresAt);
public sealed record InventoryIntelligenceReservationPage(IReadOnlyList<InventoryIntelligenceReservationFact> Items, string? NextCursor, bool Complete);
public sealed record InventoryIntelligenceAdjustmentPatternFact(Guid ProductVariantId, Guid WarehouseId, Guid? BranchId,
    string WarehouseName, long ConfirmedOperationCount, decimal AbsoluteQuantity, string BaseUnitCode, DateOnly FirstOperationDate, DateOnly LastOperationDate,
    IReadOnlyList<Guid> SupportingOperationIds);
public sealed record InventoryIntelligenceAdjustmentPatternPage(IReadOnlyList<InventoryIntelligenceAdjustmentPatternFact> Items,
    string? NextCursor, bool Complete, bool Supported);
public interface IInventoryIntelligenceReadSession : IAsyncDisposable
{
    string SnapshotId { get; }
    Task<InventoryIntelligencePage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);
    Task<InventoryIntelligenceActivityPage> ReadActivityPageAsync(string? cursor, CancellationToken cancellationToken = default)
        => Task.FromResult(new InventoryIntelligenceActivityPage([], null, true, 0));
    Task<InventoryIntelligenceNegativeStockPage> ReadNegativeStockPageAsync(string? cursor, CancellationToken cancellationToken = default)
        => Task.FromResult(new InventoryIntelligenceNegativeStockPage([], null, true, 0));
    Task<InventoryIntelligenceReservationPage> ReadReservationsPageAsync(string? cursor, CancellationToken cancellationToken = default);
    Task<InventoryIntelligenceAdjustmentPatternPage> ReadAdjustmentPatternsPageAsync(string? cursor, CancellationToken cancellationToken = default)
        => Task.FromResult(new InventoryIntelligenceAdjustmentPatternPage([], null, true, false));
}
public interface IInventoryIntelligenceReadCapability
{
    Task<bool> IsScopeValidAsync(TenantId tenantId, Guid legalEntityId, Guid? branchId, Guid? warehouseId, CancellationToken cancellationToken = default);
    Task<IInventoryIntelligenceReadSession> BeginReadSessionAsync(TenantId tenantId, InventoryIntelligenceQuery query,
        CancellationToken cancellationToken = default);
}
public sealed record InventoryIntelligenceDemandQuery(Guid LegalEntityId, Guid? BranchId, DateOnly FromDate, DateOnly ToDate, int PageSize = 250);
public sealed record InventoryIntelligenceDemandFact(Guid SourceDocumentId, Guid SourceLineId, Guid ProductVariantId, Guid? BranchId,
    DateOnly? NeedDate, decimal RemainingBaseQuantity, string BaseUnitCode, string SourceReference, string SourceType);
public sealed record InventoryIntelligenceDemandPage(IReadOnlyList<InventoryIntelligenceDemandFact> Items, string? NextCursor,
    bool Complete, long? PopulationCount, string SnapshotId, DateTimeOffset ReadAtUtc, string IsolationLevel, bool ReadOnly,
    bool PopulationBoundaryProven, bool WatermarkAvailable, IReadOnlyList<string> Warnings);
public interface IInventoryIntelligenceDemandReadSession : IAsyncDisposable
{
    string SnapshotId { get; }
    Task<InventoryIntelligenceDemandPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);
}
public interface IInventoryIntelligenceDemandReadCapability
{
    Task<IInventoryIntelligenceDemandReadSession> BeginReadSessionAsync(TenantId tenantId, InventoryIntelligenceDemandQuery query,
        CancellationToken cancellationToken = default);
}
/// <summary>Production material requirements exposed by Manufacturing, independently from commercial demand.</summary>
public interface IInventoryIntelligenceProductionDemandReadCapability
{
    Task<IInventoryIntelligenceDemandReadSession> BeginReadSessionAsync(TenantId tenantId, InventoryIntelligenceDemandQuery query,
        CancellationToken cancellationToken = default);
}
