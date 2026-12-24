using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Sales.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected sales business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class SalesTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "sales";
    public string DatasetCode => "sales.commercial_documents";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','sales_customer_profile','data',row_to_json(r))::text
          from (select id, legal_entity_id, party_id, default_salesperson_id, default_sales_team_id, default_sales_channel_id, default_warehouse_id, preferred_fulfillment_mode, assigned_sales_price_list_id, sales_price_group_id, default_quote_validity_days, customer_po_required, status, version, created_at, updated_at
                  from business_sales.sales_customer_profile where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_channel','data',row_to_json(r))::text
          from (select id, legal_entity_id, code, name, status, version, created_at, updated_at
                  from business_sales.sales_channel where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_team','data',row_to_json(r))::text
          from (select id, legal_entity_id, code, name, status, version, created_at, updated_at
                  from business_sales.sales_team where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','quotation','data',row_to_json(r))::text
          from (select id, legal_entity_id, branch_id, number, party_id, quote_date, valid_until, currency_code, state, current_revision_number, version, customer_reference, requested_delivery_date, salesperson_id, sales_team_id, sales_channel_id, created_by, created_at, updated_at
                  from business_sales.quotation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','quotation_revision','data',row_to_json(r))::text
          from (select id, legal_entity_id, quotation_id, revision_number, status, net_total, discount_total, gross_total, created_by, created_at, sealed_at
                  from business_sales.quotation_revision where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','quotation_revision_line','data',row_to_json(r))::text
          from (select id, legal_entity_id, revision_id, sequence, product_variant_id, unit_of_measure_id, uom_code, description, quantity, unit_price, discount_amount, net_amount, requested_delivery_date, warehouse_preference_id
                  from business_sales.quotation_revision_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','quotation_acceptance','data',row_to_json(r))::text
          from (select id, legal_entity_id, quotation_id, revision_number, accepted_at, acceptance_method, customer_contact_id, recorded_by, evidence_reference, note
                  from business_sales.quotation_acceptance where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_document_state_history','data',row_to_json(r))::text
          from (select id, legal_entity_id, document_type, document_id, revision_number, from_state, to_state, actor_id, reason, occurred_at
                  from business_sales.sales_document_state_history where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_conversion_link','data',row_to_json(r))::text
          from (select id, legal_entity_id, source_type, source_id, source_revision, target_module, target_type, target_id, purpose, created_by, created_at
                  from business_sales.sales_conversion_link where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_order','data',row_to_json(r))::text
          from (select id, legal_entity_id, branch_id, number, quotation_id, quotation_revision, party_id, order_date, currency_code, warehouse_id, commercial_state, fulfillment_state, invoicing_state, credit_state, customer_reference, requested_delivery_date, version, created_by, created_at, updated_at
                  from business_sales.sales_order where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_order_line','data',row_to_json(r))::text
          from (select id, legal_entity_id, order_id, sequence, product_variant_id, unit_of_measure_id, description, ordered_quantity, fulfilled_quantity, cancelled_quantity, invoiced_quantity, unit_price
                  from business_sales.sales_order_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_return_request','data',row_to_json(r))::text
          from (select id, legal_entity_id, branch_id, party_id, source_document_type, source_document_id, state, reason, version, created_by, created_at, updated_at
                  from business_sales.sales_return_request where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_return_request_line','data',row_to_json(r))::text
          from (select id, legal_entity_id, return_id, source_line_id, product_variant_id, description, quantity
                  from business_sales.sales_return_request_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_order_reservation','data',row_to_json(r))::text
          from (select id, legal_entity_id, order_id, order_line_id, inventory_reservation_id, quantity, reserved_quantity, consumed_quantity, released_quantity, remaining_quantity, state, created_at, released_at
                  from business_sales.sales_order_reservation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_reservation_consumption','data',row_to_json(r))::text
          from (select id, legal_entity_id, order_id, order_line_id, inventory_reservation_id, inventory_operation_id, quantity, created_at
                  from business_sales.sales_reservation_consumption where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_fulfillment','data',row_to_json(r))::text
          from (select id, legal_entity_id, order_id, operation_id, state, created_by, created_at
                  from business_sales.sales_fulfillment where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_fulfillment_line','data',row_to_json(r))::text
          from (select id, legal_entity_id, fulfillment_id, order_line_id, requested_quantity, fulfilled_quantity, inventory_operation_id
                  from business_sales.sales_fulfillment_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','sales_credit_decision','data',row_to_json(r))::text
          from (select id, legal_entity_id, order_id, decision, policy_code, available_credit, proposed_exposure, exposure_version, reason, actor_id, decided_at
                  from business_sales.sales_credit_decision where tenant_id=$1 order by id) r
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
