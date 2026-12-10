using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Services;
using Modules.Inventory.Repositories;
using Modules.Ledger.DTOs;
using Modules.Ledger.Entities;
using Modules.Ledger.Repositories;
using Modules.Planning;
using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Repositories;
using Modules.Manufacturing.Services;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Services;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("Inventory owner financial acceptance")]
public sealed class InventoryOwnerFinancialAcceptanceTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid Entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private readonly ITestOutputHelper output;

    public InventoryOwnerFinancialAcceptanceTests(ITestOutputHelper output) => this.output = output;

    [Fact(DisplayName = "T30 integrated purchasing receipt and manufacturing issue/output preserve cost lineage")]
    public async Task T30IntegratedOwnerFinancialLineage()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var manufacturing = factory.Services.GetRequiredService<ManufacturingRepository>();
        var execution = factory.Services.GetRequiredService<ManufacturingExecutionService>();
        var ledger = factory.Services.GetRequiredService<LedgerRepository>();
        var planning = factory.Services.GetRequiredService<PlanningRepository>();
        var today = new DateOnly(2027, 1, 10);

        var warehouse = await ReadWarehouseAsync(connection);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var output = await ReadVariantAsync(connection, "772a9b8f-70c9-b156-a57e-16b39b602e58", "KG");
        var fiscalYear = await ledger.CreateFiscalYearAsync(Tenant, new(Entity),
            new CreateFiscalYearRequest($"T30-{Guid.CreateVersion7():N}", new(2027, 1, 1), new(2027, 12, 31)), CancellationToken.None);
        await ledger.CreatePeriodAsync(Tenant, new(Entity),
            new CreatePeriodRequest(fiscalYear.Id, "01", new(2027, 1, 1), new(2027, 1, 31), 1), CancellationToken.None);
        var budgetSeed = await ReadRowAsync(connection,
            "select plan_version_id,policy_id from business_planning.budget_control_bucket where tenant_id=$1 and legal_entity_id=$2 limit 1", Tenant.Value, Entity);
        Assert.NotNull(budgetSeed);
        var budgetBucketId = await planning.CreateBucketAsync(Tenant,
            new BudgetBucketRequest((Guid)budgetSeed![0], (Guid)budgetSeed[1], Entity, new(2027, 1, 1), "OPEX",
                JsonDocument.Parse("{}").RootElement, 100000m, "EGP"), CancellationToken.None);

        // Purchasing owns the source price. Create an approved valued PO and receive it through
        // the public owner service so the same source cost feeds Manufacturing and Inventory.
        var supplier = await ReadSupplierAsync(connection);
        var purchaseId = await purchasing.CreateAsync(Tenant, actor,
            new CreatePurchaseOrderRequest(Entity, null, supplier, "EGP", today, null, false,
                [new PurchaseOrderLineRequest(component.VariantId, component.UomId, "EA", "T30 valued component", 10m, 2.5m, "T30 independent fixture")], BudgetBucketId: budgetBucketId),
            canOverridePrice: true, Guid.CreateVersion7(), CancellationToken.None);
        var purchase = await purchasing.GetAsync(Tenant, Entity, purchaseId, true, CancellationToken.None) ?? throw new InvalidOperationException("T30 valued purchase order was not readable.");
        if (purchase.State == "Draft")
        {
            await purchasing.ApproveAsync(Tenant, actor, Entity, purchase.Id,
                new PurchaseOrderCommandRequest(purchase.Version, $"t30-approve:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
            purchase = await purchasing.GetAsync(Tenant, Entity, purchaseId, true, CancellationToken.None) ?? throw new InvalidOperationException("T30 approved purchase order was not readable.");
        }
        var purchasedLine = Assert.Single(purchase.Lines);
        var purchasedProduct = purchasedLine.ProductVariantId!.Value;
        var purchasedUom = purchasedLine.UnitOfMeasureId!.Value;
        var (purchasedLot, purchasedSerial) = await EnsureTrackingAsync(connection, inventory, actor, purchasedProduct, today);

        var receipt = await purchasing.ReceiveAsync(Tenant, actor, Entity, purchase.Id,
            new ReceivePurchaseOrderRequest(Entity, purchase.Version, $"t30-receipt:{Guid.CreateVersion7():D}", today, today,
                [new PurchaseReceiptLineRequest(purchasedLine.Id, purchasedProduct, warehouse.WarehouseId, warehouse.LocationId, purchasedUom, 10m, LotId: purchasedLot, SerialId: purchasedSerial)]),
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.NotEmpty(receipt.ReceiptIds);

        var purchaseOperation = await ReadOperationAsync(connection, "purchasing", purchase.Id);
        Assert.Equal(10m, purchaseOperation.BaseQuantity);
        Assert.Equal(25m, purchaseOperation.ValuationAmount);
        Assert.Equal("EGP", purchaseOperation.CurrencyCode);
        Assert.Equal(25m, await ReadPurchaseNetLineAsync(connection, purchasedLine.Id));

        // Manufacturing owns the BOM/order lifecycle while Inventory owns physical and valuation effects.
        var plant = (Guid)(await ScalarAsync(connection, "select id from business_manufacturing.plant where tenant_id=$1 and legal_entity_id=$2 and state='Active' order by id limit 1", Tenant.Value, Entity))!;
        var bom = await manufacturing.CreateBomAsync(Tenant, actor, new CreateBomRequest(output.VariantId, $"T30-{Guid.CreateVersion7():N}", "T30 integrated BOM"), CancellationToken.None);
        var version = await manufacturing.CreateBomVersionAsync(Tenant, actor, bom.Id,
            new CreateBomVersionRequest(today, null, 1m, "KG", [new BomLineRequest(component.VariantId, 1m, "EA")]), CancellationToken.None);
        version = await manufacturing.ChangeBomVersionStateAsync(Tenant, actor, version.Id, "approve", CancellationToken.None);
        version = await manufacturing.ChangeBomVersionStateAsync(Tenant, actor, version.Id, "activate", CancellationToken.None);
        var definition = await manufacturing.CreateDefinitionAsync(Tenant, actor,
            new CreateProductionDefinitionRequest(Entity, plant, output.VariantId, "Discrete", version.Id, null, null, today, null, null, null), CancellationToken.None);
        var order = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 10m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        order = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, order.Id, "release", order.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        order = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, order.Id, "start", order.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var requirement = Assert.Single(await manufacturing.ListMaterialsAsync(Tenant, order.Id, CancellationToken.None));

        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Reserved", $"t30-reserve:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId),
            Guid.CreateVersion7(), CancellationToken.None);
        var reservationId = (Guid)(await ScalarAsync(connection, "select id from business_inventory.reservation where tenant_id=$1 and source_document_id=$2 and source_line_id=$3 and status='Active' order by created_at desc limit 1", Tenant.Value, order.Id, requirement.Id))!;
        var issueKey = $"t30-issue:{Guid.CreateVersion7():N}";
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Issued", issueKey, WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId, InventoryReservationId: reservationId),
            Guid.CreateVersion7(), CancellationToken.None);
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Consumed", $"t30-consume:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        var firstOutput = await execution.ReportOutputAsync(Tenant, actor, order.Id,
            new OutputReportRequest(6m, "KG", IdempotencyKey: $"t30-output-first:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId),
            Guid.CreateVersion7(), CancellationToken.None);
        var secondOutput = await execution.ReportOutputAsync(Tenant, actor, order.Id,
            new OutputReportRequest(4m, "KG", IdempotencyKey: $"t30-output-second:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId),
            Guid.CreateVersion7(), CancellationToken.None);

        var materialOperation = await ReadOperationAsync(connection, "manufacturing", order.Id, issueKey);
        Assert.Equal(10m, materialOperation.BaseQuantity);
        Assert.Equal(25m, materialOperation.ValuationAmount);
        Assert.Equal(25m, await ScalarDecimalAsync(connection, "select coalesce(sum(amount),0) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and cost_category='Material'", Tenant.Value, order.Id));
        Assert.Equal(2L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed'", Tenant.Value, order.Id));
        Assert.Equal(15m, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, firstOutput.Id));
        Assert.Equal(10m, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, secondOutput.Id));
        Assert.Equal(25m, await ScalarDecimalAsync(connection, "select coalesce(sum(final_value),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed'", Tenant.Value, order.Id));

        var balanced = await ScalarDecimalAsync(connection, "select coalesce(sum(abs(debit_total-credit_total)),0) from (select f.id,coalesce(sum(l.debit),0) debit_total,coalesce(sum(l.credit),0) credit_total from finance_ledger.accounting_fact f left join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id left join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.journal_entry_id=e.id where f.tenant_id=$1 and (f.source_reference=$2 or f.source_reference=$3 or f.source_reference=$4 or f.source_reference=$5) group by f.id) facts", Tenant.Value, purchaseOperation.OperationId.ToString("D"), materialOperation.OperationId.ToString("D"), firstOutput.Id.ToString("D"), secondOutput.Id.ToString("D"));
        Assert.Equal(0m, balanced);
        var sourceFacts = await CountAsync(connection, "select count(*) from finance_ledger.accounting_fact f where f.tenant_id=$1 and (exists(select 1 from business_inventory.stock_movement_entry m where m.tenant_id=f.tenant_id and m.id::text=f.source_reference and m.operation_id in ($2,$3)) or exists(select 1 from business_inventory.inventory_operation o join business_inventory.stock_movement_entry m on m.tenant_id=o.tenant_id and m.operation_id=o.id where o.tenant_id=f.tenant_id and o.source_module='manufacturing' and o.source_document_id=$4 and m.id::text=f.source_reference))", Tenant.Value, purchaseOperation.OperationId, materialOperation.OperationId, order.Id);
        Assert.True(sourceFacts >= 2, $"Expected persisted source Ledger facts for receipt and production issue/output; actual={sourceFacts}.");
        var sourceJournals = await CountAsync(connection, "select count(distinct e.id) from finance_ledger.journal_entry e join finance_ledger.accounting_fact f on f.tenant_id=e.tenant_id and f.id=e.fact_id where f.tenant_id=$1 and (exists(select 1 from business_inventory.stock_movement_entry m where m.tenant_id=f.tenant_id and m.id::text=f.source_reference and m.operation_id in ($2,$3)) or exists(select 1 from business_inventory.inventory_operation o join business_inventory.stock_movement_entry m on m.tenant_id=o.tenant_id and m.operation_id=o.id where o.tenant_id=f.tenant_id and o.source_module='manufacturing' and o.source_document_id=$4 and m.id::text=f.source_reference))", Tenant.Value, purchaseOperation.OperationId, materialOperation.OperationId, order.Id);
        Assert.True(sourceJournals >= 2, $"Expected non-empty journal entries for source facts; actual={sourceJournals}.");
    }

    [Fact(DisplayName = "T33 valued inventory reversal crosses a closed period with exact Ledger reconciliation")]
    public async Task T33CrossPeriodInventoryReversalPreservesValuationAndPeriodControls()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var ledger = factory.Services.GetRequiredService<LedgerRepository>();
        var warehouse = await ReadWarehouseAsync(connection);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var originalDate = new DateOnly(2026, 12, 10);

        var firstSourceDocument = Guid.CreateVersion7();
        var first = await inventory.ReceiveAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(component.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                component.UomId, 1m, originalDate, originalDate, $"t33-closed:{Guid.CreateVersion7():N}",
                "t33-fixture", firstSourceDocument, StockStatus.Available, UnitCost: 40m, CurrencyCode: "EGP"),
            Guid.CreateVersion7(), null, CancellationToken.None);
        var secondSourceDocument = Guid.CreateVersion7();
        var reversalKey = $"t33-cross-period-reversal:{Guid.CreateVersion7():N}";
        var second = await inventory.ReceiveAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(component.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                component.UomId, 1m, originalDate, originalDate, $"t33-cross-period:{Guid.CreateVersion7():N}",
                "t33-fixture", secondSourceDocument, StockStatus.Available, UnitCost: 40m, CurrencyCode: "EGP"),
            Guid.CreateVersion7(), null, CancellationToken.None);

        var sourcePeriod = (await ledger.ListPeriodsAsync(Tenant, new(Entity), CancellationToken.None))
            .Single(period => period.StartDate == new DateOnly(2026, 12, 1));
        Assert.True(await ledger.SetPeriodStatusAsync(Tenant, new(Entity), sourcePeriod.Id, PeriodStatus.Closed, actor, Guid.CreateVersion7(), CancellationToken.None));
        await Assert.ThrowsAsync<InventoryException>(() => inventory.ReverseOperationAsync(Tenant.Value, actor, Entity,
            first.OperationId, new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11), $"t33-closed-reversal:{Guid.CreateVersion7():N}"));

        var fiscalYear = await ledger.CreateFiscalYearAsync(Tenant, new(Entity),
            new CreateFiscalYearRequest($"T33-{Guid.CreateVersion7():N}", new(2031, 1, 1), new(2031, 12, 31)), CancellationToken.None);
        await ledger.CreatePeriodAsync(Tenant, new(Entity),
            new CreatePeriodRequest(fiscalYear.Id, "01", new(2031, 1, 1), new(2031, 1, 31), 1), CancellationToken.None);
        var reversal = await inventory.ReverseOperationAsync(Tenant.Value, actor, Entity, second.OperationId,
            new DateOnly(2031, 1, 1), new DateOnly(2031, 1, 1), reversalKey);

        var original = await ReadOperationAsync(connection, "t33-fixture", secondSourceDocument);
        var reversed = await ReadOperationAsync(connection, "inventory", second.OperationId, $"reverse:{reversalKey}");
        Assert.Equal(1m, original.BaseQuantity);
        Assert.Equal(40m, original.ValuationAmount);
        Assert.Equal(1m, reversed.BaseQuantity);
        Assert.Equal(40m, reversed.ValuationAmount);
        Assert.Equal(-1m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(signed_base_quantity),0) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, reversal));
        Assert.Equal(0m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(debit-credit),0) from finance_ledger.journal_entry_line l join finance_ledger.journal_entry e on e.tenant_id=l.tenant_id and e.id=l.journal_entry_id where l.tenant_id=$1 and e.source_reference like $2",
            Tenant.Value, $"inventory-reversal:%"));
        Assert.Equal("Reversed", await ScalarAsync(connection,
            "select status from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Tenant.Value, Entity, second.OperationId));
    }

    [Fact(DisplayName = "T46 IN33 bounded receipt workload records 1/20/100/500 lines and hot-product concurrency")]
    public async Task T46In33BoundedReceiptWorkloadProducesMeasuredEvidence()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var repository = factory.Services.GetRequiredService<InventoryRepository>();
        var warehouse = await ReadWarehouseAsync(connection);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var date = new DateOnly(2026, 12, 10);
        var measurements = new List<(int Lines, double Milliseconds)>();

        foreach (var lineCount in new[] { 1, 20, 100, 500 })
        {
            var requests = Enumerable.Range(0, lineCount).Select(index =>
                new ConfirmStockMovementRequest(component.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    component.UomId, 1m, date, date, $"t46:{lineCount}:{index}:{Guid.CreateVersion7():N}",
                    "t46-performance", Guid.CreateVersion7(), StockStatus.Available, UnitCost: 10m, CurrencyCode: "EGP")).ToArray();
            var timer = Stopwatch.StartNew();
            var committed = await repository.ReceiveBatchAsync(Tenant, actor, Entity, requests, Guid.CreateVersion7(), CancellationToken.None);
            timer.Stop();
            Assert.Equal(lineCount, committed.Count);
            measurements.Add((lineCount, timer.Elapsed.TotalMilliseconds));
        }

        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            repository.ReceiveBatchAsync(Tenant, actor, Entity,
                [new ConfirmStockMovementRequest(component.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    component.UomId, 1m, date, date, $"t46-hot:{index}:{Guid.CreateVersion7():N}",
                    "t46-hot-product", Guid.CreateVersion7(), StockStatus.Available, UnitCost: 10m, CurrencyCode: "EGP")],
                Guid.CreateVersion7(), CancellationToken.None)));
        Assert.Equal(8, concurrent.Sum(batch => batch.Count));
        Assert.Equal(8, concurrent.SelectMany(batch => batch).Select(result => result.OperationId).Distinct().Count());

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db);
        await using var plan = new NpgsqlCommand("explain (analyze, buffers, format text) select id,operation_id,signed_base_quantity from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 order by sequence desc limit 100", db);
        plan.Parameters.AddWithValue(Tenant.Value); plan.Parameters.AddWithValue(Entity); plan.Parameters.AddWithValue(component.VariantId);
        await using var reader = await plan.ExecuteReaderAsync();
        var planLines = new List<string>();
        while (await reader.ReadAsync()) planLines.Add(reader.GetString(0));
        output.WriteLine($"T46/IN33 workload database={new NpgsqlConnectionStringBuilder(connection).Database}; source=InventoryRepository.ReceiveBatchAsync; concurrency=8 hot-product commands; measurements={string.Join(", ", measurements.Select(item => $"{item.Lines} lines/{item.Milliseconds:F1}ms"))}");
        output.WriteLine($"T46/IN33 query-plan={string.Join(" | ", planLines)}");
        Assert.NotEmpty(planLines);
    }

    private static async Task<(Guid VariantId, Guid UomId)> ReadVariantAsync(string connection, string variant, string code)
    {
        var row = await ReadRowAsync(connection, "select pu.variant_id,pu.uom_id from foundation_catalog.product_uom pu join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id where pu.tenant_id=$1 and pu.variant_id=$2 and u.code=$3 and pu.is_base", Tenant.Value, Guid.Parse(variant), code);
        Assert.NotNull(row);
        return ((Guid)row![0], (Guid)row[1]);
    }

    private static async Task<(Guid? LotId, Guid? SerialId)> EnsureTrackingAsync(string connection, InventoryService inventory, Guid actor, Guid productVariantId, DateOnly date)
    {
        var tracking = (string)(await ScalarAsync(connection, "select tracking_mode from business_inventory.product_inventory_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", Tenant.Value, Entity, productVariantId))!;
        if (tracking == "Lot") return ((await inventory.CreateLotAsync(Tenant, actor, Entity, new CreateLotRequest(productVariantId, $"T30-{Guid.CreateVersion7():N}", date, null, "T30"), Guid.CreateVersion7(), CancellationToken.None)).Id, null);
        if (tracking == "Serial") return (null, (await inventory.CreateSerialAsync(Tenant, actor, Entity, new CreateSerialRequest(productVariantId, $"T30-{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None)).Id);
        return (null, null);
    }

    private static async Task<(Guid WarehouseId, Guid LocationId)> ReadWarehouseAsync(string connection)
    {
        var row = await ReadRowAsync(connection, "select id,default_location_id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by code limit 1", Tenant.Value, Entity);
        Assert.NotNull(row);
        return ((Guid)row![0], (Guid)row[1]);
    }

    private static async Task<Guid> ReadSupplierAsync(string connection) => (Guid)(await ScalarAsync(connection, "select p.id from foundation_directory.party p join foundation_directory.party_role r on r.tenant_id=p.tenant_id and r.party_id=p.id where p.tenant_id=$1 and r.role_code='Supplier' and p.status='Active' order by p.id limit 1", Tenant.Value))!;

    private static async Task<(Guid OperationId, decimal BaseQuantity, decimal ValuationAmount, string CurrencyCode)> ReadOperationAsync(string connection, string sourceModule, Guid sourceDocumentId, string? key = null)
    {
        var row = await ReadRowAsync(connection, "select o.id,m.base_quantity,abs(coalesce(sum(v.value_delta),0)),coalesce(max(v.currency_code),'EGP') from business_inventory.inventory_operation o join business_inventory.stock_movement_entry m on m.tenant_id=o.tenant_id and m.operation_id=o.id left join business_inventory.valuation_entry v on v.tenant_id=m.tenant_id and v.movement_id=m.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.source_module=$3 and o.source_document_id=$4 and ($5::text is null or o.idempotency_key=$5) group by o.id,m.base_quantity order by min(o.created_at) desc limit 1", Tenant.Value, Entity, sourceModule, sourceDocumentId, key ?? (object)DBNull.Value);
        Assert.NotNull(row);
        return ((Guid)row![0], (decimal)row[1], (decimal)row[2], (string)row[3]);
    }

    private static async Task<decimal> ReadPurchaseNetLineAsync(string connection, Guid lineId) => await ScalarDecimalAsync(connection, "select unit_price*received_quantity from business_purchasing.purchase_order_line where tenant_id=$1 and id=$2", Tenant.Value, lineId);
    private static async Task<long> CountAsync(string connection, string sql, params object[] values) => Convert.ToInt64(await ScalarAsync(connection, sql, values), CultureInfo.InvariantCulture);
    private static async Task<decimal> ScalarDecimalAsync(string connection, string sql, params object[] values) => Convert.ToDecimal(await ScalarAsync(connection, sql, values), CultureInfo.InvariantCulture);
    private static async Task<object?> ScalarAsync(string connection, string sql, params object[] values)
    {
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db);
        await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); return await command.ExecuteScalarAsync();
    }
    private static async Task<object[]?> ReadRowAsync(string connection, string sql, params object[] values)
    {
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db);
        await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]);
        await using var reader = await command.ExecuteReaderAsync(); if (!await reader.ReadAsync()) return null; var row = new object[reader.FieldCount]; reader.GetValues(row); return row;
    }
    private static async Task SetTenantAsync(NpgsqlConnection connection)
    { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1::text,false)", connection); command.Parameters.AddWithValue(Tenant.Value.ToString("D")); await command.ExecuteNonQueryAsync(); }
    private static WebApplicationFactory<Program> CreateFactory(string connection) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development").ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["TODIR_DATABASE_CONNECTION"] = connection, ["TODIR_RABBITMQ_HOST"] = string.Empty })).UseSetting("TODIR_DATABASE_CONNECTION", connection).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
    private static string RequireConnection()
    {
        var connection = Environment.GetEnvironmentVariable("TODIR_INVENTORY_OWNER_TEST_CONNECTION") ?? Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connection), "TODIR_INVENTORY_OWNER_TEST_CONNECTION is required.");
        var builder = new NpgsqlConnectionStringBuilder(connection);
        var database = builder.Database ?? string.Empty;
        Assert.True(database.Contains("acceptance", StringComparison.OrdinalIgnoreCase) || database.Contains("closure", StringComparison.OrdinalIgnoreCase) || database.Contains("owner", StringComparison.OrdinalIgnoreCase) || database.Contains("test", StringComparison.OrdinalIgnoreCase), $"Refusing non-disposable database '{database}'.");
        return builder.ConnectionString;
    }
}

[CollectionDefinition("Inventory owner financial acceptance", DisableParallelization = true)]
public sealed class InventoryOwnerFinancialAcceptanceGroup { }
