using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Purchasing.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected purchasing business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class PurchasingTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "purchasing";
    public string DatasetCode => "purchasing.purchase_orders";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','supplier_purchase_profile','data',row_to_json(r))::text
          from (select legal_entity_id, supplier_party_id, supplier_code, payment_term_id, default_currency_code, default_price_list_id, status, blocked_reason, notes, row_version, created_by, created_at, updated_at
                  from business_purchasing.supplier_purchase_profile where tenant_id=$1 order by legal_entity_id, supplier_party_id, payment_term_id, default_price_list_id) r
        """,
        """
        select json_build_object('recordType','purchase_settings','data',row_to_json(r))::text
          from (select legal_entity_id, approval_required, approval_threshold, over_receipt_policy, over_receipt_tolerance, invoice_without_receipt, three_way_matching, buyer_approver_separation, updated_by, updated_at
                  from business_purchasing.purchase_settings where tenant_id=$1 order by legal_entity_id) r
        """,
        """
        select json_build_object('recordType','purchase_order','data',row_to_json(r))::text
          from (select legal_entity_id, id, branch_id, supplier_party_id, currency_code, order_date, state, approval_state, receipt_state, invoicing_state, matching_state, price_list_id, project_id, task_id, cost_category, net_total, tax_total, gross_total, created_by, approved_by, approved_at, closed_reason, cancelled_at, row_version, created_at, updated_at, document_number
                  from business_purchasing.purchase_order where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_line','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, sequence, product_variant_id, unit_of_measure_id, unit_code, description, ordered_quantity, unit_price, cancelled_quantity, closed_short_quantity, received_quantity, invoiced_quantity, price_override_reason, created_at
                  from business_purchasing.purchase_order_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_state_history','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, from_state, to_state, reason, actor_id, correlation_id, created_at
                  from business_purchasing.purchase_order_state_history where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_approval','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, decision, actor_id, reason, created_at
                  from business_purchasing.purchase_order_approval where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_amendment','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, amendment_number, reason, actor_id, created_at
                  from business_purchasing.purchase_order_amendment where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_invoice_link','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, invoice_id, purpose, created_by, created_at
                  from business_purchasing.purchase_order_invoice_link where tenant_id=$1 order by legal_entity_id, purchase_order_id, invoice_id) r
        """,
        """
        select json_build_object('recordType','purchase_order_receipt_link','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, receipt_id, receipt_line_id, created_at
                  from business_purchasing.purchase_order_receipt_link where tenant_id=$1 order by legal_entity_id, purchase_order_id, receipt_id, receipt_line_id) r
        """,
        """
        select json_build_object('recordType','purchase_order_match_result','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, basis, state, variance_amount, source_version, created_at
                  from business_purchasing.purchase_order_match_result where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','purchase_order_exception','data',row_to_json(r))::text
          from (select legal_entity_id, purchase_order_id, id, code, severity, status, created_at, resolved_at
                  from business_purchasing.purchase_order_exception where tenant_id=$1 order by id) r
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
