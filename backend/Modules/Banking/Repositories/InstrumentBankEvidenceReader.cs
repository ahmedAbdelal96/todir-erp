using Npgsql;
using Shared.Contracts.Banking;
using Shared.Primitives.Identifiers;

namespace Modules.Banking.Repositories;

public sealed class InstrumentBankEvidenceReader(NpgsqlDataSource dataSource) : IInstrumentBankEvidenceReader
{
    public async Task<InstrumentBankEvidence?> ReadAsync(TenantId tenant, Guid entity, Guid line, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)",connection,transaction);
        scope.Parameters.AddWithValue(tenant.Value.ToString("D"));
        scope.Parameters.AddWithValue(entity.ToString("D"));
        await scope.ExecuteNonQueryAsync(ct);
        // Never project provider payloads, account details or an unvalidated import into Payments.
        await using var query = new NpgsqlCommand("""
            select l.treasury_account_id,s.id,l.id,s.version,l.version,l.booking_date,l.direction,l.classification,
                   l.amount,l.currency_code,l.reference
              from finance_banking.external_statement_line l
              join finance_banking.external_statement s on s.tenant_id=l.tenant_id and s.legal_entity_id=l.legal_entity_id
                and s.id=l.statement_id and s.treasury_account_id=l.treasury_account_id and s.currency_code=l.currency_code
              join finance_banking.treasury_account a on a.tenant_id=l.tenant_id and a.legal_entity_id=l.legal_entity_id
                and a.id=l.treasury_account_id and a.account_type='Bank'
             where l.tenant_id=$1 and l.legal_entity_id=$2 and l.id=$3 and s.processing_state='Validated'
               and l.reference is not null and l.claimed_amount=0
               and (s.opening_date is null or s.opening_date<=l.booking_date)
               and (s.closing_date is null or s.closing_date>=l.booking_date)
            """,connection,transaction);
        query.Parameters.AddWithValue(tenant.Value);
        query.Parameters.AddWithValue(entity);
        query.Parameters.AddWithValue(line);
        await using var reader = await query.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new(reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetInt64(3),reader.GetInt64(4),
            reader.GetFieldValue<DateOnly>(5),reader.GetString(6),reader.GetString(7),reader.GetDecimal(8),
            reader.GetString(9).Trim(),reader.GetString(10));
    }
}
