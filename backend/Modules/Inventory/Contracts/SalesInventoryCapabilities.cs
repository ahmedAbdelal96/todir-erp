using Todir.Sales.Contracts;

namespace Todir.Inventory.Contracts;

public sealed class SalesInventoryCapabilities(IInventoryCapabilities inventory) : ISalesInventoryCapabilities
{
    public async Task<IReadOnlyList<SalesInventoryAvailabilityLine>> GetAvailabilityAsync(Guid tenantId,
        SalesInventoryAvailabilityRequest request, CancellationToken cancellationToken = default)
    {
        var variants = request.ProductVariantIds.Distinct().ToArray();
        if (variants.Length == 0) return [];
        var inventoryRows = new List<InventoryAvailabilityLine>();
        foreach (var batchVariants in variants.Chunk(500))
        {
            string? cursor = null;
            do
            {
                var page = await inventory.GetBatchAvailabilityPageAsync(tenantId,
                    new InventoryAvailabilityBatchRequest(batchVariants, request.LegalEntityId, request.WarehouseId,
                        request.WarehouseId is null ? null : [request.WarehouseId.Value], request.IncludeReservations,
                        cursor, PageSize: 500), cancellationToken);
                if (!page.CoveredProductVariantIds.Order().SequenceEqual(batchVariants.Order()))
                    throw new InvalidOperationException("inventory.availability_coverage_incomplete");
                inventoryRows.AddRange(page.Items);
                cursor = page.HasMore ? page.NextCursor
                    ?? throw new InvalidOperationException("inventory.availability_cursor_missing") : null;
            } while (cursor is not null);
        }
        return inventoryRows.Select(line => new SalesInventoryAvailabilityLine(line.ProductVariantId, line.WarehouseId,
            line.OnHand, line.Reserved, line.Available, line.InTransit, line.BaseUnitCode)).ToArray();
    }

    public Task<Guid> ReserveAsync(Guid tenantId, Guid actorId, SalesInventoryReservationRequest request,
        CancellationToken cancellationToken = default) => inventory.ReserveAsync(tenantId, actorId,
        new InventoryReservationRequest(request.ProductVariantId, request.LegalEntityId, request.WarehouseId, null,
            request.Quantity, "sales", request.SourceDocumentId, request.SourceLineId, request.IdempotencyKey,
            request.ExpiresAt, request.LotId, request.SerialId), cancellationToken);

    public Task ReleaseAsync(Guid tenantId, Guid actorId, Guid legalEntityId, Guid reservationId,
        CancellationToken cancellationToken = default) => inventory.ReleaseReservationAsync(tenantId, actorId,
        legalEntityId, reservationId, cancellationToken);

    public async Task<SalesInventoryIssueResult> IssueAsync(Guid tenantId, Guid actorId, SalesInventoryIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        var operationId = await inventory.ConsumeReservationAsync(tenantId, actorId, request.ReservationId,
            new InventoryMovementRequest(request.ProductVariantId, request.LegalEntityId, request.WarehouseId, null,
                request.Quantity, request.UnitOfMeasureId, request.ConversionFactorSnapshot, "sales", request.SourceDocumentId, request.IdempotencyKey,
                request.OperationalDate, request.PostingDate, LotId: request.LotId, SerialId: request.SerialId), cancellationToken);
        return new SalesInventoryIssueResult(operationId, request.Quantity);
    }

    public Task ReverseAsync(Guid tenantId, Guid actorId, Guid legalEntityId, Guid operationId, DateOnly operationalDate,
        DateOnly postingDate, string idempotencyKey, CancellationToken cancellationToken = default) => inventory.ReverseOperationAsync(
            tenantId, actorId, legalEntityId, operationId, operationalDate, postingDate, idempotencyKey, cancellationToken);

    public Task<Guid> ReceiveReturnAsync(Guid tenantId, Guid actorId, SalesInventoryReturnRequest request,
        CancellationToken cancellationToken = default) => inventory.ReceiveReturnAsync(tenantId, actorId,
        new InventoryReturnRequest(request.ProductVariantId, request.LegalEntityId, request.WarehouseId, request.LocationId,
            request.UnitOfMeasureId, request.Quantity, "sales", request.SourceDocumentId, request.SourceLineId,
            request.IdempotencyKey, request.OperationalDate, request.PostingDate, request.StockStatus,
            request.LotId, request.SerialId, request.UnitCost, request.CurrencyCode, request.ConversionFactorSnapshot), cancellationToken);

    public async Task<SalesInventoryReturnValuation> ResolveReturnValuationAsync(Guid tenantId, Guid legalEntityId,
        Guid sourceDocumentId, Guid sourceLineId, Guid productVariantId, Guid unitOfMeasureId,
        Guid? lotId, Guid? serialId, CancellationToken cancellationToken = default)
    {
        var valuation = await inventory.ResolveSalesReturnValuationAsync(tenantId, legalEntityId, sourceDocumentId,
            sourceLineId, productVariantId, unitOfMeasureId, lotId, serialId, cancellationToken);
        return new(valuation.UnitCostPerBaseUnit, valuation.CurrencyCode, valuation.EnteredUnitOfMeasureId,
            valuation.ConversionFactorSnapshot);
    }
}
