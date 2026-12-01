using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

public sealed class SalesIdentityAuthorizationAcceptanceTests
{
    [Fact]
    public async Task SalesOwnerCanReadConfirmAndFulfillIsolatedOrder()
    {
        var cs = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")!;
        var adminCs = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")!;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Development").UseSetting("TODIR_DATABASE_CONNECTION", cs).UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        await using var identityDb = new NpgsqlConnection(adminCs); await identityDb.OpenAsync();
        await using var identityCmd = new NpgsqlCommand("select email,status,must_change_password from platform.identity where email='sales@delta.com'", identityDb);
        await using var identityReader = await identityCmd.ExecuteReaderAsync();
        Assert.True(await identityReader.ReadAsync(), "sales@delta.com is missing from the disposable seed");
        Assert.True(identityReader.GetString(1) == "Active" && !identityReader.GetBoolean(2), $"sales identity status={identityReader.GetString(1)} mustChange={identityReader.GetBoolean(2)}");
        await LoginAsync(client, "sales@delta.com");
        await LoginAsync(adminClient, "admin@delta.com");
        await using var db = new NpgsqlConnection(adminCs); await db.OpenAsync();
        await using var cmd = new NpgsqlCommand("select le.id from platform.legal_entity le where le.tenant_id=(select id from platform.tenant where slug='delta-supplies') and exists (select 1 from business_inventory.stock_balance sb where sb.tenant_id=le.tenant_id and sb.legal_entity_id=le.id and sb.on_hand_base_quantity-sb.reserved_base_quantity>1) order by le.id limit 1", db);
        var entity = (Guid)(await cmd.ExecuteScalarAsync())!;
        await using var fixtureDb = new NpgsqlConnection(adminCs); await fixtureDb.OpenAsync();
        await using var fixtureCmd = new NpgsqlCommand("select sb.product_variant_id,sb.warehouse_id,sb.location_id,pp.default_warehouse_id from business_inventory.stock_balance sb join business_inventory.product_inventory_profile pp on pp.tenant_id=sb.tenant_id and pp.legal_entity_id=sb.legal_entity_id and pp.product_variant_id=sb.product_variant_id where sb.tenant_id=(select id from platform.tenant where slug='delta-supplies') and sb.legal_entity_id=$1 and sb.on_hand_base_quantity-sb.reserved_base_quantity > 1 order by sb.product_variant_id limit 1", fixtureDb);
        fixtureCmd.Parameters.AddWithValue(entity);
        await using var fixtureReader = await fixtureCmd.ExecuteReaderAsync();
        Assert.True(await fixtureReader.ReadAsync(), "No usable seeded inventory balance exists for the isolated Sales fixture.");
        var variantId = fixtureReader.GetGuid(0); var warehouseId = fixtureReader.GetGuid(1); var locationId = fixtureReader.GetGuid(2); await fixtureReader.CloseAsync();
        await using var uomCmd = new NpgsqlCommand("select uom_id from foundation_catalog.product_uom where tenant_id=(select id from platform.tenant where slug='delta-supplies') and variant_id=$1 and is_base and status='Active' order by effective_from desc limit 1", fixtureDb);
        uomCmd.Parameters.AddWithValue(variantId);
        var uomId = (Guid)(await uomCmd.ExecuteScalarAsync())!;
        var createdOrder = await SendAsync(adminClient, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders", new { LegalEntityId = entity, BranchId = (Guid?)null, PartyId = SeedParty(fixtureDb, entity), CurrencyCode = "EGP", OrderDate = DateOnly.FromDateTime(DateTime.UtcNow), QuotationId = (Guid?)null, WarehouseId = warehouseId, Lines = new[] { new { ProductVariantId = variantId, UnitOfMeasureId = uomId, Description = "Isolated Module 29 return fixture", Quantity = 1m, UnitPrice = 100m, DiscountAmount = 0m, UomCode = "EA" } } }, adminClient);
        if (!createdOrder.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"create order returned {(int)createdOrder.StatusCode}: {await createdOrder.Content.ReadAsStringAsync()}");
        var createdPayload = await createdOrder.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = createdPayload.ValueKind == JsonValueKind.String ? createdPayload.GetGuid() : createdPayload.GetProperty("id").GetGuid();
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{orderId:D}");
        var confirm = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders/{orderId:D}/confirm", new { Version = detail.GetProperty("version").GetInt64(), IdempotencyKey = $"diagnostic-confirm-{Guid.CreateVersion7():N}" }, client);
        Assert.True(confirm.IsSuccessStatusCode, await confirm.Content.ReadAsStringAsync());
        detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/legal-entities/{entity:D}/orders/{orderId:D}");
        var line = detail.GetProperty("lines")[0];
        var fulfill = await SendAsync(client, HttpMethod.Post, $"/api/v1/sales/legal-entities/{entity:D}/orders/{orderId:D}/fulfill", new { Version = detail.GetProperty("version").GetInt64(), IdempotencyKey = $"diagnostic-fulfill-{Guid.CreateVersion7():N}", Lines = new[] { new { OrderLineId = line.GetProperty("id").GetGuid(), Quantity = 1m, WarehouseId = warehouseId } } }, client);
        Assert.True(fulfill.IsSuccessStatusCode, await fulfill.Content.ReadAsStringAsync());
    }

    private static Guid SeedParty(NpgsqlConnection db, Guid entity)
    {
        using var cmd = new NpgsqlCommand("select party_id from business_sales.sales_order where tenant_id=(select id from platform.tenant where slug='delta-supplies') and legal_entity_id=$1 order by id limit 1", db); cmd.Parameters.AddWithValue(entity); return (Guid)cmd.ExecuteScalar()!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body, HttpClient csrfClient)
    {
        var csrf = await csrfClient.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); return await client.SendAsync(request);
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = "TodirDev2026!" }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        var response = await client.SendAsync(request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }
}
