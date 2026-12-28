extern alias WorkerAssembly;

using Core.Messaging;
using MassTransit;
using MassTransit.Testing;
using System.Net;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Services;
using Modules.Construction;
using Modules.Expenses.DTOs;
using Modules.Expenses.Repositories;
using Modules.Projects.Services;
using Modules.Invoicing.Services;
using Modules.Purchasing.Services;
using Modules.Ledger.Entities;
using Modules.Ledger.Repositories;
using Npgsql;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Construction;
using Shared.Contracts.Projects;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ProjectsCrossModuleAcceptanceTests
{
    [Fact(DisplayName = "Construction cash service purchase resumes the Expenses owner command exactly once")]
    public async Task ConstructionCashServicePurchaseIsDurableAndIdempotent()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var sites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "cash-service-site-" + Guid.CreateVersion7().ToString("N"),
            new(project, "CS-" + Guid.CreateVersion7().ToString("N")[..8], "Cash service acceptance site"),
            Guid.CreateVersion7(), CancellationToken.None);
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var category = await expenses.CreateCategoryAsync(AtlasTenant,
            new CreateExpenseCategoryRequest(AtlasEntity,"UX10-SVC-"+Guid.CreateVersion7().ToString("N")[..8],"UX10 service purchase",false),CancellationToken.None);
        var categoryVersion = await expenses.CreateCategoryVersionAsync(AtlasTenant,AtlasEntity,category.Id,
            new CreateExpenseCategoryVersionRequest(false,null,DateOnly.FromDateTime(DateTime.UtcNow.Date),null),CancellationToken.None);
        categoryVersion = await expenses.PublishCategoryVersionAsync(AtlasTenant,AtlasEntity,categoryVersion.Id,
            new PublishExpenseCategoryVersionRequest(),CancellationToken.None);
        var key = "cash-service-" + Guid.CreateVersion7().ToString("N");
        var request = new ConstructionCashPurchaseRequest("ServiceExpense", project, categoryVersion.Id, "Concrete test service",
            DateOnly.FromDateTime(DateTime.UtcNow), 875.25m, "EGP", "PettyCash", "Concrete quality testing", key);
        var first = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.Equal("Finalized", first.State);
        var replay = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.Equal("Finalized", first.State);
        Assert.Equal("Finalized", first.ExpenseState);
        Assert.NotEqual("Paid", first.State);
        Assert.Equal(first.ExpenseId, replay.ExpenseId);
        Assert.Equal(first.SiteExpenseLinkId, replay.SiteExpenseLinkId);
        Assert.Equal(875.25m, replay.Amount);
        Assert.Equal("EGP", replay.CurrencyCode);
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from business_expenses.expense where tenant_id=$1 and legal_entity_id=$2 and id=$3 and expense_state='Finalized' and accounting_state='Posted' and settlement_state='NotApplicable'",
            AtlasTenant.Value, AtlasEntity, first.ExpenseId!.Value));
        var links = await transitions.ListExpenseLinksAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None);
        Assert.Single(links, item => item.ExpenseId == first.ExpenseId && item.Amount == 875.25m);
        var conflict = await Assert.ThrowsAsync<ConstructionException>(() => transitions.CreateCashPurchaseAsync(AtlasTenant,
            AtlasEntity, site.Id, actor.ActorId, actor.MembershipId, request with { Amount = 876m }, key, CancellationToken.None));
        Assert.Equal("construction.idempotency_conflict", conflict.Code);
        var otherSite = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "cash-service-other-site-" + Guid.CreateVersion7().ToString("N"), new(project, "CO-" + Guid.CreateVersion7().ToString("N")[..8], "Other cash service site"),
            Guid.CreateVersion7(), CancellationToken.None);
        var crossSite = await Assert.ThrowsAsync<ConstructionException>(() => transitions.CreateCashPurchaseAsync(AtlasTenant,
            AtlasEntity, otherSite.Id, actor.ActorId, actor.MembershipId, request, key, CancellationToken.None));
        Assert.Equal("construction.idempotency_site_conflict", crossSite.Code);
    }

    [Fact(DisplayName = "Construction goods cash purchase resumes receipt, supplier invoice and supplier payment once")]
    public async Task ConstructionGoodsCashPurchaseCompletesOwnerChainAndReplays()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var sites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var purchasing = factory.Services.GetRequiredService<Modules.Purchasing.Services.PurchasingService>();
        var payments = factory.Services.GetRequiredService<PaymentsService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var site = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "cash-goods-site-" + suffix, new(project, "CG-" + suffix[..8], "Cash goods acceptance site"), Guid.CreateVersion7(), CancellationToken.None);
        var supplier = await FindPartyAsync(connection, AtlasTenant, "Supplier");
        var warehouse = await ReadInventoryWarehouseAsync(connection, AtlasTenant, AtlasEntity);
        var productVariantId = (Guid)(await ScalarAsync(connection,
            "select id from foundation_catalog.product_variant where tenant_id=$1 and sku='EG-2-0001' and status='Active'",
            AtlasTenant.Value))!;
        var productUom = (Guid)(await ScalarAsync(connection,
            "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' order by effective_from desc limit 1",
            AtlasTenant.Value,productVariantId))!;
        var productUnitCode = (string)(await ScalarAsync(connection,
            "select code from foundation_catalog.uom where tenant_id=$1 and id=$2 and status='Active'",
            AtlasTenant.Value,productUom))!;
        var orderId = await purchasing.CreateAsync(AtlasTenant, actor.ActorId,
            new Modules.Purchasing.DTOs.CreatePurchaseOrderRequest(AtlasEntity, null, supplier, "EGP", today, null, false,
                [new Modules.Purchasing.DTOs.PurchaseOrderLineRequest(productVariantId, productUom, productUnitCode, "Construction site materials", 2m, 125m, "Approved construction goods cost")],
                ProjectId: project), true, Guid.CreateVersion7(), CancellationToken.None);
        var order = await purchasing.GetAsync(AtlasTenant, AtlasEntity, orderId, true, CancellationToken.None);
        Assert.NotNull(order);
        await purchasing.ApproveAsync(AtlasTenant,actor.ActorId,AtlasEntity,orderId,
            new Modules.Purchasing.DTOs.PurchaseOrderCommandRequest(order!.Version,"ux10-approve-"+suffix),Guid.CreateVersion7(),CancellationToken.None);
        order = await purchasing.GetAsync(AtlasTenant, AtlasEntity, orderId, true, CancellationToken.None);
        Assert.Equal("Approved",order!.State);
        var account = await payments.CreateAccountAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, null, "CG-BANK-" + suffix[..8], "Construction goods payment account", PaymentAccountType.Bank,
                "SingleCurrency", "EGP", "Acceptance bank", "Acceptance account", "****1234", null), Guid.CreateVersion7(), CancellationToken.None);
        var key = "cash-goods-" + suffix;
        var request = new ConstructionCashPurchaseRequest("Goods", project, null, "Supplier goods purchase", today,
            199m, "EGP", "SupplierPayment", "Construction materials", key, orderId, "CG-INV-" + suffix[..10], null,
            [new(order!.Lines.Single().Id, 2m, warehouse.WarehouseId, warehouse.LocationId)], account.Id, "BankTransfer", today);
        var first = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.True(first.State == "PendingPayment", $"Goods purchase stopped at {first.State} with {first.AttentionCode}; receipt={first.ReceiptIds?.Count}; invoice={first.InvoiceState}; payment={first.PaymentState}");
        Assert.Equal("Completed",first.PaymentState);
        Assert.Equal("PartiallyApplied",first.PaymentApplicationState);
        var subledger = factory.Services.GetRequiredService<Shared.Contracts.Subledger.ISubledgerCapabilities>();
        var initialBalance = await subledger.GetSourceSettlementSummaryAsync(AtlasTenant,
            new Shared.Primitives.Identifiers.LegalEntityId(AtlasEntity), "Bill", first.SupplierInvoiceId!.Value, CancellationToken.None);
        Assert.NotNull(initialBalance);
        var invoiceNet = (decimal)(await ScalarAsync(connection,
            "select net_total from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId!.Value))!;
        var invoiceTax = (decimal)(await ScalarAsync(connection,
            "select tax_total from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId!.Value))!;
        var invoiceGross = (decimal)(await ScalarAsync(connection,
            "select gross_total from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId!.Value))!;
        Assert.Equal(invoiceNet + invoiceTax, invoiceGross);
        Assert.Equal(invoiceGross, decimal.Parse(initialBalance!.OriginalAmount, CultureInfo.InvariantCulture));
        Assert.Equal(request.Amount, decimal.Parse(initialBalance.SettledAmount, CultureInfo.InvariantCulture));
        Assert.True(decimal.Parse(initialBalance.OpenAmount, CultureInfo.InvariantCulture) > 0m);
        var payablePage = await subledger.ListOpenItemsAsync(AtlasTenant,
            new Shared.Contracts.Subledger.OpenItemListQuery(new Shared.Primitives.Identifiers.LegalEntityId(AtlasEntity), supplier,
                Shared.Contracts.Subledger.SubledgerDirectionContract.Payable, true, 200, null, CurrencyCode: "EGP"),
            CancellationToken.None);
        var openItemIds = payablePage.Items.Where(item => item.SourceType == "Bill"
                && item.SourceReference == first.SupplierInvoiceId!.Value.ToString("D")
                && item.PartyId == supplier
                && item.Direction == Shared.Contracts.Subledger.SubledgerDirectionContract.Payable
                && item.TransactionCurrency == "EGP")
            .Select(item => item.Id).ToArray();
        Assert.NotEmpty(openItemIds);
        var paymentCountBeforeInvalidSource = await ScalarAsync(connection,
            "select count(*) from finance_payments.payment where tenant_id=$1 and legal_entity_id=$2 and payment_type='SupplierPayment' and source_reference=$3",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId.Value.ToString("D"));
        var wrongInvoice = await Assert.ThrowsAsync<PaymentException>(() => payments.PayInvoiceAsync(AtlasTenant, actor.ActorId,
            actor.MembershipId, Guid.CreateVersion7(), new(AtlasEntity, null, supplier, Guid.CreateVersion7(), account.Id,
                "BankTransfer", 1m, "EGP", today, today, "wrong invoice source", "invalid-source-" + suffix, openItemIds), CancellationToken.None));
        Assert.Equal("payments.supplier_invoice_balance_unavailable", wrongInvoice.Code);
        Assert.Equal(paymentCountBeforeInvalidSource, await ScalarAsync(connection,
            "select count(*) from finance_payments.payment where tenant_id=$1 and legal_entity_id=$2 and payment_type='SupplierPayment' and source_reference=$3",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId.Value.ToString("D")));
        var replay = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.True(replay.State == "PendingPayment",$"Replay stopped at {replay.State} with {replay.AttentionCode}");
        Assert.Equal("PendingPayment", first.State);
        Assert.Equal("Finalized", first.InvoiceState);
        Assert.Equal("Completed", first.PaymentState);
        Assert.NotNull(first.SupplierInvoiceId);
        Assert.NotNull(first.PaymentId);
        Assert.NotEmpty(first.ReceiptIds!);
        Assert.Equal(first.PaymentId, replay.PaymentId);
        Assert.Equal(first.PaymentApplicationState,replay.PaymentApplicationState);
        Assert.Equal(first.SupplierInvoiceId, replay.SupplierInvoiceId);
        Assert.Equal(first.ReceiptIds, replay.ReceiptIds);
        var outstanding = decimal.Parse(initialBalance.OpenAmount, CultureInfo.InvariantCulture);
        var refreshedOpenItems = new List<Shared.Contracts.Subledger.PartyOpenItemResult>();
        foreach (var openItemId in openItemIds)
        {
            var refreshedItem = await subledger.GetOpenItemAsync(AtlasTenant,
                new Shared.Primitives.Identifiers.LegalEntityId(AtlasEntity), openItemId, CancellationToken.None);
            Assert.NotNull(refreshedItem);
            refreshedOpenItems.Add(refreshedItem!);
        }
        Assert.All(refreshedOpenItems, item => Assert.Equal("Bill", item.SourceType));
        Assert.All(refreshedOpenItems, item => Assert.Equal(first.SupplierInvoiceId.Value.ToString("D"), item.SourceReference));
        Assert.Equal(outstanding, refreshedOpenItems.Sum(item => decimal.Parse(item.OpenTransactionAmount, CultureInfo.InvariantCulture)));
        var finalSettlement = await payments.PayInvoiceAsync(AtlasTenant, actor.ActorId, actor.MembershipId, Guid.CreateVersion7(),
            new(AtlasEntity, null, supplier, first.SupplierInvoiceId.Value, account.Id, "BankTransfer", outstanding, "EGP", today,
                today, request.SupplierInvoiceNumber!, "cash-goods-final-settlement-" + suffix, openItemIds), CancellationToken.None);
        Assert.Equal("Applied", finalSettlement.ApplicationState);
        var fullySettled = await subledger.GetSourceSettlementSummaryAsync(AtlasTenant,
            new Shared.Primitives.Identifiers.LegalEntityId(AtlasEntity), "Bill", first.SupplierInvoiceId.Value, CancellationToken.None);
        Assert.NotNull(fullySettled);
        Assert.Equal(0m, decimal.Parse(fullySettled!.OpenAmount, CultureInfo.InvariantCulture));
        Assert.Equal(decimal.Parse(fullySettled.OriginalAmount, CultureInfo.InvariantCulture),
            decimal.Parse(fullySettled.SettledAmount, CultureInfo.InvariantCulture));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from finance_payments.payment where tenant_id=$1 and legal_entity_id=$2 and id=$3 and payment_type='SupplierPayment' and business_state='Completed' and source_type='Invoicing' and source_reference=$4",
            AtlasTenant.Value, AtlasEntity, first.PaymentId!.Value, first.SupplierInvoiceId!.Value.ToString("D")));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3 and lifecycle_state='Finalized' and supplier_invoice_number=$4",
            AtlasTenant.Value, AtlasEntity, first.SupplierInvoiceId!.Value, request.SupplierInvoiceNumber!));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(distinct receipt_id) from business_purchasing.purchase_order_receipt_link where tenant_id=$1 and legal_entity_id=$2 and purchase_order_id=$3",
            AtlasTenant.Value, AtlasEntity, orderId));
        var sourceLinks = await transitions.ListOwnerSourceLinksAsync(AtlasTenant,AtlasEntity,site.Id,actor.ActorId,actor.MembershipId,
            true,true,true,true,true,CancellationToken.None);
        foreach(var receiptId in first.ReceiptIds!)
            Assert.Contains(sourceLinks,link=>link.SourceModule=="inventory" && link.SourceType=="inventory-operation" && link.SourceId==receiptId);
    }

    [Fact(DisplayName = "Construction direct goods purchase reuses an authorized supplier invoice and completed payment")]
    public async Task ConstructionDirectGoodsPurchaseCreatesInventoryReceiptAndReusesExistingDocuments()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var sites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var invoicing = factory.Services.GetRequiredService<Modules.Invoicing.Services.InvoicingService>();
        var payments = factory.Services.GetRequiredService<PaymentsService>();
        var date = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var suffix = Guid.CreateVersion7().ToString("N");
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "cash-direct-goods-site-" + suffix, new(project, "CD-" + suffix[^8..], "Direct goods acceptance site"),
            Guid.CreateVersion7(), CancellationToken.None);
        var supplier = await FindPartyAsync(connection, AtlasTenant, "Supplier");
        var warehouse = await ReadInventoryWarehouseAsync(connection, AtlasTenant, AtlasEntity);
        var productVariantId = (Guid)(await ScalarAsync(connection,
            "select id from foundation_catalog.product_variant where tenant_id=$1 and sku='EG-2-0001' and status='Active'",
            AtlasTenant.Value))!;
        var productUom = (Guid)(await ScalarAsync(connection,
            "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' order by effective_from desc limit 1",
            AtlasTenant.Value, productVariantId))!;
        var invoiceNumber = "DIRECT-" + suffix[^10..];
        var invoiceId = await factory.Services.GetRequiredService<Shared.Contracts.Invoicing.IInvoicingSourceCapabilities>()
            .CreateDraftFromSourceAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
                new Shared.Contracts.Invoicing.InvoiceSourceDocumentContract("direct", Guid.CreateVersion7(),
                    "ConstructionSiteSupplierInvoice", "cash-direct-invoice-" + suffix, "Payable", AtlasEntity, null,
                    supplier, null, date, date, date, null, "EGP", "Exclusive", null, invoiceNumber, null,
                    [new Shared.Contracts.Invoicing.InvoiceSourceLineContract(productVariantId, productUom, null,
                        "Direct construction materials", "2", "125", SourceLineReference: productVariantId.ToString("D"))],
                    CreationProvenance: "DirectApi"), Guid.CreateVersion7(), CancellationToken.None);
        var draft = await invoicing.GetAsync(AtlasTenant, AtlasEntity, invoiceId, CancellationToken.None);
        Assert.NotNull(draft);
        await invoicing.FinalizeAsync(AtlasTenant, actor.ActorId, actor.MembershipId, AtlasEntity, invoiceId,
            draft!.Version, "cash-direct-invoice-finalize-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var compliance = await factory.Services.GetRequiredService<Shared.Contracts.Invoicing.IInvoiceComplianceSnapshotCapability>()
            .GetInvoiceComplianceSnapshotAsync(AtlasTenant, AtlasEntity, invoiceId, CancellationToken.None);
        Assert.NotNull(compliance);
        var total = decimal.Parse(compliance!.GrossAmount, CultureInfo.InvariantCulture);
        var account = await payments.CreateAccountAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, null, "CD-BANK-" + suffix[^8..], "Direct purchase account", PaymentAccountType.Bank,
                "SingleCurrency", "EGP", "Acceptance bank", "Acceptance account", "****1234", null),
            Guid.CreateVersion7(), CancellationToken.None);
        var subledger = factory.Services.GetRequiredService<Shared.Contracts.Subledger.ISubledgerCapabilities>();
        var payableItems = await subledger.ListOpenItemsAsync(AtlasTenant,
            new Shared.Contracts.Subledger.OpenItemListQuery(new Shared.Primitives.Identifiers.LegalEntityId(AtlasEntity), supplier,
                Shared.Contracts.Subledger.SubledgerDirectionContract.Payable, true, 200, null, CurrencyCode: "EGP"),
            CancellationToken.None);
        var invoiceOpenItemIds = payableItems.Items.Where(item => item.SourceType == "Bill"
            && item.SourceReference == invoiceId.ToString("D") && item.PartyId == supplier)
            .Select(item => item.Id).ToArray();
        Assert.NotEmpty(invoiceOpenItemIds);
        var completedPayment = await payments.PayInvoiceAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            Guid.CreateVersion7(), new(AtlasEntity, null, supplier, invoiceId, account.Id, "BankTransfer", total, "EGP",
                date, date, invoiceNumber, "cash-direct-payment-" + suffix, invoiceOpenItemIds), CancellationToken.None);
        Assert.Equal("Completed", completedPayment.PaymentState);
        Assert.Equal("Applied", completedPayment.ApplicationState);

        var key = "cash-direct-site-purchase-" + suffix;
        var request = new ConstructionCashPurchaseRequest("Goods", project, null, "Direct supplier goods purchase", date,
            total, "EGP", "SupplierPayment", "Direct site delivery without a purchase order", key,
            SupplierInvoiceNumber: invoiceNumber, SupplierInvoiceId: invoiceId, PaymentAccountId: account.Id,
            PaymentMethod: "BankTransfer", PaymentDate: date, SupplierPartyId: supplier,
            DirectGoodsLines: [new(productVariantId, productUom, 2m, warehouse.WarehouseId, warehouse.LocationId, 125m, "EGP")],
            ExistingPaymentId: completedPayment.PaymentId);
        var first = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.Equal("Paid", first.State);
        Assert.Equal(invoiceId, first.SupplierInvoiceId);
        Assert.Equal(completedPayment.PaymentId, first.PaymentId);
        var receiptId = Assert.Single(first.ReceiptIds!);
        var receipt = await factory.Services.GetRequiredService<Shared.Contracts.Inventory.IInventoryCapabilities>()
            .GetOperationSnapshotAsync(AtlasTenant.Value, AtlasEntity, receiptId, CancellationToken.None);
        Assert.NotNull(receipt);
        Assert.Equal(project, receipt!.ProjectId);
        Assert.Equal("Confirmed", receipt.Status);
        Assert.Equal("Receipt", receipt.OperationType);
        var statements = factory.Services.GetRequiredService<ConstructionStatements>();
        var statement = await statements.ReadAsync(AtlasTenant, AtlasEntity, project, actor.ActorId, actor.MembershipId,
            new ConstructionStatementPermissions(true, true, true, true, true, InventoryHistory: true,
                Payments: true, InventoryCosts: true, OwnerSourceModules: ["projects", "purchasing", "inventory"], SupplierInvoices: true),
            new(SiteId: site.Id, FromDate: date, ToDate: date, CurrencyCode: "EGP"), true, CancellationToken.None);
        var supplierStatement = Assert.Single(statement!.SupplierInvoiceSources!, source => source.InvoiceId == invoiceId);
        Assert.Contains(supplierStatement.Applications!, application => application.PaymentId == completedPayment.PaymentId
            && application.AppliedAmount == total);
        var inventoryProjectPage = await factory.Services.GetRequiredService<Shared.Contracts.Inventory.IInventoryCapabilities>()
            .ListProjectOperationsAsync(AtlasTenant.Value, AtlasEntity, project, 1, 100, CancellationToken.None);
        Assert.Contains(inventoryProjectPage.Items, operation => operation.OperationId == receiptId);
        Assert.True(statement.InventoryOperations!.Any(operation => operation.OperationId == receiptId
                && operation.OperationType == "Receipt"),
            $"Statement inventory={string.Join(',', statement.InventoryOperations!.Select(operation => operation.OperationId + ":" + operation.OperationType + ":" + operation.OperationalDate))}; issues={string.Join(',', statement.Issues)}");
        var receiptStatement = Assert.Single(statement.InventoryOperations!, operation => operation.OperationId == receiptId);
        Assert.Null(receiptStatement.ValuationAmount);
        Assert.Equal("Partial", Assert.Single(statement.CategoryCoverage!, item => item.Category == "inventory").Status);
        var paymentRestricted = await statements.ReadAsync(AtlasTenant, AtlasEntity, project, actor.ActorId, actor.MembershipId,
            new ConstructionStatementPermissions(true, true, true, true, true, InventoryHistory: true,
                InventoryCosts: true, OwnerSourceModules: ["projects", "purchasing", "inventory"], SupplierInvoices: true),
            new(SiteId: site.Id, FromDate: date, ToDate: date, CurrencyCode: "EGP"), true, CancellationToken.None);
        Assert.All(paymentRestricted!.SupplierInvoiceSources!, source => Assert.Empty(source.Applications!));
        Assert.Equal("Restricted", Assert.Single(paymentRestricted.CategoryCoverage!, item => item.Category == "payments").Status);
        var replay = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, request, key, CancellationToken.None);
        Assert.Equal(first.ReceiptIds, replay.ReceiptIds);
        Assert.Equal(invoiceId, replay.SupplierInvoiceId);
        Assert.Equal(completedPayment.PaymentId, replay.PaymentId);
        Assert.Equal("Paid", replay.State);
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            AtlasTenant.Value, AtlasEntity, receiptId));

        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var purchaseOrderId = await purchasing.CreateAsync(AtlasTenant, actor.ActorId,
            new Modules.Purchasing.DTOs.CreatePurchaseOrderRequest(AtlasEntity, null, supplier, "EGP", date, null, false,
                [new Modules.Purchasing.DTOs.PurchaseOrderLineRequest(productVariantId, productUom, null,
                    "Existing authorized direct receipt", 2m, 125m, "Acceptance fixture for existing receipt reuse")], ProjectId: project),
            canOverridePrice: true, Guid.CreateVersion7(), CancellationToken.None);
        var purchaseOrder = await factory.Services.GetRequiredService<Shared.Contracts.Purchasing.IConstructionPurchaseWorkflowCapability>()
            .GetPurchaseOrderAsync(AtlasTenant, AtlasEntity, purchaseOrderId, CancellationToken.None);
        Assert.NotNull(purchaseOrder);
        if (purchaseOrder!.State is not ("Approved" or "Sent" or "Open" or "PartiallyCompleted"))
        {
            var orderForApproval = await purchasing.GetAsync(AtlasTenant, AtlasEntity, purchaseOrderId, true, CancellationToken.None);
            Assert.NotNull(orderForApproval);
            await purchasing.ApproveAsync(AtlasTenant, actor.ActorId, AtlasEntity, purchaseOrderId,
                new(orderForApproval!.Version, "cash-direct-existing-receipt-approve:" + suffix), Guid.CreateVersion7(), CancellationToken.None);
            purchaseOrder = await factory.Services.GetRequiredService<Shared.Contracts.Purchasing.IConstructionPurchaseWorkflowCapability>()
                .GetPurchaseOrderAsync(AtlasTenant, AtlasEntity, purchaseOrderId, CancellationToken.None);
        }
        Assert.NotNull(purchaseOrder);
        var poLine = Assert.Single(purchaseOrder!.Lines);
        var existingReceipt = await factory.Services.GetRequiredService<Shared.Contracts.Purchasing.IConstructionPurchaseWorkflowCapability>()
            .ReceiveAsync(AtlasTenant, actor.ActorId, AtlasEntity,
                new(AtlasEntity, purchaseOrderId, purchaseOrder.Version, "cash-direct-existing-receipt:" + suffix, date, date,
                    [new(poLine.Id, productVariantId, warehouse.WarehouseId, warehouse.LocationId, productUom, 2m)]),
                Guid.CreateVersion7(), CancellationToken.None);
        var reuseRequest = request with
        {
            IdempotencyKey = "cash-direct-existing-documents-" + suffix,
            ExistingReceiptIds = existingReceipt.ReceiptIds
        };
        var reused = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
            actor.MembershipId, reuseRequest, reuseRequest.IdempotencyKey, CancellationToken.None);
        Assert.Equal("Paid", reused.State);
        Assert.Equal(existingReceipt.ReceiptIds, reused.ReceiptIds);
        Assert.Equal("Reused", reused.ReceiptDisposition);
        Assert.Equal("Reused", reused.InvoiceDisposition);
        Assert.Equal("Reused", reused.PaymentDisposition);
    }

    [Fact(DisplayName = "Shared contract handover excludes unscoped retention when two sites have linked certificates")]
    public async Task SharedContractHandoverDoesNotAttributeUnscopedRetentionAcrossSites()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var sites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var workspace = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var first = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "shared-retention-first-" + suffix, new(project, "SR-A-" + suffix[..8], "Shared retention site A"),
            Guid.CreateVersion7(), CancellationToken.None);
        var second = await sites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "shared-retention-second-" + suffix, new(project, "SR-B-" + suffix[..8], "Shared retention site B"),
            Guid.CreateVersion7(), CancellationToken.None);
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var contract = await workspace.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Shared site retention contract", project, null, null, Json(new { direction="Customer", partyId=party,
                currencyCode="EGP", effectiveOn=date, signedOn=date,
                lines=new[] { new { description="Shared site scope", basis="Fixed", materialResponsibility="Company", fixedAmount=1000m } } })),
            "shared-retention-contract-" + suffix, CancellationToken.None);
        contract = await workspace.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "shared-retention-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var lineId = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        async Task<ConstructionDocumentDto> Certify(Guid? siteId, string key, decimal accepted, decimal? retention)
        {
            var adjustments = retention.HasValue ? new[] { new { kind="Retention", amount=retention.Value } } : Array.Empty<object>();
            var certificate = await workspace.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                new("Shared contract certificate", project, siteId, contract.Id, Json(new { periodStart=date, periodEnd=date,
                    lines=new[] { new { contractLineId=lineId, mode="Current", requestedAmount=accepted, acceptedAmount=accepted } },
                    adjustments })), "shared-retention-certificate-" + suffix + "-" + key, CancellationToken.None);
            return await workspace.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", certificate.Id,
                "certify", new(certificate.Version, null, null), "shared-retention-certify-" + suffix + "-" + key, Guid.CreateVersion7(), CancellationToken.None);
        }
        var retainedCertificate = await Certify(first.Id, "site-a", 100m, 5m);
        await Certify(second.Id, "site-b", 100m, null);
        await Certify(null, "unscoped", 100m, 7m);
        var invoiceCertificate = await Certify(first.Id, "site-a-invoice", 100m, null);
        var ownerInvoiceHandoff = await workspace.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "certificates", invoiceCertificate.Id, "handoff", new(invoiceCertificate.Version, null, Json(new { amount = 100m })),
            "shared-retention-invoice-handoff-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var invoiceId = ownerInvoiceHandoff.Details.GetProperty("ownerInvoiceId").GetGuid();
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var invoiceDraft = await invoicing.GetDetailAsync(AtlasTenant, AtlasEntity, invoiceId, CancellationToken.None);
        await invoicing.FinalizeAsync(AtlasTenant, actor.ActorId, actor.MembershipId, invoiceId, AtlasEntity,
            new(invoiceDraft.Version, "shared-retention-invoice-finalize-" + suffix), Guid.CreateVersion7(), CancellationToken.None);
        var statements = factory.Services.GetRequiredService<ConstructionStatements>();
        var statementPermissions = new ConstructionStatementPermissions(true, true, true, true, true,
            OwnerSourceModules: ["projects"], SupplierInvoices: true);
        var firstStatement = await statements.ReadAsync(AtlasTenant, AtlasEntity, project, actor.ActorId,
            actor.MembershipId, statementPermissions,
            new(SiteId: first.Id, ContractId: contract.Id, PartyId: party), true, CancellationToken.None);
        Assert.Contains(firstStatement!.InvoiceSources!, source => source.InvoiceId == invoiceId
            && source.InvoicedAmount == 100m && source.OpenAmount == 100m);
        var secondStatement = await statements.ReadAsync(AtlasTenant, AtlasEntity, project, actor.ActorId,
            actor.MembershipId, statementPermissions,
            new(SiteId: second.Id, ContractId: contract.Id, PartyId: party), true, CancellationToken.None);
        Assert.DoesNotContain(secondStatement!.InvoiceSources!, source => source.InvoiceId == invoiceId);
        foreach (var site in new[] { first, second })
            await transitions.TransitionAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId, actor.MembershipId, "complete",
                new(site.Version, null, Json(new ConstructionSiteHandoverRequest(date, "Completed physical scope", "Site representative",
                    [], ["Retention remains subject to the contract"], []))), "shared-retention-handover-" + site.Id.ToString("N"), CancellationToken.None);
        var firstDetail = await transitions.GetAsync(AtlasTenant, AtlasEntity, first.Id, actor.ActorId, actor.MembershipId,
            CancellationToken.None, includeCommercialRetention: true, includeReceivables: true);
        var secondDetail = await transitions.GetAsync(AtlasTenant, AtlasEntity, second.Id, actor.ActorId, actor.MembershipId,
            CancellationToken.None, includeCommercialRetention: true);
        Assert.Equal("Completed", firstDetail!.State);
        Assert.Equal("Completed", secondDetail!.State);
        Assert.Equal(["Retention remains subject to the contract"], firstDetail.Handover!.OutstandingContractualObligations);
        Assert.Equal(["Retention remains subject to the contract"], secondDetail.Handover!.OutstandingContractualObligations);
        Assert.Collection(firstDetail.Handover.CommercialRetentionSources!, source =>
        {
            Assert.Equal(contract.Id, source.ContractId);
            Assert.Equal(5m, source.WithheldAmount);
            Assert.Equal(5m, source.OutstandingAmount);
        });
        Assert.Equal("Complete", firstDetail.Handover.FinancialObligationCoverage);
        Assert.Collection(firstDetail.Handover.FinancialObligations!, obligation =>
        {
            Assert.Equal(invoiceId, obligation.InvoiceId);
            Assert.Equal(100m, obligation.OpenAmount);
            Assert.Equal(0m, obligation.SettledAmount);
        });
        Assert.Empty(secondDetail.Handover.CommercialRetentionSources!);
    }

    [Fact(DisplayName = "Construction site advance application leaves the exact U01 balance")]
    public async Task ConstructionSiteAdvanceApplicationLeaves8500From10000()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for advance acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for advance acceptance.");
        var actor = await FindAdminActorMembershipAsync(adminConnectionString, AtlasTenant);
        var claimant = await FindPermissionActorMembershipAsync(adminConnectionString, AtlasTenant, actor.ActorId, "expenses.submit");
        var approver = await FindApprovalActorMembershipAsync(adminConnectionString, AtlasTenant, claimant.ActorId);
        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync();
        await SetTenantAsync(admin, AtlasTenant);
        var employeeId = (Guid)(await ScalarAsync(admin,
            "select e.id from business_hr.employee e join business_hr.employment em on em.tenant_id=e.tenant_id and em.employee_id=e.id where e.tenant_id=$1 and em.legal_entity_id=$2 and e.membership_id=$3 and e.status='Active' and em.status in ('Active','Suspended','NoticePeriod') order by e.id limit 1",
            AtlasTenant.Value, AtlasEntity, claimant.MembershipId))!;
        var paymentAccountId = (Guid)(await ScalarAsync(admin,
            "select id from finance_payments.payment_account where tenant_id=$1 and legal_entity_id=$2 and code='BANK-EGP-MAIN' and status='Active' limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var categoryVersionId = (Guid)(await ScalarAsync(admin,
            "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var projectId = (Guid)(await ScalarAsync(admin,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var siteId = (Guid)(await ScalarAsync(admin,
            "select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and state in ('Draft','Active') order by id limit 1",
            AtlasTenant.Value, AtlasEntity, projectId))!;
        using var factory = CreateFactory(runtimeConnectionString);
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var siteTransitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var tenant = AtlasTenant;
        var advance = await expenses.CreateAdvanceAsync(tenant, new(AtlasEntity, employeeId, "Construction site field work", 10000m, "EGP"), CancellationToken.None);
        var link = await siteTransitions.LinkAdvanceAsync(tenant, AtlasEntity, siteId, advance.Id, actor.ActorId,
            actor.MembershipId, "construction-u01-site-link-" + advance.Id.ToString("N"), true, CancellationToken.None);
        advance = await expenses.TransitionAdvanceAsync(tenant, AtlasEntity, advance.Id, advance.Version, "approve", CancellationToken.None);
        var date = new DateOnly(2026, 11, 10);
        advance = await expenses.IssueAdvanceAsync(tenant, AtlasEntity, advance.Id, actor.ActorId, actor.MembershipId,
            new(paymentAccountId, "BankTransfer", 10000m, date, date, advance.Version,
                "construction-u01-issue-" + advance.Id.ToString("N")), CancellationToken.None);
        Assert.Equal(10000m, advance.IssuedAmount);
        Assert.NotNull(advance.IssuancePaymentId);

        var personalExpense = await expenses.CreateAsync(tenant,
            new(AtlasEntity, employeeId, "Personal out-of-pocket site supplies", date, 250m, "EGP", "EmployeePaid", categoryVersionId, "Personal funds", ProjectId: projectId),
            CancellationToken.None);
        var personalApplication = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => expenses.ApplyAdvanceAsync(
            tenant, AtlasEntity, advance.Id, new(personalExpense.Id, 250m), CancellationToken.None));
        Assert.Equal("expenses.advance_expense_invalid", personalApplication.Code);
        await expenses.DeclareMissingReceiptAsync(tenant, actor.ActorId, AtlasEntity, personalExpense.Id,
            new("Original receipt is unavailable for this personal purchase"), CancellationToken.None);
        await PublishApprovalRequiredPolicyAsync(expenses, tenant, AtlasEntity, personalExpense.ExpenseDate, personalExpense.MerchantName);
        var personalSubmitted = await expenses.TransitionAsync(tenant, AtlasEntity, personalExpense.Id,
            new(personalExpense.Version), "submit", CancellationToken.None);
        await expenses.EvaluatePolicyAsync(tenant, AtlasEntity, personalExpense.Id, CancellationToken.None);
        var personalApproval = await expenses.RequestApprovalAsync(tenant, claimant.ActorId, claimant.MembershipId, AtlasEntity,
            personalExpense.Id, "Construction U02 personal expense approval", CancellationToken.None);
        var personalApproved = await expenses.DecideApprovalAsync(tenant, approver.ActorId, approver.MembershipId, AtlasEntity,
            personalExpense.Id, new(personalApproval.RequestId, "Approved", "Approved under the configured expense policy"), CancellationToken.None);
        await expenses.TransitionAsync(tenant, AtlasEntity, personalExpense.Id,
            new(personalApproved.ResourceVersion + 1), "finalize", CancellationToken.None);
        var personalLink = await siteTransitions.LinkExpenseAsync(tenant, AtlasEntity, siteId, personalExpense.Id,
            actor.ActorId, actor.MembershipId, "construction-u02-site-link-" + personalExpense.Id.ToString("N"), true, CancellationToken.None);
        Assert.NotEqual(Guid.Empty, personalLink.Id);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from business_expenses.expense_reimbursement_obligation where tenant_id=$1 and legal_entity_id=$2 and expense_id=$3 and status='Pending' and amount=250",
            tenant.Value, AtlasEntity, personalExpense.Id))!);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_reference=$3::text and fact_type='ExpenseRecognized' and status='Posted'",
            tenant.Value, AtlasEntity, personalExpense.Id))!);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from finance_ledger.journal_entry e join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.legal_entity_id=e.legal_entity_id and l.journal_entry_id=e.id join finance_ledger.account_mapping_version mv on mv.tenant_id=l.tenant_id and mv.legal_entity_id=l.legal_entity_id and mv.target_account_id=l.account_id join finance_ledger.account_mapping m on m.tenant_id=mv.tenant_id and m.legal_entity_id=mv.legal_entity_id and m.id=mv.mapping_id join finance_ledger.account_role r on r.tenant_id=m.tenant_id and r.legal_entity_id=m.legal_entity_id and r.id=m.role_id where e.tenant_id=$1 and e.legal_entity_id=$2 and e.source_module='expenses' and e.source_reference=$3::text and e.status='Posted' and r.code='EmployeeReimbursementPayable' and l.credit=250",
            tenant.Value, AtlasEntity, personalExpense.Id))!);

        var expense = await expenses.CreateAsync(tenant,
            new(AtlasEntity, employeeId, "Construction site materials", date, 1500m, "EGP", "Advance", categoryVersionId, "Site materials"),
            CancellationToken.None);
        await expenses.DeclareMissingReceiptAsync(tenant, actor.ActorId, AtlasEntity, expense.Id,
            new("Original receipt is unavailable for this field purchase"), CancellationToken.None);
        await PublishApprovalRequiredPolicyAsync(expenses, tenant, AtlasEntity, expense.ExpenseDate, expense.MerchantName);
        var submitted = await expenses.TransitionAsync(tenant, AtlasEntity, expense.Id, new(expense.Version), "submit", CancellationToken.None);
        await expenses.EvaluatePolicyAsync(tenant, AtlasEntity, expense.Id, CancellationToken.None);
        var approval = await expenses.RequestApprovalAsync(tenant, claimant.ActorId, claimant.MembershipId, AtlasEntity,
            expense.Id, "Construction U01 expense approval", CancellationToken.None);
        var approved = await expenses.DecideApprovalAsync(tenant, approver.ActorId, approver.MembershipId, AtlasEntity,
            expense.Id, new(approval.RequestId, "Approved", "Approved under the configured expense policy"), CancellationToken.None);
        await expenses.TransitionAsync(tenant, AtlasEntity, expense.Id, new(approved.ResourceVersion + 1), "finalize", CancellationToken.None);
        advance = await expenses.ApplyAdvanceAsync(tenant, AtlasEntity, advance.Id, new(expense.Id, 1500m), CancellationToken.None);
        Assert.Equal(1500m, advance.AppliedAmount);
        Assert.Equal(8500m, advance.IssuedAmount - advance.AppliedAmount - advance.ReturnedAmount - advance.WrittenOffAmount);
        Assert.Equal(0L, (long)(await ScalarAsync(admin,
            "select count(*) from business_expenses.expense_reimbursement_obligation where tenant_id=$1 and legal_entity_id=$2 and expense_id=$3",
            tenant.Value, AtlasEntity, expense.Id))!);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from finance_ledger.journal_entry e join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.legal_entity_id=e.legal_entity_id and l.journal_entry_id=e.id join finance_ledger.account_mapping_version mv on mv.tenant_id=l.tenant_id and mv.legal_entity_id=l.legal_entity_id and mv.target_account_id=l.account_id join finance_ledger.account_mapping m on m.tenant_id=mv.tenant_id and m.legal_entity_id=mv.legal_entity_id and m.id=mv.mapping_id join finance_ledger.account_role r on r.tenant_id=m.tenant_id and r.legal_entity_id=m.legal_entity_id and r.id=m.role_id where e.tenant_id=$1 and e.legal_entity_id=$2 and e.source_module='expenses' and e.source_reference=$3::text and e.status='Posted' and r.code='EmployeeReceivable' and l.credit=1500",
            tenant.Value, AtlasEntity, expense.Id))!);
        var siteAdvance = Assert.Single(await siteTransitions.ListAdvanceLinksAsync(tenant, AtlasEntity, siteId, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None), item => item.Id == link.Id);
        Assert.Equal(1500m, siteAdvance.AppliedAmount);
        Assert.Equal(advance.IssuancePaymentId, siteAdvance.IssuancePaymentId);
    }

    [Fact(DisplayName = "Construction late site expense keeps its date when a closed period blocks posting")]
    public async Task ConstructionLateSiteExpensePreservesDateWhenPeriodIsClosed()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for closed-period acceptance.");
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for closed-period acceptance.");
        var actor = await FindAdminActorMembershipAsync(adminConnection, AtlasTenant);
        using var factory = CreateFactory(runtimeConnection);
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var links = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var ledger = factory.Services.GetRequiredService<LedgerRepository>();
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        await SetTenantAsync(admin, AtlasTenant);
        var project = (Guid)(await ScalarAsync(admin,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = (Guid)(await ScalarAsync(admin,
            "select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and state in ('Draft','Active') order by id limit 1",
            AtlasTenant.Value, AtlasEntity, project))!;
        var category = (Guid)(await ScalarAsync(admin,
            "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var period = (Guid)(await ScalarAsync(admin,
            "select id from finance_ledger.accounting_period where tenant_id=$1 and legal_entity_id=$2 and start_date='2026-11-01'",
            AtlasTenant.Value, AtlasEntity))!;
        var expenseDate = new DateOnly(2026, 11, 10);
        var suffix = Guid.CreateVersion7().ToString("N");
        var expense = await expenses.CreateAsync(AtlasTenant,
            new(AtlasEntity, null, "Late site expense", expenseDate, 137m, "EGP", "CompanyPaid", category,
                "Late receipt captured at its actual expense date", ProjectId: project), CancellationToken.None);
        var link = await links.LinkExpenseAsync(AtlasTenant, AtlasEntity, site, expense.Id, actor.ActorId,
            actor.MembershipId, "closed-period-site-expense-" + suffix, true, CancellationToken.None);
        Assert.Equal(site, link.SiteId);
        await expenses.DeclareMissingReceiptAsync(AtlasTenant, actor.ActorId, AtlasEntity, expense.Id,
            new("Supplier receipt is still being requested"), CancellationToken.None);
        var submitted = await expenses.TransitionAsync(AtlasTenant, AtlasEntity, expense.Id,
            new(expense.Version), "submit", CancellationToken.None);
        await expenses.EvaluatePolicyAsync(AtlasTenant, AtlasEntity, expense.Id, CancellationToken.None);
        submitted = await expenses.GetAsync(AtlasTenant, AtlasEntity, expense.Id, CancellationToken.None)
            ?? throw new InvalidOperationException("Submitted site expense could not be reread.");
        Assert.Equal("NotRequired", submitted.ApprovalState);

        await ledger.SetPeriodStatusAsync(AtlasTenant, new(AtlasEntity), period, PeriodStatus.Closed, actor.ActorId,
            Guid.CreateVersion7(), CancellationToken.None);
        try
        {
            var blocked = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => expenses.TransitionAsync(AtlasTenant, AtlasEntity,
                expense.Id, new(submitted.Version), "finalize", CancellationToken.None));
            Assert.StartsWith("ledger.", blocked.Code, StringComparison.Ordinal);
            var preserved = await expenses.GetAsync(AtlasTenant, AtlasEntity, expense.Id, CancellationToken.None);
            Assert.NotNull(preserved);
            Assert.Equal(expenseDate, preserved.ExpenseDate);
            Assert.Equal("Submitted", preserved.ExpenseState);
            Assert.NotEqual("Posted", preserved.AccountingState);
            Assert.Equal(0L, (long)(await ScalarAsync(admin,
                "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_reference=$3::text and status='Posted'",
                AtlasTenant.Value, AtlasEntity, expense.Id))!);
        }
        finally
        {
            await ledger.SetPeriodStatusAsync(AtlasTenant, new(AtlasEntity), period, PeriodStatus.Open, actor.ActorId,
                Guid.CreateVersion7(), CancellationToken.None);
        }
    }

    [Fact(DisplayName = "Construction site expense reassignment remains visible and correctable")]
    public async Task ConstructionSiteExpenseProjectReassignmentCanBeCorrectedWithHistory()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for site association acceptance.");
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for site association acceptance.");
        var actor = await FindAdminActorMembershipAsync(adminConnectionString, AtlasTenant);
        using var factory = CreateFactory(runtimeConnection);
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var sites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var tenant = AtlasTenant;
        var suffix = Guid.CreateVersion7().ToString("N");
        var projectA = await projects.CreateAsync(tenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, $"R3A-MOVE-A-{suffix}", "InternalProject", null, null, DateOnly.FromDateTime(DateTime.UtcNow.Date), null),
            Guid.CreateVersion7(), CancellationToken.None);
        var projectB = await projects.CreateAsync(tenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, $"R3A-MOVE-B-{suffix}", "InternalProject", null, null, DateOnly.FromDateTime(DateTime.UtcNow.Date), null),
            Guid.CreateVersion7(), CancellationToken.None);
        var siteA = await sites.CreateAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId, $"r3a-site-a-{suffix}",
            new(projectA.Id, $"A-{suffix[..8]}", "Original construction site"), Guid.CreateVersion7(), CancellationToken.None);
        var siteB = await sites.CreateAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId, $"r3a-site-b-{suffix}",
            new(projectB.Id, $"B-{suffix[..8]}", "Corrected construction site"), Guid.CreateVersion7(), CancellationToken.None);
        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync();
        await SetTenantAsync(admin, tenant);
        var categoryVersionId = (Guid)(await ScalarAsync(admin,
            "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1",
            tenant.Value, AtlasEntity))!;
        var expense = await expenses.CreateAsync(tenant,
            new(AtlasEntity, null, "Correctable site expense", new DateOnly(2026, 11, 12), 425m, "EGP", "CompanyPaid", categoryVersionId,
                "Expense before project reassignment", ProjectId: projectA.Id), CancellationToken.None);
        var initialLink = await transitions.LinkExpenseAsync(tenant, AtlasEntity, siteA.Id, expense.Id, actor.ActorId,
            actor.MembershipId, $"r3a-expense-link-{suffix}", true, CancellationToken.None);
        expense = await expenses.UpdateAsync(tenant, AtlasEntity, expense.Id,
            new("Correctable site expense", expense.ExpenseDate, expense.Amount, expense.CurrencyCode, expense.CategoryVersionId,
                "Expense after project reassignment", expense.Description, expense.Version, ProjectId: projectB.Id), CancellationToken.None);
        var stale = Assert.Single(await transitions.ListExpenseLinksAsync(tenant, AtlasEntity, siteA.Id, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None));
        Assert.Equal("ProjectChanged", stale.AssociationState);
        Assert.Equal(projectB.Id, stale.CurrentProjectId);

        var correctionKey = $"r3a-expense-correction-{suffix}";
        var corrected = await transitions.CorrectExpenseLinkAsync(tenant, AtlasEntity, siteA.Id, siteB.Id, expense.Id,
            actor.ActorId, actor.MembershipId, correctionKey, "Expense now belongs to the corrected project", true, CancellationToken.None);
        var replay = await transitions.CorrectExpenseLinkAsync(tenant, AtlasEntity, siteA.Id, siteB.Id, expense.Id,
            actor.ActorId, actor.MembershipId, correctionKey, "Expense now belongs to the corrected project", true, CancellationToken.None);
        Assert.Equal(initialLink.Id, corrected.Id);
        Assert.Equal(corrected.Id, replay.Id);
        Assert.Empty(await transitions.ListExpenseLinksAsync(tenant, AtlasEntity, siteA.Id, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None));
        var current = Assert.Single(await transitions.ListExpenseLinksAsync(tenant, AtlasEntity, siteB.Id, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None));
        Assert.Equal(expense.Id, current.ExpenseId);
        Assert.Equal("Current", current.AssociationState);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and source_module='expenses' and source_type='expense' and source_id=$3 and site_id=$4",
            tenant.Value, AtlasEntity, expense.Id, siteB.Id))!);
        var conflict = await Assert.ThrowsAsync<ConstructionException>(() => transitions.CorrectExpenseLinkAsync(tenant, AtlasEntity,
            siteA.Id, siteB.Id, expense.Id, actor.ActorId, actor.MembershipId, correctionKey,
            "Different correction intent", true, CancellationToken.None));
        Assert.Equal("construction.idempotency_conflict", conflict.Code);
    }

    [Fact(DisplayName = "Construction funding allocates an owner receipt without hiding the unallocated balance")]
    public async Task ConstructionFundingUsesCompletedReceiptAndPreservesTheUnallocatedBalance()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for construction funding acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for construction funding acceptance.");
        var actor = await FindAdminActorMembershipAsync(adminConnectionString, AtlasTenant);
        var party = await FindPartyAsync(adminConnectionString, AtlasTenant);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString);
            builder.UseSetting("TODIR_RABBITMQ_HOST", string.Empty);
        });
        var payments = factory.Services.GetRequiredService<PaymentsService>();
        var workspace = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var tenant = AtlasTenant;
        var date = new DateOnly(2026, 11, 10);
        var paymentKey = "construction-fin01-payment-" + Guid.CreateVersion7().ToString("N");
        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync();
        await SetTenantAsync(admin, AtlasTenant);
        var projectA = (Guid)(await ScalarAsync(admin,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            tenant.Value, AtlasEntity))!;
        var projectB = (Guid)(await ScalarAsync(admin,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and id<>$3 order by project_number limit 1",
            tenant.Value, AtlasEntity, projectA))!;
        var site = (Guid)(await ScalarAsync(admin,
            "select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and state in ('Draft','Active') order by id limit 1",
            tenant.Value, AtlasEntity, projectA))!;
        var account = (Guid)(await ScalarAsync(admin,
            "select id from finance_payments.payment_account where tenant_id=$1 and legal_entity_id=$2 and code='BANK-EGP-MAIN' and status='Active' limit 1",
            tenant.Value, AtlasEntity))!;
        var payment = await payments.CreateDraftAsync(tenant, actor.ActorId, actor.MembershipId, Guid.CreateVersion7(),
            new(AtlasEntity, null, PaymentType.CustomerReceipt, party, "250000.00", "EGP",
                PaymentMethod.BankTransfer, account, date, date, null, "CONSTRUCTION-FIN01", null,
                null, "ConstructionSite", site.ToString("D")), paymentKey, CancellationToken.None);
        payment = await payments.CompleteManualAsync(tenant, actor.ActorId, actor.MembershipId, AtlasEntity,
            payment.Id, paymentKey + "-complete", Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(PaymentBusinessState.Completed, payment.State);
        Assert.Equal("ConstructionSite", payment.SourceType);
        Assert.Equal(site.ToString("D"), payment.SourceReference);
        var supplier = await FindPartyAsync(adminConnectionString, tenant, "Supplier");
        var outgoingKey = "construction-site-outgoing-" + Guid.CreateVersion7().ToString("N");
        var outgoing = await payments.CreateDraftAsync(tenant, actor.ActorId, actor.MembershipId, Guid.CreateVersion7(),
            new(AtlasEntity, null, PaymentType.SupplierPayment, supplier, "650.00", "EGP",
                PaymentMethod.BankTransfer, account, date, date, null, "CONSTRUCTION-OUTGOING", null,
                null, "ConstructionSite", site.ToString("D")), outgoingKey, CancellationToken.None);
        outgoing = await payments.CompleteManualAsync(tenant, actor.ActorId, actor.MembershipId, AtlasEntity,
            outgoing.Id, outgoingKey + "-complete", Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(PaymentBusinessState.Completed, outgoing.State);
        Assert.Equal("ConstructionSite", outgoing.SourceType);
        Assert.Equal(site.ToString("D"), outgoing.SourceReference);
        Assert.Equal(0L, (long)(await ScalarAsync(admin,
            "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and source_module='payments' and source_reference=$3::text and fact_type='ExpenseRecognized'",
            tenant.Value, AtlasEntity, outgoing.Id))!);
        var details = JsonSerializer.SerializeToElement(new FundingDetails("Receipt", 250000m, "EGP", date,
            payment.Id, "CONSTRUCTION-FIN01", "Site collection", []));
        var funding = await workspace.CreateAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "funding", new("FIN01 site collection", projectA, site, null, details), paymentKey + "-funding", CancellationToken.None);
        var allocated = await workspace.ActAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "funding", funding.Id, "allocate", new(funding.Version, "FIN01 project allocation",
                JsonSerializer.SerializeToElement(new FundingAllocationRequest([new(projectA, 50000m), new(projectB, 180000m)]))),
            paymentKey + "-allocation", Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(20000m, allocated.Details.GetProperty("unallocatedAmount").GetDecimal());
        Assert.Equal(2, allocated.Details.GetProperty("allocations").GetArrayLength());
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(admin,
            "select count(distinct document_id) from business_construction.funding where tenant_id=$1 and legal_entity_id=$2 and payment_id=$3",
            tenant.Value, AtlasEntity, payment.Id), CultureInfo.InvariantCulture));
        var statement = await factory.Services.GetRequiredService<ConstructionStatements>().ReadAsync(tenant, AtlasEntity,
            projectA, actor.ActorId, actor.MembershipId,
            new(true, true, true, true, true, false, false, true), true, CancellationToken.None);
        Assert.NotNull(statement);
        var paymentSource = Assert.Single(statement.FundingPayments!, item => item.PaymentId == payment.Id);
        Assert.Equal(250000m, paymentSource.Amount);
        Assert.Equal(50000m, paymentSource.ProjectAllocatedAmount);
        Assert.Equal("Incoming", paymentSource.Direction);
    }

    [Fact(DisplayName = "Construction site advance association is owner-backed and idempotent")]
    public async Task ConstructionSiteAdvanceAssociationIsOwnerBackedAndIdempotent()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var constructionSites = factory.Services.GetRequiredService<ConstructionSiteService>();
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new Npgsql.NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var project = (Guid)(await ScalarAsync(db,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = (Guid)(await ScalarAsync(db,
            "select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and state in ('Draft','Active') order by id limit 1",
            AtlasTenant.Value, AtlasEntity, project))!;
        var employee = (Guid)(await ScalarAsync(db,
            "select e.id from business_hr.employee e join business_hr.employment em on em.tenant_id=e.tenant_id and em.employee_id=e.id where e.tenant_id=$1 and em.legal_entity_id=$2 and e.status='Active' and em.status in ('Active','Suspended','NoticePeriod') order by e.id limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var advance = await expenses.CreateAdvanceAsync(AtlasTenant,
            new(AtlasEntity, employee, "Site field operations", 10000m, "EGP"), CancellationToken.None);
        var key = "construction-site-advance-" + Guid.CreateVersion7().ToString("N");
        var linked = await transitions.LinkAdvanceAsync(AtlasTenant, AtlasEntity, site, advance.Id, actor.ActorId,
            actor.MembershipId, key, true, CancellationToken.None);
        var replay = await transitions.LinkAdvanceAsync(AtlasTenant, AtlasEntity, site, advance.Id, actor.ActorId,
            actor.MembershipId, key, true, CancellationToken.None);
        Assert.Equal(linked.Id, replay.Id);
        Assert.Equal(site, replay.SiteId);
        Assert.Equal(project, replay.ProjectId);
        Assert.Equal(advance.Id, replay.AdvanceId);
        Assert.Equal(10000m, replay.Amount);
        var unauthorized = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkAdvanceAsync(AtlasTenant,
            AtlasEntity, site, advance.Id, actor.ActorId, Guid.CreateVersion7(), "construction-site-advance-unauthorized-" + Guid.CreateVersion7().ToString("N"), false, CancellationToken.None));
        Assert.Equal("construction.site_not_found", unauthorized.Code);
        var listed = await transitions.ListAdvanceLinksAsync(AtlasTenant, AtlasEntity, site, actor.ActorId,
            actor.MembershipId, true, CancellationToken.None);
        Assert.Contains(listed, item => item.Id == linked.Id && item.AdvanceId == advance.Id);
        var suffix = Guid.CreateVersion7().ToString("N");
        var otherSite = await constructionSites.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "construction-second-site-" + suffix, new(project, "R3-" + suffix[..8], "R3 second site"), Guid.CreateVersion7(), CancellationToken.None);
        var conflict = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkAdvanceAsync(AtlasTenant,
            AtlasEntity, otherSite.Id, advance.Id, actor.ActorId, actor.MembershipId, "construction-site-advance-other-" + Guid.CreateVersion7().ToString("N"), true, CancellationToken.None));
        Assert.Equal("construction.advance_already_linked", conflict.Code);
        var crossEntity = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkAdvanceAsync(AtlasTenant,
            Guid.CreateVersion7(), site, advance.Id, actor.ActorId, actor.MembershipId,
            "construction-site-advance-cross-entity-" + Guid.CreateVersion7().ToString("N"), true, CancellationToken.None));
        Assert.Equal("construction.site_not_found", crossEntity.Code);
    }

    [Fact(DisplayName = "Construction subcontract assignments retain the selected source line and cap scope")]
    public async Task ConstructionSubcontractAssignmentsRespectLineScope()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new Npgsql.NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        async Task<Guid> Id(string sql, params object[] args) => (Guid)(await ScalarAsync(db, sql, args))!;
        var project = await Id("select id from business_projects.project where tenant_id=$1 and project_number='PRJ-C01'", AtlasTenant.Value);
        var site = await Id("select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3", AtlasTenant.Value, AtlasEntity, project);
        var unit = await Id("select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1", AtlasTenant.Value, AtlasEntity);
        var customerParty = await FindPartyAsync(connection, AtlasTenant);
        var supplierParty = await FindPartyAsync(connection, AtlasTenant, "Supplier");
        var key = Guid.CreateVersion7().ToString("N");
        var contractSequence = 0;
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        async Task<ConstructionDocumentDto> Contract(string direction, Guid party, decimal quantity)
        {
            var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                new("Assignment " + direction, project, null, null, Json(new { direction, partyId = party, currencyCode = "EGP",
                    effectiveOn = new DateOnly(2026, 9, 1), signedOn = new DateOnly(2026, 9, 1), lines = new[] { new { description = "Excavation", basis = "UnitRate",
                        materialResponsibility = "Company", unitId = unit, quantity, rate = 130m } } })),
                "assignment-contract-" + direction + (++contractSequence).ToString(System.Globalization.CultureInfo.InvariantCulture) + key, CancellationToken.None);
            return await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                contract.Id, "agree", new(contract.Version, null, null), "assignment-agree-" + direction + contractSequence.ToString(System.Globalization.CultureInfo.InvariantCulture) + key,
                Guid.CreateVersion7(), CancellationToken.None);
        }
        var customerContract = await Contract("Customer", customerParty, 1000m);
        var supplierContractA = await Contract("Subcontract", supplierParty, 350m);
        var supplierContractB = await Contract("Subcontract", supplierParty, 250m);
        var customer = customerContract.Id;
        var customerLine = customerContract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var subcontractLineA = supplierContractA.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var subcontractLineB = supplierContractB.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        ConstructionDocumentRequest Request(ConstructionDocumentDto subcontractContract, Guid subcontractLine, decimal quantity) => new("Assigned scope", project, site, customer,
            JsonSerializer.SerializeToElement(new { contractLineId = customerLine, assignment = "Subcontract",
                subcontractId = subcontractContract.Id, subcontractLineId = subcontractLine, quantity }));
        var saved = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "work-packages",
            Request(supplierContractA, subcontractLineA, 350m), "assignment-a-" + key, CancellationToken.None);
        Assert.Equal(subcontractLineA, saved.Details.GetProperty("subcontractLineId").GetGuid());
        var savedB = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "work-packages",
            Request(supplierContractB, subcontractLineB, 250m), "assignment-b-" + key, CancellationToken.None);
        Assert.Equal(subcontractLineB, savedB.Details.GetProperty("subcontractLineId").GetGuid());
        var error = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "work-packages", Request(supplierContractB, subcontractLineB, 1m), "assignment-excess-" + key, CancellationToken.None));
        Assert.Equal("construction.scope_overallocated", error.Code);
        var assignedA = (decimal)(await ScalarAsync(db,
            "select coalesce(sum(quantity),0)::numeric from business_construction.work_package where tenant_id=$1 and legal_entity_id=$2 and contract_line_id=$3 and subcontract_id=$4",
            AtlasTenant.Value, AtlasEntity, customerLine, supplierContractA.Id))!;
        var assignedB = (decimal)(await ScalarAsync(db,
            "select coalesce(sum(quantity),0)::numeric from business_construction.work_package where tenant_id=$1 and legal_entity_id=$2 and contract_line_id=$3 and subcontract_id=$4",
            AtlasTenant.Value, AtlasEntity, customerLine, supplierContractB.Id))!;
        Assert.Equal(350m, assignedA);
        Assert.Equal(250m, assignedB);
        Assert.Equal(400m, 1000m - assignedA - assignedB);
    }

    [Fact(DisplayName = "Construction retention releases cannot exceed the certified holdback")]
    public async Task ConstructionRetentionReleasesRespectHeldBalance()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var key = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 9, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Retention acceptance", project, null, null, Json(new { direction = "Customer", partyId = party,
                currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Fixed scope", basis = "Fixed", materialResponsibility = "Company", fixedAmount = 100m } } })),
            "retention-contract-" + key, CancellationToken.None);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "retention-agree-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var work = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Work", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = new[] { new { contractLineId = line, mode = "Current", requestedAmount = 100m, acceptedAmount = 100m } },
                adjustments = new[] { new { kind = "Retention", amount = 15m } } })), "retention-work-" + key, CancellationToken.None);
        await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", work.Id,
            "certify", new(work.Version, null, null), "retention-certify-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var release = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Release", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = Array.Empty<object>(), adjustments = new[] { new { kind = "RetentionRelease", amount = 10m } } })),
            "retention-release-" + key, CancellationToken.None);
        await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", release.Id,
            "certify", new(release.Version, null, null), "retention-release-certify-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var error = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "certificates",
            new("Excess release", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = Array.Empty<object>(), adjustments = new[] { new { kind = "RetentionRelease", amount = 6m } } })),
            "retention-excess-" + key, CancellationToken.None));
        Assert.Equal("construction.retention_release_exceeds_held", error.Code);
        var terminated = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            contract.Id, "terminate", new(contract.Version, "Scope terminated by agreement", null),
            "retention-terminate-" + key, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Terminated", terminated.State);
        var pending = await Assert.ThrowsAsync<ConstructionException>(() => service.ActAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "contracts", contract.Id, "close", new(terminated.Version, null, null),
            "retention-close-" + key, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("construction.unresolved_certificates_conflict", pending.Code);
    }

    [Fact(DisplayName = "Construction site links approved purchasing and actual Inventory movements without duplicating owner facts")]
    public async Task ConstructionSiteOwnerSourceLinksValidateProjectAndPreserveOwnerIdentity()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Construction owner-source acceptance.");
        var runtimeConnection = RequireConnection();
        var actor = await FindAdminActorMembershipAsync(adminConnection, AtlasTenant);
        using var factory = CreateFactory(runtimeConnection);
        var tenant = AtlasTenant;
        var projectService = factory.Services.GetRequiredService<ProjectService>();
        var siteService = factory.Services.GetRequiredService<ConstructionSiteService>();
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var project = await projectService.CreateAsync(tenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, $"R3B-SOURCE-{Guid.CreateVersion7():N}"[..20], "InternalProject", null, null,
                DateOnly.FromDateTime(DateTime.UtcNow.Date), null), Guid.CreateVersion7(), CancellationToken.None);
        var otherProject = await projectService.CreateAsync(tenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, $"R3B-OTHER-{Guid.CreateVersion7():N}"[..20], "InternalProject", null, null,
                DateOnly.FromDateTime(DateTime.UtcNow.Date), null), Guid.CreateVersion7(), CancellationToken.None);
        var suffix = Guid.CreateVersion7().ToString("N");
        var site = await siteService.CreateAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            $"r3b-source-{suffix}", new(project.Id, $"S-{suffix[..8]}", "Construction source acceptance site"), Guid.CreateVersion7(), CancellationToken.None);
        var otherSite = await siteService.CreateAsync(tenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            $"r3b-other-{suffix}", new(otherProject.Id, $"O-{suffix[..8]}", "Other project acceptance site"), Guid.CreateVersion7(), CancellationToken.None);

        var supplier = await FindPartyAsync(adminConnection, tenant, "Supplier");
        var purchasing = factory.Services.GetRequiredService<Modules.Purchasing.Services.PurchasingService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var orderId = await purchasing.CreateAsync(tenant, actor.ActorId,
            new Modules.Purchasing.DTOs.CreatePurchaseOrderRequest(AtlasEntity, null, supplier, "EGP", today, null, true,
                [new Modules.Purchasing.DTOs.PurchaseOrderLineRequest(null, null, "EA", "Construction site service", 1m, 125m, "Acceptance fixture agreed price")],
                ProjectId: project.Id), true, Guid.CreateVersion7(), CancellationToken.None);
        var pendingOrder = await purchasing.GetAsync(tenant, AtlasEntity, orderId, true, CancellationToken.None);
        Assert.NotNull(pendingOrder);
        await purchasing.ApproveAsync(tenant, actor.ActorId, AtlasEntity, orderId,
            new Modules.Purchasing.DTOs.PurchaseOrderCommandRequest(pendingOrder.Version, $"r3b-approve-po-{suffix}"),
            Guid.CreateVersion7(), CancellationToken.None);
        var purchaseLink = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "purchasing", "purchase-order",
            orderId, actor.ActorId, actor.MembershipId, $"r3b-site-po-{suffix}", CancellationToken.None);
        var purchaseReplay = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "purchasing", "purchase-order",
            orderId, actor.ActorId, actor.MembershipId, $"r3b-site-po-{suffix}", CancellationToken.None);
        Assert.Equal(purchaseLink.Id, purchaseReplay.Id);
        var invoiceOrder = await purchasing.GetAsync(tenant, AtlasEntity, orderId, true, CancellationToken.None);
        Assert.NotNull(invoiceOrder);
        var invoiceId = await purchasing.CreateSupplierInvoiceAsync(tenant, actor.ActorId, actor.MembershipId, AtlasEntity,
            orderId, new Modules.Purchasing.DTOs.CreateSupplierInvoiceRequest(invoiceOrder.Version, $"r3b-invoice-{suffix}",
                today, today, today, $"R3B-{suffix[..8]}"), Guid.CreateVersion7(), CancellationToken.None);
        var invoiceReferences = await purchasing.ListLinkedProjectInvoicesAsync(tenant, AtlasEntity, project.Id, CancellationToken.None);
        Assert.Contains(invoiceReferences, item => item.InvoiceId == invoiceId && item.SupplierPartyId == supplier);
        var invoiceLink = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "purchasing", "supplier-invoice",
            invoiceId, actor.ActorId, actor.MembershipId, $"r3b-site-invoice-{suffix}", CancellationToken.None);
        var invoiceReplay = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "purchasing", "supplier-invoice",
            invoiceId, actor.ActorId, actor.MembershipId, $"r3b-site-invoice-{suffix}", CancellationToken.None);
        Assert.Equal(invoiceLink.Id, invoiceReplay.Id);
        var wrongProjectInvoice = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkOwnerSourceAsync(tenant,
            AtlasEntity, otherSite.Id, "purchasing", "supplier-invoice", invoiceId, actor.ActorId, actor.MembershipId,
            $"r3b-wrong-site-invoice-{suffix}", CancellationToken.None));
        Assert.Equal("construction.supplier_invoice_scope_invalid", wrongProjectInvoice.Code);
        Assert.Equal("Draft", (string)(await ScalarAsync(adminConnection,
            "select lifecycle_state from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            tenant.Value, AtlasEntity, invoiceId))!);
        var journalEntryId = await ScalarAsync(adminConnection,
            "select journal_entry_id from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            tenant.Value, AtlasEntity, invoiceId);
        Assert.True(journalEntryId is null or DBNull);
        var wrongProjectOrder = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkOwnerSourceAsync(tenant,
            AtlasEntity, otherSite.Id, "purchasing", "purchase-order", orderId, actor.ActorId, actor.MembershipId,
            $"r3b-wrong-site-po-{suffix}", CancellationToken.None));
        Assert.Equal("construction.purchase_order_scope_invalid", wrongProjectOrder.Code);

        var warehouse = await ReadInventoryWarehouseAsync(adminConnection, tenant, AtlasEntity);
        var baseUom = (Guid)(await ScalarAsync(adminConnection,
            "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and is_base and status='Active' order by effective_from desc limit 1",
            tenant.Value))!;
        var catalog = factory.Services.GetRequiredService<Modules.Catalog.Services.ProductService>();
        var product = await catalog.CreateAsync(tenant, actor.ActorId, actor.MembershipId,
            new Modules.Catalog.DTOs.CreateProductRequest($"R3B stock {suffix}", Modules.Catalog.Entities.ProductNature.Goods,
                $"R3B-{suffix}"[..24], "صنف موقع اختبار", "Construction stock test item", null, null, baseUom),
            Guid.CreateVersion7(), null, CancellationToken.None);
        var inventory = factory.Services.GetRequiredService<Modules.Inventory.Services.InventoryService>();
        await inventory.SaveProfileAsync(tenant, actor.ActorId, AtlasEntity,
            new Modules.Inventory.DTOs.CreateInventoryProfileRequest(product.DefaultVariantId,
                Modules.Inventory.Entities.InventoryState.StockTracked, Modules.Inventory.Entities.TrackingMode.Quantity,
                Modules.Inventory.Entities.ValuationMode.Perpetual, Modules.Inventory.Entities.CostingMethod.MovingAverage,
                Modules.Inventory.Entities.NegativeStockPolicy.Disallow, warehouse.WarehouseId,
                Modules.Inventory.Entities.ReservationMode.Disabled), Guid.CreateVersion7(), CancellationToken.None);
        var productUnit = (Guid)(await ScalarAsync(adminConnection,
            "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' order by effective_from desc limit 1",
            tenant.Value, product.DefaultVariantId))!;
        var movementDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var receiptId = await inventory.ReceiveAsync(tenant.Value, actor.ActorId,
            new Shared.Contracts.Inventory.InventoryMovementRequest(product.DefaultVariantId, AtlasEntity, warehouse.WarehouseId,
                warehouse.LocationId, 12m, productUnit, null, "construction", site.Id, $"r3b-receipt-{suffix}",
                movementDate, movementDate, "ConstructionDelivery", UnitCost: 10m, CurrencyCode: "EGP", ProjectId: project.Id),
            CancellationToken.None);
        var stockLink = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "inventory", "inventory-operation",
            receiptId, actor.ActorId, actor.MembershipId, $"r3b-site-stock-{suffix}", CancellationToken.None);
        var wrongProjectMovement = await Assert.ThrowsAsync<ConstructionException>(() => transitions.LinkOwnerSourceAsync(tenant,
            AtlasEntity, otherSite.Id, "inventory", "inventory-operation", receiptId, actor.ActorId, actor.MembershipId,
            $"r3b-wrong-site-stock-{suffix}", CancellationToken.None));
        Assert.Equal("construction.inventory_operation_scope_invalid", wrongProjectMovement.Code);

        var issueRequest = new Modules.Inventory.DTOs.ConfirmStockMovementRequest(product.DefaultVariantId, warehouse.WarehouseId,
            warehouse.LocationId, productUnit, 5m, movementDate, movementDate, $"r3b-issue-{suffix}", "construction", site.Id,
            ProjectId: project.Id, ExpectedConversionFactorSnapshot: 1m);
        var issue = await inventory.IssueAsync(tenant, actor.ActorId, AtlasEntity, issueRequest, Guid.CreateVersion7(), null,
            CancellationToken.None);
        var issueReplay = await inventory.IssueAsync(tenant, actor.ActorId, AtlasEntity, issueRequest, Guid.CreateVersion7(), null,
            CancellationToken.None);
        Assert.Equal(issue.OperationId, issueReplay.OperationId);
        var issueLink = await transitions.LinkOwnerSourceAsync(tenant, AtlasEntity, site.Id, "inventory", "inventory-operation",
            issue.OperationId, actor.ActorId, actor.MembershipId, $"r3b-site-issue-{suffix}", CancellationToken.None);
        var returnId = await inventory.ReverseOperationAsync(tenant.Value, actor.ActorId, AtlasEntity, issue.OperationId,
            movementDate.AddDays(1), movementDate.AddDays(1), $"r3b-return-{suffix}", CancellationToken.None);
        var returnedIssue = await inventory.GetOperationSnapshotAsync(tenant.Value, AtlasEntity, issue.OperationId, CancellationToken.None);
        var returnSnapshot = await inventory.GetOperationSnapshotAsync(tenant.Value, AtlasEntity, returnId, CancellationToken.None);
        Assert.NotNull(returnedIssue);
        Assert.NotNull(returnSnapshot);
        Assert.Equal("Reversed", returnedIssue.Status);
        Assert.True(returnSnapshot.IsReversal);
        Assert.Equal(project.Id, returnSnapshot.ProjectId);
        var returnedBalances = await factory.Services.GetRequiredService<Modules.Inventory.Repositories.InventoryRepository>()
            .GetBalancesPageAsync(tenant, AtlasEntity, product.DefaultVariantId, warehouse.WarehouseId, null, 20, CancellationToken.None);
        Assert.Equal(12m, Assert.Single(returnedBalances.Items).OnHandBaseQuantity);

        var links = await transitions.ListOwnerSourceLinksAsync(tenant, AtlasEntity, site.Id, actor.ActorId, actor.MembershipId,
            canReadPurchaseOrders: true, canReadInventory: true, canReadSupplierInvoices: true, canReadExpenses: true,
            canReadContracts: true, CancellationToken.None);
        Assert.Contains(links, link => link.Id == purchaseLink.Id && link.SourceId == orderId && link.State == "Approved");
        Assert.Contains(links, link => link.Id == invoiceLink.Id && link.SourceId == invoiceId && link.State == "Linked" &&
            link.DisplayName.Contains("Construction site service", StringComparison.Ordinal));
        var linksWithoutInvoicePermission = await transitions.ListOwnerSourceLinksAsync(tenant, AtlasEntity, site.Id,
            actor.ActorId, actor.MembershipId, canReadPurchaseOrders: true, canReadInventory: true,
            canReadSupplierInvoices: false, canReadExpenses: true, canReadContracts: false, CancellationToken.None);
        Assert.DoesNotContain(linksWithoutInvoicePermission, link => link.SourceId == invoiceId);
        Assert.Contains(links, link => link.Id == stockLink.Id && link.SourceId == receiptId && link.State == "Confirmed");
        Assert.Contains(links, link => link.Id == issueLink.Id && link.SourceId == issue.OperationId && link.State == "Reversed");
        Assert.Equal(4L, (long)(await ScalarAsync(adminConnection,
            "select count(*) from business_construction.construction_site_owner_source_link where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and ((source_module='purchasing' and source_id in ($4,$5)) or (source_module='inventory' and source_id in ($6,$7)))",
            tenant.Value, AtlasEntity, site.Id, orderId, invoiceId, receiptId, issue.OperationId))!);
    }

    [Fact(DisplayName = "Construction keeps delivered material separate from measured work without inferring waste")]
    public async Task ConstructionU03DeliveryAndLaborMeasurementRemainIndependentFacts()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Construction U03 acceptance.");
        var runtimeConnection = RequireConnection();
        var actor = await FindAdminActorMembershipAsync(adminConnection, AtlasTenant);
        using var factory = CreateFactory(runtimeConnection);
        var construction = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var constructionStore = factory.Services.GetRequiredService<ConstructionStore>();
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var catalog = factory.Services.GetRequiredService<Modules.Catalog.Services.ProductService>();
        var inventory = factory.Services.GetRequiredService<Modules.Inventory.Services.InventoryService>();
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1).Date);
        var suffix = Guid.CreateVersion7().ToString("N");
        await using var admin = new Npgsql.NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var project = (Guid)(await ScalarAsync(admin,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = (Guid)(await ScalarAsync(admin,
            "select site_id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and kind='work-packages' and number='WP-C01' and state='Active'",
            AtlasTenant.Value, AtlasEntity))!;
        var workPackageId = (Guid)(await ScalarAsync(admin,
            "select id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and kind='work-packages' and number='WP-C01' and state='Active'",
            AtlasTenant.Value, AtlasEntity))!;
        var warehouse = await ReadInventoryWarehouseAsync(adminConnection, AtlasTenant, AtlasEntity);
        var cubicMetre = (Guid)(await ScalarAsync(adminConnection,
            "select id from foundation_catalog.uom where tenant_id=$1 and code='M3' and status='Active'",
            AtlasTenant.Value))!;
        var product = await catalog.CreateAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            new Modules.Catalog.DTOs.CreateProductRequest($"R3 U03 concrete {suffix}", Modules.Catalog.Entities.ProductNature.Goods,
                $"R3U03-{suffix}"[..24], "خرسانة اختبار", "U03 acceptance concrete", null, null, cubicMetre),
            Guid.CreateVersion7(), null, CancellationToken.None);
        await inventory.SaveProfileAsync(AtlasTenant, actor.ActorId, AtlasEntity,
            new Modules.Inventory.DTOs.CreateInventoryProfileRequest(product.DefaultVariantId,
                Modules.Inventory.Entities.InventoryState.StockTracked, Modules.Inventory.Entities.TrackingMode.Quantity,
                Modules.Inventory.Entities.ValuationMode.NonValuated, null,
                Modules.Inventory.Entities.NegativeStockPolicy.Disallow, warehouse.WarehouseId,
                Modules.Inventory.Entities.ReservationMode.Disabled), Guid.CreateVersion7(), CancellationToken.None);

        var unit = (Guid)(await ScalarAsync(admin,
            "select uom_id from foundation_catalog.product_uom where tenant_id=$1 and variant_id=$2 and is_base and status='Active' order by effective_from desc limit 1",
            AtlasTenant.Value, product.DefaultVariantId))!;
        var receiptRequest = new Shared.Contracts.Inventory.InventoryMovementRequest(product.DefaultVariantId, AtlasEntity, warehouse.WarehouseId,
            warehouse.LocationId, 160m, unit, null, "inventory", null, $"r3-u03-receipt-{suffix}", date, date, "SupplierDelivery",
            ProjectId: project);
        var receipt = await inventory.ReceiveAsync(AtlasTenant.Value, actor.ActorId, receiptRequest, CancellationToken.None);
        var receiptReplay = await inventory.ReceiveAsync(AtlasTenant.Value, actor.ActorId, receiptRequest, CancellationToken.None);
        Assert.Equal(receipt, receiptReplay);
        var activity = await construction.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "activities", new($"R3 U03 labor measurement {suffix}", project, site, null,
                JsonSerializer.SerializeToElement(new { workPackageId, kind = "Labor", occurredOn = date,
                    quantity = 147.5m, unitId = cubicMetre, sourceReference = $"U03-{suffix}", notes = "Independent labor measurement; no inferred delivery variance." })),
            $"r3-u03-activity-{suffix}", CancellationToken.None);
        var activityReplay = await construction.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "activities", new($"R3 U03 labor measurement {suffix}", project, site, null,
                JsonSerializer.SerializeToElement(new { workPackageId, kind = "Labor", occurredOn = date,
                    quantity = 147.5m, unitId = cubicMetre, sourceReference = $"U03-{suffix}", notes = "Independent labor measurement; no inferred delivery variance." })),
            $"r3-u03-activity-{suffix}", CancellationToken.None);
        Assert.Equal(activity.Id, activityReplay.Id);
        var hour = (Guid)(await ScalarAsync(admin,
            "select id from foundation_catalog.uom where tenant_id=$1 and code='HOUR' and status='Active'",
            AtlasTenant.Value))!;
        var equipment = await construction.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "activities", new($"R3 U03 equipment hours {suffix}", project, site, null,
                JsonSerializer.SerializeToElement(new { workPackageId, kind = "Equipment", occurredOn = date,
                    quantity = 8m, unitId = hour, sourceReference = $"U03-EQUIPMENT-{suffix}", notes = "Daily equipment hours; no automated owner costing." })),
            $"r3-u03-equipment-{suffix}", CancellationToken.None);
        var siteLink = await transitions.LinkOwnerSourceAsync(AtlasTenant, AtlasEntity, site, "inventory", "inventory-operation",
            receipt, actor.ActorId, actor.MembershipId, $"r3-u03-site-link-{suffix}", CancellationToken.None);

        var balances = await factory.Services.GetRequiredService<Modules.Inventory.Repositories.InventoryRepository>()
            .GetBalancesPageAsync(AtlasTenant, AtlasEntity, product.DefaultVariantId, warehouse.WarehouseId, null, 20, CancellationToken.None);
        var persistedLabor = await constructionStore.GetAsync(AtlasTenant, AtlasEntity, "activities", activity.Id, CancellationToken.None);
        var persistedEquipment = await constructionStore.GetAsync(AtlasTenant, AtlasEntity, "activities", equipment.Id, CancellationToken.None);
        Assert.Equal(160m, Assert.Single(balances.Items).OnHandBaseQuantity);
        Assert.NotNull(persistedLabor);
        Assert.NotNull(persistedEquipment);
        Assert.Equal(147.5m, persistedLabor!.Details.GetProperty("quantity").GetDecimal());
        Assert.Equal(cubicMetre, persistedLabor.Details.GetProperty("unitId").GetGuid());
        Assert.Equal($"U03-{suffix}", persistedLabor.Details.GetProperty("sourceReference").GetString());
        Assert.Equal(8m, persistedEquipment!.Details.GetProperty("quantity").GetDecimal());
        Assert.Equal(hour, persistedEquipment.Details.GetProperty("unitId").GetGuid());
        Assert.Equal($"U03-EQUIPMENT-{suffix}", persistedEquipment.Details.GetProperty("sourceReference").GetString());
        Assert.Equal(site, siteLink.SiteId);
        Assert.Equal(project, siteLink.ProjectId);
        Assert.Equal(receipt, siteLink.SourceId);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and idempotency_key=$4 and status='Confirmed'",
            AtlasTenant.Value, AtlasEntity, project, $"r3-u03-receipt-{suffix}"))!);
        Assert.Equal(1L, (long)(await ScalarAsync(admin,
            "select count(*) from business_inventory.stock_movement_entry m join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.id=m.operation_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.project_id=$3 and o.idempotency_key=$4",
            AtlasTenant.Value, AtlasEntity, project, $"r3-u03-receipt-{suffix}"))!);
        Assert.Equal(0L, (long)(await ScalarAsync(admin,
            "select count(*) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, activity.Id.ToString("D")))!);
        Assert.Equal(0L, (long)(await ScalarAsync(admin,
            "select count(*) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, equipment.Id.ToString("D")))!);
    }

    [Fact(DisplayName = "Construction records known-scope extra measurements before contract assignment without a financial effect")]
    public async Task ConstructionStandaloneMeasurementIsVisibleWithoutWorkPackageOrFinancialPosting()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var project = (Guid)(await ScalarAsync(db,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var site = (Guid)(await ScalarAsync(db,
            "select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3 and state='Active' limit 1",
            AtlasTenant.Value, AtlasEntity, project))!;
        var unit = (Guid)(await ScalarAsync(db,
            "select id from foundation_catalog.uom where tenant_id=$1 and code='M3' and status='Active'",
            AtlasTenant.Value))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var request = new ConstructionDocumentRequest("Extra excavation before agreement " + suffix, project, site, null,
            JsonSerializer.SerializeToElement(new { kind = "Measurement", occurredOn = new DateOnly(2026, 12, 1), quantity = 12.5m,
                unitId = unit, sourceReference = "Unapproved additional trench", notes = "Physical measurement only, awaiting contract terms." }));
        var activity = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "activities", request,
            "standalone-measurement-" + suffix, CancellationToken.None);
        var replay = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "activities", request,
            "standalone-measurement-" + suffix, CancellationToken.None);
        Assert.Equal(activity.Id, replay.Id);
        Assert.Equal("Recorded", activity.State);
        Assert.Equal(project, activity.ProjectId);
        Assert.Equal(site, activity.SiteId);
        Assert.False(activity.ContractId.HasValue);
        Assert.True(!activity.Details.TryGetProperty("workPackageId", out var workPackageId) || workPackageId.ValueKind == JsonValueKind.Null);
        Assert.Equal(12.5m, activity.Details.GetProperty("quantity").GetDecimal());
        Assert.Equal(0L, (long)(await ScalarAsync(db,
            "select count(*) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, activity.Id.ToString("D")))!);
    }

    [Fact(DisplayName = "Construction certificates serialize scope, preserve revisions and replay safely")]
    public async Task ConstructionCertificatesSerializeAndRespectScope()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var reader = factory.Services.GetRequiredService<IConstructionCertificateSourceReader>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 1, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contractRequest = new ConstructionDocumentRequest("Acceptance contract", project, null, null,
            Json(new { direction = "Customer", partyId = party, currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Site scope", basis = "Fixed", materialResponsibility = "Company", fixedAmount = 100m } } }));
        var key = "construction-test-contract-" + suffix;
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "contracts", contractRequest, key, CancellationToken.None);
        var replay = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "contracts", contractRequest, key, CancellationToken.None);
        Assert.Equal(contract.Id, replay.Id);
        var conflict = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "contracts", contractRequest with { Name = "Different contract" }, key, CancellationToken.None));
        Assert.Equal("construction.idempotency_conflict", conflict.Code);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "construction-test-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Active", contract.State);
        var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var certificateRequest = new ConstructionDocumentRequest("Acceptance certificate", project, null, contract.Id,
            Json(new { periodStart = date, periodEnd = date, lines = new[] { new { contractLineId = line, mode = "Current", requestedAmount = 70m, acceptedAmount = 70m } } }));
        var first = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "certificates", certificateRequest, "construction-test-cert-a-" + suffix, CancellationToken.None);
        var second = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "certificates", certificateRequest, "construction-test-cert-b-" + suffix, CancellationToken.None);
        Assert.Null(await reader.GetCertificateSourceAsync(AtlasTenant, AtlasEntity, first.Id));
        async Task<bool> Certify(ConstructionDocumentDto draft, string requestKey)
        {
            try
            {
                await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", draft.Id,
                    "certify", new(draft.Version, null, null), requestKey, Guid.CreateVersion7(), CancellationToken.None);
                return true;
            }
            catch (ConstructionException e) when (e.Code is "construction.amount_exceeds_scope" or "construction.certificate_stale_conflict")
            {
                return false;
            }
        }
        var results = await Task.WhenAll(Certify(first, "construction-test-certify-a-" + suffix),
            Certify(second, "construction-test-certify-b-" + suffix));
        Assert.Single(results, x => x);
        var winner = results[0] ? first : second;
        var winnerKey = (results[0] ? "construction-test-certify-a-" : "construction-test-certify-b-") + suffix;
        var certified = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", winner.Id,
            "certify", new(winner.Version, null, null), winnerKey, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Certified", certified.State);
        var source = await reader.GetCertificateSourceAsync(AtlasTenant, AtlasEntity, winner.Id);
        Assert.NotNull(source);
        Assert.Equal(70m, Assert.Single(source.Lines).NetAmount);
        Assert.Null(await reader.GetCertificateSourceAsync(AtlasTenant, Guid.CreateVersion7(), winner.Id));
        var denied = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, Guid.CreateVersion7(), "contracts", contractRequest, "construction-test-denied-" + suffix, CancellationToken.None));
        Assert.Equal("construction.project_not_found", denied.Code);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/v1/construction/legal-entities/{AtlasEntity}/contracts");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact(DisplayName = "Construction upstream and downstream quantities retain independent commercial rates")]
    public async Task ConstructionIndependentCertificationRates()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new Npgsql.NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var project = (Guid)(await ScalarAsync(db,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var customer = (Guid)(await ScalarAsync(db,
            "select party_id from business_construction.contract_revision where tenant_id=$1 and legal_entity_id=$2 and document_id=(select id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and number='CON-C01') order by revision desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var supplier = (Guid)(await ScalarAsync(db,
            "select party_id from business_construction.contract_revision where tenant_id=$1 and legal_entity_id=$2 and document_id=(select id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and number='CON-C03') order by revision desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var unit = (Guid)(await ScalarAsync(db,
            "select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 9, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        async Task<decimal> Certify(string direction, Guid party, decimal quantity, decimal rate, decimal measured)
        {
            var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                new("Independent " + direction, project, null, null, Json(new { direction, partyId = party, currencyCode = "EGP",
                    effectiveOn = date, signedOn = date, lines = new[] { new { description = "Excavation", basis = "UnitRate",
                        materialResponsibility = "Company", unitId = unit, quantity, rate } } })),
                "independent-contract-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix, CancellationToken.None);
            contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                contract.Id, "agree", new(contract.Version, null, null), "independent-agree-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix,
                Guid.CreateVersion7(), CancellationToken.None);
            var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
            var certificate = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                new("Measured " + direction, project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                    lines = new[] { new { contractLineId = line, mode = "Current", requestedQuantity = measured, acceptedQuantity = measured } } })),
                "independent-cert-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix, CancellationToken.None);
            certificate = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                certificate.Id, "certify", new(certificate.Version, null, null), "independent-certify-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix,
                Guid.CreateVersion7(), CancellationToken.None);
            return certificate.Details.GetProperty("grossAmount").GetDecimal();
        }
        var upstream = await Certify("Customer", customer, 1000m, 200m, 350m);
        var downstreamA = await Certify("Subcontract", supplier, 350m, 130m, 200m);
        var downstreamB = await Certify("Subcontract", supplier, 250m, 145m, 100m);
        Assert.Equal(70000m, upstream);
        Assert.Equal(40500m, downstreamA + downstreamB);
    }

    [Fact(DisplayName = "Construction fee-only certification uses only eligible managed spend and preserves cumulative deltas")]
    public async Task ConstructionFeeBasisAndCumulativeCertificateDeltasAreExact()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 11, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

        var feeContract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Fee-only basis", project, null, null, Json(new { direction = "Customer", partyId = party, currencyCode = "EGP",
                effectiveOn = date, signedOn = date, lines = new[] { new { description = "Management fee", basis = "FeeOnly",
                    materialResponsibility = "NotApplicable", feePercent = 5m } } })),
            "fee-only-contract-" + suffix, CancellationToken.None);
        feeContract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", feeContract.Id,
            "agree", new(feeContract.Version, null, null), "fee-only-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var feeLine = feeContract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        async Task<ConstructionDocumentDto> Spend(decimal amount, string label) => await service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "funding", new(label, project, null, feeContract.Id,
                Json(new { kind = "ManagedSpend", amount, currencyCode = "EGP", occurredOn = date, reference = label })),
            "fee-spend-" + label + "-" + suffix, CancellationToken.None);
        var eligible = await Spend(80000m, "Eligible managed materials and services");
        var excluded = await Spend(20000m, "Excluded owner cost");
        var fee = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Eligible fee", project, null, feeContract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = new[] { new { contractLineId = feeLine, mode = "Current", eligibleFundingIds = new[] { eligible.Id } } } })),
            "fee-certificate-" + suffix, CancellationToken.None);
        Assert.Equal(4000m, fee.Details.GetProperty("grossAmount").GetDecimal());
        fee = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", fee.Id,
            "certify", new(fee.Version, null, null), "fee-certify-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Certified", fee.State);
        Assert.Single(fee.Details.GetProperty("lines")[0].GetProperty("eligibleFundingIds").EnumerateArray());
        var usedBasisCorrection = await Assert.ThrowsAsync<ConstructionException>(() => service.ActAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "funding", eligible.Id, "correct",
            new(eligible.Version, "Owner source correction requested", Json(new { kind = "ManagedSpend", amount = 70000m,
                currencyCode = "EGP", occurredOn = date, reference = "Corrected eligible basis" })),
            "fee-used-basis-correction-" + suffix, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("construction.funding_used_conflict", usedBasisCorrection.Code);
        var duplicateBasis = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "certificates", new("Duplicate fee basis", project, null, feeContract.Id,
                Json(new { periodStart = date, periodEnd = date,
                    lines = new[] { new { contractLineId = feeLine, mode = "Current", eligibleFundingIds = new[] { eligible.Id } } } })),
            "fee-duplicate-certificate-" + suffix, CancellationToken.None));
        Assert.Equal("construction.eligible_basis_duplicate", duplicateBasis.Code);
        Assert.NotEqual(eligible.Id, excluded.Id);
        var incremental = await Spend(130000m, "Additional eligible contract cost");
        var incrementalFee = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Incremental eligible fee", project, null, feeContract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = new[] { new { contractLineId = feeLine, mode = "Current", eligibleFundingIds = new[] { incremental.Id } } } })),
            "incremental-fee-certificate-" + suffix, CancellationToken.None);
        Assert.Equal(6500m, incrementalFee.Details.GetProperty("grossAmount").GetDecimal());
        incrementalFee = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", incrementalFee.Id,
            "certify", new(incrementalFee.Version, null, null), "incremental-fee-certify-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var invoicedFee = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", incrementalFee.Id,
            "handoff", new(incrementalFee.Version, null, Json(new { amount = 6500m })), "incremental-fee-handoff-" + suffix,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(6500m, invoicedFee.Details.GetProperty("invoicedAmount").GetDecimal());
        Assert.NotEqual(Guid.Empty, invoicedFee.Details.GetProperty("ownerInvoiceId").GetGuid());
        Assert.Equal("Completed", invoicedFee.Details.GetProperty("ownerHandoffs")[0].GetProperty("state").GetString());

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var quantityUnit = (Guid)(await ScalarAsync(db,
            "select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var measuredContract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Cumulative and current basis", project, null, null, Json(new { direction = "Customer", partyId = party, currencyCode = "EGP",
                effectiveOn = date, signedOn = date, lines = new object[] {
                    new { description = "Measured work", basis = "UnitRate", materialResponsibility = "Company", unitId = quantityUnit, quantity = 10m, rate = 200m },
                    new { description = "Fixed work", basis = "Fixed", materialResponsibility = "Company", fixedAmount = 1000m }
                } })),
            "cumulative-contract-" + suffix, CancellationToken.None);
        measuredContract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", measuredContract.Id,
            "agree", new(measuredContract.Version, null, null), "cumulative-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var quantityLine = measuredContract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var fixedLine = measuredContract.Details.GetProperty("lines")[1].GetProperty("id").GetGuid();
        async Task<ConstructionDocumentDto> Certify(string label, object[] lines) => await service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "certificates", new(label, project, null, measuredContract.Id,
                Json(new { periodStart = date, periodEnd = date, lines })), "cumulative-" + label + "-" + suffix, CancellationToken.None);
        var first = await Certify("First measurement", [
            new { contractLineId = quantityLine, mode = "Current", requestedQuantity = 2m, acceptedQuantity = 2m },
            new { contractLineId = fixedLine, mode = "Current", requestedAmount = 200m, acceptedAmount = 200m }
        ]);
        first = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", first.Id,
            "certify", new(first.Version, null, null), "cumulative-certify-first-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(600m, first.Details.GetProperty("grossAmount").GetDecimal());
        var cumulative = await Certify("Cumulative measurement", [
            new { contractLineId = quantityLine, mode = "Cumulative", requestedQuantity = 5m, acceptedQuantity = 5m },
            new { contractLineId = fixedLine, mode = "Cumulative", requestedAmount = 500m, acceptedAmount = 500m }
        ]);
        Assert.Equal(900m, cumulative.Details.GetProperty("grossAmount").GetDecimal());
        var lines = cumulative.Details.GetProperty("lines").EnumerateArray().ToArray();
        Assert.Equal(3m, lines[0].GetProperty("currentQuantity").GetDecimal());
        Assert.Equal(600m, lines[0].GetProperty("grossAmount").GetDecimal());
        Assert.Equal(300m, lines[1].GetProperty("grossAmount").GetDecimal());
        var current = await Certify("Current measurement", [
            new { contractLineId = quantityLine, mode = "Current", requestedQuantity = 1m, acceptedQuantity = 1m },
            new { contractLineId = fixedLine, mode = "Current", requestedAmount = 100m, acceptedAmount = 100m }
        ]);
        Assert.Equal(300m, current.Details.GetProperty("grossAmount").GetDecimal());
    }

    [Fact(DisplayName = "Construction fee correction traces a Projects owner reversal and preserves the exact negative delta")]
    public async Task ConstructionProjectCostReversalReducesFeeByExactOwnerBackedDelta()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var expenses = factory.Services.GetRequiredService<ExpenseRepository>();
        var transitions = factory.Services.GetRequiredService<ConstructionSiteTransitions>();
        var project = await projects.CreateAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, $"FIN05-{Guid.CreateVersion7():N}"[..20], "InternalProject", null, null,
                DateOnly.FromDateTime(DateTime.UtcNow.Date), null, CurrencyCode:"EGP"), Guid.CreateVersion7(), CancellationToken.None);
        var date = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var site = await factory.Services.GetRequiredService<ConstructionSiteService>().CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "fin05-site-" + Guid.CreateVersion7().ToString("N"),
            new(project.Id, "F05-" + Guid.CreateVersion7().ToString("N")[..8], "Fee reversal acceptance site"),
            Guid.CreateVersion7(), CancellationToken.None);
        var category = await expenses.CreateCategoryAsync(AtlasTenant,
            new CreateExpenseCategoryRequest(AtlasEntity, "FIN05-" + Guid.CreateVersion7().ToString("N")[..12], "Fee basis service", false), CancellationToken.None);
        var categoryVersion = await expenses.CreateCategoryVersionAsync(AtlasTenant, AtlasEntity, category.Id,
            new CreateExpenseCategoryVersionRequest(false, null, date, null), CancellationToken.None);
        categoryVersion = await expenses.PublishCategoryVersionAsync(AtlasTenant, AtlasEntity, categoryVersion.Id,
            new PublishExpenseCategoryVersionRequest(), CancellationToken.None);

        var projectService = projects;
        await using var dataSource = NpgsqlDataSource.Create(connection);
        var evidence = new Modules.Projects.Repositories.ProjectsIntegrationRepository(dataSource);
        var inbox = new Core.Messaging.NpgsqlInboxStore(dataSource);
        await using var provider = new ServiceCollection()
            .AddSingleton<IProjectSourceIntegrationCapabilities>(projectService)
            .AddSingleton(evidence)
            .AddSingleton<IInboxStore>(inbox)
            .AddMassTransitTestHarness(config => config.AddConsumer<WorkerAssembly::Worker.ProjectsSourceEventConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        try
        {
            async Task<(Guid ExpenseId, Guid MessageId, Guid CostFactId)> CreateOwnerBasis(string suffix)
            {
                var key = "fin05-owner-expense-" + project.Id.ToString("N") + "-" + suffix;
                var created = await transitions.CreateCashPurchaseAsync(AtlasTenant, AtlasEntity, site.Id, actor.ActorId,
                    actor.MembershipId, new("ServiceExpense", project.Id, categoryVersion.Id, "Fee basis service " + suffix,
                        date, 10000m, "EGP", "PettyCash", "Owner-backed project fee basis", key), key, CancellationToken.None);
                Assert.Equal("Finalized", created.State);
                var message = await ReadOutboxAsync(connection, AtlasTenant, "ExpenseFinalizedV1", created.ExpenseId!.Value);
                await harness.Bus.Publish(message);
                Assert.True(await EventuallyAsync(async () => Convert.ToInt64(await ScalarAsync(connection,
                    "select count(*) from business_projects.project_integration_event where tenant_id=$1 and message_id=$2 and status='Applied'",
                    AtlasTenant.Value, message.MessageId), CultureInfo.InvariantCulture) == 1));
                var factId = (Guid)(await ScalarAsync(connection,
                    "select id from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='expenses' and source_id=$3 and state='Finalized'",
                    AtlasTenant.Value, project.Id, created.ExpenseId.Value.ToString("D")))!;
                return (created.ExpenseId.Value, message.MessageId, factId);
            }

            var firstSource = await CreateOwnerBasis("first");
            var remainingSource = await CreateOwnerBasis("remaining");
            Assert.Equal(20000m, Convert.ToDecimal(await ScalarAsync(connection,
                "select sum(base_amount) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='expenses' and state='Finalized' and source_id in ($3,$4)",
                AtlasTenant.Value, project.Id, firstSource.ExpenseId.ToString("D"), remainingSource.ExpenseId.ToString("D")), CultureInfo.InvariantCulture));
            var party = await FindPartyAsync(connection, AtlasTenant);
            var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Owner-backed fee correction", project.Id, null, null, JsonSerializer.SerializeToElement(new { direction="Customer", partyId=party,
                currencyCode="EGP", effectiveOn=date, signedOn=date, lines=new[] { new { description="Management fee",
                    basis="FeeOnly", materialResponsibility="NotApplicable", feePercent=5m } } })),
            "fin05-contract-" + firstSource.ExpenseId, CancellationToken.None);
            contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
                "agree", new(contract.Version, null, null), "fin05-agree-" + firstSource.ExpenseId, Guid.CreateVersion7(), CancellationToken.None);
            var lineId = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
            var firstFunding = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "funding",
                new("Owner expense first", project.Id, site.Id, contract.Id, JsonSerializer.SerializeToElement(new FundingDetails(
                    "ManagedSpend", 10000m, "EGP", date, Reference: "Expense " + firstSource.ExpenseId.ToString("D"), ProjectCostFactId: firstSource.CostFactId))),
                "fin05-funding-" + firstSource.ExpenseId, CancellationToken.None);
            var remainingFunding = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "funding",
                new("Owner expense remaining", project.Id, site.Id, contract.Id, JsonSerializer.SerializeToElement(new FundingDetails(
                    "ManagedSpend", 10000m, "EGP", date, Reference: "Expense " + remainingSource.ExpenseId.ToString("D"), ProjectCostFactId: remainingSource.CostFactId))),
                "fin05-funding-" + remainingSource.ExpenseId, CancellationToken.None);
            var originalCertificate = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Original fee", project.Id, null, contract.Id, JsonSerializer.SerializeToElement(new { periodStart=date, periodEnd=date,
                lines=new[] { new { contractLineId=lineId, mode="Current", eligibleFundingIds=new[] { firstFunding.Id, remainingFunding.Id } } } })),
            "fin05-original-certificate-" + firstSource.ExpenseId, CancellationToken.None);
        Assert.Equal(1000m, originalCertificate.Details.GetProperty("netAmount").GetDecimal());
        originalCertificate = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            originalCertificate.Id, "certify", new(originalCertificate.Version, null, null), "fin05-certify-original-" + firstSource.ExpenseId,
            Guid.CreateVersion7(), CancellationToken.None);

        var ownerExpense = await expenses.GetAsync(AtlasTenant, AtlasEntity, firstSource.ExpenseId, CancellationToken.None);
        Assert.NotNull(ownerExpense);
        var ownerReversal = await expenses.TransitionAsync(AtlasTenant, AtlasEntity, firstSource.ExpenseId,
            new(ownerExpense!.Version, "Supplier cost was reversed by the source owner"), "reverse", CancellationToken.None);
        Assert.Equal("Reversed", ownerReversal.ExpenseState);
        var reversalMessage = await ReadOutboxAsync(connection, AtlasTenant, "ExpenseReversedV1", firstSource.ExpenseId);
        await harness.Bus.Publish(reversalMessage);
        Assert.True(await EventuallyAsync(async () => Convert.ToInt64(await ScalarAsync(connection,
            "select count(*) from business_projects.project_integration_event where tenant_id=$1 and message_id=$2 and status='Applied'",
            AtlasTenant.Value, reversalMessage.MessageId), CultureInfo.InvariantCulture) == 1));
        var reversedFacts = await factory.Services.GetRequiredService<IProjectCostFactReader>()
            .ListAsync(AtlasTenant, project.Id, cancellationToken: CancellationToken.None);
        Assert.Contains(reversedFacts, fact => fact.FactId == firstSource.CostFactId);
        Assert.Equal("Corrected", (string)(await ScalarAsync(connection,
            "select state from business_projects.project_cost_fact where tenant_id=$1 and id=$2", AtlasTenant.Value, firstSource.CostFactId))!);
        var zeroRemainder = Assert.Single(reversedFacts, fact => fact.SourceType == "Reversal"
            && fact.CorrectionOfFactId == firstSource.CostFactId);
        Assert.Equal(0m, zeroRemainder.BaseAmount);
        Assert.Equal(10000m, Convert.ToDecimal(await ScalarAsync(connection,
            "select sum(base_amount) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='expenses' and state='Finalized'",
            AtlasTenant.Value, project.Id), CultureInfo.InvariantCulture));
        var ownerReplay = await expenses.TransitionAsync(AtlasTenant, AtlasEntity, firstSource.ExpenseId,
            new(ownerReversal.Version, "Supplier cost was reversed by the source owner"), "reverse", CancellationToken.None);
        Assert.Equal(ownerReversal.Id, ownerReplay.Id);
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from platform.outbox_message where tenant_id=$1 and causation_id=$2 and message_type='ExpenseReversedV1'",
            AtlasTenant.Value, firstSource.ExpenseId));

        var correction = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            originalCertificate.Id, "correct", new(originalCertificate.Version, "Owner reversed EGP 10,000 of eligible source cost",
                JsonSerializer.SerializeToElement(new { periodStart=date, periodEnd=date,
                    lines=new[] { new { contractLineId=lineId, mode="Current", eligibleFundingIds=new[] { remainingFunding.Id } } } })),
            "fin05-create-correction-" + firstSource.ExpenseId, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(originalCertificate.Id, correction.CorrectionOfId);
        Assert.Equal(500m, correction.Details.GetProperty("netAmount").GetDecimal());
        correction = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", correction.Id,
            "certify", new(correction.Version, null, null), "fin05-certify-correction-" + firstSource.ExpenseId, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Certified", correction.State);
        Assert.Equal(-500m, correction.Details.GetProperty("netAmount").GetDecimal()
            - originalCertificate.Details.GetProperty("netAmount").GetDecimal());
        Assert.Equal(0L, (long)(await ScalarAsync(connection,
            "select count(*) from business_construction.owner_handoff where tenant_id=$1 and legal_entity_id=$2 and document_id=$3",
            AtlasTenant.Value, AtlasEntity, correction.Id))!);
        }
        finally { await harness.Stop(); }
    }

    [Fact(DisplayName = "Construction paper certificate evidence is required only when an external reference is recorded")]
    public async Task ConstructionExternalCertificateReferenceRequiresDurableEvidence()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 12, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Evidence-gated contract " + suffix, project, null, null, Json(new { direction = "Customer", partyId = party,
                currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Paper-certified work", basis = "Fixed", materialResponsibility = "NotApplicable", fixedAmount = 42000m } } })),
            "evidence-contract-" + suffix, CancellationToken.None);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "evidence-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var lineId = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var missing = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Paper certificate without evidence", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                externalReference = "PAPER-MISSING-" + suffix,
                lines = new[] { new { contractLineId = lineId, mode = "Current", requestedAmount = 1000m, acceptedAmount = 1000m } } })),
            "evidence-missing-" + suffix, CancellationToken.None);
        var blocked = await Assert.ThrowsAsync<ConstructionException>(() => service.ActAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "certificates", missing.Id, "certify", new(missing.Version, null, null),
            "evidence-missing-certify-" + suffix, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("construction.certificate_evidence_required", blocked.Code);

        var supported = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Paper certificate with evidence", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                externalReference = "PAPER-" + suffix, evidenceReference = "Original paper certificate reviewed by the owner",
                lines = new[] { new { contractLineId = lineId, mode = "Current", requestedAmount = 1000m, acceptedAmount = 1000m } } })),
            "evidence-supported-" + suffix, CancellationToken.None);
        supported = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", supported.Id,
            "certify", new(supported.Version, null, null), "evidence-supported-certify-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Certified", supported.State);
        Assert.Equal("Original paper certificate reviewed by the owner", supported.Details.GetProperty("evidenceReference").GetString());
    }

    [Fact(DisplayName = "Construction contract rate amendments preserve prior certificate snapshots and price new claims at revised terms")]
    public async Task ConstructionRateAmendmentPreservesCertificateSnapshots()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var unit = (Guid)(await ScalarAsync(db,
            "select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 12, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Versioned excavation terms " + suffix, project, null, null, Json(new { direction = "Customer", partyId = party,
                currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Excavation", basis = "UnitRate", materialResponsibility = "Company", unitId = unit, quantity = 50m, rate = 100m } } })),
            "rate-contract-" + suffix, CancellationToken.None);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "rate-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var lineId = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        async Task<ConstructionDocumentDto> Certify(string name, DateOnly period, decimal quantity)
        {
            var certificate = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                new(name, project, null, contract.Id, Json(new { periodStart = period, periodEnd = period,
                    lines = new[] { new { contractLineId = lineId, mode = "Current", requestedQuantity = quantity, acceptedQuantity = quantity } } })),
                "rate-certificate-" + name + "-" + suffix, CancellationToken.None);
            return await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", certificate.Id,
                "certify", new(certificate.Version, null, null), "rate-certify-" + name + "-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        }
        var first = await Certify("Original-rate claim", date.AddDays(2), 10m);
        Assert.Equal(1000m, first.Details.GetProperty("grossAmount").GetDecimal());

        var revisedDetails = Json(new { direction = "Customer", partyId = party, currencyCode = "EGP", effectiveOn = date.AddDays(10), signedOn = date,
            lines = new[] { new { id = lineId, description = "Excavation", basis = "UnitRate", materialResponsibility = "Company", unitId = unit, quantity = 50m, rate = 120m } } });
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "revise", new(contract.Version, "Revised rate applies to work after the amendment date", revisedDetails),
            "rate-revise-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var second = await Certify("Revised-rate claim", date.AddDays(12), 5m);
        Assert.Equal(2, contract.Revision);
        Assert.Equal(1, first.Details.GetProperty("contractRevision").GetInt32());
        Assert.Equal(1000m, first.Details.GetProperty("grossAmount").GetDecimal());
        Assert.Equal(2, second.Details.GetProperty("contractRevision").GetInt32());
        Assert.Equal(600m, second.Details.GetProperty("grossAmount").GetDecimal());
    }

    [Fact(DisplayName = "Construction reuses one counterparty identity across project-specific customer and subcontract roles")]
    public async Task ConstructionCounterpartyRolesRemainContractAndProjectSpecific()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var projectA = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        var party = (Guid)(await ScalarAsync(db, """
            select party_id from foundation_directory.party_role
            where tenant_id=$1 and status='Active' and role_code in ('Customer','Supplier')
            group by party_id having count(distinct role_code)=2 order by party_id limit 1
            """, AtlasTenant.Value))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var projectB = await projects.CreateAsync(AtlasTenant, actor.ActorId, actor.MembershipId,
            new(AtlasEntity, "BM04-" + suffix[..12], "InternalProject", null, null, new DateOnly(2026, 12, 1), null),
            Guid.CreateVersion7(), CancellationToken.None);
        var date = new DateOnly(2026, 12, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        async Task<ConstructionDocumentDto> Agreement(string name, Guid projectId, string direction)
        {
            var draft = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                new(name, projectId, null, null, Json(new { direction, partyId = party, currencyCode = "EGP", effectiveOn = date, signedOn = date,
                    lines = new[] { new { description = name, basis = "Fixed", materialResponsibility = "NotApplicable", fixedAmount = 1000m } } })),
                "bm04-create-" + name + "-" + suffix, CancellationToken.None);
            return await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", draft.Id,
                "agree", new(draft.Version, null, null), "bm04-agree-" + name + "-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        }
        var customerProjectA = await Agreement("Main contract on project A", projectA, "Customer");
        var specialistProjectB = await Agreement("Specialist work on project B", projectB.Id, "Subcontract");
        var transportProjectB = await Agreement("Transport subcontract on project B", projectB.Id, "Subcontract");

        Assert.Equal(projectA, customerProjectA.ProjectId);
        Assert.Equal(projectB.Id, specialistProjectB.ProjectId);
        Assert.Equal(projectB.Id, transportProjectB.ProjectId);
        foreach (var contract in new[] { customerProjectA, specialistProjectB, transportProjectB })
        {
            Assert.Equal("Active", contract.State);
            Assert.Equal(party, contract.Details.GetProperty("partyId").GetGuid());
        }
        Assert.Equal("Customer", customerProjectA.Details.GetProperty("direction").GetString());
        Assert.All(new[] { specialistProjectB, transportProjectB }, contract =>
            Assert.Equal("Subcontract", contract.Details.GetProperty("direction").GetString()));
        Assert.NotEqual(customerProjectA.Id, specialistProjectB.Id);
        Assert.NotEqual(specialistProjectB.Id, transportProjectB.Id);
    }

    [Fact(DisplayName = "Construction legacy advance and certified value openings remain references without replaying cash or invoices")]
    public async Task ConstructionOpeningReferencesPreserveHistoryWithoutFinancialReplay()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 12, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Legacy contract opening " + suffix, project, null, null, Json(new { direction = "Customer", partyId = party,
                currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Prior certified construction", basis = "Fixed", materialResponsibility = "NotApplicable", fixedAmount = 100000m } } })),
            "opening-history-contract-" + suffix, CancellationToken.None);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "opening-history-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        var lineId = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var opening = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "opening-batches",
            new("Historical cutover " + suffix, project, null, contract.Id, Json(new { sourceName = "Legacy system " + suffix,
                rows = new object[] {
                    new { rowKey = "line-1", kind = "ContractLine", contractLineId = lineId },
                    new { rowKey = "cert-1", kind = "CertifiedValue", contractLineId = lineId, amount = 12000m, currencyCode = "EGP", reference = "Paper certificate PC-" + suffix },
                    new { rowKey = "advance-1", kind = "AdvanceReference", amount = 5000m, currencyCode = "EGP", reference = "Owner-verified legacy advance ADV-" + suffix }
                } })),
            "opening-history-batch-" + suffix, CancellationToken.None);
        opening = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "opening-batches", opening.Id,
            "validate", new(opening.Version, null, null), "opening-history-validate-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        opening = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "opening-batches", opening.Id,
            "apply", new(opening.Version, null, null), "opening-history-apply-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Applied", opening.State);
        Assert.Equal(12000m, opening.Details.GetProperty("rows")[1].GetProperty("amount").GetDecimal());
        Assert.Equal("Owner-verified legacy advance ADV-" + suffix, opening.Details.GetProperty("rows")[2].GetProperty("reference").GetString());

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        Assert.Equal(0L, (long)(await ScalarAsync(db,
            "select count(*) from business_construction.funding f join business_construction.construction_document d on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id and d.id=f.document_id where f.tenant_id=$1 and f.legal_entity_id=$2 and d.contract_id=$3",
            AtlasTenant.Value, AtlasEntity, contract.Id))!);
        Assert.Equal(0L, (long)(await ScalarAsync(db,
            "select count(*) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, opening.Id.ToString("D")))!);
    }

    [Fact(DisplayName = "Construction lost tender estimates remain commercial and create no cost or commitment")]
    public async Task ConstructionLostTenderEstimateDoesNotCreateProjectFinancialFacts()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var unit = (Guid)(await ScalarAsync(connection,
            "select id from foundation_catalog.uom where tenant_id=$1 and code='M3' and status='Active'",
            AtlasTenant.Value))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var estimate = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "estimates",
            new("Lost tender estimate " + suffix, project, null, null, Json(new { currencyCode = "EGP", customerPartyId = party,
                lines = new[] { new { description = "Proposed excavation", basis = "UnitRate", unitId = unit, quantity = 10m,
                    materialRate = 80m, laborRate = 40m, equipmentRate = 10m, subcontractRate = 20m, overheadRate = 5m, sellingRate = 220m } } })),
            "lost-tender-estimate-" + suffix, CancellationToken.None);
        Assert.Equal("Draft", estimate.State);
        Assert.Equal(1550m, estimate.Details.GetProperty("lines")[0].GetProperty("estimatedCost").GetDecimal());
        Assert.Equal(2200m, estimate.Details.GetProperty("lines")[0].GetProperty("sellingAmount").GetDecimal());
        estimate = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "estimates", estimate.Id,
            "issue", new(estimate.Version, null, null), "lost-tender-issue-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        estimate = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "estimates", estimate.Id,
            "cancel", new(estimate.Version, "Customer awarded the tender elsewhere", null), "lost-tender-cancel-" + suffix,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Cancelled", estimate.State);

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        Assert.Equal(0L, (long)(await ScalarAsync(db,
            "select count(*) from business_projects.project_cost_fact where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, estimate.Id.ToString("D")))!);
        Assert.Equal(0L, (long)(await ScalarAsync(db,
            "select count(*) from business_projects.project_commitment where tenant_id=$1 and project_id=$2 and source_module='construction' and source_id=$3",
            AtlasTenant.Value, project, estimate.Id.ToString("D")))!);
    }
}
