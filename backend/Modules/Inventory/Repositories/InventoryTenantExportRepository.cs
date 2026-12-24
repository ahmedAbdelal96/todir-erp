using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected inventory business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class InventoryTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "inventory";
    public string DatasetCode => "inventory.stock_history";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','warehouse','data',row_to_json(r))::text
          from (select id, legal_entity_id, branch_id, code, name, location_mode, default_location_id, status, version, created_at, updated_at
                  from business_inventory.warehouse where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','location','data',row_to_json(r))::text
          from (select id, legal_entity_id, warehouse_id, parent_location_id, code, name, location_type, barcode, hidden, can_hold_stock, can_receive_into, can_pick_from, status, created_at
                  from business_inventory.location where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_inventory_profile','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, inventory_state, tracking_mode, valuation_mode, costing_method, negative_stock_policy, default_warehouse_id, reservation_mode, status, version, created_at, updated_at
                  from business_inventory.product_inventory_profile where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','lot','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, lot_number, manufactured_on, expires_on, supplier_reference, status, created_at
                  from business_inventory.lot where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','serial','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, serial_number, status, current_warehouse_id, current_location_id, created_at
                  from business_inventory.serial where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','inventory_operation','data',row_to_json(r))::text
          from (select id, legal_entity_id, operation_number, operation_type, status, source_module, source_document_id, operational_date, posting_date, reason_code, reason, actor_id, correlation_id, project_id, task_id, cost_category, created_at, confirmed_at, reversal_of_id
                  from business_inventory.inventory_operation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','stock_movement_entry','data',row_to_json(r))::text
          from (select id, legal_entity_id, operation_id, sequence, product_variant_id, warehouse_id, location_id, stock_status, lot_id, serial_id, entered_quantity, entered_uom_id, conversion_factor_snapshot, base_quantity, signed_base_quantity, source_module, source_document_id, operational_date, posting_date, effective_at, movement_type, created_by, created_at
                  from business_inventory.stock_movement_entry where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','stock_balance','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, warehouse_id, location_id, stock_status, lot_id, serial_id, on_hand_base_quantity, reserved_base_quantity, version, last_movement_sequence
                  from business_inventory.stock_balance where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reservation','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, warehouse_id, location_id, lot_id, serial_id, source_module, source_document_id, source_line_id, requested_quantity, reserved_quantity, status, expires_at, created_by, created_at, version
                  from business_inventory.reservation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reservation_allocation','data',row_to_json(r))::text
          from (select id, legal_entity_id, reservation_id, warehouse_id, location_id, stock_status, lot_id, serial_id, quantity
                  from business_inventory.reservation_allocation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reservation_event','data',row_to_json(r))::text
          from (select id, legal_entity_id, reservation_id, event_type, quantity, actor_id, occurred_at
                  from business_inventory.reservation_event where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','inventory_transfer','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, source_warehouse_id, source_location_id, destination_warehouse_id, destination_location_id, lot_id, serial_id, transfer_mode, status, requested_quantity, entered_quantity, entered_uom_id, conversion_factor_snapshot, shipped_quantity, received_quantity, source_module, source_document_id, actor_id, operational_date, posting_date, created_at, version
                  from business_inventory.inventory_transfer where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','transfer_receipt','data',row_to_json(r))::text
          from (select id, legal_entity_id, transfer_id, operation_id, received_quantity, actor_id, received_at
                  from business_inventory.transfer_receipt where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','transfer_event','data',row_to_json(r))::text
          from (select id, legal_entity_id, transfer_id, event_type, quantity, actor_id, occurred_at
                  from business_inventory.transfer_event where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','valuation_entry','data',row_to_json(r))::text
          from (select id, legal_entity_id, operation_id, movement_id, product_variant_id, effective_at, quantity_delta, value_delta, unit_cost, currency_code, costing_method, fact_type, accounting_fact_id, created_at
                  from business_inventory.valuation_entry where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cost_layer','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, source_valuation_id, effective_at, original_quantity, remaining_quantity, unit_cost, currency_code, created_at
                  from business_inventory.cost_layer where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cost_layer_consumption','data',row_to_json(r))::text
          from (select id, legal_entity_id, cost_layer_id, movement_id, quantity, unit_cost, consumed_at
                  from business_inventory.cost_layer_consumption where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cost_state','data',row_to_json(r))::text
          from (select id, legal_entity_id, product_variant_id, costing_method, quantity, carrying_value, average_unit_cost, currency_code, version, updated_at
                  from business_inventory.cost_state where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','physical_count','data',row_to_json(r))::text
          from (select id, legal_entity_id, count_number, warehouse_id, status, count_mode, snapshot_at, created_by, created_at, version
                  from business_inventory.physical_count where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','count_line','data',row_to_json(r))::text
          from (select id, count_id, legal_entity_id, product_variant_id, warehouse_id, location_id, stock_status, lot_id, serial_id, expected_quantity, counted_quantity, counted_unit_cost, difference_quantity, entered_by, entered_at, posted_operation_id
                  from business_inventory.count_line where tenant_id=$1 order by id) r
        """
    ];

    public async Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }
        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 32 * 1024, leaveOpen: true);
        long count = 0;
        foreach (var sql in Queries)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(reader.GetString(0).AsMemory(), cancellationToken);
                count++;
            }
        }
        await writer.FlushAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }
}
