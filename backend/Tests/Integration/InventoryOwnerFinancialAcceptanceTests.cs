using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Services;
using Modules.Inventory.Repositories;
using Todir.Inventory.Contracts;
using Modules.Ledger.DTOs;
using Modules.Ledger.Entities;
using Modules.Ledger.Repositories;
using Modules.Planning;
using Modules.Quality.DTOs;
using Modules.Quality.Repositories;
using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Entities;
using Modules.Manufacturing.Repositories;
using Modules.Manufacturing.Services;
using Modules.Invoicing.DTOs;
using Modules.Invoicing.Services;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Entities;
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

    [Fact(DisplayName = "Purchasing supply does not treat order date as a promised delivery date")]
    public async Task PurchasingSupplyLeavesPromiseUnknownAndPreservesSourceIdentity()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var planning = factory.Services.GetRequiredService<PlanningRepository>();
        var product = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var supplier = await ReadSupplierAsync(connection);
        var bucketSeed = await ReadRowAsync(connection,
            "select plan_version_id,policy_id from business_planning.budget_control_bucket where tenant_id=$1 and legal_entity_id=$2 limit 1",
            Tenant.Value, Entity);
        Assert.NotNull(bucketSeed);
        var budgetBucket = await planning.CreateBucketAsync(Tenant,
            new BudgetBucketRequest((Guid)bucketSeed![0], (Guid)bucketSeed[1], Entity, new DateOnly(today.Year, today.Month, 1), "OPEX",
                JsonDocument.Parse("{}").RootElement, 100000m, "EGP"), CancellationToken.None);
        var purchaseOrderId = await purchasing.CreateAsync(Tenant, actor,
            new CreatePurchaseOrderRequest(Entity, null, supplier, "EGP", today, null, false,
                [new PurchaseOrderLineRequest(product.VariantId, product.UomId, "EA", "Undated purchase supply", 2m, 10m, "Owner-date acceptance")],
                BudgetBucketId: budgetBucket),
            canOverridePrice: true, Guid.CreateVersion7(), CancellationToken.None);
        var order = await purchasing.GetAsync(Tenant, Entity, purchaseOrderId, true, CancellationToken.None)
            ?? throw new InvalidOperationException("Purchase order source was not readable.");
        await purchasing.ApproveAsync(Tenant, actor, Entity, order.Id,
            new PurchaseOrderCommandRequest(order.Version, $"owner-date-approve:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        var approved = await purchasing.GetAsync(Tenant, Entity, order.Id, true, CancellationToken.None)
            ?? throw new InvalidOperationException("Approved purchase order source was not readable.");
        var line = Assert.Single(approved.Lines);

        var supplies = await purchasing.ListEligibleSupplyAsync(Tenant, Entity, today.AddDays(-1), today.AddDays(1), CancellationToken.None);
        var snapshot = Assert.Single(supplies, item => item.SourceDocumentId == approved.Id && item.SourceLineId == line.Id);
        Assert.Null(snapshot.ExpectedDate);
        Assert.Equal(2m, snapshot.RemainingQuantity);
        Assert.Equal("PurchaseOrder", snapshot.SupplyType);
        Assert.Equal(approved.Id.ToString("D"), snapshot.SourceReference);
    }

    [Fact(DisplayName = "T29 supplier return credit reconciles PO receipt, correction and Ledger once")]
    public async Task T29SupplierCreditReturnPostsExactFinancialCorrectionOnce()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var quality = factory.Services.GetRequiredService<QualityRepository>();
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var planning = factory.Services.GetRequiredService<PlanningRepository>();
        var warehouse = await CreateAcceptanceWarehouseAsync(inventory, actor);
        var product = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var supplier = await ReadSupplierAsync(connection);
        var qualityPlanId = (Guid)(await ScalarAsync(connection,
            "select id from business_quality.quality_plan where tenant_id=$1 and legal_entity_id=$2 and event_type='Receiving' and status='Active' order by id limit 1",
            Tenant.Value, Entity))!;
        if (await CountAsync(connection,
                "select count(*) from business_quality.quality_plan_applicability where tenant_id=$1 and plan_id=$2 and product_variant_id=$3",
                Tenant.Value, qualityPlanId, product.VariantId) == 0)
            await quality.CreateApplicabilityAsync(Tenant, actor, qualityPlanId,
                new CreateQualityApplicabilityRequest(product.VariantId), CancellationToken.None);
        await quality.SaveSupplierProfileAsync(Tenant, actor,
            new CreateSupplierProfileRequest(Entity, supplier, ReceivingInspectionRequired: true), CancellationToken.None);
        var budgetSeed = await ReadRowAsync(connection,
            "select plan_version_id,policy_id from business_planning.budget_control_bucket where tenant_id=$1 and legal_entity_id=$2 limit 1",
            Tenant.Value, Entity);
        Assert.NotNull(budgetSeed);
        var t29CostCategory = "T29-" + Guid.CreateVersion7().ToString("N");
        var budgetDimension = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, string> { ["costCategory"] = t29CostCategory })).RootElement;
        var budgetBucket = await planning.CreateBucketAsync(Tenant,
            new BudgetBucketRequest((Guid)budgetSeed![0], (Guid)budgetSeed[1], Entity, new DateOnly(today.Year, today.Month, 1), "OPEX",
                budgetDimension, 100000m, "EGP"), CancellationToken.None);
        var purchaseOrderId = await purchasing.CreateAsync(Tenant, actor,
            new CreatePurchaseOrderRequest(Entity, null, supplier, "EGP", today, null, false,
                [new PurchaseOrderLineRequest(product.VariantId, product.UomId, "EA", "T29 supplier credit source", 2m, 125m, "Approved T29 fixture price")],
                CostCategory: t29CostCategory, BudgetBucketId: budgetBucket),
            canOverridePrice: true, Guid.CreateVersion7(), CancellationToken.None);
        var order = await purchasing.GetAsync(Tenant, Entity, purchaseOrderId, true, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 purchase order was not readable.");
        await purchasing.ApproveAsync(Tenant, actor, Entity, order.Id,
            new PurchaseOrderCommandRequest(order.Version, $"t29-approve:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        order = await purchasing.GetAsync(Tenant, Entity, order.Id, true, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 approved purchase order was not readable.");
        var line = Assert.Single(order.Lines);
        var (lotId, serialId) = await EnsureTrackingAsync(connection, inventory, actor, product.VariantId, today);
        var firstReceipt = await purchasing.ReceiveAsync(Tenant, actor, Entity, order.Id,
            new ReceivePurchaseOrderRequest(Entity, order.Version, $"t29-receipt-first:{Guid.CreateVersion7():N}", today, today,
                [new PurchaseReceiptLineRequest(line.Id, product.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    product.UomId, 1m, lotId, serialId)]), Guid.CreateVersion7(), CancellationToken.None);
        Assert.NotEmpty(firstReceipt.ReceiptIds);
        Assert.Equal(1m, await ScalarDecimalAsync(connection,
            "select received_quantity from business_purchasing.purchase_order_line where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and id=$4",
            Tenant.Value, Entity, order.Id, line.Id));
        order = await purchasing.GetAsync(Tenant, Entity, order.Id, true, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 partially received purchase order was not readable.");
        var secondLotId = lotId;
        var secondSerialId = serialId;
        var trackingMode = (string)(await ScalarAsync(connection,
            "select tracking_mode from business_inventory.product_inventory_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, product.VariantId))!;
        if (trackingMode == "Lot")
        {
            secondLotId = (await inventory.CreateLotAsync(Tenant, actor, Entity,
                new CreateLotRequest(product.VariantId, $"T29-{Guid.CreateVersion7():N}", today, null, "T29 second receipt lot"),
                Guid.CreateVersion7(), CancellationToken.None)).Id;
        }
        if (trackingMode == "Serial")
        {
            secondSerialId = (await inventory.CreateSerialAsync(Tenant, actor, Entity,
                new CreateSerialRequest(product.VariantId, $"T29-{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None)).Id;
        }
        var secondReceipt = await purchasing.ReceiveAsync(Tenant, actor, Entity, order.Id,
            new ReceivePurchaseOrderRequest(Entity, order.Version, $"t29-receipt-second:{Guid.CreateVersion7():N}", today, today,
                [new PurchaseReceiptLineRequest(line.Id, product.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    product.UomId, 1m, secondLotId, secondSerialId)]), Guid.CreateVersion7(), CancellationToken.None);
        Assert.NotEmpty(secondReceipt.ReceiptIds);
        Assert.Equal(2m, await ScalarDecimalAsync(connection,
            "select received_quantity from business_purchasing.purchase_order_line where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and id=$4",
            Tenant.Value, Entity, order.Id, line.Id));

        var qualityInspectionId = (Guid)(await ScalarAsync(connection,
            "select id from business_quality.inspection where tenant_id=$1 and legal_entity_id=$2 and source_document_id=$3 and event_type='Receiving' order by created_at desc limit 1",
            Tenant.Value, Entity, order.Id))!;

        order = await purchasing.GetAsync(Tenant, Entity, order.Id, true, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 received purchase order was not readable.");
        var invoiceId = await purchasing.CreateSupplierInvoiceAsync(Tenant, actor, actor, Entity, order.Id,
            new CreateSupplierInvoiceRequest(order.Version, $"t29-vendor-bill:{Guid.CreateVersion7():N}", today, today, today,
                $"T29-{Guid.CreateVersion7():N}", [new PurchaseInvoiceLineRequest(line.Id, 2m)]), Guid.CreateVersion7(), CancellationToken.None);
        var originalDraft = await invoicing.GetDraftAsync(Tenant, Entity, invoiceId, CancellationToken.None);
        var originalPreview = await invoicing.PreviewAsync(Tenant, Entity, invoiceId, CancellationToken.None);
        Assert.True(originalPreview.ReadyToFinalize, string.Join("; ", originalPreview.Blockers.Select(item => item.Code)));
        var originalLine = Assert.Single(originalPreview.Lines);
        var originalFinalized = await invoicing.FinalizeAsync(Tenant, actor, actor, invoiceId, Entity,
            new InvoiceFinalizationRequest(originalDraft.Version, $"t29-finalize-bill:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        order = await purchasing.GetAsync(Tenant, Entity, order.Id, true, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 invoiced purchase order was not readable.");

        var returnKey = $"t29-supplier-credit:{Guid.CreateVersion7():N}";
        var returnPayload = new CreateSupplierReturnRequest(order.Version, "SupplierCredit", "T29 partial supplier credit",
            [new SupplierReturnLineRequest(line.Id, 1m, product.VariantId, product.UomId, warehouse.WarehouseId, warehouse.LocationId, lotId, serialId)],
            OriginalInvoiceId: originalFinalized.InvoiceId, IdempotencyKey: returnKey);
        var returnId = await purchasing.CreateReturnAsync(Tenant, actor, Entity, order.Id, returnPayload, CancellationToken.None);
        Assert.Equal(returnId, await purchasing.CreateReturnAsync(Tenant, actor, Entity, order.Id, returnPayload, CancellationToken.None));
        await Assert.ThrowsAsync<PurchasingException>(() => purchasing.CreateReturnAsync(Tenant, actor, Entity, order.Id,
            returnPayload with { Reason = "Conflicting replay intent" }, CancellationToken.None));
        var returnRequest = await purchasing.GetReturnAsync(Tenant, Entity, returnId, CancellationToken.None)
            ?? throw new InvalidOperationException("T29 return request was not readable.");
        await purchasing.ApproveReturnAsync(Tenant, actor, Entity, returnId, returnRequest.Version, CancellationToken.None);
        var executedReturn = await purchasing.ExecuteReturnAsync(Tenant, actor, actor, Entity, returnId, CancellationToken.None);
        Assert.Equal("Executed", executedReturn.State);
        Assert.NotNull(executedReturn.CreditNoteId);

        var creditDraft = await invoicing.GetDraftAsync(Tenant, Entity, executedReturn.CreditNoteId!.Value, CancellationToken.None);
        Assert.Equal("CreditNote", creditDraft.DocumentType.ToString());
        Assert.Equal("Payable", creditDraft.Direction.ToString());
        var creditPreview = await invoicing.PreviewAsync(Tenant, Entity, creditDraft.Id, CancellationToken.None);
        Assert.True(creditPreview.ReadyToFinalize, string.Join("; ", creditPreview.Blockers.Select(item => item.Code)));
        var creditedLine = Assert.Single(creditPreview.Lines);
        static decimal Amount(string value) => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);
        Assert.Equal(1m, Amount(creditedLine.Quantity));
        Assert.Equal(125m, Amount(creditedLine.FinalUnitPrice));
        Assert.Equal(Amount(originalLine.NetAmount) / 2m, Amount(creditedLine.NetAmount));
        Assert.Equal(Amount(originalLine.TaxAmount) / 2m, Amount(creditedLine.TaxAmount));
        Assert.Equal(Amount(originalLine.GrossAmount) / 2m, Amount(creditedLine.GrossAmount));

        var finalizedCredit = await invoicing.FinalizeAsync(Tenant, actor, actor, creditDraft.Id, Entity,
            new InvoiceFinalizationRequest(creditDraft.Version, $"t29-finalize-credit:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Finalized", finalizedCredit.Lifecycle);
        Assert.Equal(Amount(originalFinalized.Totals.NetAmount) / 2m, Amount(finalizedCredit.Totals.NetAmount));
        Assert.Equal(Amount(originalFinalized.Totals.TaxAmount) / 2m, Amount(finalizedCredit.Totals.TaxAmount));
        Assert.Equal(Amount(originalFinalized.Totals.GrossAmount) / 2m, Amount(finalizedCredit.Totals.GrossAmount));
        Assert.Equal("Executed", (await purchasing.ExecuteReturnAsync(Tenant, actor, actor, Entity, returnId, CancellationToken.None)).State);
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_purchasing.purchase_return_link where tenant_id=$1 and legal_entity_id=$2 and return_request_id=$3 and invoice_id=$4 and inventory_operation_id is null",
            Tenant.Value, Entity, returnId, finalizedCredit.InvoiceId));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and source_module='invoicing' and source_reference=$3 and fact_type='VendorCreditNotePosted' and status='Posted'",
            Tenant.Value, Entity, finalizedCredit.InvoiceId.ToString("D")));
        var creditJournal = await ReadRowAsync(connection, """
            select e.id,count(l.id),coalesce(sum(l.debit),0),coalesce(sum(l.credit),0),coalesce(sum(l.debit-l.credit),0)
            from finance_ledger.accounting_fact f
            join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.legal_entity_id=f.legal_entity_id and e.fact_id=f.id
            join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.legal_entity_id=e.legal_entity_id and l.journal_entry_id=e.id
            where f.tenant_id=$1 and f.legal_entity_id=$2 and f.source_module='invoicing' and f.source_reference=$3 and f.fact_type='VendorCreditNotePosted'
            group by e.id
            """, Tenant.Value, Entity, finalizedCredit.InvoiceId.ToString("D"));
        Assert.NotNull(creditJournal);
        Assert.True(Convert.ToInt64(creditJournal![1], CultureInfo.InvariantCulture) >= 2);
        Assert.Equal(Amount(finalizedCredit.Totals.GrossAmount), Convert.ToDecimal(creditJournal[2], CultureInfo.InvariantCulture));
        Assert.Equal(Amount(finalizedCredit.Totals.GrossAmount), Convert.ToDecimal(creditJournal[3], CultureInfo.InvariantCulture));
        Assert.Equal(0m, Convert.ToDecimal(creditJournal[4], CultureInfo.InvariantCulture));
        Assert.Equal(2m, await ScalarDecimalAsync(connection,
            "select received_quantity from business_purchasing.purchase_order_line where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3 and id=$4",
            Tenant.Value, Entity, order.Id, line.Id));

        var availableBeforeQualityReturn = await ScalarDecimalAsync(connection,
            "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5",
            Tenant.Value, Entity, product.VariantId, warehouse.WarehouseId, warehouse.LocationId);
        await inventory.ChangeQualityStatusAsync(Tenant.Value, actor, new Shared.Contracts.Quality.InventoryQualityStatusRequest(
            Entity, product.VariantId, warehouse.WarehouseId, warehouse.LocationId, product.UomId, 1m,
            "QualityHold", "Available", today, today, $"t29-quality-release:{Guid.CreateVersion7():N}", secondLotId, secondSerialId), CancellationToken.None);
        var restriction = await quality.CreateRestrictionAsync(Tenant, actor,
            new CreateRestrictionRequest("QualityHold", "T29", product.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                LotId: secondLotId, SerialId: secondSerialId, Quantity: 1m, UnitOfMeasureId: product.UomId,
                InspectionId: qualityInspectionId), Entity, CancellationToken.None);
        var disposition = await quality.CreateDispositionAsync(Tenant, actor, Entity,
            new CreateDispositionRequest("Return", "T29 approved physical supplier return", qualityInspectionId, 1m,
                UnitOfMeasureId: product.UomId, RestrictionId: restriction.Id), CancellationToken.None);
        var independentApprover = Guid.CreateVersion7();
        await quality.ApproveDispositionAsync(Tenant, independentApprover, disposition.Id,
            new ApproveDispositionRequest("Independent T29 return approval"), CancellationToken.None);
        var physicalReturn = await quality.ExecuteDispositionAsync(Tenant, actor, disposition.Id, CancellationToken.None);
        var physicalReturnReplay = await quality.ExecuteDispositionAsync(Tenant, independentApprover, disposition.Id, CancellationToken.None);
        Assert.Equal("Executed", physicalReturn.State);
        Assert.Equal(physicalReturn.OwnerOperationId, physicalReturnReplay.OwnerOperationId);
        Assert.Equal(availableBeforeQualityReturn - 1m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5",
            Tenant.Value, Entity, product.VariantId, warehouse.WarehouseId, warehouse.LocationId));
        var qualityReturnRow = await ReadRowAsync(connection, """
            select r.id,r.resolution,r.state,r.credit_note_id,l.inventory_operation_id,m.signed_base_quantity,
                   qd.owner_operation_id,qd.state
              from business_quality.quality_disposition qd
              join business_purchasing.supplier_return_request r on r.tenant_id=qd.tenant_id and r.idempotency_key=qd.owner_idempotency_key
              join business_purchasing.purchase_return_link l on l.tenant_id=r.tenant_id and l.return_request_id=r.id
              join business_inventory.stock_movement_entry m on m.tenant_id=l.tenant_id and m.legal_entity_id=l.legal_entity_id and m.operation_id=l.inventory_operation_id
             where qd.tenant_id=$1 and qd.id=$2
            """, Tenant.Value, disposition.Id);
        Assert.NotNull(qualityReturnRow);
        Assert.Equal("PhysicalReturn", (string)qualityReturnRow![1]);
        Assert.Equal("Executed", (string)qualityReturnRow[2]);
        Assert.True(qualityReturnRow[3] is DBNull, "A physical Quality return must not be treated as a second commercial credit.");
        Assert.Equal(physicalReturn.OwnerOperationId, (Guid)qualityReturnRow[4]);
        Assert.Equal(-1m, (decimal)qualityReturnRow[5]);
        Assert.Equal(physicalReturn.OwnerOperationId, (Guid)qualityReturnRow[6]);
        Assert.Equal("Executed", (string)qualityReturnRow[7]);
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='purchasing' and source_document_id=(select id from business_purchasing.supplier_return_request where tenant_id=$1 and idempotency_key=$3) and status='Confirmed'",
            Tenant.Value, Entity, $"quality-disposition:{disposition.Id:D}"));

    }

    [Fact(DisplayName = "T34 separate UOM quantities and fail closed on mixed currency without side effects")]
    public async Task T34MixedUnitsAndCurrenciesRemainSeparated()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var warehouse = await CreateAcceptanceWarehouseAsync(inventory, actor);
        var eachProduct = await ReadAlternativeVariantAsync(connection, "EA");
        var weightProduct = await ReadAlternativeVariantAsync(connection, "KG", eachProduct.VariantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        foreach (var product in new[] { eachProduct, weightProduct })
        {
            await inventory.SaveProfileAsync(Tenant, actor, Entity,
                new CreateInventoryProfileRequest(product.VariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                    ValuationMode.Perpetual, CostingMethod.MovingAverage, NegativeStockPolicy.Disallow,
                    warehouse.WarehouseId, ReservationMode.Disabled), Guid.CreateVersion7(), CancellationToken.None);
        }

        var eachDocument = Guid.CreateVersion7();
        var eachKey = $"t34-each:{Guid.CreateVersion7():N}";
        var eachReceipt = await inventory.ReceiveAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(eachProduct.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                eachProduct.UomId, 2m, today, today, eachKey, "inventory-t34", eachDocument,
                UnitCost: 10m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, CancellationToken.None);
        Assert.Equal("Confirmed", eachReceipt.Status);

        var weightDocument = Guid.CreateVersion7();
        var weightKey = $"t34-weight:{Guid.CreateVersion7():N}";
        var weightReceipt = await inventory.ReceiveAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(weightProduct.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                weightProduct.UomId, 3m, today, today, weightKey, "inventory-t34", weightDocument,
                UnitCost: 20m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, CancellationToken.None);
        Assert.Equal("Confirmed", weightReceipt.Status);

        var eachValuation = await inventory.GetValuationAsync(Tenant.Value,
            new InventoryValuationQuery(Entity, eachProduct.VariantId, today), CancellationToken.None);
        var weightValuation = await inventory.GetValuationAsync(Tenant.Value,
            new InventoryValuationQuery(Entity, weightProduct.VariantId, today), CancellationToken.None);
        Assert.NotNull(eachValuation);
        Assert.NotNull(weightValuation);
        Assert.Equal(2m, eachValuation!.Quantity);
        Assert.Equal(20m, eachValuation.CarryingValue);
        Assert.Equal("EGP", eachValuation.CurrencyCode.Trim());
        Assert.Equal(3m, weightValuation!.Quantity);
        Assert.Equal(60m, weightValuation.CarryingValue);
        Assert.Equal("EGP", weightValuation.CurrencyCode.Trim());
        Assert.NotEqual(eachProduct.UomId, weightProduct.UomId);
        Assert.Equal("EA", (string)(await ScalarAsync(connection,
            "select u.code from foundation_catalog.product_uom pu join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id where pu.tenant_id=$1 and pu.variant_id=$2 and pu.is_base",
            Tenant.Value, eachProduct.VariantId))!);
        Assert.Equal("KG", (string)(await ScalarAsync(connection,
            "select u.code from foundation_catalog.product_uom pu join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id where pu.tenant_id=$1 and pu.variant_id=$2 and pu.is_base",
            Tenant.Value, weightProduct.VariantId))!);
        var eachBalances = await inventory.GetBalancesAsync(Tenant, Entity, eachProduct.VariantId, warehouse.WarehouseId, 20, CancellationToken.None);
        var weightBalances = await inventory.GetBalancesAsync(Tenant, Entity, weightProduct.VariantId, warehouse.WarehouseId, 20, CancellationToken.None);
        Assert.Equal(2m, Assert.Single(eachBalances).OnHandBaseQuantity);
        Assert.Equal(3m, Assert.Single(weightBalances).OnHandBaseQuantity);

        var rejectedKey = $"t34-usd:{Guid.CreateVersion7():N}";
        var rejectedDocument = Guid.CreateVersion7();
        var currencyError = await Assert.ThrowsAsync<Modules.Inventory.Entities.InventoryException>(() => inventory.ReceiveAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(eachProduct.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                eachProduct.UomId, 1m, today, today, rejectedKey, "inventory-t34", rejectedDocument,
                UnitCost: 10m, CurrencyCode: "USD"), Guid.CreateVersion7(), null, CancellationToken.None));
        Assert.Equal("inventory.valuation_currency_mismatch", currencyError.Code);
        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",
            Tenant.Value, Entity, rejectedKey));
        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and source_document_id=$3",
            Tenant.Value, Entity, rejectedDocument));
        var eachAfterRejectedCurrency = await inventory.GetValuationAsync(Tenant.Value,
            new InventoryValuationQuery(Entity, eachProduct.VariantId, today), CancellationToken.None);
        Assert.Equal(20m, eachAfterRejectedCurrency!.CarryingValue);
        Assert.Equal(2m, eachAfterRejectedCurrency.Quantity);
    }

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

        var warehouse = await CreateAcceptanceWarehouseAsync(inventory, actor);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var output = await ReadVariantAsync(connection, "772a9b8f-70c9-b156-a57e-16b39b602e58", "KG");
        var catalogMaster = factory.Services.GetRequiredService<Modules.Catalog.Services.CatalogMasterDataService>();
        var catalogDetail = factory.Services.GetRequiredService<Modules.Catalog.Services.CatalogDetailService>();
        var outputTemplateId = (Guid)(await ScalarAsync(connection, "select product_template_id from foundation_catalog.product_variant where tenant_id=$1 and id=$2", Tenant.Value, output.VariantId))!;
        var gramUom = await catalogMaster.CreateUomAsync(Tenant,
            new Modules.Catalog.DTOs.CreateUomRequest($"T30G{Guid.CreateVersion7():N}"[..9], "جرام اختبار T30", "T30 test gram", Modules.Catalog.Entities.UomDimension.Mass, true, 3), CancellationToken.None);
        var outputGramUom = await catalogDetail.AddUomAsync(Tenant, outputTemplateId, output.VariantId,
            new Modules.Catalog.DTOs.AddProductUomRequest(gramUom.Id, 0.001m, new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))),
            CancellationToken.None, Entity);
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
                [new PurchaseOrderLineRequest(component.VariantId, component.UomId, "EA", "T30 valued component", 20m, 2.5m, "T30 independent fixture")], BudgetBucketId: budgetBucketId),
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
                [new PurchaseReceiptLineRequest(purchasedLine.Id, purchasedProduct, warehouse.WarehouseId, warehouse.LocationId, purchasedUom, 20m, LotId: purchasedLot, SerialId: purchasedSerial)]),
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.NotEmpty(receipt.ReceiptIds);

        var purchaseOperation = await ReadOperationAsync(connection, "purchasing", purchase.Id);
        Assert.Equal(20m, purchaseOperation.BaseQuantity);
        Assert.Equal(50m, purchaseOperation.ValuationAmount);
        Assert.Equal("EGP", purchaseOperation.CurrencyCode);
        Assert.Equal(50m, await ReadPurchaseNetLineAsync(connection, purchasedLine.Id));
        var expectedIssueValue = await ComputeExpectedIssueValueAsync(connection, component.VariantId, 10m);

        // Manufacturing owns the BOM/order lifecycle while Inventory owns physical and valuation effects.
        var plant = (await manufacturing.CreatePlantAsync(Tenant, actor,
            new CreatePlantRequest(Entity, $"T30-{Guid.CreateVersion7():N}"[..12], "T30 acceptance production site"), CancellationToken.None)).Id;
        await using (var scopeConnection = new NpgsqlConnection(connection))
        {
            await scopeConnection.OpenAsync();
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", scopeConnection))
            {
                tenantContext.Parameters.AddWithValue(Tenant.Value.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var warehouseScope = new NpgsqlCommand("insert into business_manufacturing.plant_warehouse_scope(tenant_id,id,plant_id,warehouse_id,active) values($1,$2,$3,$4,true)", scopeConnection);
            warehouseScope.Parameters.AddWithValue(Tenant.Value); warehouseScope.Parameters.AddWithValue(Guid.CreateVersion7());
            warehouseScope.Parameters.AddWithValue(plant); warehouseScope.Parameters.AddWithValue(warehouse.WarehouseId);
            await warehouseScope.ExecuteNonQueryAsync();
        }
        var allocationPlant = (await manufacturing.CreatePlantAsync(Tenant, actor,
            new CreatePlantRequest(Entity, $"TA{Guid.CreateVersion7():N}"[..12], "T30 output allocation site"), CancellationToken.None)).Id;
        await using (var scopeConnection = new NpgsqlConnection(connection))
        {
            await scopeConnection.OpenAsync();
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", scopeConnection))
            {
                tenantContext.Parameters.AddWithValue(Tenant.Value.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var warehouseScope = new NpgsqlCommand("insert into business_manufacturing.plant_warehouse_scope(tenant_id,id,plant_id,warehouse_id,active) values($1,$2,$3,$4,true)", scopeConnection);
            warehouseScope.Parameters.AddWithValue(Tenant.Value); warehouseScope.Parameters.AddWithValue(Guid.CreateVersion7());
            warehouseScope.Parameters.AddWithValue(allocationPlant); warehouseScope.Parameters.AddWithValue(warehouse.WarehouseId);
            await warehouseScope.ExecuteNonQueryAsync();
        }
        var multiOutputFormula = await manufacturing.CreateFormulaAsync(Tenant, actor,
            new Modules.Manufacturing.DTOs.CreateFormulaRequest(output.VariantId, $"T30-MULTI-{Guid.CreateVersion7():N}", "T30 multi-output allocation guard"), CancellationToken.None);
        var byProduct = await ReadAlternativeVariantAsync(connection, "EA", component.VariantId, output.VariantId);
        var configuredByProduct = await inventory.SaveProfileAsync(Tenant, actor, Entity,
            new CreateInventoryProfileRequest(byProduct.VariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.Perpetual, CostingMethod.FIFO, NegativeStockPolicy.Disallow, warehouse.WarehouseId,
                ReservationMode.Disabled), Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(ValuationMode.Perpetual, configuredByProduct.Valuation);
        Assert.Equal(CostingMethod.FIFO, configuredByProduct.Costing);
        var multiOutputVersion = await manufacturing.CreateFormulaVersionAsync(Tenant, actor, multiOutputFormula.Id,
            new CreateFormulaVersionRequest(today, null, 1m, "KG",
                [new FormulaIngredientRequest(component.VariantId, 1m, "EA")],
                [new FormulaOutputRequest(output.VariantId, "Primary", 1m, "KG", "Percentage"),
                 new FormulaOutputRequest(component.VariantId, "CoProduct", 2m, "EA", "Percentage"),
                 new FormulaOutputRequest(byProduct.VariantId, "ByProduct", 1m, "EA", "Residual")]), CancellationToken.None);
        var multiOutputDefinition = await manufacturing.CreateDefinitionAsync(Tenant, actor,
            new CreateProductionDefinitionRequest(Entity, allocationPlant, output.VariantId, "ProcessBatch", null, multiOutputVersion.Id, null, today, null, null, null), CancellationToken.None);
        var multiOutputOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, allocationPlant, output.VariantId, 1m, "KG", today, ProductionDefinitionId: multiOutputDefinition.Id), Guid.CreateVersion7(), CancellationToken.None);
        Assert.True(await manufacturing.IsOutputWarehouseInPlantScopeAsync(Tenant, multiOutputOrder.Id, warehouse.WarehouseId, CancellationToken.None));
        var outOfScopeWarehouse = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-output-scope:{Guid.CreateVersion7():N}",
                WarehouseId: Guid.CreateVersion7(), LocationId: warehouse.LocationId, EnteredUomId: output.UomId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_warehouse_out_of_scope", outOfScopeWarehouse.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, multiOutputOrder.Id));
        multiOutputOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, multiOutputOrder.Id, "release", multiOutputOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.TransitionProductionOrderAsync(Tenant, actor, multiOutputOrder.Id, "start", multiOutputOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var multiOutputCostFact = new RecordCostFactRequest("Acceptance", $"T30-MULTI:{Guid.CreateVersion7():N}", "Material", 25m, "EGP", 1m, today, $"t30-multi-output-cost:{Guid.CreateVersion7():N}");
        await manufacturing.RecordCostFactAsync(Tenant, actor, multiOutputOrder.Id, multiOutputCostFact, CancellationToken.None);
        var costFactCountBeforeReplay = await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, multiOutputOrder.Id);
        var costOrderVersionBeforeReplay = Convert.ToInt64(await ScalarAsync(connection, "select row_version from business_manufacturing.production_order where tenant_id=$1 and id=$2", Tenant.Value, multiOutputOrder.Id), CultureInfo.InvariantCulture);
        await manufacturing.RecordCostFactAsync(Tenant, actor, multiOutputOrder.Id, multiOutputCostFact, CancellationToken.None);
        Assert.Equal(costFactCountBeforeReplay, await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, multiOutputOrder.Id));
        Assert.Equal(costOrderVersionBeforeReplay, Convert.ToInt64(await ScalarAsync(connection, "select row_version from business_manufacturing.production_order where tenant_id=$1 and id=$2", Tenant.Value, multiOutputOrder.Id), CultureInfo.InvariantCulture));
        var changedCostFactReplay = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.RecordCostFactAsync(Tenant, actor,
            multiOutputOrder.Id, multiOutputCostFact with { Amount = 26m }, CancellationToken.None));
        Assert.Equal("manufacturing.idempotency_conflict", changedCostFactReplay.Code);
        Assert.Equal(costFactCountBeforeReplay, await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, multiOutputOrder.Id));
        var allocatedPrimary = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-multi-primary:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId,
                LocationId: warehouse.LocationId, EnteredUomId: output.UomId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_allocation_required", allocatedPrimary.Code);
        var unallocatedByProduct = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            new OutputReportRequest(1m, "EA", OutputType: "ByProduct", IdempotencyKey: $"t30-multi-byproduct:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: byProduct.UomId, ProductVariantId: byProduct.VariantId, EffectiveDate: today),
            Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_allocation_required", unallocatedByProduct.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, multiOutputOrder.Id));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, multiOutputOrder.Id));

        // Drive allocation through Manufacturing's owner services and each receipt
        // through the real Inventory capability. Inventory remains the sole owner of
        // receipt valuation and its Ledger facts.
        var policyCreator = Guid.CreateVersion7();
        var policyApprover = Guid.CreateVersion7();
        var policy = await manufacturing.CreateOutputCostAllocationPolicyAsync(Tenant, policyCreator, Entity, allocationPlant,
            new CreateOutputCostAllocationPolicyRequest(today, "AssignToOutput", "RetainInWip",
            [
                new("Good", output.VariantId, 1m, "FixedValue", 12.5m),
                new("CoProduct", component.VariantId, 2m, "Percentage", 25m),
                new("ByProduct", byProduct.VariantId, 1m, "Residual", 0m)
            ]), CancellationToken.None);
        Assert.Equal("EGP", policy.CurrencyCode);
        Assert.Equal("Draft", policy.State);
        var selfApproval = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.ApproveOutputCostAllocationPolicyAsync(
            Tenant, policyCreator, Entity, allocationPlant, policy.Id, CancellationToken.None));
        Assert.Equal("manufacturing.output_allocation_policy_self_approval_forbidden", selfApproval.Code);
        var approvedPolicy = await manufacturing.ApproveOutputCostAllocationPolicyAsync(
            Tenant, policyApprover, Entity, allocationPlant, policy.Id, CancellationToken.None);
        Assert.Equal("Approved", approvedPolicy.State);
        Assert.Equal(policy.Version, approvedPolicy.Version);
        var discoveredPolicies = await manufacturing.ListOutputCostAllocationPoliciesAsync(
            Tenant, Entity, allocationPlant, 100, CancellationToken.None);
        Assert.Contains(discoveredPolicies, item => item.Id == policy.Id && item.Lines.Count == 3);

        var goodPartialRequest = new OutputReportRequest(0.5m, "KG", IdempotencyKey: $"t30-d13-good-partial:{Guid.CreateVersion7():N}",
            WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId,
            ProductVariantId: output.VariantId, EffectiveDate: today);
        var goodPartial = await execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id, goodPartialRequest,
            Guid.CreateVersion7(), CancellationToken.None);
        var goodPartialReplay = await execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id, goodPartialRequest,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(goodPartial.Id, goodPartialReplay.Id);
        var coProductOutput = await execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            new OutputReportRequest(2m, "EA", OutputType: "CoProduct", IdempotencyKey: $"t30-d13-co:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId,
                ProductVariantId: component.VariantId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None);
        var (byProductLotId, byProductSerialId) = await EnsureTrackingAsync(connection, inventory, actor,
            byProduct.VariantId, today);
        var byProductOutput = await execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            new OutputReportRequest(1m, "EA", OutputType: "ByProduct", IdempotencyKey: $"t30-d13-by:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: byProduct.UomId,
                ProductVariantId: byProduct.VariantId, EffectiveDate: today, LotId: byProductLotId, SerialId: byProductSerialId),
            Guid.CreateVersion7(), CancellationToken.None);
        // Complete the required co-products before the final good output closes
        // this production order's primary ordered quantity.
        var goodFinal = await execution.ReportOutputAsync(Tenant, actor, multiOutputOrder.Id,
            goodPartialRequest with { Quantity = 0.5m, IdempotencyKey = $"t30-d13-good-final:{Guid.CreateVersion7():N}" },
            Guid.CreateVersion7(), CancellationToken.None);

        var expectedD13Values = new Dictionary<Guid, decimal>
        {
            [goodPartial.Id] = 6.25m,
            [goodFinal.Id] = 6.25m,
            [coProductOutput.Id] = 6.25m,
            [byProductOutput.Id] = 6.25m
        };
        foreach (var (outputId, expectedValue) in expectedD13Values)
        {
            var persisted = await ReadRowAsync(connection, """
                select o.final_value,a.allocated_amount,o.allocation_policy_id,o.allocation_policy_version,
                       o.allocation_policy_line_id,o.inventory_receipt_status
                  from business_manufacturing.production_output o
                  join business_manufacturing.production_cost_allocation a on a.tenant_id=o.tenant_id and a.output_id=o.id
                 where o.tenant_id=$1 and o.id=$2
                """, Tenant.Value, outputId);
            Assert.NotNull(persisted);
            Assert.Equal(expectedValue, Convert.ToDecimal(persisted![0], CultureInfo.InvariantCulture));
            Assert.Equal(expectedValue, Convert.ToDecimal(persisted[1], CultureInfo.InvariantCulture));
            Assert.Equal(policy.Id, (Guid)persisted[2]);
            Assert.Equal(policy.Version, Convert.ToInt32(persisted[3], CultureInfo.InvariantCulture));
            Assert.NotEqual(Guid.Empty, (Guid)persisted[4]);
            Assert.Equal("Committed", (string)persisted[5]);

            var idempotencyKey = (string)(await ScalarAsync(connection,
                "select idempotency_key from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, outputId))!;
            var operation = await ReadOperationAsync(connection, "manufacturing", multiOutputOrder.Id, idempotencyKey);
            Assert.Equal(expectedValue, operation.ValuationAmount);
            Assert.Equal("EGP", operation.CurrencyCode);
            var ledgerResult = await ReadRowAsync(connection, """
                select count(distinct f.id),count(distinct e.id),count(l.id),coalesce(sum(l.debit),0),coalesce(sum(l.credit),0)
                  from business_inventory.valuation_entry v
                  join business_inventory.stock_movement_entry m on m.tenant_id=v.tenant_id and m.id=v.movement_id
                  join finance_ledger.accounting_fact f on f.tenant_id=v.tenant_id and f.id=v.accounting_fact_id and f.status='Posted'
                  join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id
                  join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.journal_entry_id=e.id
                 where v.tenant_id=$1 and v.operation_id=$2
                """, Tenant.Value, operation.OperationId);
            Assert.NotNull(ledgerResult);
            Assert.Equal(1L, Convert.ToInt64(ledgerResult![0], CultureInfo.InvariantCulture));
            Assert.Equal(1L, Convert.ToInt64(ledgerResult[1], CultureInfo.InvariantCulture));
            Assert.True(Convert.ToInt64(ledgerResult[2], CultureInfo.InvariantCulture) >= 2);
            Assert.Equal(expectedValue, Convert.ToDecimal(ledgerResult[3], CultureInfo.InvariantCulture));
            Assert.Equal(expectedValue, Convert.ToDecimal(ledgerResult[4], CultureInfo.InvariantCulture));
        }
        Assert.Equal(4L, await CountAsync(connection,
            "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed'",
            Tenant.Value, multiOutputOrder.Id));
        Assert.Equal(4L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3",
            Tenant.Value, Entity, multiOutputOrder.Id));
        var cumulativeD13Allocation = await ScalarDecimalAsync(connection,
            "select coalesce(sum(allocated_amount),0) from business_manufacturing.production_cost_allocation where tenant_id=$1 and production_order_id=$2",
            Tenant.Value, multiOutputOrder.Id);
        Assert.Equal(25m, cumulativeD13Allocation);
        Assert.True(cumulativeD13Allocation <= (await manufacturing.GetProductionCostAsync(Tenant, multiOutputOrder.Id, CancellationToken.None)).TotalCost);

        // A second order on the same plant and policy owns independent cumulative
        // quantity/value totals. The same authorized 25 EGP is allocated once to
        // each order; prior output from the first order must not exhaust its rules.
        var secondAllocationOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, allocationPlant, output.VariantId, 2m, "KG", today,
                ProductionDefinitionId: multiOutputDefinition.Id), Guid.CreateVersion7(), CancellationToken.None);
        secondAllocationOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor,
            secondAllocationOrder.Id, "release", secondAllocationOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        secondAllocationOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor,
            secondAllocationOrder.Id, "start", secondAllocationOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, secondAllocationOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-MULTI-SECOND:{Guid.CreateVersion7():N}", "Material", 25m,
                "EGP", 1m, today, $"t30-multi-second-cost:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var secondGood = await execution.ReportOutputAsync(Tenant, actor, secondAllocationOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-d13-second-good:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId,
                ProductVariantId: output.VariantId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None);
        var nextPolicy = await manufacturing.CreateOutputCostAllocationPolicyAsync(Tenant, Guid.CreateVersion7(), Entity,
            allocationPlant, new CreateOutputCostAllocationPolicyRequest(today.AddDays(1), "AssignToOutput", "RetainInWip",
            [
                new("Good", output.VariantId, 1m, "FixedValue", 10m),
                new("CoProduct", component.VariantId, 2m, "Percentage", 25m),
                new("ByProduct", byProduct.VariantId, 1m, "Residual", 0m)
            ]), CancellationToken.None);
        var approvedNextPolicy = await manufacturing.ApproveOutputCostAllocationPolicyAsync(Tenant, Guid.CreateVersion7(),
            Entity, allocationPlant, nextPolicy.Id, CancellationToken.None);
        Assert.Equal("Approved", approvedNextPolicy.State);
        var secondCoProduct = await execution.ReportOutputAsync(Tenant, actor, secondAllocationOrder.Id,
            new OutputReportRequest(2m, "EA", OutputType: "CoProduct", IdempotencyKey: $"t30-d13-second-co:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId,
                ProductVariantId: component.VariantId, EffectiveDate: today.AddDays(1)), Guid.CreateVersion7(), CancellationToken.None);
        var (secondByProductLot, secondByProductSerial) = await EnsureTrackingAsync(connection, inventory, actor,
            byProduct.VariantId, today);
        var secondByProduct = await execution.ReportOutputAsync(Tenant, actor, secondAllocationOrder.Id,
            new OutputReportRequest(1m, "EA", OutputType: "ByProduct", IdempotencyKey: $"t30-d13-second-by:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: byProduct.UomId,
                ProductVariantId: byProduct.VariantId, EffectiveDate: today.AddDays(1), LotId: secondByProductLot,
                SerialId: secondByProductSerial), Guid.CreateVersion7(), CancellationToken.None);
        foreach (var (outputId, expected) in new[]
        {
            (secondGood.Id, 12.5m), (secondCoProduct.Id, 6.25m), (secondByProduct.Id, 6.25m)
        })
        {
            var allocation = await ReadRowAsync(connection,
                "select o.final_value,a.allocated_amount,o.allocation_policy_id,o.allocation_policy_version from business_manufacturing.production_output o join business_manufacturing.production_cost_allocation a on a.tenant_id=o.tenant_id and a.output_id=o.id where o.tenant_id=$1 and o.id=$2",
                Tenant.Value, outputId);
            Assert.NotNull(allocation);
            Assert.Equal(expected, Convert.ToDecimal(allocation![0], CultureInfo.InvariantCulture));
            Assert.Equal(expected, Convert.ToDecimal(allocation[1], CultureInfo.InvariantCulture));
            Assert.Equal(policy.Id, (Guid)allocation[2]);
            Assert.Equal(policy.Version, Convert.ToInt32(allocation[3], CultureInfo.InvariantCulture));
        }
        Assert.Equal(25m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(allocated_amount),0) from business_manufacturing.production_cost_allocation where tenant_id=$1 and production_order_id=$2",
            Tenant.Value, secondAllocationOrder.Id));
        Assert.Equal(1m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(o.base_quantity),0) from business_manufacturing.production_output o join business_manufacturing.production_cost_allocation a on a.tenant_id=o.tenant_id and a.output_id=o.id where o.tenant_id=$1 and o.production_order_id=$2 and a.policy_id=$3 and a.policy_version=$4 and a.policy_line_id=$5 and o.inventory_receipt_status='Committed'",
            Tenant.Value, secondAllocationOrder.Id, policy.Id, policy.Version, policy.Lines.Single(line => line.OutputType == "Good").Id));
        Assert.Equal(50m, await ScalarDecimalAsync(connection,
            "select coalesce(sum(a.allocated_amount),0) from business_manufacturing.production_cost_allocation a where a.tenant_id=$1 and a.production_order_id in ($2,$3)",
            Tenant.Value, multiOutputOrder.Id, secondAllocationOrder.Id));
        // Co-product receipt changed the component's FIFO layers; derive the next
        // issue oracle from the actual owner state immediately before material issue.
        expectedIssueValue = await ComputeExpectedIssueValueAsync(connection, component.VariantId, 10m);

        var wipPlant = (await manufacturing.CreatePlantAsync(Tenant, actor,
            new CreatePlantRequest(Entity, $"TW{Guid.CreateVersion7():N}"[..12], "T30 WIP guard site"), CancellationToken.None)).Id;
        await using (var scopeConnection = new NpgsqlConnection(connection))
        {
            await scopeConnection.OpenAsync();
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", scopeConnection))
            {
                tenantContext.Parameters.AddWithValue(Tenant.Value.ToString("D"));
                await tenantContext.ExecuteNonQueryAsync();
            }
            await using var warehouseScope = new NpgsqlCommand("insert into business_manufacturing.plant_warehouse_scope(tenant_id,id,plant_id,warehouse_id,active) values($1,$2,$3,$4,true)", scopeConnection);
            warehouseScope.Parameters.AddWithValue(Tenant.Value); warehouseScope.Parameters.AddWithValue(Guid.CreateVersion7());
            warehouseScope.Parameters.AddWithValue(wipPlant); warehouseScope.Parameters.AddWithValue(warehouse.WarehouseId);
            await warehouseScope.ExecuteNonQueryAsync();
        }
        var bom = await manufacturing.CreateBomAsync(Tenant, actor, new CreateBomRequest(output.VariantId, $"T30-{Guid.CreateVersion7():N}", "T30 integrated BOM"), CancellationToken.None);
        var version = await manufacturing.CreateBomVersionAsync(Tenant, actor, bom.Id,
            new CreateBomVersionRequest(today, null, 1m, "KG", [new BomLineRequest(component.VariantId, 2m, "EA")]), CancellationToken.None);
        version = await manufacturing.ChangeBomVersionStateAsync(Tenant, actor, version.Id, "approve", CancellationToken.None);
        version = await manufacturing.ChangeBomVersionStateAsync(Tenant, actor, version.Id, "activate", CancellationToken.None);
        var definition = await manufacturing.CreateDefinitionAsync(Tenant, actor,
            new CreateProductionDefinitionRequest(Entity, wipPlant, output.VariantId, "Discrete", version.Id, null, null, today, null, null, null), CancellationToken.None);
        var wipGuardOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, wipPlant, output.VariantId, 2m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        wipGuardOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, wipGuardOrder.Id, "release", wipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        wipGuardOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, wipGuardOrder.Id, "start", wipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var wipLowCostFact = new RecordCostFactRequest("Acceptance", $"T30-WIP-LOW:{Guid.CreateVersion7():N}", "Material", 1m, "EGP", 1m, today, $"t30-wip-low:{Guid.CreateVersion7():N}");
        await manufacturing.RecordCostFactAsync(Tenant, actor, wipGuardOrder.Id, wipLowCostFact, CancellationToken.None);
        var retainedLossCostFact = new RecordCostFactRequest("Acceptance", $"T30-WIP-LOSS:{Guid.CreateVersion7():N}", "Loss", 2m, "EGP", null, today, $"t30-wip-loss:{Guid.CreateVersion7():N}");
        await manufacturing.RecordCostFactAsync(Tenant, actor, wipGuardOrder.Id, retainedLossCostFact, CancellationToken.None);
        var scrapRequest = new ScrapReportRequest(0.1m, "KG", "ProcessScrap", "T30 controlled scrap replay", $"t30-scrap:{Guid.CreateVersion7():N}");
        await manufacturing.ReportScrapAsync(Tenant, actor, wipGuardOrder.Id, scrapRequest, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.ReportScrapAsync(Tenant, actor, wipGuardOrder.Id, scrapRequest, Guid.CreateVersion7(), CancellationToken.None);
        var wipPolicyCreator = Guid.CreateVersion7();
        var wipPolicy = await manufacturing.CreateOutputCostAllocationPolicyAsync(Tenant, wipPolicyCreator, Entity, wipPlant,
            new CreateOutputCostAllocationPolicyRequest(today.AddDays(-1), "RetainInWip", "RetainInWip",
                [new("Good", output.VariantId, 2m, "Percentage", 100m)]), CancellationToken.None);
        await manufacturing.ApproveOutputCostAllocationPolicyAsync(Tenant, Guid.CreateVersion7(), Entity, wipPlant,
            wipPolicy.Id, CancellationToken.None);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_scrap where tenant_id=$1 and production_order_id=$2 and idempotency_key=$3", Tenant.Value, wipGuardOrder.Id, scrapRequest.IdempotencyKey));
        var changedScrapReplay = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.ReportScrapAsync(Tenant, actor, wipGuardOrder.Id,
            scrapRequest with { Quantity = 0.2m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.idempotency_conflict", changedScrapReplay.Code);
        var overAllocatedRequest = new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-wip-overallocation:{Guid.CreateVersion7():N}",
            WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId,
            ProductVariantId: output.VariantId, EffectiveDate: today.AddDays(-1));
        var overAllocatedIntent = await manufacturing.PrepareOutputIntentAsync(Tenant, actor, wipGuardOrder.Id, overAllocatedRequest,
            2m, "EGP", output.VariantId, CancellationToken.None);
        wipGuardOrder = await manufacturing.GetProductionOrderAsync(Tenant, wipGuardOrder.Id, CancellationToken.None)
            ?? throw new InvalidOperationException("T30 WIP guard order was not readable after preparing its output.");
        var prematureCompletion = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.TransitionProductionOrderAsync(Tenant, actor,
            wipGuardOrder.Id, "complete", wipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_recovery_required", prematureCompletion.Code);
        var heldWipGuardOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, wipGuardOrder.Id, "hold",
            wipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var prematureCancellation = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.TransitionProductionOrderAsync(Tenant, actor,
            wipGuardOrder.Id, "cancel", heldWipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_recovery_required", prematureCancellation.Code);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and id=$2 and inventory_receipt_status='Pending'", Tenant.Value, overAllocatedIntent.Response.Id));
        Assert.Equal("OnHold", (await manufacturing.GetProductionOrderAsync(Tenant, wipGuardOrder.Id, CancellationToken.None))!.State);
        var overAllocatedOperationId = await inventory.ReceiveAsync(Tenant.Value, actor,
            new Shared.Contracts.Inventory.InventoryMovementRequest(output.VariantId, Entity, warehouse.WarehouseId, warehouse.LocationId,
                1m, output.UomId, 1m, "manufacturing", wipGuardOrder.Id, overAllocatedRequest.IdempotencyKey, today, today,
                "ProductionOutput", UnitCost: overAllocatedIntent.UnitCostSnapshot!.Value, CurrencyCode: "EGP"), CancellationToken.None);
        var overAllocatedEvidence = await inventory.GetOperationSnapshotAsync(Tenant.Value, Entity, overAllocatedOperationId, CancellationToken.None)
            ?? throw new InvalidOperationException("T30 WIP guard receipt evidence was not persisted.");
        var mismatchedOutputEvidence = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, wipGuardOrder.Id,
            overAllocatedIntent, overAllocatedOperationId, overAllocatedEvidence with { ValuationAmount = 2m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.inventory_operation_mismatch", mismatchedOutputEvidence.Code);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and id=$2 and inventory_receipt_status='Pending' and final_value is null", Tenant.Value, overAllocatedIntent.Response.Id));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and idempotency_key=$4", Tenant.Value, Entity, wipGuardOrder.Id, overAllocatedRequest.IdempotencyKey));
        var committedWipOutput = await manufacturing.CommitOutputIntentAsync(Tenant, actor, wipGuardOrder.Id,
            overAllocatedIntent, overAllocatedOperationId, overAllocatedEvidence, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Committed", committedWipOutput.ReceiptStatus);
        Assert.Equal(0.5m, overAllocatedIntent.AllocatedCostSnapshot);
        Assert.Equal(0.5m, await ScalarDecimalAsync(connection,
            "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, overAllocatedIntent.Response.Id));
        Assert.Equal(3m, (await manufacturing.GetProductionCostAsync(Tenant, wipGuardOrder.Id, CancellationToken.None)).TotalCost);
        Assert.Equal(2m, await ScalarDecimalAsync(connection,
            "select sum(amount) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and cost_category='Loss'", Tenant.Value, wipGuardOrder.Id));
        var originallyAllocatedValue = overAllocatedIntent.AllocatedCostSnapshot;
        Assert.Equal(originallyAllocatedValue, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, overAllocatedIntent.Response.Id));
        await manufacturing.RecordCostFactAsync(Tenant, actor, wipGuardOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-WIP-MATCH:{Guid.CreateVersion7():N}", "Machine", 1m, "EGP", null, today, $"t30-wip-match:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var recoveredWithinApprovedWip = await manufacturing.CommitOutputIntentAsync(Tenant, actor, wipGuardOrder.Id,
            overAllocatedIntent, overAllocatedOperationId, overAllocatedEvidence, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Committed", recoveredWithinApprovedWip.ReceiptStatus);
        Assert.Equal(originallyAllocatedValue, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, overAllocatedIntent.Response.Id));
        var currentWipGuardOrder = await manufacturing.GetProductionOrderAsync(Tenant, wipGuardOrder.Id, CancellationToken.None)
            ?? throw new InvalidOperationException("T30 WIP guard order was not readable after output recovery.");
        var cancelledWipGuardOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, currentWipGuardOrder.Id, "cancel",
            currentWipGuardOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Cancelled", cancelledWipGuardOrder.State);
        await manufacturing.ReportScrapAsync(Tenant, actor, wipGuardOrder.Id, scrapRequest, Guid.CreateVersion7(), CancellationToken.None);
        var terminalScrap = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.ReportScrapAsync(Tenant, actor, wipGuardOrder.Id,
            scrapRequest with { IdempotencyKey = $"t30-scrap-terminal:{Guid.CreateVersion7():N}" }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.production_not_executable", terminalScrap.Code);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_scrap where tenant_id=$1 and production_order_id=$2", Tenant.Value, wipGuardOrder.Id));
        var terminalCostCount = await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, wipGuardOrder.Id);
        await manufacturing.RecordCostFactAsync(Tenant, actor, wipGuardOrder.Id, wipLowCostFact, CancellationToken.None);
        Assert.Equal(terminalCostCount, await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, wipGuardOrder.Id));
        var lateCancelledCost = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.RecordCostFactAsync(Tenant, actor, wipGuardOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-WIP-LATE:{Guid.CreateVersion7():N}", "Machine", 0.5m, "EGP", null, today, $"t30-wip-late:{Guid.CreateVersion7():N}"), CancellationToken.None));
        Assert.Equal("manufacturing.production_not_executable", lateCancelledCost.Code);
        Assert.Equal(terminalCostCount, await CountAsync(connection, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2", Tenant.Value, wipGuardOrder.Id));

        var order = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 10m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        order = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, order.Id, "release", order.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        order = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, order.Id, "start", order.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var mismatchedInventoryFactor = await Assert.ThrowsAsync<InventoryException>(() => inventory.ReceiveAsync(Tenant.Value, actor,
            new Shared.Contracts.Inventory.InventoryMovementRequest(output.VariantId, Entity, warehouse.WarehouseId, warehouse.LocationId,
                1m, output.UomId, 2m, "manufacturing", order.Id, $"t30-invalid-factor:{Guid.CreateVersion7():N}", today, today,
                UnitCost: 1m, CurrencyCode: "EGP"), CancellationToken.None));
        Assert.Equal("inventory.uom_conversion_snapshot_mismatch", mismatchedInventoryFactor.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, order.Id));
        var requirement = Assert.Single(await manufacturing.ListMaterialsAsync(Tenant, order.Id, CancellationToken.None));
        var missingOutputCost = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-output-cost-missing:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId,
                LocationId: warehouse.LocationId, EnteredUomId: output.UomId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_source_missing", missingOutputCost.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, order.Id));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, order.Id));

        var tinyCostOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 100m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        tinyCostOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, tinyCostOrder.Id, "release", tinyCostOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        tinyCostOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, tinyCostOrder.Id, "start", tinyCostOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, tinyCostOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-TINY:{Guid.CreateVersion7():N}", "Material", 0.0000001m, "EGP", 1m, today, $"t30-tiny-cost:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var unrepresentableOutput = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, tinyCostOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-tiny-output:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId,
                LocationId: warehouse.LocationId, EnteredUomId: output.UomId, ProductVariantId: output.VariantId, EffectiveDate: today), Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_precision_insufficient", unrepresentableOutput.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, tinyCostOrder.Id));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, tinyCostOrder.Id));

        var unresolvedLossOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 1m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        unresolvedLossOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, unresolvedLossOrder.Id, "release", unresolvedLossOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        unresolvedLossOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, unresolvedLossOrder.Id, "start", unresolvedLossOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, unresolvedLossOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-LOSS-MATERIAL:{Guid.CreateVersion7():N}", "Material", 10m, "EGP", 1m, today, $"t30-loss-material:{Guid.CreateVersion7():N}"), CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, unresolvedLossOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-LOSS:{Guid.CreateVersion7():N}", "Loss", 2m, "EGP", 1m, today, $"t30-loss-cost:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var unresolvedLossReceipt = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, unresolvedLossOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-unallocated-loss-output:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId, ProductVariantId: output.VariantId,
                EffectiveDate: today.AddDays(-2)),
            Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_allocation_required", unresolvedLossReceipt.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, unresolvedLossOrder.Id));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3", Tenant.Value, Entity, unresolvedLossOrder.Id));
        var bypassServiceLossIntent = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.PrepareOutputIntentAsync(Tenant, actor,
            unresolvedLossOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-unallocated-loss-direct-intent:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId, ProductVariantId: output.VariantId,
                EffectiveDate: today.AddDays(-2)),
            10m, "EGP", output.VariantId, CancellationToken.None, expectedTotalCost: 12m));
        Assert.Equal("manufacturing.output_cost_allocation_required", bypassServiceLossIntent.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, unresolvedLossOrder.Id));

        var staleCostOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 1m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        staleCostOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, staleCostOrder.Id, "release", staleCostOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        staleCostOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, staleCostOrder.Id, "start", staleCostOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, staleCostOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-STALE-SNAPSHOT:{Guid.CreateVersion7():N}", "Material", 10m, "EGP", 1m, today, $"t30-stale-snapshot:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var staleOutputSnapshot = await manufacturing.GetProductionCostAsync(Tenant, staleCostOrder.Id, CancellationToken.None);
        await manufacturing.RecordCostFactAsync(Tenant, actor, staleCostOrder.Id,
            new RecordCostFactRequest("Acceptance", $"T30-COST-ADDED-BEFORE-INTENT:{Guid.CreateVersion7():N}", "Machine", 1m, "EGP", null, today, $"t30-cost-added-before-intent:{Guid.CreateVersion7():N}"), CancellationToken.None);
        var staleCostIntent = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.PrepareOutputIntentAsync(Tenant, actor,
            staleCostOrder.Id,
            new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-stale-cost-intent:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId, ProductVariantId: output.VariantId,
                EffectiveDate: today),
            10m, "EGP", output.VariantId, CancellationToken.None, expectedTotalCost: staleOutputSnapshot.TotalCost));
        Assert.Equal("manufacturing.concurrency_conflict", staleCostIntent.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, staleCostOrder.Id));

        var trustedOrderConversion = await ReadRowAsync(connection,
            "select ordered_base_quantity,order_conversion_factor_snapshot from business_manufacturing.production_order where tenant_id=$1 and id=$2", Tenant.Value, order.Id);
        Assert.NotNull(trustedOrderConversion);
        await ExecuteSqlAsync(connection, "update business_manufacturing.production_order set ordered_base_quantity=null,order_conversion_factor_snapshot=null,order_conversion_verified=false where tenant_id=$1 and id=$2", Tenant.Value, order.Id);
        try
        {
            Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_order where tenant_id=$1 and id=$2 and ordered_base_quantity is null and order_conversion_factor_snapshot is null and not order_conversion_verified", Tenant.Value, order.Id));
            var unverifiedLegacyOutput = new OutputReportRequest(1m, "KG", IdempotencyKey: $"t30-output-legacy-uom:{Guid.CreateVersion7():N}",
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId, EffectiveDate: today);
            var conversionNotVerified = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
                unverifiedLegacyOutput, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("manufacturing.output_conversion_history_unverified", conversionNotVerified.Code);
            Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and source_module='manufacturing' and source_document_id=$2", Tenant.Value, order.Id));
        }
        finally
        {
            await ExecuteSqlAsync(connection, "update business_manufacturing.production_order set ordered_base_quantity=$1,order_conversion_factor_snapshot=$2,order_conversion_verified=true where tenant_id=$3 and id=$4", trustedOrderConversion![0], trustedOrderConversion[1], Tenant.Value, order.Id);
        }
        var untrustedOutputUom = new OutputReportRequest(1m, "EA", IdempotencyKey: $"t30-output-uom-mismatch:{Guid.CreateVersion7():N}",
            WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: output.UomId, EffectiveDate: today);
        var uomMismatch = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
            untrustedOutputUom, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_uom_invalid", uomMismatch.Code);
        var uomFactorMismatch = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
            untrustedOutputUom with { UomCode = "KG", ConversionFactorSnapshot = 2m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.output_uom_invalid", uomFactorMismatch.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2", Tenant.Value, order.Id));
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and source_module='manufacturing' and source_document_id=$2", Tenant.Value, order.Id));

        var foreignCurrencySource = $"T30-UNCONVERTED:{Guid.CreateVersion7():N}";
        var unsupportedCostCurrency = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.RecordCostFactAsync(Tenant, actor, order.Id,
            new RecordCostFactRequest("Acceptance", foreignCurrencySource, "Material", 10m, "USD", 1m, today,
                $"t30-unconverted-cost:{Guid.CreateVersion7():N}"), CancellationToken.None));
        Assert.Equal("manufacturing.cost_currency_requires_base_snapshot", unsupportedCostCurrency.Code);
        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and source_id=$3",
            Tenant.Value, order.Id, foreignCurrencySource));

        var legacyForeignReplayOrder = await manufacturing.CreateProductionOrderAsync(Tenant, actor,
            new CreateProductionOrderRequest(Entity, plant, output.VariantId, 1m, "KG", today, ProductionDefinitionId: definition.Id), Guid.CreateVersion7(), CancellationToken.None);
        legacyForeignReplayOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, legacyForeignReplayOrder.Id, "release", legacyForeignReplayOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        legacyForeignReplayOrder = await manufacturing.TransitionProductionOrderAsync(Tenant, actor, legacyForeignReplayOrder.Id, "start", legacyForeignReplayOrder.RowVersion, Guid.CreateVersion7(), CancellationToken.None);
        var legacyForeignSource = $"T30-LEGACY-FOREIGN:{Guid.CreateVersion7():N}";
        var legacyForeignKey = $"t30-legacy-foreign:{Guid.CreateVersion7():N}";
        var legacyForeignDate = today;
        await ExecuteSqlAsync(connection,
            "insert into business_manufacturing.production_actual_cost_fact(tenant_id,id,production_order_id,source_type,source_id,cost_category,amount,currency_code,quantity,source_date,idempotency_key) values($1,$2,$3,'Acceptance',$4,'Material',10,'USD',1,$5,$6)",
            Tenant.Value, Guid.CreateVersion7(), legacyForeignReplayOrder.Id, legacyForeignSource, legacyForeignDate, legacyForeignKey);
        var exactLegacyForeignReplay = await manufacturing.RecordCostFactAsync(Tenant, actor, legacyForeignReplayOrder.Id,
            new RecordCostFactRequest("Acceptance", legacyForeignSource, "Material", 10m, "USD", 1m, legacyForeignDate, legacyForeignKey), CancellationToken.None);
        Assert.Equal(10m, exactLegacyForeignReplay.TotalCost);
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and idempotency_key=$3",
            Tenant.Value, legacyForeignReplayOrder.Id, legacyForeignKey));

        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 20m, "EA", "Reserved", $"t30-reserve:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId),
            Guid.CreateVersion7(), CancellationToken.None);
        var reservationId = (Guid)(await ScalarAsync(connection, "select id from business_inventory.reservation where tenant_id=$1 and source_document_id=$2 and source_line_id=$3 and status='Active' order by created_at desc limit 1", Tenant.Value, order.Id, requirement.Id))!;
        var issueKey = $"t30-issue:{Guid.CreateVersion7():N}";
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Issued", issueKey, WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId, InventoryReservationId: reservationId),
            Guid.CreateVersion7(), CancellationToken.None);
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Consumed", $"t30-consume:{Guid.CreateVersion7():N}"), Guid.CreateVersion7(), CancellationToken.None);
        // Two distinct commands race for the same remaining ten units. Only one six-unit
        // output may commit; the second must re-read the order after admission and reject.
        var concurrentOutputs = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            var key = $"t30-output-concurrent:{Guid.CreateVersion7():N}";
            try
            {
                var request = new OutputReportRequest(6000m, outputGramUom.UomCode, IdempotencyKey: key, WarehouseId: warehouse.WarehouseId,
                    LocationId: warehouse.LocationId, EnteredUomId: outputGramUom.UomId, ConversionFactorSnapshot: outputGramUom.FactorToBase,
                    EffectiveDate: today);
                var response = await execution.ReportOutputAsync(Tenant, actor, order.Id, request,
                    Guid.CreateVersion7(), CancellationToken.None);
                return (Response: (ProductionOutputResponse?)response, ErrorCode: (string?)null, Request: request);
            }
            catch (ManufacturingException exception)
            {
                return (Response: (ProductionOutputResponse?)null, ErrorCode: exception.Code, Request: (OutputReportRequest?)null);
            }
        }));
        var acceptedConcurrentCommand = Assert.Single(concurrentOutputs, candidate => candidate.Response is not null);
        var firstOutput = acceptedConcurrentCommand.Response!;
        var firstOutputRequest = acceptedConcurrentCommand.Request!;
        Assert.Equal("manufacturing.output_exceeds_order", Assert.Single(concurrentOutputs, candidate => candidate.ErrorCode is not null).ErrorCode);

        var outputAllocationCountBeforeCurrencyMismatch = await CountAsync(connection,
            "select count(*) from business_manufacturing.production_cost_allocation where tenant_id=$1 and production_order_id=$2", Tenant.Value, order.Id);
        var doubleAllocatedOutput = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.AllocateOutputCostAsync(Tenant, actor, order.Id,
            new AllocateOutputCostRequest(firstOutput.Id, "FixedValue", expectedIssueValue, expectedIssueValue, "EGP", $"t30-output-allocation-double-value:{Guid.CreateVersion7():N}"), CancellationToken.None));
        Assert.Equal("manufacturing.output_allocation_exceeds_cost", doubleAllocatedOutput.Code);
        var wrongCurrencyOutputAllocation = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.AllocateOutputCostAsync(Tenant, actor, order.Id,
            new AllocateOutputCostRequest(firstOutput.Id, "FixedValue", 1m, 1m, "USD", $"t30-output-allocation-wrong-currency:{Guid.CreateVersion7():N}"), CancellationToken.None));
        Assert.Equal("manufacturing.output_cost_currency_mismatch", wrongCurrencyOutputAllocation.Code);
        Assert.Equal(outputAllocationCountBeforeCurrencyMismatch, await CountAsync(connection,
            "select count(*) from business_manufacturing.production_cost_allocation where tenant_id=$1 and production_order_id=$2", Tenant.Value, order.Id));

        var replay = await execution.ReportOutputAsync(Tenant, actor, order.Id, firstOutputRequest, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(firstOutput.Id, replay.Id);
        var changedReplay = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
            firstOutputRequest with { Quantity = 4m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.idempotency_conflict", changedReplay.Code);
        await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set request_hash=null where tenant_id=$1 and id=$2", Tenant.Value, firstOutput.Id);
        var legacyExactReplay = await execution.ReportOutputAsync(Tenant, actor, order.Id, firstOutputRequest, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(firstOutput.Id, legacyExactReplay.Id);
        var ambiguousLegacyReplays = new[]
        {
            firstOutputRequest with { Quantity = firstOutputRequest.Quantity + 1m },
            firstOutputRequest with { UomCode = "UNKNOWN-UOM" },
            firstOutputRequest with { OutputType = "ByProduct" },
            firstOutputRequest with { OperationId = Guid.CreateVersion7() },
            firstOutputRequest with { LotId = Guid.CreateVersion7() },
            firstOutputRequest with { SerialId = Guid.CreateVersion7() },
            firstOutputRequest with { WarehouseId = Guid.CreateVersion7() },
            firstOutputRequest with { LocationId = Guid.CreateVersion7() },
            firstOutputRequest with { EnteredUomId = Guid.CreateVersion7() },
            firstOutputRequest with { ConversionFactorSnapshot = outputGramUom.FactorToBase * 2m },
            firstOutputRequest with { ProductVariantId = component.VariantId },
            firstOutputRequest with { InventoryOperationId = Guid.CreateVersion7() },
            firstOutputRequest with { ProvisionalValue = (firstOutputRequest.ProvisionalValue ?? 0m) + 1m },
            firstOutputRequest with { CurrencyCode = "USD" }
        };
        foreach (var changedLegacyRequest in ambiguousLegacyReplays)
        {
            var ambiguousReplay = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
                changedLegacyRequest, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("manufacturing.idempotency_conflict", ambiguousReplay.Code);
        }
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and idempotency_key=$4", Tenant.Value, Entity, order.Id, firstOutputRequest.IdempotencyKey!));

        var materialOperation = await ReadOperationAsync(connection, "manufacturing", order.Id, issueKey);
        Assert.Equal(10m, materialOperation.BaseQuantity);
        Assert.Equal(expectedIssueValue, materialOperation.ValuationAmount);
        Assert.Equal(expectedIssueValue, await ScalarDecimalAsync(connection, "select coalesce(sum(amount),0) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and cost_category='Material'", Tenant.Value, order.Id));
        var additionalIssueKey = $"t30-issue-additional:{Guid.CreateVersion7():N}";
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 10m, "EA", "Issued", additionalIssueKey, WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId, InventoryReservationId: reservationId),
            Guid.CreateVersion7(), CancellationToken.None);
        var additionalMaterialOperation = await ReadOperationAsync(connection, "manufacturing", order.Id, additionalIssueKey);
        Assert.Equal(10m, additionalMaterialOperation.BaseQuantity);
        var expectedReturnUnitCost = decimal.Round(
            (materialOperation.ValuationAmount + additionalMaterialOperation.ValuationAmount)
            / (materialOperation.BaseQuantity + additionalMaterialOperation.BaseQuantity), 6, MidpointRounding.ToEven);
        var materialReturnKey = $"t30-material-return:{Guid.CreateVersion7():N}";
        var returnedMaterial = await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 1m, "EA", "Returned", materialReturnKey,
                WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: component.UomId),
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(1m, returnedMaterial.ReturnedQty);
        var materialReturnOperation = await ReadOperationAsync(connection, "manufacturing", order.Id, materialReturnKey);
        Assert.Equal(1m, materialReturnOperation.BaseQuantity);
        Assert.Equal("EGP", materialReturnOperation.CurrencyCode);
        Assert.Equal(expectedReturnUnitCost, materialReturnOperation.ValuationAmount);
        Assert.Equal(-materialReturnOperation.ValuationAmount, await ScalarDecimalAsync(connection,
            "select amount from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and idempotency_key=$3",
            Tenant.Value, order.Id, $"inventory-material:{materialReturnOperation.OperationId:D}"));
        await execution.RecordMaterialAsync(Tenant, actor, order.Id,
            new MaterialActionRequest(requirement.Id, 9m, "EA", "Consumed", $"t30-consume-additional:{Guid.CreateVersion7():N}"),
            Guid.CreateVersion7(), CancellationToken.None);
        // Manufacturing's persisted cost facts are the WIP authority. Inventory
        // issue valuation can differ by sub-cent rounding and must not be used to
        // authorize more output value than Manufacturing has actually accrued.
        var totalApprovedCost = (await manufacturing.GetProductionCostAsync(Tenant, order.Id, CancellationToken.None)).TotalCost;
        Assert.Equal(totalApprovedCost, await ScalarDecimalAsync(connection, "select coalesce(sum(amount),0) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and cost_category='Material'", Tenant.Value, order.Id));
        var expectedFirstOutputValue = decimal.Round(decimal.Round(expectedIssueValue / 10m, 6, MidpointRounding.ToEven) * 6m, 6, MidpointRounding.ToEven);
        var outputTotalsBeforeSecond = await manufacturing.GetCommittedGoodOutputTotalsAsync(Tenant, order.Id, CancellationToken.None);
        var remainingOutputCost = totalApprovedCost - outputTotalsBeforeSecond.AllocatedValue;
        var remainingOutputQuantity = 10m - outputTotalsBeforeSecond.AllocatedQuantity;
        var expectedRemainderUnitCost = decimal.Round(remainingOutputCost / remainingOutputQuantity, 6, MidpointRounding.ToEven);
        if (expectedRemainderUnitCost * 2m > remainingOutputCost)
            expectedRemainderUnitCost = decimal.Floor((remainingOutputCost / 2m) * 1_000_000m) / 1_000_000m;
        var expectedSecondOutputValue = decimal.Round(expectedRemainderUnitCost * 2m, 6, MidpointRounding.ToEven);

        var secondOutputRequest = new OutputReportRequest(2000m, outputGramUom.UomCode,
            IdempotencyKey: $"t30-output-second-partial:{Guid.CreateVersion7():N}", WarehouseId: warehouse.WarehouseId,
            LocationId: warehouse.LocationId, EnteredUomId: outputGramUom.UomId,
            ConversionFactorSnapshot: outputGramUom.FactorToBase, EffectiveDate: today);
        var regularSecondOutput = await execution.ReportOutputAsync(Tenant, actor, order.Id, secondOutputRequest,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(2000m, regularSecondOutput.Quantity);
        Assert.Equal(2m, await ScalarDecimalAsync(connection,
            "select base_quantity from business_manufacturing.production_output where tenant_id=$1 and id=$2",
            Tenant.Value, regularSecondOutput.Id));
        var outputTotalsBeforeRecovery = await manufacturing.GetCommittedGoodOutputTotalsAsync(Tenant, order.Id, CancellationToken.None);
        var remainingAfterSecondOutput = totalApprovedCost - outputTotalsBeforeRecovery.AllocatedValue;
        var remainingAfterSecondQuantity = 10m - outputTotalsBeforeRecovery.AllocatedQuantity;
        var expectedThirdUnitCost = decimal.Round(remainingAfterSecondOutput / remainingAfterSecondQuantity, 6, MidpointRounding.ToEven);
        if (expectedThirdUnitCost * 2m > remainingAfterSecondOutput)
            expectedThirdUnitCost = decimal.Floor((remainingAfterSecondOutput / 2m) * 1_000_000m) / 1_000_000m;
        var expectedThirdOutputValue = decimal.Round(expectedThirdUnitCost * 2m, 6, MidpointRounding.ToEven);
        Assert.True(expectedThirdOutputValue <= remainingAfterSecondOutput,
            $"Independent remaining-WIP calculation exceeded approved cost: output={expectedThirdOutputValue}, remaining={remainingAfterSecondOutput}.");

        // Simulate a process loss after Inventory commits but before Manufacturing saves completion.
        // The durable Pending intent must retain the original cost and request identity for recovery.
        var recoveryRequest = new OutputReportRequest(2000m, outputGramUom.UomCode, IdempotencyKey: $"t30-output-recovery:{Guid.CreateVersion7():N}",
            WarehouseId: warehouse.WarehouseId, LocationId: warehouse.LocationId, EnteredUomId: outputGramUom.UomId,
            ConversionFactorSnapshot: outputGramUom.FactorToBase, EffectiveDate: today);
        var pendingIntent = await manufacturing.PrepareOutputIntentAsync(Tenant, actor, order.Id, recoveryRequest,
            expectedThirdUnitCost, "EGP", output.VariantId, CancellationToken.None);
        Assert.Equal("Pending", pendingIntent.Response.ReceiptStatus);
        var changedPendingReplay = await Assert.ThrowsAsync<ManufacturingException>(() => execution.ReportOutputAsync(Tenant, actor, order.Id,
            recoveryRequest with { Quantity = 1000m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.idempotency_conflict", changedPendingReplay.Code);
        Assert.Equal(0L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and idempotency_key=$4", Tenant.Value, Entity, order.Id, recoveryRequest.IdempotencyKey));
        var inventoryCapabilities = factory.Services.GetRequiredService<Shared.Contracts.Inventory.IInventoryCapabilities>();
        var recoveryOperationId = await inventoryCapabilities.ReceiveAsync(Tenant.Value, actor,
            new Shared.Contracts.Inventory.InventoryMovementRequest(output.VariantId, Entity, warehouse.WarehouseId, warehouse.LocationId,
                recoveryRequest.Quantity, recoveryRequest.EnteredUomId!.Value, recoveryRequest.ConversionFactorSnapshot, "manufacturing", order.Id,
                recoveryRequest.IdempotencyKey, today, today, "ProductionOutput", UnitCost: expectedThirdUnitCost, CurrencyCode: "EGP"), CancellationToken.None);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and id=$2 and inventory_receipt_status='Pending'", Tenant.Value, pendingIntent.Response.Id));
        var recoveryEvidence = await inventoryCapabilities.GetOperationSnapshotAsync(Tenant.Value, Entity, recoveryOperationId, CancellationToken.None);
        var confirmedRecoveryEvidence = recoveryEvidence ?? throw new InvalidOperationException("Inventory did not persist the recovery receipt evidence.");
        await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set currency_code='USD' where tenant_id=$1 and id=$2", Tenant.Value, pendingIntent.Response.Id);
        try
        {
            var changedPersistedCurrency = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, order.Id,
                pendingIntent, recoveryOperationId, confirmedRecoveryEvidence, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("manufacturing.output_recovery_required", changedPersistedCurrency.Code);
        }
        finally
        {
            await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set currency_code='EGP' where tenant_id=$1 and id=$2", Tenant.Value, pendingIntent.Response.Id);
        }
        await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set unit_cost_snapshot=unit_cost_snapshot+1 where tenant_id=$1 and id=$2", Tenant.Value, pendingIntent.Response.Id);
        try
        {
            var changedPersistedWipAllocation = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, order.Id,
                pendingIntent, recoveryOperationId, confirmedRecoveryEvidence, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("manufacturing.output_recovery_required", changedPersistedWipAllocation.Code);
        }
        finally
        {
            await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set unit_cost_snapshot=unit_cost_snapshot-1 where tenant_id=$1 and id=$2", Tenant.Value, pendingIntent.Response.Id);
        }
        var excessiveValuation = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, order.Id,
            pendingIntent, recoveryOperationId, confirmedRecoveryEvidence with { ValuationAmount = confirmedRecoveryEvidence.ValuationAmount + 1m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.inventory_operation_mismatch", excessiveValuation.Code);
        var mismatchedCurrency = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, order.Id,
            pendingIntent, recoveryOperationId, confirmedRecoveryEvidence with { CurrencyCode = "USD" }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.inventory_operation_mismatch", mismatchedCurrency.Code);
        foreach (var mismatchedEvidence in new[]
        {
            confirmedRecoveryEvidence with { WarehouseId = Guid.CreateVersion7() },
            confirmedRecoveryEvidence with { LocationId = Guid.CreateVersion7() },
            confirmedRecoveryEvidence with { EnteredUomId = Guid.CreateVersion7() },
            confirmedRecoveryEvidence with { ConversionFactorSnapshot = outputGramUom.FactorToBase * 2m }
        })
        {
            var identityMismatch = await Assert.ThrowsAsync<ManufacturingException>(() => manufacturing.CommitOutputIntentAsync(Tenant, actor, order.Id,
                pendingIntent, recoveryOperationId, mismatchedEvidence, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal("manufacturing.inventory_operation_mismatch", identityMismatch.Code);
        }
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and id=$2 and inventory_receipt_status='Pending'", Tenant.Value, pendingIntent.Response.Id));
        // Dispose the original host before constructing a new one: recovery must be
        // rebuilt from PostgreSQL, not an in-memory service or factory singleton.
        factory.Dispose();
        using var restartedFactory = CreateFactory(connection);
        var restartedExecution = restartedFactory.Services.GetRequiredService<ManufacturingExecutionService>();
        ProductionOutputResponse thirdOutput;
        try
        {
            thirdOutput = await restartedExecution.ReportOutputAsync(Tenant, actor, order.Id, recoveryRequest, Guid.CreateVersion7(), CancellationToken.None);
        }
        catch (ManufacturingException exception)
        {
            var currentWip = await restartedFactory.Services.GetRequiredService<ManufacturingRepository>()
                .GetProductionCostAsync(Tenant, order.Id, CancellationToken.None);
            var allocated = await ScalarDecimalAsync(connection,
                "select coalesce(sum(final_value),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and id<>$3 and output_type='Good' and inventory_receipt_status='Committed'",
                Tenant.Value, order.Id, pendingIntent.Response.Id);
            var pendingValue = await ScalarDecimalAsync(connection,
                "select unit_cost_snapshot*base_quantity from business_manufacturing.production_output where tenant_id=$1 and id=$2",
                Tenant.Value, pendingIntent.Response.Id);
            throw new InvalidOperationException(
                $"T30 replay allocation diagnostic: committed={allocated}, pending={pendingValue}, approvedWip={currentWip.TotalCost} {currentWip.CurrencyCode}.", exception);
        }
        Assert.Equal(pendingIntent.Response.Id, thirdOutput.Id);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and idempotency_key=$4", Tenant.Value, Entity, order.Id, recoveryRequest.IdempotencyKey));
        Assert.Equal(recoveryOperationId, (Guid)(await ScalarAsync(connection, "select inventory_operation_id from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, thirdOutput.Id))!);
        Assert.Equal(expectedFirstOutputValue, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, firstOutput.Id));
        Assert.Equal(expectedSecondOutputValue, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, regularSecondOutput.Id));
        Assert.Equal(expectedThirdOutputValue, await ScalarDecimalAsync(connection, "select final_value from business_manufacturing.production_output where tenant_id=$1 and id=$2", Tenant.Value, thirdOutput.Id));
        var firstInventoryOutput = await ReadOperationAsync(connection, "manufacturing", order.Id, firstOutputRequest.IdempotencyKey);
        var secondInventoryOutput = await ReadOperationAsync(connection, "manufacturing", order.Id, secondOutputRequest.IdempotencyKey);
        var thirdInventoryOutput = await ReadOperationAsync(connection, "manufacturing", order.Id, recoveryRequest.IdempotencyKey);
        Assert.Equal(expectedFirstOutputValue, firstInventoryOutput.ValuationAmount);
        Assert.Equal(expectedSecondOutputValue, secondInventoryOutput.ValuationAmount);
        Assert.Equal(expectedThirdOutputValue, thirdInventoryOutput.ValuationAmount);
        Assert.Equal("EGP", firstInventoryOutput.CurrencyCode);
        Assert.Equal("EGP", secondInventoryOutput.CurrencyCode);
        Assert.Equal("EGP", thirdInventoryOutput.CurrencyCode);
        Assert.Equal(3L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed'", Tenant.Value, order.Id));
        var totalOutputValue = await ScalarDecimalAsync(connection, "select coalesce(sum(final_value),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed'", Tenant.Value, order.Id);
        Assert.InRange(totalOutputValue, totalApprovedCost - 0.00001m, totalApprovedCost);
        var outputInventoryValue = await ScalarDecimalAsync(connection, "select coalesce(sum(value_delta),0) from business_inventory.valuation_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id in (select id from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and operation_type='Receipt')", Tenant.Value, Entity, order.Id);
        Assert.InRange(outputInventoryValue, totalApprovedCost - 0.00001m, totalApprovedCost);

        const string ledgerEvidenceSql = """
            with scoped_movements as (
                select m.id, abs(v.value_delta) value
                from business_inventory.inventory_operation o
                join business_inventory.stock_movement_entry m on m.tenant_id=o.tenant_id and m.operation_id=o.id
                join business_inventory.valuation_entry v on v.tenant_id=m.tenant_id and v.movement_id=m.id
                where o.tenant_id=$1 and o.legal_entity_id=$2
                  and ((o.source_module='purchasing' and o.source_document_id=$3)
                    or (o.source_module='manufacturing' and o.source_document_id=$4))
            ), evidence as (
                select f.id fact_id, e.id journal_id, e.accounting_configuration_version_id, e.posting_date,
                       l.id line_id, l.account_id, l.debit, l.credit
                from scoped_movements m
                left join finance_ledger.accounting_fact f on f.tenant_id=$1 and f.source_reference=m.id::text
                left join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id
                left join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.journal_entry_id=e.id
            ), journal_scope as (
                select distinct journal_id, accounting_configuration_version_id, posting_date
                from evidence where journal_id is not null
            ), role_candidates as (
                select s.journal_id, r.code role, v.target_account_id, v.specificity_rank,
                       max(v.specificity_rank) over (partition by s.journal_id, r.code) max_rank
                from journal_scope s
                join finance_ledger.account_role r on r.tenant_id=$1 and r.legal_entity_id=$2 and r.code in ('InventoryAsset','InventoryOffset','COGS') and r.status='Active'
                join finance_ledger.account_mapping m on m.tenant_id=r.tenant_id and m.legal_entity_id=r.legal_entity_id and m.role_id=r.id and m.status='Active'
                join finance_ledger.account_mapping_version v on v.tenant_id=m.tenant_id and v.legal_entity_id=m.legal_entity_id and v.mapping_id=m.id
                     and v.accounting_configuration_version_id=s.accounting_configuration_version_id and v.status='Active'
                     and v.effective_from<=s.posting_date and (v.effective_to is null or v.effective_to>=s.posting_date)
                join finance_ledger.account a on a.tenant_id=v.tenant_id and a.legal_entity_id=v.legal_entity_id and a.id=v.target_account_id and a.status='Active'
            ), role_accounts as (
                select journal_id, role, (array_agg(target_account_id order by target_account_id))[1] account_id,
                       count(distinct target_account_id) account_count
                from role_candidates where specificity_rank=max_rank group by journal_id, role
            ), classified as (
                select e.*, r.role, r.account_count
                from evidence e
                left join role_accounts r on r.journal_id=e.journal_id and r.account_id=e.account_id
                where e.line_id is not null
            )
            select count(distinct fact_id), count(distinct journal_id), count(line_id), count(distinct role),
                   coalesce(max(account_count),0),
                   coalesce(sum(debit) filter(where role='InventoryAsset'),0),
                   coalesce(sum(credit) filter(where role='InventoryAsset'),0),
                   coalesce(sum(debit) filter(where role='InventoryOffset'),0),
                   coalesce(sum(credit) filter(where role='InventoryOffset'),0),
                   coalesce(sum(debit) filter(where role='COGS'),0),
                   coalesce(sum(credit) filter(where role='COGS'),0),
                   coalesce(sum(debit),0), coalesce(sum(credit),0)
            from classified
            """;
        var ledgerEvidence = await ReadRowAsync(connection, ledgerEvidenceSql, Tenant.Value, Entity, purchase.Id, order.Id);
        Assert.NotNull(ledgerEvidence);
        var expectedInventoryReceipts = 50m + materialReturnOperation.ValuationAmount + expectedFirstOutputValue + expectedSecondOutputValue + expectedThirdOutputValue;
        var expectedStandardReceiptOffset = 50m + expectedFirstOutputValue + expectedSecondOutputValue + expectedThirdOutputValue;
        var expectedIssuedInventoryValue = materialOperation.ValuationAmount + additionalMaterialOperation.ValuationAmount;
        Assert.Equal(7L, Convert.ToInt64(ledgerEvidence![0], CultureInfo.InvariantCulture));
        Assert.Equal(7L, Convert.ToInt64(ledgerEvidence[1], CultureInfo.InvariantCulture));
        Assert.Equal(14L, Convert.ToInt64(ledgerEvidence[2], CultureInfo.InvariantCulture));
        Assert.Equal(3L, Convert.ToInt64(ledgerEvidence[3], CultureInfo.InvariantCulture));
        Assert.Equal(1L, Convert.ToInt64(ledgerEvidence[4], CultureInfo.InvariantCulture));
        Assert.Equal(expectedInventoryReceipts, Convert.ToDecimal(ledgerEvidence[5], CultureInfo.InvariantCulture));
        Assert.Equal(expectedIssuedInventoryValue, Convert.ToDecimal(ledgerEvidence[6], CultureInfo.InvariantCulture));
        Assert.Equal(0m, Convert.ToDecimal(ledgerEvidence[7], CultureInfo.InvariantCulture));
        Assert.Equal(expectedStandardReceiptOffset, Convert.ToDecimal(ledgerEvidence[8], CultureInfo.InvariantCulture));
        Assert.Equal(expectedIssuedInventoryValue, Convert.ToDecimal(ledgerEvidence[9], CultureInfo.InvariantCulture));
        Assert.Equal(materialReturnOperation.ValuationAmount, Convert.ToDecimal(ledgerEvidence[10], CultureInfo.InvariantCulture));
        Assert.Equal(Convert.ToDecimal(ledgerEvidence[11], CultureInfo.InvariantCulture), Convert.ToDecimal(ledgerEvidence[12], CultureInfo.InvariantCulture));
        Assert.Equal(7L, await CountAsync(connection, """
            select count(distinct f.id)
            from business_inventory.valuation_entry v
            join finance_ledger.accounting_fact f on f.tenant_id=v.tenant_id and f.id=v.accounting_fact_id and f.status='Posted'
            join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id
            where v.tenant_id=$1 and v.legal_entity_id=$2
              and v.operation_id in (select id from business_inventory.inventory_operation
                  where tenant_id=$1 and legal_entity_id=$2
                    and ((source_module='purchasing' and source_document_id=$3)
                      or (source_module='manufacturing' and source_document_id=$4)))
            """, Tenant.Value, Entity, purchase.Id, order.Id));

        // Model the migration shape for a legacy output whose non-base Catalog factor
        // cannot be reconstructed. Unknown conversion facts remain NULL, and replay fails closed.
        await ExecuteSqlAsync(connection, "update business_manufacturing.production_output set request_hash=null,conversion_factor_snapshot=null,base_quantity=null,order_uom_quantity=null,conversion_snapshot_verified=false where tenant_id=$1 and id=$2", Tenant.Value, regularSecondOutput.Id);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_manufacturing.production_output where tenant_id=$1 and id=$2 and request_hash is null and conversion_factor_snapshot is null and base_quantity is null and order_uom_quantity is null and not conversion_snapshot_verified", Tenant.Value, regularSecondOutput.Id));
        var unknownLegacyUomReplay = await Assert.ThrowsAsync<ManufacturingException>(() => restartedExecution.ReportOutputAsync(Tenant, actor, order.Id,
            secondOutputRequest, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("manufacturing.idempotency_conflict", unknownLegacyUomReplay.Code);
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='manufacturing' and source_document_id=$3 and idempotency_key=$4", Tenant.Value, Entity, order.Id, secondOutputRequest.IdempotencyKey));

        // D14: a value-only correction changes carrying value and Ledger once,
        // while preserving physical quantity and movement history.
        var corrections = restartedFactory.Services.GetRequiredService<InventoryValueCorrectionRepository>();
        var costBeforeCorrection = await ReadRowAsync(connection,
            "select quantity,carrying_value,currency_code from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, component.VariantId);
        Assert.NotNull(costBeforeCorrection);
        var movementCountBeforeCorrection = await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, component.VariantId);
        var correctionKey = $"t30-d14-value-only:{Guid.CreateVersion7():N}";
        var correctionDate = today.AddDays(1);
        var correctionRequest = new CreateInventoryValueCorrectionRequest(component.VariantId, 1.25m,
            ((string)costBeforeCorrection![2]).Trim(), correctionDate, correctionKey, "approved_cost_evidence");
        var valuationBeforePriorDay = await restartedFactory.Services.GetRequiredService<InventoryService>()
            .GetValuationAsync(Tenant.Value, new(Entity, component.VariantId, today), CancellationToken.None);
        var valuationBeforePostingDay = await restartedFactory.Services.GetRequiredService<InventoryService>()
            .GetValuationAsync(Tenant.Value, new(Entity, component.VariantId, correctionDate), CancellationToken.None);
        var correction = await corrections.CreateAsync(Tenant, actor, Entity, correctionRequest,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("CurrentStock", correction.CorrectionScope);
        Assert.Equal("PendingApproval", correction.Status);
        var approver = Guid.CreateVersion7();
        var postedCorrection = await corrections.ApproveAndPostAsync(Tenant, approver, Entity, correction.Id,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Posted", postedCorrection.Status);
        Assert.Equal(1.25m, postedCorrection.PostedSignedValueDelta);
        Assert.NotNull(postedCorrection.AccountingFactId);
        var backdatedCurrentStateCorrection = await Assert.ThrowsAsync<InventoryException>(() => corrections.CreateAsync(Tenant,
            actor, Entity, correctionRequest with { PostingDate = today, IdempotencyKey = $"{correctionKey}:backdated" },
            Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("inventory.value_correction_date_before_current_valuation", backdatedCurrentStateCorrection.Code);
        var replayedCorrection = await corrections.ApproveAndPostAsync(Tenant, approver, Entity, correction.Id,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(postedCorrection.AccountingFactId, replayedCorrection.AccountingFactId);
        var changedCorrection = await Assert.ThrowsAsync<InventoryException>(() => corrections.CreateAsync(Tenant, actor,
            Entity, correctionRequest with { SignedValueDelta = 2m }, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("inventory.idempotency_conflict", changedCorrection.Code);

        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_value_correction where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Tenant.Value, Entity, correction.Id));
        var correctionAllocationId = (Guid)(await ScalarAsync(connection,
            "select id from business_inventory.inventory_value_correction_allocation where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3 order by id limit 1",
            Tenant.Value, Entity, correction.Id))!;
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3",
            Tenant.Value, Entity, correction.Id));
        await using (var unscoped = new NpgsqlConnection(connection))
        {
            await unscoped.OpenAsync();
            foreach (var table in new[] { "inventory_value_correction", "inventory_value_correction_allocation", "inventory_value_correction_event" })
            {
                await using var hiddenQuery = new NpgsqlCommand($"select count(*) from business_inventory.{table} where tenant_id=$1", unscoped);
                hiddenQuery.Parameters.AddWithValue(Tenant.Value);
                Assert.Equal(0L, Convert.ToInt64(await hiddenQuery.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
            }
            await using var crossTenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", unscoped);
            crossTenantContext.Parameters.AddWithValue(Guid.CreateVersion7().ToString("D"));
            await crossTenantContext.ExecuteNonQueryAsync();
            await using var crossTenantQuery = new NpgsqlCommand(
                "select count(*) from business_inventory.inventory_value_correction where tenant_id=$1 and id=$2", unscoped);
            crossTenantQuery.Parameters.AddWithValue(Tenant.Value);
            crossTenantQuery.Parameters.AddWithValue(correction.Id);
            Assert.Equal(0L, Convert.ToInt64(await crossTenantQuery.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
        }
        var immutableCorrection = await Assert.ThrowsAsync<PostgresException>(() => ExecuteSqlAsync(connection,
            "update business_inventory.inventory_value_correction set reason_code='tampered' where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Tenant.Value, Entity, correction.Id));
        Assert.Equal("P0001", immutableCorrection.SqlState);
        var immutableAllocation = await Assert.ThrowsAsync<PostgresException>(() => ExecuteSqlAsync(connection,
            "delete from business_inventory.inventory_value_correction_allocation where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Tenant.Value, Entity, correctionAllocationId));
        Assert.Equal("42501", immutableAllocation.SqlState);
        var immutableEvent = await Assert.ThrowsAsync<PostgresException>(() => ExecuteSqlAsync(connection,
            "delete from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3",
            Tenant.Value, Entity, correction.Id));
        Assert.Equal("42501", immutableEvent.SqlState);

        var costAfterCorrection = await ReadRowAsync(connection,
            "select quantity,carrying_value,currency_code from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, component.VariantId);
        Assert.NotNull(costAfterCorrection);
        Assert.Equal(Convert.ToDecimal(costBeforeCorrection[0], CultureInfo.InvariantCulture), Convert.ToDecimal(costAfterCorrection![0], CultureInfo.InvariantCulture));
        Assert.Equal(Convert.ToDecimal(costBeforeCorrection[1], CultureInfo.InvariantCulture) + 1.25m, Convert.ToDecimal(costAfterCorrection[1], CultureInfo.InvariantCulture));
        var valuationAfterPriorDay = await restartedFactory.Services.GetRequiredService<InventoryService>()
            .GetValuationAsync(Tenant.Value, new(Entity, component.VariantId, today), CancellationToken.None);
        var valuationAfterPostingDay = await restartedFactory.Services.GetRequiredService<InventoryService>()
            .GetValuationAsync(Tenant.Value, new(Entity, component.VariantId, correctionDate), CancellationToken.None);
        Assert.Equal(valuationBeforePriorDay?.CarryingValue, valuationAfterPriorDay?.CarryingValue);
        Assert.NotNull(valuationBeforePostingDay);
        Assert.NotNull(valuationAfterPostingDay);
        Assert.Equal(valuationBeforePostingDay!.CarryingValue + 1.25m, valuationAfterPostingDay!.CarryingValue);
        var persistedEffectiveAt = (DateTime)(await ScalarAsync(connection,
            "select effective_at from business_inventory.inventory_value_correction where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Tenant.Value, Entity, correction.Id))!;
        Assert.Equal(correctionDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), DateTime.SpecifyKind(persistedEffectiveAt, DateTimeKind.Utc));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3 and event_type='Posted' and accounting_fact_id=$4",
            Tenant.Value, Entity, correction.Id, postedCorrection.AccountingFactId));
        Assert.Equal(movementCountBeforeCorrection, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, component.VariantId));
        var correctionJournal = await ReadRowAsync(connection, """
            select count(distinct f.id),count(distinct e.id),count(l.id),coalesce(sum(l.debit),0),coalesce(sum(l.credit),0)
              from finance_ledger.accounting_fact f
              join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id
              join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.journal_entry_id=e.id
             where f.tenant_id=$1 and f.legal_entity_id=$2 and f.id=$3 and f.fact_type='InventoryCostAdjustment' and f.status='Posted'
            """, Tenant.Value, Entity, postedCorrection.AccountingFactId);
        Assert.NotNull(correctionJournal);
        Assert.Equal(1L, Convert.ToInt64(correctionJournal![0], CultureInfo.InvariantCulture));
        Assert.Equal(1L, Convert.ToInt64(correctionJournal[1], CultureInfo.InvariantCulture));
        Assert.Equal(2L, Convert.ToInt64(correctionJournal[2], CultureInfo.InvariantCulture));
        Assert.Equal(1.25m, Convert.ToDecimal(correctionJournal[3], CultureInfo.InvariantCulture));
        Assert.Equal(1.25m, Convert.ToDecimal(correctionJournal[4], CultureInfo.InvariantCulture));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and source_reference=$3 and status='Posted'",
            Tenant.Value, Entity, $"inventory-value-correction:{correction.Id:N}"));

        // Stale/pending source corrections must not strand a receipt reversal.
        var beforeRecovery = await ReadRowAsync(connection,
            "select quantity,carrying_value from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, byProduct.VariantId);
        Assert.NotNull(beforeRecovery);
        async Task<(InventoryOperationResult Receipt, Guid Movement)> ReceiveRecoveryReceipt(string suffix)
        {
            var (lot, serial) = await EnsureTrackingAsync(connection, inventory, actor, byProduct.VariantId, correctionDate);
            var receipt = await inventory.ReceiveAsync(Tenant, actor, Entity,
                new ConfirmStockMovementRequest(byProduct.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    byProduct.UomId, 1m, correctionDate, correctionDate, $"t30-d14-{suffix}:{Guid.CreateVersion7():N}",
                    "t30-d14-reversal-fixture", Guid.CreateVersion7(), StockStatus.Available, lot, serial,
                    UnitCost: 10m, CurrencyCode: "EGP"), Guid.CreateVersion7(), null, CancellationToken.None);
            Assert.Equal("Confirmed", receipt.Status);
            return (receipt, Assert.Single(receipt.MovementIds));
        }

        var staleSourceReceipt = await ReceiveRecoveryReceipt("stale-source-receipt");
        var staleReceiptMovementCount = await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, staleSourceReceipt.Receipt.OperationId);
        var staleSourceCorrection = await corrections.CreateAsync(Tenant, actor, Entity,
            new CreateInventoryValueCorrectionRequest(byProduct.VariantId, 1m, "EGP", correctionDate,
                $"t30-d14-stale-source:{Guid.CreateVersion7():N}", "approved_cost_evidence", staleSourceReceipt.Movement),
            Guid.CreateVersion7(), CancellationToken.None);
        await ReceiveRecoveryReceipt("stale-interleaving-receipt");
        var staleResult = await corrections.ApproveAndPostAsync(Tenant, Guid.CreateVersion7(), Entity,
            staleSourceCorrection.Id, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Stale", staleResult.Status);
        var staleReversal = await inventory.ReverseOperationAsync(Tenant.Value, actor, Entity,
            staleSourceReceipt.Receipt.OperationId, today, today, $"t30-d14-stale-reverse:{Guid.CreateVersion7():N}");
        Assert.NotEqual(Guid.Empty, staleReversal);
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3 and event_type='Stale'",
            Tenant.Value, Entity, staleSourceCorrection.Id));
        var afterStaleReversal = await ReadRowAsync(connection,
            "select quantity,carrying_value from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, byProduct.VariantId);
        Assert.NotNull(afterStaleReversal);
        Assert.Equal(Convert.ToDecimal(beforeRecovery[0], CultureInfo.InvariantCulture) + 1m,
            Convert.ToDecimal(afterStaleReversal![0], CultureInfo.InvariantCulture));
        Assert.Equal(Convert.ToDecimal(beforeRecovery[1], CultureInfo.InvariantCulture) + 10m,
            Convert.ToDecimal(afterStaleReversal[1], CultureInfo.InvariantCulture));
        Assert.Equal(staleReceiptMovementCount, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, staleSourceReceipt.Receipt.OperationId));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, staleReversal));

        // A posted correction is never edited or silently ignored. The user posts
        // an independently approved, equal-and-opposite source correction first;
        // the original receipt can then be reversed at its own immutable amount.
        var postedSourceReceipt = await ReceiveRecoveryReceipt("posted-source-receipt");
        var postedReceiptMovementCount = await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, postedSourceReceipt.Receipt.OperationId);
        var postedSourceCorrection = await corrections.CreateAsync(Tenant, actor, Entity,
            new CreateInventoryValueCorrectionRequest(byProduct.VariantId, 1m, "EGP", correctionDate,
                $"t30-d14-posted-source:{Guid.CreateVersion7():N}", "approved_cost_evidence", postedSourceReceipt.Movement),
            Guid.CreateVersion7(), CancellationToken.None);
        var postedSourceCorrectionResult = await corrections.ApproveAndPostAsync(Tenant, Guid.CreateVersion7(), Entity,
            postedSourceCorrection.Id, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Posted", postedSourceCorrectionResult.Status);
        var requiresCompensation = await Assert.ThrowsAsync<InventoryException>(() => inventory.ReverseOperationAsync(
            Tenant.Value, actor, Entity, postedSourceReceipt.Receipt.OperationId, today, today,
            $"t30-d14-posted-reverse-denied:{Guid.CreateVersion7():N}"));
        Assert.Equal("inventory.value_corrected_receipt_reversal_requires_revaluation", requiresCompensation.Code);
        var compensation = await corrections.CreateAsync(Tenant, Guid.CreateVersion7(), Entity,
            new CreateInventoryValueCorrectionRequest(byProduct.VariantId, -1m, "EGP", correctionDate,
                $"t30-d14-source-compensation:{Guid.CreateVersion7():N}", "approved_cost_evidence", postedSourceReceipt.Movement),
            Guid.CreateVersion7(), CancellationToken.None);
        var compensationResult = await corrections.ApproveAndPostAsync(Tenant, Guid.CreateVersion7(), Entity,
            compensation.Id, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Posted", compensationResult.Status);
        Assert.Equal(10m, await ScalarDecimalAsync(connection,
            "select remaining_carrying_value from business_inventory.cost_layer where tenant_id=$1 and legal_entity_id=$2 and source_valuation_id=(select id from business_inventory.valuation_entry where tenant_id=$1 and legal_entity_id=$2 and movement_id=$3)",
            Tenant.Value, Entity, postedSourceReceipt.Movement));
        var postedReceiptReversal = await inventory.ReverseOperationAsync(Tenant.Value, actor, Entity,
            postedSourceReceipt.Receipt.OperationId, today, today, $"t30-d14-posted-reverse-after-compensation:{Guid.CreateVersion7():N}");
        Assert.NotEqual(Guid.Empty, postedReceiptReversal);
        var finalRecoveryState = await ReadRowAsync(connection,
            "select quantity,carrying_value from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3",
            Tenant.Value, Entity, byProduct.VariantId);
        Assert.NotNull(finalRecoveryState);
        Assert.Equal(Convert.ToDecimal(beforeRecovery[0], CultureInfo.InvariantCulture) + 1m,
            Convert.ToDecimal(finalRecoveryState![0], CultureInfo.InvariantCulture));
        Assert.Equal(Convert.ToDecimal(beforeRecovery[1], CultureInfo.InvariantCulture) + 10m,
            Convert.ToDecimal(finalRecoveryState[1], CultureInfo.InvariantCulture));
        Assert.Equal(2L, await CountAsync(connection,
            "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id in ($3,$4) and event_type='Posted'",
            Tenant.Value, Entity, postedSourceCorrection.Id, compensation.Id));
        Assert.Equal(postedReceiptMovementCount, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, postedSourceReceipt.Receipt.OperationId));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from business_inventory.stock_movement_entry where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3",
            Tenant.Value, Entity, postedReceiptReversal));

        var migrationIssue = await restartedFactory.Services.GetRequiredService<InventoryService>().IssueAsync(Tenant, actor, Entity,
            new ConfirmStockMovementRequest(byProduct.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                byProduct.UomId, 1m, today, today, $"t30-d14-upgrade-issue:{Guid.CreateVersion7():N}",
                "inventory", Guid.CreateVersion7(), StockStatus.Available, byProductLotId, byProductSerialId,
                CurrencyCode: "EGP"), Guid.CreateVersion7(), null, CancellationToken.None);
        Assert.Equal("Confirmed", migrationIssue.Status);
        await AssertValueCorrectionUpgradeBackfillAsync();
    }

    private static async Task AssertValueCorrectionUpgradeBackfillAsync()
    {
        var admin = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(admin), "Disposable migration administrator connection is required.");
        var adminBuilder = new NpgsqlConnectionStringBuilder(admin);
        Assert.True(adminBuilder.Database?.StartsWith("acceptance_", StringComparison.OrdinalIgnoreCase) == true,
            "Migration upgrade verification must run only in the disposable acceptance database.");
        await using var connection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var legacyConsumption = await ReadRowInTransactionAsync(connection, transaction, """
            select c.tenant_id,c.legal_entity_id,c.id,c.movement_id,c.quantity,c.unit_cost,v.value_delta
            from business_inventory.cost_layer_consumption c
            join business_inventory.valuation_entry v on v.tenant_id=c.tenant_id
              and v.legal_entity_id=c.legal_entity_id and v.movement_id=c.movement_id
            order by c.consumed_at,c.id limit 1
            """);
        Assert.NotNull(legacyConsumption);
        var tenantId = (Guid)legacyConsumption![0];
        var legalEntityId = (Guid)legacyConsumption[1];
        var consumptionId = (Guid)legacyConsumption[2];
        var movementId = (Guid)legacyConsumption[3];
        var quantity = Convert.ToDecimal(legacyConsumption[4], CultureInfo.InvariantCulture);
        var sourceMovementValue = Convert.ToDecimal(legacyConsumption[6], CultureInfo.InvariantCulture);
        Assert.True(quantity > 0m && sourceMovementValue < 0m);

        // Model an earlier schema row whose rounded unit-cost product differs from
        // the immutable movement value by a fraction; upgrade must conserve the
        // original fact rather than multiplying the rounded snapshot.
        await ExecuteInTransactionAsync(connection, transaction,
            "update business_inventory.cost_layer_consumption set unit_cost=unit_cost+0.000001 where tenant_id=$1 and id=$2",
            tenantId, consumptionId);
        await ExecuteInTransactionAsync(connection, transaction, """
            drop table business_inventory.inventory_value_correction_event;
            drop table business_inventory.inventory_value_correction_allocation;
            drop table business_inventory.inventory_value_correction;
            alter table business_inventory.cost_layer_consumption drop column value_amount;
            alter table business_inventory.cost_layer drop column remaining_carrying_value;
            """);

        var migrationPath = FindRepositoryFile("backend/DbMigrator/Database/bootstrap/inventory-forward-fix-value-only-corrections.sql");
        var migrationSql = await File.ReadAllTextAsync(migrationPath);
        await ExecuteInTransactionAsync(connection, transaction, migrationSql);

        var reconstructedMovementValue = await ScalarInTransactionAsync<decimal>(connection, transaction, """
            select sum(c.value_amount) from business_inventory.cost_layer_consumption c
            where c.tenant_id=$1 and c.legal_entity_id=$2 and c.movement_id=$3
            """, tenantId, legalEntityId, movementId);
        Assert.Equal(Math.Abs(sourceMovementValue), reconstructedMovementValue);
        var layerReconciliation = await ReadRowInTransactionAsync(connection, transaction, """
            select s.quantity,coalesce(sum(l.remaining_quantity),0),s.carrying_value,
                   coalesce(sum(l.remaining_carrying_value),0)
            from business_inventory.cost_state s
            left join business_inventory.cost_layer l on l.tenant_id=s.tenant_id
              and l.legal_entity_id=s.legal_entity_id and l.product_variant_id=s.product_variant_id
            where s.tenant_id=$1 and s.legal_entity_id=$2 and s.product_variant_id=(
                select product_variant_id from business_inventory.stock_movement_entry
                where tenant_id=$1 and legal_entity_id=$2 and id=$3)
            group by s.quantity,s.carrying_value
            """, tenantId, legalEntityId, movementId);
        Assert.NotNull(layerReconciliation);
        Assert.Equal(Convert.ToDecimal(layerReconciliation![0], CultureInfo.InvariantCulture), Convert.ToDecimal(layerReconciliation[1], CultureInfo.InvariantCulture));
        Assert.Equal(Convert.ToDecimal(layerReconciliation[2], CultureInfo.InvariantCulture), Convert.ToDecimal(layerReconciliation[3], CultureInfo.InvariantCulture));
        await transaction.RollbackAsync();
    }

    private static string FindRepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException($"Could not locate governed repository file '{relativePath}'.");
    }

    private static async Task ExecuteInTransactionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarInTransactionAsync<T>(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null ? throw new InvalidOperationException("Expected migration evidence was missing.")
            : (T)Convert.ChangeType(result, typeof(T), CultureInfo.InvariantCulture);
    }

    private static async Task<object[]?> ReadRowInTransactionAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        var row = new object[reader.FieldCount];
        reader.GetValues(row);
        return row;
    }

    [Fact(DisplayName = "T33 valued inventory reversal crosses a closed period with exact Ledger reconciliation")]
    public async Task T33CrossPeriodInventoryReversalPreservesValuationAndPeriodControls()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = Guid.CreateVersion7();
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var ledger = factory.Services.GetRequiredService<LedgerRepository>();
        var warehouse = await CreateAcceptanceWarehouseAsync(inventory, actor);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var closedFiscalYear = await ledger.CreateFiscalYearAsync(Tenant, new(Entity),
            new CreateFiscalYearRequest($"T33-SOURCE-{Guid.CreateVersion7():N}", new(2030, 1, 1), new(2030, 12, 31)), CancellationToken.None);
        var closedSourcePeriod = await ledger.CreatePeriodAsync(Tenant, new(Entity),
            new CreatePeriodRequest(closedFiscalYear.Id, "01", new(2030, 1, 1), new(2030, 1, 31), 1), CancellationToken.None);
        var originalDate = new DateOnly(2030, 1, 10);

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

        Assert.True(await ledger.SetPeriodStatusAsync(Tenant, new(Entity), closedSourcePeriod.Id, PeriodStatus.Closed, actor, Guid.CreateVersion7(), CancellationToken.None));
        await Assert.ThrowsAsync<InventoryException>(() => inventory.ReverseOperationAsync(Tenant.Value, actor, Entity,
            first.OperationId, new DateOnly(2030, 1, 11), new DateOnly(2030, 1, 11), $"t33-closed-reversal:{Guid.CreateVersion7():N}"));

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
        var reversalEvidence = await ReadRowAsync(connection, """
            select m.id,m.signed_base_quantity,v.quantity_delta,v.value_delta,v.currency_code,v.accounting_fact_id,
                   f.status,e.id
            from business_inventory.stock_movement_entry m
            join business_inventory.valuation_entry v on v.tenant_id=m.tenant_id and v.legal_entity_id=m.legal_entity_id and v.movement_id=m.id
            join finance_ledger.accounting_fact f on f.tenant_id=v.tenant_id and f.id=v.accounting_fact_id
            join finance_ledger.journal_entry e on e.tenant_id=f.tenant_id and e.fact_id=f.id
            where m.tenant_id=$1 and m.legal_entity_id=$2 and m.operation_id=$3
            """, Tenant.Value, Entity, reversal);
        Assert.NotNull(reversalEvidence);
        Assert.Equal(-1m, Convert.ToDecimal(reversalEvidence![1], CultureInfo.InvariantCulture));
        Assert.Equal(-1m, Convert.ToDecimal(reversalEvidence[2], CultureInfo.InvariantCulture));
        Assert.Equal(-40m, Convert.ToDecimal(reversalEvidence[3], CultureInfo.InvariantCulture));
        Assert.Equal("EGP", Convert.ToString(reversalEvidence[4], CultureInfo.InvariantCulture));
        var reversalFactId = (Guid)reversalEvidence[5]!;
        Assert.Equal("Posted", Convert.ToString(reversalEvidence[6], CultureInfo.InvariantCulture));
        var reversalJournalId = (Guid)reversalEvidence[7]!;
        var reversalLines = await ReadRowAsync(connection, """
            select count(*),coalesce(sum(debit),0),coalesce(sum(credit),0),coalesce(sum(debit-credit),0)
            from finance_ledger.journal_entry_line where tenant_id=$1 and journal_entry_id=$2
            """, Tenant.Value, reversalJournalId);
        Assert.NotNull(reversalLines);
        Assert.True(Convert.ToInt64(reversalLines![0], CultureInfo.InvariantCulture) >= 2);
        Assert.Equal(40m, Convert.ToDecimal(reversalLines[1], CultureInfo.InvariantCulture));
        Assert.Equal(40m, Convert.ToDecimal(reversalLines[2], CultureInfo.InvariantCulture));
        Assert.Equal(0m, Convert.ToDecimal(reversalLines[3], CultureInfo.InvariantCulture));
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
        using var factory = CreateTracedFactory(connection);
        var actor = Guid.CreateVersion7();
        var repository = factory.Services.GetRequiredService<InventoryRepository>();
        var warehouse = await ReadWarehouseAsync(connection);
        var component = await ReadVariantAsync(connection, "4eb9a971-d48b-9659-9458-e144cd0d8a10", "EA");
        var date = new DateOnly(2026, 12, 10);
        var measurements = new List<(int Lines, double Milliseconds, long DatabaseCommands)>();
        var databaseTimings = new Dictionary<string, (long Count, long DurationTicks)>(StringComparer.Ordinal);

        foreach (var lineCount in new[] { 1, 20, 100, 500 })
        {
            databaseTimings.Clear();
            var requests = Enumerable.Range(0, lineCount).Select(index =>
                new ConfirmStockMovementRequest(component.VariantId, warehouse.WarehouseId, warehouse.LocationId,
                    component.UomId, 1m, date, date, $"t46:{lineCount}:{index}:{Guid.CreateVersion7():N}",
                    "t46-performance", Guid.CreateVersion7(), StockStatus.Available, UnitCost: 10m, CurrencyCode: "EGP")).ToArray();
            var timer = Stopwatch.StartNew();
            IReadOnlyList<InventoryOperationResult> committed = [];
            var commandCount = await CountNpgsqlCommandsAsync(async () =>
                committed = await repository.ReceiveBatchAsync(Tenant, actor, Entity, requests, Guid.CreateVersion7(), CancellationToken.None), databaseTimings);
            timer.Stop();
            Assert.Equal(lineCount, committed.Count);
            measurements.Add((lineCount, timer.Elapsed.TotalMilliseconds, commandCount));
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
        output.WriteLine($"T46/IN33 workload database={new NpgsqlConnectionStringBuilder(connection).Database}; source=InventoryRepository.ReceiveBatchAsync; concurrency=8 hot-product commands; measurements={string.Join(", ", measurements.Select(item => $"{item.Lines} lines/{item.Milliseconds:F1}ms/{item.DatabaseCommands} database commands"))}");
        output.WriteLine($"T46/IN33 database-command-profile={string.Join(" | ", databaseTimings.OrderByDescending(item => item.Value.DurationTicks).Take(8).Select(item => $"{item.Value.Count}x/{TimeSpan.FromTicks(item.Value.DurationTicks).TotalMilliseconds:F1}ms {item.Key}"))}");
        output.WriteLine($"T46/IN33 query-plan={string.Join(" | ", planLines)}");
        Assert.NotEmpty(planLines);
    }

    private static async Task<(Guid VariantId, Guid UomId)> ReadVariantAsync(string connection, string variant, string code)
    {
        var variantId = Guid.Parse(variant);
        var row = await ReadRowAsync(connection, "select pu.variant_id,pu.uom_id from foundation_catalog.product_uom pu join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id where pu.tenant_id=$1 and pu.variant_id=$2 and u.code=$3 and pu.is_base", Tenant.Value, variantId, code);
        if (row is null)
        {
            var seededState = await ReadRowAsync(connection, "select v.id,p.product_template_code,u.code,pu.is_base from foundation_catalog.product_variant v join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id left join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id left join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id where v.tenant_id=$1 and v.id=$2 order by pu.is_base desc limit 1", Tenant.Value, variantId);
            throw new InvalidOperationException(seededState is null
                ? $"Canonical seeded variant {variantId:D} is not visible for tenant {Tenant.Value:D}."
                : $"Canonical seeded variant {variantId:D} is visible as product {seededState[1]}, but its base UOM is {seededState[2] ?? "<missing>"} (is_base={seededState[3]}); expected {code}.");
        }
        return ((Guid)row![0], (Guid)row[1]);
    }

    private static async Task<(Guid VariantId, Guid UomId)> ReadAlternativeVariantAsync(string connection, string uomCode, params Guid[] excludedVariants)
    {
        var row = await ReadRowAsync(connection, """
            select pu.variant_id,pu.uom_id
              from foundation_catalog.product_uom pu
              join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
             where pu.tenant_id=$1 and pu.is_base and u.code=$3
               and not (pu.variant_id=any($4::uuid[]))
               and not exists(select 1 from business_inventory.product_inventory_profile p
                               where p.tenant_id=pu.tenant_id and p.legal_entity_id=$2 and p.product_variant_id=pu.variant_id)
               and not exists(select 1 from business_inventory.stock_movement_entry m
                               where m.tenant_id=pu.tenant_id and m.legal_entity_id=$2 and m.product_variant_id=pu.variant_id)
             order by pu.variant_id limit 1
            """, Tenant.Value, Entity, uomCode, excludedVariants);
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

    private static async Task<(Guid WarehouseId, Guid LocationId)> CreateAcceptanceWarehouseAsync(InventoryService inventory, Guid actor)
    {
        var warehouse = await inventory.CreateWarehouseAsync(Tenant, actor, Entity,
            new CreateWarehouseRequest($"ACPT-{Guid.CreateVersion7():N}"[..25], "Inventory financial acceptance", LocationTrackingMode.WarehouseOnly, null),
            Guid.CreateVersion7(), CancellationToken.None);
        return (warehouse.Id, warehouse.DefaultLocationId);
    }

    private static async Task<(Guid WarehouseId, Guid LocationId)> ReadWarehouseAsync(string connection)
    {
        var row = await ReadRowAsync(connection,
            "select id,default_location_id from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' order by code limit 1",
            Tenant.Value, Entity);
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
    private static async Task<decimal> ComputeExpectedIssueValueAsync(string connection, Guid variantId, decimal requestedQuantity)
    {
        var state = await ReadRowAsync(connection, "select quantity,carrying_value,average_unit_cost,costing_method,currency_code from business_inventory.cost_state where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", Tenant.Value, Entity, variantId);
        Assert.NotNull(state);
        Assert.Equal("EGP", ((string)state![4]).Trim());
        var quantity = (decimal)state[0];
        Assert.True(quantity >= requestedQuantity, $"Independent cost fixture has only {quantity} units after receipt; issue requests {requestedQuantity}.");
        if ((string)state[3] == "MovingAverage")
            return decimal.Round(requestedQuantity * (decimal)state[2], 6, MidpointRounding.ToEven);

        Assert.Equal("FIFO", (string)state[3]);
        var layers = new List<(decimal Quantity, decimal UnitCost)>();
        await using (var db = new NpgsqlConnection(connection))
        {
            await db.OpenAsync();
            await SetTenantAsync(db);
            await using var command = new NpgsqlCommand("select remaining_quantity,unit_cost from business_inventory.cost_layer where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and remaining_quantity>0 order by effective_at,id", db);
            command.Parameters.AddWithValue(Tenant.Value); command.Parameters.AddWithValue(Entity); command.Parameters.AddWithValue(variantId);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) layers.Add((reader.GetDecimal(0), reader.GetDecimal(1)));
        }
        var remaining = requestedQuantity;
        var expected = 0m;
        foreach (var layer in layers)
        {
            var used = Math.Min(remaining, layer.Quantity);
            expected = decimal.Round(expected + used * layer.UnitCost, 6, MidpointRounding.ToEven);
            remaining -= used;
            if (remaining == 0m) break;
        }
        Assert.Equal(0m, remaining);
        return expected;
    }
    private static async Task<long> CountAsync(string connection, string sql, params object[] values) => Convert.ToInt64(await ScalarAsync(connection, sql, values), CultureInfo.InvariantCulture);
    private static async Task<decimal> ScalarDecimalAsync(string connection, string sql, params object[] values) => Convert.ToDecimal(await ScalarAsync(connection, sql, values), CultureInfo.InvariantCulture);
    private static async Task ExecuteSqlAsync(string connection, string sql, params object[] values)
    {
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync(); await SetTenantAsync(db);
        await using var command = new NpgsqlCommand(sql, db); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); await command.ExecuteNonQueryAsync();
    }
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

    private static WebApplicationFactory<Program> CreateTracedFactory(string connection) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development")
                .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["TODIR_DATABASE_CONNECTION"] = connection,
                    ["TODIR_RABBITMQ_HOST"] = string.Empty
                }))
                .UseSetting("TODIR_DATABASE_CONNECTION", connection)
                .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
                .ConfigureTestServices(services =>
                {
                    var dataSourceBuilder = new NpgsqlDataSourceBuilder(connection);
                    dataSourceBuilder.ConfigureTracing(options => options.EnablePhysicalOpenTracing(false));
                    services.AddSingleton(dataSourceBuilder.Build());
                });
        });

    private static async Task<long> CountNpgsqlCommandsAsync(Func<Task> operation,
        Dictionary<string, (long Count, long DurationTicks)>? commandTimings = null)
    {
        long count = 0;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(source.Name, "Npgsql", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                Interlocked.Increment(ref count);
                if (commandTimings is null) return;
                var statement = activity.GetTagItem("db.query.text") as string
                    ?? activity.GetTagItem("db.statement") as string
                    ?? activity.DisplayName;
                var shape = string.Join(' ', statement.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (shape.Length > 220) shape = shape[..220];
                lock (commandTimings)
                {
                    commandTimings.TryGetValue(shape, out var current);
                    commandTimings[shape] = (current.Count + 1, current.DurationTicks + activity.Duration.Ticks);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);
        await operation();
        return count;
    }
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
