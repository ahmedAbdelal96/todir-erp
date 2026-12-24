using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected payments business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class PaymentsTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "payments";
    public string DatasetCode => "payments.payment_history";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','payment_account','data',row_to_json(r))::text
          from (select legal_entity_id, id, branch_id, code, name, account_type, currency_policy, currency_code, status, bank_name, account_holder, masked_identifier, version, created_at, updated_at
                  from finance_payments.payment_account where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_method_config','data',row_to_json(r))::text
          from (select legal_entity_id, id, payment_account_id, method, branch_id, channel, status, effective_from, effective_to, created_at
                  from finance_payments.payment_method_config where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment','data',row_to_json(r))::text
          from (select legal_entity_id, id, payment_number, branch_id, direction, payment_type, party_id, amount, currency_code, method, payment_account_id, payment_date, posting_date, value_date, bank_reference, customer_reference, supplier_reference, remittance_reference, source_type, source_reference, business_state, completed_at, completed_by, subledger_item_id, accounting_fact_id, reconciliation_state, applied_amount_projection, row_version, created_at, updated_at
                  from finance_payments.payment where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_fee','data',row_to_json(r))::text
          from (select legal_entity_id, id, payment_id, fee_type, amount, currency_code, recognition_state, source_reference, created_at
                  from finance_payments.payment_fee where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_relationship','data',row_to_json(r))::text
          from (select legal_entity_id, id, payment_id, related_payment_id, relationship_type, amount, created_at
                  from finance_payments.payment_relationship where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_refund','data',row_to_json(r))::text
          from (select legal_entity_id, id, original_payment_id, refund_payment_id, amount, currency_code, reason_code, status, created_by, created_at, completed_at
                  from finance_payments.payment_refund where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_reversal','data',row_to_json(r))::text
          from (select legal_entity_id, id, original_payment_id, reversal_payment_id, reason_code, status, created_by, created_at
                  from finance_payments.payment_reversal where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','internal_transfer','data',row_to_json(r))::text
          from (select legal_entity_id, id, source_payment_id, destination_payment_id, source_account_id, destination_account_id, source_amount, source_currency, destination_amount, destination_currency, fx_rate, fee_amount, status, created_at
                  from finance_payments.internal_transfer where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','payment_attachment_ref','data',row_to_json(r))::text
          from (select legal_entity_id, id, payment_id, file_ref, role, created_by, created_at
                  from finance_payments.payment_attachment_ref where tenant_id=$1 order by id) r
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
