using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Purchasing;

/// <summary>Source-owned open purchase-order demand for read-only Inventory Intelligence.</summary>
public sealed record InventoryIntelligenceOpenPurchaseOrderLine(
    Guid SourceDocumentId,
    Guid SourceLineId,
    Guid LegalEntityId,
    Guid ProductVariantId,
    decimal RemainingQuantity,
    string? UomCode,
    string Status,
    DateOnly? PromisedDate,
    Guid? DestinationWarehouseId);

public sealed record InventoryIntelligencePurchaseOrderCursor(Guid PurchaseOrderId, Guid PurchaseOrderLineId);

/// <summary>
/// Exact population boundary observed in the same RepeatableRead snapshot as every page.
/// The upper key is null only when the population is empty.
/// </summary>
public sealed record InventoryIntelligencePurchaseOrderBoundary(
    long PopulationCount,
    InventoryIntelligencePurchaseOrderCursor? UpperBound,
    string SnapshotId,
    DateTimeOffset SnapshotStartedAtUtc,
    string IsolationLevel,
    bool ReadOnly,
    bool Complete);

public sealed record InventoryIntelligencePurchaseOrderPage(
    IReadOnlyList<InventoryIntelligenceOpenPurchaseOrderLine> Lines,
    InventoryIntelligencePurchaseOrderCursor? NextCursor,
    bool HasMore,
    bool Complete,
    InventoryIntelligencePurchaseOrderBoundary Boundary);

public interface IPurchasingInventoryIntelligenceReadSource
{
    Task<IPurchasingInventoryIntelligenceReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        Guid legalEntityId,
        int pageSize,
        CancellationToken cancellationToken = default);
}

public interface IPurchasingInventoryIntelligenceReadSession : IAsyncDisposable
{
    InventoryIntelligencePurchaseOrderBoundary Boundary { get; }

    Task<InventoryIntelligencePurchaseOrderPage> ReadPageAsync(
        InventoryIntelligencePurchaseOrderCursor? after,
        CancellationToken cancellationToken = default);
}
