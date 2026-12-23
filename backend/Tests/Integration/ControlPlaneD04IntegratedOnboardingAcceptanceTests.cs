using Core.Modules;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Catalog.DTOs;
using Modules.Catalog.Entities;
using Modules.Catalog.Services;
using Modules.Directory.DTOs;
using Modules.Directory.Entities;
using Modules.Directory.Services;
using Modules.FinanceBase.DTOs;
using Modules.FinanceBase.Entities;
using Modules.FinanceBase.Services;
using Modules.Invoicing.DTOs;
using Modules.Invoicing.Entities;
using Modules.Invoicing.Services;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Services;
using Modules.Ledger.DTOs;
using Modules.Ledger.Entities;
using Modules.Ledger.Services;
using Modules.Purchasing.DTOs;
using Modules.Purchasing.Services;
using Modules.Pricing.DTOs;
using Modules.Pricing.Services;
using Modules.Sales.DTOs;
using Modules.Sales.Services;
using Modules.Subledger.Services;
using Shared.Contracts.Subledger;
using Shared.Contracts.Pricing;
using Shared.Primitives.Identifiers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ControlPlaneWorkerLifecycleAcceptanceTests
{
    [Fact(DisplayName = "D-04 new customer trade package completes setup, openings, procurement and sales in one isolated tenant")]
    public async Task D04NewCustomerCompletesTradeOnboardingAndReconcilesOwnerEffects()
    {
        using var factory = CreateFactory();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var initialPassword = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD")
            ?? configuration["Seed:DefaultPassword"]
            ?? throw new InvalidOperationException("Authorized Development authentication settings are unavailable.");
        using var seller = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(seller, "control-plane-worker-acceptance@atlas.com", initialPassword, $"Mission-D1-{Guid.NewGuid():N}-Seller-Abc123!");
        var sellerMfa = await EnrollMfaAsync(seller);
        var suffix = Guid.NewGuid().ToString("N")[..9];
        var customer = await CreateCustomerAsync(seller, "d04-" + suffix);
        var plan = await CreateModulePlanAsync(seller, suffix, "sales", "purchasing", "inventory", "invoicing");
        var tenant = await ProvisionAsync(seller, sellerMfa, "d04-" + suffix, verifyReplay: true);
        var subscription = await CreateSubscriptionAsync(seller, customer.Id, tenant.Id, plan,
            DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30), "d04-subscription-" + suffix);
        Assert.Equal("Active", subscription.Status);

        using var tenantAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await LoginAsync(tenantAdmin, tenant.AdministratorEmail, tenant.TemporaryPassword, $"Mission-D1-{suffix}-Tenant-Abc123!");
        var tenantMfa = await EnrollMfaAsync(tenantAdmin);
        using var contextResponse = await tenantAdmin.GetAsync("/api/v1/session/context");
        Ensure(contextResponse, HttpStatusCode.OK, "The provisioned administrator could not load its tenant context.");
        using var contextDocument = JsonDocument.Parse(await contextResponse.Content.ReadAsStreamAsync());
        var context = contextDocument.RootElement;
        Assert.Equal(tenant.Id, context.GetProperty("tenantId").GetGuid());
        var actor = context.GetProperty("identityId").GetGuid();
        var membership = context.GetProperty("membershipId").GetGuid();
        var entity = context.GetProperty("context").GetProperty("legalEntities")[0].GetProperty("id").GetGuid();
        var branch = context.GetProperty("context").GetProperty("branches")[0].GetProperty("id").GetGuid();
        var tenantId = new TenantId(tenant.Id);
        var entityId = new LegalEntityId(entity);

        using (var currency = await SendAsync(tenantAdmin, HttpMethod.Post,
            $"/api/v1/finbase/legal-entities/{entity:D}/currencies/EGP/enable",
            new EnableCurrencyRequest(AllowSales: true, AllowPurchase: true, AllowPayment: true), tenantMfa,
            $"d04-enable-egp-{suffix}"))
            Ensure(currency, HttpStatusCode.Created, "The tenant administrator could not enable the company base currency through Finance Base.");
        var financeBase = factory.Services.GetRequiredService<FinanceBaseService>();
        var roundingPolicy = await financeBase.CreateRoundingPolicyAsync(tenantId,
            new CreateRoundingPolicyRequest($"d04-rounding-{suffix}", "تقريب قبول D04", $"D04 acceptance rounding {suffix}", RoundingMode.HalfUp, 2, "0.01"),
            Guid.CreateVersion7(), CancellationToken.None);
        await financeBase.UpdatePolicyAsync(tenantId, entityId,
            new UpdateFinancialPolicyRequest(roundingPolicy.Id, 30, false, 0), Guid.CreateVersion7(), CancellationToken.None);

        foreach (var moduleId in new[] { "inventory", "invoicing", "sales", "purchasing" })
        {
            using var request = await SendAsync(tenantAdmin, HttpMethod.Post, $"/api/v1/tenants/{tenant.Id:D}/modules",
                new ModuleInstanceRequest(moduleId, "tenant", null), tenantMfa, $"d04-request-{moduleId}-{suffix}");
            Ensure(request, HttpStatusCode.Created, $"The package grant for {moduleId} could not create its Platform module instance.");
            var requested = await request.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>()
                ?? throw new InvalidOperationException($"The {moduleId} lifecycle response was empty.");
            using var activation = await SendAsync(tenantAdmin, HttpMethod.Post,
                $"/api/v1/tenants/{tenant.Id:D}/modules/{requested.ModuleInstanceId:D}/activate", new { }, tenantMfa,
                $"d04-activate-{moduleId}-{suffix}");
            Ensure(activation, HttpStatusCode.OK, $"The {moduleId} module could not activate through Platform lifecycle.");
            var activated = await activation.Content.ReadFromJsonAsync<ModuleLifecycleCommandResult>()
                ?? throw new InvalidOperationException($"The {moduleId} activation response was empty.");
            if (activated.ModuleStatus == "AwaitingGoLive")
            {
                using var goLive = await SendAsync(tenantAdmin, HttpMethod.Post,
                    $"/api/v1/tenants/{tenant.Id:D}/modules/{requested.ModuleInstanceId:D}/go-live", new { }, tenantMfa,
                    $"d04-golive-{moduleId}-{suffix}");
                Ensure(goLive, HttpStatusCode.OK, $"The {moduleId} module could not complete its supported go-live action.");
            }
        }

        var correlation = Guid.CreateVersion7();
        var directory = factory.Services.GetRequiredService<DirectoryService>();
        var customerParty = await directory.CreateAsync(tenantId, actor, membership,
            new CreatePartyRequest(PartyType.Organization, $"D04 Customer {suffix}", $"D04 Customer {suffix}", null, null,
                $"D04 Customer {suffix}", null, null, null, "EG", "ar-EG", [PartyRoleCode.Customer]),
            correlation, null, false, $"d04-customer-{suffix}", CancellationToken.None);
        var supplierParty = await directory.CreateAsync(tenantId, actor, membership,
            new CreatePartyRequest(PartyType.Organization, $"D04 Supplier {suffix}", $"D04 Supplier {suffix}", null, null,
                $"D04 Supplier {suffix}", null, null, null, "EG", "ar-EG", [PartyRoleCode.Supplier]),
            Guid.CreateVersion7(), null, false, $"d04-supplier-{suffix}", CancellationToken.None);

        var catalog = factory.Services.GetRequiredService<CatalogMasterDataService>();
        var unit = await catalog.CreateUomAsync(tenantId,
            new CreateUomRequest($"D{suffix}".ToUpperInvariant(), "وحدة قبول", "Acceptance unit", UomDimension.Count, false, 0), CancellationToken.None);
        var product = await factory.Services.GetRequiredService<ProductService>().CreateAsync(tenantId, actor, membership,
            new CreateProductRequest($"D04 traded item {suffix}", ProductNature.Goods, $"D04-{suffix}", $"صنف اختبار {suffix}",
                $"D04 item {suffix}", null, null, unit.Id), Guid.CreateVersion7(), null, CancellationToken.None);
        var pricing = factory.Services.GetRequiredService<PricingService>();
        var pricingDate = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var direction in Enum.GetValues<PricingDirection>())
        {
            var list = await pricing.CreateListAsync(tenantId, actor, membership,
                new CreatePriceListRequest(entity, $"d04-{direction.ToString().ToLowerInvariant()}-{suffix}",
                    $"D04 {direction} {suffix}", direction, "EGP", PricingCurrencyPolicy.ExactCurrency, true, pricingDate),
                Guid.CreateVersion7(), CancellationToken.None);
            var version = await pricing.CreateVersionAsync(tenantId, entity, actor, membership, list.Id,
                new CreatePriceVersionRequest(pricingDate, null, list.Version), Guid.CreateVersion7(), CancellationToken.None);
            await pricing.AddEntryAsync(tenantId, entity, actor, membership, list.Id, version.Id,
                new CreatePriceEntryRequest(product.DefaultVariantId, unit.Id, null, null, 0m, null,
                    direction == PricingDirection.Buying ? "125" : "175", pricingDate, null, 0),
                Guid.CreateVersion7(), CancellationToken.None);
            await pricing.ActivateVersionAsync(tenantId, entity, actor, membership, version.Id, Guid.CreateVersion7(), CancellationToken.None);
        }
        var inventory = factory.Services.GetRequiredService<InventoryService>();
        var warehouse = await inventory.CreateWarehouseAsync(tenantId, actor, entity,
            new CreateWarehouseRequest($"D04-{suffix}"[..Math.Min(20, $"D04-{suffix}".Length)], $"D04 warehouse {suffix}", LocationTrackingMode.WarehouseOnly, branch),
            Guid.CreateVersion7(), CancellationToken.None);
        await inventory.SaveProfileAsync(tenantId, actor, entity,
            new CreateInventoryProfileRequest(product.DefaultVariantId, InventoryState.StockTracked, TrackingMode.Quantity,
                ValuationMode.Perpetual, CostingMethod.FIFO, NegativeStockPolicy.Disallow, warehouse.Id, ReservationMode.Enforced),
            Guid.CreateVersion7(), CancellationToken.None);

        var ledger = factory.Services.GetRequiredService<LedgerService>();
        var ledgerSetup = await ledger.InitializeManagedLedgerAsync(tenantId, entityId, new ManagedLedgerSetupRequest(), actor,
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.True(ledgerSetup.Initialized);
        var accounts = await ledger.ListAccountsAsync(tenantId, entityId, CancellationToken.None);
        Guid Account(string code) => accounts.Single(account => account.Code == code).Id;
        var receivableAccount = Account("120000");
        var payableAccount = Account("210000");
        var equityAccount = Account("310000");
        // Product UOM records are effective from creation time; use the next day so the opening and trade documents resolve them.
        var cutoff = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        var openingId = await ledger.CreateOpeningBatchAsync(tenantId, entityId,
            new CreateOpeningBalanceBatchRequest($"d04-opening-{suffix}", $"sha256:d04-{suffix}", "D04-acceptance", cutoff,
            [new(receivableAccount, 1000m, 0m, "EGP", 1000m, 0m, 1m, "120000", "D04-AR"),
             new(payableAccount, 0m, 650m, "EGP", 0m, 650m, 1m, "210000", "D04-AP"),
             new(equityAccount, 0m, 350m, "EGP", 0m, 350m, 1m, "310000", "D04-EQUITY")]), actor, CancellationToken.None);
        var openingPreview = await ledger.PreviewOpeningBatchAsync(tenantId, entityId, openingId, CancellationToken.None);
        Assert.True(openingPreview.Balanced, string.Join("; ", openingPreview.ValidationErrors));
        await ledger.PostOpeningBatchAsync(tenantId, entityId, openingId, actor, Guid.CreateVersion7(), CancellationToken.None);

        var subledger = factory.Services.GetRequiredService<SubledgerService>();
        var configurationId = await ledger.GetActiveConfigurationVersionIdAsync(tenantId, entityId);
        var configurationReference = $"configuration:{configurationId:D}";
        var subledgerBatch = await subledger.CreateOpeningSubledgerBatchAsync(tenantId, membership,
            new CreateOpeningSubledgerBatchCommand(entityId, $"d04-subledger-{suffix}", cutoff, "EGP", configurationReference,
                $"d04-subledger-key-{suffix}", actor, Guid.CreateVersion7()), CancellationToken.None);
        await subledger.AddOpeningSubledgerLinesAsync(tenantId, membership, entityId, subledgerBatch,
            [new("d04-ar", customerParty.Id, SubledgerDirectionContract.Receivable, SubledgerPolarityContract.Debit,
                "D04-OPENING-AR", cutoff, cutoff.AddDays(30), "EGP", "1000", "EGP", "1000", "Receivable", receivableAccount.ToString("D"), configurationReference),
             new("d04-ap", supplierParty.Id, SubledgerDirectionContract.Payable, SubledgerPolarityContract.Credit,
                "D04-OPENING-AP", cutoff, cutoff.AddDays(30), "EGP", "650", "EGP", "650", "Payable", payableAccount.ToString("D"), configurationReference)],
            actor, Guid.CreateVersion7(), CancellationToken.None);
        var openingSubledgerValidation = await subledger.ValidateOpeningSubledgerBatchAsync(tenantId, membership, entityId, subledgerBatch, CancellationToken.None);
        Assert.True(openingSubledgerValidation.IsBalanced, "Opening AR/AP did not reconcile to the Ledger control balances.");
        var openingItems = await subledger.FinalizeOpeningSubledgerBatchAsync(tenantId, membership, entityId, subledgerBatch,
            actor, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal(2, openingItems.OpenItemIds.Count);

        var purchasing = factory.Services.GetRequiredService<PurchasingService>();
        var orderId = await purchasing.CreateAsync(tenantId, actor,
            new CreatePurchaseOrderRequest(entity, branch, supplierParty.Id, "EGP", cutoff, null, false,
                [new PurchaseOrderLineRequest(product.DefaultVariantId, unit.Id, unit.Code, "D04 opening stock purchase", 4m, 125m,
                    "D-04 controlled opening purchase price override")]),
            true, Guid.CreateVersion7(), CancellationToken.None);
        var purchaseOrder = await purchasing.GetAsync(tenantId, entity, orderId, true, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 purchase order could not be read after creation.");
        await purchasing.IssueAsync(tenantId, actor, entity, orderId,
            new PurchaseOrderCommandRequest(purchaseOrder.Version, $"d04-issue-{suffix}"), Guid.CreateVersion7(), CancellationToken.None);
        purchaseOrder = await purchasing.GetAsync(tenantId, entity, orderId, true, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 issued purchase order could not be read.");
        var purchaseLine = Assert.Single(purchaseOrder.Lines);
        var receipt = await purchasing.ReceiveAsync(tenantId, actor, entity, orderId,
            new ReceivePurchaseOrderRequest(entity, purchaseOrder.Version, $"d04-receipt-{suffix}", cutoff, cutoff,
                [new PurchaseReceiptLineRequest(purchaseLine.Id, product.DefaultVariantId, warehouse.Id, null, unit.Id, 4m)]),
            Guid.CreateVersion7(), CancellationToken.None);
        Assert.NotEmpty(receipt.ReceiptIds);

        var sales = factory.Services.GetRequiredService<SalesService>();
        var salesOrderId = await sales.CreateOrderAsync(tenantId, actor,
            new CreateOrderRequest(entity, branch, customerParty.Id, "EGP", cutoff, null,
                [new QuotationLineRequest(product.DefaultVariantId, unit.Id, "D04 customer sale", 2m, 175m, UomCode: unit.Code)],
                WarehouseId: warehouse.Id), CancellationToken.None);
        var salesOrder = await sales.GetOrderAsync(tenantId, entity, salesOrderId, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 sales order could not be read after creation.");
        await sales.ConfirmOrderAsync(tenantId, actor, entity, salesOrderId,
            new OrderCommandRequest(salesOrder.Version, $"d04-confirm-{suffix}"), false, CancellationToken.None);
        salesOrder = await sales.GetOrderAsync(tenantId, entity, salesOrderId, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 confirmed sales order could not be read.");
        var salesLine = Assert.Single(salesOrder.Lines);
        await sales.FulfillOrderAsync(tenantId, actor, entity, salesOrderId,
            new FulfillOrderRequest(salesOrder.Version, $"d04-fulfill-{suffix}", [new FulfillOrderLineRequest(salesLine.Id, 2m, warehouse.Id)]),
            CancellationToken.None);
        salesOrder = await sales.GetOrderAsync(tenantId, entity, salesOrderId, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 fulfilled sales order could not be read.");
        var saleInvoice = await sales.ConvertOrderToInvoiceAsync(tenantId, actor, membership, entity, salesOrderId,
            new OrderCommandRequest(salesOrder.Version, $"d04-sales-invoice-{suffix}"), CancellationToken.None);
        var invoicing = factory.Services.GetRequiredService<InvoicingService>();
        var saleDraft = await invoicing.GetDraftAsync(tenantId, entity, saleInvoice.InvoiceId, CancellationToken.None);
        var salePreview = await invoicing.PreviewAsync(tenantId, entity, saleInvoice.InvoiceId, CancellationToken.None);
        Assert.True(salePreview.ReadyToFinalize, string.Join("; ", salePreview.Blockers.Select(blocker => blocker.Code)));
        var finalizedSale = await invoicing.FinalizeAsync(tenantId, actor, membership, saleInvoice.InvoiceId, entity,
            new InvoiceFinalizationRequest(saleDraft.Version, $"d04-finalize-sales-{suffix}"), Guid.CreateVersion7(), CancellationToken.None);

        purchaseOrder = await purchasing.GetAsync(tenantId, entity, orderId, true, CancellationToken.None)
            ?? throw new InvalidOperationException("D-04 purchase order could not be read before supplier invoicing.");
        var supplierInvoiceId = await purchasing.CreateSupplierInvoiceAsync(tenantId, actor, membership, entity, orderId,
            new CreateSupplierInvoiceRequest(purchaseOrder.Version, $"d04-vendor-invoice-{suffix}", cutoff, cutoff, cutoff,
                $"D04-{suffix}", [new PurchaseInvoiceLineRequest(purchaseLine.Id, 4m)]), Guid.CreateVersion7(), CancellationToken.None);
        var supplierDraft = await invoicing.GetDraftAsync(tenantId, entity, supplierInvoiceId, CancellationToken.None);
        var supplierPreview = await invoicing.PreviewAsync(tenantId, entity, supplierInvoiceId, CancellationToken.None);
        Assert.True(supplierPreview.ReadyToFinalize, string.Join("; ", supplierPreview.Blockers.Select(blocker => blocker.Code)));
        var finalizedSupplier = await invoicing.FinalizeAsync(tenantId, actor, membership, supplierInvoiceId, entity,
            new InvoiceFinalizationRequest(supplierDraft.Version, $"d04-finalize-vendor-{suffix}"), Guid.CreateVersion7(), CancellationToken.None);

        var finalAccounts = await ledger.GetControlBalanceAsync(tenantId, entityId, "Receivable", configurationId, cutoff);
        var finalPayables = await ledger.GetControlBalanceAsync(tenantId, entityId, "Payable", configurationId, cutoff);
        Assert.True(finalAccounts.SignedBaseBalance > 1000m, "Customer invoice did not increase the receivable control balance.");
        Assert.True(Math.Abs(finalPayables.SignedBaseBalance) > 650m, "Supplier invoice did not increase the payable control balance.");
        var valuation = await inventory.GetValuationAsync(tenant.Id,
            new Todir.Inventory.Contracts.InventoryValuationQuery(entity, product.DefaultVariantId, cutoff), CancellationToken.None);
        Assert.NotNull(valuation);
        Assert.Equal(2m, valuation.Quantity);
        Assert.True(valuation.CarryingValue > 0m);
        var arItems = await subledger.ListOpenItemsAsync(tenantId,
            new OpenItemListQuery(entityId, customerParty.Id, SubledgerDirectionContract.Receivable, false, 50, null, CurrencyCode: "EGP"), CancellationToken.None);
        var apItems = await subledger.ListOpenItemsAsync(tenantId,
            new OpenItemListQuery(entityId, supplierParty.Id, SubledgerDirectionContract.Payable, false, 50, null, CurrencyCode: "EGP"), CancellationToken.None);
        Assert.Contains(arItems.Items, item => item.SourceType == "Invoice" &&
            item.SourceReference == saleInvoice.InvoiceId.ToString("D") && item.SourceDisplayNumber == finalizedSale.DocumentNumber);
        Assert.Contains(apItems.Items, item => item.SourceType == "Bill" &&
            item.SourceReference == supplierInvoiceId.ToString("D") && item.SourceDisplayNumber == finalizedSupplier.DocumentNumber);
        Assert.NotNull(purchaseOrder.DocumentNumber);
        Assert.False(string.IsNullOrWhiteSpace(salesOrder.Number));

        using var readinessResponse = await seller.GetAsync($"/api/v1/admin/tenants/{tenant.Id:D}/setup-readiness");
        Ensure(readinessResponse, HttpStatusCode.OK, "The Control Plane could not read persisted owner setup after onboarding.");
        using var readinessDocument = JsonDocument.Parse(await readinessResponse.Content.ReadAsStreamAsync());
        var ownerRows = readinessDocument.RootElement.GetProperty("setupReadiness").GetProperty("byLegalEntity")[0]
            .GetProperty("owners").EnumerateArray().ToDictionary(item => item.GetProperty("owner").GetString()!, StringComparer.Ordinal);
        foreach (var owner in new[] { "ledger", "finbase", "directory", "catalog", "inventory" })
        {
            Assert.Equal("RequiredComplete", ownerRows[owner].GetProperty("status").GetString());
            Assert.True(ownerRows[owner].GetProperty("configuredRecordCount").GetInt32() > 0);
            Assert.Empty(ownerRows[owner].GetProperty("missing").EnumerateArray());
        }
        Assert.Equal("Optional", ownerRows["banking"].GetProperty("status").GetString());

        Assert.Empty(await inventory.ListWarehousesAsync(tenantId, Guid.CreateVersion7(), CancellationToken.None));
        var ownerAccess = await factory.Services.GetRequiredService<Core.Modules.IModuleLifecycleEnforcer>()
            .EvaluateAccessAsync(tenantId, "sales", entity, isMutation: false);
        Assert.True(ownerAccess.Allowed, ownerAccess.DeniedReason);
    }
}
