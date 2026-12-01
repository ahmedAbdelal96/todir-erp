using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CrossOwnerAcceptanceTests
{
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
        var salesResult = await ExecuteHandoffAsync(admin, salesHandoff);
        Assert.Equal("Completed", salesResult.GetProperty("state").GetString());
        Assert.Equal("SalesReturn", salesResult.GetProperty("linkedObjectType").GetString());
        var returnId = salesResult.GetProperty("linkedObjectId").GetGuid();
        Assert.Equal(returnId, (await ExecuteHandoffAsync(admin, salesHandoff)).GetProperty("linkedObjectId").GetGuid());
        Assert.Equal(returnId, await ScalarAsync<Guid>(adminConnection, "select id from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{salesHandoff:D}"));
        var invalidSalesCase = await CreateCaseAsync(admin, facts.EntityId, facts.CustomerPartyId, "Invalid return source");
        var invalidSalesKey = $"support-sales-invalid-{Guid.CreateVersion7():N}";
        var invalidSalesContext = new { LegalEntityId = facts.EntityId, CustomerPartyId = facts.CustomerPartyId, SourceDocumentId = source.OrderId, SourceDocumentType = "SalesOrder", Reason = "Invalid source", IdempotencyKey = invalidSalesKey, Lines = new[] { new { SourceLineId = source.LineId, ProductVariantId = Guid.NewGuid(), Quantity = 1m, Description = "Wrong product", UnitOfMeasureId = source.UomId, StockStatus = "Available" } } };
        var invalidSalesHandoff = await CreateHandoffAsync(admin, invalidSalesCase, "returns", "SalesReturn", invalidSalesContext, invalidSalesKey);
        var invalidSalesExecution = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/handoffs/{invalidSalesHandoff:D}/execute", new { });
        Assert.Equal(HttpStatusCode.BadRequest, invalidSalesExecution.StatusCode);
        Assert.Equal(0, await ScalarAsync<int>(adminConnection, "select count(*) from business_sales.sales_return_request where tenant_id=$1 and support_external_reference=$2", facts.TenantId, $"support-handoff:{invalidSalesHandoff:D}"));
        var fabricatedCompletion = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/handoffs/{invalidSalesHandoff:D}/status", new { State = "Completed", LinkedObjectType = "SalesReturn", LinkedObjectId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, fabricatedCompletion.StatusCode);

        var payment = await ReadPaymentAsync(adminConnection);
        var paymentsCase = await CreateCaseAsync(atlasAdmin, payment.EntityId, payment.PartyId, "Refund review");
        var paymentKey = $"support-payment-{Guid.CreateVersion7():N}";
        var paymentContext = new { LegalEntityId = payment.EntityId, CustomerPartyId = payment.PartyId, OriginalPaymentId = payment.PaymentId, PaymentAccountId = payment.AccountId, Amount = "1", ReasonCode = "CustomerRequest", RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), IdempotencyKey = paymentKey };
        var paymentHandoff = await CreateHandoffAsync(atlasAdmin, paymentsCase, "refunds", "RefundReview", paymentContext, paymentKey);
        var paymentResult = await ExecuteHandoffAsync(atlasAdmin, paymentHandoff);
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
        var badExecution = await SendAsync(admin, HttpMethod.Post, $"/api/v1/support/handoffs/{badHandoff:D}/execute", new { });
        Assert.Equal(HttpStatusCode.BadRequest, badExecution.StatusCode);
    }

    private static async Task<Guid> CreateCaseAsync(HttpClient client, Guid entity, Guid party, string subject)
    { var response = await SendAsync(client, HttpMethod.Post, "/api/v1/support/cases", new { LegalEntityId = entity, CustomerPartyId = party, Subject = subject, Description = subject, Channel = "Manual", Priority = "Normal", Severity = "Normal" }, ("Idempotency-Key", $"case-{Guid.CreateVersion7():N}")); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("case").GetProperty("id").GetGuid(); }
    private static async Task<Guid> CreateHandoffAsync(HttpClient client, Guid caseId, string target, string type, object context, string key)
    { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/cases/{caseId:D}/handoffs", new { TargetCapability = target, RequestType = type, ContextJson = JsonSerializer.Serialize(context), IdempotencyKey = key }); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); }
    private static async Task<JsonElement> ExecuteHandoffAsync(HttpClient client, Guid handoffId) { var response = await SendAsync(client, HttpMethod.Post, $"/api/v1/support/handoffs/{handoffId:D}/execute", new { }); Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync()); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body, params (string Name, string Value)[] headers) { var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); foreach (var header in headers) request.Headers.Add(header.Name, header.Value); return await client.SendAsync(request); }
    private static async Task LoginAsync(HttpClient client, string email) { var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = "TodirDev2026!" }) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); var response = await client.SendAsync(request); Assert.Equal(HttpStatusCode.OK, response.StatusCode); }
    private static async Task<T> ScalarAsync<T>(string connectionString, string sql, params object[] values) { await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync(); await using var command = new NpgsqlCommand(sql, connection); for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue(values[i]); var value = await command.ExecuteScalarAsync(); return (T)Convert.ChangeType(value!, typeof(T), System.Globalization.CultureInfo.InvariantCulture); }
    private static async Task<(Guid TenantId, Guid EntityId, Guid CustomerPartyId)> ReadFactsAsync(string cs) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand("select t.id,le.id,p.id from platform.tenant t join platform.legal_entity le on le.tenant_id=t.id join foundation_directory.party p on p.tenant_id=t.id where t.slug='delta-supplies' and exists (select 1 from business_inventory.stock_balance sb where sb.tenant_id=t.id and sb.legal_entity_id=le.id and sb.on_hand_base_quantity-sb.reserved_base_quantity>1) order by le.id,p.id limit 1", connection); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2)); }
    private static async Task<(Guid EntityId, Guid PartyId, Guid PaymentId, Guid AccountId)> ReadPaymentAsync(string cs) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand("select p.legal_entity_id,p.party_id,p.id,p.payment_account_id from finance_payments.payment p where p.tenant_id=(select id from platform.tenant where slug='atlas-trading') and p.party_id is not null order by p.created_at limit 1", connection); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3)); }
    private static async Task<(Guid OrderId, Guid LineId, Guid ProductVariantId, Guid UomId)> CreateFulfilledOrderAsync(HttpClient admin, HttpClient sales, string cs, Guid entity, Guid party) { await using var connection = new NpgsqlConnection(cs); await connection.OpenAsync(); await using var command = new NpgsqlCommand("select sb.product_variant_id,sb.warehouse_id,pu.uom_id from business_inventory.stock_balance sb join foundation_catalog.product_uom pu on pu.tenant_id=sb.tenant_id and pu.variant_id=sb.product_variant_id and pu.is_base and pu.status='Active' where sb.tenant_id=(select id from platform.tenant where slug='delta-supplies') and sb.legal_entity_id=$1 and sb.on_hand_base_quantity-sb.reserved_base_quantity>1 limit 1", connection); command.Parameters.AddWithValue(entity); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); var variant=reader.GetGuid(0); var warehouse=reader.GetGuid(1); var uom=reader.GetGuid(2); await reader.CloseAsync(); var created=await SendAsync(admin,HttpMethod.Post,$"/api/v1/sales/legal-entities/{entity:D}/orders",new { LegalEntityId=entity, PartyId=party, CurrencyCode="EGP", OrderDate=DateOnly.FromDateTime(DateTime.UtcNow), Lines=new[]{new{ProductVariantId=variant,UnitOfMeasureId=uom,Description="Cross-owner fixture",Quantity=1m,UnitPrice=100m,DiscountAmount=0m,UomCode="EA"}},WarehouseId=warehouse}); Assert.Equal(HttpStatusCode.Created,created.StatusCode); var order=(await created.Content.ReadFromJsonAsync<Guid>()); var detail=await sales.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}"); var confirmed=await SendAsync(sales,HttpMethod.Post,$"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}/confirm",new{Version=detail.GetProperty("version").GetInt64(),IdempotencyKey=$"confirm-{Guid.CreateVersion7():N}"}); Assert.Equal(HttpStatusCode.OK,confirmed.StatusCode); detail=await sales.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}"); var line=detail.GetProperty("lines")[0]; var fulfilled=await SendAsync(sales,HttpMethod.Post,$"/api/v1/sales/legal-entities/{entity:D}/orders/{order:D}/fulfill",new{Version=detail.GetProperty("version").GetInt64(),IdempotencyKey=$"fulfill-{Guid.CreateVersion7():N}",Lines=new[]{new{OrderLineId=line.GetProperty("id").GetGuid(),Quantity=1m,WarehouseId=warehouse}}}); Assert.Equal(HttpStatusCode.OK,fulfilled.StatusCode); Assert.Equal(1m,await ScalarAsync<decimal>(cs,"select fulfilled_quantity from business_sales.sales_order_line where tenant_id=(select id from platform.tenant where slug='delta-supplies') and id=$1",line.GetProperty("id").GetGuid())); return (order,line.GetProperty("id").GetGuid(),variant,uom); }
}
