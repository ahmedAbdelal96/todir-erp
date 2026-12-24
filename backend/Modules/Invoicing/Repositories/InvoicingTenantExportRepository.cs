using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Invoicing.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected invoicing business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class InvoicingTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "invoicing";
    public string DatasetCode => "invoicing.documents";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','invoice','data',row_to_json(r))::text
          from (select legal_entity_id, id, branch_id, direction, document_type, lifecycle_state, party_id, address_id, document_date, posting_date, tax_date, supply_date, currency_code, price_mode, payment_term_id, document_discount_amount, supplier_invoice_number, document_number, source_module, source_document_id, source_purpose, net_total, taxable_total, discount_total, charge_total, tax_total, gross_total, rounding_adjustment, finalized_at, finalized_by, journal_entry_id, row_version, created_at, updated_at
                  from business_invoicing.invoice where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','invoice_line','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, id, sequence, product_variant_id, unit_of_measure_id, unit_code_snapshot, description, quantity, explicit_unit_price, price_override_reason, business_category_code, line_discount, line_net_total, line_tax_total, line_gross_total, source_line_reference
                  from business_invoicing.invoice_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','invoice_party_snapshot','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, party_id, schema_version, captured_at
                  from business_invoicing.invoice_party_snapshot where tenant_id=$1 order by legal_entity_id, invoice_id, party_id) r
        """,
        """
        select json_build_object('recordType','invoice_address_snapshot','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, address_id, schema_version, captured_at
                  from business_invoicing.invoice_address_snapshot where tenant_id=$1 order by legal_entity_id, invoice_id, address_id) r
        """,
        """
        select json_build_object('recordType','invoice_price_snapshot','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, line_id, resolved_unit_price, final_unit_price, schema_version
                  from business_invoicing.invoice_price_snapshot where tenant_id=$1 order by legal_entity_id, invoice_id, line_id) r
        """,
        """
        select json_build_object('recordType','invoice_tax_component','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, line_id, sequence, tax_code, tax_type_code, treatment, tax_base, tax_amount
                  from business_invoicing.invoice_tax_component where tenant_id=$1 order by legal_entity_id, invoice_id, line_id, sequence) r
        """,
        """
        select json_build_object('recordType','invoice_payment_schedule','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, sequence, due_date, amount, currency_code, term_id, term_version_id
                  from business_invoicing.invoice_payment_schedule where tenant_id=$1 order by legal_entity_id, invoice_id, sequence, currency_code, term_id, term_version_id) r
        """,
        """
        select json_build_object('recordType','invoice_charge','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, id, category, description, amount, tax_treatment, business_category_code
                  from business_invoicing.invoice_charge where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','invoice_charge_allocation','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, charge_id, line_id, allocated_amount
                  from business_invoicing.invoice_charge_allocation where tenant_id=$1 order by legal_entity_id, invoice_id, charge_id, line_id) r
        """,
        """
        select json_build_object('recordType','invoice_discount_allocation','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, line_id, discount_type, source_amount, allocated_amount
                  from business_invoicing.invoice_discount_allocation where tenant_id=$1 order by legal_entity_id, invoice_id, line_id, discount_type) r
        """,
        """
        select json_build_object('recordType','invoice_relationship','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, related_invoice_id, relationship_type, amount, reason, created_at
                  from business_invoicing.invoice_relationship where tenant_id=$1 order by legal_entity_id, invoice_id, related_invoice_id, relationship_type) r
        """,
        """
        select json_build_object('recordType','invoice_attachment','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, id, file_ref, attachment_role, created_by, created_at
                  from business_invoicing.invoice_attachment where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','invoice_issued_artifact','data',row_to_json(r))::text
          from (select legal_entity_id, invoice_id, id, file_ref, sha256, template_code, template_version, language_code, created_by, created_at
                  from business_invoicing.invoice_issued_artifact where tenant_id=$1 order by id) r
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
