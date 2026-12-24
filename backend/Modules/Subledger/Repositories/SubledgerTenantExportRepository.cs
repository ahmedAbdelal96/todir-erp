using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected subledger business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class SubledgerTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "subledger";
    public string DatasetCode => "subledger.open_items_and_applications";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','party_financial_profile','data',row_to_json(r))::text
          from (select legal_entity_id, id, party_id, default_receivable_payment_term_id, default_payable_payment_term_id, credit_limit_amount, credit_limit_currency, receivable_policy_code, payable_policy_code, status, version, created_at, updated_at
                  from finance_subledger.party_financial_profile where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_open_item','data',row_to_json(r))::text
          from (select legal_entity_id, id, party_id, direction, polarity, source_type, source_reference, source_schedule_reference, source_display_number, document_date, posting_date, due_date, transaction_currency, original_transaction_amount, settled_transaction_amount, open_transaction_amount, base_currency, original_base_amount, settled_base_carrying_amount, open_base_carrying_amount, control_account_role, control_account_reference, control_configuration_reference, source_version, status, is_open, row_version, created_at, closed_at
                  from finance_subledger.party_open_item where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','application_batch','data',row_to_json(r))::text
          from (select legal_entity_id, id, party_id, direction, operation, application_date, settlement_date, status, actor_id, correlation_id, created_at, confirmed_at
                  from finance_subledger.application_batch where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','open_item_application','data',row_to_json(r))::text
          from (select legal_entity_id, id, batch_id, debit_item_id, credit_item_id, debit_applied_amount, credit_applied_amount, base_currency, debit_base_carrying_amount_closed, credit_base_carrying_amount_closed, application_date, settlement_date, sequence_no, created_at
                  from finance_subledger.open_item_application where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','application_reversal','data',row_to_json(r))::text
          from (select legal_entity_id, id, original_application_id, reversal_batch_id, effective_date, reason, actor_id, created_at
                  from finance_subledger.application_reversal where tenant_id=$1 order by id) r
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
