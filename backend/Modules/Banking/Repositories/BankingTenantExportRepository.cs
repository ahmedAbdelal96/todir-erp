using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Banking.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected banking business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class BankingTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "banking";
    public string DatasetCode => "banking.treasury_history";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','treasury_account','data',row_to_json(r))::text
          from (select legal_entity_id, id, branch_id, code, name, account_type, status, currency_policy, currency_code, purpose, liquidity_class, allowed_uses, masked_identifier, version, created_at, updated_at
                  from finance_banking.treasury_account where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','treasury_account_balance_pocket','data',row_to_json(r))::text
          from (select legal_entity_id, id, treasury_account_id, currency_code, is_primary, version, created_at, updated_at
                  from finance_banking.treasury_account_balance_pocket where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','bank_account_profile','data',row_to_json(r))::text
          from (select legal_entity_id, treasury_account_id, bank_name, country_code, iban_masked, account_number_masked, account_holder, created_at, updated_at
                  from finance_banking.bank_account_profile where tenant_id=$1 order by legal_entity_id, treasury_account_id) r
        """,
        """
        select json_build_object('recordType','cash_account_profile','data',row_to_json(r))::text
          from (select legal_entity_id, treasury_account_id, location_description, custodian_required, denomination_policy, max_cash_amount, minimum_float_amount, created_at, updated_at
                  from finance_banking.cash_account_profile where tenant_id=$1 order by legal_entity_id, treasury_account_id) r
        """,
        """
        select json_build_object('recordType','digital_wallet_profile','data',row_to_json(r))::text
          from (select legal_entity_id, treasury_account_id, provider_name, wallet_reference_masked, created_at, updated_at
                  from finance_banking.digital_wallet_profile where tenant_id=$1 order by legal_entity_id, treasury_account_id) r
        """,
        """
        select json_build_object('recordType','settlement_account_profile','data',row_to_json(r))::text
          from (select legal_entity_id, treasury_account_id, settlement_delay_days, created_at, updated_at
                  from finance_banking.settlement_account_profile where tenant_id=$1 order by legal_entity_id, treasury_account_id) r
        """,
        """
        select json_build_object('recordType','external_statement','data',row_to_json(r))::text
          from (select legal_entity_id, id, treasury_account_id, statement_number, opening_date, closing_date, currency_code, opening_balance, closing_balance, processing_state, reconciliation_state, source_type, source_reference, supersedes_statement_id, version, created_at, updated_at
                  from finance_banking.external_statement where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','external_statement_line','data',row_to_json(r))::text
          from (select legal_entity_id, id, statement_id, treasury_account_id, external_line_id, booking_date, value_date, direction, amount, currency_code, reference, transaction_code, counterparty_name, classification, claimed_amount, version, created_at, updated_at
                  from finance_banking.external_statement_line where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reconciliation_session','data',row_to_json(r))::text
          from (select legal_entity_id, id, treasury_account_id, statement_id, as_of_date, state, external_balance, book_balance, difference, notes, finalized_by, finalized_at, version, created_at, updated_at
                  from finance_banking.reconciliation_session where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reconciliation_match','data',row_to_json(r))::text
          from (select legal_entity_id, id, session_id, source, state, external_amount, system_amount, difference, explanation, created_by, finalized_at
                  from finance_banking.reconciliation_match where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reconciliation_match_item','data',row_to_json(r))::text
          from (select legal_entity_id, id, match_id, statement_line_id, external_amount, system_reference
                  from finance_banking.reconciliation_match_item where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','reconciliation_adjustment','data',row_to_json(r))::text
          from (select legal_entity_id, id, session_id, adjustment_type, amount, currency_code, explanation, status, created_by, created_at
                  from finance_banking.reconciliation_adjustment where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_count','data',row_to_json(r))::text
          from (select legal_entity_id, id, treasury_account_id, cutoff_date, custodian_id, state, expected_amount, counted_amount, difference, version, created_at, submitted_at, finalized_at
                  from finance_banking.cash_count where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_count_denomination','data',row_to_json(r))::text
          from (select id, cash_count_id, denomination, unit_value, quantity, amount
                  from finance_banking.cash_count_denomination where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_difference_resolution','data',row_to_json(r))::text
          from (select legal_entity_id, id, cash_count_id, reason_code, resolution_type, amount, evidence_reference, approved_by, created_at
                  from finance_banking.cash_difference_resolution where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_custodian_history','data',row_to_json(r))::text
          from (select legal_entity_id, id, treasury_account_id, from_custodian_id, to_custodian_id, effective_at, reason, created_by
                  from finance_banking.cash_custodian_history where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_forecast_version','data',row_to_json(r))::text
          from (select legal_entity_id, id, as_of_date, horizon_days, status, created_by, created_at
                  from finance_banking.cash_forecast_version where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','cash_forecast_item','data',row_to_json(r))::text
          from (select legal_entity_id, id, forecast_version_id, treasury_account_id, due_date, direction, amount, currency_code, source_type, source_reference, description, confidence
                  from finance_banking.cash_forecast_item where tenant_id=$1 order by id) r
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
