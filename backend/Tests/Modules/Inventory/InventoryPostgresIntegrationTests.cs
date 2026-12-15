using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Globalization;
using Modules.Catalog.DTOs;
using Modules.Catalog.Entities;
using Modules.Catalog.Repositories;
using Modules.Catalog.Services;
using Modules.Ledger.Repositories;
using Modules.Ledger.Services;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Repositories;
using Modules.Inventory.Services;
using Core.Services;
using Todir.Inventory.Contracts;
using Core.Transactions;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Contracts.Ledger;
using Shared.Primitives.Identifiers;
using Todir.Sales.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace Inventory.Tests;

[Collection("inventory-postgres")]
public sealed class InventoryPostgresIntegrationTests
{
    private readonly ITestOutputHelper output;

    public InventoryPostgresIntegrationTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public async Task InventoryIntelligenceIncludesDepletedLotIssuesAlongsideRemainingLotBalance()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var master = new CatalogMasterDataService(new CatalogMasterDataRepository(coordinator, dataSource));
        var detail = new CatalogDetailService(new CatalogDetailRepository(coordinator, dataSource));
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var baseUomId = await FindBaseUomAsync(dataSource, tenantId, Stable($"{tenantId:D}:variant:0002:default"));
        var movementUom = await master.CreateUomAsync(tenant,
            new CreateUomRequest($"HA{suffix[..6]}", "وحدة حركة", "History unit", UomDimension.Count, false, 0), default);
        var productService = new ProductService(new ProductRepository(coordinator, dataSource));
        var product = await productService.CreateAsync(tenant, actorId, Guid.CreateVersion7(),
            new CreateProductRequest($"Historical activity {suffix[..8]}", ProductNature.Goods, $"HA-{suffix[..8]}",
                "صنف حركة تاريخية", "Historical activity item", null, null, baseUomId), Guid.CreateVersion7(), null, default);
        var variantId = product.DefaultVariantId;
        await detail.AddUomAsync(tenant, product.Id, variantId,
            new AddProductUomRequest(movementUom.Id, 1m, DateTimeOffset.UtcNow.AddDays(-1)), default);
        await inventory.SaveProfileAsync(tenant, actorId, entityId,
            new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Lot,
                ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled), Guid.CreateVersion7(), default);
        var warehouse = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"HIST-{suffix[..8]}", "Historical activity oracle", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = movementUom.Id;
        var lotA = await inventory.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"HIST-A-{suffix}", today.AddDays(-1), today.AddYears(1), "historical activity lot A"), Guid.CreateVersion7(), default);
        var lotB = await inventory.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"HIST-B-{suffix}", today.AddDays(-1), today.AddYears(1), "historical activity lot B"), Guid.CreateVersion7(), default);
        await inventory.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 100m, today, today,
                $"inventory-historical-receipt-a-{suffix}", "inventory", null, LotId: lotA.Id), Guid.CreateVersion7(), null, default);
        await inventory.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 50m, today, today,
                $"inventory-historical-receipt-b-{suffix}", "inventory", null, LotId: lotB.Id), Guid.CreateVersion7(), null, default);
        await inventory.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 100m, today, today,
                $"inventory-historical-issue-a-{suffix}", "inventory", null, LotId: lotA.Id), Guid.CreateVersion7(), null, default);

        var source = new InventoryIntelligenceOwnerSource(dataSource);
        var query = new InventoryIntelligenceQuery(entityId, null, warehouse.Id, today, today.AddDays(-30), today, 10, false);
        await using var session = await source.BeginReadSessionAsync(tenant, query);
        var positions = new List<InventoryIntelligencePositionFact>();
        string? balanceCursor = null;
        InventoryIntelligencePage balancePage;
        do
        {
            balancePage = await session.ReadPageAsync(balanceCursor);
            positions.AddRange(balancePage.Items);
            balanceCursor = balancePage.NextCursor;
        } while (!balancePage.Complete);

        string? activityCursor = null;
        InventoryIntelligenceActivityPage activityPage;
        var activityRows = new List<InventoryIntelligenceActivityFact>();
        do
        {
            activityPage = await session.ReadActivityPageAsync(activityCursor);
            activityRows.AddRange(activityPage.Items);
            activityCursor = activityPage.NextCursor;
        } while (!activityPage.Complete);

        var remainingPosition = Assert.Single(positions, position => position.LotId == lotB.Id);
        Assert.Equal(50m, remainingPosition.OnHandQuantity);
        Assert.DoesNotContain(positions, position => position.LotId == lotA.Id);
        var productActivity = Assert.Single(activityRows, activity => activity.ProductVariantId == variantId);
        Assert.Equal(100m, productActivity.GrossIssueQuantity);
        Assert.Equal(100m, productActivity.NetConsumptionQuantity);
        Assert.Equal(1, productActivity.IssueMovementCount);
    }

    [Fact]
    public async Task OpeningBatchResumesCommittedLinesWithoutDuplicateStockAndRejectsChangedIntent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var batches = new InventoryOpeningBatchRepository(dataSource, inventory);
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"OPEN-{suffix[..8]}", "T18 opening batch", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var request = new CreateOpeningStockBatchRequest($"inventory-t18-batch-{suffix}",
        [
            new("legacy-row-0001", new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 12m, today, today, "client-key-is-ignored", "inventory", null)),
            new("legacy-row-0002", new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 13m, today, today, "client-key-is-ignored", "inventory", null), "legacy source row 42")
        ]);
        var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var created = await batches.CreateAsync(tenant, actorId, entityId, request, default);
        Assert.Equal("Draft", created.Status);
        Assert.Equal(2, created.TotalLines);
        var recoveredByKey = await batches.GetByIdempotencyKeyAsync(tenant, entityId, request.IdempotencyKey, default);
        Assert.Equal(created.Id, recoveredByKey?.Id);
        Assert.Equal("legacy source row 42", Assert.Single(recoveredByKey!.Lines, line => line.ExternalLineIdentity == "legacy-row-0002").LegacyReference);
        Assert.Null(await batches.GetByIdempotencyKeyAsync(tenant, entityId, $"missing-{suffix}", default));
        var createReplay = await batches.CreateAsync(tenant, actorId, entityId, request, default);
        Assert.True(createReplay.IdempotentReplay);
        Assert.Equal(created.Id, createReplay.Id);
        var preflight = await batches.ValidateAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), default);
        Assert.True(preflight.ValidLines == 2, string.Join("; ", preflight.Lines.Where(line => !line.IsValid).Select(line => $"{line.ExternalLineIdentity}:{line.ErrorCode}")));
        Assert.Equal(0, preflight.InvalidLines);
        Assert.All(preflight.Lines, line => Assert.True(line.IsValid));
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var changedLegacyReference = request with
        {
            Lines = [request.Lines[0], request.Lines[1] with { LegacyReference = "different source row" }]
        };
        var referenceConflict = await Assert.ThrowsAsync<InventoryException>(() => batches.CreateAsync(tenant, actorId,
            entityId, changedLegacyReference, default));
        Assert.Equal("inventory.idempotency_conflict", referenceConflict.Code);
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var attributedLine = Assert.Single(created.Lines, line => line.ExternalLineIdentity == "legacy-row-0002");
        await using (var connection = await dataSource.OpenConnectionAsync())
        {
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
            {
                tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var tamperReference = new NpgsqlCommand("update business_inventory.opening_stock_batch_line set legacy_reference='forged legacy reference' where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 and id=$4", connection);
            tamperReference.Parameters.AddWithValue(tenantId);
            tamperReference.Parameters.AddWithValue(entityId);
            tamperReference.Parameters.AddWithValue(created.Id);
            tamperReference.Parameters.AddWithValue(attributedLine.Id);
            await Assert.ThrowsAsync<PostgresException>(async () => await tamperReference.ExecuteNonQueryAsync());
        }
        var attributedAfterTamper = await batches.GetAsync(tenant, entityId, created.Id, default);
        Assert.Equal("legacy source row 42", Assert.Single(attributedAfterTamper.Lines, line => line.ExternalLineIdentity == "legacy-row-0002").LegacyReference);

        var changed = request with { Lines = [request.Lines[0] with { Movement = request.Lines[0].Movement with { EnteredQuantity = 14m } }, request.Lines[1]] };
        var conflict = await Assert.ThrowsAsync<InventoryException>(() => batches.CreateAsync(tenant, actorId, entityId, changed, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var invalidRequest = new CreateOpeningStockBatchRequest($"inventory-t18-invalid-{suffix}",
        [new("unknown-location", request.Lines[0].Movement with { WarehouseId = Guid.CreateVersion7(), LocationId = null })]);
        var invalidBatch = await batches.CreateAsync(tenant, actorId, entityId, invalidRequest, default);
        var invalidPreflight = await batches.ValidateAsync(tenant, actorId, entityId, invalidBatch.Id, Guid.CreateVersion7(), default);
        Assert.Equal(0, invalidPreflight.ValidLines);
        Assert.Equal(1, invalidPreflight.InvalidLines);
        Assert.Equal("inventory.location_not_found", Assert.Single(invalidPreflight.Lines).ErrorCode);
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        // Simulate a committed stock operation followed by a lost response before the batch row is marked posted.
        var firstLine = Assert.Single(created.Lines, line => line.ExternalLineIdentity == "legacy-row-0001");
        var firstRequest = request.Lines[0].Movement with
        {
            SourceModule = "inventory",
            SourceDocumentId = created.Id,
            IdempotencyKey = OpeningLineIdentity(created.Id, "legacy-row-0001")
        };
        var precommitted = await inventory.OpenAsync(tenant, actorId, entityId, firstRequest, Guid.CreateVersion7(), null, default);
        Assert.False(precommitted.IdempotentReplay);
        var afterSimulatedLostResponse = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(before.Operations + 1, afterSimulatedLostResponse.Operations);
        Assert.Equal(before.Movements + 1, afterSimulatedLostResponse.Movements);
        var attemptedCorrectionAfterCommit = await Assert.ThrowsAsync<InventoryException>(() => batches.CorrectLineAsync(tenant,
            actorId, entityId, created.Id, firstLine.Id, new CorrectOpeningStockBatchLineRequest(firstLine.RequestHash,
                firstRequest with { EnteredQuantity = 14m }), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.opening_batch_line_already_applied", attemptedCorrectionAfterCommit.Code);
        Assert.Equal(afterSimulatedLostResponse, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var changedLineReplay = await Assert.ThrowsAsync<InventoryException>(() => inventory.OpenAsync(tenant, actorId, entityId,
            firstRequest with { EnteredQuantity = 999m }, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", changedLineReplay.Code);
        Assert.Equal(afterSimulatedLostResponse, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var posted = await batches.PostAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", posted.Status);
        Assert.Equal(2, posted.PostedLines);
        Assert.Equal(precommitted.OperationId, Assert.Single(posted.Lines, line => line.Id == firstLine.Id).OperationId);
        var balance = Assert.Single(await inventory.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 20, default));
        Assert.Equal(25m, balance.OnHandBaseQuantity);
        var openingHistory = await inventory.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
            null, null, null, created.Id, null, null, null, 20, default);
        Assert.Equal("legacy source row 42", Assert.Single(openingHistory.Items, item => item.SignedBaseQuantity == 13m).LegacyReference);
        var openingTypeHistory = await inventory.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
            null, null, null, null, null, null, null, 20, default, movementType: "Opening");
        Assert.Equal(2, openingTypeHistory.Items.Count);
        Assert.All(openingTypeHistory.Items, item => Assert.Equal("Opening", item.MovementType));
        var unmatchedMovementType = await inventory.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
            null, null, null, null, null, null, null, 20, default, movementType: "Issue");
        Assert.Empty(unmatchedMovementType.Items);
        var invalidMovementType = await Assert.ThrowsAsync<InventoryException>(() => inventory.GetMovementHistoryAsync(tenant,
            entityId, variantId, warehouse.Id, null, null, null, null, null, null, null, 20, default, movementType: "NotARealMovement"));
        Assert.Equal("inventory.page_request_invalid", invalidMovementType.Code);

        var afterPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(before.Operations + 2, afterPost.Operations);
        Assert.Equal(before.Movements + 2, afterPost.Movements);
        var replay = await batches.PostAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var invalidLine = Assert.Single(invalidBatch.Lines);
        var correctedBatch = await batches.CorrectLineAsync(tenant, actorId, entityId, invalidBatch.Id, invalidLine.Id,
            new CorrectOpeningStockBatchLineRequest(invalidLine.RequestHash,
                invalidRequest.Lines[0].Movement with { WarehouseId = warehouse.Id }), Guid.CreateVersion7(), default);
        Assert.Equal("Draft", correctedBatch.Status);
        var correctedLine = Assert.Single(correctedBatch.Lines);
        var staleCorrection = await Assert.ThrowsAsync<InventoryException>(() => batches.CorrectLineAsync(tenant, actorId, entityId,
            invalidBatch.Id, invalidLine.Id, new CorrectOpeningStockBatchLineRequest(invalidLine.RequestHash,
                invalidRequest.Lines[0].Movement with { EnteredQuantity = 500m, WarehouseId = warehouse.Id }), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.opening_batch_line_version_conflict", staleCorrection.Code);
        var correctedValidation = await batches.ValidateAsync(tenant, actorId, entityId, invalidBatch.Id, Guid.CreateVersion7(), default);
        Assert.Equal(1, correctedValidation.ValidLines);
        Assert.Equal(0, correctedValidation.InvalidLines);
        var correctedPost = await batches.PostAsync(tenant, actorId, entityId, invalidBatch.Id, Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", correctedPost.Status);
        Assert.Equal(1, correctedPost.PostedLines);
        var afterCorrectedPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(afterPost.Operations + 1, afterCorrectedPost.Operations);
        Assert.Equal(afterPost.Movements + 1, afterCorrectedPost.Movements);
        var postedCorrection = await Assert.ThrowsAsync<InventoryException>(() => batches.CorrectLineAsync(tenant, actorId, entityId,
            invalidBatch.Id, invalidLine.Id, new CorrectOpeningStockBatchLineRequest(correctedLine.RequestHash,
                invalidRequest.Lines[0].Movement with { EnteredQuantity = 500m, WarehouseId = warehouse.Id }), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.opening_batch_immutable", postedCorrection.Code);
        Assert.Equal(afterCorrectedPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        Assert.Equal(37m, Assert.Single(await inventory.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 20, default)).OnHandBaseQuantity);

        var tamperRequest = new CreateOpeningStockBatchRequest($"inventory-t18-tamper-{suffix}",
        [new("tampered-row", request.Lines[0].Movement with { EnteredQuantity = 1m })]);
        var tamperBatch = await batches.CreateAsync(tenant, actorId, entityId, tamperRequest, default);
        var tamperLine = Assert.Single(tamperBatch.Lines);
        await using (var connection = await dataSource.OpenConnectionAsync())
        {
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
            {
                tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var tamper = new NpgsqlCommand("update business_inventory.opening_stock_batch_line set request_payload=jsonb_set(request_payload,'{EnteredQuantity}','999'::jsonb) where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 and id=$4", connection);
            tamper.Parameters.AddWithValue(tenantId);
            tamper.Parameters.AddWithValue(entityId);
            tamper.Parameters.AddWithValue(tamperBatch.Id);
            tamper.Parameters.AddWithValue(tamperLine.Id);
            Assert.Equal(1, await tamper.ExecuteNonQueryAsync());
        }
        var beforeTamperPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var tamperRejected = await Assert.ThrowsAsync<InventoryException>(() => batches.PostAsync(tenant,
            actorId, entityId, tamperBatch.Id, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.opening_batch_line_integrity_failed", tamperRejected.Code);
        Assert.Equal(beforeTamperPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        await using (var connection = await dataSource.OpenConnectionAsync())
        {
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
            {
                tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using (var directPost = new NpgsqlCommand("update business_inventory.opening_stock_batch set status='Posted' where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection))
            {
                directPost.Parameters.AddWithValue(tenantId);
                directPost.Parameters.AddWithValue(entityId);
                directPost.Parameters.AddWithValue(tamperBatch.Id);
                await Assert.ThrowsAsync<PostgresException>(async () => await directPost.ExecuteNonQueryAsync());
            }
            await using (var insertPostedHeader = new NpgsqlCommand("insert into business_inventory.opening_stock_batch(tenant_id,legal_entity_id,id,idempotency_key,request_hash,status,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,'Posted',$6,$7,$7)", connection))
            {
                insertPostedHeader.Parameters.AddWithValue(tenantId);
                insertPostedHeader.Parameters.AddWithValue(entityId);
                insertPostedHeader.Parameters.AddWithValue(Guid.CreateVersion7());
                insertPostedHeader.Parameters.AddWithValue($"inventory-t18-posted-insert-{suffix}");
                insertPostedHeader.Parameters.AddWithValue(new string('a', 64));
                insertPostedHeader.Parameters.AddWithValue(actorId);
                insertPostedHeader.Parameters.AddWithValue(DateTimeOffset.UtcNow);
                await Assert.ThrowsAsync<PostgresException>(async () => await insertPostedHeader.ExecuteNonQueryAsync());
            }
            await using (var insertLineToPosted = new NpgsqlCommand("insert into business_inventory.opening_stock_batch_line(tenant_id,legal_entity_id,id,batch_id,line_number,external_line_identity,request_payload,request_hash,status,created_at,updated_at) values($1,$2,$3,$4,3,$5,'{}'::jsonb,$6,'Draft',$7,$7)", connection))
            {
                insertLineToPosted.Parameters.AddWithValue(tenantId);
                insertLineToPosted.Parameters.AddWithValue(entityId);
                insertLineToPosted.Parameters.AddWithValue(Guid.CreateVersion7());
                insertLineToPosted.Parameters.AddWithValue(created.Id);
                insertLineToPosted.Parameters.AddWithValue($"forbidden-row-{suffix}");
                insertLineToPosted.Parameters.AddWithValue(new string('a', 64));
                insertLineToPosted.Parameters.AddWithValue(DateTimeOffset.UtcNow);
                await Assert.ThrowsAsync<PostgresException>(async () => await insertLineToPosted.ExecuteNonQueryAsync());
            }
        }
        Assert.Equal(beforeTamperPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
    }

    [Fact]
    public async Task OpeningBatchImportsLotAndSerialTraceabilityExactlyOnceOnReplay()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var batches = new InventoryOpeningBatchRepository(dataSource, inventory);
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var lotVariantId = Stable($"{tenantId:D}:variant:0002:default");
        var serialVariantId = Stable($"{tenantId:D}:variant:0003:default");
        var warehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var lot = await inventory.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(lotVariantId, $"OPEN-LOT-{suffix}", today, today.AddYears(1), "opening-import"), Guid.CreateVersion7(), default);
        var serial = await inventory.CreateSerialAsync(tenant, actorId, entityId,
            new CreateSerialRequest(serialVariantId, $"OPEN-SERIAL-{suffix}"), Guid.CreateVersion7(), default);
        var lotUom = await FindBaseUomAsync(dataSource, tenantId, lotVariantId);
        var serialUom = await FindBaseUomAsync(dataSource, tenantId, serialVariantId);
        var request = new CreateOpeningStockBatchRequest($"inventory-opening-traceability-{suffix}",
        [
            new("lot-opening-row", new ConfirmStockMovementRequest(lotVariantId, warehouseId, null, lotUom, 2m,
                today, today, "ignored-client-key", "inventory", null, LotId: lot.Id)),
            new("serial-opening-row", new ConfirmStockMovementRequest(serialVariantId, warehouseId, null, serialUom, 1m,
                today, today, "ignored-client-key", "inventory", null, SerialId: serial.Id))
        ]);
        var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var created = await batches.CreateAsync(tenant, actorId, entityId, request, default);
        Assert.Equal("Draft", created.Status);
        Assert.Equal(2, created.TotalLines);
        Assert.Equal("lot-opening-row", Assert.Single(created.Lines, line => line.ExternalLineIdentity == "lot-opening-row").ExternalLineIdentity);
        Assert.Equal("serial-opening-row", Assert.Single(created.Lines, line => line.ExternalLineIdentity == "serial-opening-row").ExternalLineIdentity);
        var validation = await batches.ValidateAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), default);
        Assert.True(validation.ValidLines == 2, string.Join("; ", validation.Lines.Where(line => !line.IsValid).Select(line => $"{line.ExternalLineIdentity}:{line.ErrorCode}")));
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var changedTraceability = request with
        {
            Lines = [request.Lines[0], request.Lines[1] with { Movement = request.Lines[1].Movement with { SerialId = null } }]
        };
        var conflict = await Assert.ThrowsAsync<InventoryException>(() => batches.CreateAsync(tenant, actorId, entityId, changedTraceability, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        Assert.Equal(before, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var posted = await batches.PostAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", posted.Status);
        Assert.Equal(2, posted.PostedLines);
        var persistedMovements = (await inventory.GetMovementHistoryAsync(tenant, entityId, null, warehouseId,
            null, null, null, created.Id, null, null, null, 10, default)).Items;
        Assert.Equal(2, persistedMovements.Count);
        var persistedLot = Assert.Single(await inventory.ListLotsAsync(tenant, entityId, 500, default), item => item.Id == lot.Id);
        Assert.Equal(2m, persistedLot.Quantity);
        var persistedSerial = Assert.Single(await inventory.ListSerialsAsync(tenant, entityId, 500, default), item => item.Id == serial.Id);
        Assert.Equal("OnHand", persistedSerial.Status);
        Assert.Equal(warehouseId, persistedSerial.CurrentWarehouseId);
        var afterPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(before.Operations + 2, afterPost.Operations);
        Assert.Equal(before.Movements + 2, afterPost.Movements);

        await using (var immutableConnection = await dataSource.OpenConnectionAsync())
        {
            await using var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", immutableConnection);
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
            await using var updateMovement = new NpgsqlCommand("update business_inventory.stock_movement_entry set signed_base_quantity=0 where tenant_id=$1 and legal_entity_id=$2 and id=$3", immutableConnection);
            updateMovement.Parameters.AddWithValue(tenantId);
            updateMovement.Parameters.AddWithValue(entityId);
            updateMovement.Parameters.AddWithValue(persistedMovements[0].Id);
            var updateRejected = await Assert.ThrowsAsync<PostgresException>(() => updateMovement.ExecuteNonQueryAsync());
            Assert.Equal("P0001", updateRejected.SqlState);
            Assert.Equal("inventory.immutable_history", updateRejected.MessageText);
            await using var deleteMovement = new NpgsqlCommand("delete from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and id=$3", immutableConnection);
            deleteMovement.Parameters.AddWithValue(tenantId);
            deleteMovement.Parameters.AddWithValue(entityId);
            deleteMovement.Parameters.AddWithValue(persistedMovements[0].Id);
            var deleteRejected = await Assert.ThrowsAsync<PostgresException>(() => deleteMovement.ExecuteNonQueryAsync());
            Assert.Equal("P0001", deleteRejected.SqlState);
            Assert.Equal("inventory.immutable_history", deleteRejected.MessageText);
        }
        Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var replay = await batches.CreateAsync(tenant, actorId, entityId, request, default);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(created.Id, replay.Id);
        Assert.Equal("Posted", replay.Status);
        Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var postReplay = await batches.PostAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.True(postReplay.IdempotentReplay);
        Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
    }

    [Fact]
    public async Task ValuedOpeningBatchReconcilesIndependentCostToInventoryAndLedger()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0004:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var service = new InventoryService(inventory, ledger, ledger, catalog, TimeProvider.System);
        var batches = new InventoryOpeningBatchRepository(dataSource, inventory);
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"OPENV-{suffix[..8]}", "Valued opening acceptance", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var valuationBefore = await inventory.GetValuationAsync(tenant, new InventoryValuationQuery(entityId, variantId, today), default);
        var reconciliationBefore = await service.ReconcileAsync(tenantId, entityId, today, default);
        const decimal expectedQuantity = 4m;
        const decimal independentlyCalculatedUnitCost = 7.25m;
        const decimal expectedOpeningValue = expectedQuantity * independentlyCalculatedUnitCost;
        var request = new CreateOpeningStockBatchRequest($"valued-opening-{suffix}",
        [
            new("opening-line-0001", new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId,
                expectedQuantity, today, today, "ignored-client-key", "inventory", null,
                UnitCost: independentlyCalculatedUnitCost, CurrencyCode: "EGP"), "opening ledger fixture")
        ]);

        var created = await batches.CreateAsync(tenant, actorId, entityId, request, default);
        var validation = await batches.ValidateAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), default);
        Assert.True(validation.ValidLines == 1,
            string.Join("; ", validation.Lines.Where(line => !line.IsValid).Select(line => $"{line.ExternalLineIdentity}:{line.ErrorCode}")));
        Assert.Equal(0, validation.InvalidLines);
        var posted = await batches.PostAsync(tenant, actorId, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", posted.Status);
        var line = Assert.Single(posted.Lines);
        Assert.Equal("Posted", line.Status);
        Assert.NotNull(line.OperationId);

        var financial = await ReadOperationFinancialEffectsAsync(dataSource, tenantId, line.OperationId!.Value);
        Assert.Equal(1L, financial.Valuations);
        Assert.Equal(1L, financial.Facts);
        Assert.Equal(1L, financial.Journals);
        Assert.Equal(2L, financial.Lines);
        Assert.Equal(expectedOpeningValue, financial.Value);
        Assert.Equal(expectedOpeningValue, financial.Debits);
        Assert.Equal(expectedOpeningValue, financial.Credits);
        var movementPage = await inventory.GetMovementHistoryAsync(tenant, entityId, variantId,
            warehouse.Id, null, null, null, null, null, null, null, 25, default);
        var movement = Assert.Single(movementPage.Items);
        Assert.Equal(expectedQuantity, movement.SignedBaseQuantity);
        Assert.Equal("inventory", movement.SourceModule);
        Assert.Equal(created.Id, movement.SourceDocumentId);

        var valuationAfter = await inventory.GetValuationAsync(tenant, new InventoryValuationQuery(entityId, variantId, today), default);
        Assert.NotNull(valuationAfter);
        Assert.Equal((valuationBefore?.Quantity ?? 0m) + expectedQuantity, valuationAfter.Quantity);
        Assert.Equal((valuationBefore?.CarryingValue ?? 0m) + expectedOpeningValue, valuationAfter.CarryingValue);
        Assert.Equal("EGP", valuationAfter.CurrencyCode);
        var reconciliationAfter = await service.ReconcileAsync(tenantId, entityId, today, default);
        Assert.Equal(reconciliationBefore.InventoryValue + expectedOpeningValue, reconciliationAfter.InventoryValue);
        Assert.Equal(reconciliationBefore.LedgerValue + expectedOpeningValue, reconciliationAfter.LedgerValue);
        Assert.Equal(reconciliationBefore.Difference, reconciliationAfter.Difference);
        Assert.Equal("EGP", reconciliationAfter.CurrencyCode);
    }

    [Fact]
    public async Task ReceiptIssueReserveAndReleaseMatchExactAvailabilityOracle()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"T01-{suffix[..8]}", "T01 reservation oracle", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"T01-{suffix[..8]}", today.AddDays(-1), today.AddDays(365), "T01"), Guid.CreateVersion7(), default);
        Assert.Equal("Active", lot.Status);
        var persistedUnreceivedLot = Assert.Single(await repository.ListLotsAsync(tenant, entityId, 200, default), item => item.Id == lot.Id);
        Assert.Equal(0m, persistedUnreceivedLot.Quantity);
        Assert.Equal(today.AddDays(-1), persistedUnreceivedLot.ManufacturedOn);
        Assert.Equal(today.AddDays(365), persistedUnreceivedLot.ExpiresOn);

        var receiptRequest = new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 100m, today, today,
            $"inventory-t01-receipt-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP");
        var receipt = await repository.ReceiveAsync(tenant, actorId, entityId, receiptRequest, Guid.CreateVersion7(), null, default);
        var afterReceipt = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var receiptReplay = await repository.ReceiveAsync(tenant, actorId, entityId, receiptRequest, Guid.CreateVersion7(), null, default);
        Assert.True(receiptReplay.IdempotentReplay);
        Assert.Equal(receipt.OperationId, receiptReplay.OperationId);
        var changedReceipt = await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveAsync(tenant, actorId, entityId,
            receiptRequest with { EnteredQuantity = 101m }, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", changedReceipt.Code);
        Assert.Equal(afterReceipt, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var issueRequest = receiptRequest with { EnteredQuantity = 30m, IdempotencyKey = $"inventory-t01-issue-{suffix}", UnitCost = null, CurrencyCode = null };
        var issue = await repository.IssueAsync(tenant, actorId, entityId, issueRequest, Guid.CreateVersion7(), null, default);
        var afterIssue = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var issueReplay = await repository.IssueAsync(tenant, actorId, entityId, issueRequest, Guid.CreateVersion7(), null, default);
        Assert.True(issueReplay.IdempotentReplay);
        Assert.Equal(issue.OperationId, issueReplay.OperationId);
        var changedIssue = await Assert.ThrowsAsync<InventoryException>(() => repository.IssueAsync(tenant, actorId, entityId,
            issueRequest with { EnteredQuantity = 31m }, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", changedIssue.Code);
        Assert.Equal(afterIssue, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var reservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(variantId, warehouse.Id, null, 20m, "inventory", Guid.CreateVersion7(), Guid.CreateVersion7(),
                $"inventory-t01-reserve-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default);

        var reserved = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default));
        Assert.Equal(70m, reserved.OnHandBaseQuantity);
        Assert.Equal(20m, reserved.ReservedBaseQuantity);
        Assert.Equal(50m, reserved.AvailableBaseQuantity);

        await repository.ReleaseReservationAsync(tenant, actorId, entityId, reservation.ReservationId, Guid.CreateVersion7(), default);
        var released = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default));
        Assert.Equal(70m, released.OnHandBaseQuantity);
        Assert.Equal(0m, released.ReservedBaseQuantity);
        Assert.Equal(70m, released.AvailableBaseQuantity);

        warehouse = await repository.ConfigureWarehousePickingAsync(tenant, actorId, entityId, warehouse.Id,
            new ConfigureWarehousePickingRequest(true, warehouse.Version), Guid.CreateVersion7(), default);
        var expiredLot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"T01-EXPIRED-{suffix[..8]}", today.AddDays(-5), today.AddDays(1), "T13"),
            Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 4m, today, today,
                $"inventory-t13-expired-receipt-{suffix}", "inventory", null, LotId: expiredLot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);
        var beforeExpiredIssue = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var expiredIssue = await Assert.ThrowsAsync<InventoryException>(() => repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 1m, today.AddDays(2), today.AddDays(2),
                $"inventory-t13-expired-issue-{suffix}", "inventory", null, LotId: expiredLot.Id), Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.lot_unavailable_or_expired", expiredIssue.Code);
        Assert.Equal(beforeExpiredIssue, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var pickableLots = await repository.SuggestPickingAsync(tenant, entityId, variantId, warehouse.Id, 20, default);
        Assert.Contains(pickableLots, item => item.LotId == lot.Id);
        Assert.Contains(pickableLots, item => item.LotId == expiredLot.Id);
    }

    [Fact]
    public async Task IssueBatchCommitsAtomicallyAndRejectsChangedDocumentReplay()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"ISS-{suffix[..8]}", "T01 issue batch", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"ISS-LOT-{suffix[..8]}", null, today.AddDays(30), "Issue batch acceptance"),
            Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 30m, today, today,
                $"inventory-issue-batch-receipt-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);
        var documentId = Guid.CreateVersion7();
        IssueStockBatchLineRequest Line(decimal quantity) => new(Guid.CreateVersion7(),
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, quantity, today, today,
                "caller-key-is-normalized", "inventory", null, LotId: lot.Id));
        var request = new IssueStockBatchRequest(documentId, Enumerable.Range(0, 20).Select(_ => Line(1m)).ToArray(), "InternalConsumption");
        var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var posted = await repository.IssueBatchAsync(tenant, actorId, entityId, request, Guid.CreateVersion7(), null, default);
        Assert.False(posted.IdempotentReplay);
        Assert.Equal(20, posted.Operations.Count);
        await using (var purposeConnection = await dataSource.OpenConnectionAsync())
        {
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", purposeConnection))
            {
                tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var purposeCommand = new NpgsqlCommand("select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and id=any($3) and reason_code=$4", purposeConnection);
            purposeCommand.Parameters.AddWithValue(tenantId);
            purposeCommand.Parameters.AddWithValue(entityId);
            purposeCommand.Parameters.AddWithValue(posted.Operations.Select(operation => operation.OperationId).ToArray());
            purposeCommand.Parameters.AddWithValue("InternalConsumption");
            Assert.Equal(20L, Convert.ToInt64(await purposeCommand.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }
        var afterPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(before.Operations + 20, afterPost.Operations);
        Assert.Equal(before.Movements + 20, afterPost.Movements);
        Assert.Equal(before.Audit + 20, afterPost.Audit);
        foreach (var operation in posted.Operations)
            Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, operation.OperationId, "StockIssuedV1"));
        Assert.Equal(10m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);

        var afterCommit = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var replay = await repository.IssueBatchAsync(tenant, actorId, entityId, request, Guid.CreateVersion7(), null, default);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(posted.Operations.Select(item => item.OperationId), replay.Operations.Select(item => item.OperationId));
        Assert.Equal(afterCommit, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var changed = request with { Lines = [request.Lines[0], request.Lines[1] with { Movement = request.Lines[1].Movement with { EnteredQuantity = 2m } }, .. request.Lines.Skip(2)] };
        var conflict = await Assert.ThrowsAsync<InventoryException>(() => repository.IssueBatchAsync(tenant, actorId,
            entityId, changed, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        conflict = await Assert.ThrowsAsync<InventoryException>(() => repository.IssueBatchAsync(tenant, actorId,
            entityId, request with { PurposeCode = "DepartmentUse" }, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        var addedLine = request with { Lines = [.. request.Lines, Line(1m)] };
        conflict = await Assert.ThrowsAsync<InventoryException>(() => repository.IssueBatchAsync(tenant, actorId,
            entityId, addedLine, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        Assert.Equal(afterCommit, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var invalidDocument = Guid.CreateVersion7();
        var invalid = new IssueStockBatchRequest(invalidDocument, [Line(2m), Line(100m)]);
        var beforeInvalid = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InventoryException>(() => repository.IssueBatchAsync(tenant, actorId, entityId,
            invalid, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeInvalid, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        Assert.Equal(10m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);
    }

    [Fact]
    public async Task ReceiptDocumentBatchCommitsAtomicallyAndRejectsChangedReplay()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"REC-{suffix[..8]}", "T01 receipt batch", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"REC-LOT-{suffix[..8]}", null, today.AddDays(30), "Receipt batch acceptance"),
            Guid.CreateVersion7(), default);
        var documentId = Guid.CreateVersion7();
        ReceiveStockBatchLineRequest Line(decimal quantity) => new(Guid.CreateVersion7(),
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, quantity, today, today,
                "caller-key-is-normalized", "inventory", null, LotId: lot.Id, UnitCost: 3m, CurrencyCode: "EGP"));
        var request = new ReceiveStockBatchRequest(documentId, Enumerable.Range(0, 20).Select(_ => Line(1m)).ToArray());
        var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var posted = await repository.ReceiveStockDocumentBatchAsync(tenant, actorId, entityId, request,
            Guid.CreateVersion7(), null, default);
        Assert.False(posted.IdempotentReplay);
        Assert.Equal(20, posted.Operations.Count);
        var afterCommit = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(before.Operations + 20, afterCommit.Operations);
        Assert.Equal(before.Movements + 20, afterCommit.Movements);
        Assert.Equal(before.Audit + 20, afterCommit.Audit);
        foreach (var operation in posted.Operations)
            Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, operation.OperationId, "StockReceivedV1"));
        Assert.Equal(20m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);
        var replay = await repository.ReceiveStockDocumentBatchAsync(tenant, actorId, entityId, request,
            Guid.CreateVersion7(), null, default);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(posted.Operations.Select(item => item.OperationId), replay.Operations.Select(item => item.OperationId));
        Assert.Equal(afterCommit, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var changed = request with { Lines = [request.Lines[0], request.Lines[1] with { Movement = request.Lines[1].Movement with { EnteredQuantity = 2m } }, .. request.Lines.Skip(2)] };
        var conflict = await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveStockDocumentBatchAsync(tenant,
            actorId, entityId, changed, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        var addedLine = request with { Lines = [.. request.Lines, Line(1m)] };
        conflict = await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveStockDocumentBatchAsync(tenant,
            actorId, entityId, addedLine, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.idempotency_conflict", conflict.Code);
        Assert.Equal(afterCommit, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

        var invalidDocument = Guid.CreateVersion7();
        var invalid = new ReceiveStockBatchRequest(invalidDocument,
            [Line(2m), Line(0m)]);
        var beforeInvalid = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveStockDocumentBatchAsync(tenant, actorId,
            entityId, invalid, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeInvalid, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        Assert.Equal(20m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);
    }

    [Fact]
    public async Task ConcurrentIssuesOfEightFromFreeTenCommitExactlyOnce()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"T04-{suffix[..8]}", "T04 issue race", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"T04-{suffix[..8]}", today.AddDays(-1), today.AddDays(365), "T04"), Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 10m, today, today,
                $"inventory-t04-receipt-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(async index =>
        {
            try
            {
                await repository.IssueAsync(tenant, actorId, entityId,
                    new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 8m, today, today,
                        $"inventory-t04-issue-{index}-{suffix}", "inventory", null, LotId: lot.Id), Guid.CreateVersion7(), null, default);
                return true;
            }
            catch (InventoryException)
            {
                return false;
            }
        }));

        Assert.Single(results, succeeded => succeeded);
        Assert.Single(results, succeeded => !succeeded);
        var balance = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default));
        Assert.Equal(2m, balance.OnHandBaseQuantity);
        Assert.Equal(2m, balance.AvailableBaseQuantity);
    }

    [Fact]
    public async Task QualityHoldAndReleasePreserveTotalAndAdjustFreeQuantity()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"T12-{suffix[..8]}", "T12 quality hold", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"T12-{suffix[..8]}", today.AddDays(-1), today.AddDays(365), "T12"), Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 100m, today, today,
                $"inventory-t12-receipt-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);

        await repository.ChangeStockStatusAsync(tenant, actorId, entityId,
            new ChangeStockStatusRequest(variantId, warehouse.Id, null, unitId, 15m, StockStatus.Available,
                StockStatus.QualityHold, today, today, $"inventory-t12-hold-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), null, default);
        var held = await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default);
        Assert.Equal(100m, held.Sum(row => row.OnHandBaseQuantity));
        Assert.Equal(85m, Assert.Single(held, row => row.StockStatus == "Available").OnHandBaseQuantity);
        Assert.Equal(15m, Assert.Single(held, row => row.StockStatus == "QualityHold").OnHandBaseQuantity);

        await repository.ChangeStockStatusAsync(tenant, actorId, entityId,
            new ChangeStockStatusRequest(variantId, warehouse.Id, null, unitId, 5m, StockStatus.QualityHold,
                StockStatus.Available, today, today, $"inventory-t12-release-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), null, default);
        var released = await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default);
        Assert.Equal(100m, released.Sum(row => row.OnHandBaseQuantity));
        Assert.Equal(90m, Assert.Single(released, row => row.StockStatus == "Available").OnHandBaseQuantity);
        Assert.Equal(10m, Assert.Single(released, row => row.StockStatus == "QualityHold").OnHandBaseQuantity);
    }

    [Fact]
    public async Task AvailabilityExcludesHeldAndDamagedStockWhilePreservingPhysicalQuantities()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"AVL-{suffix[..8]}", "T01 availability", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(variantId, $"AVL-{suffix[..8]}", today.AddDays(-1), today.AddDays(365), "T01"), Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 100m, today, today,
                $"inventory-availability-receipt-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);
        await repository.ChangeStockStatusAsync(tenant, actorId, entityId,
            new ChangeStockStatusRequest(variantId, warehouse.Id, null, unitId, 15m, StockStatus.Available,
                StockStatus.QualityHold, today, today, $"inventory-availability-hold-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), null, default);
        await repository.ChangeStockStatusAsync(tenant, actorId, entityId,
            new ChangeStockStatusRequest(variantId, warehouse.Id, null, unitId, 5m, StockStatus.Available,
                StockStatus.Damaged, today, today, $"inventory-availability-damaged-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), null, default);
        var reservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(variantId, warehouse.Id, null, 20m, "inventory", Guid.CreateVersion7(),
                Guid.CreateVersion7(), $"inventory-availability-reservation-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default);

        var balances = await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default);
        Assert.Equal(100m, balances.Sum(row => row.OnHandBaseQuantity));
        Assert.Equal(20m, balances.Sum(row => row.ReservedBaseQuantity));
        Assert.Equal(60m, balances.Sum(row => row.AvailableBaseQuantity));
        Assert.Equal(0m, Assert.Single(balances, row => row.StockStatus == "QualityHold").AvailableBaseQuantity);
        Assert.Equal(0m, Assert.Single(balances, row => row.StockStatus == "Damaged").AvailableBaseQuantity);
        var page = await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouse.Id, null, 100, default);
        Assert.Equal(60m, page.Items.Sum(row => row.AvailableBaseQuantity));
        var availability = Assert.Single(await repository.GetBatchAvailabilityAsync(tenant,
            new InventoryAvailabilityRequest(variantId, entityId, WarehouseIds: [warehouse.Id]), default));
        Assert.Equal(80m, availability.OnHand);
        Assert.Equal(20m, availability.Reserved);
        Assert.Equal(60m, availability.Available);
        await repository.ReleaseReservationAsync(tenant, actorId, entityId, reservation.ReservationId, Guid.CreateVersion7(), default);
    }

    [Fact]
    public async Task PhysicalCountReconcilesPostSnapshotMovementAndZeroVarianceWithoutExtraMovement()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0007:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"T17-{suffix[..8]}", "T17 count reconciliation", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 20m, today, today,
                $"inventory-t17-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var count = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
        var line = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, 100, default));
        Assert.Equal(20m, line.Expected);
        await repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 3m, today, today,
                $"inventory-t17-issue-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var entered = await repository.EnterPhysicalCountLineAsync(tenant, actorId, entityId, count.Id, line.Id,
            new EnterCountLineRequest(16m), Guid.CreateVersion7(), default);
        Assert.Equal(-1m, entered.VarianceQuantity);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 2m, today, today,
                $"inventory-t17-receipt-after-observation-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var posted = await repository.PostPhysicalCountAsync(tenant, actorId, entityId, count.Id,
            $"inventory-t17-post-{suffix}", Guid.CreateVersion7(), null, default);
        Assert.Equal(-1m, posted.VarianceQuantity);
        Assert.Equal(18m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);

        var zeroCount = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
        var zeroLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, zeroCount.Id, 100, default));
        Assert.Equal(18m, zeroLine.Expected);
        await repository.EnterPhysicalCountLineAsync(tenant, actorId, entityId, zeroCount.Id, zeroLine.Id,
            new EnterCountLineRequest(18m), Guid.CreateVersion7(), default);
        var beforeZeroHistory = await repository.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
            null, null, null, null, null, null, null, 100, default);
        var zeroPosted = await repository.PostPhysicalCountAsync(tenant, actorId, entityId, zeroCount.Id,
            $"inventory-t20-post-{suffix}", Guid.CreateVersion7(), null, default);
        var afterZeroHistory = await repository.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
            null, null, null, null, null, null, null, 100, default);
        Assert.Equal(0m, zeroPosted.VarianceQuantity);
        Assert.Equal(beforeZeroHistory.Items.Count, afterZeroHistory.Items.Count);
        Assert.Equal(18m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 100, default)).OnHandBaseQuantity);
    }

    [Fact]
    public async Task ProductUomFactorTwelveIsFrozenAcrossCartonReceiptIssueAndReturn()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var master = new CatalogMasterDataService(new CatalogMasterDataRepository(coordinator, dataSource));
        var productService = new ProductService(new ProductRepository(coordinator, dataSource));
        var detail = new CatalogDetailService(new CatalogDetailRepository(coordinator, dataSource));
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var baseUomId = await FindBaseUomAsync(dataSource, tenantId, Stable($"{tenantId:D}:variant:0002:default"));
        var cartonUom = await master.CreateUomAsync(tenant, new CreateUomRequest($"CT{Guid.NewGuid().ToString("N")[..6]}", "كرتونة", "Carton", UomDimension.Count, false, 0), default);
        var product = await productService.CreateAsync(tenant, actorId, Guid.CreateVersion7(),
            new CreateProductRequest($"T02 carton {suffix[..8]}", ProductNature.Goods, $"T02-{suffix[..8]}", "اختبار كرتون", "Carton test", null, null, baseUomId),
            Guid.CreateVersion7(), null, default);
        var productUom = await detail.AddUomAsync(tenant, product.Id, product.DefaultVariantId,
            new AddProductUomRequest(cartonUom.Id, 12m, DateTimeOffset.UtcNow.AddDays(-1)), default);
        Assert.Equal(12m, productUom.FactorToBase);
        await repository.SaveProfileAsync(tenant, actorId, entityId,
            new CreateInventoryProfileRequest(product.DefaultVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Enforced), Guid.CreateVersion7(), default);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"T02-{suffix[..8]}", "T02 carton warehouse", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);

        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(product.DefaultVariantId, warehouse.Id, null, cartonUom.Id, 1m, today, today,
                $"inventory-t02-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var afterReceipt = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, product.DefaultVariantId, warehouse.Id, 100, default));
        Assert.Equal(12m, afterReceipt.OnHandBaseQuantity);
        var reservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(product.DefaultVariantId, warehouse.Id, null, 12m, "inventory", Guid.CreateVersion7(),
                Guid.CreateVersion7(), $"inventory-t02-reserve-{suffix}"), Guid.CreateVersion7(), default);
        var reserved = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, product.DefaultVariantId, warehouse.Id, 100, default));
        Assert.Equal(12m, reserved.ReservedBaseQuantity);
        var issue = await repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(product.DefaultVariantId, warehouse.Id, null, cartonUom.Id, 1m, today, today,
                $"inventory-t02-issue-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default, reservationId: reservation.ReservationId);
        Assert.Single(issue.MovementIds);
        var returned = await repository.ReturnAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(product.DefaultVariantId, warehouse.Id, null, cartonUom.Id, 1m, today, today,
                $"inventory-t02-return-{suffix}", "inventory", Guid.CreateVersion7()), Guid.CreateVersion7(), null, default);
        Assert.Single(returned.MovementIds);
        var afterReturn = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, product.DefaultVariantId, warehouse.Id, 100, default));
        Assert.Equal(12m, afterReturn.OnHandBaseQuantity);
        var history = await repository.GetMovementHistoryAsync(tenant, entityId, product.DefaultVariantId, warehouse.Id,
            warehouse.DefaultLocationId, null, null, null, null, null, null, 100, default);
        Assert.Equal(3, history.Items.Count);
        Assert.All(history.Items, movement =>
        {
            Assert.Equal(12m, movement.BaseQuantity);
            Assert.Equal(12m, movement.ConversionFactorSnapshot);
        });
    }

    [Fact]
    public async Task TransferKeepsCatalogConversionSnapshotAfterLaterCatalogChange()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var seededVariantId = Stable($"{tenantId:D}:variant:0002:default");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var master = new CatalogMasterDataService(new CatalogMasterDataRepository(coordinator, dataSource));
        var productService = new ProductService(new ProductRepository(coordinator, dataSource));
        var detail = new CatalogDetailService(new CatalogDetailRepository(coordinator, dataSource));
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.CreateVersion7().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime).AddDays(1);
        var seedBaseUomId = await FindBaseUomAsync(dataSource, tenantId, seededVariantId);
        var carton = await master.CreateUomAsync(tenant,
            new CreateUomRequest($"CT{suffix[..6]}", "كرتونة", "Carton", UomDimension.Count, false, 0), default);
        var product = await productService.CreateAsync(tenant, actorId, Guid.CreateVersion7(),
            new CreateProductRequest($"Transfer conversion {suffix[..8]}", ProductNature.Goods, $"TC-{suffix[..8]}",
                "اختبار تحويل", "Conversion test", null, null, seedBaseUomId), Guid.CreateVersion7(), null, default);
        var variantId = product.DefaultVariantId;
        var baseUomId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var effectiveBoundary = now.AddDays(2);
        await detail.AddUomAsync(tenant, product.Id, variantId,
            new AddProductUomRequest(carton.Id, 12m, now.AddDays(-1), effectiveBoundary), default);
        await inventory.SaveProfileAsync(tenant, actorId, entityId,
            new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled), Guid.CreateVersion7(), default);
        var source = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"TC-S-{suffix[..8]}", "Conversion source", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var destination = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"TC-D-{suffix[..8]}", "Conversion destination", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        await inventory.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, source.Id, source.DefaultLocationId, baseUomId, 24m, today, today,
                $"transfer-conversion-stock-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);

        var transfer = await inventory.CreateTransferAsync(tenant, actorId, entityId,
            new CreateTransferRequest(variantId, source.Id, source.DefaultLocationId, destination.Id, destination.DefaultLocationId,
                carton.Id, 1m, TransferMode.InTransit.ToString(), $"transfer-conversion-{suffix}", today, today),
            Guid.CreateVersion7(), default);
        Assert.Equal(12m, transfer.RequestedQuantity);
        var snapshot = await ReadTransferConversionSnapshotAsync(dataSource, tenantId, entityId, transfer.TransferId);
        Assert.Equal((1m, 12m, 12m), snapshot);

        await detail.AddUomAsync(tenant, product.Id, variantId,
            new AddProductUomRequest(carton.Id, 24m, effectiveBoundary), default);
        var futureDate = DateOnly.FromDateTime(effectiveBoundary.UtcDateTime).AddDays(1);
        Assert.Equal(24m, (await catalog.ConvertAsync(tenant, variantId, carton.Id, 1m,
            effectiveBoundary.AddHours(1), entityId, default))!.BaseQuantity);
        Assert.Equal("Shipped", (await inventory.ShipTransferAsync(tenant, actorId, entityId,
            transfer.TransferId, Guid.CreateVersion7(), null, default)).Status);
        var received = await inventory.ReceiveTransferAsync(tenant, actorId, entityId, transfer.TransferId,
            new ReceiveTransferRequest(12m, $"transfer-conversion-receive-{suffix}", futureDate, futureDate),
            Guid.CreateVersion7(), null, default);
        Assert.Equal("Received", received.Status);
        var destinationBalance = Assert.Single(await inventory.GetBalancesAsync(tenant, entityId, variantId, destination.Id, 20, default));
        Assert.Equal(12m, destinationBalance.OnHandBaseQuantity);
        Assert.Equal(12m, destinationBalance.AvailableBaseQuantity);
    }

    [Fact]
    public async Task AdjustmentApprovalAndOperationalCutoffDoNotMutateStockBeforePosting()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var productVariantId = Stable($"{tenantId:D}:variant:0002:default");
        var warehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var binId = Stable($"{tenantId:D}:inventory:location-bin-a-01");
        var creatorId = Stable($"{tenantId:D}:identity:admin");
        var approverId = Stable($"{tenantId:D}:identity:inventory-approver");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledgerRepository = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledgerRepository));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        try
        {
            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.ApprovalRequired, true, today), Guid.CreateVersion7(), default);
            var unitId = await FindBaseUomAsync(dataSource, tenantId, productVariantId);
            var lot = await repository.CreateLotAsync(tenant, creatorId, entityId,
                new CreateLotRequest(productVariantId, $"APP-{suffix}", today.AddDays(-1), today.AddDays(365), "approval-test"), Guid.CreateVersion7(), default);
            var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var request = await repository.CreateAdjustmentRequestAsync(tenant, creatorId, entityId,
                new CreateAdjustmentRequest(productVariantId, warehouseId, binId, unitId, 1m, AdjustmentDirection.Increase,
                    AdjustmentReason.FoundStock, today.AddDays(-1), today, $"inventory-approval-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default);
            Assert.Equal(AdjustmentRequestStatus.PendingApproval, request.Status);
            Assert.Equal(1L, await CountInventoryAuditAsync(dataSource, tenantId, request.Id,
                entityId, "adjustment.requested", creatorId));
            Assert.Contains(await repository.ListAdjustmentRequestsAsync(tenant, entityId, 500, default), row => row.Id == request.Id && row.Status == AdjustmentRequestStatus.PendingApproval);
            var replayedRequest = await repository.CreateAdjustmentRequestAsync(tenant, creatorId, entityId,
                new CreateAdjustmentRequest(productVariantId, warehouseId, binId, unitId, 1m, AdjustmentDirection.Increase,
                    AdjustmentReason.FoundStock, today.AddDays(-1), today, $"inventory-approval-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default);
            Assert.Equal(request.Id, replayedRequest.Id);
            Assert.Equal(request.Status, replayedRequest.Status);
            var changedPayload = await Assert.ThrowsAsync<InventoryException>(() => repository.CreateAdjustmentRequestAsync(tenant, creatorId, entityId,
                new CreateAdjustmentRequest(productVariantId, warehouseId, binId, unitId, 2m, AdjustmentDirection.Increase,
                    AdjustmentReason.FoundStock, today.AddDays(-1), today, $"inventory-approval-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default));
            Assert.Equal("inventory.idempotency_conflict", changedPayload.Code);
            var afterRequest = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            Assert.Equal(before.Operations, afterRequest.Operations);
            Assert.Equal(before.Movements, afterRequest.Movements);
            Assert.Equal(before.Valuations, afterRequest.Valuations);
            Assert.Equal(before.Outbox, afterRequest.Outbox);
            Assert.Equal(before.Facts, afterRequest.Facts);
            Assert.Equal(before.Entries, afterRequest.Entries);
            await Assert.ThrowsAsync<InventoryException>(() => repository.ApproveAdjustmentRequestAsync(tenant, creatorId, entityId, request.Id, Guid.CreateVersion7(), default));
            await repository.ApproveAdjustmentRequestAsync(tenant, approverId, entityId, request.Id, Guid.CreateVersion7(), default);
            Assert.Equal(1L, await CountInventoryAuditAsync(dataSource, tenantId, request.Id,
                entityId, "adjustment.approved", approverId));
            var cutoffError = await Assert.ThrowsAsync<InventoryException>(() => repository.PostAdjustmentRequestAsync(tenant, approverId, entityId, request.Id, Guid.CreateVersion7(), null, default));
            Assert.Equal("inventory.before_operational_cutoff", cutoffError.Code);
            var afterCutoff = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            Assert.Equal(before.Operations, afterCutoff.Operations);
            Assert.Equal(before.Movements, afterCutoff.Movements);
            Assert.Equal(before.Valuations, afterCutoff.Valuations);
            Assert.Equal(before.Outbox, afterCutoff.Outbox);
            Assert.Equal(before.Facts, afterCutoff.Facts);
            Assert.Equal(before.Entries, afterCutoff.Entries);

            var postableRequest = await repository.CreateAdjustmentRequestAsync(tenant, creatorId, entityId,
                new CreateAdjustmentRequest(productVariantId, warehouseId, binId, unitId, 1m, AdjustmentDirection.Increase,
                    AdjustmentReason.FoundStock, today, today, $"inventory-approval-post-{suffix}", LotId: lot.Id), Guid.CreateVersion7(), default);
            Assert.Contains(await repository.ListAdjustmentRequestsAsync(tenant, entityId, 500, default), row => row.Id == postableRequest.Id && row.Status == AdjustmentRequestStatus.PendingApproval);
            await repository.ApproveAdjustmentRequestAsync(tenant, approverId, entityId, postableRequest.Id, Guid.CreateVersion7(), default);
            Assert.Contains(await repository.ListAdjustmentRequestsAsync(tenant, entityId, 500, default), row => row.Id == postableRequest.Id && row.Status == AdjustmentRequestStatus.Approved && row.ApprovedBy == approverId);
            var beforePost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var posted = await repository.PostAdjustmentRequestAsync(tenant, approverId, entityId, postableRequest.Id, Guid.CreateVersion7(), null, default);
            Assert.Single(posted.MovementIds);
            var afterPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            Assert.Equal(beforePost.Operations + 1, afterPost.Operations);
            Assert.Equal(beforePost.Movements + 1, afterPost.Movements);
            Assert.Equal(beforePost.Outbox + 1, afterPost.Outbox);
            Assert.Contains(await repository.ListAdjustmentRequestsAsync(tenant, entityId, 500, default), row => row.Id == postableRequest.Id && row.Status == AdjustmentRequestStatus.Posted && row.PostedOperationId == posted.OperationId);
            Assert.Equal(1L, await CountInventoryAuditAsync(dataSource, tenantId, postableRequest.Id,
                entityId, "adjustment.requested", creatorId));
            Assert.Equal(1L, await CountInventoryAuditAsync(dataSource, tenantId, postableRequest.Id,
                entityId, "adjustment.approved", approverId));
            Assert.Equal(1L, await CountInventoryAuditAsync(dataSource, tenantId, posted.OperationId,
                entityId, "stock.adjustment_confirmed", approverId));
            var postedReplay = await repository.PostAdjustmentRequestAsync(tenant, approverId, entityId, postableRequest.Id, Guid.CreateVersion7(), null, default);
            Assert.True(postedReplay.IdempotentReplay);
            Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        }
        finally
        {
            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.DirectConfirm, true, null), Guid.CreateVersion7(), default);
        }
    }

    [Fact]
    public async Task ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var productVariantId = Stable($"{tenantId:D}:variant:0002:default");
        var warehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var binId = Stable($"{tenantId:D}:inventory:location-bin-a-01");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var ledgerRepository = new LedgerRepository(dataSource, coordinator,
            new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var ledger = new LedgerTransactionCapability(ledgerRepository);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, ledger);
        var capabilities = new InventoryService(repository, ledgerRepository, ledgerRepository, catalog, TimeProvider.System);
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await AssertTenantRlsAsync(dataSource, tenantId, productVariantId);

        var lot = await repository.CreateLotAsync(tenant, actorId, entityId,
            new CreateLotRequest(productVariantId, $"PG-{suffix}", today.AddDays(-10), today.AddDays(365), "integration"),
            Guid.CreateVersion7(), default);
        Assert.Equal("Active", lot.Status);

        var unitId = await FindBaseUomAsync(dataSource, tenantId, productVariantId);
        var serviceVariantId = Stable($"{tenantId:D}:variant:0017:default");
        var serviceFinancialBefore = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var serviceProfileError = await Assert.ThrowsAsync<InventoryException>(() => repository.SaveProfileAsync(tenant, actorId, entityId,
            new CreateInventoryProfileRequest(serviceVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Enforced), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.service_cannot_be_stock_tracked", serviceProfileError.Code);
        var serviceFinancialAfter = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(serviceFinancialBefore.Operations, serviceFinancialAfter.Operations);
        Assert.Equal(serviceFinancialBefore.Movements, serviceFinancialAfter.Movements);
        Assert.Equal(serviceFinancialBefore.Valuations, serviceFinancialAfter.Valuations);
        Assert.Equal(serviceFinancialBefore.Facts, serviceFinancialAfter.Facts);
        Assert.Equal(serviceFinancialBefore.Entries, serviceFinancialAfter.Entries);
        Assert.Equal(serviceFinancialBefore.Outbox, serviceFinancialAfter.Outbox);

        var receiptRequest = new ConfirmStockMovementRequest(productVariantId, warehouseId, binId, unitId, 5m,
            today, today, $"inventory-pg-receipt-{suffix}", "inventory", null,
            LotId: lot.Id, UnitCost: 3m, CurrencyCode: "EGP");
        var concurrentReceipts = await Task.WhenAll(
            repository.ReceiveAsync(tenant, actorId, entityId, receiptRequest, Guid.CreateVersion7(), null, default),
            repository.ReceiveAsync(tenant, actorId, entityId, receiptRequest, Guid.CreateVersion7(), null, default));
        Assert.Single(concurrentReceipts, result => !result.IdempotentReplay);
        Assert.Single(concurrentReceipts, result => result.IdempotentReplay);
        var receipt = concurrentReceipts.Single(result => !result.IdempotentReplay);
        Assert.Equal("Confirmed", receipt.Status);
        Assert.Single(receipt.MovementIds);
        Assert.Equal(receipt.OperationId, concurrentReceipts.Single(result => result.IdempotentReplay).OperationId);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, receipt.OperationId, "StockReceivedV1"));

        var issue = await repository.IssueAsync(tenant, actorId, entityId,
            receiptRequest with { EnteredQuantity = 2m, IdempotencyKey = $"inventory-pg-issue-{suffix}", UnitCost = null, CurrencyCode = null },
            Guid.CreateVersion7(), null, default);
        Assert.Single(issue.MovementIds);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, issue.OperationId, "StockIssuedV1"));

        var balances = await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 100, default);
        var balance = Assert.Single(balances, item => item.LotId == lot.Id);
        Assert.Equal(3m, balance.OnHandBaseQuantity);
        Assert.Equal(0m, balance.ReservedBaseQuantity);
        Assert.Equal(3m, balance.AvailableBaseQuantity);

        var history = await repository.GetMovementHistoryAsync(tenant, entityId, productVariantId, warehouseId,
            binId, lot.Id, null, null, null, null, null, 100, default);
        Assert.Equal(2, history.Items.Count);
        Assert.Contains(history.Items, item => item.SignedBaseQuantity == 5m);
        Assert.Contains(history.Items, item => item.SignedBaseQuantity == -2m);

        var simpleWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-main");
        var transfer = await repository.CreateTransferAsync(tenant, actorId, entityId,
            new CreateTransferRequest(productVariantId, warehouseId, binId, simpleWarehouseId, null, unitId, 1m,
                "InTransit", $"inventory-pg-transfer-{suffix}", today, today, LotId: lot.Id), Guid.CreateVersion7(), default);
        Assert.Equal("Draft", transfer.Status);
        var shipped = await repository.ShipTransferAsync(tenant, actorId, entityId, transfer.TransferId, Guid.CreateVersion7(), null, default);
        Assert.Equal("Shipped", shipped.Status);
        var received = await repository.ReceiveTransferAsync(tenant, actorId, entityId, transfer.TransferId,
            new ReceiveTransferRequest(0.5m, $"inventory-pg-transfer-receipt-{suffix}", today, today), Guid.CreateVersion7(), null, default);
        Assert.Equal(0.5m, received.ReceivedQuantity);
        var receiptReplay = await repository.ReceiveTransferAsync(tenant, actorId, entityId, transfer.TransferId,
            new ReceiveTransferRequest(0.5m, $"inventory-pg-transfer-receipt-{suffix}", today, today), Guid.CreateVersion7(), null, default);
        Assert.True(receiptReplay.IdempotentReplay);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveTransferAsync(tenant, actorId, entityId, transfer.TransferId,
            new ReceiveTransferRequest(0.5m, $"inventory-pg-transfer-receipt-{suffix}", today, today.AddDays(1)), Guid.CreateVersion7(), null, default));
        var transferredBalances = await repository.GetBalancesAsync(tenant, entityId, productVariantId, null, 500, default);
        Assert.Equal(2m, Assert.Single(transferredBalances, row => row.WarehouseId == warehouseId && row.StockStatus == "Available" && row.LotId == lot.Id).OnHandBaseQuantity);
        Assert.Equal(0.5m, Assert.Single(transferredBalances, row => row.StockStatus == "InTransit" && row.LotId == lot.Id).OnHandBaseQuantity);
        Assert.Equal(0.5m, Assert.Single(transferredBalances, row => row.WarehouseId == simpleWarehouseId && row.StockStatus == "Available" && row.LotId == lot.Id).OnHandBaseQuantity);
        var availability = await capabilities.GetBatchAvailabilityAsync(tenantId,
            new InventoryAvailabilityRequest(productVariantId, entityId, WarehouseIds: [warehouseId, simpleWarehouseId], IncludeReservations: true), default);
        Assert.Equal(2, availability.Count);
        Assert.All(availability, line => Assert.Equal("EA", line.BaseUnitCode));
        var capabilityHistory = await capabilities.GetMovementHistoryAsync(tenantId,
            new InventoryMovementHistoryQuery(productVariantId, entityId, null, null, lot.Id, null,
                DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), null), default);
        Assert.True(capabilityHistory.Count >= 6);
        var firstHistoryPage = await capabilities.GetMovementHistoryAsync(tenantId,
            new InventoryMovementHistoryQuery(productVariantId, entityId, null, null, lot.Id, null,
                DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), null, 2), default);
        var cursorValue = $"{firstHistoryPage[^1].EffectiveAt:O}|{firstHistoryPage[^1].Sequence}|{firstHistoryPage[^1].Id:D}";
        var cursor = Convert.ToBase64String(Encoding.UTF8.GetBytes(cursorValue));
        var secondHistoryPage = await capabilities.GetMovementHistoryAsync(tenantId,
            new InventoryMovementHistoryQuery(productVariantId, entityId, null, null, lot.Id, null,
                DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), cursor, 2), default);
        Assert.Equal(2, secondHistoryPage.Count);
        Assert.DoesNotContain(secondHistoryPage, row => firstHistoryPage.Any(first => first.Id == row.Id));

        var statusRequest = new ChangeStockStatusRequest(productVariantId, warehouseId, binId, unitId, 1m,
            StockStatus.Available, StockStatus.QualityHold, today, today, $"inventory-pg-status-{suffix}", LotId: lot.Id);
        var statusChange = await repository.ChangeStockStatusAsync(tenant, actorId, entityId, statusRequest, Guid.CreateVersion7(), null, default);
        Assert.Equal(2, statusChange.MovementIds.Count);
        var statusReplay = await repository.ChangeStockStatusAsync(tenant, actorId, entityId, statusRequest, Guid.CreateVersion7(), null, default);
        Assert.True(statusReplay.IdempotentReplay);
        var statusBalances = await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 500, default);
        Assert.Equal(1m, Assert.Single(statusBalances, row => row.StockStatus == "QualityHold" && row.LotId == lot.Id).OnHandBaseQuantity);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, statusChange.OperationId, "StockStatusChangedV1"));

        var reservedDocumentId = Guid.CreateVersion7();
        var reservedLineId = Guid.CreateVersion7();
        var reserveRequest = new ReserveStockRequest(productVariantId, warehouseId, binId, 1m, "inventory", reservedDocumentId,
            reservedLineId, $"inventory-pg-reserve-consume-{suffix}", LotId: lot.Id);
        var duplicateReservations = await Task.WhenAll(
            repository.ReserveAsync(tenant, actorId, entityId, reserveRequest, Guid.CreateVersion7(), default),
            repository.ReserveAsync(tenant, actorId, entityId, reserveRequest, Guid.CreateVersion7(), default));
        Assert.Single(duplicateReservations, item => !item.IdempotentReplay);
        Assert.Single(duplicateReservations, item => item.IdempotentReplay);
        var reservation = duplicateReservations[0];
        Assert.Equal("Active", reservation.Status);
        var consumedIssue = await capabilities.ConsumeReservationAsync(tenant, actorId, entityId, reservation.ReservationId,
            new ConfirmStockMovementRequest(productVariantId, warehouseId, binId, unitId, 1m, today, today,
                $"inventory-pg-consume-issue-{suffix}", "inventory", reservedDocumentId, LotId: lot.Id),
            Guid.CreateVersion7(), null, default);
        Assert.False(consumedIssue.IdempotentReplay);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, reservation.ReservationId, "ReservationConsumedV1"));
        Assert.Equal("Consumed", await GetReservationStatusAsync(dataSource, tenantId, reservation.ReservationId));

        var valuedVariantId = Stable($"{tenantId:D}:variant:0004:default");
        var valuedWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-main");
        var valuedUnitId = await FindBaseUomAsync(dataSource, tenantId, valuedVariantId);
        var reconciliationBaseline = await capabilities.ReconcileAsync(tenantId, entityId, today, default);
        var valuationBefore = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, valuedVariantId, today), default);
        var valuedReceipt = new ConfirmStockMovementRequest(valuedVariantId, valuedWarehouseId, null, valuedUnitId, 2m,
            today, today, $"inventory-pg-valued-receipt-{suffix}", "inventory", null,
            UnitCost: 100m, CurrencyCode: "EGP");
        var failingRepository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog,
            new FailingInventoryLedgerPostingCapability(new LedgerTransactionCapability(ledgerRepository)));
        var beforeFailedReceipt = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InjectedLedgerFailureException>(() => failingRepository.ReceiveAsync(tenant, actorId, entityId,
            valuedReceipt, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeFailedReceipt, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var valuedReceiptResult = await repository.ReceiveAsync(tenant, actorId, entityId, valuedReceipt, Guid.CreateVersion7(), null, default);
        Assert.True((await repository.ReceiveAsync(tenant, actorId, entityId, valuedReceipt, Guid.CreateVersion7(), null, default)).IdempotentReplay);
        var backdatedValuedMovement = valuedReceipt with
        {
            OperationalDate = today.AddDays(-1),
            IdempotencyKey = $"inventory-pg-valued-backdate-{suffix}"
        };
        var backdateError = await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveAsync(tenant, actorId,
            entityId, backdatedValuedMovement, Guid.CreateVersion7(), null, default));
        Assert.Equal("inventory.valued_backdating_requires_revaluation", backdateError.Code);
        var issueRequest = valuedReceipt with { EnteredQuantity = 1m, UnitCost = null, IdempotencyKey = $"inventory-pg-valued-issue-{suffix}" };
        var beforeFailedIssue = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InjectedLedgerFailureException>(() => failingRepository.IssueAsync(tenant, actorId, entityId,
            issueRequest, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeFailedIssue, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var valuedIssue = await repository.IssueAsync(tenant, actorId, entityId,
            issueRequest,
            Guid.CreateVersion7(), null, default);
        Assert.Single(valuedIssue.MovementIds);
        var valuedReceiptFinancial = await ReadOperationFinancialEffectsAsync(dataSource, tenantId, valuedReceiptResult.OperationId);
        var valuedIssueFinancial = await ReadOperationFinancialEffectsAsync(dataSource, tenantId, valuedIssue.OperationId);
        Assert.Equal(1L, valuedReceiptFinancial.Valuations);
        Assert.Equal(1L, valuedReceiptFinancial.Facts);
        Assert.Equal(1L, valuedReceiptFinancial.Journals);
        Assert.Equal(2L, valuedReceiptFinancial.Lines);
        Assert.Equal(200m, valuedReceiptFinancial.Value);
        Assert.Equal(200m, valuedReceiptFinancial.Debits);
        Assert.Equal(200m, valuedReceiptFinancial.Credits);
        Assert.Equal(1L, valuedIssueFinancial.Valuations);
        Assert.Equal(1L, valuedIssueFinancial.Facts);
        Assert.Equal(1L, valuedIssueFinancial.Journals);
        Assert.Equal(2L, valuedIssueFinancial.Lines);
        Assert.True(valuedIssueFinancial.Value < 0m);
        Assert.Equal(Math.Abs(valuedIssueFinancial.Value), valuedIssueFinancial.Debits);
        Assert.Equal(Math.Abs(valuedIssueFinancial.Value), valuedIssueFinancial.Credits);
        var expectedNetOperationValue = valuedReceiptFinancial.Value + valuedIssueFinancial.Value;
        var valuation = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, valuedVariantId, today), default);
        Assert.NotNull(valuation);
        Assert.Equal((valuationBefore?.Quantity ?? 0m) + 1m, valuation.Quantity);
        Assert.Equal((valuationBefore?.CarryingValue ?? 0m) + expectedNetOperationValue, valuation.CarryingValue);
        Assert.Equal("EGP", valuation.CurrencyCode);
        var receiptLedgerEvidence = await GetInventoryLedgerRolesAsync(dataSource, tenantId, entityId, valuedReceiptResult.MovementIds[0]);
        Assert.Equal("InventoryReceiptValued", receiptLedgerEvidence.FactType);
        Assert.Equal(2, receiptLedgerEvidence.Roles.Count);
        Assert.All(receiptLedgerEvidence.Roles, role => Assert.Equal(receiptLedgerEvidence.FactType, role));
        var issueLedgerEvidence = await GetInventoryLedgerRolesAsync(dataSource, tenantId, entityId, valuedIssue.MovementIds[0]);
        Assert.Equal("InventoryIssueValued", issueLedgerEvidence.FactType);
        Assert.Equal(2, issueLedgerEvidence.Roles.Count);
        Assert.All(issueLedgerEvidence.Roles, role => Assert.Equal(issueLedgerEvidence.FactType, role));
        var reconciliation = await capabilities.ReconcileAsync(tenantId, entityId, today, default);
        Assert.Equal(reconciliationBaseline.Difference, reconciliation.Difference);
        Assert.Equal(reconciliationBaseline.InventoryValue + expectedNetOperationValue, reconciliation.InventoryValue);
        Assert.Equal(reconciliationBaseline.LedgerValue + expectedNetOperationValue, reconciliation.LedgerValue);
        Assert.Equal("EGP", reconciliation.CurrencyCode);
        var valuedHistory = await repository.GetMovementHistoryAsync(tenant, entityId, valuedVariantId, valuedWarehouseId,
            null, null, null, null, null, null, null, 100, default);
        Assert.Equal(1m, valuedHistory.Items.Sum(item => item.SignedBaseQuantity));
        var valuedAdjustmentRequest = new AdjustStockRequest(valuedVariantId, valuedWarehouseId, null, valuedUnitId, 1m,
            AdjustmentDirection.Increase, AdjustmentReason.FoundStock, today, today, $"inventory-pg-valued-adjustment-{suffix}");
        var beforeFailedAdjustment = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InjectedLedgerFailureException>(() => failingRepository.AdjustAsync(tenant, actorId, entityId,
            valuedAdjustmentRequest, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeFailedAdjustment, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var valuedAdjustment = await repository.AdjustAsync(tenant, actorId, entityId, valuedAdjustmentRequest,
            Guid.CreateVersion7(), null, default);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, valuedAdjustment.OperationId, "StockAdjustedV1"));
        var valuedAdjustmentLedgerEvidence = await GetInventoryLedgerRolesAsync(dataSource, tenantId, entityId, valuedAdjustment.MovementIds[0]);
        Assert.Equal("InventoryCostAdjustment", valuedAdjustmentLedgerEvidence.FactType);
        Assert.Equal(2, valuedAdjustmentLedgerEvidence.Roles.Count);
        Assert.All(valuedAdjustmentLedgerEvidence.Roles, role => Assert.Equal(valuedAdjustmentLedgerEvidence.FactType, role));

        var receiptReversalRequest = new ReverseInventoryOperationRequest(valuedReceiptResult.OperationId, today, today, $"inventory-pg-valued-receipt-reversal-{suffix}");
        var beforeFailedReversal = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InjectedLedgerFailureException>(() => failingRepository.ReverseOperationAsync(tenant, actorId, entityId,
            receiptReversalRequest, Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeFailedReversal, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var valuedReceiptReversal = await repository.ReverseOperationAsync(tenant, actorId, entityId,
            receiptReversalRequest,
            Guid.CreateVersion7(), null, default);
        Assert.Single(valuedReceiptReversal.MovementIds);
        var valuedReceiptReversalFinancial = await ReadOperationFinancialEffectsAsync(dataSource, tenantId, valuedReceiptReversal.OperationId);
        Assert.Equal(1L, valuedReceiptReversalFinancial.Valuations);
        Assert.Equal(1L, valuedReceiptReversalFinancial.Facts);
        Assert.Equal(1L, valuedReceiptReversalFinancial.Journals);
        Assert.Equal(2L, valuedReceiptReversalFinancial.Lines);
        var afterReceiptReversal = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, valuedVariantId, today), default);
        Assert.NotNull(afterReceiptReversal);
        Assert.Equal(valuationBefore?.Quantity ?? 0m, afterReceiptReversal.Quantity);
        Assert.Equal(valuationBefore?.CarryingValue ?? 0m, afterReceiptReversal.CarryingValue);
        Assert.Equal("InventoryValuationReversal", (await GetInventoryLedgerRolesAsync(dataSource, tenantId, entityId, valuedReceiptReversal.MovementIds[0])).FactType);
        var receiptHistoryAfterReversal = await repository.GetMovementHistoryAsync(tenant, entityId, valuedVariantId, valuedWarehouseId,
            null, null, null, null, null, null, null, 100, default);
        Assert.Contains(receiptHistoryAfterReversal.Items, item => item.Id == valuedReceiptResult.MovementIds[0] && item.MovementType == "Receipt");
        Assert.Contains(receiptHistoryAfterReversal.Items, item => item.Id == valuedReceiptReversal.MovementIds[0] && item.MovementType == "Reversal");
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(valuedReceiptResult.OperationId, today, today, $"inventory-pg-valued-receipt-double-reversal-{suffix}"),
            Guid.CreateVersion7(), null, default));
        var valuedIssueReversal = await repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(valuedIssue.OperationId, today, today, $"inventory-pg-valued-issue-reversal-{suffix}"),
            Guid.CreateVersion7(), null, default);
        var valuedIssueReversalFinancial = await ReadOperationFinancialEffectsAsync(dataSource, tenantId, valuedIssueReversal.OperationId);
        Assert.Equal(1L, valuedIssueReversalFinancial.Valuations);
        Assert.Equal(1L, valuedIssueReversalFinancial.Facts);
        Assert.Equal(1L, valuedIssueReversalFinancial.Journals);
        Assert.Equal(2L, valuedIssueReversalFinancial.Lines);
        var afterIssueReversal = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, valuedVariantId, today), default);
        Assert.NotNull(afterIssueReversal);
        Assert.Equal((valuationBefore?.Quantity ?? 0m) + 1m, afterIssueReversal.Quantity);
        Assert.Equal((valuationBefore?.CarryingValue ?? 0m) + Math.Abs(valuedIssueFinancial.Value), afterIssueReversal.CarryingValue);
        var valuedAdjustmentReversal = await repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(valuedAdjustment.OperationId, today, today, $"inventory-pg-valued-adjustment-reversal-{suffix}"),
            Guid.CreateVersion7(), null, default);
        var afterAdjustmentReversal = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, valuedVariantId, today), default);
        Assert.NotNull(afterAdjustmentReversal);
        Assert.Equal(valuationBefore?.Quantity ?? 0m, afterAdjustmentReversal.Quantity);
        Assert.Equal(valuationBefore?.CarryingValue ?? 0m, afterAdjustmentReversal.CarryingValue);
        Assert.Equal(3, valuedReceiptReversal.MovementIds.Count + valuedIssueReversal.MovementIds.Count + valuedAdjustmentReversal.MovementIds.Count);

        var fifoVariantId = Stable($"{tenantId:D}:variant:0005:default");
        var fifoWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var fifoLocationId = Stable($"{tenantId:D}:inventory:location-bin-a-01");
        var fifoUnitId = await FindBaseUomAsync(dataSource, tenantId, fifoVariantId);
        var fifoBefore = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        var fifoReceiptOne = new ConfirmStockMovementRequest(fifoVariantId, fifoWarehouseId, fifoLocationId, fifoUnitId, 10m,
            today, today, $"inventory-pg-fifo-r1-{suffix}", "inventory", null, UnitCost: 100m, CurrencyCode: "EGP");
        await repository.ReceiveAsync(tenant, actorId, entityId, fifoReceiptOne, Guid.CreateVersion7(), null, default);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            fifoReceiptOne with { EnteredQuantity = 10m, UnitCost = 120m, IdempotencyKey = $"inventory-pg-fifo-r2-{suffix}" },
            Guid.CreateVersion7(), null, default);
        var fifoAfterReceipts = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        Assert.NotNull(fifoAfterReceipts);
        Assert.Equal((fifoBefore?.Quantity ?? 0m) + 20m, fifoAfterReceipts.Quantity);
        Assert.Equal((fifoBefore?.CarryingValue ?? 0m) + 2200m, fifoAfterReceipts.CarryingValue);
        var expectedFifoIssueValue = await CalculateFifoConsumptionValueAsync(dataSource, tenantId, entityId, fifoVariantId, 12m);
        var fifoIssue = await repository.IssueAsync(tenant, actorId, entityId,
            fifoReceiptOne with { EnteredQuantity = 12m, UnitCost = null, IdempotencyKey = $"inventory-pg-fifo-issue-{suffix}" },
            Guid.CreateVersion7(), null, default);
        var fifoAfterIssue = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        Assert.NotNull(fifoAfterIssue);
        Assert.Equal(fifoAfterReceipts.Quantity - 12m, fifoAfterIssue.Quantity);
        Assert.Equal(fifoAfterReceipts.CarryingValue - expectedFifoIssueValue, fifoAfterIssue.CarryingValue);
        var (remainingLayerQuantity, remainingLayerValue) = await GetLayerTotalsAsync(dataSource, tenantId, entityId, fifoVariantId);
        Assert.Equal(fifoAfterIssue.Quantity, remainingLayerQuantity);
        Assert.Equal(fifoAfterIssue.CarryingValue, remainingLayerValue);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, fifoIssue.OperationId, "StockIssuedV1"));
        var fifoIssueReversal = await repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(fifoIssue.OperationId, today, today, $"inventory-pg-fifo-issue-reversal-{suffix}"),
            Guid.CreateVersion7(), null, default);
        Assert.Single(fifoIssueReversal.MovementIds);
        var fifoAfterReversal = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        Assert.NotNull(fifoAfterReversal);
        Assert.Equal(fifoAfterReceipts.Quantity, fifoAfterReversal.Quantity);
        Assert.Equal(fifoAfterReceipts.CarryingValue, fifoAfterReversal.CarryingValue);
        var (restoredLayerQuantity, restoredLayerValue) = await GetLayerTotalsAsync(dataSource, tenantId, entityId, fifoVariantId);
        Assert.Equal(fifoAfterReversal.Quantity, restoredLayerQuantity);
        Assert.Equal(fifoAfterReversal.CarryingValue, restoredLayerValue);
        var fifoBeforeConcurrentReceipts = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        await Task.WhenAll(
            repository.ReceiveAsync(tenant, actorId, entityId, fifoReceiptOne with { EnteredQuantity = 1m, UnitCost = 130m, IdempotencyKey = $"inventory-pg-fifo-race-a-{suffix}" }, Guid.CreateVersion7(), null, default),
            repository.ReceiveAsync(tenant, actorId, entityId, fifoReceiptOne with { EnteredQuantity = 1m, UnitCost = 140m, IdempotencyKey = $"inventory-pg-fifo-race-b-{suffix}" }, Guid.CreateVersion7(), null, default));
        var fifoAfterConcurrentReceipts = await capabilities.GetValuationAsync(tenantId, new InventoryValuationQuery(entityId, fifoVariantId, today), default);
        Assert.NotNull(fifoBeforeConcurrentReceipts);
        Assert.NotNull(fifoAfterConcurrentReceipts);
        Assert.Equal(fifoBeforeConcurrentReceipts.Quantity + 2m, fifoAfterConcurrentReceipts.Quantity);
        Assert.Equal(fifoBeforeConcurrentReceipts.CarryingValue + 270m, fifoAfterConcurrentReceipts.CarryingValue);
        var productScan = await capabilities.ResolveScanAsync(tenantId, entityId, "EG-1-0002", default);
        Assert.Equal("Product", productScan?.Kind);
        Assert.Equal(productVariantId, productScan?.ProductVariantId);
        var locationScan = await capabilities.ResolveScanAsync(tenantId, entityId, "6220000000001", default);
        Assert.Equal("Location", locationScan?.Kind);
        var lotScan = await capabilities.ResolveScanAsync(tenantId, entityId, lot.Reference, default);
        Assert.Equal("Lot", lotScan?.Kind);
        var serialVariantId = Stable($"{tenantId:D}:variant:0006:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, serialVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(serialVariantId, InventoryState.StockTracked, TrackingMode.Serial,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, Stable($"{tenantId:D}:inventory:warehouse-structured"), ReservationMode.Advisory),
                Guid.CreateVersion7(), default);
        var serial = await repository.CreateSerialAsync(tenant, actorId, entityId,
            new CreateSerialRequest(serialVariantId, $"SN-PG-{suffix}"), Guid.CreateVersion7(), default);
        var persistedUnreceivedSerial = Assert.Single(await repository.ListSerialsAsync(tenant, entityId, 200, default), item => item.Id == serial.Id);
        Assert.Equal("PendingReceipt", persistedUnreceivedSerial.Status);
        Assert.Equal(serial.Reference, persistedUnreceivedSerial.SerialNumber);
        Assert.Null(persistedUnreceivedSerial.CurrentWarehouseId);
        Assert.Null(persistedUnreceivedSerial.CurrentLocationId);
        var serialScan = await capabilities.ResolveScanAsync(tenantId, entityId, serial.Reference, default);
        Assert.Equal("Serial", serialScan?.Kind);
        var serialUomId = await FindBaseUomAsync(dataSource, tenantId, serialVariantId);
        var serialReceipt = await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(serialVariantId, warehouseId, binId, serialUomId, 1m, today, today,
                $"inventory-pg-serial-receipt-{suffix}", "inventory", null, SerialId: serial.Id),
            Guid.CreateVersion7(), null, default);
        Assert.Single(serialReceipt.MovementIds);
        var serialReservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(serialVariantId, warehouseId, binId, 1m, "inventory", Guid.CreateVersion7(),
                Guid.CreateVersion7(), $"inventory-pg-serial-reservation-{suffix}", SerialId: serial.Id),
            Guid.CreateVersion7(), default);
        var serialIssue = await capabilities.ConsumeReservationAsync(tenant, actorId, entityId, serialReservation.ReservationId,
            new ConfirmStockMovementRequest(serialVariantId, warehouseId, binId, serialUomId, 1m, today, today,
                $"inventory-pg-serial-issue-{suffix}", "inventory", null, SerialId: serial.Id), Guid.CreateVersion7(), null, default);
        Assert.Single(serialIssue.MovementIds);
        var persistedIssuedSerial = Assert.Single(await repository.ListSerialsAsync(tenant, entityId, 200, default), item => item.Id == serial.Id);
        Assert.Equal("Issued", persistedIssuedSerial.Status);
        Assert.Null(persistedIssuedSerial.CurrentWarehouseId);
        Assert.Null(persistedIssuedSerial.CurrentLocationId);
        await Assert.ThrowsAsync<InventoryException>(() => repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(serialVariantId, warehouseId, binId, serialUomId, 1m, today, today,
                $"inventory-pg-serial-overissue-{suffix}", "inventory", null, SerialId: serial.Id), Guid.CreateVersion7(), null, default));
        var serialRaceNumber = $"SN-RACE-{suffix}";
        var serialRace = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            try
            {
                await repository.CreateSerialAsync(tenant, actorId, entityId,
                    new CreateSerialRequest(serialVariantId, serialRaceNumber), Guid.CreateVersion7(), default);
                return "created";
            }
            catch (InventoryException ex) { return ex.Code; }
        }));
        Assert.Contains("created", serialRace);
        Assert.Contains("inventory.serial_duplicate", serialRace);
        Assert.Equal(2, serialRace.Length);

        var serialCountWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"SCNT-{suffix[..8]}", "مخزن جرد الأرقام التسلسلية", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var foundSerial = await repository.CreateSerialAsync(tenant, actorId, entityId,
            new CreateSerialRequest(serialVariantId, $"SN-FOUND-{suffix}"), Guid.CreateVersion7(), default);
        var foundSerialCount = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(serialCountWarehouse.Id, "Simple"), Guid.CreateVersion7(), default);
        var foundSerialLine = await repository.AddPhysicalCountLineAsync(tenant, actorId, entityId, foundSerialCount.Id,
            new AddCountLineRequest(serialVariantId, serialCountWarehouse.DefaultLocationId, SerialId: foundSerial.Id),
            Guid.CreateVersion7(), default);
        Assert.Equal(0m, foundSerialLine.Expected);
        await repository.EnterPhysicalCountLineAsync(tenant, actorId, entityId, foundSerialCount.Id, foundSerialLine.Id,
            new EnterCountLineRequest(1m), Guid.CreateVersion7(), default);
        await repository.PostPhysicalCountAsync(tenant, actorId, entityId, foundSerialCount.Id,
            $"inventory-pg-found-serial-count-{suffix}", Guid.CreateVersion7(), null, default);
        Assert.Equal(1m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, serialVariantId,
            serialCountWarehouse.Id, 100, default)).OnHandBaseQuantity);

        var missingSerialCount = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(serialCountWarehouse.Id, "Simple"), Guid.CreateVersion7(), default);
        var missingSerialLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, missingSerialCount.Id, 100, default));
        Assert.Equal(foundSerial.Id, missingSerialLine.SerialId);
        await repository.EnterPhysicalCountLineAsync(tenant, actorId, entityId, missingSerialCount.Id, missingSerialLine.Id,
            new EnterCountLineRequest(0m), Guid.CreateVersion7(), default);
        await repository.PostPhysicalCountAsync(tenant, actorId, entityId, missingSerialCount.Id,
            $"inventory-pg-missing-serial-count-{suffix}", Guid.CreateVersion7(), null, default);
        Assert.Empty(await repository.GetBalancesAsync(tenant, entityId, serialVariantId, serialCountWarehouse.Id, 100, default));

        var lifecycleWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"LIFE-{suffix[..8]}", "مخزن اختبار دورة الحياة", LocationTrackingMode.Locations, null),
            Guid.CreateVersion7(), default);
        var emptyLocation = await repository.CreateLocationAsync(tenant, actorId, entityId,
            new CreateLocationRequest(lifecycleWarehouse.Id, null, $"EMPTY-{suffix[..8]}", "موقع فارغ", "Bin", null, true, true, true),
            Guid.CreateVersion7(), default);
        await repository.ArchiveLocationAsync(tenant, actorId, entityId, emptyLocation.Id, Guid.CreateVersion7(), default);
        Assert.False(Assert.Single(await repository.ListLocationsAsync(tenant, entityId, lifecycleWarehouse.Id, default), item => item.Id == emptyLocation.Id).Active);
        var suspendedWarehouse = await repository.ChangeWarehouseStatusAsync(tenant, actorId, entityId, lifecycleWarehouse.Id,
            WarehouseStatus.Suspended, Guid.CreateVersion7(), default);
        Assert.Equal(WarehouseStatus.Suspended, suspendedWarehouse.Status);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(productVariantId, lifecycleWarehouse.Id, null, unitId, 1m, today, today,
                $"inventory-pg-suspended-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default));
        var activeWarehouse = await repository.ChangeWarehouseStatusAsync(tenant, actorId, entityId, lifecycleWarehouse.Id,
            WarehouseStatus.Active, Guid.CreateVersion7(), default);
        Assert.Equal(WarehouseStatus.Active, activeWarehouse.Status);
        var archivedWarehouse = await repository.ChangeWarehouseStatusAsync(tenant, actorId, entityId, lifecycleWarehouse.Id,
            WarehouseStatus.Archived, Guid.CreateVersion7(), default);
        Assert.Equal(WarehouseStatus.Archived, archivedWarehouse.Status);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ChangeWarehouseStatusAsync(tenant, actorId, entityId,
            warehouseId, WarehouseStatus.Archived, Guid.CreateVersion7(), default));
        await Assert.ThrowsAsync<InventoryException>(() => repository.ArchiveLocationAsync(tenant, actorId, entityId,
            lifecycleWarehouse.DefaultLocationId, Guid.CreateVersion7(), default));

        var countVariantId = Stable($"{tenantId:D}:variant:0007:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, countVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(countVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        var countWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"COUNT-{suffix[..8]}", "مخزن جرد", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var countUnitId = await FindBaseUomAsync(dataSource, tenantId, countVariantId);
        var openingRequest = new ConfirmStockMovementRequest(countVariantId, countWarehouse.Id, null, countUnitId, 100m,
            today, today, $"inventory-pg-opening-{suffix}", "inventory", null);
        var opening = await repository.OpenAsync(tenant, actorId, entityId, openingRequest, Guid.CreateVersion7(), null, default);
        var openingReplay = await repository.OpenAsync(tenant, actorId, entityId, openingRequest, Guid.CreateVersion7(), null, default);
        Assert.False(opening.IdempotentReplay);
        Assert.True(openingReplay.IdempotentReplay);
        var count = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(countWarehouse.Id, "Simple"), Guid.CreateVersion7(), default);
        var countLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, 100, default));
        Assert.Equal(100m, countLine.Expected);
        await repository.EnterPhysicalCountLineAsync(tenant, actorId, entityId, count.Id, countLine.Id,
            new EnterCountLineRequest(96m), Guid.CreateVersion7(), default);
        var postedCount = await repository.PostPhysicalCountAsync(tenant, actorId, entityId, count.Id,
            $"inventory-pg-count-post-{suffix}", Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", postedCount.Status);
        Assert.Equal(-4m, postedCount.VarianceQuantity);
        Assert.Equal(96m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, countVariantId,
            countWarehouse.Id, 100, default)).OnHandBaseQuantity);

        var allowedNegativeVariantId = Stable($"{tenantId:D}:variant:0009:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, allowedNegativeVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(allowedNegativeVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Allow, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        var allowedNegativeWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"NEG-{suffix[..8]}", "مخزن اختبار المخزون السالب", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var allowedNegativeUnit = await FindBaseUomAsync(dataSource, tenantId, allowedNegativeVariantId);
        var negativeIssue = await repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(allowedNegativeVariantId, allowedNegativeWarehouse.Id, null, allowedNegativeUnit, 1m,
                today, today, $"inventory-pg-negative-issue-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        Assert.Equal(-1m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, allowedNegativeVariantId,
            allowedNegativeWarehouse.Id, 100, default)).OnHandBaseQuantity);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, negativeIssue.MovementIds[0], "NegativeStockConditionRaisedV1"));
        var activeNegativeCondition = Assert.Single(await repository.GetNegativeStockConditionsAsync(tenant, entityId,
            "Active", null, null, 100, default), row => row.ProductVariantId == allowedNegativeVariantId);
        Assert.Equal(1m, activeNegativeCondition.ShortfallBaseQuantity);
        var resolvingReceipt = await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(allowedNegativeVariantId, allowedNegativeWarehouse.Id, null, allowedNegativeUnit, 1m,
                today, today, $"inventory-pg-negative-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, resolvingReceipt.MovementIds[0], "NegativeStockConditionResolvedV1"));
        var resolvedNegativeCondition = Assert.Single(await repository.GetNegativeStockConditionsAsync(tenant, entityId,
            "Resolved", null, null, 100, default), row => row.Id == activeNegativeCondition.Id);
        Assert.Equal("Resolved", resolvedNegativeCondition.Status);

        var permissionNegativeVariantId = Stable($"{tenantId:D}:variant:0010:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, permissionNegativeVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(permissionNegativeVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.AllowWithWarningAndPermission, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        var permissionNegativeWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"NGA-{suffix[..8]}", "مخزن اختبار صلاحية المخزون السالب", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var permissionNegativeUnit = await FindBaseUomAsync(dataSource, tenantId, permissionNegativeVariantId);
        var permissionIssue = new ConfirmStockMovementRequest(permissionNegativeVariantId, permissionNegativeWarehouse.Id, null,
            permissionNegativeUnit, 1m, today, today, $"inventory-pg-negative-permission-{suffix}", "inventory", null);
        await Assert.ThrowsAsync<InventoryException>(() => repository.IssueAsync(tenant, actorId, entityId, permissionIssue,
            Guid.CreateVersion7(), null, default));
        await repository.IssueAsync(tenant, actorId, entityId, permissionIssue, Guid.CreateVersion7(), null, default,
            canOverrideNegativeStock: true);
        Assert.Equal(-1m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, permissionNegativeVariantId,
            permissionNegativeWarehouse.Id, 100, default)).OnHandBaseQuantity);

        var issueRaceVariantId = Stable($"{tenantId:D}:variant:0011:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, issueRaceVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(issueRaceVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        var issueRaceWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"IR-{suffix[..8]}", "مخزن اختبار تزامن الصرف", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var issueRaceUnit = await FindBaseUomAsync(dataSource, tenantId, issueRaceVariantId);
        await repository.OpenAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(issueRaceVariantId, issueRaceWarehouse.Id, null, issueRaceUnit, 1m,
                today, today, $"inventory-pg-issue-race-opening-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var issueRace = await Task.WhenAll(Enumerable.Range(0, 2).Select(async index =>
        {
            try
            {
                await repository.IssueAsync(tenant, actorId, entityId,
                    new ConfirmStockMovementRequest(issueRaceVariantId, issueRaceWarehouse.Id, null, issueRaceUnit, 1m,
                        today, today, $"inventory-pg-issue-race-{index}-{suffix}", "inventory", null),
                    Guid.CreateVersion7(), null, default);
                return true;
            }
            catch (InventoryException) { return false; }
        }));
        Assert.Single(issueRace, succeeded => succeeded);
        Assert.Single(issueRace, succeeded => !succeeded);
        Assert.Empty(await repository.GetBalancesAsync(tenant, entityId, issueRaceVariantId, issueRaceWarehouse.Id, 100, default));

        var reservationRaceVariantId = Stable($"{tenantId:D}:variant:0012:default");
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, reservationRaceVariantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(reservationRaceVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Enforced),
                Guid.CreateVersion7(), default);
        var reservationRaceWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"RR-{suffix[..8]}", "مخزن اختبار تزامن الحجز", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var reservationRaceUnit = await FindBaseUomAsync(dataSource, tenantId, reservationRaceVariantId);
        await repository.OpenAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(reservationRaceVariantId, reservationRaceWarehouse.Id, null, reservationRaceUnit, 1m,
                today, today, $"inventory-pg-reservation-race-opening-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var competingReservations = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            try
            {
                await repository.ReserveAsync(tenant, actorId, entityId,
                    new ReserveStockRequest(reservationRaceVariantId, reservationRaceWarehouse.Id, null, 1m, "inventory",
                        Guid.CreateVersion7(), Guid.CreateVersion7(), $"inventory-pg-reservation-race-{Guid.NewGuid():N}"),
                    Guid.CreateVersion7(), default);
                return true;
            }
            catch (InventoryException) { return false; }
        }));
        Assert.Single(competingReservations, succeeded => succeeded);
        Assert.Single(competingReservations, succeeded => !succeeded);
        var reservationRaceBalance = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, reservationRaceVariantId,
            reservationRaceWarehouse.Id, 100, default));
        Assert.Equal(1m, reservationRaceBalance.OnHandBaseQuantity);
        Assert.Equal(1m, reservationRaceBalance.ReservedBaseQuantity);
        var adjustment = await repository.AdjustAsync(tenant, actorId, entityId,
            new AdjustStockRequest(countVariantId, countWarehouse.Id, null, countUnitId, 2m,
                AdjustmentDirection.Decrease, AdjustmentReason.Damage, today, today, $"inventory-pg-adjust-{suffix}"),
            Guid.CreateVersion7(), null, default);
        Assert.Single(adjustment.MovementIds);
        Assert.Equal(94m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, countVariantId,
            countWarehouse.Id, 100, default)).OnHandBaseQuantity);
        Assert.Equal(1L, await CountOutboxAsync(dataSource, tenantId, adjustment.OperationId, "StockAdjustedV1"));
        var adjustmentReversalRequest = new ReverseInventoryOperationRequest(adjustment.OperationId, today, today, $"inventory-pg-reverse-adjust-{suffix}");
        var adjustmentReversal = await repository.ReverseOperationAsync(tenant, actorId, entityId,
            adjustmentReversalRequest, Guid.CreateVersion7(), null, default);
        Assert.False(adjustmentReversal.IdempotentReplay);
        Assert.Equal(96m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, countVariantId,
            countWarehouse.Id, 100, default)).OnHandBaseQuantity);
        Assert.True((await repository.ReverseOperationAsync(tenant, actorId, entityId, adjustmentReversalRequest,
            Guid.CreateVersion7(), null, default)).IdempotentReplay);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReverseOperationAsync(tenant, actorId, entityId,
            adjustmentReversalRequest with { IdempotencyKey = $"inventory-pg-second-adjust-reversal-{suffix}" },
            Guid.CreateVersion7(), null, default));

        var reversalWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"REV-{suffix[..8]}", "مخزن اختبار العكس", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var receiptToReverse = await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(countVariantId, reversalWarehouse.Id, null, countUnitId, 5m, today, today,
                $"inventory-pg-reversible-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var issueToReverse = await repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(countVariantId, reversalWarehouse.Id, null, countUnitId, 2m, today, today,
                $"inventory-pg-reversible-issue-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        await repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(issueToReverse.OperationId, today, today, $"inventory-pg-reverse-issue-{suffix}"),
            Guid.CreateVersion7(), null, default);
        Assert.Equal(5m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, countVariantId,
            reversalWarehouse.Id, 100, default)).OnHandBaseQuantity);
        await repository.ReverseOperationAsync(tenant, actorId, entityId,
            new ReverseInventoryOperationRequest(receiptToReverse.OperationId, today, today, $"inventory-pg-reverse-receipt-{suffix}"),
            Guid.CreateVersion7(), null, default);
        Assert.Empty(await repository.GetBalancesAsync(tenant, entityId, countVariantId, reversalWarehouse.Id, 100, default));

        var expiryProduct = await new ProductService(new ProductRepository(coordinator, dataSource)).CreateAsync(tenant, actorId,
            Guid.CreateVersion7(), new CreateProductRequest($"Reservation expiry {suffix[..8]}", ProductNature.Goods,
                $"EXP-{suffix[..12]}", $"انتهاء الحجز {suffix[..8]}", $"Reservation expiry {suffix[..8]}", null, null, countUnitId),
            Guid.CreateVersion7(), null, default);
        var expiryVariantId = expiryProduct.DefaultVariantId;
        await repository.SaveProfileAsync(tenant, actorId, entityId,
            new CreateInventoryProfileRequest(expiryVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Advisory),
            Guid.CreateVersion7(), default);
        var expiryWarehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"EXP-{suffix[..8]}", "مخزن انتهاء الحجز", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var expiryOperationalDate = today.AddDays(1);
        var expiryUnitId = await FindBaseUomAsync(dataSource, tenantId, expiryVariantId);
        await repository.OpenAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(expiryVariantId, expiryWarehouse.Id, null, expiryUnitId, 3m, expiryOperationalDate, expiryOperationalDate,
                $"inventory-pg-expiry-opening-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var cancelledReservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(expiryVariantId, expiryWarehouse.Id, null, 1m, "inventory", Guid.CreateVersion7(),
                Guid.CreateVersion7(), $"inventory-pg-cancel-reservation-{suffix}"), Guid.CreateVersion7(), default);
        await repository.CancelReservationAsync(tenant, actorId, entityId, cancelledReservation.ReservationId, Guid.CreateVersion7(), default);
        await repository.CancelReservationAsync(tenant, actorId, entityId, cancelledReservation.ReservationId, Guid.CreateVersion7(), default);
        Assert.Equal("Cancelled", await GetReservationStatusAsync(dataSource, tenantId, cancelledReservation.ReservationId));
        var expiryReservation = await repository.ReserveAsync(tenant, actorId, entityId,
            new ReserveStockRequest(expiryVariantId, expiryWarehouse.Id, null, 1m, "inventory", Guid.CreateVersion7(),
                Guid.CreateVersion7(), $"inventory-pg-expiring-reservation-{suffix}", DateTimeOffset.UtcNow.AddMinutes(5)),
            Guid.CreateVersion7(), default);
        var expiryService = new InventoryService(repository);
        var expiryAsOf = DateTimeOffset.UtcNow.AddMinutes(10);
        var expiryRuns = await Task.WhenAll(
            expiryService.ExpireDueReservationsAsync(cancellationToken: default, asOf: expiryAsOf),
            expiryService.ExpireDueReservationsAsync(cancellationToken: default, asOf: expiryAsOf));
        Assert.True(expiryRuns.Sum() >= 1);
        Assert.Equal("Expired", await GetReservationStatusAsync(dataSource, tenantId, expiryReservation.ReservationId));
        Assert.Equal(1L, await CountReservationEventsAsync(dataSource, tenantId, expiryReservation.ReservationId, "Expired"));
        Assert.Equal(0, await expiryService.ExpireDueReservationsAsync(cancellationToken: default, asOf: expiryAsOf));
        var expiryBalance = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, expiryVariantId, expiryWarehouse.Id, 100, default));
        Assert.Equal(3m, expiryBalance.OnHandBaseQuantity);
        Assert.Equal(0m, expiryBalance.ReservedBaseQuantity);

        Assert.False(countWarehouse.PutawayEnabled);
        Assert.Null(await repository.SuggestPutawayAsync(tenant, entityId, countVariantId, countWarehouse.Id, default));
        countWarehouse = await repository.ConfigureWarehousePutawayAsync(tenant, actorId, entityId, countWarehouse.Id,
            new ConfigureWarehousePutawayRequest(true, countWarehouse.Version), Guid.CreateVersion7(), default);
        Assert.True(countWarehouse.PutawayEnabled);
        var enabledPutawayVersion = countWarehouse.Version;
        await Assert.ThrowsAsync<InventoryException>(() => repository.ConfigureWarehousePutawayAsync(tenant, actorId, entityId,
            countWarehouse.Id, new ConfigureWarehousePutawayRequest(false, enabledPutawayVersion - 1), Guid.CreateVersion7(), default));
        Assert.Equal(enabledPutawayVersion, Assert.Single(await repository.ListWarehousesAsync(tenant, entityId, default), item => item.Id == countWarehouse.Id).Version);
        var putaway = await repository.SuggestPutawayAsync(tenant, entityId, countVariantId, countWarehouse.Id, default);
        Assert.Equal(countWarehouse.DefaultLocationId, putaway?.LocationId);
        countWarehouse = await repository.ConfigureWarehousePutawayAsync(tenant, actorId, entityId, countWarehouse.Id,
            new ConfigureWarehousePutawayRequest(false, countWarehouse.Version), Guid.CreateVersion7(), default);
        Assert.False(countWarehouse.PutawayEnabled);
        Assert.Null(await repository.SuggestPutawayAsync(tenant, entityId, countVariantId, countWarehouse.Id, default));
        Assert.False(countWarehouse.PickingEnabled);
        Assert.Empty(await repository.SuggestPickingAsync(tenant, entityId, countVariantId, countWarehouse.Id, 10, default));
        countWarehouse = await repository.ConfigureWarehousePickingAsync(tenant, actorId, entityId, countWarehouse.Id,
            new ConfigureWarehousePickingRequest(true, countWarehouse.Version), Guid.CreateVersion7(), default);
        Assert.True(countWarehouse.PickingEnabled);
        var pickSuggestions = await repository.SuggestPickingAsync(tenant, entityId, countVariantId, countWarehouse.Id, 10, default);
        var pick = Assert.Single(pickSuggestions);
        Assert.Equal(countWarehouse.DefaultLocationId, pick.LocationId);
        Assert.Equal(96m, pick.AvailableQuantity);
        Assert.Equal(96m, Assert.Single(await repository.GetBalancesAsync(tenant, entityId, countVariantId,
            countWarehouse.Id, 100, default)).OnHandBaseQuantity);
        countWarehouse = await repository.ConfigureWarehousePickingAsync(tenant, actorId, entityId, countWarehouse.Id,
            new ConfigureWarehousePickingRequest(false, countWarehouse.Version), Guid.CreateVersion7(), default);
        Assert.False(countWarehouse.PickingEnabled);
        Assert.Empty(await repository.SuggestPickingAsync(tenant, entityId, countVariantId, countWarehouse.Id, 10, default));
        var directIssue = await repository.IssueAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(countVariantId, countWarehouse.Id, countWarehouse.DefaultLocationId, countUnitId,
                1m, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow),
                $"inventory-pg-direct-issue-picking-disabled-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        Assert.Equal("Confirmed", directIssue.Status);
    }

    [Fact]
    public async Task PhysicalCountSnapshotCreatesUniqueLinesForEveryBalance()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantA = Stable($"{tenantId:D}:variant:0001:default");
        var variantB = Stable($"{tenantId:D}:variant:0007:default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"MC-{suffix[..8]}", "Multi-line count regression", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        foreach (var variantId in new[] { variantA, variantB })
        {
            if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
                await repository.SaveProfileAsync(tenant, actor, entityId,
                    new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                        ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, warehouse.Id, ReservationMode.Disabled),
                    Guid.CreateVersion7(), default);
        }
        var unitA = await FindBaseUomAsync(dataSource, tenantId, variantA);
        var unitB = await FindBaseUomAsync(dataSource, tenantId, variantB);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantA, warehouse.Id, null, unitA, 2m, today, today, $"inventory-count-a-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        await repository.OpenAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantB, warehouse.Id, null, unitB, 3m, today, today, $"inventory-count-b-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var count = await repository.CreatePhysicalCountAsync(tenant, actor, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Full"), Guid.CreateVersion7(), default);
        var lines = await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, 100, default);
        Assert.Equal(2, lines.Count);
        Assert.Equal(2, lines.Select(line => line.Id).Distinct().Count());
        Assert.Equal(new[] { variantA, variantB }.OrderBy(id => id), lines.Select(line => line.ProductVariantId).OrderBy(id => id));
    }

    [Fact]
    public async Task PhysicalCountLocationScopeCapturesOnlyTheSelectedLocation()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var sourceWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-main");
        var destinationWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var sourceLocationId = Stable($"{tenantId:D}:inventory:location-main-default");
        var destinationLocationId = Stable($"{tenantId:D}:inventory:location-structured-default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var warehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"CS-{suffix[..8]}", "Scoped count warehouse", LocationTrackingMode.Locations, null), Guid.CreateVersion7(), default);
        var source = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"COUNT-A-{suffix[..8]}", "Count scope A", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        var outsideScope = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"COUNT-B-{suffix[..8]}", "Count scope B", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, source.Id, unitId, 4m, today, today,
                $"inventory-scoped-count-a-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, outsideScope.Id, unitId, 7m, today, today,
                $"inventory-scoped-count-b-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);

        var count = await repository.CreatePhysicalCountAsync(tenant, actor, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Cycle", source.Id), Guid.CreateVersion7(), default);
        Assert.Equal(source.Id, count.LocationScopeId);
        var lines = await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, 100, default);
        var line = Assert.Single(lines);
        Assert.Equal(source.Id, line.LocationId);
        Assert.Equal(4m, line.Expected);

        var page = await repository.GetPhysicalCountsAsync(tenant, entityId, warehouse.Id, null, 1, 25, default);
        Assert.Equal("Count scope A", Assert.Single(page.Items).LocationScopeName);
    }

    [Fact]
    public async Task PhysicalCountScanResolvesAcrossTheSessionAndRejectsAmbiguousMatches()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0002:default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var service = new InventoryService(repository, ledger, ledger, catalog, TimeProvider.System);
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"SCN-{suffix[..8]}", "Session scan warehouse", LocationTrackingMode.Locations, null), Guid.CreateVersion7(), default);
        var first = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"SCAN-A-{suffix[..8]}", "Scan location A", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        var second = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"SCAN-B-{suffix[..8]}", "Scan location B", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"SCAN-C-{suffix[..8]}", "Scan code collision", "Bin", "EG-1-0002", true, true, true), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var lot = await repository.CreateLotAsync(tenant, actor, entityId,
            new CreateLotRequest(variantId, $"SCN-{suffix}", today.AddDays(-1), today.AddDays(365), "session-scan"), Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, first.Id, unitId, 2m, today, today, $"inventory-scan-a-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, second.Id, unitId, 3m, today, today, $"inventory-scan-b-{suffix}", "inventory", null, LotId: lot.Id, UnitCost: 1m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, default);

        var crossTypeAmbiguity = await Assert.ThrowsAsync<InventoryException>(() => service.ResolveScanAsync(tenantId, entityId, "EG-1-0002", default));
        Assert.Equal("inventory.scan_ambiguous", crossTypeAmbiguity.Code);

        var fullCount = await repository.CreatePhysicalCountAsync(tenant, actor, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Full"), Guid.CreateVersion7(), default);
        var ambiguous = await Assert.ThrowsAsync<InventoryException>(() => service.ScanPhysicalCountAsync(tenant, actor, entityId,
            fullCount.Id, new EnterPhysicalCountScanRequest("EG-1-0002", $"scan-ambiguous-{suffix}"), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.scan_ambiguous", ambiguous.Code);

        var scopedCount = await repository.CreatePhysicalCountAsync(tenant, actor, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Cycle", first.Id), Guid.CreateVersion7(), default);
        var scanned = await service.ScanPhysicalCountAsync(tenant, actor, entityId, scopedCount.Id,
            new EnterPhysicalCountScanRequest(lot.Reference, $"scan-replay-{suffix}"), Guid.CreateVersion7(), default);
        Assert.Equal(1, scanned.Summary.CountedLines);
        Assert.Equal(first.Id, Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, scopedCount.Id, 100, default)).LocationId);
        var replay = await service.ScanPhysicalCountAsync(tenant, actor, entityId, scopedCount.Id,
            new EnterPhysicalCountScanRequest(lot.Reference, $"scan-replay-{suffix}"), Guid.CreateVersion7(), default);
        Assert.Equal(scanned.LineId, replay.LineId);
        Assert.Equal(1, replay.Summary.CountedLines);
        var changedPayload = await Assert.ThrowsAsync<InventoryException>(() => service.ScanPhysicalCountAsync(tenant, actor, entityId, scopedCount.Id,
            new EnterPhysicalCountScanRequest(lot.Reference, $"scan-replay-{suffix}", 2m), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.idempotency_conflict", changedPayload.Code);
    }

    [Fact]
    public async Task ReadPathsDoNotExpireReservationsOrWriteOutbox()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var warehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouseId, null, unitId, 2m, today, today,
                $"inventory-read-no-write-seed-{Guid.NewGuid():N}", "inventory", null), Guid.CreateVersion7(), null, default);
        var before = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        var reservation = await repository.ReserveAsync(tenant, actor, entityId,
            new ReserveStockRequest(variantId, warehouseId, null, 1m, "inventory", Guid.CreateVersion7(), Guid.CreateVersion7(), $"inventory-read-no-write-{Guid.NewGuid():N}", DateTimeOffset.UtcNow.AddMinutes(-1)), Guid.CreateVersion7(), default);
        var statusBefore = await GetReservationStatusAsync(dataSource, tenantId, reservation.ReservationId);
        var afterReservation = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await repository.GetBalancesAsync(tenant, entityId, variantId, warehouseId, 100, default);
        await repository.GetBatchAvailabilityAsync(tenant,
            new InventoryAvailabilityRequest(variantId, entityId, WarehouseIds: [warehouseId], IncludeReservations: true), default);
        await repository.SuggestPickingAsync(tenant, entityId, variantId, warehouseId, 10, default);
        var summary = await repository.GetBalanceSummaryAsync(tenant, entityId, warehouseId, default);
        var lots = await repository.ListLotsAsync(tenant, entityId, 500, default);
        var serials = await repository.ListSerialsAsync(tenant, entityId, 500, default);
        var transfers = await repository.ListTransfersAsync(tenant, entityId, 500, default);
        var reservations = await repository.ListReservationsAsync(tenant, entityId, 500, default);
        var adjustments = await repository.ListAdjustmentRequestsAsync(tenant, entityId, 500, default);
        Assert.True(summary.PositionCount >= 1);
        var firstBalancePage = await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouseId, null, 1, default);
        Assert.InRange(firstBalancePage.Items.Count, 0, 1);
        if (firstBalancePage.HasMore)
        {
            Assert.False(string.IsNullOrWhiteSpace(firstBalancePage.NextCursor));
            var secondBalancePage = await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouseId, firstBalancePage.NextCursor, 1, default);
            Assert.DoesNotContain(secondBalancePage.Items, item => firstBalancePage.Items.Any(first =>
                first.ProductVariantId == item.ProductVariantId && first.WarehouseId == item.WarehouseId && first.LocationId == item.LocationId
                && first.StockStatus == item.StockStatus && first.LotId == item.LotId && first.SerialId == item.SerialId));
        }
        Assert.True(summary.VariantCount >= 1);
        Assert.True(lots.Count <= 500);
        Assert.True(serials.Count <= 500);
        Assert.True(transfers.Count <= 500);
        Assert.True(reservations.Count <= 500);
        Assert.True(adjustments.Count <= 500);
        Assert.Equal(statusBefore, await GetReservationStatusAsync(dataSource, tenantId, reservation.ReservationId));
        var after = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.True(afterReservation.Outbox >= before.Outbox + 1);
        Assert.Equal(afterReservation.Outbox, after.Outbox);
    }

    [Fact]
    public async Task ConcurrentBalanceHistoryReadsRemainConsistentDuringReceiptsAndIssuesWithoutReadSideEffects()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0008:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.CreateVersion7().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled), Guid.CreateVersion7(), default);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"CR-{suffix[..8]}", "Concurrent read and issue", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        await repository.ReceiveAsync(tenant, actorId, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, warehouse.DefaultLocationId, unitId, 20m, today, today,
                $"concurrent-read-opening-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);
        var beforeConcurrentWork = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        using var release = new ManualResetEventSlim(false);
        var issueTasks = Enumerable.Range(0, 6).Select(index => Task.Run(async () =>
        {
            release.Wait();
            return await repository.IssueAsync(tenant, actorId, entityId,
                new ConfirmStockMovementRequest(variantId, warehouse.Id, warehouse.DefaultLocationId, unitId, 1m, today, today,
                    $"concurrent-read-issue-{suffix}-{index}", "inventory", null), Guid.CreateVersion7(), null, default);
        })).ToArray();
        var receiptTasks = Enumerable.Range(0, 2).Select(index => Task.Run(async () =>
        {
            release.Wait();
            return await repository.ReceiveAsync(tenant, actorId, entityId,
                new ConfirmStockMovementRequest(variantId, warehouse.Id, warehouse.DefaultLocationId, unitId, 1m, today, today,
                    $"concurrent-read-receipt-{suffix}-{index}", "inventory", null), Guid.CreateVersion7(), null, default);
        })).ToArray();
        var readTasks = Enumerable.Range(0, 12).Select(_ => Task.Run(async () =>
        {
            release.Wait();
            var balances = await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 20, default);
            var summary = await repository.GetBalanceSummaryAsync(tenant, entityId, warehouse.Id, default);
            var history = await repository.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
                warehouse.DefaultLocationId, null, null, null, null, null, null, 20, default);
            var balance = Assert.Single(balances);
            Assert.InRange(balance.OnHandBaseQuantity, 14m, 22m);
            Assert.Equal(balance.OnHandBaseQuantity, balance.AvailableBaseQuantity);
            Assert.True(summary.PositionCount >= 1);
            Assert.InRange(history.Items.Count, 1, 9);
        })).ToArray();
        release.Set();
        var issues = await Task.WhenAll(issueTasks);
        var receipts = await Task.WhenAll(receiptTasks);
        await Task.WhenAll(readTasks);
        Assert.Equal(6, issues.Length);
        Assert.Equal(6, issues.SelectMany(result => result.MovementIds).Distinct().Count());
        Assert.Equal(2, receipts.Length);
        Assert.Equal(2, receipts.Select(result => result.OperationId).Distinct().Count());
        var finalBalance = Assert.Single(await repository.GetBalancesAsync(tenant, entityId, variantId, warehouse.Id, 20, default));
        Assert.Equal(16m, finalBalance.OnHandBaseQuantity);
        Assert.Equal(16m, finalBalance.AvailableBaseQuantity);
        var afterConcurrentWork = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        Assert.Equal(beforeConcurrentWork.Operations + 8, afterConcurrentWork.Operations);
        Assert.Equal(beforeConcurrentWork.Movements + 8, afterConcurrentWork.Movements);
        Assert.Equal(beforeConcurrentWork.Outbox + 8, afterConcurrentWork.Outbox);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouse.Id, null, 10, default);
            await repository.GetMovementHistoryAsync(tenant, entityId, variantId, warehouse.Id,
                warehouse.DefaultLocationId, null, null, null, null, null, null, 20, default);
        }));
        Assert.Equal(afterConcurrentWork, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
    }

    [Fact]
    public async Task MultiVariantAvailabilityPagesPreserveCoverageAndAggregateEachVariantOnce()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.CreateVersion7().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"AVB-{suffix[..8]}", "Batched availability", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var requestedVariants = Enumerable.Range(8, 4)
            .Select(index => Stable($"{tenantId:D}:variant:{index:0000}:default")).ToArray();
        var catalogUnits = await catalog.GetAllowedUomsBatchAsync(tenant, requestedVariants, TimeProvider.System.GetUtcNow(), entityId, default);
        var expectedBaseUnits = requestedVariants.ToDictionary(variantId => variantId,
            variantId => catalogUnits[variantId].Single(unit => unit.IsBase).UnitCode);

        foreach (var productVariantId in requestedVariants.Take(3))
        {
            if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, productVariantId))
                await repository.SaveProfileAsync(tenant, actorId, entityId,
                    new CreateInventoryProfileRequest(productVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                        ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled), Guid.CreateVersion7(), default);
            var unitId = await FindBaseUomAsync(dataSource, tenantId, productVariantId);
            await repository.ReceiveAsync(tenant, actorId, entityId,
                new ConfirmStockMovementRequest(productVariantId, warehouse.Id, warehouse.DefaultLocationId, unitId, 1m,
                    today, today, $"availability-batch-{suffix}-{productVariantId:N}", "inventory", null), Guid.CreateVersion7(), null, default);
        }

        var firstPage = await repository.GetBatchAvailabilityPageAsync(tenant,
            new InventoryAvailabilityBatchRequest(requestedVariants, entityId, WarehouseIds: [warehouse.Id],
                IncludeReservations: true, PageSize: 2), default);
        Assert.Equal(requestedVariants.Order(), firstPage.CoveredProductVariantIds.Order());
        Assert.Equal(2, firstPage.Items.Count);
        Assert.True(firstPage.HasMore);
        Assert.False(string.IsNullOrWhiteSpace(firstPage.NextCursor));

        var secondPage = await repository.GetBatchAvailabilityPageAsync(tenant,
            new InventoryAvailabilityBatchRequest(requestedVariants, entityId, WarehouseIds: [warehouse.Id],
                IncludeReservations: true, Cursor: firstPage.NextCursor, PageSize: 2), default);
        Assert.Equal(requestedVariants.Order(), secondPage.CoveredProductVariantIds.Order());
        Assert.Single(secondPage.Items);
        Assert.False(secondPage.HasMore);
        Assert.Null(secondPage.NextCursor);

        var rows = firstPage.Items.Concat(secondPage.Items).ToArray();
        Assert.Equal(3, rows.Select(row => row.ProductVariantId).Distinct().Count());
        Assert.All(rows, row => Assert.Equal(1m, row.OnHand));
        Assert.All(rows, row => Assert.Equal(expectedBaseUnits[row.ProductVariantId], row.BaseUnitCode));
        Assert.DoesNotContain(rows, row => row.ProductVariantId == requestedVariants[3]);

        var salesAvailability = await new SalesInventoryCapabilities(new InventoryService(repository))
            .GetAvailabilityAsync(tenantId, new SalesInventoryAvailabilityRequest(entityId, requestedVariants,
                warehouse.Id, IncludeReservations: true), default);
        Assert.Equal(3, salesAvailability.Count);
        Assert.Equal(requestedVariants.Take(3).Order(), salesAvailability.Select(row => row.ProductVariantId).Order());
        Assert.All(salesAvailability, row => Assert.Equal(1m, row.OnHand));
        Assert.All(salesAvailability, row => Assert.Equal(expectedBaseUnits[row.ProductVariantId], row.BaseUnitCode));
    }

    [Fact]
    public async Task SameWarehouseDistinctLocationsAreValidTransferPositions()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var warehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"TR-{suffix[..8]}", "Transfer locations", LocationTrackingMode.Locations, null), Guid.CreateVersion7(), default);
        var source = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"SRC-{suffix[..8]}", "Source", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        var destination = await repository.CreateLocationAsync(tenant, actor, entityId,
            new CreateLocationRequest(warehouse.Id, null, $"DST-{suffix[..8]}", "Destination", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, warehouse.Id, source.Id, unitId, 4m, today, today,
                $"inventory-same-warehouse-receipt-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);

        var transfer = await repository.CreateTransferAsync(tenant, actor, entityId,
            new CreateTransferRequest(variantId, warehouse.Id, source.Id, warehouse.Id, destination.Id, unitId, 2m,
                TransferMode.Instant.ToString(), $"inventory-same-warehouse-transfer-{suffix}", today, today), Guid.CreateVersion7(), default);
        Assert.Equal("Draft", transfer.Status);

        await Assert.ThrowsAsync<InventoryException>(() => repository.CreateTransferAsync(tenant, actor, entityId,
            new CreateTransferRequest(variantId, warehouse.Id, source.Id, warehouse.Id, source.Id, unitId, 1m,
                TransferMode.Instant.ToString(), $"inventory-same-location-transfer-{suffix}", today, today), Guid.CreateVersion7(), default));
    }

    [Fact]
    public async Task InstantAndInTransitTransfersConserveStockAndAreReplaySafe()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var sourceWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-main");
        var destinationWarehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var sourceLocationId = Stable($"{tenantId:D}:inventory:location-main-default");
        var destinationLocationId = Stable($"{tenantId:D}:inventory:location-structured-default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var suffix = Guid.CreateVersion7().ToString("N");
        var instantKey = $"inventory-instant-transfer-{suffix}";
        var transitKey = $"inventory-transit-transfer-{suffix}";

        // Keep this invariant independent from the mutable Development Seed
        // balance. Other acceptance cases legitimately consume the same seeded
        // SKU, so the transfer conservation oracle must create its own stock
        // before taking the before-snapshot.
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, sourceWarehouseId, sourceLocationId, unitId, 10m,
                today, today, $"inventory-transfer-fixture-{suffix}", "inventory", null),
            Guid.CreateVersion7(), null, default);

        var before = await repository.GetBalancesAsync(tenant, entityId, variantId, null, 500, default);
        var sourceBefore = Assert.Single(before, item => item.WarehouseId == sourceWarehouseId && item.StockStatus == "Available").OnHandBaseQuantity;
        var destinationBefore = before.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus == "Available").Sum(item => item.OnHandBaseQuantity);
        var inTransitBefore = before.Where(item => item.StockStatus == "InTransit").Sum(item => item.OnHandBaseQuantity);

        var instant = await repository.CreateTransferAsync(tenant, actor, entityId,
            new CreateTransferRequest(variantId, sourceWarehouseId, sourceLocationId, destinationWarehouseId, destinationLocationId, unitId, 2m,
                TransferMode.Instant.ToString(), instantKey, today, today), Guid.CreateVersion7(), default);
        var instantApplied = await repository.ShipTransferAsync(tenant, actor, entityId, instant.TransferId, Guid.CreateVersion7(), null, default);
        Assert.Equal("Received", instantApplied.Status);
        var instantReplay = await repository.ShipTransferAsync(tenant, actor, entityId, instant.TransferId, Guid.CreateVersion7(), null, default);
        Assert.True(instantReplay.IdempotentReplay);
        await Assert.ThrowsAsync<InventoryException>(() => repository.CreateTransferAsync(tenant, actor, entityId,
            new CreateTransferRequest(variantId, sourceWarehouseId, sourceLocationId, destinationWarehouseId, destinationLocationId, unitId, 3m,
                TransferMode.Instant.ToString(), instantKey, today, today), Guid.CreateVersion7(), default));

        var transit = await repository.CreateTransferAsync(tenant, actor, entityId,
            new CreateTransferRequest(variantId, sourceWarehouseId, sourceLocationId, destinationWarehouseId, destinationLocationId, unitId, 4m,
                TransferMode.InTransit.ToString(), transitKey, today, today), Guid.CreateVersion7(), default);
        Assert.Equal("Shipped", (await repository.ShipTransferAsync(tenant, actor, entityId, transit.TransferId, Guid.CreateVersion7(), null, default)).Status);
        var partial = await repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(1m, $"{transitKey}:receipt-1", today, today, StockStatus.Damaged), Guid.CreateVersion7(), null, default);
        Assert.Equal("PartiallyReceived", partial.Status);
        var afterShortReceipt = await repository.GetBalancesAsync(tenant, entityId, variantId, null, 500, default);
        Assert.Equal(inTransitBefore + 3m, afterShortReceipt.Where(item => item.StockStatus == "InTransit").Sum(item => item.OnHandBaseQuantity));
        Assert.Equal(destinationBefore + 2m, afterShortReceipt.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus == "Available").Sum(item => item.OnHandBaseQuantity));
        Assert.Equal(1m, afterShortReceipt.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus == "Damaged").Sum(item => item.OnHandBaseQuantity));
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(1m, $"{transitKey}:receipt-1", today, today, StockStatus.Available), Guid.CreateVersion7(), null, default));
        var beforeExcessReceipt = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(4m, $"{transitKey}:shortage-overreceipt", today, today), Guid.CreateVersion7(), null, default));
        Assert.Equal(beforeExcessReceipt, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        Assert.Equal(inTransitBefore + 3m, (await repository.GetBalancesAsync(tenant, entityId, variantId, null, 500, default))
            .Where(item => item.StockStatus == "InTransit").Sum(item => item.OnHandBaseQuantity));
        var final = await repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(3m, $"{transitKey}:receipt-2", today, today), Guid.CreateVersion7(), null, default);
        Assert.Equal("Received", final.Status);
        var finalReplay = await repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(3m, $"{transitKey}:receipt-2", today, today), Guid.CreateVersion7(), null, default);
        Assert.True(finalReplay.IdempotentReplay);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveTransferAsync(tenant, actor, entityId, transit.TransferId,
            new ReceiveTransferRequest(2m, $"{transitKey}:receipt-2", today, today), Guid.CreateVersion7(), null, default));

        var after = await repository.GetBalancesAsync(tenant, entityId, variantId, null, 500, default);
        var sourceAfter = Assert.Single(after, item => item.WarehouseId == sourceWarehouseId && item.StockStatus == "Available").OnHandBaseQuantity;
        var destinationAfter = after.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus == "Available").Sum(item => item.OnHandBaseQuantity);
        Assert.Equal(sourceBefore - 6m, sourceAfter);
        Assert.Equal(destinationBefore + 5m, destinationAfter);
        Assert.Equal(1m, after.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus == "Damaged").Sum(item => item.OnHandBaseQuantity));
        Assert.Equal(6m, after.Where(item => item.WarehouseId == destinationWarehouseId && item.StockStatus is "Available" or "Damaged").Sum(item => item.OnHandBaseQuantity) - destinationBefore);
        Assert.Equal(inTransitBefore, after.Where(item => item.StockStatus == "InTransit").Sum(item => item.OnHandBaseQuantity));
    }

    [Fact]
    public async Task MultiLineTransferDocumentHasStableLinesAndRecoverableShipping()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0001:default");
        var actor = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var key = $"inventory-transfer-document-{Guid.NewGuid():N}";
        var sourceWarehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"DOC-SRC-{Guid.NewGuid():N}"[..16], "Document source", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        var destinationWarehouse = await repository.CreateWarehouseAsync(tenant, actor, entityId,
            new CreateWarehouseRequest($"DOC-DST-{Guid.NewGuid():N}"[..16], "Document destination", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        await repository.ReceiveAsync(tenant, actor, entityId,
            new ConfirmStockMovementRequest(variantId, sourceWarehouse.Id, sourceWarehouse.DefaultLocationId, unitId, 20m,
                today, today, $"inventory-transfer-document-receipt-{Guid.NewGuid():N}", "inventory", null), Guid.CreateVersion7(), null, default);
        var request = new CreateTransferDocumentRequest(sourceWarehouse.Id, sourceWarehouse.DefaultLocationId, destinationWarehouse.Id, destinationWarehouse.DefaultLocationId,
            TransferMode.InTransit.ToString(), key, today, today,
            Enumerable.Range(0, 20).Select(_ => new TransferDocumentLineRequest(variantId, unitId, 1m)).ToArray());

        var created = await repository.CreateTransferDocumentAsync(tenant, actor, entityId, request, Guid.CreateVersion7(), default);
        Assert.Equal("Draft", created.Status);
        Assert.Equal(20, created.Lines.Count);
        Assert.Equal(20, created.Lines.Select(line => line.LineNumber).Distinct().Count());
        var replay = await repository.CreateTransferDocumentAsync(tenant, actor, entityId, request, Guid.CreateVersion7(), default);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(created.Id, replay.Id);
        await Assert.ThrowsAsync<InventoryException>(() => repository.CreateTransferDocumentAsync(tenant, actor, entityId,
            request with { Lines = [request.Lines[0] with { EnteredQuantity = 2m }, .. request.Lines.Skip(1)] }, Guid.CreateVersion7(), default));

        var shipped = await repository.ShipTransferDocumentAsync(tenant, actor, entityId, created.Id, Guid.CreateVersion7(), null, default);
        Assert.Equal("Shipped", shipped.Status);
        Assert.All(shipped.Lines, line => Assert.Equal("Shipped", line.Status));
        var firstLine = shipped.Lines[0];
        var partial = await repository.ReceiveTransferDocumentLineAsync(tenant, actor, entityId, created.Id, firstLine.Id,
            new ReceiveTransferRequest(0.5m, $"{key}:line-1-partial", today, today), Guid.CreateVersion7(), null, default);
        Assert.Equal("PartiallyReceived", partial.Status);
        Assert.Equal("PartiallyReceived", partial.Lines[0].Status);
        Assert.Equal(0.5m, partial.Lines[0].ReceivedQuantity);
        var completed = await repository.ReceiveTransferDocumentLineAsync(tenant, actor, entityId, created.Id, firstLine.Id,
            new ReceiveTransferRequest(0.5m, $"{key}:line-1-final", today, today), Guid.CreateVersion7(), null, default);
        Assert.Equal("PartiallyReceived", completed.Status);
        Assert.Equal("Received", completed.Lines[0].Status);
        var final = completed;
        foreach (var line in completed.Lines.Skip(1))
            final = await repository.ReceiveTransferDocumentLineAsync(tenant, actor, entityId, created.Id, line.Id,
                new ReceiveTransferRequest(line.RequestedQuantity, $"{key}:line-{line.LineNumber}", today, today), Guid.CreateVersion7(), null, default);
        Assert.Equal("Received", final.Status);
        Assert.All(final.Lines, line => Assert.Equal("Received", line.Status));
        Assert.All(final.Lines, line => Assert.Equal(line.RequestedQuantity, line.ReceivedQuantity));
        var persisted = await repository.GetTransferDocumentAsync(tenant, entityId, created.Id, default);
        Assert.Equal(final.Lines.Select(line => line.TransferId), persisted.Lines.Select(line => line.TransferId));
    }

    [Fact]
    public async Task PurchaseReceiptBatchIsAtomicAndReplaySafe()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var productVariantId = Stable($"{tenantId:D}:variant:0001:default");
        var warehouseId = Stable($"{tenantId:D}:inventory:warehouse-structured");
        var locationId = Stable($"{tenantId:D}:inventory:location-bin-a-01");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var unitId = await FindBaseUomAsync(dataSource, tenantId, productVariantId);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledgerRepository = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledgerRepository));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var before = (await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 500, default))
            .Where(row => row.LocationId == locationId && row.StockStatus == StockStatus.Available.ToString())
            .Sum(row => row.OnHandBaseQuantity);
        var invalidBatch = new[]
        {
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 2m, today, today,
                $"purchasing-batch-invalid-{suffix}:1", "purchasing", Guid.CreateVersion7()),
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, Guid.Empty, 3m, today, today,
                $"purchasing-batch-invalid-{suffix}:2", "purchasing", Guid.CreateVersion7()),
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 4m, today, today,
                $"purchasing-batch-invalid-{suffix}:3", "purchasing", Guid.CreateVersion7())
        };
        var effectsBeforeRejectedBatch = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
        await Assert.ThrowsAsync<InventoryException>(() => repository.ReceiveBatchAsync(tenant, actorId, entityId,
            invalidBatch, Guid.CreateVersion7(), default));
        Assert.Equal(effectsBeforeRejectedBatch, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
        var afterRollback = (await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 500, default))
            .Where(row => row.LocationId == locationId && row.StockStatus == StockStatus.Available.ToString())
            .Sum(row => row.OnHandBaseQuantity);
        Assert.Equal(before, afterRollback);

        var validBatch = new[]
        {
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 2m, today, today,
                $"purchasing-batch-valid-{suffix}:1", "purchasing", Guid.CreateVersion7()),
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 3m, today, today,
                $"purchasing-batch-valid-{suffix}:2", "purchasing", Guid.CreateVersion7()),
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 4m, today, today,
                $"purchasing-batch-valid-{suffix}:3", "purchasing", Guid.CreateVersion7())
        };
        var committed = await repository.ReceiveBatchAsync(tenant, actorId, entityId, validBatch, Guid.CreateVersion7(), default);
        Assert.Equal(3, committed.Count);
        Assert.All(committed, result => Assert.False(result.IdempotentReplay));
        var afterCommit = (await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 500, default))
            .Where(row => row.LocationId == locationId && row.StockStatus == StockStatus.Available.ToString())
            .Sum(row => row.OnHandBaseQuantity);
        Assert.Equal(before + 9m, afterCommit);

        var replay = await repository.ReceiveBatchAsync(tenant, actorId, entityId, validBatch, Guid.CreateVersion7(), default);
        Assert.Equal(committed.Select(result => result.OperationId), replay.Select(result => result.OperationId));
        Assert.All(replay, result => Assert.True(result.IdempotentReplay));
        var afterReplay = (await repository.GetBalancesAsync(tenant, entityId, productVariantId, warehouseId, 500, default))
            .Where(row => row.LocationId == locationId && row.StockStatus == StockStatus.Available.ToString())
            .Sum(row => row.OnHandBaseQuantity);
        Assert.Equal(afterCommit, afterReplay);

        var service = new InventoryService(repository, ledgerRepository, ledgerRepository, catalog, TimeProvider.System);
        var returnOperationId = await service.ReceiveReturnAsync(tenantId, actorId,
            new Todir.Inventory.Contracts.InventoryReturnRequest(productVariantId, entityId, warehouseId, locationId,
                unitId, 1m, "sales", Guid.CreateVersion7(), Guid.CreateVersion7(), $"inventory-return-{suffix}", today, today), default);
        Assert.Equal("Return", await ReadOperationTypeAsync(dataSource, tenantId, entityId, returnOperationId));
    }

    [Fact]
    public async Task PhysicalCountBatchBlindAndApprovalControlsUseRealPostgres()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0007:default");
        var creatorId = Stable($"{tenantId:D}:identity:admin");
        var approverId = Stable($"{tenantId:D}:identity:count-approver");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, creatorId, entityId,
            new CreateWarehouseRequest($"CNT-{suffix[..8]}", "Physical count controls", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
            await repository.SaveProfileAsync(tenant, creatorId, entityId,
                new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, warehouse.Id, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);

        try
        {
            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.ApprovalRequired, true, null), Guid.CreateVersion7(), default);
            await repository.OpenAsync(tenant, creatorId, entityId,
                new ConfirmStockMovementRequest(variantId, warehouse.Id, null, unitId, 10m, today, today,
                    $"inventory-count-control-opening-{suffix}", "inventory", null), Guid.CreateVersion7(), null, default);

            var count = await repository.CreatePhysicalCountAsync(tenant, creatorId, entityId,
                new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
            var line = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, 100, default));
            var invalidBatch = await repository.EnterPhysicalCountLinesBatchAsync(tenant, creatorId, entityId, count.Id,
                new EnterCountLinesBatchRequest([new(line.Id, 8m), new(Guid.NewGuid(), 3m)]), Guid.CreateVersion7(), default);
            Assert.Single(invalidBatch.Errors, error => error.Code == "inventory.count_line_not_editable");
            Assert.Equal(0, invalidBatch.Summary.CountedLines);

            var entered = await repository.EnterPhysicalCountLinesBatchAsync(tenant, creatorId, entityId, count.Id,
                new EnterCountLinesBatchRequest([new(line.Id, 8m)]), Guid.CreateVersion7(), default);
            Assert.Empty(entered.Errors);
            Assert.Equal(1, entered.Summary.CountedLines);
            var beforeRejectedPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var rejected = await Assert.ThrowsAsync<InventoryException>(() => repository.PostPhysicalCountAsync(tenant, creatorId, entityId,
                count.Id, $"inventory-count-control-post-{suffix}", Guid.CreateVersion7(), null, default));
            Assert.Equal("inventory.count_approval_required", rejected.Code);
            Assert.Equal(beforeRejectedPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

            var submitted = await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId, count.Id, Guid.CreateVersion7(), default);
            Assert.Equal("PendingApproval", submitted.Status);
            var creatorApproval = await Assert.ThrowsAsync<InventoryException>(() => repository.ApprovePhysicalCountAsync(tenant, creatorId, entityId, count.Id, Guid.CreateVersion7(), default));
            Assert.Equal("inventory.count_creator_cannot_approve", creatorApproval.Code);
            var approved = await repository.ApprovePhysicalCountAsync(tenant, approverId, entityId, count.Id, Guid.CreateVersion7(), default);
            Assert.Equal("Approved", approved.Status);
            var posted = await repository.PostPhysicalCountAsync(tenant, approverId, entityId, count.Id,
                $"inventory-count-control-post-{suffix}", Guid.CreateVersion7(), null, default);
            Assert.Equal("Posted", posted.Status);
            Assert.Equal(-2m, posted.VarianceQuantity);
            Assert.Equal(1L, await CountPostedCountLinesAsync(dataSource, tenantId, entityId, count.Id));
            var afterPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var replay = await repository.PostPhysicalCountAsync(tenant, approverId, entityId, count.Id,
                $"inventory-count-control-post-{suffix}", Guid.CreateVersion7(), null, default);
            Assert.Equal("Posted", replay.Status);
            Assert.Equal(afterPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

            var blind = await repository.CreatePhysicalCountAsync(tenant, creatorId, entityId,
                new CreatePhysicalCountRequest(warehouse.Id, "Blind"), Guid.CreateVersion7(), default);
            var blindLine = Assert.Single((await repository.GetPhysicalCountLinesAsync(tenant, entityId, blind.Id, null, 1, 100, default, false)).Items);
            var counterId = Guid.CreateVersion7();
            await repository.EnterPhysicalCountLineAsync(tenant, counterId, entityId, blind.Id, blindLine.Id,
                new EnterCountLineRequest(8m), Guid.CreateVersion7(), default);
            var hidden = await repository.GetPhysicalCountLinesAsync(tenant, entityId, blind.Id, null, 1, 100, default, false);
            var creatorView = await repository.GetPhysicalCountLinesAsync(tenant, entityId, blind.Id, null, 1, 100, default, true, creatorId);
            var counterView = await repository.GetPhysicalCountLinesAsync(tenant, entityId, blind.Id, null, 1, 100, default, true, counterId);
            var approverView = await repository.GetPhysicalCountLinesAsync(tenant, entityId, blind.Id, null, 1, 100, default, true, approverId);
            Assert.Single(hidden.Items);
            Assert.Null(hidden.Items[0].Expected);
            Assert.Null(hidden.Items[0].Difference);
            Assert.Null(creatorView.Items[0].Expected);
            Assert.Null(counterView.Items[0].Expected);
            Assert.Equal(8m, approverView.Items[0].Expected);

            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.DirectConfirm, true, null), Guid.CreateVersion7(), default);
            var policyRaceCount = await repository.CreatePhysicalCountAsync(tenant, creatorId, entityId,
                new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
            var policyRaceLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, policyRaceCount.Id, 100, default));
            await repository.EnterPhysicalCountLineAsync(tenant, creatorId, entityId, policyRaceCount.Id, policyRaceLine.Id,
                new EnterCountLineRequest(7m), Guid.CreateVersion7(), default);
            Assert.Equal("Approved", (await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId,
                policyRaceCount.Id, Guid.CreateVersion7(), default)).Status);

            var stricterPolicy = await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.ApprovalRequired, true, null), Guid.CreateVersion7(), default);
            var beforePolicyRacePost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var unapprovedPost = await Assert.ThrowsAsync<InventoryException>(() => repository.PostPhysicalCountAsync(tenant, creatorId, entityId,
                policyRaceCount.Id, $"inventory-count-policy-race-post-{suffix}", Guid.CreateVersion7(), null, default));
            Assert.Equal("inventory.count_approval_required", unapprovedPost.Code);
            Assert.Equal(beforePolicyRacePost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

            var requeued = await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId,
                policyRaceCount.Id, Guid.CreateVersion7(), default);
            Assert.Equal("PendingApproval", requeued.Status);
            var approvedUnderCurrentPolicy = await repository.ApprovePhysicalCountAsync(tenant, approverId, entityId,
                policyRaceCount.Id, Guid.CreateVersion7(), default);
            Assert.Equal("Approved", approvedUnderCurrentPolicy.Status);
            Assert.Equal(stricterPolicy.Version, await ReadCountApprovalPolicyVersionAsync(dataSource, tenantId, policyRaceCount.Id));
            var changedPolicy = await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.ApprovalRequired, true, today), Guid.CreateVersion7(), default);
            var beforeStaleApprovalPost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var staleApproval = await Assert.ThrowsAsync<InventoryException>(() => repository.PostPhysicalCountAsync(tenant, approverId, entityId,
                policyRaceCount.Id, $"inventory-count-policy-race-post-{suffix}", Guid.CreateVersion7(), null, default));
            Assert.Equal("inventory.count_approval_required", staleApproval.Code);
            Assert.Equal(beforeStaleApprovalPost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));
            Assert.Equal("PendingApproval", (await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId,
                policyRaceCount.Id, Guid.CreateVersion7(), default)).Status);
            Assert.Equal("Approved", (await repository.ApprovePhysicalCountAsync(tenant, approverId, entityId,
                policyRaceCount.Id, Guid.CreateVersion7(), default)).Status);
            Assert.Equal(changedPolicy.Version, await ReadCountApprovalPolicyVersionAsync(dataSource, tenantId, policyRaceCount.Id));
            var policyRacePostKey = $"inventory-count-policy-race-post-{suffix}";
            var concurrentPosts = await Task.WhenAll(
                repository.PostPhysicalCountAsync(tenant, approverId, entityId, policyRaceCount.Id,
                    policyRacePostKey, Guid.CreateVersion7(), null, default),
                repository.PostPhysicalCountAsync(tenant, approverId, entityId, policyRaceCount.Id,
                    policyRacePostKey, Guid.CreateVersion7(), null, default));
            Assert.All(concurrentPosts, result => Assert.Equal("Posted", result.Status));
            Assert.Equal(1L, await CountPostedCountLinesAsync(dataSource, tenantId, entityId, policyRaceCount.Id));
            var afterPolicyRacePost = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            Assert.Equal(beforeStaleApprovalPost.Operations + 1, afterPolicyRacePost.Operations);
            Assert.Equal(beforeStaleApprovalPost.Movements + 1, afterPolicyRacePost.Movements);
            Assert.Equal(beforeStaleApprovalPost.Audit + 4, afterPolicyRacePost.Audit);
            Assert.Equal(beforeStaleApprovalPost.Outbox + 2, afterPolicyRacePost.Outbox);
            Assert.Equal(afterPolicyRacePost, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

            var cutoffCount = await repository.CreatePhysicalCountAsync(tenant, creatorId, entityId,
                new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
            var cutoffLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, cutoffCount.Id, 100, default));
            var cutoffExpected = cutoffLine.Expected ?? throw new InvalidOperationException("Count line expected quantity is required for the cutoff fixture.");
            await repository.EnterPhysicalCountLineAsync(tenant, creatorId, entityId, cutoffCount.Id, cutoffLine.Id,
                new EnterCountLineRequest(cutoffExpected - 1m), Guid.CreateVersion7(), default);
            Assert.Equal("PendingApproval", (await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId,
                cutoffCount.Id, Guid.CreateVersion7(), default)).Status);
            await repository.ApprovePhysicalCountAsync(tenant, approverId, entityId, cutoffCount.Id, Guid.CreateVersion7(), default);
            await using (var connection = await dataSource.OpenConnectionAsync())
            {
                await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
                {
                    tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
                    await tenantContext.ExecuteNonQueryAsync();
                }
                await using var backdateObservation = new NpgsqlCommand("update business_inventory.count_line set entered_at=now()-interval '1 day' where tenant_id=$1 and legal_entity_id=$2 and count_id=$3 and id=$4", connection);
                backdateObservation.Parameters.AddWithValue(tenantId);
                backdateObservation.Parameters.AddWithValue(entityId);
                backdateObservation.Parameters.AddWithValue(cutoffCount.Id);
                backdateObservation.Parameters.AddWithValue(cutoffLine.Id);
                Assert.Equal(1, await backdateObservation.ExecuteNonQueryAsync());
            }
            var beforeCutoffReject = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var cutoffRejected = await Assert.ThrowsAsync<InventoryException>(() => repository.PostPhysicalCountAsync(tenant, approverId, entityId,
                cutoffCount.Id, $"inventory-count-cutoff-post-{suffix}", Guid.CreateVersion7(), null, default));
            Assert.Equal("inventory.before_operational_cutoff", cutoffRejected.Code);
            Assert.Equal(beforeCutoffReject, await ReadInventoryEffectCountsAsync(dataSource, tenantId));

            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.DirectConfirm, true, null), Guid.CreateVersion7(), default);
            var interleavedCount = await repository.CreatePhysicalCountAsync(tenant, creatorId, entityId,
                new CreatePhysicalCountRequest(warehouse.Id, "Simple"), Guid.CreateVersion7(), default);
            var interleavedLine = Assert.Single(await repository.GetPhysicalCountLinesAsync(tenant, entityId, interleavedCount.Id, 100, default));
            var interleavedExpected = interleavedLine.Expected ?? throw new InvalidOperationException("Count line expected quantity is required for policy race.");
            await repository.EnterPhysicalCountLineAsync(tenant, creatorId, entityId, interleavedCount.Id, interleavedLine.Id,
                new EnterCountLineRequest(interleavedExpected - 1m), Guid.CreateVersion7(), default);
            Assert.Equal("Approved", (await repository.SubmitPhysicalCountAsync(tenant, creatorId, entityId,
                interleavedCount.Id, Guid.CreateVersion7(), default)).Status);
            var beforePolicyPostInterleave = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            var policySave = Task.Run(() => repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.ApprovalRequired, true, null), Guid.CreateVersion7(), default));
            var policyPost = Task.Run(async () =>
            {
                try
                {
                    var result = await repository.PostPhysicalCountAsync(tenant, creatorId, entityId, interleavedCount.Id,
                        $"inventory-count-policy-interleave-{suffix}", Guid.CreateVersion7(), null, default);
                    return (Status: result.Status, ErrorCode: (string?)null);
                }
                catch (InventoryException exception)
                {
                    return (Status: (string?)null, ErrorCode: exception.Code);
                }
            });
            await Task.WhenAll(policySave, policyPost);
            var interleavedOutcome = await policyPost;
            var afterPolicyPostInterleave = await ReadInventoryEffectCountsAsync(dataSource, tenantId);
            if (interleavedOutcome.Status == "Posted")
            {
                Assert.Null(interleavedOutcome.ErrorCode);
                Assert.Equal(beforePolicyPostInterleave.Operations + 1, afterPolicyPostInterleave.Operations);
                Assert.Equal(beforePolicyPostInterleave.Movements + 1, afterPolicyPostInterleave.Movements);
            }
            else
            {
                Assert.Equal("inventory.count_approval_required", interleavedOutcome.ErrorCode);
                Assert.Equal(beforePolicyPostInterleave.Operations, afterPolicyPostInterleave.Operations);
                Assert.Equal(beforePolicyPostInterleave.Movements, afterPolicyPostInterleave.Movements);
                Assert.Equal(beforePolicyPostInterleave.Valuations, afterPolicyPostInterleave.Valuations);
                Assert.Equal(beforePolicyPostInterleave.Audit + 1, afterPolicyPostInterleave.Audit);
                Assert.Equal(beforePolicyPostInterleave.Outbox, afterPolicyPostInterleave.Outbox);
                Assert.Equal(beforePolicyPostInterleave.Facts, afterPolicyPostInterleave.Facts);
                Assert.Equal(beforePolicyPostInterleave.Entries, afterPolicyPostInterleave.Entries);
                var retainedCount = await repository.GetPhysicalCountsAsync(tenant, entityId, warehouse.Id, null, 1, 100, default);
                Assert.Equal("Approved", Assert.Single(retainedCount.Items, item => item.Id == interleavedCount.Id).Status);
            }
        }
        finally
        {
            await repository.SavePolicyAsync(tenant, creatorId, entityId,
                new UpdateInventoryPolicyRequest(AdjustmentApprovalMode.DirectConfirm, true, null), Guid.CreateVersion7(), default);
        }
    }

    [Fact]
    public async Task PhysicalCountHandlesThousandPositionsAndMovementReconciliation()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var variantId = Stable($"{tenantId:D}:variant:0007:default");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var warehouse = await repository.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"BIG-{suffix[..8]}", "Large count acceptance", LocationTrackingMode.Locations, null), Guid.CreateVersion7(), default);
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
            await repository.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, warehouse.Id, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);
        var locations = new List<Guid>(1000);
        for (var index = 0; index < 1000; index++)
        {
            var location = await repository.CreateLocationAsync(tenant, actorId, entityId,
                new CreateLocationRequest(warehouse.Id, null, $"BIN-{index:0000}-{suffix[..4]}", $"Count bin {index + 1}", "Bin", null, true, true, true),
                Guid.CreateVersion7(), default);
            locations.Add(location.Id);
            await repository.ReceiveAsync(tenant, actorId, entityId,
                new ConfirmStockMovementRequest(variantId, warehouse.Id, location.Id, unitId, 1m, today, today,
                    $"inventory-large-count-{suffix}-{index}", "inventory", null), Guid.CreateVersion7(), null, default);
        }

        var count = await repository.CreatePhysicalCountAsync(tenant, actorId, entityId,
            new CreatePhysicalCountRequest(warehouse.Id, "Full"), Guid.CreateVersion7(), default);
        var lines = new List<PhysicalCountLineView>();
        for (var page = 1; page <= 10; page++)
            lines.AddRange((await repository.GetPhysicalCountLinesAsync(tenant, entityId, count.Id, null, page, 100, default)).Items);
        Assert.Equal(1000, lines.Count);
        var balanceRows = new List<InventoryBalanceView>();
        string? balanceCursor = null;
        do
        {
            var balancePage = await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouse.Id, balanceCursor, 100, default);
            balanceRows.AddRange(balancePage.Items);
            balanceCursor = balancePage.HasMore ? balancePage.NextCursor : null;
        }
        while (balanceCursor is not null);
        Assert.Equal(1000, balanceRows.Count);
        Assert.NotEqual(Guid.Empty, balanceRows[^1].LocationId);
        var movementLocation = lines[0].LocationId;
        var elapsedConcurrentEntry = Stopwatch.StartNew();
        var firstBatch = true;
        using var lockProbeCancellation = new CancellationTokenSource();
        var lockSamples = 0;
        var maximumBlockedLocks = 0;
        var lockProbe = Task.Run(async () =>
        {
            await using var probeConnection = dataSource.CreateConnection();
            await probeConnection.OpenAsync(lockProbeCancellation.Token);
            while (true)
            {
                await using var probe = new NpgsqlCommand("select count(*) from pg_locks where database=(select oid from pg_database where datname=current_database()) and not granted", probeConnection);
                var blocked = Convert.ToInt32(await probe.ExecuteScalarAsync(lockProbeCancellation.Token), System.Globalization.CultureInfo.InvariantCulture);
                Interlocked.Increment(ref lockSamples);
                var observed = Volatile.Read(ref maximumBlockedLocks);
                while (blocked > observed)
                {
                    var prior = Interlocked.CompareExchange(ref maximumBlockedLocks, blocked, observed);
                    if (prior == observed) break;
                    observed = prior;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(5), lockProbeCancellation.Token);
            }
        }, lockProbeCancellation.Token);
        foreach (var batch in lines.Chunk(100))
        {
            var entries = batch.Select(line => new EnterCountLineBatchItem(line.Id, 1m)).ToArray();
            var entryTask = repository.EnterPhysicalCountLinesBatchAsync(tenant, actorId, entityId, count.Id,
                new EnterCountLinesBatchRequest(entries), Guid.CreateVersion7(), default);
            if (firstBatch)
            {
                firstBatch = false;
                var movementTasks = Enumerable.Range(0, 8).Select(index => repository.ReceiveAsync(tenant, actorId, entityId,
                    new ConfirmStockMovementRequest(variantId, warehouse.Id, movementLocation, unitId, 1m, today, today,
                        $"inventory-large-count-concurrent-movement-{suffix}-{index}", "inventory", null), Guid.CreateVersion7(), null, default)).ToArray();
                var operations = new Task[] { entryTask }.Concat(movementTasks);
                try
                {
                    await Task.WhenAll(operations);
                }
                finally
                {
                    lockProbeCancellation.Cancel();
                    try { await lockProbe; }
                    catch (OperationCanceledException) when (lockProbeCancellation.IsCancellationRequested) { }
                }
                Assert.Equal(8, movementTasks.Length);
            }
            var result = await entryTask;
            Assert.Empty(result.Errors);
        }
        elapsedConcurrentEntry.Stop();

        var posted = await repository.PostPhysicalCountAsync(tenant, actorId, entityId, count.Id,
            $"inventory-large-count-post-{suffix}", Guid.CreateVersion7(), null, default);
        Assert.Equal("Posted", posted.Status);
        Assert.Equal(0m, posted.VarianceQuantity);
        Assert.Equal(1000, posted.CountedLines);
        var postedBalanceRows = new List<InventoryBalanceView>();
        string? postedBalanceCursor = null;
        do
        {
            var postedBalancePage = await repository.GetBalancesPageAsync(tenant, entityId, variantId, warehouse.Id, postedBalanceCursor, 100, default);
            postedBalanceRows.AddRange(postedBalancePage.Items);
            postedBalanceCursor = postedBalancePage.HasMore ? postedBalancePage.NextCursor : null;
        }
        while (postedBalanceCursor is not null);
        Assert.Equal(9m, Assert.Single(postedBalanceRows,
            balance => balance.LocationId == movementLocation && balance.StockStatus == "Available").OnHandBaseQuantity);
        output.WriteLine($"T40: positions=1000; concurrent same-position receipts=8; posting=Posted; counted=1000; variance=0; target-on-hand=9; overlapping first-batch/movement elapsed={elapsedConcurrentEntry.Elapsed.TotalMilliseconds:F1}ms; pg-lock samples={lockSamples}; max concurrently blocked locks={maximumBlockedLocks}");
    }

    [Fact]
    public async Task IN03WarehouseModesOperateConcurrentlyWithinOneLegalEntity()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded disposable PostgreSQL database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tenantId = Stable("tenant:atlas");
        var tenant = new TenantId(tenantId);
        var entityId = Stable($"{tenantId:D}:legal-entity");
        var actorId = Stable($"{tenantId:D}:identity:admin");
        var variantId = Stable($"{tenantId:D}:variant:0007:default");
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var catalog = new CatalogCapabilities(new CatalogCapabilityRepository(dataSource));
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var inventory = new InventoryRepository(dataSource, coordinator, TimeProvider.System, catalog, catalog, new LedgerTransactionCapability(ledger));
        var suffix = Guid.NewGuid().ToString("N");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var unitId = await FindBaseUomAsync(dataSource, tenantId, variantId);

        var simple = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"MIX-S-{suffix[..8]}", "Warehouse only mode", LocationTrackingMode.WarehouseOnly, null), Guid.CreateVersion7(), default);
        if (!await HasInventoryProfileAsync(dataSource, tenantId, entityId, variantId))
            await inventory.SaveProfileAsync(tenant, actorId, entityId,
                new CreateInventoryProfileRequest(variantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, simple.Id, ReservationMode.Disabled),
                Guid.CreateVersion7(), default);
        Assert.True(Assert.Single(await inventory.ListLocationsAsync(tenant, entityId, simple.Id, default)).Hidden);
        var simpleDetailError = await Assert.ThrowsAsync<InventoryException>(() => inventory.CreateLocationAsync(tenant, actorId, entityId,
            new CreateLocationRequest(simple.Id, null, $"NO-{suffix[..8]}", "Not available", "Bin", null, true, true, true), Guid.CreateVersion7(), default));
        Assert.Equal("inventory.location_detail_not_enabled", simpleDetailError.Code);

        var flat = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"MIX-F-{suffix[..8]}", "Locations mode", LocationTrackingMode.Locations, null), Guid.CreateVersion7(), default);
        var flatLocation = await inventory.CreateLocationAsync(tenant, actorId, entityId,
            new CreateLocationRequest(flat.Id, null, $"FLAT-{suffix[..8]}", "Flat location", "Bin", null, true, true, true), Guid.CreateVersion7(), default);
        Assert.Null(Assert.Single(await inventory.ListLocationsAsync(tenant, entityId, flat.Id, default), location => location.Id == flatLocation.Id).ParentLocationId);

        var hierarchical = await inventory.CreateWarehouseAsync(tenant, actorId, entityId,
            new CreateWarehouseRequest($"MIX-H-{suffix[..8]}", "Hierarchical mode", LocationTrackingMode.HierarchicalLocations, null), Guid.CreateVersion7(), default);
        Guid? parentId = null;
        InventoryLocation? leaf = null;
        foreach (var (code, name) in new[] { ("ROOM", "Room"), ("RACK", "Rack"), ("SHELF", "Shelf"), ("BIN", "Bin") })
        {
            leaf = await inventory.CreateLocationAsync(tenant, actorId, entityId,
                new CreateLocationRequest(hierarchical.Id, parentId, $"{code}-{suffix[..8]}", name, code, null, true, true, true), Guid.CreateVersion7(), default);
            parentId = leaf.Id;
        }
        Assert.NotNull(leaf);
        var hierarchicalLocations = await inventory.ListLocationsAsync(tenant, entityId, hierarchical.Id, default);
        Assert.Equal(4, hierarchicalLocations.Count(location => !location.Hidden && location.Id != hierarchical.DefaultLocationId));
        Assert.False(Assert.Single(hierarchicalLocations, location => location.Id == hierarchical.DefaultLocationId).Hidden);

        var warehouseCases = new[] { (Warehouse: simple, LocationId: (Guid?)null, Quantity: 3m), (Warehouse: flat, LocationId: (Guid?)flatLocation.Id, Quantity: 4m), (Warehouse: hierarchical, LocationId: parentId, Quantity: 5m) };
        foreach (var item in warehouseCases)
        {
            var result = await inventory.ReceiveAsync(tenant, actorId, entityId,
                new ConfirmStockMovementRequest(variantId, item.Warehouse.Id, item.LocationId, unitId, item.Quantity, today, today,
                    $"inventory-in03-receipt-{item.Warehouse.Id:N}", "inventory", null), Guid.CreateVersion7(), null, default);
            Assert.Single(result.MovementIds);
            Assert.Equal(item.Quantity, Assert.Single(await inventory.GetBalancesAsync(tenant, entityId, variantId, item.Warehouse.Id, 20, default)).OnHandBaseQuantity);
        }
    }

    private static async Task<Guid> FindBaseUomAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid variantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' and effective_from<=now() and (effective_to is null or effective_to>now()) order by effective_from desc limit 1", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(variantId);
        return await command.ExecuteScalarAsync() as Guid? ?? throw new InvalidOperationException("Seeded product has no active base unit.");
    }

    private static async Task<(decimal EnteredQuantity, decimal ConversionFactor, decimal BaseQuantity)> ReadTransferConversionSnapshotAsync(
        NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid transferId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            context.Parameters.AddWithValue(tenantId.ToString("D"));
            await context.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand(
            "select entered_quantity,conversion_factor_snapshot,requested_quantity from business_inventory.inventory_transfer where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(entityId);
        command.Parameters.AddWithValue(transferId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "Transfer must persist its entered-UOM conversion snapshot.");
        return (reader.GetDecimal(0), reader.GetDecimal(1), reader.GetDecimal(2));
    }

    private static async Task<string> ReadOperationTypeAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid operationId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(tenantId.ToString("D"));
        await context.ExecuteNonQueryAsync();
        await using var command = new NpgsqlCommand("select operation_type from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId);
        return (string?)await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Inventory return operation was not persisted.");
    }

    private static async Task AssertTenantRlsAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid variantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var role = new NpgsqlCommand("select rolsuper or rolbypassrls from pg_roles where rolname=current_user", connection))
            Assert.False((bool)(await role.ExecuteScalarAsync() ?? true));
        var tenantTables = new[] { "warehouse", "movement_sequence", "location", "product_inventory_profile", "lot", "serial", "inventory_operation", "stock_movement_entry", "stock_balance", "reservation", "reservation_allocation", "reservation_event", "inventory_transfer", "transfer_receipt", "transfer_event", "valuation_entry", "cost_layer", "cost_layer_consumption", "cost_state", "physical_count", "count_line", "inventory_audit", "negative_stock_condition" };
        await using (var rls = new NpgsqlCommand("select count(*) from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname='business_inventory' and c.relname=any($1) and c.relrowsecurity and c.relforcerowsecurity", connection))
        {
            rls.Parameters.AddWithValue(tenantTables);
            Assert.Equal((long)tenantTables.Length, (long)(await rls.ExecuteScalarAsync() ?? -1L));
        }
        await using var command = new NpgsqlCommand("select count(*) from foundation_catalog.product_variant where id=$1", connection);
        command.Parameters.AddWithValue(variantId);
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync() ?? -1L));
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(Stable("tenant:delta").ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync() ?? -1L));
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync() ?? -1L));
        await using (var inventoryRows = new NpgsqlCommand("select count(*) from business_inventory.product_inventory_profile where tenant_id=$1 and product_variant_id=$2", connection))
        {
            inventoryRows.Parameters.AddWithValue(tenantId); inventoryRows.Parameters.AddWithValue(variantId);
            Assert.Equal(1L, (long)(await inventoryRows.ExecuteScalarAsync() ?? -1L));
        }
        await using (var forbiddenWrite = new NpgsqlCommand("insert into business_inventory.inventory_audit(tenant_id,id,legal_entity_id,actor_id,action,entity_type,entity_id,occurred_at,correlation_id) values($1,$2,$3,$4,'rls_probe','InventoryOperation',$5,now(),$6)", connection))
        {
            forbiddenWrite.Parameters.AddWithValue(Stable("tenant:delta"));
            forbiddenWrite.Parameters.AddWithValue(Guid.CreateVersion7());
            forbiddenWrite.Parameters.AddWithValue(Stable("tenant:delta:entity"));
            forbiddenWrite.Parameters.AddWithValue(Stable("tenant:delta:actor"));
            forbiddenWrite.Parameters.AddWithValue(Guid.CreateVersion7());
            forbiddenWrite.Parameters.AddWithValue(Guid.CreateVersion7());
            var error = await Assert.ThrowsAsync<PostgresException>(() => forbiddenWrite.ExecuteNonQueryAsync());
            Assert.Equal("42501", error.SqlState);
        }
    }

    private static async Task<long> CountOutboxAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid operationId, string messageType)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select count(*) from platform.outbox_message where tenant_id=$1 and causation_id=$2 and message_type=$3", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(operationId);
        command.Parameters.AddWithValue(messageType);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static async Task<string> GetReservationStatusAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid reservationId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select status from business_inventory.reservation where tenant_id=$1 and id=$2", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(reservationId);
        return (string?)await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Reservation disappeared after commit.");
    }

    private static async Task<long> CountReservationEventsAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid reservationId, string eventType)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select count(*) from business_inventory.reservation_event where tenant_id=$1 and reservation_id=$2 and event_type=$3", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(reservationId);
        command.Parameters.AddWithValue(eventType);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static async Task<long> CountPostedCountLinesAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid countId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select count(*) from business_inventory.count_line where tenant_id=$1 and legal_entity_id=$2 and count_id=$3 and posted_operation_id is not null", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(entityId);
        command.Parameters.AddWithValue(countId);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static async Task<bool> HasInventoryProfileAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid variantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select exists(select 1 from business_inventory.product_inventory_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3)", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(entityId);
        command.Parameters.AddWithValue(variantId);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<(decimal Quantity, decimal Value)> GetLayerTotalsAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid variantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select coalesce(sum(remaining_quantity),0),coalesce(sum(remaining_carrying_value),0) from business_inventory.cost_layer where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(entityId);
        command.Parameters.AddWithValue(variantId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }

    private static async Task<decimal> CalculateFifoConsumptionValueAsync(NpgsqlDataSource dataSource, Guid tenantId,
        Guid entityId, Guid variantId, decimal requestedQuantity)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select remaining_quantity,remaining_carrying_value from business_inventory.cost_layer where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and remaining_quantity>0 order by effective_at,id", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(entityId);
        command.Parameters.AddWithValue(variantId);
        await using var reader = await command.ExecuteReaderAsync();
        var remaining = requestedQuantity;
        var value = 0m;
        while (await reader.ReadAsync() && remaining > 0m)
        {
            var layerQuantity = reader.GetDecimal(0);
            var used = Math.Min(remaining, layerQuantity);
            var layerValue = reader.GetDecimal(1);
            value = checked(value + (used == layerQuantity
                ? layerValue
                : decimal.Round(layerValue * used / layerQuantity, 6, MidpointRounding.ToEven)));
            remaining -= used;
        }
        Assert.Equal(0m, remaining);
        return value;
    }

    private static async Task<(long Operations, long Movements, long Valuations, long Audit, long Outbox, long Facts, long Entries)> ReadInventoryEffectCountsAsync(
        NpgsqlDataSource dataSource, Guid tenantId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select (select count(*) from business_inventory.inventory_operation where tenant_id=$1),(select count(*) from business_inventory.stock_movement_entry where tenant_id=$1),(select count(*) from business_inventory.valuation_entry where tenant_id=$1),(select count(*) from business_inventory.inventory_audit where tenant_id=$1),(select count(*) from platform.outbox_message where tenant_id=$1),(select count(*) from finance_ledger.accounting_fact where tenant_id=$1),(select count(*) from finance_ledger.journal_entry where tenant_id=$1)", connection);
        command.Parameters.AddWithValue(tenantId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5), reader.GetInt64(6));
    }

    private static async Task<(long Valuations, long Facts, long Journals, long Lines, decimal Value, decimal Debits, decimal Credits)>
        ReadOperationFinancialEffectsAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid operationId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        const string sql = """
            select count(distinct v.id),count(distinct f.id),count(distinct e.id),count(l.id),
                   (select coalesce(sum(value_delta),0) from business_inventory.valuation_entry where tenant_id=$1 and operation_id=$2),
                   coalesce(sum(l.debit),0),coalesce(sum(l.credit),0)
              from business_inventory.valuation_entry v
              left join finance_ledger.accounting_fact f on f.tenant_id=v.tenant_id and f.legal_entity_id=v.legal_entity_id and f.id=v.accounting_fact_id
              left join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.legal_entity_id=f.legal_entity_id and e.id=f.posted_entry_id
              left join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.legal_entity_id=e.legal_entity_id and l.journal_entry_id=e.id
             where v.tenant_id=$1 and v.operation_id=$2
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(operationId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3),
            reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6));
    }

    private static async Task<long> CountInventoryAuditAsync(NpgsqlDataSource dataSource, Guid tenantId,
        Guid auditEntityId, Guid legalEntityId, string action, Guid actorId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select count(*) from business_inventory.inventory_audit where tenant_id=$1 and entity_id=$2 and legal_entity_id=$3 and action=$4 and actor_id=$5", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(auditEntityId);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(action);
        command.Parameters.AddWithValue(actorId);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static async Task<long> ReadCountApprovalPolicyVersionAsync(NpgsqlDataSource dataSource, Guid tenantId, Guid countId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select approval_policy_version from business_inventory.physical_count where tenant_id=$1 and id=$2", connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(countId);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<(string FactType, IReadOnlyList<string> Roles)> GetInventoryLedgerRolesAsync(
        NpgsqlDataSource dataSource, Guid tenantId, Guid entityId, Guid movementId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select f.fact_type,l.semantic_role from business_inventory.valuation_entry v join finance_ledger.accounting_fact f on f.tenant_id=v.tenant_id and f.legal_entity_id=v.legal_entity_id and f.id=v.accounting_fact_id join finance_ledger.journal_entry_line l on l.tenant_id=f.tenant_id and l.legal_entity_id=f.legal_entity_id and l.journal_entry_id=f.posted_entry_id where v.tenant_id=$1 and v.legal_entity_id=$2 and v.movement_id=$3 order by l.sequence_no", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(movementId);
        string? factType = null; var roles = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) { factType ??= reader.GetString(0); roles.Add(reader.GetString(1)); }
        return (factType ?? throw new InvalidOperationException("Valuation did not create its expected Ledger fact."), roles);
    }

    private static Guid Stable(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"development-seed:2026-10-10:{value}"));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes[..16]);
    }

    private static string OpeningLineIdentity(Guid batchId, string externalLineIdentity)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(externalLineIdentity)))).ToLowerInvariant();
        return $"opening:{batchId:N}:{digest}";
    }

    private sealed class InjectedLedgerFailureException() : Exception("Deterministic Inventory ledger failpoint.");

    private sealed class FailingInventoryLedgerPostingCapability(ITransactionalInventoryLedgerPostingCapability inner)
        : ITransactionalInventoryLedgerPostingCapability
    {
        public Task<string?> ValidateInventoryPostingDateAsync(ITransactionContext context, TenantId tenantId,
            LegalEntityId legalEntityId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            inner.ValidateInventoryPostingDateAsync(context, tenantId, legalEntityId, postingDate, cancellationToken);

        public Task<LedgerPostingResult> PostInventoryValueCorrectionAsync(ITransactionContext context,
            AccountingFactEnvelope<IAccountingFactPayload> fact, InventoryValueCorrectionPayload payload,
            CancellationToken cancellationToken = default) =>
            inner.PostInventoryValueCorrectionAsync(context, fact, payload, cancellationToken);

        public async Task<LedgerPostingResult> PostInventoryValuationAsync(ITransactionContext context,
            AccountingFactEnvelope<IAccountingFactPayload> fact, InventoryValuationFactPayload payload,
            CancellationToken cancellationToken = default)
        {
            await inner.PostInventoryValuationAsync(context, fact, payload, cancellationToken);
            throw new InjectedLedgerFailureException();
        }

        public async Task<LedgerPostingResult> ReverseInventoryValuationAsync(ITransactionContext context,
            AccountingFactEnvelope<IAccountingFactPayload> fact, InventoryValuationReversalPayload payload,
            CancellationToken cancellationToken = default)
        {
            await inner.ReverseInventoryValuationAsync(context, fact, payload, cancellationToken);
            throw new InjectedLedgerFailureException();
        }
    }
}

[CollectionDefinition("inventory-postgres", DisableParallelization = true)]
public sealed class InventoryPostgresCollectionDefinition { }
