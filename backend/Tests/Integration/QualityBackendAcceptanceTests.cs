using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Core.Messaging;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Quality.DTOs;
using Modules.Quality.Entities;
using Modules.Quality.Repositories;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Services;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Services;
using Npgsql;
using RabbitMQ.Client;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Quality;
using Todir.Inventory.Contracts;
using Xunit;

namespace KernelIntegrationTests;

[Collection("Quality acceptance")]
public sealed class QualityBackendAcceptanceTests
{
    private static readonly TenantId AtlasTenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid AtlasEntity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");

    [Fact(DisplayName = "QA-01 receiving hold inspection pass releases the authoritative inventory status")]
    public async Task Qa01ReceivingHoldInspectionPassReleasesInventory()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var before = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available");
        var supplierObj = await ScalarAsync(connection, "select supplier_party_id from business_quality.quality_plan_applicability where tenant_id=$1 and product_variant_id=$2 and supplier_party_id is not null limit 1", AtlasTenant.Value, stock.ProductVariantId);
        Guid supplier;
        if (supplierObj is not null and not DBNull) supplier = (Guid)supplierObj;
        else
        {
            supplier = (Guid)(await ScalarAsync(connection, "select p.id from foundation_directory.party p join foundation_directory.party_role r on r.tenant_id=p.tenant_id and r.party_id=p.id where p.tenant_id=$1 and r.role_code='Supplier' and p.status='Active' order by p.id limit 1", AtlasTenant.Value))!;
            var planId = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_plan where tenant_id=$1 and legal_entity_id=$2 and event_type='Receiving' and status='Active' order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
            await quality.CreateApplicabilityAsync(AtlasTenant, Guid.CreateVersion7(), planId, new(stock.ProductVariantId, SupplierPartyId: supplier), CancellationToken.None);
        }
        var receipt = await quality.ResolvePurchaseReceiptAsync(AtlasTenant.Value, Guid.CreateVersion7(), AtlasEntity, Guid.CreateVersion7(), supplier, $"qa-01-receipt:{Guid.CreateVersion7():D}", [new QualityReceiptLine(Guid.CreateVersion7(), stock.ProductVariantId, 1m, null, null)], CancellationToken.None);
        Assert.True(receipt.QualityRequired);
        var inspectionId = Assert.Single(receipt.InspectionIds);
        var inspection = await CompleteInspectionAsync(quality, connection, inspectionId, 10m);
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA01", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id), AtlasEntity, CancellationToken.None);
        Assert.Equal("Confirmed", hold.OwnerExecutionStatus);
        Assert.Equal("QualityHold", await StockStatusAsync(connection, stock, "QualityHold"));
        var released = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-01 passed", 1m, stock.UnitId), CancellationToken.None);
        Assert.Equal("Released", released.Status);
        Assert.Equal("Available", await StockStatusAsync(connection, stock, "Available"));
        Assert.Equal(before, await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available"));
    }

    [Fact(DisplayName = "QA-02 failed inspection NCR disposition executes the actual owner release")]
    public async Task Qa02FailedInspectionNcrDispositionExecutesOwnerRelease()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreateInspectionAsync(quality, connection, stock, "QA-02", 11m);
        Assert.Equal("Failed", inspection.DecisionState);
        var issue = await quality.CreateIssueAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("MaterialDefect", "QA-02 defect", "Failed receiving characteristic", "Major", inspection.Id), CancellationToken.None);
        var ncr = await quality.CreateNcrAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new(issue.Id, "QA-02 NCR", "Contain failed material"), CancellationToken.None);
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA02", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id), AtlasEntity, CancellationToken.None);
        var disposition = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("Accept", "Authorized QA-02 disposition", inspection.Id, 1m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, new("QA-02 manager approval"), CancellationToken.None);
        var executed = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", executed.State);
        Assert.Equal("Released", (await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None))!.Status);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_quality.nonconformance where tenant_id=$1 and id=$2", AtlasTenant.Value, ncr.Id));
    }

    [Fact(DisplayName = "QA-04 partial release preserves the remaining restricted quantity")]
    public async Task Qa04PartialReleaseConservesRestrictedQuantity()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var before = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available") + await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA04", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 3m, UnitOfMeasureId: stock.UnitId), AtlasEntity, CancellationToken.None);
        var firstRequest = new ReleaseRestrictionRequest("QA-04 partial acceptance", 1m, stock.UnitId, IdempotencyKey: $"qa-04-1:{Guid.CreateVersion7():D}");
        var partial = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, firstRequest, CancellationToken.None);
        Assert.Equal("Active", partial.Status);
        var replay = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, firstRequest, CancellationToken.None);
        Assert.Equal(partial.OwnerOperationId, replay.OwnerOperationId);
        var competing = await Task.WhenAll(
            AttemptReleaseAsync(quality, hold.Id, new ReleaseRestrictionRequest("QA-04 competing A", 1m, stock.UnitId, IdempotencyKey: $"qa-04-2:{Guid.CreateVersion7():D}")),
            AttemptReleaseAsync(quality, hold.Id, new ReleaseRestrictionRequest("QA-04 competing B", 1m, stock.UnitId, IdempotencyKey: $"qa-04-3:{Guid.CreateVersion7():D}")));
        Assert.InRange(competing.Count(result => result.Success), 1, 2);
        Assert.InRange(competing.Count(result => !result.Success), 0, 1);
        var current = await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None);
        Assert.NotNull(current);
        if (current!.ReleasedQuantity < current.Quantity)
            await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-04 final release", current.Quantity - current.ReleasedQuantity, stock.UnitId, IdempotencyKey: $"qa-04-final:{Guid.CreateVersion7():D}"), CancellationToken.None);
        var final = await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None);
        Assert.NotNull(final);
        Assert.Equal(3m, final!.ReleasedQuantity);
        Assert.Equal("Released", final.Status);
        Assert.Equal(3L, await CountAsync(connection, "select count(*) from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and state='Confirmed'", AtlasTenant.Value, hold.Id));
        var after = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available") + await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");
        Assert.Equal(before, after);
    }

    [Fact(DisplayName = "QA-07 certificate stores an immutable approved inspection snapshot")]
    public async Task Qa07CertificateStoresHistoricalInspectionSnapshot()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-07");
        var certificate = await quality.IssueCertificateAsync(AtlasTenant, Guid.CreateVersion7(), new(inspection.Id, "COA", "QA-07"), AtlasEntity, CancellationToken.None);
        var snapshot = (string)(await ScalarAsync(connection, "select snapshot::text from business_quality.quality_certificate_version where tenant_id=$1 and certificate_id=$2", AtlasTenant.Value, certificate.Id))!;
        Assert.Contains(inspection.Id.ToString("D"), snapshot, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("10", snapshot, StringComparison.Ordinal);
        Assert.Equal("Issued", (string)(await ScalarAsync(connection, "select state from business_quality.quality_certificate where tenant_id=$1 and id=$2", AtlasTenant.Value, certificate.Id))!);
    }

    [Fact(DisplayName = "QA-08 failed downstream execution remains recoverable and exactly once")]
    public async Task Qa08FailedOwnerExecutionDoesNotReleaseQualityLocally()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        await Assert.ThrowsAsync<QualityException>(() => quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA08-FAIL", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: stock.AvailableQuantity + 100m, UnitOfMeasureId: stock.UnitId), AtlasEntity, CancellationToken.None));
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA08-RECOVER", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 2m, UnitOfMeasureId: stock.UnitId), AtlasEntity, CancellationToken.None);
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var qualityHoldAfterCreate = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");
        var drainedQuantity = qualityHoldAfterCreate - 1m;
        await inventory.AdjustAsync(AtlasTenant.Value, Guid.CreateVersion7(), new InventoryAdjustmentRequest(stock.ProductVariantId, AtlasEntity, stock.WarehouseId, stock.LocationId, drainedQuantity, stock.UnitId, "Decrease", "Scrap", DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), $"qa-08-drain:{Guid.CreateVersion7():D}", "QualityHold"), CancellationToken.None);
        var recoveryRequest = new ReleaseRestrictionRequest("QA-08 recovery", 2m, stock.UnitId, IdempotencyKey: $"qa-08-recovery:{Guid.CreateVersion7():D}");
        await Assert.ThrowsAsync<QualityException>(() => quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, recoveryRequest, CancellationToken.None));
        Assert.Equal("Unknown", (string)(await ScalarAsync(connection, "select state from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and idempotency_key=$3", AtlasTenant.Value, hold.Id, recoveryRequest.IdempotencyKey!))!);
        await inventory.AdjustAsync(AtlasTenant.Value, Guid.CreateVersion7(), new InventoryAdjustmentRequest(stock.ProductVariantId, AtlasEntity, stock.WarehouseId, stock.LocationId, drainedQuantity, stock.UnitId, "Increase", "DataCorrection", DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), $"qa-08-restore:{Guid.CreateVersion7():D}", "QualityHold"), CancellationToken.None);
        var recovered = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, recoveryRequest, CancellationToken.None);
        var replay = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, recoveryRequest, CancellationToken.None);
        Assert.Equal("Released", recovered.Status);
        Assert.Equal(recovered.OwnerOperationId, replay.OwnerOperationId);
        Assert.Equal("Confirmed", (string)(await ScalarAsync(connection, "select state from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and idempotency_key=$3", AtlasTenant.Value, hold.Id, recoveryRequest.IdempotencyKey!))!);
        await Assert.ThrowsAsync<QualityException>(() => quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-08 duplicate", 1m, stock.UnitId, IdempotencyKey: $"qa-08-duplicate:{Guid.CreateVersion7():D}"), CancellationToken.None));
        var releaseOwnerOperation = (Guid)(await ScalarAsync(connection, "select owner_operation_id from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and idempotency_key=$3", AtlasTenant.Value, hold.Id, recoveryRequest.IdempotencyKey!))!;
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and id=$2 and source_module='inventory' and status='Confirmed'", AtlasTenant.Value, releaseOwnerOperation));
    }

    [Fact(DisplayName = "QA-10 duplicate source fingerprints are idempotent")]
    public async Task Qa10DuplicateSourceFingerprintReturnsOneInspection()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var fingerprint = $"qa-10:{Guid.NewGuid():N}";
        var request = new CreateInspectionRequest(AtlasEntity, "Receiving", stock.ProductVariantId, 1m, PlanVersionId: await PlanVersionAsync(connection), LotReference: "QA-10", SourceFingerprint: fingerprint);
        var first = await quality.CreateInspectionAsync(AtlasTenant, Guid.CreateVersion7(), request, CancellationToken.None);
        var retry = await quality.CreateInspectionAsync(AtlasTenant, Guid.CreateVersion7(), request, CancellationToken.None);
        Assert.Equal(first.Id, retry.Id);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_fingerprint=$2", AtlasTenant.Value, fingerprint));
    }

    [Fact(DisplayName = "QA-03 failed production quality decision blocks continuation evidence")]
    public async Task Qa03FailedProductionDecisionIsAuthoritative()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        await using var productionDb = new NpgsqlConnection(connection); await productionDb.OpenAsync(); await SetTenantAsync(productionDb);
        var orderId = (Guid)(await ScalarAsync(productionDb, "select id from business_manufacturing.production_order where tenant_id=$1 and legal_entity_id=$2 and state not in ('Completed','Closed','Cancelled') order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
        var operationId = (Guid)(await ScalarAsync(productionDb, "select id from business_manufacturing.production_operation where tenant_id=$1 and production_order_id=$2 and state <> 'Complete' order by sequence_no,id limit 1", AtlasTenant.Value, orderId))!;
        var productVariantId = (Guid)(await ScalarAsync(productionDb, "select product_variant_id from business_manufacturing.production_order where tenant_id=$1 and id=$2", AtlasTenant.Value, orderId))!;
        var inspection = await quality.CreateInspectionAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, "Receiving", productVariantId, 1m, ProductionOrderId: orderId, ProductionOperationId: operationId, PlanVersionId: await PlanVersionAsync(connection), SourceFingerprint: $"qa-03:{Guid.NewGuid():N}"), CancellationToken.None);
        var sample = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_sample where tenant_id=$1 and inspection_id=$2 limit 1", AtlasTenant.Value, inspection.Id))!;
        var characteristic = (Guid)(await ScalarAsync(connection, "select characteristic_id from business_quality.quality_plan_characteristic where tenant_id=$1 and plan_version_id=$2 limit 1", AtlasTenant.Value, await PlanVersionAsync(connection)))!;
        await quality.AddResultAsync(AtlasTenant, Guid.CreateVersion7(), inspection.Id, new(characteristic, NumericValue: 11m, UomCode: "KG", SampleId: sample), CancellationToken.None);
        await quality.CompleteInspectionAsync(AtlasTenant, Guid.CreateVersion7(), inspection.Id, new("QA-03 failed gate"), CancellationToken.None);
        var disposition = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("Rework", "QA-03 rework after failed production gate", inspection.Id, 1m), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, new("QA-03 quality manager approval"), CancellationToken.None);
        var executed = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", executed.State);
        Assert.Equal("Confirmed", executed.OwnerExecutionStatus);
        Assert.Equal("OnHold", (string)(await ScalarAsync(connection, "select state from business_manufacturing.production_order where tenant_id=$1 and id=$2", AtlasTenant.Value, orderId))!);
        Assert.Equal("Blocked", (string)(await ScalarAsync(connection, "select state from business_manufacturing.production_operation where tenant_id=$1 and id=$2", AtlasTenant.Value, operationId))!);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_external_reference where tenant_id=$1 and production_order_id=$2 and source_id=$3 and purpose='Rework'", AtlasTenant.Value, orderId, disposition.Id.ToString("D")));
        var decision = await quality.GetProductionDecisionAsync(AtlasTenant, AtlasEntity, orderId, operationId, CancellationToken.None);
        Assert.NotNull(decision);
        Assert.Equal("Failed", decision!.DecisionState);
    }

    [Fact(DisplayName = "QA-05 NCR containment CAPA action effectiveness and closure are persisted")]
    public async Task Qa05NcrCapaLifecyclePersistsEvidence()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var issue = await quality.CreateIssueAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("ProcessDefect", "QA-05 issue", "NCR lifecycle", "Major"), CancellationToken.None);
        var ncr = await quality.CreateNcrAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new(issue.Id, "QA-05 NCR", "Contain and correct"), CancellationToken.None);
        await quality.AddContainmentAsync(AtlasTenant, Guid.CreateVersion7(), ncr.Id, new("Segregate", "Quarantine affected lot", Quantity: 1m), CancellationToken.None);
        var capa = await quality.CreateCapaAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("QA-05 corrective action", "Verified root cause", NcrId: ncr.Id), CancellationToken.None);
        await quality.AddCapaRootCauseAsync(AtlasTenant, Guid.CreateVersion7(), capa.Id, new("Process", "Incorrect receiving setup", true), CancellationToken.None);
        var action = await quality.AddCapaActionAsync(AtlasTenant, Guid.CreateVersion7(), capa.Id, new("Correct", "Correct setup and retrain", Guid.CreateVersion7(), DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(3))), CancellationToken.None);
        await quality.CompleteCapaActionAsync(AtlasTenant, Guid.CreateVersion7(), action.Id, new("training-evidence"), CancellationToken.None);
        await quality.RecordEffectivenessAsync(AtlasTenant, Guid.CreateVersion7(), capa.Id, new(true, "effectiveness-evidence", "No recurrence"), CancellationToken.None);
        Assert.Equal("Closed", (await quality.GetCapaAsync(AtlasTenant, capa.Id, CancellationToken.None))!.State);
        Assert.Equal("Contained", await ScalarAsync(connection, "select state from business_quality.nonconformance where tenant_id=$1 and id=$2", AtlasTenant.Value, ncr.Id));
    }

    [Fact(DisplayName = "QA-06 supplier SCAR response review and effectiveness states are persisted")]
    public async Task Qa06SupplierScarLifecyclePersistsResponseAndReview()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var supplier = (Guid)(await ScalarAsync(connection, "select p.id from foundation_directory.party p join foundation_directory.party_role r on r.tenant_id=p.tenant_id and r.party_id=p.id where p.tenant_id=$1 and r.role_code='Supplier' and p.status='Active' order by p.id limit 1", AtlasTenant.Value))!;
        var scar = await quality.CreateScarAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, supplier, "QA-06 SCAR", "Supplier corrective response"), CancellationToken.None);
        await quality.SubmitScarResponseAsync(AtlasTenant, Guid.CreateVersion7(), scar.Id, new("Supplier response", "supplier-evidence"), CancellationToken.None);
        var reviewed = await quality.ReviewScarAsync(AtlasTenant, Guid.CreateVersion7(), scar.Id, new("Accept", "Verified response"), CancellationToken.None);
        Assert.Equal("Accepted", reviewed.State);
        Assert.Equal("Accepted", await ScalarAsync(connection, "select state from business_quality.supplier_corrective_action_request where tenant_id=$1 and id=$2", AtlasTenant.Value, scar.Id));
    }

    [Fact(DisplayName = "QA-09 Quality RLS denies empty and cross-tenant reads")]
    public async Task Qa09QualityRlsDeniesEmptyAndCrossTenantReads()
    {
        var connection = RequireConnection();
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync();
        Assert.Equal(0L, Convert.ToInt64(await ScalarUnscopedAsync(db, "select count(*) from business_quality.quality_plan"), CultureInfo.InvariantCulture));
        await SetTenantAsync(db);
        Assert.True(Convert.ToInt64(await ScalarAsync(db, "select count(*) from business_quality.quality_plan where tenant_id=$1", AtlasTenant.Value), CultureInfo.InvariantCulture) > 0);
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(db, "select count(*) from business_quality.quality_plan where tenant_id=$1", Guid.Parse("d3e6d8b7-1f72-4f3e-9b3b-0a8ef8f6bb8b")), CultureInfo.InvariantCulture));
    }

    [Fact(DisplayName = "QA-10 real RabbitMQ Worker Inbox applies StockReceived exactly once")]
    public async Task Qa10RealWorkerAppliesStockReceivedExactlyOnce()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var supplierObj = await ScalarAsync(connection, "select supplier_party_id from business_quality.quality_plan_applicability a join business_quality.quality_plan p on p.tenant_id=a.tenant_id and p.id=a.plan_id where a.tenant_id=$1 and p.legal_entity_id=$2 and p.event_type='Receiving' and a.product_variant_id=$3 and a.supplier_party_id is not null limit 1", AtlasTenant.Value, AtlasEntity, stock.ProductVariantId);
        var supplier = (supplierObj is not null and not DBNull)
            ? (Guid)supplierObj
            : (Guid)(await ScalarAsync(connection, "select p.id from foundation_directory.party p join foundation_directory.party_role r on r.tenant_id=p.tenant_id and r.party_id=p.id where p.tenant_id=$1 and r.role_code='Supplier' and p.status='Active' order by p.id limit 1", AtlasTenant.Value))!;
        var message = new OutboxPublishedMessage(Guid.CreateVersion7(), "StockReceivedV1", JsonSerializer.Serialize(new { legalEntityId = AtlasEntity, productVariantId = stock.ProductVariantId, supplierPartyId = supplier, quantity = 1m, operationId = Guid.CreateVersion7() }), AtlasTenant, DateTimeOffset.UtcNow, Guid.CreateVersion7(), Guid.CreateVersion7(), "purchasing", null, 0);
        var rabbitHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "127.0.0.1";
        var rabbitPort = int.TryParse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT"), out var port) ? port : 5672;
        var rabbitUser = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var rabbitPassword = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? "todir-dev-only";
        var rabbitVHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        using var worker = StartQualityWorker(connection, rabbitHost, rabbitPort, rabbitUser, rabbitPassword, rabbitVHost);
        IBusControl? bus = null;
        try
        {
            var rabbitFactory = new ConnectionFactory { HostName = rabbitHost, Port = rabbitPort, VirtualHost = rabbitVHost, UserName = rabbitUser, Password = rabbitPassword };
            await using (var rabbitConnection = await rabbitFactory.CreateConnectionAsync())
            {
                var declared = false;
                for (var attempt = 0; attempt < 40; attempt++)
                {
                    try { await using var channel = await rabbitConnection.CreateChannelAsync(); await channel.QueueDeclarePassiveAsync("quality-integration"); declared = true; break; }
                    catch { await Task.Delay(500); }
                }
                Assert.True(declared, "The Quality Worker did not declare its integration queue within 20 seconds.");
            }
            var hostUri = new UriBuilder("rabbitmq", rabbitHost) { Port = rabbitPort, Path = $"/{Uri.EscapeDataString(rabbitVHost.StartsWith('/') ? rabbitVHost : "/" + rabbitVHost)}" }.Uri;
            bus = Bus.Factory.CreateUsingRabbitMq(config => config.Host(hostUri, host => { host.Username(rabbitUser); host.Password(rabbitPassword); }));
            await bus.StartAsync();
            await bus.Publish(message);
            Assert.True(await EventuallyAsync(async () => Convert.ToInt64(await ScalarAsync(connection, "select count(*) from business_quality.quality_integration_event where tenant_id=$1 and message_id=$2 and status='Applied'", AtlasTenant.Value, message.MessageId), CultureInfo.InvariantCulture) == 1));
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_fingerprint=$2", AtlasTenant.Value, $"integration:{message.MessageId:D}"));
            await bus.Publish(message);
            await Task.Delay(750);
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_fingerprint=$2", AtlasTenant.Value, $"integration:{message.MessageId:D}"));
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3 and processed_at is not null", AtlasTenant.Value, "quality-integration", message.MessageId));
        }
        finally
        {
            if (bus is not null) await bus.StopAsync();
            StopWorker(worker);
        }
    }

    [Fact(DisplayName = "QA-11 actual Purchasing receipt creates mandatory QualityHold before any disposition")]
    public async Task Qa11ActualPurchasingReceiptCreatesMandatoryQualityHold()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var (order, line, warehouseId, locationId) = await ReadFreshPurchaseLineAsync(connection, purchasing);
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        await EnsureReceivingQualityPlanAsync(connection, quality, line.ProductVariantId!.Value);
        await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: true), CancellationToken.None);
        var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, line.ProductVariantId!.Value);
        var before = await StockQuantityAsync(connection, line.ProductVariantId!.Value, warehouseId, locationId, "QualityHold");
        var inspectionsBefore = await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_document_id=$2 and event_type='Receiving'", AtlasTenant.Value, order.Id);

        var result = await purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id,
            new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, $"qa-11-receipt:{Guid.CreateVersion7():D}",
                DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId!.Value, 1m, LotId: lotId, SerialId: serialId)]),
            Guid.CreateVersion7(), CancellationToken.None);

        Assert.NotEmpty(result.ReceiptIds);
        Assert.Equal(before + 1m, await StockQuantityAsync(connection, line.ProductVariantId.Value, warehouseId, locationId, "QualityHold"));
        Assert.Equal(inspectionsBefore + 1L, await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_document_id=$2 and event_type='Receiving'", AtlasTenant.Value, order.Id));
        Assert.Equal("QualityHold", await StockStatusAsync(connection, new StockRef(line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId.Value, 0m), "QualityHold"));
    }

    [Fact(DisplayName = "QA-11b Purchasing receipt replay is stable and changed payloads are rejected")]
    public async Task Qa11bPurchasingReceiptReplayRejectsChangedPayload()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var (order, line, warehouseId, locationId) = await ReadFreshPurchaseLineAsync(connection, purchasing);
        await EnsureReceivingQualityPlanAsync(connection, quality, line.ProductVariantId!.Value);
        await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: true), CancellationToken.None);
        var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, line.ProductVariantId.Value);
        var key = $"qa-11b-receipt:{Guid.CreateVersion7():D}";
        var request = new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, key,
            DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
            [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId!.Value, 1m, lotId, serialId)]);

        var first = await purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, request, Guid.CreateVersion7(), CancellationToken.None);
        var replay = await purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, request, Guid.CreateVersion7(), CancellationToken.None);

        Assert.Equal(first.ReceiptIds, replay.ReceiptIds);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and idempotency_key=$4", AtlasTenant.Value, AtlasEntity, order.Id, key));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and idempotency_key=$4 and payload_hash is not null", AtlasTenant.Value, AtlasEntity, order.Id, key));

        var changed = request with
        {
            Lines = [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId.Value, 2m, lotId, serialId)]
        };
        var exception = await Assert.ThrowsAsync<Modules.Purchasing.Entities.PurchasingException>(() =>
            purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, changed, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("purchasing.idempotency_conflict", exception.Code);
    }

    [Fact(DisplayName = "QA-11c Purchasing receipt recovery preserves original intent after stale completion")]
    public async Task Qa11cPurchasingReceiptRecoveryPreservesOriginalIntent()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var purchasingRepository = factory.Services.GetRequiredService<Modules.Purchasing.Repositories.PurchasingRepository>();
        var realPurchasing = factory.Services.GetRequiredService<PurchasingService>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var (order, line, warehouseId, locationId) = await ReadFreshPurchaseLineAsync(connection, realPurchasing);
        await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: false), CancellationToken.None);
        var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, line.ProductVariantId!.Value);
        var key = $"qa-11c-recovery:{Guid.CreateVersion7():D}";
        var request = new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, key,
            DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
            [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId!.Value, 1m, lotId, serialId)]);

        var service = new PurchasingService(
            purchasingRepository,
            factory.Services.GetRequiredService<Shared.Contracts.Directory.IDirectoryPartyRoleCapabilities>(),
            factory.Services.GetRequiredService<Shared.Contracts.Pricing.IPricingCapabilities>(),
            factory.Services.GetRequiredService<Shared.Contracts.Invoicing.IInvoicingSourceCapabilities>(),
            factory.Services.GetRequiredService<Shared.Contracts.Tax.ITaxCapabilities>(),
            factory.Services.GetRequiredService<Shared.Contracts.Invoicing.IInvoiceComplianceSnapshotCapability>(),
            factory.Services.GetRequiredService<TimeProvider>(),
            new StaleAfterInventoryReceiptCapability(inventory, connection, order.Id),
            factory.Services.GetRequiredService<Shared.Contracts.Quality.IQualityReceivingCapabilities>(),
            factory.Services.GetRequiredService<Shared.Contracts.Invoicing.IInvoicingCorrectionCapabilities>());

        var first = await service.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, request, Guid.CreateVersion7(), CancellationToken.None);
        var operationCountAfterRecovery = await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='inventory' and idempotency_key like $3", AtlasTenant.Value, AtlasEntity, key + ":%");
        var receiptLinkCountAfterRecovery = await CountAsync(connection, "select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and idempotency_key=$4", AtlasTenant.Value, AtlasEntity, order.Id, key);
        var valuationCountAfterRecovery = await CountAsync(connection, "select count(*) from business_inventory.valuation_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id in (select id from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key like $3)", AtlasTenant.Value, AtlasEntity, key + ":%");

        var replay = await service.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, request, Guid.CreateVersion7(), CancellationToken.None);

        Assert.Equal(first.ReceiptIds, replay.ReceiptIds);
        Assert.Equal(operationCountAfterRecovery, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='inventory' and idempotency_key like $3", AtlasTenant.Value, AtlasEntity, key + ":%"));
        Assert.Equal(receiptLinkCountAfterRecovery, await CountAsync(connection, "select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and idempotency_key=$4", AtlasTenant.Value, AtlasEntity, order.Id, key));
        Assert.Equal(valuationCountAfterRecovery, await CountAsync(connection, "select count(*) from business_inventory.valuation_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id in (select id from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key like $3)", AtlasTenant.Value, AtlasEntity, key + ":%"));

        var changed = request with { Lines = [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId.Value, 2m, lotId, serialId)] };
        var conflict = await Assert.ThrowsAsync<Modules.Purchasing.Entities.PurchasingException>(() => service.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, changed, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("purchasing.idempotency_conflict", conflict.Code);
    }

    [Fact(DisplayName = "QA-11d Purchasing receipt admission honors tolerance and approval policies before Inventory")]
    public async Task Qa11dPurchasingReceiptAdmissionHonorsConfiguredPolicies()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var purchasingRepository = factory.Services.GetRequiredService<Modules.Purchasing.Repositories.PurchasingRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var before = await purchasingRepository.GetSettingsAsync(AtlasTenant, AtlasEntity, CancellationToken.None);
        try
        {
            await purchasingRepository.SaveSettingsAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, before.ApprovalRequired, before.ApprovalThreshold, "Tolerance", 0.05m, before.InvoiceWithoutReceipt, before.ThreeWayMatching, before.BuyerApproverSeparation, before.QuantityTolerance, before.PriceAbsoluteTolerance, before.PricePercentageTolerance, before.TaxTolerance, before.InvoiceEligibilityBasis), CancellationToken.None);
            var (order, line, warehouseId, locationId) = await ReadFreshFractionalPurchaseLineAsync(connection, purchasing);
            await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: false), CancellationToken.None);
            var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, line.ProductVariantId!.Value);
            var baseLimit = line.OrderedQuantity - line.CancelledQuantity - line.ClosedShortQuantity;
            var withinTolerance = decimal.Round(baseLimit * 1.04m - line.ReceivedQuantity, 6, MidpointRounding.ToEven);
            Assert.True(withinTolerance > 0m);
            var allowedKey = $"qa-11d-tolerance:{Guid.CreateVersion7():D}";
            var allowedRequest = new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, allowedKey, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId!.Value, withinTolerance, lotId, serialId)]);
            await purchasingRepository.ValidateReceiptPolicyAsync(AtlasTenant, AtlasEntity, order.Id, allowedRequest, CancellationToken.None);

            var overQuantity = decimal.Round(baseLimit * 1.06m - line.ReceivedQuantity, 6, MidpointRounding.ToEven);
            if (overQuantity <= 0m) overQuantity = 0.01m;
            var rejectedKey = $"qa-11d-tolerance-reject:{Guid.CreateVersion7():D}";
            var rejectedRequest = new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, rejectedKey, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId.Value, overQuantity, lotId, serialId)]);
            var operationsBefore = await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key like $3", AtlasTenant.Value, AtlasEntity, rejectedKey + ":%");
            var toleranceException = await Assert.ThrowsAsync<Modules.Purchasing.Entities.PurchasingException>(() => purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, rejectedRequest, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("purchasing.over_receipt_not_allowed", toleranceException.Code);
            Assert.Equal(operationsBefore, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key like $3", AtlasTenant.Value, AtlasEntity, rejectedKey + ":%"));

            await purchasingRepository.SaveSettingsAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, before.ApprovalRequired, before.ApprovalThreshold, "Approval", 0m, before.InvoiceWithoutReceipt, before.ThreeWayMatching, before.BuyerApproverSeparation, before.QuantityTolerance, before.PriceAbsoluteTolerance, before.PricePercentageTolerance, before.TaxTolerance, before.InvoiceEligibilityBasis), CancellationToken.None);
            var approvalRequest = rejectedRequest with { IdempotencyKey = $"qa-11d-approval:{Guid.CreateVersion7():D}" };
            var approvalException = await Assert.ThrowsAsync<Modules.Purchasing.Entities.PurchasingException>(() => purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id, approvalRequest, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("purchasing.over_receipt_approval_required", approvalException.Code);
        }
        finally
        {
            await purchasingRepository.SaveSettingsAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, before.ApprovalRequired, before.ApprovalThreshold, before.OverReceiptPolicy, before.OverReceiptTolerance, before.InvoiceWithoutReceipt, before.ThreeWayMatching, before.BuyerApproverSeparation, before.QuantityTolerance, before.PriceAbsoluteTolerance, before.PricePercentageTolerance, before.TaxTolerance, before.InvoiceEligibilityBasis), CancellationToken.None);
        }
    }

    [Fact(DisplayName = "QA-11e concurrent Purchasing receipts serialize admission and never orphan Inventory effects")]
    public async Task Qa11eConcurrentPurchasingReceiptsSerializeAdmission()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var repository = factory.Services.GetRequiredService<Modules.Purchasing.Repositories.PurchasingRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var before = await repository.GetSettingsAsync(AtlasTenant, AtlasEntity, CancellationToken.None);
        try
        {
            await repository.SaveSettingsAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, before.ApprovalRequired, before.ApprovalThreshold, "Disallow", 0m, before.InvoiceWithoutReceipt, before.ThreeWayMatching, before.BuyerApproverSeparation, before.QuantityTolerance, before.PriceAbsoluteTolerance, before.PricePercentageTolerance, before.TaxTolerance, before.InvoiceEligibilityBasis), CancellationToken.None);
            var candidateId = await ScalarAsync(connection, "select po.id from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.legal_entity_id=po.legal_entity_id and l.purchase_order_id=po.id where po.tenant_id=$1 and po.legal_entity_id=$2 and po.state in ('Approved','Open','PartiallyCompleted') and l.unit_code='EA' and l.ordered_quantity-l.cancelled_quantity-l.closed_short_quantity-l.received_quantity>=3 order by po.id limit 1", AtlasTenant.Value, AtlasEntity);
            if (candidateId is not Guid candidateOrderId) throw new InvalidOperationException("QA-11e requires a seeded approved EA line with at least three units outstanding.");
            var order = await purchasing.GetAsync(AtlasTenant, AtlasEntity, candidateOrderId, false, CancellationToken.None) ?? throw new InvalidOperationException("QA-11e purchase order disappeared.");
            var line = order.Lines.First(item => item.ProductVariantId is not null && item.UnitOfMeasureId is not null && item.UnitCode == "EA" && item.OrderedQuantity - item.CancelledQuantity - item.ClosedShortQuantity - item.ReceivedQuantity >= 3m);
            var productVariantId = line.ProductVariantId ?? throw new InvalidOperationException("QA-11e line has no product variant.");
            var unitOfMeasureId = line.UnitOfMeasureId ?? throw new InvalidOperationException("QA-11e line has no UOM.");
            await inventory.SaveProfileAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new CreateInventoryProfileRequest(productVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.NonValuated, null, NegativeStockPolicy.Disallow, null, ReservationMode.Disabled),
                Guid.CreateVersion7(), CancellationToken.None);
            await EnsureReceivingQualityPlanAsync(connection, quality, productVariantId);
            await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(),
                new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: true), CancellationToken.None);
            var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, productVariantId);
            var warehouseId = (Guid)(await ScalarAsync(connection, "select id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
            var locationId = (Guid)(await ScalarAsync(connection, "select default_location_id from business_inventory.warehouse where tenant_id=$1 and id=$2", AtlasTenant.Value, warehouseId))!;
            var keyPrefix = $"qa-11e-concurrent:{Guid.CreateVersion7():D}";
            var inspectionsBefore = await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_document_id=$2 and event_type='Receiving'", AtlasTenant.Value, order.Id);
            var requestA = new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, keyPrefix + ":a", DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), [new PurchaseReceiptLineRequest(line.Id, productVariantId, warehouseId, locationId, unitOfMeasureId, 2m, lotId, serialId)]);
            var requestB = requestA with { IdempotencyKey = keyPrefix + ":b" };

            var outcomes = await Task.WhenAll(
                TryReceiptAsync(purchasing, order.Id, requestA),
                TryReceiptAsync(purchasing, order.Id, requestB));

            Assert.Equal(1, outcomes.Count(item => item.Success));
            var rejected = Assert.Single(outcomes, item => !item.Success);
            Assert.True(rejected.Error!.Code is "purchasing.over_receipt_not_allowed" or "purchasing.po_stale",
                $"The serialized loser must be rejected by the outstanding-quantity or optimistic-version invariant, but was '{rejected.Error.Code}'.");
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='purchasing' and idempotency_key like $3", AtlasTenant.Value, AtlasEntity, keyPrefix + ":%"));
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and idempotency_key like $4", AtlasTenant.Value, AtlasEntity, order.Id, keyPrefix + ":%"));
            Assert.Equal(inspectionsBefore + 1L, await CountAsync(connection, "select count(*) from business_quality.inspection where tenant_id=$1 and source_document_id=$2 and event_type='Receiving'", AtlasTenant.Value, order.Id));
            var received = Convert.ToDecimal(await ScalarAsync(connection, "select received_quantity from business_purchasing.purchase_order_line where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and id=$4", AtlasTenant.Value, AtlasEntity, order.Id, line.Id), CultureInfo.InvariantCulture);
            Assert.InRange(received, 0m, line.OrderedQuantity - line.CancelledQuantity - line.ClosedShortQuantity);
        }
        finally
        {
            await repository.SaveSettingsAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, before.ApprovalRequired, before.ApprovalThreshold, before.OverReceiptPolicy, before.OverReceiptTolerance, before.InvoiceWithoutReceipt, before.ThreeWayMatching, before.BuyerApproverSeparation, before.QuantityTolerance, before.PriceAbsoluteTolerance, before.PricePercentageTolerance, before.TaxTolerance, before.InvoiceEligibilityBasis), CancellationToken.None);
        }
    }

    [Fact(DisplayName = "QA-12 supplier Return consumes QualityHold without releasing Available stock and replays exactly once")]
    public async Task Qa12SupplierReturnNeverLeaksRestrictedStock()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var (order, line, warehouseId, locationId) = await ReadFreshPurchaseLineAsync(connection, purchasing);
        await EnsureReceivingQualityPlanAsync(connection, quality, line.ProductVariantId!.Value);
        await quality.SaveSupplierProfileAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, order.SupplierPartyId, ReceivingInspectionRequired: true), CancellationToken.None);
        var (lotId, serialId) = await EnsureReceiptTrackingAsync(connection, inventory, line.ProductVariantId!.Value);
        var receiveKey = $"qa-12-receipt:{Guid.CreateVersion7():D}";
        await purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, order.Id,
            new ReceivePurchaseOrderRequest(AtlasEntity, order.Version, receiveKey, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                [new PurchaseReceiptLineRequest(line.Id, line.ProductVariantId!.Value, warehouseId, locationId, line.UnitOfMeasureId!.Value, 1m, LotId: lotId, SerialId: serialId)]), Guid.CreateVersion7(), CancellationToken.None);

        var inspectionId = (Guid)(await ScalarAsync(connection, "select id from business_quality.inspection where tenant_id=$1 and source_document_id=$2 and event_type='Receiving' order by created_at desc limit 1", AtlasTenant.Value, order.Id))!;
        await inventory.ChangeQualityStatusAsync(AtlasTenant.Value, Guid.CreateVersion7(), new(AtlasEntity, line.ProductVariantId.Value, warehouseId, locationId, line.UnitOfMeasureId.Value, 1m, "QualityHold", "Available", DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), $"qa-12-move-to-available:{Guid.CreateVersion7():D}", lotId, serialId), CancellationToken.None);

        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA12", line.ProductVariantId.Value, warehouseId, locationId, LotId: lotId, SerialId: serialId, Quantity: 1m, UnitOfMeasureId: line.UnitOfMeasureId.Value, InspectionId: inspectionId), AtlasEntity, CancellationToken.None);
        var availableBefore = await StockQuantityAsync(connection, line.ProductVariantId.Value, warehouseId, locationId, "Available");
        var holdBefore = await StockQuantityAsync(connection, line.ProductVariantId.Value, warehouseId, locationId, "QualityHold");
        var disposition = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("Return", "QA-12 supplier return", inspectionId, 1m, UnitOfMeasureId: line.UnitOfMeasureId.Value, RestrictionId: hold.Id), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, new("QA-12 approval"), CancellationToken.None);

        var executed = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        var replay = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", executed.State);
        Assert.Equal(executed.OwnerOperationId, replay.OwnerOperationId);
        Assert.Equal("Released", (await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None))!.Status);
        Assert.Equal(availableBefore, await StockQuantityAsync(connection, line.ProductVariantId.Value, warehouseId, locationId, "Available"));
        Assert.Equal(holdBefore - 1m, await StockQuantityAsync(connection, line.ProductVariantId.Value, warehouseId, locationId, "QualityHold"));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_purchasing.supplier_return_request where tenant_id=$1 and idempotency_key=$2 and state='Executed'", AtlasTenant.Value, $"quality-disposition:{disposition.Id:D}"));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='purchasing' and source_document_id=(select id from business_purchasing.supplier_return_request where tenant_id=$1 and idempotency_key=$3)", AtlasTenant.Value, AtlasEntity, $"quality-disposition:{disposition.Id:D}"));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and idempotency_key=$3", AtlasTenant.Value, hold.Id, $"quality-disposition:{disposition.Id:D}:release"));
    }

    [Fact(DisplayName = "QA-13 Unknown disposition reconciliation retries the owner idempotency identity exactly once")]
    public async Task Qa13UnknownDispositionReconcilesExactlyOnce()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-13");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA13", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id), AtlasEntity, CancellationToken.None);
        var disposition = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("Accept", "QA-13 reconcile", inspection.Id, 1m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, new("QA-13 approval"), CancellationToken.None);
        var key = $"quality-disposition:{disposition.Id:D}";
        await ExecuteAsync(connection, "update business_quality.quality_disposition set owner_execution_status='Unknown',owner_idempotency_key=$3,execution_error_code='simulated_unknown' where tenant_id=$1 and id=$2", AtlasTenant.Value, disposition.Id, key);

        var reconciled = await quality.ReconcileDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        var replay = await quality.ReconcileDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", reconciled.State);
        Assert.Equal(reconciled.OwnerOperationId, replay.OwnerOperationId);
        Assert.Equal("Released", (await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None))!.Status);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2 and state='Confirmed'", AtlasTenant.Value, hold.Id));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and id=$2 and status='Confirmed'", AtlasTenant.Value, reconciled.OwnerOperationId!.Value));
    }

    [Fact(DisplayName = "QA-14 Purchasing failure keeps supplier-return quantity restricted")]
    public async Task Qa14SupplierReturnFailureKeepsQuantityRestricted()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var missingPurchaseOrderId = Guid.CreateVersion7();
        var inspection = await quality.CreateInspectionAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, "Receiving", stock.ProductVariantId, 1m, SourceDocumentId: missingPurchaseOrderId, PlanVersionId: await PlanVersionAsync(connection), SourceFingerprint: $"qa-14:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), new("QualityHold", "QA14", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id), AtlasEntity, CancellationToken.None);
        var before = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");
        var disposition = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new("Return", "QA-14 invalid supplier return", inspection.Id, 1m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, new("QA-14 approval"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<QualityException>(() => quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None));
        Assert.Equal("quality.supplier_return_purchase_order_not_found", error.Code);
        Assert.Equal("Failed", (string)(await ScalarAsync(connection, "select owner_execution_status from business_quality.quality_disposition where tenant_id=$1 and id=$2", AtlasTenant.Value, disposition.Id))!);
        Assert.Equal("Active", (await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None))!.Status);
        Assert.Equal(before, await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold"));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_purchasing.supplier_return_request where tenant_id=$1 and idempotency_key=$2", AtlasTenant.Value, $"quality-disposition:{disposition.Id:D}"));
    }

    [Fact(DisplayName = "QA-16 variant conflict and legal entity mismatch rejections")]
    public async Task Qa16VariantConflictAndLegalEntityMismatchRejections()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-16");

        var conflictingVariant = Guid.CreateVersion7();
        var exConflict = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                new("QualityHold", "QA16-CONFLICT", conflictingVariant, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                AtlasEntity, CancellationToken.None));
        Assert.Equal("quality.product_variant_conflict", exConflict.Code);

        var differentEntity = Guid.CreateVersion7();
        var exEntity = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                new("QualityHold", "QA16-ENTITY", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                differentEntity, CancellationToken.None));
        Assert.Equal("quality.inspection_legal_entity_mismatch", exEntity.Code);
    }

    [Fact(DisplayName = "QA-17 release quantity bounds and excess rejection")]
    public async Task Qa17ReleaseQuantityBoundsValidation()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA17-BOUNDS", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 2m, UnitOfMeasureId: stock.UnitId),
            AtlasEntity, CancellationToken.None);

        var zeroEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("Zero release", 0m, stock.UnitId), CancellationToken.None));
        Assert.Equal("quality.release_quantity_invalid", zeroEx.Code);

        var negEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("Negative release", -1m, stock.UnitId), CancellationToken.None));
        Assert.Equal("quality.release_quantity_invalid", negEx.Code);

        var excessEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("Excess release", 5m, stock.UnitId), CancellationToken.None));
        Assert.Equal("quality.release_quantity_exceeds_held", excessEx.Code);

        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("Cleanup release", 2m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-18 disposition restriction binding and balance checks")]
    public async Task Qa18DispositionRestrictionBindingAndBalanceChecks()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-18");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA18-DISP", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 3m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
            AtlasEntity, CancellationToken.None);

        var disp1 = await quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
            new("Accept", "QA-18 first partial", inspection.Id, 1m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None);
        Assert.Equal(hold.Id, disp1.RestrictionId);

        var competingEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new("Accept", "QA-18 competing excess", inspection.Id, 3m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None));
        Assert.Equal("quality.disposition_competing_conflict", competingEx.Code);

        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disp1.Id, new("QA-18 approve"), CancellationToken.None);
        var executed = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disp1.Id, CancellationToken.None);
        Assert.Equal("Executed", executed.State);

        var remainingHold = await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None);
        Assert.Equal(1m, remainingHold!.ReleasedQuantity);
        Assert.Equal("Active", remainingHold.Status);

        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-18 remainder cleanup", 2m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-19 reconcile restriction idempotency")]
    public async Task Qa19ReconcileRestrictionIdempotent()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-19");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA19-RECON", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
            AtlasEntity, CancellationToken.None);

        await ExecuteAsync(connection, "update business_quality.quality_restriction set owner_execution_status='Unknown' where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id);

        var reconciled = await quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None);
        Assert.Equal("Confirmed", reconciled.OwnerExecutionStatus);

        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-19 cleanup", 1m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-20 fault-injection: post-inventory quality confirmation failure reconciles cleanly")]
    public async Task Qa20FaultInjectionPostInventoryFailureReconcilesCleanly()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-20");

        // Real fault injection at the actual post-inventory/pre-quality-confirmation boundary using isolated AsyncLocal scope
        QualityException? caughtEx = null;
        using (QualityFaultInjection.SetPostInventoryPreQualityConfirmationHook((rId, opId) =>
        {
            throw new InvalidOperationException("Simulated post-inventory persistence crash at transaction boundary");
        }))
        {
            try
            {
                await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                    new("QualityHold", "QA20-FAULT", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                    AtlasEntity, CancellationToken.None);
            }
            catch (QualityException qex)
            {
                caughtEx = qex;
            }
        }

        Assert.NotNull(caughtEx);
        Assert.Equal("quality.inventory_owner_execution_unknown", caughtEx.Code);

        // Find the created restriction in the database
        var holdId = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_restriction where tenant_id=$1 and reason_code='QA20-FAULT' order by created_at desc limit 1", AtlasTenant.Value))!;
        var holdStatus = (string)(await ScalarAsync(connection, "select owner_execution_status from business_quality.quality_restriction where tenant_id=$1 and id=$2", AtlasTenant.Value, holdId))!;
        Assert.Equal("Unknown", holdStatus);

        var invOpId = (Guid)(await ScalarAsync(connection, "select inventory_operation_id from business_quality.quality_restriction where tenant_id=$1 and id=$2", AtlasTenant.Value, holdId))!;
        Assert.NotEqual(Guid.Empty, invOpId);

        // Verify Inventory operation status is Confirmed
        var opStatus = (string)(await ScalarAsync(connection, "select status from business_inventory.inventory_operation where tenant_id=$1 and id=$2", AtlasTenant.Value, invOpId))!;
        Assert.Equal("Confirmed", opStatus);

        // Movement count before reconcile
        var movCountBefore = await CountAsync(connection, "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and operation_id=$2", AtlasTenant.Value, invOpId);
        Assert.Equal(2L, movCountBefore);

        // Concurrent reconcile simulation: deterministic replay and exactly-once safety
        var recon1Task = quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), holdId, CancellationToken.None);
        var recon2Task = quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), holdId, CancellationToken.None);
        var results = await Task.WhenAll(recon1Task, recon2Task);

        Assert.Equal("Confirmed", results[0].OwnerExecutionStatus);
        Assert.Equal("Confirmed", results[1].OwnerExecutionStatus);
        Assert.Equal(invOpId, results[0].OwnerOperationId);
        Assert.Equal(invOpId, results[1].OwnerOperationId);

        // Verify exactly-once movements (no duplicate movements created during reconciliation)
        var movCountAfter = await CountAsync(connection, "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and operation_id=$2", AtlasTenant.Value, invOpId);
        Assert.Equal(2L, movCountAfter);

        // Verify exactly-once outbox event publication under concurrent reconciliation
        var outboxCount = await CountAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and causation_id=$2 and message_type='QualityRestrictionCreatedV1'", AtlasTenant.Value, holdId);
        Assert.Equal(1L, outboxCount);

        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), holdId, new("QA-20 cleanup", 1m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-21 incomplete inventory operation is rejected by reconciliation")]
    public async Task Qa21IncompleteOperationRejectedByReconciliation()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-21");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA21-INCOMPLETE", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
            AtlasEntity, CancellationToken.None);

        var ownerKey = $"quality-restriction:{hold.Id:D}:create";
        // Simulate inventory_operation exists but has unconfirmed status 'Draft' (incomplete)
        await ExecuteAsync(connection, "update business_inventory.inventory_operation set status='Draft' where tenant_id=$1 and idempotency_key=$2", AtlasTenant.Value, ownerKey);
        await ExecuteAsync(connection, "update business_quality.quality_restriction set owner_execution_status='Unknown', inventory_operation_id=null where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id);

        var ex = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None));
        Assert.Equal("quality.inventory_operation_not_confirmed", ex.Code);

        // Reset operation status to Confirmed so cleanup can proceed
        await ExecuteAsync(connection, "update business_inventory.inventory_operation set status='Confirmed' where tenant_id=$1 and idempotency_key=$2", AtlasTenant.Value, ownerKey);
        await quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None);
        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-21 cleanup", 1m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-22 conflicting idempotency retry is strictly rejected")]
    public async Task Qa22ConflictingRetryRejected()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-22");
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA22-CONFLICT", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
            AtlasEntity, CancellationToken.None);

        // 1. Tamper restriction product variant to simulate a mismatch/conflict against committed stock movements
        await ExecuteAsync(connection, "update business_quality.quality_restriction set product_variant_id=gen_random_uuid(), owner_execution_status='Unknown', inventory_operation_id=null where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id);

        var exVariant = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None));
        Assert.Equal("quality.idempotency_conflict", exVariant.Code);

        // 2. Tamper restriction quantity (mismatched amount) to simulate conservation violation
        await ExecuteAsync(connection, "update business_quality.quality_restriction set product_variant_id=$3, quantity=999 where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id, stock.ProductVariantId);

        var exQty = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None));
        Assert.Equal("quality.idempotency_conflict", exQty.Code);

        // 3. Tamper restriction UOM to simulate UOM mismatch
        await ExecuteAsync(connection, "update business_quality.quality_restriction set quantity=1, unit_of_measure_id=gen_random_uuid() where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id);

        var exUom = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None));
        Assert.Equal("quality.idempotency_conflict", exUom.Code);

        // Restore correct attributes and cleanup
        await ExecuteAsync(connection, "update business_quality.quality_restriction set unit_of_measure_id=$3 where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id, stock.UnitId);
        await quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None);
        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-22 cleanup", 1m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-27 approved quality scrap disposes an expired lot while normal issue stays blocked")]
    public async Task Qa27ApprovedScrapDisposesExpiredLotWithoutAllowingIssue()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var expiredOn = today.AddDays(-1);
        var row = await ReadRowAsync(connection, """
            select profile.product_variant_id, profile.default_warehouse_id, warehouse.default_location_id, uom.uom_id
            from business_inventory.product_inventory_profile profile
            join business_inventory.warehouse warehouse on warehouse.tenant_id=profile.tenant_id
              and warehouse.legal_entity_id=profile.legal_entity_id and warehouse.id=profile.default_warehouse_id and warehouse.status='Active'
            join foundation_catalog.product_uom uom on uom.tenant_id=profile.tenant_id
              and uom.variant_id=profile.product_variant_id and uom.is_base and uom.status='Active'
            where profile.tenant_id=$1 and profile.legal_entity_id=$2 and profile.status='Active'
              and profile.tracking_mode='Lot' and warehouse.default_location_id is not null
            order by profile.product_variant_id limit 1
            """, AtlasTenant.Value, AtlasEntity);
        Assert.NotNull(row);
        var product = (Guid)row![0];
        var warehouse = (Guid)row[1];
        var location = (Guid)row[2];
        var unit = (Guid)row[3];
        var actor = Guid.CreateVersion7();
        var lot = await inventory.CreateLotAsync(AtlasTenant, actor, AtlasEntity,
            new CreateLotRequest(product, $"QA27-{Guid.CreateVersion7():N}", expiredOn.AddDays(-30), expiredOn, "quality-expiry-acceptance"),
            Guid.CreateVersion7(), CancellationToken.None);
        var receipt = await inventory.ReceiveAsync(AtlasTenant, actor, AtlasEntity,
            new ConfirmStockMovementRequest(product, warehouse, location, unit, 2m, expiredOn.AddDays(-1), today,
                $"qa-27-receipt:{Guid.CreateVersion7():D}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available, lot.Id),
            Guid.CreateVersion7(), null, CancellationToken.None);
        Assert.Equal("Confirmed", receipt.Status);

        var issueFailure = await Assert.ThrowsAsync<InventoryException>(() => inventory.IssueAsync(AtlasTenant, actor, AtlasEntity,
            new ConfirmStockMovementRequest(product, warehouse, location, unit, 1m, today, today,
                $"qa-27-normal-issue:{Guid.CreateVersion7():D}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available, lot.Id),
            Guid.CreateVersion7(), null, CancellationToken.None));
        Assert.Equal("inventory.lot_unavailable_or_expired", issueFailure.Code);

        var hold = await quality.CreateRestrictionAsync(AtlasTenant, actor,
            new("QualityHold", "QA27-EXPIRED", product, warehouse, location, LotId: lot.Id, Quantity: 2m,
                UnitOfMeasureId: unit, OperationalDate: today, PostingDate: today), AtlasEntity, CancellationToken.None);
        Assert.Equal("Confirmed", hold.OwnerExecutionStatus);
        Assert.Equal(2m, await StockQuantityAsync(connection, product, warehouse, location, "QualityHold"));

        var disposition = await quality.CreateDispositionAsync(AtlasTenant, actor, AtlasEntity,
            new("Scrap", "Authorized expired-lot scrap QA-27", Quantity: 2m, UnitOfMeasureId: unit,
                OperationalDate: today, PostingDate: today, RestrictionId: hold.Id), CancellationToken.None);
        await quality.ApproveDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id,
            new("Independent QA-27 approval"), CancellationToken.None);
        var executed = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", executed.State);
        Assert.Equal("Confirmed", executed.OwnerExecutionStatus);
        Assert.NotNull(executed.OwnerOperationId);
        var replay = await quality.ExecuteDispositionAsync(AtlasTenant, Guid.CreateVersion7(), disposition.Id, CancellationToken.None);
        Assert.Equal(executed.OwnerOperationId, replay.OwnerOperationId);
        Assert.Equal("Released", (await quality.GetRestrictionAsync(AtlasTenant, hold.Id, CancellationToken.None))!.Status);
        Assert.Equal(0m, await StockQuantityAsync(connection, product, warehouse, location, "QualityHold"));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3 and reason_code='Scrap' and operation_type='Adjustment' and status='Confirmed'", AtlasTenant.Value, AtlasEntity, $"quality-disposition:{disposition.Id:D}:scrap"));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and operation_id=$2 and lot_id=$3 and signed_base_quantity=-2", AtlasTenant.Value, executed.OwnerOperationId!.Value, lot.Id));
    }

    [Fact(DisplayName = "QA-23 physical versus administrative hold separation")]
    public async Task Qa23PhysicalVsAdministrativeHoldSeparation()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();

        // 1. Pure administrative hold: no product variant, warehouse, or quantity
        var adminHold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("Blocked", "QA23-ADMIN-BLOCK", HoldScope: "Administrative"), AtlasEntity, CancellationToken.None);
        Assert.Equal("NotRequired", adminHold.OwnerExecutionStatus);
        Assert.Equal("Active", adminHold.Status);

        // Reconciling an administrative hold is not allowed
        var reconEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), adminHold.Id, CancellationToken.None));
        Assert.Equal("quality.reconciliation_not_allowed", reconEx.Code);

        // Releasing an administrative hold succeeds without touching inventory
        var released = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), adminHold.Id, new("Admin hold cleared"), CancellationToken.None);
        Assert.Equal("Released", released.Status);

        // 2. Ambiguous request: administrative hold supplying warehouse or product without quantity is rejected
        var invalidScopeEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                new("QualityHold", "QA23-BAD-SCOPE", WarehouseId: Guid.CreateVersion7(), Quantity: 0m), AtlasEntity, CancellationToken.None));
        Assert.Equal("quality.owner_scope_incomplete", invalidScopeEx.Code);
    }

    [Fact(DisplayName = "QA-24 inventory impacting disposition strictly requires restriction_id and positive quantity")]
    public async Task Qa24InventoryImpactingDispositionRequiresRestrictionId()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var stock = await ReadStockAsync(connection, factory.Services.GetRequiredService<InventoryService>());
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-24");

        // 1. Creating Accept disposition without restriction_id must fail closed
        var reqEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new("Accept", "Missing restriction", inspection.Id, 1m, UnitOfMeasureId: stock.UnitId, RestrictionId: null), CancellationToken.None));
        Assert.Equal("quality.disposition_restriction_required", reqEx.Code);

        // 2. Creating disposition with zero or negative quantity must fail closed
        var hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA24-ZERO", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
            AtlasEntity, CancellationToken.None);

        var zeroQtyEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new("Accept", "Zero quantity", inspection.Id, 0m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None));
        Assert.Equal("quality.disposition_quantity_invalid", zeroQtyEx.Code);

        var negQtyEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateDispositionAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new("Accept", "Negative quantity", inspection.Id, -2m, UnitOfMeasureId: stock.UnitId, RestrictionId: hold.Id), CancellationToken.None));
        Assert.Equal("quality.disposition_quantity_invalid", negQtyEx.Code);

        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-24 cleanup", 1m, stock.UnitId), CancellationToken.None);
    }

    [Fact(DisplayName = "QA-25 authoritative UOM conversion, non-base units, and historical catalog changes")]
    public async Task Qa25UomConversionAuthoritativeReconciliation()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var stock = await ReadStockAsync(connection, inventory);
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-25");

        // 1. Configure non-base unit CARTON (factor = 10.0) in foundation_catalog.product_uom
        var cartonUomId = (Guid)(await ScalarAsync(connection, "select id from foundation_catalog.uom where tenant_id=$1 and code='CARTON' limit 1", AtlasTenant.Value))!;
        var existingProductUomId = await ScalarAsync(connection, "select id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and uom_id=$3", AtlasTenant.Value, stock.ProductVariantId, cartonUomId);
        var configuredUomRowId = (Guid?)existingProductUomId;
        var createdUomRow = false;
        object[]? originalUomRow = null;
        var seededExtraStock = false;

        if (configuredUomRowId is null)
        {
            configuredUomRowId = Guid.CreateVersion7();
            await ExecuteAsync(connection, "insert into foundation_catalog.product_uom(tenant_id, id, variant_id, uom_id, factor_to_base, is_base, effective_from, status, version, usage_flags) values($1, $2, $3, $4, 10.0, false, now() - interval '30 days', 'Active', 1, '{}')",
                AtlasTenant.Value, configuredUomRowId.Value, stock.ProductVariantId, cartonUomId);
            createdUomRow = true;
        }
        else
        {
            originalUomRow = await ReadRowAsync(connection, "select factor_to_base,is_base,effective_from,effective_to,status,version,usage_flags,rounding_precision from foundation_catalog.product_uom where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
            Assert.NotNull(originalUomRow);
            await ExecuteAsync(connection, "update foundation_catalog.product_uom set factor_to_base=10.0, is_base=false, status='Active', effective_from=now() - interval '30 days' where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
        }

        // Ensure sufficient stock in base units (2 CARTON = 20 Base Units)
        if (stock.AvailableQuantity < 25m)
        {
            await inventory.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                new ConfirmStockMovementRequest(stock.ProductVariantId, stock.WarehouseId, stock.LocationId, stock.UnitId, 50m,
                    DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                    $"qa25-seed:{Guid.NewGuid():N}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available),
                Guid.CreateVersion7(), null, CancellationToken.None);
            seededExtraStock = true;
        }

        var balanceAvailBefore = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available");
        var balanceHoldBefore = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");

        QualityRestrictionView? hold = null;
        try
        {
            // 2. Create a genuine confirmed hold using non-base UOM (2 CARTON = 20 base units)
            hold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                new("QualityHold", "QA25-UOM-NONBASE", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 2m, UnitOfMeasureId: cartonUomId, InspectionId: inspection.Id),
                AtlasEntity, CancellationToken.None);

            Assert.Equal("Confirmed", hold.OwnerExecutionStatus);
            Assert.Equal(2m, hold.Quantity);
            Assert.Equal(cartonUomId, hold.UnitOfMeasureId);
            Assert.NotNull(hold.OwnerOperationId);

            // Assert exact base stock balance changes: -20 Available, +20 QualityHold
            var balanceAvailAfter = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available");
            var balanceHoldAfter = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "QualityHold");

            Assert.Equal(balanceAvailBefore - 20m, balanceAvailAfter);
            Assert.Equal(balanceHoldBefore + 20m, balanceHoldAfter);

            // Assert stock movement entries: conservation and snapshot factor
            var movEntries = new List<(decimal EnteredQty, decimal Factor, decimal BaseQty, decimal SignedBaseQty)>();
            await using (var db = new NpgsqlConnection(connection))
            {
                await db.OpenAsync();
                await SetTenantAsync(db);
                await using var cmd = new NpgsqlCommand("select entered_quantity, conversion_factor_snapshot, base_quantity, signed_base_quantity from business_inventory.stock_movement_entry where tenant_id=$1 and operation_id=$2 order by sequence", db);
                cmd.Parameters.AddWithValue(AtlasTenant.Value);
                cmd.Parameters.AddWithValue(hold.OwnerOperationId!.Value);
                await using var rdr = await cmd.ExecuteReaderAsync();
                while (await rdr.ReadAsync())
                {
                    movEntries.Add((rdr.GetDecimal(0), rdr.GetDecimal(1), rdr.GetDecimal(2), rdr.GetDecimal(3)));
                }
            }

            Assert.Equal(2, movEntries.Count);
            // Both entries have snapshot factor = 10.0
            Assert.All(movEntries, e => Assert.Equal(10.0m, e.Factor));
            // Conservation: sum of signed base quantities must equal zero
            Assert.Equal(0m, movEntries.Sum(e => e.SignedBaseQty));
            Assert.Contains(movEntries, e => e.SignedBaseQty == -20m);
            Assert.Contains(movEntries, e => e.SignedBaseQty == 20m);

            // 3. Reconcile with non-base UOM:
            // Simulate recoverable unknown state
            await ExecuteAsync(connection, "update business_quality.quality_restriction set owner_execution_status='Unknown' where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id);

            var reconciledNonBase = await quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None);
            Assert.Equal("Confirmed", reconciledNonBase.OwnerExecutionStatus);

            // 4. Missing conversion test: set unit_of_measure_id to a non-existent UOM in catalog
            var fakeUomId = Guid.CreateVersion7();
            await ExecuteAsync(connection, "update business_quality.quality_restriction set unit_of_measure_id=$3, owner_execution_status='Unknown' where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id, fakeUomId);

            var missingUomEx = await Assert.ThrowsAsync<QualityException>(() =>
                quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None));
            Assert.Equal("quality.idempotency_conflict", missingUomEx.Code);

            // 5. Changed catalog status after confirmed operation:
            // Set unit back to cartonUomId, change catalog row status to 'Archived'
            await ExecuteAsync(connection, "update foundation_catalog.product_uom set status='Archived' where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
            await ExecuteAsync(connection, "update business_quality.quality_restriction set unit_of_measure_id=$3, owner_execution_status='Unknown' where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id, cartonUomId);

            // Reconcile must succeed by reading the historical catalog factor (10.0) and matching snapshot
            var reconciledHistorical = await quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, CancellationToken.None);
            Assert.Equal("Confirmed", reconciledHistorical.OwnerExecutionStatus);
        }
        finally
        {
            // Clean up hold
            if (hold is not null)
            {
                var currentStatus = (string?)(await ScalarAsync(connection, "select status from business_quality.quality_restriction where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id));
                if (currentStatus == "Active")
                {
                    await ExecuteAsync(connection, "update foundation_catalog.product_uom set status='Active' where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
                    await ExecuteAsync(connection, "update business_quality.quality_restriction set unit_of_measure_id=$3, owner_execution_status='Confirmed' where tenant_id=$1 and id=$2", AtlasTenant.Value, hold.Id, cartonUomId);
                    await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), hold.Id, new("QA-25 cleanup", 2m, cartonUomId), CancellationToken.None);
                }
            }

            // Restore or clean up product_uom
            if (createdUomRow)
            {
                await ExecuteAsync(connection, "delete from foundation_catalog.product_uom where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
            }
            else
            {
                Assert.NotNull(originalUomRow);
                await ExecuteAsync(connection, "update foundation_catalog.product_uom set factor_to_base=$3,is_base=$4,effective_from=$5,effective_to=$6,status=$7,version=$8,usage_flags=$9,rounding_precision=$10 where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value,
                    originalUomRow![0], originalUomRow[1], originalUomRow[2], originalUomRow[3], originalUomRow[4], originalUomRow[5], originalUomRow[6], originalUomRow[7]);
                var restoredUomRow = await ReadRowAsync(connection, "select factor_to_base,is_base,effective_from,effective_to,status,version,usage_flags,rounding_precision from foundation_catalog.product_uom where tenant_id=$1 and id=$2", AtlasTenant.Value, configuredUomRowId.Value);
                Assert.NotNull(restoredUomRow);
                for (var i = 0; i < originalUomRow.Length; i++)
                {
                    if (i == 6)
                    {
                        Assert.Equal(string.Join(',', (string[])originalUomRow[i]), string.Join(',', (string[])restoredUomRow![i]));
                    }
                    else
                    {
                        Assert.Equal(originalUomRow[i], restoredUomRow![i]);
                    }
                }
            }

            if (seededExtraStock)
            {
                await inventory.IssueAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                    new ConfirmStockMovementRequest(stock.ProductVariantId, stock.WarehouseId, stock.LocationId, stock.UnitId, 50m,
                        DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                        $"qa25-cleanup:{Guid.CreateVersion7():N}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available),
                    Guid.CreateVersion7(), null, CancellationToken.None);
            }
        }
    }

    [Fact(DisplayName = "QA-26 authoritative stock position and location validation")]
    public async Task Qa26ExactStockPositionValidation()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        // Prefer a genuine lot-tracked stock position so the nullable lot branch can
        // pass authoritative lot validation and reach the dynamic stock SQL.
        var lotFixture = await EnsureLotTrackedStockAsync(connection, inventory);
        var stock = lotFixture.Stock;
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-26");

        // 1. Create a dummy secondary location in the same warehouse with 0 stock
        var secondLocId = Guid.CreateVersion7();
        await ExecuteAsync(connection, "insert into business_inventory.location(tenant_id,legal_entity_id,warehouse_id,id,code,name,location_type,status,created_at) values($1,$2,$3,$4,'QA-LOC2','موقع اختبار ثانٍ','Standard','Active',now())", AtlasTenant.Value, AtlasEntity, stock.WarehouseId, secondLocId);

        try
        {
            // Attempting to hold stock in secondLocId (which has 0 available balance) must fail closed
            var emptyLocEx = await Assert.ThrowsAsync<QualityException>(() =>
                quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                    new("QualityHold", "QA26-EMPTY-LOC", stock.ProductVariantId, stock.WarehouseId, secondLocId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                    AtlasEntity, CancellationToken.None));
            Assert.Equal("quality.insufficient_available_stock", emptyLocEx.Code);

            // 2. Requesting quantity that exceeds available balance in the real location must fail closed
            var excessQty = stock.AvailableQuantity + 9999m;
            var excessQtyEx = await Assert.ThrowsAsync<QualityException>(() =>
                quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                    new("QualityHold", "QA26-EXCESS", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: excessQty, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                    AtlasEntity, CancellationToken.None));
            Assert.Equal("quality.insufficient_available_stock", excessQtyEx.Code);

            // 3. Non-existent lot ID must fail closed with lot_not_found
            var nonExistentLotId = Guid.CreateVersion7();
            var nonExistentLotEx = await Assert.ThrowsAsync<QualityException>(() =>
                quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                    new("QualityHold", "QA26-FAKELOT", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id, LotId: nonExistentLotId),
                    AtlasEntity, CancellationToken.None));
            Assert.Equal("quality.lot_not_found", nonExistentLotEx.Code);

            // 4. Mismatched lot ID (lot belonging to a different product variant) must fail closed with lot_not_found
            var mismatchedLotRow = await ReadRowAsync(connection, "select product_variant_id,id from business_inventory.lot where tenant_id=$1 and legal_entity_id=$2 and product_variant_id<>$3 order by id limit 1", AtlasTenant.Value, AtlasEntity, stock.ProductVariantId);
            if (mismatchedLotRow is not null)
            {
                var mismatchedLotId = (Guid)mismatchedLotRow[1];

                var mismatchLotEx = await Assert.ThrowsAsync<QualityException>(() =>
                    quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                        new("QualityHold", "QA26-MISMATCHLOT", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id, LotId: mismatchedLotId),
                        AtlasEntity, CancellationToken.None));
                Assert.Equal("quality.lot_not_found", mismatchLotEx.Code);
            }

            // 5. Serial stock validation: random serial must fail closed with insufficient_available_stock
            var fakeSerialId = Guid.CreateVersion7();
            var fakeSerialEx = await Assert.ThrowsAsync<QualityException>(() =>
                quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                    new("QualityHold", "QA26-FAKESERIAL", stock.ProductVariantId, stock.WarehouseId, stock.LocationId, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id, SerialId: fakeSerialId),
                    AtlasEntity, CancellationToken.None));
            Assert.Equal("quality.insufficient_available_stock", fakeSerialEx.Code);

            // 6. Dynamic SQL positional parameter validation: valid lot with nullable location.
            // The lot is authoritative, so lot validation succeeds and the request reaches the
            // parameterized stock query instead of failing early with lot_not_found.
            var validLotObj = await ScalarAsync(connection, "select id from business_inventory.lot where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 order by id limit 1", AtlasTenant.Value, AtlasEntity, stock.ProductVariantId);
            var validLotId = stock.LotId ?? (validLotObj is Guid existingLotId
                ? existingLotId
                : (await inventory.CreateLotAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                    new CreateLotRequest(stock.ProductVariantId, $"QA-DYNSQL-{Guid.CreateVersion7():N}", DateOnly.FromDateTime(DateTime.UtcNow.Date), null, "quality-acceptance"), Guid.CreateVersion7(), CancellationToken.None)).Id);

            QualityRestrictionView? dynamicHold = null;
            try
            {
                try
                {
                    dynamicHold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                        new("QualityHold", "QA26-DYNSQL-LOT", stock.ProductVariantId, stock.WarehouseId, LocationId: null, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id, LotId: validLotId),
                        AtlasEntity, CancellationToken.None);
                    Assert.Equal("Confirmed", dynamicHold.OwnerExecutionStatus);
                }
                catch (QualityException stockEx)
                {
                    Assert.True(stockEx.Code is "quality.insufficient_available_stock" or "quality.multiple_locations_require_selection", $"Unexpected stock validation result: {stockEx.Code}");
                }
                catch (InventoryException stockEx)
                {
                    Assert.Equal("inventory.lot_required", stockEx.Code);
                }

                // No location and no lot exercises the zero-optional-parameter branch as well.
                QualityRestrictionView? nullableHold = null;
                try
                {
                    nullableHold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                        new("QualityHold", "QA26-DYNSQL-NONE", stock.ProductVariantId, stock.WarehouseId, LocationId: null, Quantity: 1m, UnitOfMeasureId: stock.UnitId, InspectionId: inspection.Id),
                        AtlasEntity, CancellationToken.None);
                    Assert.Equal("Confirmed", nullableHold.OwnerExecutionStatus);
                }
                catch (QualityException stockEx)
                {
                    Assert.True(stockEx.Code is "quality.insufficient_available_stock" or "quality.multiple_locations_require_selection", $"Unexpected stock validation result: {stockEx.Code}");
                }
                catch (InventoryException stockEx)
                {
                    Assert.Equal("inventory.lot_required", stockEx.Code);
                }
                finally
                {
                    if (nullableHold is not null)
                        await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), nullableHold.Id, new("QA26 dynamic SQL cleanup", 1m, stock.UnitId), CancellationToken.None);
                }
            }
            finally
            {
                if (dynamicHold is not null)
                    await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), dynamicHold.Id, new("QA26 dynamic SQL cleanup", 1m, stock.UnitId), CancellationToken.None);
            }
        }
        finally
        {
            // Clean up dummy location
            await ExecuteAsync(connection, "delete from business_inventory.location where tenant_id=$1 and id=$2", AtlasTenant.Value, secondLocId);
            if (lotFixture.SeededLotId is { } seededLotId)
            {
                await inventory.IssueAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
                    new ConfirmStockMovementRequest(stock.ProductVariantId, stock.WarehouseId, stock.LocationId, stock.UnitId, 10m,
                        DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                        $"qa26-lot-cleanup:{Guid.CreateVersion7():N}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available, seededLotId),
                    Guid.CreateVersion7(), null, CancellationToken.None);
            }
        }
    }

    [Fact(DisplayName = "QA-27 administrative hold enforces documentary invariant without inventory movement")]
    public async Task Qa27AdministrativeHoldInvariants()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var stock = await ReadStockAsync(connection, inventory);

        var balanceBefore = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available");
        var opCountBefore = await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1", AtlasTenant.Value);
        var movCountBefore = await CountAsync(connection, "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1", AtlasTenant.Value);

        // 1. Create purely administrative hold
        var inspection = await CreatePassedInspectionAsync(quality, connection, stock, "QA-27");
        var adminHold = await quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
            new("QualityHold", "QA27-DOC-HOLD", InspectionId: inspection.Id, HoldScope: "Administrative"), AtlasEntity, CancellationToken.None);

        Assert.Equal("NotRequired", adminHold.OwnerExecutionStatus);
        Assert.Equal("Active", adminHold.Status);
        Assert.Null(adminHold.ProductVariantId);
        Assert.Null(adminHold.WarehouseId);
        Assert.Null(adminHold.Quantity);
        Assert.Equal(inspection.Id, adminHold.InspectionId);

        // Verify zero inventory operations or stock movements were created
        var opCountAfter = await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1", AtlasTenant.Value);
        var movCountAfter = await CountAsync(connection, "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1", AtlasTenant.Value);
        var balanceAfter = await StockQuantityAsync(connection, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, "Available");

        Assert.Equal(opCountBefore, opCountAfter);
        Assert.Equal(movCountBefore, movCountAfter);
        Assert.Equal(balanceBefore, balanceAfter);

        // 2. Reconcile administrative hold is rejected
        var reconEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.ReconcileRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), adminHold.Id, CancellationToken.None));
        Assert.Equal("quality.reconciliation_not_allowed", reconEx.Code);

        // 3. Release administrative hold
        var released = await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), adminHold.Id, new("Cleared document hold"), CancellationToken.None);
        Assert.Equal("Released", released.Status);
        Assert.Equal(0m, released.ReleasedQuantity);

        // Verify zero inventory release operations created
        var relOpCount = await CountAsync(connection, "select count(*) from business_quality.quality_restriction_release_operation where tenant_id=$1 and restriction_id=$2", AtlasTenant.Value, adminHold.Id);
        Assert.Equal(0L, relOpCount);

        // A physical request with the same inspection cannot be silently downgraded.
        var physicalEx = await Assert.ThrowsAsync<QualityException>(() =>
            quality.CreateRestrictionAsync(AtlasTenant, Guid.CreateVersion7(),
                new("QualityHold", "QA27-PHYSICAL-REQUIRES-QTY", InspectionId: inspection.Id, HoldScope: "Physical"), AtlasEntity, CancellationToken.None));
        Assert.Equal("quality.quantity_invalid", physicalEx.Code);
    }

    private static async Task<Modules.Quality.DTOs.InspectionView> CreatePassedInspectionAsync(QualityRepository quality, string connection, StockRef stock, string key)
        => await CreateInspectionAsync(quality, connection, stock, key, 10m);

    private static async Task<(Modules.Purchasing.DTOs.PurchaseOrderView Order, PurchaseOrderLineView Line, Guid WarehouseId, Guid LocationId)> ReadFreshPurchaseLineAsync(string connection, PurchasingService purchasing)
    {
        var orderIdObj = await ScalarAsync(connection, "select po.id from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.purchase_order_id=po.id where po.tenant_id=$1 and po.legal_entity_id=$2 and po.state in ('Approved','Open','PartiallyCompleted') and (l.ordered_quantity - l.received_quantity) > 0 and not exists (select 1 from business_quality.inspection i where i.tenant_id=po.tenant_id and i.source_document_id=po.id and i.event_type='Receiving') order by po.id limit 1", AtlasTenant.Value, AtlasEntity);
        if (orderIdObj is null or DBNull)
        {
            orderIdObj = await ScalarAsync(connection, "select po.id from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.purchase_order_id=po.id where po.tenant_id=$1 and po.legal_entity_id=$2 and po.state in ('Approved','Open','PartiallyCompleted') and (l.ordered_quantity - l.received_quantity) > 0 order by po.id limit 1", AtlasTenant.Value, AtlasEntity);
        }
        if (orderIdObj is null or DBNull)
        {
            var pendingOrderId = await ScalarAsync(connection, "select id from business_purchasing.purchase_order where tenant_id=$1 and legal_entity_id=$2 and state='PendingApproval' order by id limit 1", AtlasTenant.Value, AtlasEntity);
            if (pendingOrderId is not null and not DBNull)
            {
                await ExecuteAsync(connection, "update business_purchasing.purchase_order set state='Approved', approval_state='Approved', approved_at=now() where tenant_id=$1 and id=$2", AtlasTenant.Value, (Guid)pendingOrderId);
                orderIdObj = pendingOrderId;
            }
        }
        var orderId = (Guid)orderIdObj!;
        var order = await purchasing.GetAsync(AtlasTenant, AtlasEntity, orderId, false, CancellationToken.None) ?? throw new InvalidOperationException("QA acceptance requires a seeded approved purchase order.");
        var line = order.Lines.First(item => item.ProductVariantId is not null && item.UnitOfMeasureId is not null && (item.OrderedQuantity - item.ReceivedQuantity) > 0);
        await ExecuteAsync(connection, "insert into business_inventory.product_inventory_profile(tenant_id,id,legal_entity_id,product_variant_id,inventory_state,tracking_mode,valuation_mode,costing_method,negative_stock_policy,reservation_mode,status,version,created_at,updated_at) values($1,gen_random_uuid(),$2,$3,'StockTracked','Quantity','NonValuated',null,'Disallow','Disabled','Active',1,now(),now()) on conflict (tenant_id,legal_entity_id,product_variant_id) do nothing", AtlasTenant.Value, AtlasEntity, line.ProductVariantId!.Value);
        var warehouseId = (Guid)(await ScalarAsync(connection, "select id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
        var locationId = (Guid)(await ScalarAsync(connection, "select default_location_id from business_inventory.warehouse where tenant_id=$1 and id=$2", AtlasTenant.Value, warehouseId))!;
        return (order, line, warehouseId, locationId);
    }

    private static async Task<(bool Success, Modules.Purchasing.Entities.PurchasingException? Error)> TryReceiptAsync(PurchasingService purchasing, Guid orderId, ReceivePurchaseOrderRequest request)
    {
        try
        {
            await purchasing.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, orderId, request, Guid.CreateVersion7(), CancellationToken.None);
            return (true, null);
        }
        catch (Modules.Purchasing.Entities.PurchasingException exception)
        {
            return (false, exception);
        }
    }

    private static async Task<(Modules.Purchasing.DTOs.PurchaseOrderView Order, PurchaseOrderLineView Line, Guid WarehouseId, Guid LocationId)> ReadFreshFractionalPurchaseLineAsync(string connection, PurchasingService purchasing)
    {
        var pendingId = await ScalarAsync(connection, "select po.id from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.legal_entity_id=po.legal_entity_id and l.purchase_order_id=po.id where po.tenant_id=$1 and po.legal_entity_id=$2 and po.state='PendingApproval' and l.unit_code='KG' and l.ordered_quantity>l.received_quantity order by po.id limit 1", AtlasTenant.Value, AtlasEntity);
        if (pendingId is Guid pending)
            await ExecuteAsync(connection, "update business_purchasing.purchase_order set state='Approved',approval_state='Approved',approved_at=coalesce(approved_at,now()),row_version=row_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", AtlasTenant.Value, AtlasEntity, pending);
        var orderId = (Guid)(await ScalarAsync(connection, "select po.id from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.legal_entity_id=po.legal_entity_id and l.purchase_order_id=po.id where po.tenant_id=$1 and po.legal_entity_id=$2 and po.state in ('Approved','Open','PartiallyCompleted') and l.unit_code='KG' and l.ordered_quantity>l.received_quantity order by po.id limit 1", AtlasTenant.Value, AtlasEntity) ?? throw new InvalidOperationException("QA-11d requires a seeded fractional KG purchase line."));
        var order = await purchasing.GetAsync(AtlasTenant, AtlasEntity, orderId, false, CancellationToken.None) ?? throw new InvalidOperationException("QA-11d purchase order disappeared.");
        var line = order.Lines.First(item => item.ProductVariantId is not null && item.UnitOfMeasureId is not null && item.UnitCode == "KG" && item.OrderedQuantity > item.ReceivedQuantity);
        await ExecuteAsync(connection, "insert into business_inventory.product_inventory_profile(tenant_id,id,legal_entity_id,product_variant_id,inventory_state,tracking_mode,valuation_mode,costing_method,negative_stock_policy,reservation_mode,status,version,created_at,updated_at) values($1,gen_random_uuid(),$2,$3,'StockTracked','Quantity','NonValuated',null,'Disallow','Disabled','Active',1,now(),now()) on conflict (tenant_id,legal_entity_id,product_variant_id) do nothing", AtlasTenant.Value, AtlasEntity, line.ProductVariantId!.Value);
        var warehouseId = (Guid)(await ScalarAsync(connection, "select id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
        var locationId = (Guid)(await ScalarAsync(connection, "select default_location_id from business_inventory.warehouse where tenant_id=$1 and id=$2", AtlasTenant.Value, warehouseId))!;
        return (order, line, warehouseId, locationId);
    }

    private static async Task<(Guid? LotId, Guid? SerialId)> EnsureReceiptTrackingAsync(string connection, InventoryService inventory, Guid productVariantId)
    {
        var tracking = (string?)(await ScalarAsync(connection, "select tracking_mode from business_inventory.product_inventory_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", AtlasTenant.Value, AtlasEntity, productVariantId));
        if (string.Equals(tracking, "Lot", StringComparison.OrdinalIgnoreCase))
            return ((await inventory.CreateLotAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new CreateLotRequest(productVariantId, $"QA-{Guid.CreateVersion7():N}", DateOnly.FromDateTime(DateTime.UtcNow.Date), null, "quality-acceptance"), Guid.CreateVersion7(), CancellationToken.None)).Id, null);
        if (string.Equals(tracking, "Serial", StringComparison.OrdinalIgnoreCase))
            return (null, (await inventory.CreateSerialAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new CreateSerialRequest(productVariantId, $"QA-{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None)).Id);
        return (null, null);
    }

    private static async Task EnsureReceivingQualityPlanAsync(string connection, QualityRepository quality, Guid productVariantId)
    {
        var planId = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_plan where tenant_id=$1 and legal_entity_id=$2 and event_type='Receiving' and status='Active' order by id limit 1", AtlasTenant.Value, AtlasEntity))!;
        var exists = await CountAsync(connection, "select count(*) from business_quality.quality_plan_applicability where tenant_id=$1 and plan_id=$2 and product_variant_id=$3", AtlasTenant.Value, planId, productVariantId);
        if (exists == 0)
            await quality.CreateApplicabilityAsync(AtlasTenant, Guid.CreateVersion7(), planId, new(productVariantId), CancellationToken.None);
    }

    private static async Task<Modules.Quality.DTOs.InspectionView> CreateInspectionAsync(QualityRepository quality, string connection, StockRef stock, string key, decimal value)
    {
        var inspection = await quality.CreateInspectionAsync(AtlasTenant, Guid.CreateVersion7(), new(AtlasEntity, "Receiving", stock.ProductVariantId, 1m, PlanVersionId: await PlanVersionAsync(connection), SourceFingerprint: $"{key}:{Guid.NewGuid():N}"), CancellationToken.None);
        var sampleId = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_sample where tenant_id=$1 and inspection_id=$2 order by sample_no limit 1", AtlasTenant.Value, inspection.Id))!;
        var characteristicId = (Guid)(await ScalarAsync(connection, "select characteristic_id from business_quality.quality_plan_characteristic where tenant_id=$1 and plan_version_id=$2 limit 1", AtlasTenant.Value, await PlanVersionAsync(connection)))!;
        await quality.AddResultAsync(AtlasTenant, Guid.CreateVersion7(), inspection.Id, new(characteristicId, NumericValue: value, UomCode: "KG", SampleId: sampleId), CancellationToken.None);
        return await quality.CompleteInspectionAsync(AtlasTenant, Guid.CreateVersion7(), inspection.Id, new("QA acceptance"), CancellationToken.None);
    }

    private sealed record StockRef(Guid ProductVariantId, Guid WarehouseId, Guid LocationId, Guid UnitId, decimal AvailableQuantity, Guid? LotId = null);

    private sealed class StaleAfterInventoryReceiptCapability(InventoryService inventory, string connection, Guid purchaseOrderId) : Shared.Contracts.Inventory.IInventoryPurchasingCapabilities
    {
        public async Task<Shared.Contracts.Inventory.PurchaseReceiptResult> ReceivePurchaseAsync(Guid tenantId, Guid actorId, Shared.Contracts.Inventory.PurchaseReceiptRequest request, CancellationToken cancellationToken = default)
        {
            var result = await inventory.ReceivePurchaseAsync(tenantId, actorId, request, cancellationToken);
            await ExecuteAsync(connection, "update business_purchasing.purchase_order set row_version=row_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", tenantId, request.LegalEntityId, purchaseOrderId);
            return result;
        }

        public Task<IReadOnlyList<Guid>> ReturnPurchaseAsync(Guid tenantId, Guid actorId, Shared.Contracts.Inventory.PurchaseReturnRequest request, CancellationToken cancellationToken = default)
            => inventory.ReturnPurchaseAsync(tenantId, actorId, request, cancellationToken);
    }

    private sealed record LotStockFixture(StockRef Stock, Guid? SeededLotId);
    private static async Task<LotStockFixture> EnsureLotTrackedStockAsync(string connection, InventoryService inventory)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db);
        await using var command = new NpgsqlCommand("select b.product_variant_id,b.warehouse_id,b.location_id,u.uom_id,b.lot_id,b.on_hand_base_quantity-b.reserved_base_quantity from business_inventory.stock_balance b join business_inventory.product_inventory_profile p on p.tenant_id=b.tenant_id and p.legal_entity_id=b.legal_entity_id and p.product_variant_id=b.product_variant_id and p.tracking_mode='Lot' join foundation_catalog.product_uom u on u.tenant_id=b.tenant_id and u.variant_id=b.product_variant_id and u.is_base and u.status='Active' where b.tenant_id=$1 and b.legal_entity_id=$2 and b.stock_status='Available' and b.lot_id is not null and b.on_hand_base_quantity-b.reserved_base_quantity>=1 and exists(select 1 from business_quality.quality_plan q join business_quality.quality_plan_version v on v.tenant_id=q.tenant_id and v.plan_id=q.id and v.status='Active' join business_quality.quality_plan_applicability a on a.tenant_id=q.tenant_id and a.plan_id=q.id where q.tenant_id=b.tenant_id and q.legal_entity_id=b.legal_entity_id and q.event_type='Receiving' and (a.product_variant_id is null or a.product_variant_id=b.product_variant_id)) order by b.product_variant_id limit 1", db);
        command.Parameters.AddWithValue(AtlasTenant.Value);
        command.Parameters.AddWithValue(AtlasEntity);
        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
            return new(new StockRef(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetDecimal(5), reader.GetGuid(4)), null);
        await reader.DisposeAsync();

        var candidate = await ReadRowAsync(connection, "select p.product_variant_id,w.id,w.default_location_id,u.uom_id,l.id from business_inventory.product_inventory_profile p join business_inventory.warehouse w on w.tenant_id=p.tenant_id and w.legal_entity_id=p.legal_entity_id and w.status='Active' and w.default_location_id is not null join foundation_catalog.product_uom u on u.tenant_id=p.tenant_id and u.variant_id=p.product_variant_id and u.is_base and u.status='Active' join business_inventory.lot l on l.tenant_id=p.tenant_id and l.legal_entity_id=p.legal_entity_id and l.product_variant_id=p.product_variant_id and l.status='Active' where p.tenant_id=$1 and p.legal_entity_id=$2 and p.tracking_mode='Lot' and exists(select 1 from business_quality.quality_plan q join business_quality.quality_plan_version v on v.tenant_id=q.tenant_id and v.plan_id=q.id and v.status='Active' join business_quality.quality_plan_applicability a on a.tenant_id=q.tenant_id and a.plan_id=q.id and (a.product_variant_id is null or a.product_variant_id=p.product_variant_id) where q.tenant_id=p.tenant_id and q.legal_entity_id=p.legal_entity_id and q.event_type='Receiving') order by p.product_variant_id limit 1", AtlasTenant.Value, AtlasEntity);
        Assert.NotNull(candidate);
        var productVariantId = (Guid)candidate![0];
        var warehouseId = (Guid)candidate[1];
        var locationId = (Guid)candidate[2];
        var unitId = (Guid)candidate[3];
        var lotId = (Guid)candidate[4];
        await inventory.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity,
            new ConfirmStockMovementRequest(productVariantId, warehouseId, locationId, unitId, 10m,
                DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date),
                $"qa26-lot-seed:{Guid.CreateVersion7():N}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available, lotId),
            Guid.CreateVersion7(), null, CancellationToken.None);
        return new(new StockRef(productVariantId, warehouseId, locationId, unitId, 10m, lotId), lotId);
    }
    private static async Task<StockRef> ReadStockAsync(string connection, InventoryService inventory)
    {
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db);
        await using var command = new NpgsqlCommand("select b.product_variant_id,b.warehouse_id,b.location_id,u.uom_id,b.on_hand_base_quantity-b.reserved_base_quantity from business_inventory.stock_balance b join foundation_catalog.product_uom u on u.tenant_id=b.tenant_id and u.variant_id=b.product_variant_id and u.is_base and u.status='Active' where b.tenant_id=$1 and b.legal_entity_id=$2 and b.stock_status='Available' and b.on_hand_base_quantity-b.reserved_base_quantity>=1 and exists(select 1 from business_quality.quality_plan p join business_quality.quality_plan_version v on v.tenant_id=p.tenant_id and v.plan_id=p.id and v.status='Active' join business_quality.quality_plan_applicability a on a.tenant_id=p.tenant_id and a.plan_id=p.id where p.tenant_id=b.tenant_id and p.legal_entity_id=b.legal_entity_id and p.event_type='Receiving' and (a.product_variant_id is null or a.product_variant_id=b.product_variant_id)) order by b.product_variant_id limit 1", db);
        command.Parameters.AddWithValue(AtlasTenant.Value); command.Parameters.AddWithValue(AtlasEntity);
        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync()) return new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetDecimal(4));
        await reader.DisposeAsync();
        var product = (Guid)(await ScalarAsync(connection, "select a.product_variant_id from business_quality.quality_plan_applicability a join business_quality.quality_plan p on p.tenant_id=a.tenant_id and p.id=a.plan_id join foundation_catalog.product_uom u on u.tenant_id=a.tenant_id and u.variant_id=a.product_variant_id and u.is_base and u.status='Active' where a.tenant_id=$1 and p.legal_entity_id=$2 and p.event_type='Receiving' and a.product_variant_id is not null order by a.product_variant_id limit 1", AtlasTenant.Value, AtlasEntity))!;
        await using var warehouse = new NpgsqlCommand("select id,default_location_id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by id limit 1", db); warehouse.Parameters.AddWithValue(AtlasTenant.Value); warehouse.Parameters.AddWithValue(AtlasEntity);
        await using var warehouseReader = await warehouse.ExecuteReaderAsync(); Assert.True(await warehouseReader.ReadAsync(), "QA acceptance requires a seeded Inventory warehouse."); var warehouseId = warehouseReader.GetGuid(0); var locationId = warehouseReader.GetGuid(1); await warehouseReader.DisposeAsync();
        var unit = (Guid)(await ScalarAsync(connection, "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' order by effective_from desc limit 1", AtlasTenant.Value, product))!;
        await inventory.ReceiveAsync(AtlasTenant, Guid.CreateVersion7(), AtlasEntity, new ConfirmStockMovementRequest(product, warehouseId, locationId, unit, 10m, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), $"qa-seed:{Guid.NewGuid():N}", "quality-acceptance", Guid.CreateVersion7(), StockStatus.Available), Guid.CreateVersion7(), null, CancellationToken.None);
        return await ReadStockAsync(connection, inventory);
    }

    private static async Task<Guid> PlanVersionAsync(string connection) => (Guid)(await ScalarAsync(connection, "select v.id from business_quality.quality_plan_version v join business_quality.quality_plan p on p.tenant_id=v.tenant_id and p.id=v.plan_id where v.tenant_id=$1 and p.legal_entity_id=$2 and p.event_type='Receiving' and v.status='Active' order by v.version_no desc limit 1", AtlasTenant.Value, AtlasEntity))!;
    private static async Task<Modules.Quality.DTOs.InspectionView> CompleteInspectionAsync(QualityRepository quality, string connection, Guid inspectionId, decimal value)
    {
        var sample = (Guid)(await ScalarAsync(connection, "select id from business_quality.quality_sample where tenant_id=$1 and inspection_id=$2 order by sample_no limit 1", AtlasTenant.Value, inspectionId))!;
        var planVersion = (Guid)(await ScalarAsync(connection, "select plan_version_id from business_quality.inspection where tenant_id=$1 and id=$2", AtlasTenant.Value, inspectionId))!;
        var characteristic = (Guid)(await ScalarAsync(connection, "select characteristic_id from business_quality.quality_plan_characteristic where tenant_id=$1 and plan_version_id=$2 limit 1", AtlasTenant.Value, planVersion))!;
        await quality.AddResultAsync(AtlasTenant, Guid.CreateVersion7(), inspectionId, new(characteristic, NumericValue: value, UomCode: "KG", SampleId: sample), CancellationToken.None);
        return await quality.CompleteInspectionAsync(AtlasTenant, Guid.CreateVersion7(), inspectionId, new("QA-01 receiving acceptance"), CancellationToken.None);
    }
    private static async Task<(bool Success, QualityRestrictionView? Result)> AttemptReleaseAsync(QualityRepository quality, Guid restrictionId, ReleaseRestrictionRequest request)
    {
        try { return (true, await quality.ReleaseRestrictionAsync(AtlasTenant, Guid.CreateVersion7(), restrictionId, request, CancellationToken.None)); }
        catch (QualityException) { return (false, null); }
    }
    private static async Task<decimal> StockQuantityAsync(string connection, Guid product, Guid warehouse, Guid location, string status) => Convert.ToDecimal(await ScalarAsync(connection, "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6", AtlasTenant.Value, AtlasEntity, product, warehouse, location, status), CultureInfo.InvariantCulture);
    private static async Task<string> StockStatusAsync(string connection, StockRef stock, string status) => (string)(await ScalarAsync(connection, "select stock_status from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6 and on_hand_base_quantity>0 limit 1", AtlasTenant.Value, AtlasEntity, stock.ProductVariantId, stock.WarehouseId, stock.LocationId, status))!;
    private static async Task<long> CountAsync(string connection, string sql, params object[] values) => Convert.ToInt64(await ScalarAsync(connection, sql, values), CultureInfo.InvariantCulture);
    private static async Task<object[]?> ReadRowAsync(string connection, string sql, params object[] values)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db);
        await using var command = new NpgsqlCommand(sql, db);
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        var row = new object[reader.FieldCount];
        reader.GetValues(row);
        return row;
    }
    private static async Task<int> ExecuteAsync(string connection, string sql, params object[] values)
    { await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db); await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); return await command.ExecuteNonQueryAsync(); }
    private static async Task<object?> ScalarAsync(string connection, string sql, params object[] values)
    { await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db); await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); return await command.ExecuteScalarAsync(); }
    private static async Task<object?> ScalarAsync(NpgsqlConnection db, string sql, params object[] values) { await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); return await command.ExecuteScalarAsync(); }
    private static async Task<object?> ScalarUnscopedAsync(NpgsqlConnection db, string sql) { await using var command = new NpgsqlCommand(sql, db); return await command.ExecuteScalarAsync(); }
    private static async Task SetTenantAsync(NpgsqlConnection connection) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1::text,false)", connection); command.Parameters.AddWithValue(AtlasTenant.Value.ToString("D")); await command.ExecuteNonQueryAsync(); }
    private static WebApplicationFactory<Program> CreateFactory(string connection) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
        .UseEnvironment("Development")
        .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["DOTNET_ENVIRONMENT"] = "Development",
            ["TODIR_DATABASE_CONNECTION"] = connection
        }))
        .UseSetting("ASPNETCORE_ENVIRONMENT", "Development")
        .UseSetting("DOTNET_ENVIRONMENT", "Development")
        .UseSetting("TODIR_DATABASE_CONNECTION", connection)
        .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
    private static Process StartQualityWorker(string connection, string host, int port, string user, string password, string vhost)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        Assert.NotNull(repository);
        var process = new Process { StartInfo = new ProcessStartInfo("dotnet", "run --configuration Release --project backend/Worker/Worker.csproj --no-build --no-restore --no-launch-profile") { WorkingDirectory = repository!.FullName, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true } };
        process.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development"; process.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connection; process.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = host; process.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = port.ToString(CultureInfo.InvariantCulture); process.StartInfo.Environment["TODIR_RABBITMQ_USER"] = user; process.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = password; process.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = vhost; process.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true"; process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); return process;
    }
    private static void StopWorker(Process process) { try { if (!process.HasExited) process.Kill(true); } catch { } process.Dispose(); }
    private static async Task<bool> EventuallyAsync(Func<Task<bool>> predicate)
    { for (var i = 0; i < 40; i++) { if (await predicate()) return true; await Task.Delay(500); } return false; }
    private static void AssertAcceptanceDatabase(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var dbName = builder.Database;
        if (string.IsNullOrWhiteSpace(dbName) ||
            string.Equals(dbName, "todir", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dbName, "todir_dev", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dbName, "postgres", StringComparison.OrdinalIgnoreCase) ||
            (!dbName.Contains("acceptance", StringComparison.OrdinalIgnoreCase) && !dbName.Contains("test", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"FATAL SAFETY INVARIANT VIOLATION: Quality backend acceptance tests must run against an isolated disposable database (e.g. 'todir_quality_acceptance'). Refusing to run on '{dbName}'.");
        }

        using var conn = new NpgsqlConnection(connectionString);
        conn.Open();
        using var cmd = new NpgsqlCommand("SELECT current_database();", conn);
        var actualDb = (string)cmd.ExecuteScalar()!;
        if (string.Equals(actualDb, "todir", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(actualDb, "todir_dev", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(actualDb, "postgres", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(actualDb, dbName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"FATAL SAFETY INVARIANT VIOLATION: Expected connected database to be '{dbName}', but PostgreSQL reported '{actualDb}'. Aborting immediately.");
        }
    }

    private static string RequireConnection()
    {
        var conn = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? Environment.GetEnvironmentVariable("TODIR_QUALITY_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(conn))
        {
            var host = Environment.GetEnvironmentVariable("TODIR_DB_HOST") ?? "127.0.0.1";
            var port = Environment.GetEnvironmentVariable("TODIR_DB_PORT") ?? "15432";
            var db = Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DB") ?? "todir_quality_acceptance";
            var user = Environment.GetEnvironmentVariable("TODIR_DB_USER") ?? "erp_app";
            var pass = Environment.GetEnvironmentVariable("TODIR_DB_PASSWORD")
                ?? Environment.GetEnvironmentVariable("ERP_DEV_PASSWORD")
                ?? throw new InvalidOperationException("FATAL SAFETY VIOLATION: Database password not provided in environment (TODIR_DB_PASSWORD or ERP_DEV_PASSWORD). Refusing hardcoded fallback.");
            conn = $"Host={host};Port={port};Database={db};Username={user};Password={pass}";
        }
        AssertAcceptanceDatabase(conn);
        return conn;
    }
}

[CollectionDefinition("Quality acceptance", DisableParallelization = true)]
public sealed class QualityAcceptanceGroup { }
