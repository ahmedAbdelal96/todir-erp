using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Modules.Support.Repositories;
using Shared.Contracts.Support;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CrossOwnerAcceptanceTests
{
    [Fact(DisplayName = "Sales fulfillment converts to an owner-linked invoice without duplicating inventory effects")]
    public async Task SalesFulfillmentConvertsToLinkedInvoice()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(client, "admin@atlas.com");
        var facts = await ReadStockFactsAsync(adminConnection, "atlas-trading");
        var stock = await ReadSaleStockFixtureAsync(adminConnection, facts.EntityId);
        var created = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders", new
        {
            LegalEntityId = facts.EntityId,
            PartyId = facts.CustomerPartyId,
            CurrencyCode = "EGP",
            OrderDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Lines = new[] { new { ProductVariantId = stock.ProductVariantId, UnitOfMeasureId = stock.UomId, Description = "P4 fulfillment invoice acceptance", Quantity = 1m, UnitPrice = 1m, DiscountAmount = 0m, UomCode = stock.UomCode } },
            WarehouseId = stock.WarehouseId
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var orderId = await created.Content.ReadFromJsonAsync<Guid>();
        var order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var lineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var confirmed = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/confirm", new
        {
            Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"p4-sales-confirm-{Guid.CreateVersion7():N}"
        });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var fulfilled = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/fulfill", new
        {
            Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"p4-sales-fulfill-{Guid.CreateVersion7():N}",
            Lines = new[] { new { OrderLineId = lineId, Quantity = 1m, WarehouseId = stock.WarehouseId } }
        });
        Assert.Equal(HttpStatusCode.OK, fulfilled.StatusCode);
        order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var invoice = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/create-invoice", new
        {
            Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"p4-sales-invoice-{Guid.CreateVersion7():N}"
        });
        var invoiceBody = await invoice.Content.ReadAsStringAsync();
        Assert.True(invoice.StatusCode == HttpStatusCode.OK, $"Sales fulfillment-to-invoice conversion failed: {invoiceBody}");
        using var result = JsonDocument.Parse(invoiceBody);
        var invoiceId = result.RootElement.GetProperty("invoiceId").GetGuid();
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_sales.sales_conversion_link where tenant_id=$1 and legal_entity_id=$2 and source_type='SalesOrder' and source_id=$3 and target_module='invoicing' and target_type='Invoice' and target_id=$4 and purpose='OrderInvoice'",
            facts.TenantId, facts.EntityId, orderId, invoiceId));
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3 and source_module='sales' and source_document_id=$4",
            facts.TenantId, facts.EntityId, invoiceId, orderId));
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='sales' and source_document_id=$3 and operation_type='Issue' and status='Confirmed'",
            facts.TenantId, facts.EntityId, orderId));
        Assert.Equal("Invoiced", (await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}")).GetProperty("invoicingState").GetString());
    }

    [Fact(DisplayName = "T27 partial sales fulfillment and physical return reconcile source quantity exactly once")]
    public async Task T27PartialSalesFulfillmentAndReturnPreserveStockAndRemainingOrder()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(client, "admin@atlas.com");
        var facts = await ReadStockFactsAsync(adminConnection, "atlas-trading");
        var stock = await ReadSaleStockFixtureAsync(adminConnection, facts.EntityId);
        var created = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders", new
        {
            LegalEntityId = facts.EntityId,
            PartyId = facts.CustomerPartyId,
            CurrencyCode = "EGP",
            OrderDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Lines = new[] { new { ProductVariantId = stock.ProductVariantId, UnitOfMeasureId = stock.UomId, Description = "T27 partial fulfillment", Quantity = 2m, UnitPrice = 50m, DiscountAmount = 0m, UomCode = stock.UomCode } },
            WarehouseId = stock.WarehouseId
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var orderId = await created.Content.ReadFromJsonAsync<Guid>();
        var order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var orderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var confirmed = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/confirm", new
        {
            Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-confirm-{Guid.CreateVersion7():N}"
        });
        var confirmationBody = await confirmed.Content.ReadAsStringAsync();
        Assert.True(confirmed.StatusCode == HttpStatusCode.OK, $"Sales order confirmation failed: {confirmationBody}");
        order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var beforeFulfillment = await ScalarAsync<decimal>(adminConnection,
            "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4",
            facts.TenantId, facts.EntityId, stock.ProductVariantId, stock.WarehouseId);
        var fulfilled = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/fulfill", new
        {
            Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-fulfill-{Guid.CreateVersion7():N}",
            Lines = new[] { new { OrderLineId = orderLineId, Quantity = 1m, WarehouseId = stock.WarehouseId } }
        });
        Assert.Equal(HttpStatusCode.OK, fulfilled.StatusCode);
        var afterFulfillment = await ScalarAsync<decimal>(adminConnection,
            "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4",
            facts.TenantId, facts.EntityId, stock.ProductVariantId, stock.WarehouseId);
        Assert.Equal(beforeFulfillment - 1m, afterFulfillment);
        Assert.Equal(1m, await ScalarAsync<decimal>(adminConnection,
            "select fulfilled_quantity from business_sales.sales_order_line where tenant_id=$1 and id=$2", facts.TenantId, orderLineId));

        var returnCreated = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/returns", new
        {
            LegalEntityId = facts.EntityId,
            PartyId = facts.CustomerPartyId,
            SourceDocumentId = orderId,
            SourceDocumentType = "SalesOrder",
            Reason = "T27 partial physical return",
            Lines = new[] { new { SourceLineId = orderLineId, ProductVariantId = stock.ProductVariantId, Quantity = 1m, Description = "Returned quantity", UnitOfMeasureId = stock.UomId, WarehouseId = stock.WarehouseId, LocationId = stock.LocationId, StockStatus = "Available" } }
        });
        Assert.Equal(HttpStatusCode.Created, returnCreated.StatusCode);
        var returnId = (await returnCreated.Content.ReadFromJsonAsync<Guid>());
        var returnView = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/returns/{returnId:D}");
        var approval = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/returns/{returnId:D}/approve", new
        {
            Version = returnView.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-approve-{Guid.CreateVersion7():N}"
        });
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
        returnView = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/returns/{returnId:D}");
        var executed = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{facts.EntityId:D}/returns/{returnId:D}/execute", new
        {
            Version = returnView.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-execute-{Guid.CreateVersion7():N}"
        });
        var executedBody = await executed.Content.ReadAsStringAsync();
        var executionFailure = executed.StatusCode == HttpStatusCode.OK ? "none" : await ScalarAsync<string>(adminConnection,
            "select coalesce(failure_code,'unknown') from business_sales.sales_return_request where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            facts.TenantId, facts.EntityId, returnId);
        Assert.True(executed.StatusCode == HttpStatusCode.OK, $"{executedBody}; owner failure={executionFailure}");
        using var resultDocument = JsonDocument.Parse(executedBody);
        var result = resultDocument.RootElement;
        Assert.Equal("Executed", result.GetProperty("state").GetString());
        Assert.NotEqual(Guid.Empty, result.GetProperty("inventoryReceiptId").GetGuid());
        var afterReturn = await ScalarAsync<decimal>(adminConnection,
            "select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4",
            facts.TenantId, facts.EntityId, stock.ProductVariantId, stock.WarehouseId);
        Assert.Equal(afterFulfillment + 1m, afterReturn);
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='sales' and source_document_id=$3 and operation_type='Return' and status='Confirmed'",
            facts.TenantId, facts.EntityId, returnId));
        Assert.Equal(0m, await ScalarAsync<decimal>(adminConnection,
            "select fulfilled_quantity-coalesce((select sum(l.quantity) from business_sales.sales_return_request_line l join business_sales.sales_return_request r on r.tenant_id=l.tenant_id and r.id=l.return_id where r.source_document_id=$1 and l.source_line_id=$2 and r.state not in ('Rejected','Cancelled')),0) from business_sales.sales_order_line where id=$2",
            orderId, orderLineId));

        order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var finalFulfillment = await SendAsync(client, HttpMethod.Post,
            $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/fulfill", new
            {
                Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-final-fulfill-{Guid.CreateVersion7():N}",
                Lines = new[] { new { OrderLineId = orderLineId, Quantity = 1m, WarehouseId = stock.WarehouseId } }
            });
        Assert.Equal(HttpStatusCode.OK, finalFulfillment.StatusCode);
        order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}");
        var invoiceResponse = await SendAsync(client, HttpMethod.Post,
            $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}/create-invoice", new
            {
                Version = order.GetProperty("version").GetInt64(), IdempotencyKey = $"t27-order-invoice-{Guid.CreateVersion7():N}"
            });
        var invoiceBody = await invoiceResponse.Content.ReadAsStringAsync();
        Assert.True(invoiceResponse.StatusCode == HttpStatusCode.OK, $"Sales fulfillment-to-invoice conversion failed: {invoiceBody}");
        using var invoiceResult = JsonDocument.Parse(invoiceBody);
        var invoiceId = invoiceResult.RootElement.GetProperty("invoiceId").GetGuid();
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_sales.sales_conversion_link where tenant_id=$1 and legal_entity_id=$2 and source_type='SalesOrder' and source_id=$3 and target_module='invoicing' and target_type='Invoice' and target_id=$4 and purpose='OrderInvoice'",
            facts.TenantId, facts.EntityId, orderId, invoiceId));
        Assert.Equal(1L, await ScalarAsync<long>(adminConnection,
            "select count(*) from business_invoicing.invoice where tenant_id=$1 and legal_entity_id=$2 and id=$3 and source_module='sales' and source_document_id=$4",
            facts.TenantId, facts.EntityId, invoiceId, orderId));
        Assert.Equal("Invoiced", (await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/sales/legal-entities/{facts.EntityId:D}/orders/{orderId:D}")).GetProperty("invoicingState").GetString());
    }

    [Fact]
    public async Task SalesAndPaymentsRecoverAfterOwnerCommitBeforeSupportCompletion()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        var interceptor = new FailOnceCompletionInterceptor();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection).UseSetting("TODIR_RABBITMQ_HOST", string.Empty).ConfigureServices(services => services.AddSingleton<ISupportHandoffCompletionInterceptor>(interceptor)));
        using var deltaAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var deltaSales = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var atlasAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(deltaAdmin, "admin@delta.com"); await LoginAsync(deltaSales, "sales@delta.com"); await LoginAsync(atlasAdmin, "admin@atlas.com");
        var facts = await ReadStockFactsAsync(adminConnection, "atlas-trading");
        var source = await CreateFulfilledOrderAsync(atlasAdmin, atlasAdmin, adminConnection, facts.EntityId, facts.CustomerPartyId, "atlas-trading");
        var salesCase = await CreateCaseAsync(atlasAdmin, facts.EntityId, facts.CustomerPartyId, "Sales recovery");
        var salesKey = $"support-sales-recovery-{Guid.CreateVersion7():N}";
        var salesContext = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, SourceDocumentId = source.OrderId, SourceDocumentType = "SalesOrder", Reason = "Sales recovery", IdempotencyKey = salesKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = source.ProductVariantId, Quantity = 1m, Description = "Recovered return", UnitOfMeasureId = source.UomId, WarehouseId = (Guid?)null, LocationId = (Guid?)null, StockStatus = "Available" } } };
        var salesHandoff = await CreateHandoffAsync(atlasAdmin, salesCase, "returns", "SalesReturn", salesContext, salesKey);
        var firstSales = await SendAsync(atlasAdmin, HttpMethod.Post, $"/api/v1/support/handoffs/{salesHandoff:D}/execute", new { }); Assert.Equal(HttpStatusCode.BadRequest, firstSales.StatusCode);
        var salesReturnId = await ScalarAsync<Guid>(adminConnection, "select id from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{salesHandoff:D}");
        Assert.Equal(1, await ScalarAsync<int>(adminConnection, "select count(*) from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{salesHandoff:D}"));
        var recoveredSales = await ExecuteHandoffAsync(atlasAdmin, salesHandoff); Assert.Equal(salesReturnId, recoveredSales.GetProperty("linkedObjectId").GetGuid());
        Assert.Equal(0m, await ScalarAsync<decimal>(adminConnection, "select l.fulfilled_quantity-coalesce((select sum(rl.quantity) from business_sales.sales_return_request_line rl join business_sales.sales_return_request rr on rr.id=rl.return_id where rr.source_document_id=$1 and rl.source_line_id=$2 and rr.state not in ('Rejected','Cancelled')),0) from business_sales.sales_order_line l where l.id=$2", source.OrderId, source.LineId));

        interceptor.Reset();
        var payment = await ReadPaymentAsync(adminConnection);
        var paymentsCase = await CreateCaseAsync(atlasAdmin, payment.EntityId, payment.PartyId, "Payments recovery");
        var paymentKey = $"support-payment-recovery-{Guid.CreateVersion7():N}";
        var paymentContext = new { LegalEntityId = payment.EntityId, CustomerPartyId = payment.PartyId, OriginalPaymentId = payment.PaymentId, PaymentAccountId = payment.AccountId, Amount = "1", ReasonCode = "CustomerRequest", RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), IdempotencyKey = paymentKey };
        var paymentHandoff = await CreateHandoffAsync(atlasAdmin, paymentsCase, "refunds", "RefundReview", paymentContext, paymentKey);
        var firstPayment = await SendAsync(atlasAdmin, HttpMethod.Post, $"/api/v1/support/handoffs/{paymentHandoff:D}/execute", new { }); Assert.Equal(HttpStatusCode.BadRequest, firstPayment.StatusCode);
        var reviewId = await ScalarAsync<Guid>(adminConnection, "select id from finance_payments.payment_refund_review where tenant_id=(select id from platform.tenant where slug='atlas-trading') and support_external_reference=$1", $"support-handoff:{paymentHandoff:D}");
        Assert.Equal(0, await ScalarAsync<int>(adminConnection, "select count(*) from finance_payments.payment_refund where tenant_id=(select id from platform.tenant where slug='atlas-trading') and original_payment_id=$1", payment.PaymentId));
        var recoveredPayment = await ExecuteHandoffAsync(atlasAdmin, paymentHandoff); Assert.Equal(reviewId, recoveredPayment.GetProperty("linkedObjectId").GetGuid()); Assert.Equal(1, await ScalarAsync<int>(adminConnection, "select count(*) from finance_payments.payment_refund_review where tenant_id=(select id from platform.tenant where slug='atlas-trading') and support_external_reference=$1", $"support-handoff:{paymentHandoff:D}"));
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Rejected")]
    public async Task DelayedOwnerFailureDoesNotReopenTerminalHandoff(string terminalState)
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        var interceptor = new BlockingFailureInterceptor();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection).UseSetting("TODIR_RABBITMQ_HOST", string.Empty).ConfigureServices(services => services.AddSingleton<ISupportHandoffCompletionInterceptor>(interceptor)));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(client, "admin@delta.com");
        var facts = await ReadBasicFactsAsync(adminConnection);
        var supportCase = await CreateCaseAsync(client, facts.EntityId, facts.CustomerPartyId, $"{terminalState} race");
        var key = $"support-terminal-{terminalState.ToLowerInvariant()}-{Guid.CreateVersion7():N}";
        var context = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, DisplayName = $"{terminalState} race", Email = $"{terminalState.ToLowerInvariant()}-{Guid.CreateVersion7():N}@example.com", Phone = "+201000000003", Reason = "Terminal race", IdempotencyKey = key };
        var handoff = await CreateHandoffAsync(client, supportCase, "crm", "CommercialReferral", context, key);
        var execution = SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoff:D}/execute", new { });
        await interceptor.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var transition = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoff:D}/status", new { State = terminalState, LinkedObjectType = (string?)null, LinkedObjectId = (Guid?)null });
        Assert.Equal(HttpStatusCode.OK, transition.StatusCode);
        interceptor.Release.TrySetResult();
        var failedExecution = await execution;
        Assert.Equal(HttpStatusCode.BadRequest, failedExecution.StatusCode);
        Assert.Equal(terminalState, await ScalarAsync<string>(adminConnection, "select state from business_support.support_handoff where id=$1", handoff));
    }

    [Fact]
    public async Task SupportHandoffRecoversAfterOwnerCommitBeforeSupportCompletion()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        var interceptor = new FailOnceCompletionInterceptor();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureServices(services => services.AddSingleton<ISupportHandoffCompletionInterceptor>(interceptor)));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(client, "admin@delta.com");
        var facts = await ReadBasicFactsAsync(adminConnection);
        var supportCase = await CreateCaseAsync(client, facts.EntityId, facts.CustomerPartyId, "Recovery referral");
        var key = $"support-recovery-{Guid.CreateVersion7():N}";
        var context = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, DisplayName = "Recovery referral", Email = $"recovery-{Guid.CreateVersion7():N}@example.com", Phone = "+201000000001", Reason = "Recovery", IdempotencyKey = key };
        var handoff = await CreateHandoffAsync(client, supportCase, "crm", "CommercialReferral", context, key);
        var conflictingCreate = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{supportCase:D}/handoffs", new { TargetCapability = "crm", RequestType = "CommercialReferral", ContextJson = JsonSerializer.Serialize(context with { DisplayName = "Conflicting referral" }), IdempotencyKey = key });
        Assert.Contains(conflictingCreate.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Conflict });
        var first = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoff:D}/execute", new { });
        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal("Requested", await ScalarAsync<string>(adminConnection, "select state from business_support.support_handoff where id=$1", handoff));
        var leadId = await ScalarAsync<Guid>(adminConnection, "select lead_id from business_crm.lead_external_ref where tenant_id=$1 and source='api' and external_id=$2", facts.TenantId, $"support-handoff:{handoff:D}");
        var recovered = await ExecuteHandoffAsync(client, handoff);
        Assert.Equal("Completed", recovered.GetProperty("state").GetString());
        Assert.Equal(leadId, recovered.GetProperty("linkedObjectId").GetGuid());
        Assert.Equal(1, await ScalarAsync<int>(adminConnection, "select count(*) from business_crm.lead_external_ref where tenant_id=$1 and source='api' and external_id=$2", facts.TenantId, $"support-handoff:{handoff:D}"));
    }

    [Fact]
    public async Task SupportOwnerHandoffsCreateOnlyAuthoritativeSalesPaymentsAndCrmObjects()
    {
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var sales = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var atlasAdmin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await LoginAsync(admin, "admin@delta.com");
        await LoginAsync(sales, "sales@delta.com");
        await LoginAsync(atlasAdmin, "admin@atlas.com");
        var facts = await ReadFactsAsync(adminConnection);
        var source = await CreateFulfilledOrderAsync(admin, sales, adminConnection, facts.EntityId, facts.CustomerPartyId);

        var salesCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Return request");
        var salesKey = $"support-sales-{Guid.CreateVersion7():N}";
        var salesContext = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, SourceDocumentId = source.OrderId, SourceDocumentType = "SalesOrder", Reason = "Customer return review", IdempotencyKey = salesKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = source.ProductVariantId, Quantity = 1m, Description = "Returned item", UnitOfMeasureId = source.UomId, WarehouseId = (Guid?)null, LocationId = (Guid?)null, StockStatus = "Available" } } };
        var salesHandoff = await CreateHandoffAsync(admin, salesCase, "returns", "SalesReturn", salesContext, salesKey);
        var invalidSalesCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Invalid return source");
        var invalidSalesKey = $"support-sales-invalid-{Guid.CreateVersion7():N}";
        var invalidSalesContext = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, SourceDocumentId = source.OrderId, SourceDocumentType = "SalesOrder", Reason = "Invalid source", IdempotencyKey = invalidSalesKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = Guid.NewGuid(), Quantity = 1m, Description = "Wrong product", UnitOfMeasureId = source.UomId, StockStatus = "Available" } } };
        var invalidSalesHandoff = await CreateHandoffAsync(admin, invalidSalesCase, "returns", "SalesReturn", invalidSalesContext, invalidSalesKey);
        await AssertRejectedHandoffAsync(admin, invalidSalesHandoff, "sales.return_source_mismatch");
        Assert.Equal(0, await ScalarAsync<int>(adminConnection, "select count(*) from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{invalidSalesHandoff:D}"));
        var fabricatedCompletion = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/handoffs/{invalidSalesHandoff:D}/status", new { State = "Completed", LinkedObjectType = "SalesReturn", LinkedObjectId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, fabricatedCompletion.StatusCode);
        var wrongUomCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Wrong return UOM");
        var wrongUomKey = $"support-sales-uom-{Guid.CreateVersion7():N}";
        var wrongUom = await CreateHandoffAsync(admin, wrongUomCase, "returns", "SalesReturn", salesContext with { IdempotencyKey = wrongUomKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = source.ProductVariantId, Quantity = 1m, Description = "Wrong UOM", UnitOfMeasureId = Guid.NewGuid(), WarehouseId = (Guid?)null, LocationId = (Guid?)null, StockStatus = "Available" } } }, wrongUomKey);
        await AssertRejectedHandoffAsync(admin, wrongUom, "sales.return_source_mismatch");
        var excessiveCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Excessive return");
        var excessiveKey = $"support-sales-excess-{Guid.CreateVersion7():N}";
        var excessive = await CreateHandoffAsync(admin, excessiveCase, "returns", "SalesReturn", salesContext with { IdempotencyKey = excessiveKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = source.ProductVariantId, Quantity = 2m, Description = "Excessive", UnitOfMeasureId = source.UomId, WarehouseId = (Guid?)null, LocationId = (Guid?)null, StockStatus = "Available" } } }, excessiveKey);
        await AssertRejectedHandoffAsync(admin, excessive, "sales.return_quantity_exceeded");
        var salesResult = (await Task.WhenAll(ExecuteHandoffAsync(admin, salesHandoff), ExecuteHandoffAsync(admin, salesHandoff)))[0];
        Assert.Equal("Completed", salesResult.GetProperty("state").GetString());
        Assert.Equal("SalesReturn", salesResult.GetProperty("linkedObjectType").GetString());
        var returnId = salesResult.GetProperty("linkedObjectId").GetGuid();
        Assert.All(await Task.WhenAll(ExecuteHandoffAsync(admin, salesHandoff), ExecuteHandoffAsync(admin, salesHandoff)), result => Assert.Equal(returnId, result.GetProperty("linkedObjectId").GetGuid()));
        Assert.Equal(returnId, await ScalarAsync<Guid>(adminConnection, "select id from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{salesHandoff:D}"));

        var payment = await ReadPaymentAsync(adminConnection);
        var paymentsCase = await CreateCaseAsync(atlasAdmin, payment.EntityId, payment.PartyId, "Refund review");
        var paymentKey = $"support-payment-{Guid.CreateVersion7():N}";
        var paymentContext = new { LegalEntityId = payment.EntityId, CustomerPartyId = payment.PartyId, OriginalPaymentId = payment.PaymentId, PaymentAccountId = payment.AccountId, Amount = "1", ReasonCode = "CustomerRequest", RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), IdempotencyKey = paymentKey };
        var paymentHandoff = await CreateHandoffAsync(atlasAdmin, paymentsCase, "refunds", "RefundReview", paymentContext, paymentKey);
        var paymentResult = (await Task.WhenAll(ExecuteHandoffAsync(atlasAdmin, paymentHandoff), ExecuteHandoffAsync(atlasAdmin, paymentHandoff)))[0];
        Assert.Equal("RefundReview", paymentResult.GetProperty("linkedObjectType").GetString());
        var reviewId = paymentResult.GetProperty("linkedObjectId").GetGuid();
        Assert.Equal(reviewId, (await ExecuteHandoffAsync(atlasAdmin, paymentHandoff)).GetProperty("linkedObjectId").GetGuid());
        Assert.Equal("Requested", await ScalarAsync<string>(adminConnection, "select state from finance_payments.payment_refund_review where tenant_id=(select id from platform.tenant where slug='atlas-trading') and id=$1", reviewId));
        Assert.Equal(0, await ScalarAsync<int>(adminConnection, "select count(*) from finance_payments.payment_refund where tenant_id=(select id from platform.tenant where slug='atlas-trading') and original_payment_id=$1", payment.PaymentId));

        var crmCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Commercial referral");
        var crmKey = $"support-crm-{Guid.CreateVersion7():N}";
        var crmContext = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, DisplayName = "Support referral", Email = "referral@example.com", Phone = "+201000000000", Reason = "Customer requested sales contact", IdempotencyKey = crmKey };
        var crmHandoff = await CreateHandoffAsync(admin, crmCase, "crm", "CommercialReferral", crmContext, crmKey);
        var crmResults = await Task.WhenAll(ExecuteHandoffAsync(admin, crmHandoff), ExecuteHandoffAsync(admin, crmHandoff));
        var crmResult = crmResults[0];
        Assert.Equal("Lead", crmResult.GetProperty("linkedObjectType").GetString());
        var leadId = crmResult.GetProperty("linkedObjectId").GetGuid();
        Assert.All(crmResults, result => Assert.Equal(leadId, result.GetProperty("linkedObjectId").GetGuid()));
        Assert.Equal(leadId, (await ExecuteHandoffAsync(admin, crmHandoff)).GetProperty("linkedObjectId").GetGuid());
        Assert.Equal(1, await ScalarAsync<int>(adminConnection, "select count(*) from business_crm.lead where tenant_id=$1 and id=$2 and legal_entity_id=$3 and source='Support'", facts.TenantId, leadId, facts.EntityId));

        var tampered = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Tampered context");
        var badContext = new { LegalEntityId = Guid.NewGuid(), CustomerPartyId = facts.CustomerPartyId, DisplayName = "Invalid", Reason = "Invalid", IdempotencyKey = $"bad-{Guid.CreateVersion7():N}" };
        var badHandoff = await CreateHandoffAsync(admin, tampered, "crm", "CommercialReferral", badContext, $"bad-{Guid.CreateVersion7():N}");
        await AssertRejectedHandoffAsync(admin, badHandoff, "support.handoff_context_scope_invalid");
        var duplicate = await CreateHandoffAsync(admin, crmCase, "crm", "CommercialReferral", crmContext, crmKey);
        Assert.Equal(crmHandoff, duplicate);
        var ambiguousCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Ambiguous context");
        var ambiguousKey = $"support-crm-ambiguous-{Guid.CreateVersion7():N}";
        var ambiguous = await CreateRawHandoffAsync(admin, ambiguousCase, "crm", "CommercialReferral", $"{{\"legalEntityId\":\"{facts.EntityId:D}\",\"LegalEntityId\":\"{Guid.NewGuid():D}\",\"customerPartyId\":\"{facts.CustomerPartyId:D}\",\"displayName\":\"Ambiguous\",\"email\":\"ambiguous@example.com\",\"phone\":\"+201000000002\",\"reason\":\"Ambiguous\"}}", ambiguousKey);
        await AssertRejectedHandoffAsync(admin, ambiguous, "support.handoff_context_ambiguous");
    }

    private static async Task<Guid> CreateCaseAsync(HttpClient client, Guid entity, Guid party, string subject)
    { var response = await SendAsync(client, HttpMethod.Post, "/api/v1/support/cases", new { LegalEntityId = entity, CustomerPartyId = party, Subject = subject, Description = subject, Channel = "Manual", Priority = "Normal", Severity = "Normal" }, ("Idempotency-Key", $"case-{Guid.CreateVersion7():N}")); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid(); }
    private static async Task<Guid> CreateHandoffAsync(HttpClient client, Guid caseId, string target, string type, object context, string key)
    { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/handoffs", new { TargetCapability = target, RequestType = type, ContextJson = JsonSerializer.Serialize(context), IdempotencyKey = key }); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); }
    private static async Task<Guid> CreateRawHandoffAsync(HttpClient client, Guid caseId, string target, string type, string contextJson, string key)
    { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/handoffs", new { TargetCapability = target, RequestType = type, ContextJson = contextJson, IdempotencyKey = key }); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); }
    private static async Task AssertRejectedHandoffAsync(HttpClient client, Guid handoffId, string code)
    { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId:D}/execute", new { }); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); var body = await response.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(code, body.GetProperty("code").GetString()); }
    private static async Task<JsonElement> ExecuteHandoffAsync(HttpClient client, Guid handoffId) { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId:D}/execute", new { }); Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync()); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body, params (string Name, string Value)[] headers) { var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); foreach (var header in headers) request.Headers.Add(header.Name, header.Value); return await client.SendAsync(request); }
    private static async Task LoginAsync(HttpClient client, string email) { var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? "TodirDev2026!" }) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); var response = await client.SendAsync(request); Assert.Equal(HttpStatusCode.OK, response.StatusCode); }
    private static async Task<T> ScalarAsync<T>(string connectionString, string sql, params object[] values) { await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync(); await using var command = new NpgsqlCommand(sql, connection); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); var value = await command.ExecuteScalarAsync(); return (T)Convert.ChangeType(value!, typeof(T), System.Globalization.CultureInfo.InvariantCulture); }
    private static Task<(Guid TenantId, Guid EntityId, Guid CustomerPartyId)> ReadFactsAsync(string cs) => ReadStockFactsAsync(cs, "delta-supplies");
    private static async Task<(Guid TenantId, Guid EntityId, Guid CustomerPartyId)> ReadStockFactsAsync(string cs, string tenantSlug) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"select t.id,le.id,p.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id join foundation_directory.party_role role on role.tenant_id=p.tenant_id and role.party_id=p.id and role.role_code='Customer' and role.status='Active' where t.slug='{tenantSlug}' and (exists (select 1 from business_inventory.stock_balance sb where sb.tenant_id=t.id and sb.legal_entity_id=le.id and sb.on_hand_base_quantity-sb.reserved_base_quantity>0) or exists (select 1 from business_sales.sales_order so join business_sales.sales_order_line sl on sl.tenant_id=so.tenant_id and sl.order_id=so.id where so.tenant_id=t.id and so.legal_entity_id=le.id and sl.fulfilled_quantity>coalesce((select sum(rl.quantity) from business_sales.sales_return_request_line rl join business_sales.sales_return_request rr on rr.tenant_id=so.tenant_id and rr.id=rl.return_id where rr.source_document_id=so.id and rl.source_line_id=sl.id and rr.state not in ('Rejected','Cancelled')),0))) order by le.id,p.id limit 1", connection); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2)); }
    private static async Task<(Guid TenantId, Guid EntityId, Guid CustomerPartyId)> ReadBasicFactsAsync(string cs) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand("select t.id,le.id,p.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id where t.slug='delta-supplies' order by le.id,p.id limit 1", connection); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2)); }
    private static async Task<(Guid ProductVariantId, Guid WarehouseId, Guid LocationId, Guid UomId, string UomCode)> ReadSaleStockFixtureAsync(string cs, Guid entity)
    {
        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            select b.product_variant_id,b.warehouse_id,w.default_location_id,pu.uom_id,u.code
            from business_inventory.stock_balance b
            join business_inventory.warehouse w on w.tenant_id=b.tenant_id and w.legal_entity_id=b.legal_entity_id and w.id=b.warehouse_id
            join business_inventory.product_inventory_profile profile on profile.tenant_id=b.tenant_id and profile.legal_entity_id=b.legal_entity_id and profile.product_variant_id=b.product_variant_id and profile.tracking_mode='Quantity'
            join foundation_catalog.product_uom pu on pu.tenant_id=b.tenant_id and pu.variant_id=b.product_variant_id and pu.is_base and pu.status='Active'
            join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
            where b.tenant_id=(select id from platform.tenant where slug='atlas-trading') and b.legal_entity_id=$1
              and b.on_hand_base_quantity-b.reserved_base_quantity>=2 and w.default_location_id is not null
              and profile.reservation_mode in ('Advisory','Enforced')
            order by b.product_variant_id,b.warehouse_id limit 1
            """, connection);
        command.Parameters.AddWithValue(entity);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "T27 requires a seeded stock position with two available base units and a warehouse default location.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetString(4));
    }
    private static async Task<(Guid EntityId, Guid PartyId, Guid PaymentId, Guid AccountId)> ReadPaymentAsync(string cs) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand("select p.legal_entity_id,p.party_id,p.id,p.payment_account_id from finance_payments.payment p where p.tenant_id=(select id from platform.tenant where slug='atlas-trading') and p.party_id is not null order by p.created_at limit 1", connection); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3)); }
    private static async Task<(Guid OrderId, Guid LineId, Guid ProductVariantId, Guid UomId)> CreateFulfilledOrderAsync(HttpClient admin, HttpClient sales, string cs, Guid entity, Guid party, string tenantSlug = "delta-supplies") { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); var existing = await FindExistingReturnableOrderAsync(connection, entity, party, tenantSlug); if (existing is not null) return existing.Value; await using var command = new NpgsqlCommand($"select sb.product_variant_id,sb.warehouse_id,pu.uom_id from business_inventory.stock_balance sb join foundation_catalog.product_uom pu on pu.tenant_id=sb.tenant_id and pu.variant_id=sb.product_variant_id and pu.is_base and pu.status='Active' where sb.tenant_id=(select id from platform.tenant where slug='{tenantSlug}') and sb.legal_entity_id=$1 and sb.on_hand_base_quantity-sb.reserved_base_quantity>0 limit 1", connection); command.Parameters.AddWithValue(entity); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); var variant = reader.GetGuid(0); var warehouse = reader.GetGuid(1); var uom = reader.GetGuid(2); await reader.CloseAsync(); var created = await SendAsync(admin, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders", new { LegalEntityId = entity, PartyId = party, CurrencyCode = "EGP", OrderDate = DateOnly.FromDateTime(DateTime.UtcNow), Lines = new[] { new { ProductVariantId = variant, UnitOfMeasureId = uom, Description = "Cross-owner fixture", Quantity = 1m, UnitPrice = 100m, DiscountAmount = 0m, UomCode = "EA" } }, WarehouseId = warehouse }); Assert.Equal(HttpStatusCode.Created, created.StatusCode); var order = (await created.Content.ReadFromJsonAsync<Guid>()); var detail = await sales.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}"); var confirmed = await SendAsync(sales, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}/confirm", new { Version = detail.GetProperty("version").GetInt64(), IdempotencyKey = $"confirm-{Guid.CreateVersion7():N}" }); Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode); detail = await sales.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}"); var line = detail.GetProperty("lines")[0]; var fulfilled = await SendAsync(sales, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}/fulfill", new { Version = detail.GetProperty("version").GetInt64(), IdempotencyKey = $"fulfill-{Guid.CreateVersion7():N}", Lines = new[] { new { OrderLineId = line.GetProperty("id").GetGuid(), Quantity = 1m, WarehouseId = warehouse } } }); Assert.Equal(HttpStatusCode.OK, fulfilled.StatusCode); Assert.Equal(1m, await ScalarAsync<decimal>(cs, $"select fulfilled_quantity from business_sales.sales_order_line where tenant_id=(select id from platform.tenant where slug='{tenantSlug}') and id=$1", line.GetProperty("id").GetGuid())); return (order, line.GetProperty("id").GetGuid(), variant, uom); }
    private static async Task<(Guid OrderId, Guid LineId, Guid ProductVariantId, Guid UomId)?> FindExistingReturnableOrderAsync(NpgsqlConnection connection, Guid entity, Guid party, string tenantSlug = "delta-supplies") { await using var command = new NpgsqlCommand($"select o.id,l.id,l.product_variant_id,l.unit_of_measure_id from business_sales.sales_order o join business_sales.sales_order_line l on l.tenant_id=o.tenant_id and l.order_id=o.id where o.tenant_id=(select id from platform.tenant where slug='{tenantSlug}') and o.legal_entity_id=$1 and o.party_id=$2 and l.fulfilled_quantity>coalesce((select sum(rl.quantity) from business_sales.sales_return_request_line rl join business_sales.sales_return_request rr on rr.id=rl.return_id where rr.tenant_id=o.tenant_id and rr.source_document_id=o.id and rl.source_line_id=l.id and rr.state not in ('Rejected','Cancelled')),0) order by o.created_at limit 1", connection); command.Parameters.AddWithValue(entity); command.Parameters.AddWithValue(party); await using var reader = await command.ExecuteReaderAsync(); return await reader.ReadAsync() ? (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3)) : null; }
    private sealed class FailOnceCompletionInterceptor : ISupportHandoffCompletionInterceptor
    {
        private int failed;
        public void Reset() => Interlocked.Exchange(ref failed, 0);
        public Task BeforeCompletionAsync(Guid handoffId, SupportHandoffOwnerResult owner, CancellationToken cancellationToken)
        { if (Interlocked.Exchange(ref failed, 1) == 0) throw new InvalidOperationException("deterministic completion interruption"); return Task.CompletedTask; }
    }
    private sealed class BlockingFailureInterceptor : ISupportHandoffCompletionInterceptor
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task BeforeCompletionAsync(Guid handoffId, SupportHandoffOwnerResult owner, CancellationToken cancellationToken)
        { Entered.TrySetResult(); await Release.Task.WaitAsync(cancellationToken); throw new InvalidOperationException("deterministic terminal race interruption"); }
    }
}
