using System.Data;
using Npgsql;
using NpgsqlTypes;
using Shared.Contracts.Purchasing;
using Shared.Primitives.Identifiers;

namespace Modules.Purchasing.Repositories;

/// <summary>
/// Provides a bounded, tenant-scoped view of currently open PO lines. Purchasing
/// deliberately has no supplier-promised date or PO destination in its persisted
/// contract, so those fields are not inferred from order date or other defaults.
/// </summary>
public sealed class PurchasingInventoryIntelligenceOwnerSource(NpgsqlDataSource dataSource, TimeProvider clock)
    : IPurchasingInventoryIntelligenceReadSource
{
    private const int MaximumPageSize = 500;
    private const string EligiblePredicate = """
        o.tenant_id = $1 and o.legal_entity_id = $2
        and o.state in ('Approved','Sent','Open','PartiallyCompleted')
        and l.product_variant_id is not null
        and l.ordered_quantity - l.received_quantity - l.cancelled_quantity - l.closed_short_quantity > 0
        """;

    public async Task<IPurchasingInventoryIntelligenceReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        Guid legalEntityId,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (legalEntityId == Guid.Empty) throw new ArgumentException("A legal entity is required.", nameof(legalEntityId));
        if (pageSize is < 1 or > MaximumPageSize) throw new ArgumentOutOfRangeException(nameof(pageSize), $"Page size must be between 1 and {MaximumPageSize}.");

        var snapshotStartedAt = clock.GetUtcNow();
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        NpgsqlTransaction? transaction = null;
        try
        {
            transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
                await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            {
                tenantContext.Parameters.AddWithValue(tenantId.Value.ToString("D"));
                await tenantContext.ExecuteScalarAsync(cancellationToken);
            }
            await using var snapshotCommand = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var snapshotId = Convert.ToString(await snapshotCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture)
                ?? throw new InvalidOperationException("purchasing.inventory_intelligence_snapshot_missing");
            snapshotStartedAt = clock.GetUtcNow();

            long count;
            await using (var countCommand = new NpgsqlCommand($"""
                select count(*)
                from business_purchasing.purchase_order o
                join business_purchasing.purchase_order_line l
                  on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.purchase_order_id=o.id
                where {EligiblePredicate}
                """, connection, transaction))
            {
                AddScope(countCommand, tenantId, legalEntityId);
                count = (long)(await countCommand.ExecuteScalarAsync(cancellationToken) ?? 0L);
            }

            InventoryIntelligencePurchaseOrderCursor? upperBound = null;
            if (count > 0)
            {
                await using var boundaryCommand = new NpgsqlCommand($"""
                    select o.id,l.id
                    from business_purchasing.purchase_order o
                    join business_purchasing.purchase_order_line l
                      on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.purchase_order_id=o.id
                    where {EligiblePredicate}
                    order by o.id desc,l.id desc
                    limit 1
                    """, connection, transaction);
                AddScope(boundaryCommand, tenantId, legalEntityId);
                await using var reader = await boundaryCommand.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("Purchasing population boundary changed inside a repeatable-read snapshot.");
                upperBound = new(reader.GetGuid(0), reader.GetGuid(1));
            }

            var boundary = new InventoryIntelligencePurchaseOrderBoundary(count, upperBound, snapshotId, snapshotStartedAt, "RepeatableRead", true, true);
            return new ReadSession(connection, transaction, tenantId, legalEntityId, pageSize, boundary);
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            await connection.DisposeAsync();
            throw;
        }
    }

    private static void AddScope(NpgsqlCommand command, TenantId tenantId, Guid legalEntityId)
    {
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(legalEntityId);
    }

    private sealed class ReadSession(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        TenantId tenantId,
        Guid legalEntityId,
        int pageSize,
        InventoryIntelligencePurchaseOrderBoundary boundary) : IPurchasingInventoryIntelligenceReadSession
    {
        private bool disposed;
        public InventoryIntelligencePurchaseOrderBoundary Boundary => boundary;

        public async Task<InventoryIntelligencePurchaseOrderPage> ReadPageAsync(
            InventoryIntelligencePurchaseOrderCursor? after,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if ((after?.PurchaseOrderId == Guid.Empty) || (after?.PurchaseOrderLineId == Guid.Empty))
                throw new ArgumentException("The continuation key is invalid.", nameof(after));
            var rows = new List<InventoryIntelligenceOpenPurchaseOrderLine>(pageSize + 1);
            await using var command = new NpgsqlCommand($"""
                select o.id,l.id,o.legal_entity_id,l.product_variant_id,
                       l.ordered_quantity-l.received_quantity-l.cancelled_quantity-l.closed_short_quantity,
                       l.unit_code,o.state
                from business_purchasing.purchase_order o
                join business_purchasing.purchase_order_line l
                  on l.tenant_id=o.tenant_id and l.legal_entity_id=o.legal_entity_id and l.purchase_order_id=o.id
                where o.tenant_id=$1 and o.legal_entity_id=$2
                  and o.state in ('Approved','Sent','Open','PartiallyCompleted')
                  and l.product_variant_id is not null
                  and l.ordered_quantity-l.received_quantity-l.cancelled_quantity-l.closed_short_quantity > 0
                  and ($3::boolean=false or (o.id,l.id)>($4::uuid,$5::uuid))
                  and (o.id,l.id)<=($6::uuid,$7::uuid)
                order by o.id,l.id
                limit $8
                """, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(after is not null);
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = after?.PurchaseOrderId ?? Guid.Empty });
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = after?.PurchaseOrderLineId ?? Guid.Empty });
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = boundary.UpperBound?.PurchaseOrderId ?? (object)DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = boundary.UpperBound?.PurchaseOrderLineId ?? (object)DBNull.Value });
            command.Parameters.AddWithValue(pageSize + 1);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3),
                        reader.GetDecimal(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6), null, null));
                }
            }

            var hasMore = rows.Count > pageSize;
            if (hasMore) rows.RemoveAt(rows.Count - 1);
            var next = hasMore && rows.Count > 0
                ? new InventoryIntelligencePurchaseOrderCursor(rows[^1].SourceDocumentId, rows[^1].SourceLineId)
                : null;
            return new(rows, next, hasMore, !hasMore, boundary);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            try { await transaction.RollbackAsync(); }
            finally
            {
                await transaction.DisposeAsync();
                await connection.DisposeAsync();
            }
        }
    }
}
