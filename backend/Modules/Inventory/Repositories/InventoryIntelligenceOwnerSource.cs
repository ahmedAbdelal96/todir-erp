using System.Data;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory.Repositories;

/// <summary>Read-only, repeatable-read inventory facts exposed by their owning module.</summary>
public sealed class InventoryIntelligenceOwnerSource(NpgsqlDataSource dataSource) : IInventoryIntelligenceReadCapability
{
    public async Task<bool> IsScopeValidAsync(TenantId tenantId, Guid legalEntityId, Guid? branchId, Guid? warehouseId, CancellationToken cancellationToken = default)
    {
        if (legalEntityId == Guid.Empty) return false;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await using (var setTenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        { setTenant.Parameters.AddWithValue(tenantId.Value.ToString("D")); await setTenant.ExecuteNonQueryAsync(cancellationToken); }
        await using var command = new NpgsqlCommand("select exists(select 1 from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and status='Active' and ($3::uuid is null or id=$3) and ($4::uuid is null or branch_id=$4))", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(warehouseId is { } warehouse ? warehouse : DBNull.Value);
        command.Parameters.AddWithValue(branchId is { } branch ? branch : DBNull.Value);
        return (bool?)await command.ExecuteScalarAsync(cancellationToken) ?? false;
    }

    public async Task<IInventoryIntelligenceReadSession> BeginReadSessionAsync(TenantId tenantId,
        InventoryIntelligenceQuery query, CancellationToken cancellationToken = default)
    {
        if (query.LegalEntityId == Guid.Empty || query.ToDate < query.FromDate || query.PageSize is < 1 or > 500)
            throw new ArgumentException("inventory.analysis_scope_invalid", nameof(query));

        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
                await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            {
                tenant.Parameters.AddWithValue(tenantId.Value.ToString("D"));
                await tenant.ExecuteNonQueryAsync(cancellationToken);
            }
            string snapshot;
            await using (var identity = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction))
                snapshot = Convert.ToString(await identity.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture)
                    ?? throw new InvalidOperationException("inventory.analysis_snapshot_missing");
            var countSql = "select count(*) from business_inventory.stock_balance b join business_inventory.warehouse w on w.tenant_id=b.tenant_id and w.legal_entity_id=b.legal_entity_id and w.id=b.warehouse_id where b.tenant_id=$1 and b.legal_entity_id=$2 and ($3::uuid is null or w.branch_id=$3) and ($4::uuid is null or b.warehouse_id=$4) and (b.on_hand_base_quantity<>0 or b.reserved_base_quantity<>0)";
            long count;
            await using (var countCommand = new NpgsqlCommand(countSql, connection, transaction))
            {
                countCommand.Parameters.AddWithValue(tenantId.Value); countCommand.Parameters.AddWithValue(query.LegalEntityId);
                countCommand.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                countCommand.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                count = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }
            return new Session(connection, transaction, tenantId, query, snapshot, count);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant,
        InventoryIntelligenceQuery query, string snapshot, long populationCount) : IInventoryIntelligenceReadSession
    {
        private bool disposed;
        public string SnapshotId => snapshot;

        public async Task<InventoryIntelligencePage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor) && (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty))
                throw new ArgumentException("inventory.analysis_cursor_invalid", nameof(cursor));
            else if (!string.IsNullOrWhiteSpace(cursor)) after = Guid.Parse(cursor);

            const string sql = """
                select b.id,b.product_variant_id,b.warehouse_id,w.name,w.branch_id,b.stock_status,
                       b.on_hand_base_quantity,b.reserved_base_quantity,
                       case when b.stock_status='Available' and (lot.expires_on is null or lot.expires_on >= $7) then greatest(0,b.on_hand_base_quantity-b.reserved_base_quantity) else 0 end,
                       b.lot_id,lot.lot_number,lot.expires_on,p.valuation_mode,case when $10::boolean then cs.carrying_value end,case when $10::boolean then cs.currency_code end,coalesce(cs.costing_method,p.costing_method,''),
                       0::numeric,0::numeric,0::numeric,null::date,b.version,0::bigint
                from business_inventory.stock_balance b
                join business_inventory.warehouse w on w.tenant_id=b.tenant_id and w.legal_entity_id=b.legal_entity_id and w.id=b.warehouse_id
                join business_inventory.product_inventory_profile p on p.tenant_id=b.tenant_id and p.legal_entity_id=b.legal_entity_id and p.product_variant_id=b.product_variant_id
                left join business_inventory.lot lot on lot.tenant_id=b.tenant_id and lot.legal_entity_id=b.legal_entity_id and lot.id=b.lot_id
                left join business_inventory.cost_state cs on cs.tenant_id=b.tenant_id and cs.legal_entity_id=b.legal_entity_id and cs.product_variant_id=b.product_variant_id
                where b.tenant_id=$1 and b.legal_entity_id=$2 and ($5::uuid is null or b.warehouse_id=$5)
                  and ($6::uuid is null or w.branch_id=$6) and ($8::uuid is null or b.id>$8)
                  and (b.on_hand_base_quantity<>0 or b.reserved_base_quantity<>0)
                order by b.id limit $9
                """;
            var rows = new List<InventoryIntelligencePositionFact>(query.PageSize);
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
                command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(query.AsOfDate); command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value);
                command.Parameters.AddWithValue(query.PageSize + 1); command.Parameters.AddWithValue(query.IncludeValuation);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                    rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4),
                        reader.GetString(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetDecimal(8), string.Empty,
                        reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.IsDBNull(10) ? null : reader.GetString(10), reader.IsDBNull(11) ? null : reader.GetFieldValue<DateOnly>(11),
                        reader.GetString(12) == "Perpetual", reader.IsDBNull(13) ? null : reader.GetDecimal(13), reader.IsDBNull(14) ? null : reader.GetString(14).Trim(), reader.GetString(15),
                        reader.GetDecimal(16), reader.GetDecimal(17), reader.GetDecimal(18), reader.IsDBNull(19) ? null : reader.GetFieldValue<DateOnly>(19), reader.GetInt64(20), reader.GetInt64(21)));
            }
            var hasMore = rows.Count > query.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            return new(rows, hasMore ? rows[^1].BalanceId.ToString("D") : null, !hasMore,
                populationCount, [], snapshot, DateTimeOffset.UtcNow, "RepeatableRead", true, true, false, null);
        }

        public async Task<InventoryIntelligenceActivityPage> ReadActivityPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty)
                    throw new ArgumentException("inventory.analysis_activity_cursor_invalid", nameof(cursor));
                after = parsed;
            }
            const string scoped = "m.tenant_id=$1 and m.legal_entity_id=$2 and m.operational_date between $3 and $4 and ($5::uuid is null or m.warehouse_id=$5) and ($6::uuid is null or exists(select 1 from business_inventory.warehouse mw where mw.tenant_id=m.tenant_id and mw.legal_entity_id=m.legal_entity_id and mw.id=m.warehouse_id and mw.branch_id=$6)) and o.status='Confirmed'";
            long population;
            await using (var count = new NpgsqlCommand($"select count(distinct m.product_variant_id) from business_inventory.stock_movement_entry m join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.legal_entity_id=m.legal_entity_id and o.id=m.operation_id where {scoped} and (o.operation_type in ('Issue','Return','Adjustment','Reversal'))", connection, transaction))
            {
                count.Parameters.AddWithValue(tenant.Value); count.Parameters.AddWithValue(query.LegalEntityId);
                count.Parameters.AddWithValue(query.FromDate); count.Parameters.AddWithValue(query.ToDate);
                count.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                count.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                population = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }
            const string sql = """
                select m.product_variant_id,
                       coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Issue' and m.movement_type='Issue'),0),
                       coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Return' and o.source_module in ('sales','manufacturing')),0),
                       coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Reversal' and original.operation_type='Issue'),0),
                       greatest(0,coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Issue' and m.movement_type='Issue'),0)
                           -coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Return' and o.source_module in ('sales','manufacturing')),0)
                           -coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Reversal' and original.operation_type='Issue'),0)),
                       coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Adjustment'),0),
                       count(*) filter(where o.operation_type='Issue' and m.movement_type='Issue'),
                       max(m.operational_date) filter(where o.operation_type='Issue' and m.movement_type='Issue')
                from business_inventory.stock_movement_entry m
                join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.legal_entity_id=m.legal_entity_id and o.id=m.operation_id
                left join business_inventory.inventory_operation original on original.tenant_id=o.tenant_id and original.legal_entity_id=o.legal_entity_id and original.id=o.reversal_of_id
                where m.tenant_id=$1 and m.legal_entity_id=$2 and m.operational_date between $3 and $4
                  and ($5::uuid is null or m.warehouse_id=$5)
                  and ($6::uuid is null or exists(select 1 from business_inventory.warehouse mw where mw.tenant_id=m.tenant_id and mw.legal_entity_id=m.legal_entity_id and mw.id=m.warehouse_id and mw.branch_id=$6))
                  and o.status='Confirmed' and o.operation_type in ('Issue','Return','Adjustment','Reversal')
                  and ($7::uuid is null or m.product_variant_id>$7)
                group by m.product_variant_id order by m.product_variant_id limit $8
                """;
            var rows = new List<InventoryIntelligenceActivityFact>(query.PageSize);
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
                command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value); command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) rows.Add(new(reader.GetGuid(0), reader.GetDecimal(1), reader.GetDecimal(2),
                    reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5), reader.GetInt64(6), reader.IsDBNull(7) ? null : reader.GetFieldValue<DateOnly>(7)));
            }
            var hasMore = rows.Count > query.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            return new(rows, hasMore ? rows[^1].ProductVariantId.ToString("D") : null, !hasMore, population);
        }

        public async Task<InventoryIntelligenceNegativeStockPage> ReadNegativeStockPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty)
                    throw new ArgumentException("inventory.analysis_negative_cursor_invalid", nameof(cursor));
                after = parsed;
            }
            const string scope = "n.tenant_id=$1 and n.legal_entity_id=$2 and n.condition_status='Active' and ($3::uuid is null or n.warehouse_id=$3) and ($4::uuid is null or w.branch_id=$4)";
            long population;
            await using (var count = new NpgsqlCommand($"select count(*) from business_inventory.negative_stock_condition n join business_inventory.warehouse w on w.tenant_id=n.tenant_id and w.legal_entity_id=n.legal_entity_id and w.id=n.warehouse_id where {scope}", connection, transaction))
            {
                count.Parameters.AddWithValue(tenant.Value); count.Parameters.AddWithValue(query.LegalEntityId);
                count.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                count.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                population = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }
            const string sql = """
                select n.id,n.product_variant_id,n.warehouse_id,w.name,w.branch_id,n.stock_status,n.lot_id,n.serial_id,
                       n.shortfall_base_quantity,n.opened_by_movement_id,n.opened_at
                from business_inventory.negative_stock_condition n
                join business_inventory.warehouse w on w.tenant_id=n.tenant_id and w.legal_entity_id=n.legal_entity_id and w.id=n.warehouse_id
                where n.tenant_id=$1 and n.legal_entity_id=$2 and n.condition_status='Active'
                  and ($3::uuid is null or n.warehouse_id=$3) and ($4::uuid is null or w.branch_id=$4)
                  and ($5::uuid is null or n.id>$5)
                order by n.id limit $6
                """;
            var rows = new List<InventoryIntelligenceNegativeStockFact>(query.PageSize);
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value); command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
                    reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetGuid(6), reader.IsDBNull(7) ? null : reader.GetGuid(7),
                    reader.GetDecimal(8), reader.GetGuid(9), reader.GetFieldValue<DateTimeOffset>(10)));
            }
            var hasMore = rows.Count > query.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            return new(rows, hasMore ? rows[^1].ConditionId.ToString("D") : null, !hasMore, population);
        }

        public async Task<InventoryIntelligenceReservationPage> ReadReservationsPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty) throw new ArgumentException("inventory.analysis_cursor_invalid", nameof(cursor));
                after = parsed;
            }
            const string sql = """
                select r.id,r.product_variant_id,r.warehouse_id,r.source_module,r.source_document_id,r.source_line_id,
                       r.reserved_quantity,r.status,r.expires_at
                from business_inventory.reservation r
                join business_inventory.warehouse w on w.tenant_id=r.tenant_id and w.legal_entity_id=r.legal_entity_id and w.id=r.warehouse_id
                where r.tenant_id=$1 and r.legal_entity_id=$2 and r.status='Active' and r.reserved_quantity>0
                  and ($3::uuid is null or r.warehouse_id=$3) and ($4::uuid is null or w.branch_id=$4)
                  and ($5::uuid is null or r.id>$5)
                order by r.id limit $6
                """;
            var rows = new List<InventoryIntelligenceReservationFact>(query.PageSize);
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value); command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
                    reader.GetString(3), reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetGuid(5), reader.GetDecimal(6), reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8)));
            }
            var hasMore = rows.Count > query.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            return new(rows, hasMore ? rows[^1].ReservationId.ToString("D") : null, !hasMore);
        }

        public async Task<InventoryIntelligenceAdjustmentPatternPage> ReadAdjustmentPatternsPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? afterProduct = null;
            Guid? afterWarehouse = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                var parts = cursor.Split('|');
                if (parts.Length != 2 || !Guid.TryParse(parts[0], out var product) || !Guid.TryParse(parts[1], out var warehouse) ||
                    product == Guid.Empty || warehouse == Guid.Empty)
                    throw new ArgumentException("inventory.analysis_cursor_invalid", nameof(cursor));
                afterProduct = product;
                afterWarehouse = warehouse;
            }

            const string sql = """
                with operation_adjustments as (
                    select m.product_variant_id,m.warehouse_id,w.branch_id,w.name as warehouse_name,o.id as operation_id,
                           max(m.operational_date) as operation_date,sum(abs(m.signed_base_quantity)) as quantity
                    from business_inventory.stock_movement_entry m
                    join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.legal_entity_id=m.legal_entity_id and o.id=m.operation_id
                    join business_inventory.warehouse w on w.tenant_id=m.tenant_id and w.legal_entity_id=m.legal_entity_id and w.id=m.warehouse_id
                    where m.tenant_id=$1 and m.legal_entity_id=$2 and m.operational_date between $3 and $4
                      and ($5::uuid is null or m.warehouse_id=$5)
                      and ($6::uuid is null or w.branch_id=$6)
                      and m.movement_type='Adjustment' and o.operation_type='Adjustment' and o.status='Confirmed'
                      and not exists(select 1 from business_inventory.inventory_operation reversal where reversal.tenant_id=o.tenant_id and reversal.legal_entity_id=o.legal_entity_id and reversal.reversal_of_id=o.id and reversal.status='Confirmed')
                    group by m.product_variant_id,m.warehouse_id,w.branch_id,w.name,o.id
                ), patterns as (
                    select product_variant_id,warehouse_id,branch_id,warehouse_name,count(*)::bigint as operation_count,sum(quantity) as quantity,
                           min(operation_date) as first_date,max(operation_date) as last_date,
                           (array_agg(operation_id order by operation_date desc,operation_id))[1:2] as supporting_ids
                    from operation_adjustments
                    group by product_variant_id,warehouse_id,branch_id,warehouse_name
                )
                select product_variant_id,warehouse_id,branch_id,warehouse_name,operation_count,quantity,first_date,last_date,supporting_ids
                from patterns
                where ($7::uuid is null or (product_variant_id,warehouse_id)>($7,$8))
                order by product_variant_id,warehouse_id limit $9
                """;
            var rows = new List<InventoryIntelligenceAdjustmentPatternFact>(query.PageSize);
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
                command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(afterProduct is { } product ? product : DBNull.Value);
                command.Parameters.AddWithValue(afterWarehouse is { } cursorWarehouse ? cursorWarehouse : DBNull.Value);
                command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetGuid(2),
                    reader.GetString(3), reader.GetInt64(4), reader.GetDecimal(5), string.Empty, reader.GetFieldValue<DateOnly>(6), reader.GetFieldValue<DateOnly>(7),
                    reader.GetFieldValue<Guid[]>(8)));
            }
            var hasMore = rows.Count > query.PageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            var next = hasMore ? $"{rows[^1].ProductVariantId:D}|{rows[^1].WarehouseId:D}" : null;
            return new(rows, next, !hasMore, true);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            try { await transaction.DisposeAsync(); }
            finally { await connection.DisposeAsync(); }
        }
    }
}
