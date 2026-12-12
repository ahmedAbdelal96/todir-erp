extern alias DbMigratorAssembly;

using Npgsql;
using Xunit;
using InventoryBalanceRebuilder = DbMigratorAssembly::DbMigrator.InventoryBalanceRebuilder;

namespace KernelIntegrationTests;

[Collection("Inventory owner financial acceptance")]
public sealed class InventoryBalanceRebuilderAcceptanceTests
{
    private static readonly Guid TenantId = Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b");
    private static readonly Guid LegalEntityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly string[] LocalDatabaseHosts = ["localhost", "127.0.0.1", "::1"];

    [Fact(DisplayName = "IN34 Inventory balance rebuild repairs stale and missing projections while preserving reservations")]
    public async Task RebuildRepairsProjectionAndIsIdempotent()
    {
        var connectionString = RequireDisposableConnection();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await SetTenantAsync(connection);

        var position = await ReadReservedPositionAsync(connection);
        Assert.True(position.OnHand >= position.Reserved && position.Reserved > 0m,
            "The disposable canonical seed must provide one movement-backed active reservation for this recovery oracle.");
        var staleId = Guid.CreateVersion7();
        try
        {
        await ExecuteAsync(connection, "update business_inventory.reservation_allocation set quantity=$4 where tenant_id=$1 and legal_entity_id=$2 and reservation_id=$3 and id=$5",
            TenantId, LegalEntityId, position.ReservationId, position.OnHand + 1m, position.AllocationId);
        var beforeFailure = await ReadBalanceAsync(connection, position);
        await Assert.ThrowsAsync<InvalidOperationException>(() => InventoryBalanceRebuilder.RunAsync(connection, TenantId, LegalEntityId));
        Assert.Equal(beforeFailure, await ReadBalanceAsync(connection, position));
        await ExecuteAsync(connection, "update business_inventory.reservation_allocation set quantity=$4 where tenant_id=$1 and legal_entity_id=$2 and reservation_id=$3 and id=$5",
            TenantId, LegalEntityId, position.ReservationId, position.AllocationQuantity, position.AllocationId);

        await ExecuteAsync(connection, "update business_inventory.stock_balance set on_hand_base_quantity=$9,reserved_base_quantity=0,last_movement_sequence=0 where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6 and lot_id is not distinct from $7::uuid and serial_id is not distinct from $8::uuid",
            TenantId, LegalEntityId, position.ProductVariantId, position.WarehouseId, position.LocationId, position.StockStatus,
            position.LotId, position.SerialId, position.OnHand + 5m);

        var staleRepairCount = await InventoryBalanceRebuilder.RunAsync(connection, TenantId, LegalEntityId);
        Assert.True(staleRepairCount > 0);
        var repaired = await ReadBalanceAsync(connection, position);
        Assert.Equal(position.OnHand, repaired.OnHand);
        Assert.Equal(position.Reserved, repaired.Reserved);
        Assert.Equal(position.LastSequence, repaired.LastSequence);

        await ExecuteAsync(connection, "delete from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6 and lot_id is not distinct from $7::uuid and serial_id is not distinct from $8::uuid",
            TenantId, LegalEntityId, position.ProductVariantId, position.WarehouseId, position.LocationId, position.StockStatus, position.LotId, position.SerialId);
        var missingRepairCount = await InventoryBalanceRebuilder.RunAsync(connection, TenantId, LegalEntityId);
        Assert.True(missingRepairCount > 0);
        var recreated = await ReadBalanceAsync(connection, position);
        Assert.Equal(repaired.OnHand, recreated.OnHand);
        Assert.Equal(repaired.Reserved, recreated.Reserved);
        Assert.Equal(repaired.LastSequence, recreated.LastSequence);
        Assert.Equal(0, await InventoryBalanceRebuilder.RunAsync(connection, TenantId, LegalEntityId));

        var movementFree = await FindMovementFreePositionAsync(connection);
        await ExecuteAsync(connection, "insert into business_inventory.stock_balance(tenant_id,id,legal_entity_id,product_variant_id,warehouse_id,location_id,stock_status,on_hand_base_quantity,reserved_base_quantity,version,last_movement_sequence) values($1,$2,$3,$4,$5,$6,'Available',9,0,1,77)",
            TenantId, staleId, LegalEntityId, movementFree.ProductVariantId, movementFree.WarehouseId, movementFree.LocationId);
        Assert.Equal(1, await InventoryBalanceRebuilder.RunAsync(connection, TenantId, LegalEntityId));
        var cleared = await ReadStaleBalanceAsync(connection, staleId);
        Assert.Equal(0m, cleared.OnHand);
        Assert.Equal(0m, cleared.Reserved);
        Assert.Equal(0L, cleared.LastSequence);
        await ExecuteAsync(connection, "delete from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            TenantId, LegalEntityId, staleId);
        await ExecuteAsync(connection, "update business_inventory.stock_balance set id=$9,version=$10 where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6 and lot_id is not distinct from $7::uuid and serial_id is not distinct from $8::uuid",
            TenantId, LegalEntityId, position.ProductVariantId, position.WarehouseId, position.LocationId, position.StockStatus,
            position.LotId, position.SerialId, position.BalanceId, position.BalanceVersion);
        Assert.Equal(position.InitialBalance, await ReadBalanceAsync(connection, position));
        }
        finally
        {
            await ExecuteAsync(connection, "update business_inventory.reservation_allocation set quantity=$4 where tenant_id=$1 and legal_entity_id=$2 and reservation_id=$3 and id=$5",
                TenantId, LegalEntityId, position.ReservationId, position.AllocationQuantity, position.AllocationId);
            await ExecuteAsync(connection, "delete from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and id=$3",
                TenantId, LegalEntityId, staleId);
            await ExecuteAsync(connection, """
                insert into business_inventory.stock_balance(tenant_id,id,legal_entity_id,product_variant_id,warehouse_id,location_id,stock_status,lot_id,serial_id,on_hand_base_quantity,reserved_base_quantity,version,last_movement_sequence)
                values($1,$9,$2,$3,$4,$5,$6,$7,$8,$10,$11,$13,$12)
                on conflict (tenant_id,legal_entity_id,product_variant_id,warehouse_id,location_id,stock_status,lot_id,serial_id)
                do update set id=excluded.id,on_hand_base_quantity=excluded.on_hand_base_quantity,
                    reserved_base_quantity=excluded.reserved_base_quantity,version=excluded.version,
                    last_movement_sequence=excluded.last_movement_sequence
                """,
                TenantId, LegalEntityId, position.ProductVariantId, position.WarehouseId, position.LocationId, position.StockStatus,
                position.LotId, position.SerialId, position.InitialBalance.Id, position.InitialBalance.OnHand,
                position.InitialBalance.Reserved, position.InitialBalance.LastSequence, position.InitialBalance.Version);
        }
    }

    private static async Task<Position> ReadReservedPositionAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("""
            with movement_totals as (
                select product_variant_id,warehouse_id,location_id,stock_status,lot_id,serial_id,
                       sum(signed_base_quantity)::numeric(20,6) as on_hand,max(sequence)::bigint as last_sequence
                from business_inventory.stock_movement_entry
                where tenant_id=$1 and legal_entity_id=$2
                group by product_variant_id,warehouse_id,location_id,stock_status,lot_id,serial_id
            ), active_allocations as (
                select r.product_variant_id,a.warehouse_id,a.location_id,a.stock_status,a.lot_id,a.serial_id,
                       sum(a.quantity) over(partition by r.product_variant_id,a.warehouse_id,a.location_id,a.stock_status,a.lot_id,a.serial_id)::numeric(20,6) as reserved,
                       r.id as reservation_id,a.id as allocation_id,a.quantity as allocation_quantity
                from business_inventory.reservation r
                join business_inventory.reservation_allocation a on a.tenant_id=r.tenant_id and a.legal_entity_id=r.legal_entity_id and a.reservation_id=r.id
                where r.tenant_id=$1 and r.legal_entity_id=$2 and r.status='Active'
            )
            select a.product_variant_id,a.warehouse_id,a.location_id,a.stock_status,a.lot_id,a.serial_id,
                   m.on_hand,m.last_sequence,a.reserved,a.reservation_id,a.allocation_id,a.allocation_quantity,b.id,b.version,
                   b.on_hand_base_quantity,b.reserved_base_quantity,b.last_movement_sequence
            from active_allocations a
            join movement_totals m on m.product_variant_id=a.product_variant_id and m.warehouse_id=a.warehouse_id
              and m.location_id=a.location_id and m.stock_status=a.stock_status
              and m.lot_id is not distinct from a.lot_id and m.serial_id is not distinct from a.serial_id
            join business_inventory.stock_balance b on b.tenant_id=$1 and b.legal_entity_id=$2
              and b.product_variant_id=a.product_variant_id and b.warehouse_id=a.warehouse_id and b.location_id=a.location_id
              and b.stock_status=a.stock_status and b.lot_id is not distinct from a.lot_id and b.serial_id is not distinct from a.serial_id
            where m.on_hand>=a.reserved
            order by a.reservation_id,a.allocation_id limit 1
            """, connection);
        command.Parameters.AddWithValue(TenantId); command.Parameters.AddWithValue(LegalEntityId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "A seeded active reservation must be backed by canonical movement history.");
        return new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetGuid(5),
            reader.GetDecimal(6), reader.GetInt64(7), reader.GetDecimal(8), reader.GetGuid(9), reader.GetGuid(10), reader.GetDecimal(11),
            reader.GetGuid(12), reader.GetInt64(13), new(reader.GetGuid(12), reader.GetDecimal(14), reader.GetDecimal(15), reader.GetInt64(16), reader.GetInt64(13)));
    }

    private static async Task<(Guid ProductVariantId, Guid WarehouseId, Guid LocationId)> FindMovementFreePositionAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("""
            select p.product_variant_id,w.id,l.id
            from business_inventory.product_inventory_profile p
            join business_inventory.warehouse w on w.tenant_id=p.tenant_id and w.legal_entity_id=p.legal_entity_id and w.status='Active'
            join business_inventory.location l on l.tenant_id=w.tenant_id and l.legal_entity_id=w.legal_entity_id and l.warehouse_id=w.id and l.status='Active'
            where p.tenant_id=$1 and p.legal_entity_id=$2 and p.status='Active' and p.tracking_mode='Quantity'
              and not exists(select 1 from business_inventory.stock_movement_entry m where m.tenant_id=p.tenant_id and m.legal_entity_id=p.legal_entity_id and m.product_variant_id=p.product_variant_id and m.warehouse_id=w.id and m.location_id=l.id and m.stock_status='Available' and m.lot_id is null and m.serial_id is null)
              and not exists(select 1 from business_inventory.stock_balance b where b.tenant_id=p.tenant_id and b.legal_entity_id=p.legal_entity_id and b.product_variant_id=p.product_variant_id and b.warehouse_id=w.id and b.location_id=l.id and b.stock_status='Available' and b.lot_id is null and b.serial_id is null)
            order by p.product_variant_id,w.id,l.id limit 1
            """, connection);
        command.Parameters.AddWithValue(TenantId); command.Parameters.AddWithValue(LegalEntityId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "The fixture must provide a valid movement-free position for stale-row cleanup.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2));
    }

    private static async Task<Balance> ReadBalanceAsync(NpgsqlConnection connection, Position position)
    {
        await using var command = new NpgsqlCommand("select id,on_hand_base_quantity,reserved_base_quantity,last_movement_sequence,version from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3 and warehouse_id=$4 and location_id=$5 and stock_status=$6 and lot_id is not distinct from $7::uuid and serial_id is not distinct from $8::uuid", connection);
        command.Parameters.AddWithValue(TenantId); command.Parameters.AddWithValue(LegalEntityId); command.Parameters.AddWithValue(position.ProductVariantId);
        command.Parameters.AddWithValue(position.WarehouseId); command.Parameters.AddWithValue(position.LocationId); command.Parameters.AddWithValue(position.StockStatus);
        command.Parameters.AddWithValue(position.LotId ?? (object)DBNull.Value); command.Parameters.AddWithValue(position.SerialId ?? (object)DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync());
        return new(reader.GetGuid(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetInt64(3), reader.GetInt64(4));
    }

    private static async Task<Balance> ReadStaleBalanceAsync(NpgsqlConnection connection, Guid id)
    {
        await using var command = new NpgsqlCommand("select on_hand_base_quantity,reserved_base_quantity,last_movement_sequence from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection);
        command.Parameters.AddWithValue(TenantId); command.Parameters.AddWithValue(LegalEntityId); command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync());
        return new(Guid.Empty, reader.GetDecimal(0), reader.GetDecimal(1), reader.GetInt64(2), 0);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object?[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        command.Parameters.AddWithValue(TenantId.ToString("D"));
        await command.ExecuteNonQueryAsync();
    }

    private static string RequireDisposableConnection()
    {
        var connection = Environment.GetEnvironmentVariable("TODIR_INVENTORY_REBUILD_ADMIN_CONNECTION");
        var testId = Environment.GetEnvironmentVariable("TODIR_INVENTORY_REBUILD_TEST_ID");
        Assert.False(string.IsNullOrWhiteSpace(connection), "Run IN34 through disposable-postgres-acceptance.ps1; the dedicated administrative connection is required.");
        Assert.Matches("^[a-z0-9][a-z0-9-]{2,47}$", testId ?? string.Empty);
        var builder = new NpgsqlConnectionStringBuilder(connection);
        var expectedDatabase = "acceptance_" + testId!.Replace('-', '_');
        Assert.Contains(builder.Host, LocalDatabaseHosts, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expectedDatabase, builder.Database);
        Assert.Equal("postgres", builder.Username, ignoreCase: true);
        Assert.InRange(builder.Port, 1, 65535);
        return builder.ConnectionString;
    }

    private sealed record Position(Guid ProductVariantId, Guid WarehouseId, Guid LocationId, string StockStatus,
        Guid? LotId, Guid? SerialId, decimal OnHand, long LastSequence, decimal Reserved, Guid ReservationId, Guid AllocationId,
        decimal AllocationQuantity, Guid BalanceId, long BalanceVersion, Balance InitialBalance);
    private sealed record Balance(Guid Id, decimal OnHand, decimal Reserved, long LastSequence, long Version);
}
