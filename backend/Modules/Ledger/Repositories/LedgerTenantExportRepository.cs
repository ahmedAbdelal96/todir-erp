using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Ledger.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected ledger business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class LedgerTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "ledger";
    public string DatasetCode => "ledger.accounting_history";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','account_category','data',row_to_json(r))::text
          from (select legal_entity_id, id, code, name_ar, name_en, account_type, normal_balance, status, version, created_at, updated_at
                  from finance_ledger.account_category where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','account','data',row_to_json(r))::text
          from (select legal_entity_id, id, category_id, code, name_ar, name_en, account_type, subtype, normal_balance, parent_account_id, allow_direct_posting, currency_policy, status, version, created_at, updated_at
                  from finance_ledger.account where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','journal','data',row_to_json(r))::text
          from (select legal_entity_id, id, code, name_ar, name_en, journal_type, numbering_policy_ref, status, version, created_at, updated_at
                  from finance_ledger.journal where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','fiscal_year','data',row_to_json(r))::text
          from (select legal_entity_id, id, code, start_date, end_date, status, version, created_at, updated_at
                  from finance_ledger.fiscal_year where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','accounting_period','data',row_to_json(r))::text
          from (select legal_entity_id, id, fiscal_year_id, code, start_date, end_date, sequence_no, status, version, created_at, updated_at
                  from finance_ledger.accounting_period where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','financial_lock','data',row_to_json(r))::text
          from (select legal_entity_id, id, lock_type, start_date, end_date, status, reason, version, created_at, updated_at
                  from finance_ledger.financial_lock where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','accounting_configuration_version','data',row_to_json(r))::text
          from (select legal_entity_id, id, version_number, effective_from, effective_to, status, snapshot_hash, created_at
                  from finance_ledger.accounting_configuration_version where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','accounting_fact','data',row_to_json(r))::text
          from (select legal_entity_id, id, fact_type, fact_version, source_module, source_reference, business_date, posting_date, status, posted_entry_id, correlation_id, actor_id, received_at, posted_at
                  from finance_ledger.accounting_fact where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','posting_rule','data',row_to_json(r))::text
          from (select legal_entity_id, id, fact_type, fact_version, code, status, version, created_at
                  from finance_ledger.posting_rule where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','posting_rule_version','data',row_to_json(r))::text
          from (select legal_entity_id, id, posting_rule_id, version_number, effective_from, effective_to, status
                  from finance_ledger.posting_rule_version where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','posting_rule_leg','data',row_to_json(r))::text
          from (select legal_entity_id, id, posting_rule_version_id, sequence_no, semantic_role, amount_expression, direction
                  from finance_ledger.posting_rule_leg where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','account_role','data',row_to_json(r))::text
          from (select legal_entity_id, id, code, name_ar, name_en, status, version
                  from finance_ledger.account_role where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','account_mapping','data',row_to_json(r))::text
          from (select legal_entity_id, id, role_id, code, status, version
                  from finance_ledger.account_mapping where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','account_mapping_version','data',row_to_json(r))::text
          from (select legal_entity_id, id, mapping_id, version_number, effective_from, effective_to, product_category_code, party_group_code, tax_code, journal_code, specificity_rank, target_account_id, status
                  from finance_ledger.account_mapping_version where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','journal_entry','data',row_to_json(r))::text
          from (select legal_entity_id, id, journal_id, fact_id, source_module, source_reference, entry_number, posting_date, accounting_period_id, fact_type, fact_version, status, currency_code, base_currency_code, posting_rule_version_id, accounting_configuration_version_id, description, correlation_id, actor_id, posted_at
                  from finance_ledger.journal_entry where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','journal_entry_line','data',row_to_json(r))::text
          from (select legal_entity_id, id, journal_entry_id, sequence_no, account_id, debit, credit, currency_code, amount, exchange_rate, semantic_role, description
                  from finance_ledger.journal_entry_line where tenant_id=$1 order by id) r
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
