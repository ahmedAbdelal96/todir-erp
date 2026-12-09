using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class InventoryTransferAuthorizationAcceptanceTests
{
    [Fact]
    public async Task MultiLineTransferRequiresSourceAndDestinationRolesAndHonorsRevocation()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory transfer authorization acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory transfer authorization acceptance test.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadFixtureAsync(admin);
        var sourceRoleId = Guid.CreateVersion7();
        var destinationRoleId = Guid.CreateVersion7();
        var sourceIdentity = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        var destinationIdentity = await ReadMembershipAsync(admin, fixture.TenantId, "staff-026@atlas.com");
        await GrantRoleAsync(admin, fixture.TenantId, sourceRoleId, sourceIdentity.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.transfer.ship");
        await GrantRoleAsync(admin, fixture.TenantId, destinationRoleId, destinationIdentity.MembershipId, "LegalEntity", fixture.EntityId,
            "inventory.transfer.receive");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var sourceActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var destinationActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

        try
        {
            await LoginAsync(administrator, "admin@atlas.com");
            await LoginAsync(sourceActor, "office@atlas.com");
            await LoginAsync(destinationActor, "staff-026@atlas.com");

            var document = await CreateDocumentAsync(administrator, fixture);
            var documentId = document.GetProperty("id").GetGuid();
            var lineId = document.GetProperty("lines")[0].GetProperty("id").GetGuid();

            using (var detailResponse = await SendAsync(administrator, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{documentId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
                var detailText = await detailResponse.Content.ReadAsStringAsync();
                Assert.DoesNotContain("unitCost", detailText, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("valuation", detailText, StringComparison.OrdinalIgnoreCase);
            }

            using (var shipResponse = await SendAsync(sourceActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{documentId:D}/ship", new { }))
            {
                Assert.Equal(HttpStatusCode.OK, shipResponse.StatusCode);
            }

            using (var sourceReceiveResponse = await SendAsync(sourceActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{documentId:D}/lines/{lineId:D}/receipts",
                       new { Quantity = 1m, IdempotencyKey = $"auth-receipt-{Guid.CreateVersion7():N}", OperationalDate = fixture.Today, PostingDate = fixture.Today }))
            {
                Assert.Equal(HttpStatusCode.Forbidden, sourceReceiveResponse.StatusCode);
            }

            using (var destinationReceiveResponse = await SendAsync(destinationActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{documentId:D}/lines/{lineId:D}/receipts",
                       new { Quantity = 1m, IdempotencyKey = $"auth-receipt-{Guid.CreateVersion7():N}", OperationalDate = fixture.Today, PostingDate = fixture.Today }))
            {
                Assert.Equal(HttpStatusCode.OK, destinationReceiveResponse.StatusCode);
            }

            var revokedDocument = await CreateDocumentAsync(administrator, fixture);
            var revokedDocumentId = revokedDocument.GetProperty("id").GetGuid();
            var revokedLineId = revokedDocument.GetProperty("lines")[0].GetProperty("id").GetGuid();
            using (var shipResponse = await SendAsync(sourceActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}/ship", new { }))
            {
                Assert.Equal(HttpStatusCode.OK, shipResponse.StatusCode);
            }

            await RevokeRoleAsync(admin, fixture.TenantId, destinationRoleId, destinationIdentity.MembershipId);
            using var revokedDestinationActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            await LoginAsync(revokedDestinationActor, "staff-026@atlas.com");
            using (var revokedReceiveResponse = await SendAsync(revokedDestinationActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}/lines/{revokedLineId:D}/receipts",
                       new { Quantity = 1m, IdempotencyKey = $"revoked-receipt-{Guid.CreateVersion7():N}", OperationalDate = fixture.Today, PostingDate = fixture.Today }))
            {
                Assert.Equal(HttpStatusCode.Forbidden, revokedReceiveResponse.StatusCode);
            }

            using var crossEntityResponse = await SendAsync(sourceActor, HttpMethod.Get,
                $"/api/v1/inventory/legal-entities/{fixture.OtherEntityId:D}/transfer-documents/{documentId:D}", null);
            Assert.Equal(HttpStatusCode.Forbidden, crossEntityResponse.StatusCode);
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, sourceRoleId, sourceIdentity.MembershipId);
            await RevokeRoleAsync(admin, fixture.TenantId, destinationRoleId, destinationIdentity.MembershipId);
        }
    }

    private static async Task<JsonElement> CreateDocumentAsync(HttpClient client, Fixture fixture)
    {
        using var response = await SendAsync(client, HttpMethod.Post,
            $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents", new
            {
                SourceWarehouseId = fixture.SourceWarehouseId,
                SourceLocationId = fixture.SourceLocationId,
                DestinationWarehouseId = fixture.DestinationWarehouseId,
                DestinationLocationId = fixture.DestinationLocationId,
                Mode = "InTransit",
                IdempotencyKey = $"auth-document-{Guid.CreateVersion7():N}",
                OperationalDate = fixture.Today,
                PostingDate = fixture.Today,
                Lines = new[]
                {
                    new { ProductVariantId = fixture.ProductVariantId, EnteredUomId = fixture.UomId, EnteredQuantity = 1m },
                    new { ProductVariantId = fixture.ProductVariantId, EnteredUomId = fixture.UomId, EnteredQuantity = 1m }
                }
            });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Expected Created, received {response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<Fixture> ReadFixtureAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("""
            select source.tenant_id, source.legal_entity_id, source.branch_id, source.id, source.default_location_id,
                   destination.id, destination.default_location_id, balance.product_variant_id,
                   (select uom_id from foundation_catalog.product_uom where tenant_id=source.tenant_id and variant_id=balance.product_variant_id and is_base and status='Active' order by effective_from desc limit 1),
                   (select id from platform.legal_entity where tenant_id=source.tenant_id and id<>source.legal_entity_id order by id limit 1)
            from business_inventory.warehouse source
            join business_inventory.warehouse destination on destination.tenant_id=source.tenant_id and destination.legal_entity_id=source.legal_entity_id and destination.branch_id is null and destination.id<>source.id
            join business_inventory.stock_balance balance on balance.tenant_id=source.tenant_id and balance.legal_entity_id=source.legal_entity_id and balance.warehouse_id=source.id and balance.stock_status='Available' and balance.on_hand_base_quantity-balance.reserved_base_quantity>1
            where source.tenant_id=(select id from platform.tenant where slug='atlas-trading') and source.branch_id is not null
            order by source.code, destination.code, balance.product_variant_id limit 1
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "The seeded Atlas transfer authorization fixture is missing.");
        return new((Guid)reader[0], (Guid)reader[1], (Guid)reader[2], (Guid)reader[3], (Guid)reader[4],
            (Guid)reader[5], (Guid)reader[6], (Guid)reader[7], (Guid)reader[8], (Guid)reader[9], DateOnly.FromDateTime(DateTime.UtcNow));
    }

    private static async Task<(Guid ActorId, Guid MembershipId)> ReadMembershipAsync(NpgsqlConnection connection, Guid tenantId, string email)
    {
        await using var command = new NpgsqlCommand("select i.id,m.id from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id where i.tenant_id=$1 and i.email=$2", connection);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(email);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"Seed identity {email} is missing.");
        return (reader.GetGuid(0), reader.GetGuid(1));
    }

    private static async Task GrantRoleAsync(NpgsqlConnection connection, Guid tenantId, Guid roleId, Guid membershipId, string scopeType, Guid scopeId, string permission)
    {
        await ExecuteAsync(connection, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,$3,$4,false,true,1)", roleId, tenantId, $"inventory-acceptance-{roleId:N}", $"Inventory acceptance {roleId:N}");
        await ExecuteAsync(connection, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,$3)", tenantId, roleId, permission);
        await ExecuteAsync(connection, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,$4,$5)", tenantId, membershipId, roleId, scopeType, scopeId);
    }

    private static async Task RevokeRoleAsync(NpgsqlConnection connection, Guid tenantId, Guid roleId, Guid membershipId)
    {
        await ExecuteAsync(connection, "delete from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2 and role_id=$3", tenantId, membershipId, roleId);
        await ExecuteAsync(connection, "delete from platform.role_permission where tenant_id=$1 and role_id=$2", tenantId, roleId);
        await ExecuteAsync(connection, "delete from platform.role where tenant_id=$1 and id=$2", tenantId, roleId);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        for (var index = 0; index < values.Length; index++) command.Parameters.AddWithValue(values[index]);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = "TodirDev2026!" }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    private sealed record Fixture(Guid TenantId, Guid EntityId, Guid SourceBranchId, Guid SourceWarehouseId, Guid SourceLocationId,
        Guid DestinationWarehouseId, Guid DestinationLocationId, Guid ProductVariantId, Guid UomId, Guid OtherEntityId, DateOnly Today);
}
