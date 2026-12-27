namespace Shared.Contracts.Inventory;

public sealed record PurchaseReceiptRequest(Guid LegalEntityId, Guid PurchaseOrderId, string IdempotencyKey, DateOnly OperationalDate, DateOnly PostingDate,
    IReadOnlyList<PurchaseReceiptLine> Lines, Guid? SupplierPartyId = null, Guid? ProjectId = null);
public sealed record PurchaseReceiptLine(Guid PurchaseOrderLineId, Guid ProductVariantId, Guid WarehouseId, Guid? LocationId, Guid UnitOfMeasureId, decimal Quantity, Guid? LotId, Guid? SerialId, string InitialStockStatus = "Available", decimal? UnitCost = null, string? CurrencyCode = null);
public sealed record PurchaseReceiptResult(IReadOnlyList<Guid> ReceiptIds, IReadOnlyList<PurchaseReceiptLineResult> Lines, bool IdempotentReplay);
public sealed record PurchaseReceiptLineResult(Guid PurchaseOrderLineId, Guid ReceiptId, decimal Quantity);
public sealed record PurchaseReturnRequest(Guid LegalEntityId, Guid ReturnRequestId, string IdempotencyKey, DateOnly OperationalDate, DateOnly PostingDate, IReadOnlyList<PurchaseReturnLine> Lines, string FromStockStatus = "Available");
public sealed record PurchaseReturnLine(Guid PurchaseOrderLineId, Guid ProductVariantId, Guid WarehouseId, Guid? LocationId, Guid UnitOfMeasureId, decimal Quantity, Guid? LotId, Guid? SerialId);

public sealed record InventoryWarehouseScope(Guid WarehouseId, Guid LegalEntityId, Guid? BranchId);
public sealed record InventoryWarehouseOption(Guid Id, string Code, string Name, string LocationMode,
    Guid? DefaultLocationId, Guid? BranchId, bool Active);
public sealed record InventoryReceivingLocationOption(Guid Id, Guid WarehouseId, string Code, string Name,
    Guid? ParentLocationId, bool CanReceiveInto, bool Active, bool Hidden);

public interface IInventoryWarehouseScopeCapabilities
{
    Task<InventoryWarehouseScope?> GetWarehouseScopeAsync(Guid tenantId, Guid legalEntityId, Guid warehouseId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryWarehouseOption>> ListWarehouseOptionsAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryReceivingLocationOption>> ListReceivingLocationOptionsAsync(Guid tenantId, Guid legalEntityId, Guid warehouseId, CancellationToken cancellationToken = default);
}

public interface IInventoryPurchasingCapabilities
{
    Task<PurchaseReceiptResult> ReceivePurchaseAsync(Guid tenantId, Guid actorId, PurchaseReceiptRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> ReturnPurchaseAsync(Guid tenantId, Guid actorId, PurchaseReturnRequest request, CancellationToken cancellationToken = default);
}
