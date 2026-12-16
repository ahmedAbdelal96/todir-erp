using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class InventoryTransferAuthorizationAcceptanceTests
{
    [Fact]
    public async Task AdministratorCanReverseInventoryOperationThroughScopedApi()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory operation reversal acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory operation reversal acceptance test.");
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadFixtureAsync(admin);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error)));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var root = $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}";
        var suffix = Guid.CreateVersion7().ToString("N");
        async Task<decimal> OnHandAsync()
        {
            await using var command = new NpgsqlCommand("select coalesce(sum(on_hand_base_quantity),0) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and stock_status='Available'", admin);
            command.Parameters.AddWithValue(fixture.TenantId);
            command.Parameters.AddWithValue(fixture.EntityId);
            command.Parameters.AddWithValue(fixture.ProductVariantId);
            command.Parameters.AddWithValue(fixture.SourceWarehouseId);
            return (decimal)(await command.ExecuteScalarAsync() ?? 0m);
        }

        await LoginAsync(administrator, "admin@atlas.com");
        var before = await OnHandAsync();
        var receiptKey = "reverse-route-receipt-" + suffix;
        using (var receipt = await SendAsync(administrator, HttpMethod.Post, root + "/receipts/confirm", new
        {
            ProductVariantId = fixture.ProductVariantId,
            WarehouseId = fixture.SourceWarehouseId,
            LocationId = fixture.SourceLocationId,
            EnteredUomId = fixture.UomId,
            EnteredQuantity = 3m,
            OperationalDate = fixture.Today,
            PostingDate = fixture.Today,
            IdempotencyKey = receiptKey,
            SourceModule = "inventory",
            Status = "Available"
        }, receiptKey))
        {
            var body = await receipt.Content.ReadAsStringAsync();
            Assert.True(receipt.StatusCode == HttpStatusCode.Created, $"Reversal fixture receipt failed: {receipt.StatusCode}: {body}");
            using var result = JsonDocument.Parse(body);
            var receiptOperationId = result.RootElement.GetProperty("operationId").GetGuid();
            Assert.Equal(before + 3m, await OnHandAsync());

            var reversalKey = "reverse-route-" + suffix;
            using var reversal = await SendAsync(administrator, HttpMethod.Post, root + "/operations/reverse", new
            {
                OperationId = receiptOperationId,
                OperationalDate = fixture.Today,
                PostingDate = fixture.Today,
                IdempotencyKey = reversalKey
            }, reversalKey);
            var reversalBody = await reversal.Content.ReadAsStringAsync();
            Assert.True(reversal.StatusCode == HttpStatusCode.Created, $"Authorized operation reversal failed: {reversal.StatusCode}: {reversalBody}");
            Assert.Equal(before, await OnHandAsync());
        }
    }

    [Fact]
    public async Task ReceiptProjectAttributionRequiresScopedProjectReadAndDoesNotPersistOnDenial()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory project attribution authorization acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory project attribution authorization acceptance test.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadFixtureAsync(admin);
        var membership = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        await using var projectCommand = new NpgsqlCommand(
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'", admin);
        projectCommand.Parameters.AddWithValue(fixture.TenantId);
        projectCommand.Parameters.AddWithValue(fixture.EntityId);
        var projectId = (Guid)(await projectCommand.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The Atlas project authorization fixture is missing."));
        var testPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? "TodirDev2026!";
        string originalPasswordHash;
        string originalIdentityStatus;
        Guid originalSecurityStamp;
        bool originalMustChangePassword;
        int originalFailedLoginCount;
        DateTimeOffset? originalLockedUntil;
        await using (var identity = new NpgsqlCommand("select password_hash,status,security_stamp,must_change_password,failed_login_count,locked_until from platform.identity where tenant_id=$1 and id=(select identity_id from platform.membership where tenant_id=$1 and id=$2)", admin))
        {
            identity.Parameters.AddWithValue(fixture.TenantId);
            identity.Parameters.AddWithValue(membership.MembershipId);
            await using var reader = await identity.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "The Inventory attribution test identity is missing.");
            originalPasswordHash = reader.GetString(0);
            originalIdentityStatus = reader.GetString(1);
            originalSecurityStamp = reader.GetGuid(2);
            originalMustChangePassword = reader.GetBoolean(3);
            originalFailedLoginCount = reader.GetInt32(4);
            originalLockedUntil = reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5);
        }
        await using (var resetPassword = new NpgsqlCommand("update platform.identity set password_hash=$1,status='Active',must_change_password=false,failed_login_count=0,locked_until=null,security_stamp=gen_random_uuid(),version=version+1 where tenant_id=$2 and id=(select identity_id from platform.membership where tenant_id=$2 and id=$3)", admin))
        {
            resetPassword.Parameters.AddWithValue(IdentityConventions.HashPassword(testPassword));
            resetPassword.Parameters.AddWithValue(fixture.TenantId);
            resetPassword.Parameters.AddWithValue(membership.MembershipId);
            await resetPassword.ExecuteNonQueryAsync();
        }
        var roleId = Guid.CreateVersion7();
        await GrantRoleAsync(admin, fixture.TenantId, roleId, membership.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.receipt.confirm");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error)));
        using var actor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var idempotencyKey = $"project-attribution-denied-{Guid.CreateVersion7():N}";
        try
        {
            await LoginAsync(actor, "office@atlas.com");
            using var response = await SendAsync(actor, HttpMethod.Post,
                $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/receipts/confirm", new
                {
                    ProductVariantId = fixture.ProductVariantId,
                    WarehouseId = fixture.SourceWarehouseId,
                    LocationId = fixture.SourceLocationId,
                    EnteredUomId = fixture.UomId,
                    EnteredQuantity = 1m,
                    OperationalDate = fixture.Today,
                    PostingDate = fixture.Today,
                    IdempotencyKey = idempotencyKey,
                    SourceModule = "inventory",
                    Status = "Available",
                    ProjectId = projectId
                });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(0L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",
                fixture.TenantId, fixture.EntityId, idempotencyKey));
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, roleId, membership.MembershipId);
            await using var restoreIdentity = new NpgsqlCommand("update platform.identity set password_hash=$1,status=$2,security_stamp=$3,must_change_password=$4,failed_login_count=$5,locked_until=$6,version=version+1 where tenant_id=$7 and id=(select identity_id from platform.membership where tenant_id=$7 and id=$8)", admin);
            restoreIdentity.Parameters.AddWithValue(originalPasswordHash);
            restoreIdentity.Parameters.AddWithValue(originalIdentityStatus);
            restoreIdentity.Parameters.AddWithValue(originalSecurityStamp);
            restoreIdentity.Parameters.AddWithValue(originalMustChangePassword);
            restoreIdentity.Parameters.AddWithValue(originalFailedLoginCount);
            restoreIdentity.Parameters.AddWithValue(originalLockedUntil is { } lockedUntil ? lockedUntil : DBNull.Value);
            restoreIdentity.Parameters.AddWithValue(fixture.TenantId);
            restoreIdentity.Parameters.AddWithValue(membership.MembershipId);
            await restoreIdentity.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task BranchActorReadsOnlyWarehouseScopedInventoryAndVisibleWarehouseList()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory warehouse-read authorization acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory warehouse-read authorization acceptance test.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadFixtureAsync(admin);
        var membership = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        var roleId = Guid.CreateVersion7();
        var historyRoleId = Guid.CreateVersion7();
        await GrantRoleAsync(admin, fixture.TenantId, roleId, membership.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.stock.read");
        await GrantRoleAsync(admin, fixture.TenantId, historyRoleId, membership.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.history.read");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error)));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var branchActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        try
        {
            await LoginAsync(administrator, "admin@atlas.com");
            await LoginAsync(branchActor, "office@atlas.com");
            var otherWarehouseId = await CreateBranchlessWarehouseAsync(administrator, fixture);
            var root = $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}";
            await using var profileModeCommand = new NpgsqlCommand("select valuation_mode from business_inventory.product_inventory_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", admin);
            profileModeCommand.Parameters.AddWithValue(fixture.TenantId);
            profileModeCommand.Parameters.AddWithValue(fixture.EntityId);
            profileModeCommand.Parameters.AddWithValue(fixture.ProductVariantId);
            var isValuated = (string?)await profileModeCommand.ExecuteScalarAsync() == "Perpetual";
            var historyDocumentId = Guid.CreateVersion7();
            var historyFrom = DateTimeOffset.UtcNow.AddSeconds(-1);
            var historyLines = Enumerable.Range(0, 30).Select(index => new
            {
                LineId = Guid.CreateVersion7(),
                Movement = new
                {
                    ProductVariantId = fixture.ProductVariantId,
                    WarehouseId = fixture.SourceWarehouseId,
                    LocationId = fixture.SourceLocationId,
                    EnteredUomId = fixture.UomId,
                    EnteredQuantity = 1m,
                    OperationalDate = fixture.Today,
                    PostingDate = fixture.Today,
                    IdempotencyKey = $"history-export-page-{historyDocumentId:N}-{index}",
                    SourceModule = "inventory",
                    SourceDocumentId = historyDocumentId,
                    Status = "Available",
                    UnitCost = isValuated ? 1m : (decimal?)null,
                    CurrencyCode = isValuated ? "EGP" : null
                }
            }).ToArray();
            using (var receive = await SendAsync(administrator, HttpMethod.Post,
                       $"{root}/receipts/batch", new { DocumentId = historyDocumentId, Lines = historyLines }))
            {
                var body = await receive.Content.ReadAsStringAsync();
                Assert.True(receive.StatusCode == HttpStatusCode.Created, $"Small paged-export receipt fixture failed: {receive.StatusCode}: {body}");
                using var result = JsonDocument.Parse(body);
                Assert.Equal(30, result.RootElement.GetProperty("operations").GetArrayLength());
            }
            var historyTo = DateTimeOffset.UtcNow.AddSeconds(1);

            using (var scopedRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/page?warehouseId={fixture.SourceWarehouseId:D}&limit=100", null))
                Assert.Equal(HttpStatusCode.OK, scopedRead.StatusCode);
            using (var scopedExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/export?warehouseId={fixture.SourceWarehouseId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, scopedExport.StatusCode);
                Assert.StartsWith("text/csv", scopedExport.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
            }
            using (var outOfScopeRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/page?warehouseId={otherWarehouseId:D}&limit=100", null))
                Assert.Equal(HttpStatusCode.Forbidden, outOfScopeRead.StatusCode);
            using (var outOfScopeExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/export?warehouseId={otherWarehouseId:D}", null))
                Assert.Equal(HttpStatusCode.Forbidden, outOfScopeExport.StatusCode);
            using (var summaryRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/summary?warehouseId={fixture.SourceWarehouseId:D}", null))
                Assert.Equal(HttpStatusCode.OK, summaryRead.StatusCode);
            using (var otherSummaryRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/balances/summary?warehouseId={otherWarehouseId:D}", null))
                Assert.Equal(HttpStatusCode.Forbidden, otherSummaryRead.StatusCode);
            using (var historyRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/history?warehouseId={fixture.SourceWarehouseId:D}&productVariantId={fixture.ProductVariantId:D}&limit=20", null))
                Assert.Equal(HttpStatusCode.OK, historyRead.StatusCode);
            using (var historyExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/history/export?warehouseId={fixture.SourceWarehouseId:D}&productVariantId={fixture.ProductVariantId:D}&from={Uri.EscapeDataString(historyFrom.ToString("O"))}&to={Uri.EscapeDataString(historyTo.ToString("O"))}", null))
            {
                Assert.Equal(HttpStatusCode.OK, historyExport.StatusCode);
                var csvRows = (await historyExport.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(31, csvRows.Length);
                Assert.All(csvRows.Skip(1), row => Assert.Equal($"\"{historyDocumentId:D}\"", row.Split(',')[13]));
            }
            using (var traceExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/traceability/export?lotId={Guid.CreateVersion7():D}&warehouseId={fixture.SourceWarehouseId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, traceExport.StatusCode);
                Assert.StartsWith("text/csv", traceExport.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
            }
            using (var outOfScopeHistoryRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/history?warehouseId={otherWarehouseId:D}&limit=20", null))
                Assert.Equal(HttpStatusCode.Forbidden, outOfScopeHistoryRead.StatusCode);
            using (var outOfScopeHistoryExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/history/export?warehouseId={otherWarehouseId:D}", null))
                Assert.Equal(HttpStatusCode.Forbidden, outOfScopeHistoryExport.StatusCode);
            using (var outOfScopeTraceExport = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/traceability/export?serialId={Guid.CreateVersion7():D}&warehouseId={otherWarehouseId:D}", null))
                Assert.Equal(HttpStatusCode.Forbidden, outOfScopeTraceExport.StatusCode);
            using (var countVarianceDenied = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/counts/{Guid.CreateVersion7():D}/variance/export", null))
                Assert.Equal(HttpStatusCode.Forbidden, countVarianceDenied.StatusCode);
            using (var costDenied = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/products/{fixture.ProductVariantId:D}/valuation?asOfDate={fixture.Today:yyyy-MM-dd}", null))
                Assert.Equal(HttpStatusCode.Forbidden, costDenied.StatusCode);
            using (var costExportDenied = await SendAsync(branchActor, HttpMethod.Get,
                       $"{root}/valuation/export?asOfDate={fixture.Today:yyyy-MM-dd}", null))
                Assert.Equal(HttpStatusCode.Forbidden, costExportDenied.StatusCode);
            using (var otherEntityRead = await SendAsync(branchActor, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.OtherEntityId:D}/balances/page?warehouseId={fixture.SourceWarehouseId:D}&limit=20", null))
                Assert.Equal(HttpStatusCode.Forbidden, otherEntityRead.StatusCode);
            using (var crossEntityScan = await SendAsync(branchActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.OtherEntityId:D}/scan/resolve", new { Code = "EG-2-0001" }))
                Assert.Equal(HttpStatusCode.Forbidden, crossEntityScan.StatusCode);
            using (var warehousesRead = await SendAsync(branchActor, HttpMethod.Get, $"{root}/warehouses", null))
            {
                Assert.Equal(HttpStatusCode.OK, warehousesRead.StatusCode);
                using var payload = JsonDocument.Parse(await warehousesRead.Content.ReadAsStringAsync());
                var ids = payload.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray();
                Assert.Contains(fixture.SourceWarehouseId, ids);
                Assert.DoesNotContain(otherWarehouseId, ids);
            }
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, roleId, membership.MembershipId);
            await RevokeRoleAsync(admin, fixture.TenantId, historyRoleId, membership.MembershipId);
        }
    }

    [Fact]
    public async Task CostedReceiptRequiresSeparateValuationPermissionWithoutExposingCost()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory cost authorization acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory cost authorization acceptance test.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadValuedReceiptFixtureAsync(admin);
        var membership = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        var receiptRoleId = Guid.CreateVersion7();
        var valuationRoleId = Guid.CreateVersion7();
        await GrantRoleAsync(admin, fixture.TenantId, receiptRoleId, membership.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.receipt.confirm");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var actor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

        try
        {
            await LoginAsync(actor, "office@atlas.com");
            using (var trackingResponse = await SendAsync(actor, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/profiles/{fixture.ProductVariantId:D}?warehouseId={fixture.SourceWarehouseId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, trackingResponse.StatusCode);
                using var tracking = JsonDocument.Parse(await trackingResponse.Content.ReadAsStringAsync());
                Assert.Equal(fixture.ProductVariantId, tracking.RootElement.GetProperty("productVariantId").GetGuid());
                Assert.True(tracking.RootElement.TryGetProperty("tracking", out _));
                Assert.False(tracking.RootElement.TryGetProperty("negativeStock", out _));
                Assert.False(tracking.RootElement.TryGetProperty("defaultWarehouseId", out _));
            }
            using (var traceabilityResponse = await SendAsync(actor, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/receipts/traceability-options?productVariantId={fixture.ProductVariantId:D}&warehouseId={fixture.SourceWarehouseId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, traceabilityResponse.StatusCode);
                using var options = JsonDocument.Parse(await traceabilityResponse.Content.ReadAsStringAsync());
                Assert.True(options.RootElement.TryGetProperty("lots", out var lots));
                Assert.True(options.RootElement.TryGetProperty("serials", out var serials));
                foreach (var item in lots.EnumerateArray().Concat(serials.EnumerateArray()))
                {
                    Assert.True(item.TryGetProperty("id", out _));
                    Assert.True(item.TryGetProperty("reference", out _));
                    Assert.False(item.TryGetProperty("quantity", out _));
                    Assert.False(item.TryGetProperty("currentWarehouseId", out _));
                }
            }
            var deniedKey = $"cost-auth-denied-{Guid.CreateVersion7():N}";
            var route = $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/receipts/confirm";
            var request = new
            {
                ProductVariantId = fixture.ProductVariantId,
                WarehouseId = fixture.SourceWarehouseId,
                LocationId = fixture.SourceLocationId,
                EnteredUomId = fixture.UomId,
                EnteredQuantity = 1m,
                OperationalDate = fixture.Today,
                PostingDate = fixture.Today,
                IdempotencyKey = deniedKey,
                SourceModule = "inventory",
                Status = "Available",
                UnitCost = 10m,
                CurrencyCode = "EGP"
            };

            using (var denied = await SendAsync(actor, HttpMethod.Post, route, request))
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Equal(0L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",
                fixture.TenantId, fixture.EntityId, deniedKey));

            await GrantRoleAsync(admin, fixture.TenantId, valuationRoleId, membership.MembershipId, "LegalEntity", fixture.EntityId,
                "inventory.revaluation.manage");
            var acceptedKey = $"cost-auth-allowed-{Guid.CreateVersion7():N}";
            using (var accepted = await SendAsync(actor, HttpMethod.Post, route, new
                   {
                       request.ProductVariantId,
                       request.WarehouseId,
                       request.LocationId,
                       request.EnteredUomId,
                       request.EnteredQuantity,
                       request.OperationalDate,
                       request.PostingDate,
                       IdempotencyKey = acceptedKey,
                       request.SourceModule,
                       request.Status,
                       request.UnitCost,
                       request.CurrencyCode
                   }))
            {
                var body = await accepted.Content.ReadAsStringAsync();
                Assert.True(accepted.StatusCode == HttpStatusCode.Created,
                    $"Receipt with separate valuation permission failed: {accepted.StatusCode}: {body}");
                Assert.DoesNotContain("unitCost", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("valuationAmount", body, StringComparison.OrdinalIgnoreCase);
            }
            Assert.Equal(1L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_operation o join business_inventory.valuation_entry v on v.tenant_id=o.tenant_id and v.operation_id=o.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.idempotency_key=$3 and v.value_delta=10 and v.currency_code='EGP'",
                fixture.TenantId, fixture.EntityId, acceptedKey));
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, receiptRoleId, membership.MembershipId);
            await RevokeRoleAsync(admin, fixture.TenantId, valuationRoleId, membership.MembershipId);
        }
    }

    [Fact]
    public async Task ValueCorrectionApiRequiresScopedCreateAndIndependentApprovalWithoutChangingQuantity()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for Inventory value-correction API acceptance.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Inventory value-correction API acceptance.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadValuedReceiptFixtureAsync(admin);
        var carryingValueBefore = await ReadInventoryCarryingValueAsync(admin, fixture);
        var creator = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        var approver = await ReadMembershipAsync(admin, fixture.TenantId, "staff-027@atlas.com");
        var unprivileged = await ReadMembershipAsync(admin, fixture.TenantId, "staff-028@atlas.com");
        var createRoleId = Guid.CreateVersion7();
        var approveRoleId = Guid.CreateVersion7();
        await GrantRoleAsync(admin, fixture.TenantId, createRoleId, creator.MembershipId,
            "LegalEntity", fixture.EntityId, "inventory.revaluation.create");
        await GrantRoleAsync(admin, fixture.TenantId, approveRoleId, approver.MembershipId,
            "LegalEntity", fixture.EntityId, "inventory.revaluation.approve");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var creatorClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var approverClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var unauthorizedClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        try
        {
            await LoginAsync(administrator, "admin@atlas.com");
            await LoginAsync(creatorClient, "office@atlas.com");
            await LoginAsync(approverClient, "staff-027@atlas.com");
            await LoginAsync(unauthorizedClient, "staff-028@atlas.com");

            var receiptKey = $"value-correction-api-receipt-{Guid.CreateVersion7():N}";
            using (var receipt = await SendAsync(administrator, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/receipts/confirm", new
                       {
                           ProductVariantId = fixture.ProductVariantId,
                           WarehouseId = fixture.SourceWarehouseId,
                           LocationId = fixture.SourceLocationId,
                           EnteredUomId = fixture.UomId,
                           EnteredQuantity = 2m,
                           OperationalDate = fixture.Today,
                           PostingDate = fixture.Today,
                           IdempotencyKey = receiptKey,
                           SourceModule = "inventory",
                           Status = "Available",
                           UnitCost = 10m,
                           CurrencyCode = "EGP"
                       }))
            {
                var body = await receipt.Content.ReadAsStringAsync();
                Assert.True(receipt.StatusCode == HttpStatusCode.Created, $"Valued setup receipt failed: {receipt.StatusCode}: {body}");
            }
            Assert.Equal(carryingValueBefore + 20m, await ReadInventoryCarryingValueAsync(admin, fixture));

            var route = $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/value-corrections";
            var key = $"value-correction-api-{Guid.CreateVersion7():N}";
            var request = new
            {
                ProductVariantId = fixture.ProductVariantId,
                SignedValueDelta = 1m,
                CurrencyCode = "EGP",
                PostingDate = fixture.Today,
                IdempotencyKey = key,
                ReasonCode = "approved_cost_correction"
            };

            using (var denied = await SendAsync(unauthorizedClient, HttpMethod.Post, route, request))
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Equal(0L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_value_correction where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",
                fixture.TenantId, fixture.EntityId, key));

            using var created = await SendAsync(creatorClient, HttpMethod.Post, route, request);
            var createdBody = await created.Content.ReadAsStringAsync();
            Assert.True(created.StatusCode == HttpStatusCode.Created, $"Value correction creation failed: {created.StatusCode}: {createdBody}");
            using var createdJson = JsonDocument.Parse(createdBody);
            var correctionId = createdJson.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("PendingApproval", createdJson.RootElement.GetProperty("status").GetString());

            using (var creatorList = await SendAsync(creatorClient, HttpMethod.Get, route, null))
                Assert.Equal(HttpStatusCode.Forbidden, creatorList.StatusCode);
            using (var creatorDetail = await SendAsync(creatorClient, HttpMethod.Get, $"{route}/{correctionId:D}", null))
                Assert.Equal(HttpStatusCode.Forbidden, creatorDetail.StatusCode);
            using (var unauthorizedList = await SendAsync(unauthorizedClient, HttpMethod.Get, route, null))
                Assert.Equal(HttpStatusCode.Forbidden, unauthorizedList.StatusCode);
            using (var approverList = await SendAsync(approverClient, HttpMethod.Get, route, null))
            {
                Assert.Equal(HttpStatusCode.OK, approverList.StatusCode);
                using var json = JsonDocument.Parse(await approverList.Content.ReadAsStringAsync());
                Assert.Contains(json.RootElement.EnumerateArray(), item => item.GetProperty("id").GetGuid() == correctionId);
            }
            using (var approverDetail = await SendAsync(approverClient, HttpMethod.Get, $"{route}/{correctionId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, approverDetail.StatusCode);
                using var json = JsonDocument.Parse(await approverDetail.Content.ReadAsStringAsync());
                Assert.Equal(correctionId, json.RootElement.GetProperty("id").GetGuid());
                Assert.Equal(1m, json.RootElement.GetProperty("requestedSignedValueDelta").GetDecimal());
            }

            var approveRoute = $"{route}/{correctionId:D}/approve";
            using (var deniedSelfApproval = await SendAsync(creatorClient, HttpMethod.Post, approveRoute, new { }))
                Assert.Equal(HttpStatusCode.Forbidden, deniedSelfApproval.StatusCode);
            Assert.Equal(0L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3 and event_type='Posted'",
                fixture.TenantId, fixture.EntityId, correctionId));

            using (var approved = await SendAsync(approverClient, HttpMethod.Post, approveRoute, new { }))
            {
                var body = await approved.Content.ReadAsStringAsync();
                Assert.True(approved.StatusCode == HttpStatusCode.OK, $"Independent value-correction approval failed: {approved.StatusCode}: {body}");
                using var json = JsonDocument.Parse(body);
                Assert.Equal("Posted", json.RootElement.GetProperty("status").GetString());
                Assert.NotEqual(Guid.Empty, json.RootElement.GetProperty("accountingFactId").GetGuid());
            }
            Assert.Equal(carryingValueBefore + 21m, await ReadInventoryCarryingValueAsync(admin, fixture));

            using (var replay = await SendAsync(creatorClient, HttpMethod.Post, route, request))
            {
                Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
                using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
                Assert.Equal(correctionId, json.RootElement.GetProperty("id").GetGuid());
                Assert.Equal("Posted", json.RootElement.GetProperty("status").GetString());
            }
            using (var conflict = await SendAsync(creatorClient, HttpMethod.Post, route, new
                   {
                       request.ProductVariantId,
                       SignedValueDelta = 2m,
                       request.CurrencyCode,
                       request.PostingDate,
                       request.IdempotencyKey,
                       request.ReasonCode
                   }))
                Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

            Assert.Equal(1L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.stock_movement_entry m join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.id=m.operation_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.idempotency_key=$3",
                fixture.TenantId, fixture.EntityId, receiptKey));
            Assert.Equal(2L, await CountAsync(admin, fixture.TenantId,
                "select coalesce(sum(m.signed_base_quantity),0)::bigint from business_inventory.stock_movement_entry m join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.id=m.operation_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.idempotency_key=$3",
                fixture.TenantId, fixture.EntityId, receiptKey));
            Assert.Equal(1L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_value_correction_event where tenant_id=$1 and legal_entity_id=$2 and correction_id=$3 and event_type='Posted'",
                fixture.TenantId, fixture.EntityId, correctionId));
            Assert.Equal(1L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and legal_entity_id=$2 and fact_type='InventoryCostAdjustment' and source_reference=$3",
                fixture.TenantId, fixture.EntityId, $"inventory-value-correction:{correctionId:N}"));
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, createRoleId, creator.MembershipId);
            await RevokeRoleAsync(admin, fixture.TenantId, approveRoleId, approver.MembershipId);
        }
    }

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
        var destinationIdentity = await ReadMembershipAsync(admin, fixture.TenantId, "staff-027@atlas.com");
        await GrantRoleAsync(admin, fixture.TenantId, sourceRoleId, sourceIdentity.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.transfer.ship");
        await GrantRoleAsync(admin, fixture.TenantId, destinationRoleId, destinationIdentity.MembershipId, "LegalEntity", fixture.EntityId,
            "inventory.transfer.receive");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error)));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var sourceActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var destinationActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var recoveryRoleId = Guid.Empty;

        try
        {
            await LoginAsync(administrator, "admin@atlas.com");
            await LoginAsync(sourceActor, "office@atlas.com");
            await LoginAsync(destinationActor, "staff-027@atlas.com");
            fixture = fixture with { DestinationWarehouseId = await CreateBranchlessWarehouseAsync(administrator, fixture) };
            fixture = fixture with { DestinationLocationId = await ReadDefaultLocationAsync(administrator, fixture) };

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
            await LoginAsync(revokedDestinationActor, "staff-027@atlas.com");
            using (var revokedReceiveResponse = await SendAsync(revokedDestinationActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}/lines/{revokedLineId:D}/receipts",
                       new { Quantity = 1m, IdempotencyKey = $"revoked-receipt-{Guid.CreateVersion7():N}", OperationalDate = fixture.Today, PostingDate = fixture.Today }))
            {
                Assert.Equal(HttpStatusCode.Forbidden, revokedReceiveResponse.StatusCode);
            }

            using (var custodyResponse = await SendAsync(administrator, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, custodyResponse.StatusCode);
                var custody = await custodyResponse.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(0m, custody.GetProperty("lines")[0].GetProperty("receivedQuantity").GetDecimal());
                Assert.Equal("Shipped", custody.GetProperty("status").GetString());
            }

            factory.Dispose();
            using var restartedFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                .UseEnvironment("Development")
                .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
                .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
                .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error)));
            using var restartedAdministrator = restartedFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            using var restartedDestinationActor = restartedFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            using var restartedSourceActor = restartedFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            await LoginAsync(restartedAdministrator, "admin@atlas.com");
            await LoginAsync(restartedDestinationActor, "staff-027@atlas.com");
            await LoginAsync(restartedSourceActor, "office@atlas.com");
            using (var restartedCustodyResponse = await SendAsync(restartedAdministrator, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, restartedCustodyResponse.StatusCode);
                var restartedCustody = await restartedCustodyResponse.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(0m, restartedCustody.GetProperty("lines")[0].GetProperty("receivedQuantity").GetDecimal());
                Assert.Equal("Shipped", restartedCustody.GetProperty("status").GetString());
            }

            recoveryRoleId = Guid.CreateVersion7();
            await GrantRoleAsync(admin, fixture.TenantId, recoveryRoleId, destinationIdentity.MembershipId,
                "LegalEntity", fixture.EntityId, "inventory.transfer.receive");
            using (var recoveredReceiveResponse = await SendAsync(restartedDestinationActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}/lines/{revokedLineId:D}/receipts",
                       new { Quantity = 1m, IdempotencyKey = $"authorized-recovery-{Guid.CreateVersion7():N}", OperationalDate = fixture.Today, PostingDate = fixture.Today }))
            {
                Assert.Equal(HttpStatusCode.OK, recoveredReceiveResponse.StatusCode);
            }
            using (var recoveredDocumentResponse = await SendAsync(restartedAdministrator, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/transfer-documents/{revokedDocumentId:D}", null))
            {
                Assert.Equal(HttpStatusCode.OK, recoveredDocumentResponse.StatusCode);
                var recoveredDocument = await recoveredDocumentResponse.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(1m, recoveredDocument.GetProperty("lines")[0].GetProperty("receivedQuantity").GetDecimal());
                Assert.Equal("PartiallyReceived", recoveredDocument.GetProperty("status").GetString());
            }

            using var crossEntityResponse = await SendAsync(restartedSourceActor, HttpMethod.Get,
                $"/api/v1/inventory/legal-entities/{fixture.OtherEntityId:D}/transfer-documents/{documentId:D}", null);
            Assert.Equal(HttpStatusCode.Forbidden, crossEntityResponse.StatusCode);
        }
        finally
        {
            await RevokeRoleAsync(admin, fixture.TenantId, sourceRoleId, sourceIdentity.MembershipId);
            await RevokeRoleAsync(admin, fixture.TenantId, destinationRoleId, destinationIdentity.MembershipId);
            if (recoveryRoleId != Guid.Empty) await RevokeRoleAsync(admin, fixture.TenantId, recoveryRoleId, destinationIdentity.MembershipId);
        }
    }

    [Fact]
    public async Task PhysicalCountPostingRechecksPermissionAfterIndependentApproval()
    {
        var runtimeConnection = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the Inventory count authorization acceptance test.");
        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the Inventory count authorization acceptance test.");

        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        var fixture = await ReadFixtureAsync(admin);
        var creatorRoleIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };
        var approverRoleId = Guid.CreateVersion7();
        var postingRoleId = Guid.CreateVersion7();
        var reauthorizedPostingRoleId = Guid.CreateVersion7();
        var creator = await ReadMembershipAsync(admin, fixture.TenantId, "office@atlas.com");
        var reviewer = await ReadMembershipAsync(admin, fixture.TenantId, "staff-027@atlas.com");
        var poster = await ReadMembershipAsync(admin, fixture.TenantId, "staff-028@atlas.com");

        await GrantRoleAsync(admin, fixture.TenantId, creatorRoleIds[0], creator.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.count.create");
        await GrantRoleAsync(admin, fixture.TenantId, creatorRoleIds[1], creator.MembershipId, "Branch", fixture.SourceBranchId,
            "inventory.count.enter");
        await GrantRoleAsync(admin, fixture.TenantId, approverRoleId, reviewer.MembershipId, "LegalEntity", fixture.EntityId,
            "inventory.count.approve");
        await GrantRoleAsync(admin, fixture.TenantId, postingRoleId, poster.MembershipId, "LegalEntity", fixture.EntityId,
            "inventory.count.post");

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnection)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var administrator = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var creatorActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var reviewerActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        using var posterActor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        JsonElement? previousPolicy = null;
        Guid? countId = null;

        try
        {
            await LoginAsync(administrator, "admin@atlas.com");
            await LoginAsync(creatorActor, "office@atlas.com");
            await LoginAsync(reviewerActor, "staff-027@atlas.com");
            await LoginAsync(posterActor, "staff-028@atlas.com");

            using (var policyResponse = await SendAsync(administrator, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/policy", null))
            {
                Assert.Equal(HttpStatusCode.OK, policyResponse.StatusCode);
                previousPolicy = JsonSerializer.Deserialize<JsonElement>(await policyResponse.Content.ReadAsStringAsync());
            }
            using (var setPolicy = await SendAsync(administrator, HttpMethod.Put,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/policy",
                       new { AdjustmentApprovalMode = "ApprovalRequired", SeparationOfDuties = true, OperationalCutoffDate = (DateOnly?)null }))
                Assert.Equal(HttpStatusCode.OK, setPolicy.StatusCode);

            using (var create = await SendAsync(creatorActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts",
                       new { WarehouseId = fixture.SourceWarehouseId, Mode = "Simple", LocationScopeId = fixture.SourceLocationId }))
            {
                Assert.Equal(HttpStatusCode.Created, create.StatusCode);
                countId = JsonSerializer.Deserialize<JsonElement>(await create.Content.ReadAsStringAsync()).GetProperty("id").GetGuid();
            }

            var allLines = new List<JsonElement>();
            var page = 1;
            int total;
            do
            {
                using var response = await SendAsync(creatorActor, HttpMethod.Get,
                    $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/lines?page={page}&pageSize=100", null);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var document = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
                allLines.AddRange(document.GetProperty("items").EnumerateArray().Select(item => item.Clone()));
                total = document.GetProperty("totalCount").GetInt32();
                page++;
            } while (allLines.Count < total);

            var target = allLines.FirstOrDefault(item => item.GetProperty("productVariantId").GetGuid() == fixture.ProductVariantId
                && item.GetProperty("expected").GetDecimal() > 1m);
            Assert.NotEqual(default, target);
            var entries = allLines.Select(item => new
            {
                LineId = item.GetProperty("id").GetGuid(),
                CountedBaseQuantity = item.GetProperty("expected").GetDecimal()
                    - (item.GetProperty("id").GetGuid() == target.GetProperty("id").GetGuid() ? 1m : 0m)
            }).ToArray();
            foreach (var chunk in entries.Chunk(500))
            {
                using var entry = await SendAsync(creatorActor, HttpMethod.Post,
                    $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/entries", new { Lines = chunk });
                Assert.Equal(HttpStatusCode.OK, entry.StatusCode);
            }
            using (var submit = await SendAsync(creatorActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/submit", new { }))
                Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
            using (var approve = await SendAsync(reviewerActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/approve", new { }))
                Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
            using (var pendingExport = await SendAsync(reviewerActor, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/variance/export", null))
            {
                Assert.Equal(HttpStatusCode.BadRequest, pendingExport.StatusCode);
                using var error = JsonDocument.Parse(await pendingExport.Content.ReadAsStringAsync());
                Assert.Equal("inventory.count_not_posted", error.RootElement.GetProperty("code").GetString());
            }

            await RevokeRoleAsync(admin, fixture.TenantId, postingRoleId, poster.MembershipId);
            var countPostingKey = $"count-post-retry-{Guid.CreateVersion7():N}";
            using (var revokedPost = await SendAsync(posterActor, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/post", new { }, countPostingKey))
                Assert.Equal(HttpStatusCode.Forbidden, revokedPost.StatusCode);
            Assert.Equal(0L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_document_id=$3", fixture.TenantId, fixture.EntityId, countId.Value));

            await GrantRoleAsync(admin, fixture.TenantId, reauthorizedPostingRoleId, poster.MembershipId, "LegalEntity", fixture.EntityId,
                "inventory.count.post");
            using var reauthorizedReviewer = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            await LoginAsync(reauthorizedReviewer, "staff-028@atlas.com");
            using (var recoveredPost = await SendAsync(reauthorizedReviewer, HttpMethod.Post,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/post", new { }, countPostingKey))
            {
                var body = await recoveredPost.Content.ReadAsStringAsync();
                Assert.True(recoveredPost.StatusCode == HttpStatusCode.OK,
                    $"Approved count posting failed after valid reauthorization: {recoveredPost.StatusCode}: {body}");
            }
            Assert.Equal(1L, await CountAsync(admin, fixture.TenantId,
                "select count(*) from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_document_id=$3", fixture.TenantId, fixture.EntityId, countId.Value));
            using (var postedExport = await SendAsync(reviewerActor, HttpMethod.Get,
                       $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/counts/{countId:D}/variance/export", null))
            {
                Assert.Equal(HttpStatusCode.OK, postedExport.StatusCode);
                Assert.StartsWith("text/csv", postedExport.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
                var csv = await postedExport.Content.ReadAsStringAsync();
                var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(2, rows.Length);
                Assert.Matches(",\"-1(?:\\.0+)?\"$", rows[1]);
            }
        }
        finally
        {
            try
            {
                if (previousPolicy is { } policy)
                {
                    var mode = policy.GetProperty("adjustmentApprovalMode").GetString();
                    var separationOfDuties = policy.GetProperty("separationOfDuties").GetBoolean();
                    DateOnly? cutoff = policy.GetProperty("operationalCutoffDate").ValueKind == JsonValueKind.String
                        ? DateOnly.Parse(policy.GetProperty("operationalCutoffDate").GetString()!, System.Globalization.CultureInfo.InvariantCulture)
                        : null;
                    using var restorePolicy = await SendAsync(administrator, HttpMethod.Put,
                        $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/policy",
                        new { AdjustmentApprovalMode = mode, SeparationOfDuties = separationOfDuties, OperationalCutoffDate = cutoff });
                }
            }
            finally
            {
                foreach (var roleId in creatorRoleIds) await RevokeRoleAsync(admin, fixture.TenantId, roleId, creator.MembershipId);
                await RevokeRoleAsync(admin, fixture.TenantId, approverRoleId, reviewer.MembershipId);
                await RevokeRoleAsync(admin, fixture.TenantId, postingRoleId, poster.MembershipId);
                await RevokeRoleAsync(admin, fixture.TenantId, reauthorizedPostingRoleId, poster.MembershipId);
            }
        }
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, Guid tenantId, string sql, params object[] values)
    {
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(tenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<decimal> ReadInventoryCarryingValueAsync(NpgsqlConnection connection, Fixture fixture)
    {
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        {
            tenantContext.Parameters.AddWithValue(fixture.TenantId.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("""
            select coalesce(sum(value_delta),0)
            from (
                select value_delta from business_inventory.valuation_entry
                where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3
                union all
                select c.posted_signed_value_delta
                from business_inventory.inventory_value_correction c
                join business_inventory.inventory_value_correction_event e on e.tenant_id=c.tenant_id
                  and e.legal_entity_id=c.legal_entity_id and e.correction_id=c.id and e.event_type='Posted'
                where c.tenant_id=$1 and c.legal_entity_id=$2 and c.product_variant_id=$3
            ) value_facts
            """, connection);
        command.Parameters.AddWithValue(fixture.TenantId);
        command.Parameters.AddWithValue(fixture.EntityId);
        command.Parameters.AddWithValue(fixture.ProductVariantId);
        return Convert.ToDecimal(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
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
                   balance.product_variant_id,
                   (select uom_id from foundation_catalog.product_uom where tenant_id=source.tenant_id and variant_id=balance.product_variant_id and is_base and status='Active' order by effective_from desc limit 1),
                   (select id from platform.legal_entity where tenant_id=source.tenant_id and id<>source.legal_entity_id order by id limit 1)
            from business_inventory.warehouse source
            join business_inventory.stock_balance balance on balance.tenant_id=source.tenant_id and balance.legal_entity_id=source.legal_entity_id and balance.warehouse_id=source.id and balance.stock_status='Available' and balance.on_hand_base_quantity-balance.reserved_base_quantity>1
            where source.tenant_id=(select id from platform.tenant where slug='atlas-trading') and source.branch_id is not null
            order by source.code, balance.product_variant_id limit 1
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "The seeded Atlas transfer authorization fixture is missing.");
        return new((Guid)reader[0], (Guid)reader[1], (Guid)reader[2], (Guid)reader[3], (Guid)reader[4],
            Guid.Empty, Guid.Empty, (Guid)reader[5], (Guid)reader[6], (Guid)reader[7], DateOnly.FromDateTime(DateTime.UtcNow));
    }

    private static async Task<Fixture> ReadValuedReceiptFixtureAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("""
            select source.tenant_id, source.legal_entity_id, source.branch_id, source.id, source.default_location_id,
                   profile.product_variant_id,
                   (select pu.uom_id from foundation_catalog.product_uom pu where pu.tenant_id=source.tenant_id and pu.variant_id=profile.product_variant_id and pu.is_base and pu.status='Active' order by pu.effective_from desc limit 1),
                   (select id from platform.legal_entity where tenant_id=source.tenant_id and id<>source.legal_entity_id order by id limit 1)
            from business_inventory.warehouse source
            join business_inventory.product_inventory_profile profile on profile.tenant_id=source.tenant_id and profile.legal_entity_id=source.legal_entity_id and profile.valuation_mode='Perpetual' and profile.tracking_mode='Quantity' and profile.inventory_state='StockTracked'
            where source.tenant_id=(select id from platform.tenant where slug='atlas-trading') and source.branch_id is not null
            order by source.code, profile.product_variant_id limit 1
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "The seeded Atlas valued, quantity-tracked receipt fixture is missing.");
        return new((Guid)reader[0], (Guid)reader[1], (Guid)reader[2], (Guid)reader[3], (Guid)reader[4],
            Guid.Empty, Guid.Empty, (Guid)reader[5], (Guid)reader[6], (Guid)reader[7], DateOnly.FromDateTime(DateTime.UtcNow));
    }

    private static async Task<Guid> CreateBranchlessWarehouseAsync(HttpClient administrator, Fixture fixture)
    {
        using var response = await SendAsync(administrator, HttpMethod.Post,
            $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/warehouses",
            new { Code = $"AUTH-{Guid.CreateVersion7():N}", Name = "Acceptance destination", LocationMode = "WarehouseOnly", BranchId = (Guid?)null });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Branchless destination creation failed: {response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> ReadDefaultLocationAsync(HttpClient administrator, Fixture fixture)
    {
        using var response = await SendAsync(administrator, HttpMethod.Get,
            $"/api/v1/inventory/legal-entities/{fixture.EntityId:D}/warehouses", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        return body.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == fixture.DestinationWarehouseId)
            .GetProperty("defaultLocationId").GetGuid();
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
        var password = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD") ?? "TodirDev2026!";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, string? idempotencyKey = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        if (!string.IsNullOrWhiteSpace(idempotencyKey)) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private sealed record Fixture(Guid TenantId, Guid EntityId, Guid SourceBranchId, Guid SourceWarehouseId, Guid SourceLocationId,
        Guid DestinationWarehouseId, Guid DestinationLocationId, Guid ProductVariantId, Guid UomId, Guid OtherEntityId, DateOnly Today);
}
