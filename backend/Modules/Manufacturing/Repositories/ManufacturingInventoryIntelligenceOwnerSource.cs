using System.Data;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Contracts.Catalog;
using Shared.Primitives.Identifiers;

namespace Modules.Manufacturing.Repositories;

/// <summary>Read-only released production material requirements from Manufacturing's own records.</summary>
public sealed class ManufacturingInventoryIntelligenceOwnerSource(NpgsqlDataSource dataSource, ICatalogCapabilities catalog)
    : IInventoryIntelligenceProductionDemandReadCapability
{
    public async Task<IInventoryIntelligenceDemandReadSession> BeginReadSessionAsync(TenantId tenantId,
        InventoryIntelligenceDemandQuery query, CancellationToken cancellationToken = default)
    {
        if (query.LegalEntityId == Guid.Empty || query.ToDate < query.FromDate || query.PageSize is < 1 or > 500 || query.BranchId is not null)
            throw new ArgumentException("analysis.manufacturing_demand_scope_unsupported", nameof(query));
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
            await using var snapshotCommand = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var snapshot = Convert.ToString(await snapshotCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture)
                ?? throw new InvalidOperationException("analysis.manufacturing_demand_snapshot_missing");
            const string predicate = "o.tenant_id=$1 and o.legal_entity_id=$2 and o.state in ('Released','InProgress') and r.required_qty-r.issued_qty>0";
            long population;
            await using (var count = new NpgsqlCommand($"select count(*) from business_manufacturing.production_order o join business_manufacturing.production_material_requirement r on r.tenant_id=o.tenant_id and r.production_order_id=o.id where {predicate}", connection, transaction))
            {
                count.Parameters.AddWithValue(tenantId.Value); count.Parameters.AddWithValue(query.LegalEntityId);
                population = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }
            return new Session(connection, transaction, tenantId, query, snapshot, population, catalog);
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant,
        InventoryIntelligenceDemandQuery query, string snapshot, long population, ICatalogCapabilities catalog) : IInventoryIntelligenceDemandReadSession
    {
        private bool disposed;
        public string SnapshotId => snapshot;

        public async Task<InventoryIntelligenceDemandPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Guid? after = null;
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!Guid.TryParse(cursor, out var parsed) || parsed == Guid.Empty) throw new ArgumentException("analysis.manufacturing_demand_cursor_invalid", nameof(cursor));
                after = parsed;
            }
            const string sql = "select o.id,r.id,r.product_variant_id,r.need_by,r.required_qty-r.issued_qty,r.uom_code,o.number from business_manufacturing.production_order o join business_manufacturing.production_material_requirement r on r.tenant_id=o.tenant_id and r.production_order_id=o.id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.state in ('Released','InProgress') and r.required_qty-r.issued_qty>0 and ($3::uuid is null or r.id>$3) order by r.id limit $4";
            var raw = new List<(Guid OrderId, Guid RequirementId, Guid ProductId, DateOnly? NeedDate, decimal Quantity, string Uom, string Number)>();
            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(query.LegalEntityId);
                command.Parameters.AddWithValue(after is { } id ? id : DBNull.Value); command.Parameters.AddWithValue(query.PageSize + 1);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) raw.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3), reader.GetDecimal(4), reader.GetString(5), reader.GetString(6)));
            }
            var hasMore = raw.Count > query.PageSize;
            if (hasMore) raw.RemoveAt(raw.Count - 1);
            var productIds = raw.Select(x => x.ProductId).Distinct().ToArray();
            var uoms = productIds.Length == 0 ? new Dictionary<Guid, IReadOnlyList<CatalogAllowedUom>>() : await catalog.GetAllowedUomsBatchAsync(tenant, productIds, DateTimeOffset.UtcNow, query.LegalEntityId, cancellationToken);
            var facts = new List<InventoryIntelligenceDemandFact>(raw.Count);
            var unprovenUnitLines = 0;
            foreach (var line in raw)
            {
                if (!uoms.TryGetValue(line.ProductId, out var allowed)) throw new InvalidOperationException("analysis.manufacturing_demand_uom_unavailable");
                var entered = allowed.FirstOrDefault(x => string.Equals(x.UnitCode, line.Uom, StringComparison.OrdinalIgnoreCase));
                var baseUnit = allowed.SingleOrDefault(x => x.IsBase);
                if (entered is null || baseUnit is null) throw new InvalidOperationException("analysis.manufacturing_demand_uom_unavailable");
                if (!string.Equals(entered.UnitCode, baseUnit.UnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    unprovenUnitLines++;
                    continue;
                }
                facts.Add(new(line.OrderId, line.RequirementId, line.ProductId, null, line.NeedDate,
                    decimal.Round(line.Quantity * entered.FactorToBase, 6, MidpointRounding.ToEven), baseUnit.UnitCode,
                    $"ProductionOrder:{line.Number}", "ManufacturingMaterialRequirement"));
            }
            return new(facts, hasMore ? raw[^1].RequirementId.ToString("D") : null, !hasMore, population, snapshot,
                DateTimeOffset.UtcNow, "RepeatableRead", true, true, false,
                unprovenUnitLines == 0 ? [] : [$"analysis.manufacturing_demand_uom_snapshot_unavailable:{unprovenUnitLines}"]);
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
