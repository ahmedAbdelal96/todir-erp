using System.Data;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Contracts.Catalog;
using Shared.Primitives.Identifiers;

namespace Modules.Sales.Repositories;

/// <summary>Read-only confirmed Sales order demand for Inventory analysis; it excludes CRM opportunities and POS completed sales.</summary>
public sealed class SalesInventoryIntelligenceOwnerSource(NpgsqlDataSource dataSource, ICatalogCapabilities catalog) : IInventoryIntelligenceDemandReadCapability
{
    public async Task<IInventoryIntelligenceDemandReadSession> BeginReadSessionAsync(TenantId tenantId,
        InventoryIntelligenceDemandQuery query, CancellationToken cancellationToken = default)
    {
        if (query.LegalEntityId == Guid.Empty || query.ToDate < query.FromDate || query.PageSize is < 1 or > 500)
            throw new ArgumentException("analysis.sales_demand_scope_invalid", nameof(query));
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction)) await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            { tenant.Parameters.AddWithValue(tenantId.Value.ToString("D")); await tenant.ExecuteNonQueryAsync(cancellationToken); }
            await using var snapshotCommand = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var snapshot = Convert.ToString(await snapshotCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture)
                ?? throw new InvalidOperationException("analysis.sales_demand_snapshot_missing");
            const string countSql = "select count(*) from business_sales.sales_order o join business_sales.sales_order_line l on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.order_id=o.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.commercial_state='Confirmed' and ($3::uuid is null or o.branch_id=$3) and l.product_variant_id is not null and l.unit_of_measure_id is not null and l.ordered_quantity-l.fulfilled_quantity-l.cancelled_quantity>0";
            await using var count = new NpgsqlCommand(countSql, connection, transaction);
            count.Parameters.AddWithValue(tenantId.Value); count.Parameters.AddWithValue(query.LegalEntityId);
            count.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
            var population = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            long undatedPopulation;
            await using (var undated = new NpgsqlCommand("select count(*) from business_sales.sales_order o join business_sales.sales_order_line l on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.order_id=o.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.commercial_state='Confirmed' and ($3::uuid is null or o.branch_id=$3) and o.requested_delivery_date is null and l.product_variant_id is not null and l.unit_of_measure_id is not null and l.ordered_quantity-l.fulfilled_quantity-l.cancelled_quantity>0", connection, transaction))
            {
                undated.Parameters.AddWithValue(tenantId.Value); undated.Parameters.AddWithValue(query.LegalEntityId);
                undated.Parameters.AddWithValue(query.BranchId is { } undatedBranch ? undatedBranch : DBNull.Value);
                undatedPopulation = Convert.ToInt64(await undated.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }
            return new Session(connection, transaction, catalog, tenantId, query, snapshot, population, undatedPopulation);
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, ICatalogCapabilities catalog,
        TenantId tenant, InventoryIntelligenceDemandQuery query, string snapshot, long population, long undatedPopulation) : IInventoryIntelligenceDemandReadSession
    {
        private bool disposed;
        public string SnapshotId => snapshot;
        public async Task<InventoryIntelligenceDemandPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty) throw new ArgumentException("analysis.sales_demand_cursor_invalid", nameof(cursor));
                after = parsed;
            }
            const string sql = "select o.id,l.id,l.product_variant_id,o.branch_id,o.requested_delivery_date,l.ordered_quantity-l.fulfilled_quantity-l.cancelled_quantity,l.unit_of_measure_id,o.number from business_sales.sales_order o join business_sales.sales_order_line l on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.order_id=o.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.commercial_state='Confirmed' and ($3::uuid is null or o.branch_id=$3) and l.product_variant_id is not null and l.unit_of_measure_id is not null and l.ordered_quantity-l.fulfilled_quantity-l.cancelled_quantity>0 and ($4::uuid is null or l.id>$4) order by l.id limit $5";
            var raw = new List<(Guid DocumentId, Guid LineId, Guid ProductId, Guid? Branch, DateOnly? NeedDate, decimal Quantity, Guid UnitId, string Number)>();
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
                command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value); command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) raw.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4), reader.GetDecimal(5), reader.GetGuid(6), reader.GetString(7)));
            }
            var hasMore = raw.Count > query.PageSize;
            if (hasMore) raw.RemoveAt(raw.Count - 1);
            var productIds = raw.Select(x => x.ProductId).Distinct().ToArray();
            var uoms = productIds.Length == 0 ? new Dictionary<Guid, IReadOnlyList<CatalogAllowedUom>>() : await catalog.GetAllowedUomsBatchAsync(tenant, productIds, DateTimeOffset.UtcNow, query.LegalEntityId, cancellationToken);
            var rows = new List<InventoryIntelligenceDemandFact>(raw.Count);
            var unprovenUnitLines = 0;
            foreach (var line in raw)
            {
                if (!uoms.TryGetValue(line.ProductId, out var allowed)) throw new InvalidOperationException("analysis.sales_demand_uom_unavailable");
                var entered = allowed.FirstOrDefault(x => x.UnitId == line.UnitId);
                var baseUnit = allowed.SingleOrDefault(x => x.IsBase);
                if (entered is null || baseUnit is null) throw new InvalidOperationException("analysis.sales_demand_uom_unavailable");
                if (entered.UnitId != baseUnit.UnitId)
                {
                    unprovenUnitLines++;
                    continue;
                }
                rows.Add(new(line.DocumentId, line.LineId, line.ProductId, line.Branch, (DateOnly?)line.NeedDate,
                    decimal.Round(line.Quantity * entered.FactorToBase, 6, MidpointRounding.ToEven), baseUnit.UnitCode,
                    $"SalesOrder:{line.Number}", "SalesOrder"));
            }
            return new(rows, hasMore ? raw[^1].LineId.ToString("D") : null, !hasMore, population, snapshot,
                DateTimeOffset.UtcNow, "RepeatableRead", true, true, false,
                (undatedPopulation == 0 ? Array.Empty<string>() : [$"analysis.sales_demand_undated_present:{undatedPopulation}"])
                .Concat(unprovenUnitLines == 0 ? [] : [$"analysis.sales_demand_uom_snapshot_unavailable:{unprovenUnitLines}"]).ToArray());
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
