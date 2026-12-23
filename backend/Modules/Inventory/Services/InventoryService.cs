using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Repositories;
using Shared.Primitives.Identifiers;
using Todir.Inventory.Contracts;
using Shared.Contracts.Ledger;
using Shared.Contracts.Accounting;
using Shared.Contracts.Catalog;
using System.Globalization;
using System.Text;

namespace Modules.Inventory.Services;

/// <summary>Application boundary for Inventory workflows exposed to the API host.</summary>
public sealed class InventoryService(InventoryRepository repository, ILedgerPostingEngine? ledgerPosting = null,
    ILedgerControlBalanceRead? ledgerBalance = null, ICatalogCapabilities? catalog = null, TimeProvider? clock = null,
    InventoryOpeningBatchRepository? openingBatches = null) : IInventoryCapabilities, Shared.Contracts.Inventory.IInventoryPurchasingCapabilities, Shared.Contracts.Inventory.IInventoryWarehouseScopeCapabilities, Shared.Contracts.Inventory.IInventoryFixedAssetCapabilities, Shared.Contracts.Quality.IInventoryQualityCapabilities, Shared.Contracts.Quality.IInventoryQualityDispositionCapabilities, IInventoryAccountingRead
{
    public async Task<Shared.Contracts.SetupReadiness.OwnerSetupReadiness> GetSetupReadinessAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken = default)
    {
        var warehouses = await repository.ListWarehousesAsync(new TenantId(tenantId), legalEntityId, cancellationToken);
        var activeCount = warehouses.Count(warehouse => warehouse.Status == WarehouseStatus.Active);
        var missing = activeCount == 0 ? new[] { "active_warehouse" } : Array.Empty<string>();
        return new("inventory", "warehouse", legalEntityId, missing.Length == 0, activeCount, missing);
    }
    public Task<IReadOnlyList<InventoryAvailabilityLine>> GetBatchAvailabilityAsync(Guid tenantId, InventoryAvailabilityRequest request, CancellationToken cancellationToken = default) => repository.GetBatchAvailabilityAsync(new TenantId(tenantId), request, cancellationToken);
    public Task<InventoryAvailabilityBatchPage> GetBatchAvailabilityPageAsync(Guid tenantId, InventoryAvailabilityBatchRequest request, CancellationToken cancellationToken = default) => repository.GetBatchAvailabilityPageAsync(new TenantId(tenantId), request, cancellationToken);
    public async Task<Guid> ReserveAsync(Guid tenantId, Guid actorId, InventoryReservationRequest request, CancellationToken cancellationToken = default)
    {
        var result = await repository.ReserveAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
            new ReserveStockRequest(request.ProductVariantId, request.WarehouseId, request.LocationId, request.Quantity,
                request.SourceModule, request.SourceDocumentId, request.SourceLineId, request.IdempotencyKey, request.ExpiresAt,
                request.LotId, request.SerialId),
            Guid.CreateVersion7(), cancellationToken);
        return result.ReservationId;
    }
    public Task ReleaseReservationAsync(Guid tenantId, Guid actorId, Guid legalEntityId, Guid reservationId, CancellationToken cancellationToken = default) => repository.ReleaseReservationAsync(new TenantId(tenantId), actorId, legalEntityId, reservationId, Guid.CreateVersion7(), cancellationToken);
    public Task CancelReservationAsync(Guid tenantId, Guid actorId, Guid legalEntityId, Guid reservationId, CancellationToken cancellationToken = default) => repository.CancelReservationAsync(new TenantId(tenantId), actorId, legalEntityId, reservationId, Guid.CreateVersion7(), cancellationToken);
    public Task<int> ExpireReservationsAsync(Guid tenantId, Guid legalEntityId, int limit = 500, CancellationToken cancellationToken = default) => repository.ExpireReservationsAsync(new TenantId(tenantId), legalEntityId, limit, Guid.CreateVersion7(), cancellationToken);
    public async Task<int> ExpireDueReservationsAsync(int scopeLimit = 500, int perScopeLimit = 500,
        DateTimeOffset? asOf = null, CancellationToken cancellationToken = default)
    {
        if (perScopeLimit is < 1 or > 500) throw new InventoryException("inventory.page_size_invalid");
        var scopes = await repository.GetDueReservationScopesAsync(scopeLimit, asOf, cancellationToken);
        var expired = 0;
        foreach (var scope in scopes)
            expired += await repository.ExpireReservationsAsync(new TenantId(scope.TenantId), scope.LegalEntityId,
                perScopeLimit, Guid.CreateVersion7(), cancellationToken, asOf);
        return expired;
    }
    public async Task<Guid> ConsumeReservationAsync(Guid tenantId, Guid actorId, Guid reservationId, InventoryMovementRequest issue, CancellationToken cancellationToken = default)
    {
        var result = await repository.IssueAsync(new TenantId(tenantId), actorId, issue.LegalEntityId,
            new ConfirmStockMovementRequest(issue.ProductVariantId, issue.WarehouseId, issue.LocationId, issue.EnteredUomId,
                issue.Quantity, issue.OperationalDate, issue.PostingDate, issue.IdempotencyKey, issue.SourceModule,
                issue.SourceDocumentId, StockStatus.Available, issue.LotId, issue.SerialId), Guid.CreateVersion7(), null,
            cancellationToken, reservationId: reservationId);
        return result.OperationId;
    }
    public async Task<IReadOnlyList<InventoryMovementHistoryItem>> GetMovementHistoryAsync(Guid tenantId, InventoryMovementHistoryQuery query, CancellationToken cancellationToken = default)
    {
        var cursor = ParseCursor(query.Cursor);
        var page = await repository.GetMovementHistoryAsync(new TenantId(tenantId), query.LegalEntityId, query.ProductVariantId,
            query.WarehouseId, query.LocationId, query.LotId, query.SerialId, null, cursor?.EffectiveAt,
            cursor?.Sequence, cursor?.Id, query.PageSize, cancellationToken, query.From, query.To);
        return page.Items.Select(item => new InventoryMovementHistoryItem(item.Id, item.OperationId, item.ProductVariantId,
            item.WarehouseId, item.LocationId, item.SignedBaseQuantity, item.EffectiveAt, item.Sequence,
            item.MovementType, item.SourceModule, item.SourceDocumentId, item.LegacyReference)).ToArray();
    }
    public Task<InventoryValuationSnapshot?> GetValuationAsync(Guid tenantId, InventoryValuationQuery query, CancellationToken cancellationToken = default) => repository.GetValuationAsync(new TenantId(tenantId), query, cancellationToken);

    private const int ExportPageSize = 25;

    public async Task WriteStockBalancesCsvAsync(TenantId tenant, Guid entity, Guid? productVariantId, Guid? warehouseId, Stream output, CancellationToken ct)
    {
        await using var writer = CreateCsvWriter(output);
        await writer.WriteLineAsync("ProductVariantId,WarehouseId,LocationId,StockStatus,LotId,SerialId,OnHandBaseQuantity,ReservedBaseQuantity,AvailableBaseQuantity");
        string? cursor = null;
        do
        {
            var page = await repository.GetBalancesPageAsync(tenant, entity, productVariantId, warehouseId, cursor, ExportPageSize, ct);
            foreach (var item in page.Items)
                await WriteCsvRowAsync(writer, [item.ProductVariantId.ToString("D"), item.WarehouseId.ToString("D"), item.LocationId.ToString("D"), item.StockStatus,
                    item.LotId?.ToString("D") ?? "", item.SerialId?.ToString("D") ?? "", Number(item.OnHandBaseQuantity), Number(item.ReservedBaseQuantity), Number(item.AvailableBaseQuantity)]);
            cursor = page.NextCursor;
            if (!page.HasMore) break;
        } while (true);
    }

    public async Task WriteMovementHistoryCsvAsync(TenantId tenant, Guid entity, Guid? productVariantId, Guid? warehouseId,
        Guid? locationId, Guid? lotId, Guid? serialId, DateTimeOffset? from, DateTimeOffset? to, Stream output, CancellationToken ct)
    {
        await using var writer = CreateCsvWriter(output);
        await writer.WriteLineAsync("MovementId,ProductVariantId,WarehouseId,LocationId,StockStatus,LotId,SerialId,MovementType,SignedBaseQuantity,OperationalDate,PostingDate,EffectiveAt,SourceModule,SourceDocumentId,LegacyReference");
        DateTimeOffset? beforeEffectiveAt = null;
        long? beforeSequence = null;
        Guid? beforeId = null;
        do
        {
            var page = await repository.GetMovementHistoryAsync(tenant, entity, productVariantId, warehouseId, locationId, lotId, serialId,
                null, beforeEffectiveAt, beforeSequence, beforeId, ExportPageSize, ct, from, to);
            foreach (var item in page.Items)
                await WriteCsvRowAsync(writer, [item.Id.ToString("D"), item.ProductVariantId.ToString("D"), item.WarehouseId.ToString("D"), item.LocationId.ToString("D"),
                    item.StockStatus, item.LotId?.ToString("D") ?? "", item.SerialId?.ToString("D") ?? "", item.MovementType,
                    item.SignedBaseQuantity.ToString(CultureInfo.InvariantCulture), item.OperationalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    item.PostingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), item.EffectiveAt.ToString("O", CultureInfo.InvariantCulture),
                    item.SourceModule, item.SourceDocumentId?.ToString("D") ?? "", item.LegacyReference ?? ""]);
            if (!page.HasMore || page.Items.Count == 0) break;
            var last = page.Items[^1];
            beforeEffectiveAt = last.EffectiveAt;
            beforeSequence = last.Sequence;
            beforeId = last.Id;
        } while (true);
    }

    public async Task WritePostedCountVarianceCsvAsync(TenantId tenant, Guid entity, Guid countId, bool revealBlindExpected, Guid actorId, Stream output, CancellationToken ct)
    {
        var status = await repository.GetPhysicalCountStatusAsync(tenant, entity, countId, ct);
        if (status is null) throw new InventoryException("inventory.count_not_found");
        if (status != "Posted") throw new InventoryException("inventory.count_not_posted");

        await using var writer = CreateCsvWriter(output);
        await writer.WriteLineAsync("CountLineId,ProductVariantId,WarehouseId,LocationId,StockStatus,LotId,SerialId,ExpectedBaseQuantity,CountedBaseQuantity,VarianceBaseQuantity");
        var pageNumber = 1;
        var totalCount = 0;
        while (true)
        {
            var page = await repository.GetPhysicalCountLinesAsync(tenant, entity, countId, null, pageNumber, ExportPageSize, ct, revealBlindExpected, actorId);
            if (pageNumber == 1)
            {
                totalCount = page.TotalCount;
            }
            foreach (var item in page.Items)
            {
                if (item.Expected is null || item.Counted is null || item.Difference is null || item.Difference == 0m) continue;
                await WriteCsvRowAsync(writer, [item.Id.ToString("D"), item.ProductVariantId.ToString("D"), item.WarehouseId.ToString("D"), item.LocationId.ToString("D"),
                    item.StockStatus, item.LotId?.ToString("D") ?? "", item.SerialId?.ToString("D") ?? "", Number(item.Expected.Value), Number(item.Counted.Value), Number(item.Difference.Value)]);
            }
            if (page.Items.Count == 0 || pageNumber * page.PageSize >= totalCount) break;
            pageNumber++;
        }
    }

    public async Task WriteValuationCsvAsync(TenantId tenant, Guid entity, DateOnly asOfDate, Stream output, CancellationToken ct)
    {
        await using var writer = CreateCsvWriter(output);
        await writer.WriteLineAsync("ProductVariantId,Quantity,CarryingValue,CurrencyCode,CostingMethod,AsOfDate");
        Guid? cursor = null;
        do
        {
            var page = await repository.GetValuationReportPageAsync(tenant, entity, asOfDate, cursor, ExportPageSize, ct);
            foreach (var item in page.Items)
                await WriteCsvRowAsync(writer, [item.ProductVariantId.ToString("D"), Number(item.Quantity), Number(item.CarryingValue), item.CurrencyCode, item.CostingMethod, asOfDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)]);
            cursor = page.NextCursor;
            if (page.NextCursor is null) break;
        } while (true);
    }

    public static byte[] SerializeCsvForTesting(string header, IReadOnlyList<string[]> rows) => new UTF8Encoding(false).GetBytes(Csv(header, rows));

    private static StreamWriter CreateCsvWriter(Stream output) => new(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), 64 * 1024, leaveOpen: true);

    private static async Task WriteCsvRowAsync(TextWriter writer, string[] row)
    {
        await writer.WriteLineAsync(string.Join(',', row.Select(CsvCell)));
    }

    private static string Csv(string header, IReadOnlyList<string[]> rows)
    {
        var builder = new StringBuilder(Math.Max(128, rows.Count * 128));
        builder.AppendLine(header);
        foreach (var row in rows) builder.AppendLine(string.Join(',', row.Select(CsvCell)));
        return builder.ToString();
    }

    private static string CsvCell(string value)
    {
        var firstMeaningfulCharacter = value.AsSpan().TrimStart();
        var isNegativeNumericValue = firstMeaningfulCharacter.Length > 1 && firstMeaningfulCharacter[0] == '-'
            && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out _);
        var safe = firstMeaningfulCharacter.Length > 0
            && (firstMeaningfulCharacter[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            && !isNegativeNumericValue ? $"'{value}" : value;
        return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    public async Task<Shared.Contracts.Inventory.FixedAssetInventorySourceSnapshot?> GetInternalUseCapitalizationSourceAsync(
        TenantId tenantId, Guid legalEntityId, Guid productVariantId, Guid? serialId, DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var valuation = await repository.GetValuationAsync(tenantId,
            new InventoryValuationQuery(legalEntityId, productVariantId, asOfDate), cancellationToken);
        if (valuation is null || valuation.Quantity <= 0m || valuation.CarryingValue <= 0m)
            return null;

        var history = await repository.GetMovementHistoryAsync(tenantId, legalEntityId, productVariantId,
            null, null, null, serialId, null, null, null, null, 100, cancellationToken);
        return new Shared.Contracts.Inventory.FixedAssetInventorySourceSnapshot(
            productVariantId, serialId, valuation.Quantity, valuation.CarryingValue,
            valuation.CurrencyCode, valuation.CostingMethod, asOfDate,
            history.Items.Select(item => item.Id).ToArray(),
            history.Items.Where(item => item.SourceDocumentId is not null)
                .Select(item => item.SourceDocumentId!.Value).Distinct().ToArray());
    }
    public async Task<IReadOnlyList<InventoryNegativeStockCondition>> GetNegativeStockConditionsAsync(Guid tenantId, Guid legalEntityId,
        string? status = "Active", DateTimeOffset? beforeOpenedAt = null, Guid? beforeId = null, int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        (await repository.GetNegativeStockConditionsAsync(new TenantId(tenantId), legalEntityId, status, beforeOpenedAt, beforeId, pageSize, cancellationToken))
            .Select(row => new InventoryNegativeStockCondition(row.Id, row.ProductVariantId, row.WarehouseId, row.LocationId,
                row.StockStatus, row.LotId, row.SerialId, row.Status, row.ShortfallBaseQuantity, row.OpenedByMovementId,
                row.LastSeenMovementId, row.ResolvedByMovementId, row.OpenedAt, row.ResolvedAt)).ToArray();
    public Task<InventoryLocationSuggestion?> SuggestPutawayAsync(Guid tenantId, Guid legalEntityId, Guid productVariantId, Guid? warehouseId, CancellationToken cancellationToken = default) => repository.SuggestPutawayAsync(new TenantId(tenantId), legalEntityId, productVariantId, warehouseId, cancellationToken);
    public Task<IReadOnlyList<InventoryLocationSuggestion>> SuggestPickingAsync(Guid tenantId, Guid legalEntityId, Guid productVariantId, Guid? warehouseId, int limit = 100, CancellationToken cancellationToken = default) => repository.SuggestPickingAsync(new TenantId(tenantId), legalEntityId, productVariantId, warehouseId, limit, cancellationToken);
    public async Task<InventoryReconciliationSnapshot> ReconcileAsync(Guid tenantId, Guid legalEntityId,
        DateOnly asOfDate, CancellationToken cancellationToken = default)
    {
        if (ledgerPosting is null || ledgerBalance is null) throw new InventoryException("inventory.ledger_read_capability_required");
        var tenant = new TenantId(tenantId);
        var entity = new LegalEntityId(legalEntityId);
        var configurationId = await ledgerPosting.GetActiveConfigurationVersionIdAsync(tenant, entity, cancellationToken);
        var ledger = await ledgerBalance.GetControlBalanceAsync(tenant, entity, "Inventory", configurationId, asOfDate, cancellationToken);
        var inventory = await repository.GetValuationTotalAsync(tenant, legalEntityId, asOfDate, cancellationToken);
        if (inventory is not null && !string.Equals(inventory.CurrencyCode, ledger.BaseCurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new InventoryException("inventory.valuation_currency_mismatch");
        var inventoryValue = inventory?.CarryingValue ?? 0m;
        var difference = inventoryValue - ledger.SignedBaseBalance;
        var diagnostics = new List<string>();
        if (inventory is null && ledger.SignedBaseBalance != 0m) diagnostics.Add("ledger_inventory_without_valuation");
        if (inventory is not null && ledger.SignedBaseBalance == 0m && inventoryValue != 0m) diagnostics.Add("valuation_without_ledger_balance");
        if (difference != 0m && diagnostics.Count == 0) diagnostics.Add("inventory_ledger_balance_difference");
        return new InventoryReconciliationSnapshot(legalEntityId, asOfDate, inventoryValue, ledger.SignedBaseBalance,
            difference, ledger.BaseCurrencyCode, difference == 0m ? "Reconciled" : "Difference", diagnostics);
    }
    public async Task<InventoryAccountingReconciliation> ReconcileInventoryAsync(TenantId tenantId, LegalEntityId legalEntityId, DateOnly asOfDate, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await ReconcileAsync(tenantId.Value, legalEntityId.Value, asOfDate, cancellationToken);
            return new(result.LegalEntityId, result.AsOfDate, result.InventoryValue, result.LedgerValue, result.Difference,
                result.CurrencyCode, result.Status, result.Diagnostics, true);
        }
        catch (InventoryException exception) when (exception.Code is "inventory.ledger_read_capability_required" or "inventory.valuation_currency_mismatch")
        {
            return new(legalEntityId.Value, asOfDate, 0m, 0m, 0m, string.Empty, "NotReady", [exception.Code], false);
        }
    }
    public async Task<InventoryScanResult?> ResolveScanAsync(Guid tenantId, Guid legalEntityId, string code, CancellationToken cancellationToken = default)
    {
        if (catalog is null) throw new InventoryException("inventory.catalog_read_capability_required");
        var tenant = new TenantId(tenantId);
        var normalized = code?.Trim() ?? string.Empty;
        if (normalized.Length is < 1 or > 160) throw new InventoryException("inventory.scan_code_invalid");
        var owned = await repository.ResolveOwnedScanAsync(tenant, legalEntityId, normalized, cancellationToken);
        var product = await catalog.ResolveVariantAsync(tenant, normalized, (clock ?? TimeProvider.System).GetUtcNow(), legalEntityId, cancellationToken);
        if (product is not null && owned is not null)
            throw new InventoryException("inventory.scan_ambiguous");
        if (product is not null)
            return new InventoryScanResult("Product", product.ProductVariantId, product.ProductVariantId, null,
                product.Sku ?? product.DisplayName, "Active");
        return owned;
    }

    public async Task<PhysicalCountScanResult> ScanPhysicalCountAsync(TenantId tenant, Guid actor, Guid entity, Guid countId,
        EnterPhysicalCountScanRequest request, Guid correlationId, CancellationToken ct)
    {
        if (catalog is null) throw new InventoryException("inventory.catalog_read_capability_required");
        var code = request.Code?.Trim() ?? string.Empty;
        var commandId = request.CommandId?.Trim() ?? string.Empty;
        if (code.Length is < 1 or > 160 || commandId.Length is < 1 or > 200 || request.Quantity <= 0m)
            throw new InventoryException("inventory.scan_code_invalid");
        var scan = await ResolveScanAsync(tenant.Value, entity, code, ct)
            ?? throw new InventoryException("inventory.scan_not_found");
        return await repository.EnterPhysicalCountScanAsync(tenant, actor, entity, countId, scan, code, commandId, request.Quantity, correlationId, ct);
    }

    public Task<Warehouse> CreateWarehouseAsync(TenantId tenant, Guid actor, Guid entity, CreateWarehouseRequest request, Guid correlationId, CancellationToken ct) => repository.CreateWarehouseAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<IReadOnlyList<Warehouse>> ListWarehousesAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ListWarehousesAsync(tenant, entity, ct);
    public Task<Warehouse> ChangeWarehouseStatusAsync(TenantId tenant, Guid actor, Guid entity, Guid warehouseId, WarehouseStatus status, Guid correlationId, CancellationToken ct) => repository.ChangeWarehouseStatusAsync(tenant, actor, entity, warehouseId, status, correlationId, ct);
    public Task<InventoryLocation> CreateLocationAsync(TenantId tenant, Guid actor, Guid entity, CreateLocationRequest request, Guid correlationId, CancellationToken ct) => repository.CreateLocationAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<IReadOnlyList<InventoryLocation>> ListLocationsAsync(TenantId tenant, Guid entity, Guid warehouseId, CancellationToken ct) => repository.ListLocationsAsync(tenant, entity, warehouseId, ct);
    public Task<InventoryLocation> MoveLocationAsync(TenantId tenant, Guid actor, Guid entity, Guid locationId, MoveLocationRequest request, Guid correlationId, CancellationToken ct) => repository.MoveLocationAsync(tenant, actor, entity, locationId, request, correlationId, ct);
    public Task ArchiveLocationAsync(TenantId tenant, Guid actor, Guid entity, Guid locationId, Guid correlationId, CancellationToken ct) => repository.ArchiveLocationAsync(tenant, actor, entity, locationId, correlationId, ct);
    public Task<InventoryProfile> SaveProfileAsync(TenantId tenant, Guid actor, Guid entity, CreateInventoryProfileRequest request, Guid correlationId, CancellationToken ct) => repository.SaveProfileAsync(tenant, actor, entity, request, correlationId, ct);
    public async Task<InventoryTrackingView?> GetProductTrackingAsync(TenantId tenant, Guid entity, Guid productVariantId, CancellationToken ct)
    {
        var tracking = await repository.GetProductTrackingAsync(tenant, entity, productVariantId, ct);
        return tracking is { } mode ? new InventoryTrackingView(productVariantId, mode) : null;
    }
    public Task<InventoryReceiptTraceabilityOptionsView> GetReceiptTraceabilityOptionsAsync(TenantId tenant, Guid entity, Guid productVariantId, CancellationToken ct) =>
        repository.GetReceiptTraceabilityOptionsAsync(tenant, entity, productVariantId, ct);
    public Task<TraceabilityRecord> CreateLotAsync(TenantId tenant, Guid actor, Guid entity, CreateLotRequest request, Guid correlationId, CancellationToken ct) => repository.CreateLotAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<TraceabilityRecord> CreateSerialAsync(TenantId tenant, Guid actor, Guid entity, CreateSerialRequest request, Guid correlationId, CancellationToken ct) => repository.CreateSerialAsync(tenant, actor, entity, request, correlationId, ct);
    public async Task<IReadOnlyList<InventoryLotView>> ListLotsAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct) =>
        await EnrichProductsAsync(await repository.ListLotsAsync(tenant, entity, limit, ct), tenant, entity, (row, identity) => row with { ProductDisplayName = identity.DisplayName, ProductSku = identity.Sku }, ct);
    public async Task<IReadOnlyList<InventorySerialView>> ListSerialsAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct) =>
        await EnrichProductsAsync(await repository.ListSerialsAsync(tenant, entity, limit, ct), tenant, entity, (row, identity) => row with { ProductDisplayName = identity.DisplayName, ProductSku = identity.Sku }, ct);
    public async Task<IReadOnlyList<InventoryTransferView>> ListTransfersAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct) =>
        await EnrichProductsAsync(await repository.ListTransfersAsync(tenant, entity, limit, ct), tenant, entity, (row, identity) => row with { ProductDisplayName = identity.DisplayName, ProductSku = identity.Sku }, ct);
    public async Task<IReadOnlyList<InventoryReservationView>> ListReservationsAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct) =>
        await EnrichProductsAsync(await repository.ListReservationsAsync(tenant, entity, limit, ct), tenant, entity, (row, identity) => row with { ProductDisplayName = identity.DisplayName, ProductSku = identity.Sku }, ct);
    public async Task<IReadOnlyList<AdjustmentRequestView>> ListAdjustmentRequestsAsync(TenantId tenant, Guid entity, int limit, CancellationToken ct) =>
        await EnrichProductsAsync(await repository.ListAdjustmentRequestsAsync(tenant, entity, limit, ct), tenant, entity, (row, identity) => row with { ProductDisplayName = identity.DisplayName, ProductSku = identity.Sku }, ct);
    public async Task<IReadOnlyList<InventoryBalanceView>> GetBalancesAsync(TenantId tenant, Guid entity, Guid? variantId, Guid? warehouseId, int limit, CancellationToken ct)
    {
        var balances = await repository.GetBalancesAsync(tenant, entity, variantId, warehouseId, limit, ct);
        if (balances.Count == 0 || catalog is null) return balances;

        var identities = await catalog.FindVariantsBatchAsync(tenant, balances.Select(balance => balance.ProductVariantId).Distinct().ToArray(), entity, ct);
        var templateIds = identities.Values.Select(identity => identity.ProductTemplateId).Distinct().ToArray();
        var templateReferences = templateIds.Length == 0
            ? new Dictionary<Guid, CatalogProductTemplateReferences>()
            : await catalog.GetProductTemplateReferencesBatchAsync(tenant, templateIds, entity, ct);
        return balances.Select(balance => identities.TryGetValue(balance.ProductVariantId, out var identity)
            ? balance with
            {
                ProductDisplayName = identity.DisplayName,
                ProductSku = identity.Sku ?? (templateReferences.TryGetValue(identity.ProductTemplateId, out var template) ? template.ProductTemplateCode : null)
            }
            : balance).ToArray();
    }

    private async Task<IReadOnlyList<T>> EnrichProductsAsync<T>(
        IReadOnlyList<T> rows,
        TenantId tenant,
        Guid entity,
        Func<T, CatalogVariantIdentity, T> enrich,
        CancellationToken ct)
    {
        if (rows.Count == 0 || catalog is null) return rows;
        var variantIds = rows.Select(row => row switch
        {
            InventoryLotView lot => lot.ProductVariantId,
            InventorySerialView serial => serial.ProductVariantId,
            InventoryTransferView transfer => transfer.ProductVariantId,
            InventoryReservationView reservation => reservation.ProductVariantId,
            AdjustmentRequestView adjustment => adjustment.ProductVariantId,
            _ => Guid.Empty
        }).Where(id => id != Guid.Empty).Distinct().ToArray();
        if (variantIds.Length == 0) return rows;
        var identities = await catalog.FindVariantsBatchAsync(tenant, variantIds, entity, ct);
        var templateIds = identities.Values.Select(identity => identity.ProductTemplateId).Distinct().ToArray();
        var references = templateIds.Length == 0
            ? new Dictionary<Guid, CatalogProductTemplateReferences>()
            : await catalog.GetProductTemplateReferencesBatchAsync(tenant, templateIds, entity, ct);
        return rows.Select(row =>
        {
            var productVariantId = row switch
            {
                InventoryLotView lot => lot.ProductVariantId,
                InventorySerialView serial => serial.ProductVariantId,
                InventoryTransferView transfer => transfer.ProductVariantId,
                InventoryReservationView reservation => reservation.ProductVariantId,
                AdjustmentRequestView adjustment => adjustment.ProductVariantId,
                _ => Guid.Empty
            };
            if (!identities.TryGetValue(productVariantId, out var identity)) return row;
            var resolved = identity with
            {
                Sku = identity.Sku ?? (references.TryGetValue(identity.ProductTemplateId, out var template) ? template.ProductTemplateCode : null)
            };
            return enrich(row, resolved);
        }).ToArray();
    }
    public Task<InventoryBalanceSummaryView> GetBalanceSummaryAsync(TenantId tenant, Guid entity, Guid? warehouseId, CancellationToken ct) => repository.GetBalanceSummaryAsync(tenant, entity, warehouseId, ct);
    public Task<InventoryBalancesPage> GetBalancesPageAsync(TenantId tenant, Guid entity, Guid? variantId, Guid? warehouseId, string? cursor, int limit, CancellationToken ct) => repository.GetBalancesPageAsync(tenant, entity, variantId, warehouseId, cursor, limit, ct);
    public Task<InventoryMovementPage> GetMovementHistoryAsync(TenantId tenant, Guid entity, Guid? variantId, Guid? warehouseId, Guid? locationId, Guid? lotId, Guid? serialId, Guid? sourceDocumentId, DateTimeOffset? beforeEffectiveAt, long? beforeSequence, Guid? beforeId, int limit, CancellationToken ct, string? movementType = null) => repository.GetMovementHistoryAsync(tenant, entity, variantId, warehouseId, locationId, lotId, serialId, sourceDocumentId, beforeEffectiveAt, beforeSequence, beforeId, limit, ct, movementType: movementType);
    public Task<IReadOnlyList<NegativeStockConditionView>> GetNegativeStockConditionsAsync(TenantId tenant, Guid entity, string? status, DateTimeOffset? beforeOpenedAt, Guid? beforeId, int limit, CancellationToken ct) => repository.GetNegativeStockConditionsAsync(tenant, entity, status, beforeOpenedAt, beforeId, limit, ct);
    public Task<IReadOnlyList<InventoryAsOfView>> GetStockAsOfAsync(TenantId tenant, Guid entity, DateTimeOffset asOf, Guid? variantId, Guid? warehouseId, int limit, CancellationToken ct) => repository.GetStockAsOfAsync(tenant, entity, asOf, variantId, warehouseId, limit, ct);
    public Task<IReadOnlyList<ProductLocatorView>> LocateProductAsync(TenantId tenant, Guid entity, Guid variantId, int limit, CancellationToken ct) => repository.LocateProductAsync(tenant, entity, variantId, limit, ct);
    public Task<InventoryOperationResult> ReceiveAsync(TenantId tenant, Guid actor, Guid entity, ConfirmStockMovementRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ReceiveAsync(tenant, actor, entity, request, correlationId, traceParent, ct);
    public Task<Shared.Contracts.Inventory.InventoryOperationSnapshot?> GetOperationSnapshotAsync(Guid tenantId, Guid legalEntityId, Guid operationId, CancellationToken ct = default) => repository.GetOperationSnapshotAsync(new TenantId(tenantId), legalEntityId, operationId, ct);
    public Task<Shared.Contracts.Inventory.InventoryOperationSnapshot?> FindOperationBySourceAsync(Guid tenantId, Guid legalEntityId, string sourceModule, Guid sourceDocumentId, string idempotencyKey, CancellationToken ct = default) => repository.FindOperationBySourceAsync(new TenantId(tenantId), legalEntityId, sourceModule, sourceDocumentId, idempotencyKey, ct);

    public Task<Shared.Contracts.Inventory.InventoryLotSnapshot?> GetLotSnapshotAsync(Guid tenantId, Guid legalEntityId, Guid lotId, CancellationToken ct = default) => repository.GetLotSnapshotAsync(new TenantId(tenantId), legalEntityId, lotId, ct);
    public async Task<Guid> ReceiveAsync(Guid tenantId, Guid actorId, Shared.Contracts.Inventory.InventoryMovementRequest receipt, CancellationToken cancellationToken = default)
    {
        var result = await repository.ReceiveAsync(new TenantId(tenantId), actorId, receipt.LegalEntityId,
            new ConfirmStockMovementRequest(receipt.ProductVariantId, receipt.WarehouseId, receipt.LocationId, receipt.EnteredUomId,
                receipt.Quantity, receipt.OperationalDate, receipt.PostingDate, receipt.IdempotencyKey, receipt.SourceModule,
                receipt.SourceDocumentId, StockStatus.Available, receipt.LotId, receipt.SerialId, receipt.UnitCost, receipt.CurrencyCode,
                ExpectedConversionFactorSnapshot: receipt.ConversionFactorSnapshot), Guid.CreateVersion7(), null, cancellationToken);
        return result.OperationId;
    }
    public async Task<Shared.Contracts.Inventory.PurchaseReceiptResult> ReceivePurchaseAsync(Guid tenantId, Guid actorId, Shared.Contracts.Inventory.PurchaseReceiptRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Lines.Count is < 1 or > 500 || string.IsNullOrWhiteSpace(request.IdempotencyKey)
            || request.Lines.Select(line => line.PurchaseOrderLineId).Distinct().Count() != request.Lines.Count)
            throw new InventoryException("inventory.purchase_receipt_request_invalid");

        var requests = request.Lines.Select(line =>
        {
            if (!Enum.TryParse<StockStatus>(line.InitialStockStatus, true, out var status) || status == StockStatus.InTransit)
                throw new InventoryException("inventory.receipt_status_invalid");
            return new ConfirmStockMovementRequest(line.ProductVariantId, line.WarehouseId, line.LocationId, line.UnitOfMeasureId, line.Quantity,
                request.OperationalDate, request.PostingDate, request.IdempotencyKey + ":" + line.PurchaseOrderLineId.ToString("D"), "purchasing", request.PurchaseOrderId,
                status, line.LotId, line.SerialId, line.UnitCost, line.CurrencyCode, SupplierPartyId: request.SupplierPartyId);
        }).ToArray();
        var results = await repository.ReceiveBatchAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
            requests, Guid.CreateVersion7(), cancellationToken);
        return new(results.Select(result => result.OperationId).ToArray(),
            request.Lines.Zip(results, (line, result) => new Shared.Contracts.Inventory.PurchaseReceiptLineResult(line.PurchaseOrderLineId, result.OperationId, line.Quantity)).ToArray(),
            results.All(result => result.IdempotentReplay));
    }

    public async Task<IReadOnlyList<Guid>> ReturnPurchaseAsync(Guid tenantId, Guid actorId, Shared.Contracts.Inventory.PurchaseReturnRequest request, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<StockStatus>(request.FromStockStatus, true, out var fromStatus)
            || fromStatus is not (StockStatus.Available or StockStatus.QualityHold))
            throw new InventoryException("inventory.return_source_status_invalid");
        var operations = new List<Guid>();
        foreach (var line in request.Lines)
        {
            var result = await repository.IssueAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
                new ConfirmStockMovementRequest(line.ProductVariantId, line.WarehouseId, line.LocationId, line.UnitOfMeasureId, line.Quantity,
                    request.OperationalDate, request.PostingDate, request.IdempotencyKey + ":" + line.PurchaseOrderLineId.ToString("D"), "purchasing", request.ReturnRequestId,
                    fromStatus, line.LotId, line.SerialId), Guid.CreateVersion7(), null, cancellationToken,
                allowRestrictedStatus: true);
            operations.Add(result.OperationId);
        }
        return operations;
    }
    public Task<InventoryOperationResult> IssueAsync(TenantId tenant, Guid actor, Guid entity, ConfirmStockMovementRequest request, Guid correlationId, string? traceParent, CancellationToken ct, bool canOverrideNegativeStock = false) => repository.IssueAsync(tenant, actor, entity, request, correlationId, traceParent, ct, canOverrideNegativeStock);
    public Task<IssueStockBatchResult> IssueBatchAsync(TenantId tenant, Guid actor, Guid entity,
        IssueStockBatchRequest request, Guid correlationId, string? traceParent, CancellationToken ct,
        bool canOverrideNegativeStock = false) => repository.IssueBatchAsync(tenant, actor, entity, request,
            correlationId, traceParent, ct, canOverrideNegativeStock);
    public Task<InventoryOperationResult> ConsumeReservationAsync(TenantId tenant, Guid actor, Guid entity, Guid reservationId, ConfirmStockMovementRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.IssueAsync(tenant, actor, entity, request, correlationId, traceParent, ct, reservationId: reservationId);
    public Task<InventoryOperationResult> OpenAsync(TenantId tenant, Guid actor, Guid entity, ConfirmStockMovementRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.OpenAsync(tenant, actor, entity, request, correlationId, traceParent, ct);
    public Task<OpeningStockBatchView> CreateOpeningBatchAsync(TenantId tenant, Guid actor, Guid entity,
        CreateOpeningStockBatchRequest request, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .CreateAsync(tenant, actor, entity, request, ct);
    public Task<OpeningStockBatchView> GetOpeningBatchAsync(TenantId tenant, Guid entity, Guid batchId, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .GetAsync(tenant, entity, batchId, ct);
    public Task<OpeningStockBatchView?> GetOpeningBatchByIdempotencyKeyAsync(TenantId tenant, Guid entity, string idempotencyKey, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .GetByIdempotencyKeyAsync(tenant, entity, idempotencyKey, ct);
    public Task<OpeningStockBatchView> CorrectOpeningBatchLineAsync(TenantId tenant, Guid actor, Guid entity, Guid batchId, Guid lineId,
        CorrectOpeningStockBatchLineRequest request, Guid correlationId, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .CorrectLineAsync(tenant, actor, entity, batchId, lineId, request, correlationId, ct);
    public Task<IReadOnlyList<Guid>?> GetOpeningBatchWarehouseIdsAsync(TenantId tenant, Guid entity, Guid batchId, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .GetWarehouseIdsAsync(tenant, entity, batchId, ct);
    public Task<bool> OpeningBatchRequiresValuationPermissionAsync(TenantId tenant, Guid entity, Guid batchId, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .RequiresValuationPermissionAsync(tenant, entity, batchId, ct);
    public Task<OpeningStockBatchValidationView> ValidateOpeningBatchAsync(TenantId tenant, Guid actor, Guid entity,
        Guid batchId, Guid correlationId, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .ValidateAsync(tenant, actor, entity, batchId, correlationId, ct);
    public Task<OpeningStockBatchView> PostOpeningBatchAsync(TenantId tenant, Guid actor, Guid entity, Guid batchId,
        Guid correlationId, string? traceParent, CancellationToken ct) =>
        (openingBatches ?? throw new InventoryException("inventory.opening_batch_capability_required"))
            .PostAsync(tenant, actor, entity, batchId, correlationId, traceParent, ct);
    public Task<InventoryOperationResult> ChangeStockStatusAsync(TenantId tenant, Guid actor, Guid entity, ChangeStockStatusRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ChangeStockStatusAsync(tenant, actor, entity, request, correlationId, traceParent, ct);

    public async Task<Shared.Contracts.Quality.InventoryQualityStatusResult> ChangeQualityStatusAsync(Guid tenantId, Guid actorId,
        Shared.Contracts.Quality.InventoryQualityStatusRequest request, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<StockStatus>(request.FromStatus, true, out var fromStatus)
            || !Enum.TryParse<StockStatus>(request.ToStatus, true, out var toStatus))
            throw new InventoryException("inventory.status_change_request_invalid");
        var result = await repository.ChangeStockStatusAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
            new ChangeStockStatusRequest(request.ProductVariantId, request.WarehouseId, request.LocationId,
                request.UnitOfMeasureId, request.Quantity, fromStatus, toStatus, request.OperationalDate,
                request.PostingDate, request.IdempotencyKey, request.LotId, request.SerialId),
            Guid.CreateVersion7(), null, cancellationToken,
            allowExpiredLotQuarantine: fromStatus == StockStatus.Available && toStatus == StockStatus.QualityHold
                && request.LotId is not null && request.SerialId is null);
        return new Shared.Contracts.Quality.InventoryQualityStatusResult(result.OperationId, result.Status, result.IdempotentReplay);
    }

    public async Task<Shared.Contracts.Quality.QualityDispositionOwnerResult> ExecuteScrapAsync(Guid tenantId, Guid actorId,
        Shared.Contracts.Quality.QualityInventoryScrapRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (request.Quantity <= 0m || request.LotId is null)
                throw new InventoryException("inventory.scrap_disposition_request_invalid");
            var result = await repository.AdjustAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
                new AdjustStockRequest(request.ProductVariantId, request.WarehouseId, request.LocationId,
                    request.UnitOfMeasureId, request.Quantity, AdjustmentDirection.Decrease, AdjustmentReason.Scrap,
                    request.OperationalDate, request.PostingDate, request.IdempotencyKey, StockStatus.QualityHold,
                    request.LotId), Guid.CreateVersion7(), null, cancellationToken, allowExpiredLotDisposition: true);
            return new Shared.Contracts.Quality.QualityDispositionOwnerResult(result.OperationId, result.Status, result.IdempotentReplay);
        }
        catch (InventoryException exception)
        {
            throw new Shared.Contracts.Quality.QualityDispositionOwnerException(exception.Code, false, exception);
        }
    }
    public Task<InventoryOperationResult> AdjustAsync(TenantId tenant, Guid actor, Guid entity, AdjustStockRequest request, Guid correlationId, string? traceParent, CancellationToken ct, bool canOverrideNegativeStock = false) => repository.AdjustAsync(tenant, actor, entity, request, correlationId, traceParent, ct, canOverrideNegativeStock);
    public Task<InventoryOperationResult> ReverseOperationAsync(TenantId tenant, Guid actor, Guid entity, ReverseInventoryOperationRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ReverseOperationAsync(tenant, actor, entity, request, correlationId, traceParent, ct);
    public async Task<Guid> AdjustAsync(Guid tenantId, Guid actorId, InventoryAdjustmentRequest request, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<AdjustmentDirection>(request.Direction, true, out var direction)
            || !Enum.TryParse<AdjustmentReason>(request.Reason, true, out var reason)
            || !Enum.TryParse<StockStatus>(request.StockStatus, true, out var status))
            throw new InventoryException("inventory.adjustment_request_invalid");
        var result = await repository.AdjustAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
            new AdjustStockRequest(request.ProductVariantId, request.WarehouseId, request.LocationId, request.EnteredUomId,
                request.Quantity, direction, reason, request.OperationalDate, request.PostingDate, request.IdempotencyKey,
                status, request.LotId, UnitCost: request.UnitCost, CurrencyCode: request.CurrencyCode),
            Guid.CreateVersion7(), null, cancellationToken);
        return result.OperationId;
    }

    public async Task<Guid> ReceiveReturnAsync(Guid tenantId, Guid actorId, InventoryReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<StockStatus>(request.StockStatus, true, out var status))
            throw new InventoryException("inventory.return_stock_status_invalid");
        var result = await repository.ReturnAsync(new TenantId(tenantId), actorId, request.LegalEntityId,
            new ConfirmStockMovementRequest(request.ProductVariantId, request.WarehouseId, request.LocationId,
                request.EnteredUomId, request.Quantity, request.OperationalDate, request.PostingDate,
                request.IdempotencyKey, request.SourceModule, request.SourceDocumentId, status,
                request.LotId, request.SerialId, request.UnitCost, request.CurrencyCode,
                ExpectedConversionFactorSnapshot: request.ExpectedConversionFactorSnapshot),
            Guid.CreateVersion7(), null, cancellationToken, request.ExpectedConversionFactorSnapshot);
        return result.OperationId;
    }

    public Task<InventoryReturnValuation> ResolveSalesReturnValuationAsync(Guid tenantId, Guid legalEntityId,
        Guid sourceDocumentId, Guid sourceLineId, Guid productVariantId, Guid unitOfMeasureId,
        Guid? lotId, Guid? serialId, CancellationToken cancellationToken = default) =>
        repository.ResolveSalesReturnValuationAsync(new TenantId(tenantId), legalEntityId, sourceDocumentId,
            sourceLineId, productVariantId, unitOfMeasureId, lotId, serialId, cancellationToken);
    public async Task<Guid> ReverseOperationAsync(Guid tenantId, Guid actorId, Guid legalEntityId, Guid operationId,
        DateOnly operationalDate, DateOnly postingDate, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        var result = await repository.ReverseOperationAsync(new TenantId(tenantId), actorId, legalEntityId,
            new ReverseInventoryOperationRequest(operationId, operationalDate, postingDate, idempotencyKey),
            Guid.CreateVersion7(), null, cancellationToken);
        return result.OperationId;
    }

    public async Task<Shared.Contracts.Inventory.InventoryWarehouseScope?> GetWarehouseScopeAsync(Guid tenantId, Guid legalEntityId, Guid warehouseId, CancellationToken cancellationToken = default)
    {
        var tenant = new TenantId(tenantId);
        var branchId = await repository.GetWarehouseBranchAsync(tenant, legalEntityId, warehouseId, cancellationToken);
        return await repository.WarehouseExistsAsync(tenant, legalEntityId, warehouseId, cancellationToken)
            ? new Shared.Contracts.Inventory.InventoryWarehouseScope(warehouseId, legalEntityId, branchId)
            : null;
    }
    public async Task<IReadOnlyList<Shared.Contracts.Inventory.InventoryWarehouseOption>> ListWarehouseOptionsAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken = default) =>
        (await repository.ListWarehousesAsync(new TenantId(tenantId), legalEntityId, cancellationToken))
            .Select(warehouse => new Shared.Contracts.Inventory.InventoryWarehouseOption(warehouse.Id, warehouse.Code, warehouse.Name,
                warehouse.LocationMode.ToString(), warehouse.DefaultLocationId, warehouse.BranchId, warehouse.Status == WarehouseStatus.Active)).ToArray();

    public async Task<IReadOnlyList<Shared.Contracts.Inventory.InventoryReceivingLocationOption>> ListReceivingLocationOptionsAsync(Guid tenantId, Guid legalEntityId, Guid warehouseId, CancellationToken cancellationToken = default) =>
        (await repository.ListLocationsAsync(new TenantId(tenantId), legalEntityId, warehouseId, cancellationToken))
            .Select(location => new Shared.Contracts.Inventory.InventoryReceivingLocationOption(location.Id, location.WarehouseId,
                location.Code, location.Name, location.ParentLocationId, location.CanReceiveInto, location.Active, location.Hidden)).ToArray();
    public Task<TransferResult> CreateTransferAsync(TenantId tenant, Guid actor, Guid entity, CreateTransferRequest request, Guid correlationId, CancellationToken ct) => repository.CreateTransferAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<TransferResult> ShipTransferAsync(TenantId tenant, Guid actor, Guid entity, Guid transferId, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ShipTransferAsync(tenant, actor, entity, transferId, correlationId, traceParent, ct);
    public Task<TransferResult> ReceiveTransferAsync(TenantId tenant, Guid actor, Guid entity, Guid transferId, ReceiveTransferRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ReceiveTransferAsync(tenant, actor, entity, transferId, request, correlationId, traceParent, ct);
    public Task<TransferDocumentView> CreateTransferDocumentAsync(TenantId tenant, Guid actor, Guid entity, CreateTransferDocumentRequest request, Guid correlationId, CancellationToken ct) => repository.CreateTransferDocumentAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<TransferDocumentView> GetTransferDocumentAsync(TenantId tenant, Guid entity, Guid documentId, CancellationToken ct) => repository.GetTransferDocumentAsync(tenant, entity, documentId, ct);
    public Task<TransferDocumentView> ShipTransferDocumentAsync(TenantId tenant, Guid actor, Guid entity, Guid documentId, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ShipTransferDocumentAsync(tenant, actor, entity, documentId, correlationId, traceParent, ct);
    public Task<TransferDocumentView> ReceiveTransferDocumentLineAsync(TenantId tenant, Guid actor, Guid entity, Guid documentId, Guid lineId, ReceiveTransferRequest request, Guid correlationId, string? traceParent, CancellationToken ct) => repository.ReceiveTransferDocumentLineAsync(tenant, actor, entity, documentId, lineId, request, correlationId, traceParent, ct);
    public Task<ReservationResult> ReserveAsync(TenantId tenant, Guid actor, Guid entity, ReserveStockRequest request, Guid correlationId, CancellationToken ct) => repository.ReserveAsync(tenant, actor, entity, request, correlationId, ct);
    public Task ReleaseReservationAsync(TenantId tenant, Guid actor, Guid entity, Guid reservationId, Guid correlationId, CancellationToken ct) => repository.ReleaseReservationAsync(tenant, actor, entity, reservationId, correlationId, ct);
    public Task CancelReservationAsync(TenantId tenant, Guid actor, Guid entity, Guid reservationId, Guid correlationId, CancellationToken ct) => repository.CancelReservationAsync(tenant, actor, entity, reservationId, correlationId, ct);
    public Task<int> ExpireReservationsAsync(TenantId tenant, Guid entity, int limit, Guid correlationId, CancellationToken ct) => repository.ExpireReservationsAsync(tenant, entity, limit, correlationId, ct);
    public Task<PhysicalCountView> CreatePhysicalCountAsync(TenantId tenant, Guid actor, Guid entity, CreatePhysicalCountRequest request, Guid correlationId, CancellationToken ct) => repository.CreatePhysicalCountAsync(tenant, actor, entity, request, correlationId, ct);
    public Task<PhysicalCountsPage> GetPhysicalCountsAsync(TenantId tenant, Guid entity, Guid? warehouseId, string? status, int page, int pageSize, CancellationToken ct) => repository.GetPhysicalCountsAsync(tenant, entity, warehouseId, status, page, pageSize, ct);
    public Task<PhysicalCountLinesPage> GetPhysicalCountLinesAsync(TenantId tenant, Guid entity, Guid countId, string? search, int page, int pageSize, CancellationToken ct, bool revealBlindExpected = true, Guid? requestingActor = null) => repository.GetPhysicalCountLinesAsync(tenant, entity, countId, search, page, pageSize, ct, revealBlindExpected, requestingActor);
    public Task<PhysicalCountLineView> AddPhysicalCountLineAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, AddCountLineRequest request, Guid correlationId, CancellationToken ct) => repository.AddPhysicalCountLineAsync(tenant, actor, entity, countId, request, correlationId, ct);
    public Task<PhysicalCountView> EnterPhysicalCountLineAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, Guid lineId, EnterCountLineRequest request, Guid correlationId, CancellationToken ct) => repository.EnterPhysicalCountLineAsync(tenant, actor, entity, countId, lineId, request, correlationId, ct);
    public Task<PhysicalCountScanResult> EnterPhysicalCountScanAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, EnterPhysicalCountScanRequest request, Guid correlationId, CancellationToken ct) => ScanPhysicalCountAsync(tenant, actor, entity, countId, request, correlationId, ct);
    public Task<EnterCountLinesBatchResult> EnterPhysicalCountLinesBatchAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, EnterCountLinesBatchRequest request, Guid correlationId, CancellationToken ct) => repository.EnterPhysicalCountLinesBatchAsync(tenant, actor, entity, countId, request, correlationId, ct);
    public Task<PhysicalCountView> SubmitPhysicalCountAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, Guid correlationId, CancellationToken ct) => repository.SubmitPhysicalCountAsync(tenant, actor, entity, countId, correlationId, ct);
    public Task<PhysicalCountView> ApprovePhysicalCountAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, Guid correlationId, CancellationToken ct) => repository.ApprovePhysicalCountAsync(tenant, actor, entity, countId, correlationId, ct);
    public Task<PhysicalCountView> PostPhysicalCountAsync(TenantId tenant, Guid actor, Guid entity, Guid countId, string idempotencyKey, Guid correlationId, string? traceParent, CancellationToken ct) => repository.PostPhysicalCountAsync(tenant, actor, entity, countId, idempotencyKey, correlationId, traceParent, ct);

    private static HistoryCursor? ParseCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return null;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
            if (parts.Length != 3 || !DateTimeOffset.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var effectiveAt)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
                || !Guid.TryParse(parts[2], out var id)) throw new FormatException();
            return new HistoryCursor(effectiveAt, sequence, id);
        }
        catch (FormatException) { throw new InventoryException("inventory.cursor_invalid"); }
    }

    private sealed record HistoryCursor(DateTimeOffset EffectiveAt, long Sequence, Guid Id);
}
