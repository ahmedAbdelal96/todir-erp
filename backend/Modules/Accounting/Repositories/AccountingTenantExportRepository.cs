using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Accounting.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected accounting business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class AccountingTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "accounting";
    public string DatasetCode => "accounting.close_and_reconciliation";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','accounting_setup','data',row_to_json(r))::text
          from (select legal_entity_id, mode, go_live_status, configuration_version_id, row_version, updated_by, updated_at
                  from business_accounting.accounting_setup where tenant_id=$1 order by legal_entity_id, configuration_version_id) r
        """,
        """
        select json_build_object('recordType','reconciliation_run','data',row_to_json(r))::text
          from (select legal_entity_id, id, reconciliation_type, as_of_date, source_balance, ledger_balance, difference, currency_code, status, source_version, created_by, correlation_id, created_at
                  from business_accounting.reconciliation_run where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reconciliation_issue','data',row_to_json(r))::text
          from (select legal_entity_id, id, reconciliation_run_id, code, severity, status, created_at, resolved_at
                  from business_accounting.reconciliation_issue where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','close_run','data',row_to_json(r))::text
          from (select legal_entity_id, id, period_id, status, requested_by, reason, completed_at, created_at, updated_at, row_version
                  from business_accounting.close_run where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','close_check','data',row_to_json(r))::text
          from (select close_run_id, id, check_code, severity, status, created_at
                  from business_accounting.close_check where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','financial_statement_definition','data',row_to_json(r))::text
          from (select legal_entity_id, id, code, statement_kind, status, current_version, created_by, created_at, updated_at
                  from business_accounting.financial_statement_definition where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','financial_statement_version','data',row_to_json(r))::text
          from (select definition_id, version, status, effective_from, created_by, created_at
                  from business_accounting.financial_statement_version where tenant_id=$1 order by definition_id, version) r
        """,
        """
        select json_build_object('recordType','financial_statement_line','data',row_to_json(r))::text
          from (select definition_id, version, id, parent_line_id, sequence, code, name_ar, name_en, line_kind, account_type, account_ids, arithmetic_operator, created_at
                  from business_accounting.financial_statement_line where tenant_id=$1 order by id) r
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
