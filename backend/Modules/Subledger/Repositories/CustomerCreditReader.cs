using Core.Transactions;
using Npgsql;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

public sealed class CustomerCreditReader(ITransactionCoordinator transactions) : ICustomerCreditReader
{
    public Task<IReadOnlyList<CustomerCredit>> ReadAsync(TenantId tenant, Guid entity, Guid buyer, int offset, int limit, CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<CustomerCredit>>(tenant,async (context,token) =>
        {
            await using var query = new NpgsqlCommand("""
                select source_reference,id,trim(transaction_currency),original_transaction_amount,open_transaction_amount,
                    (select coalesce(sum(amount),0) from finance_subledger.credit_reservation r
                     where r.tenant_id=$1 and r.legal_entity_id=$2 and r.credit_item_id=party_open_item.id and closed_at is null)
                from finance_subledger.party_open_item
                where tenant_id=$1 and legal_entity_id=$2 and party_id=$3 and direction='Receivable'
                  and polarity='Credit' and source_type='Payment' and is_open
                order by posting_date desc,id limit $4 offset $5
                """,context.Connection,context.Transaction);
            query.Parameters.AddWithValue(tenant.Value);
            query.Parameters.AddWithValue(entity);
            query.Parameters.AddWithValue(buyer);
            query.Parameters.AddWithValue(Math.Clamp(limit,1,101));
            query.Parameters.AddWithValue(offset);
            var rows = new List<CustomerCredit>();
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                // Imported credits retain a business reference even where no Payments identity exists.
                var reference = reader.GetString(0);
                rows.Add(new(Guid.TryParse(reference,out var id) ? id : null,reader.GetGuid(1),reader.GetString(2),
                    reader.GetDecimal(3),reader.GetDecimal(4),reference,reader.GetDecimal(5)));
            }
            return rows;
        },ct);

    public Task<bool> HasReservationAsync(TenantId tenant, Guid entity, Guid contractId, CancellationToken ct) =>
        transactions.ExecuteAsync<bool>(tenant,async (context,token) =>
        {
            await using var cmd = new NpgsqlCommand("""
                select exists(select from finance_subledger.credit_reservation where tenant_id=$1 and legal_entity_id=$2
                    and contract_id=$3 and closed_at is null)
                """,context.Connection,context.Transaction);
            Bind(cmd,tenant.Value,entity,contractId);
            return (bool)(await cmd.ExecuteScalarAsync(token))!;
        },ct);

    private static void Bind(NpgsqlCommand cmd, params object[] values)
    {
        foreach (var value in values) cmd.Parameters.AddWithValue(value);
    }

    public Task<IReadOnlyList<CreditHoldStatus>> HoldsAsync(TenantId tenant, Guid entity, Guid contract, CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<CreditHoldStatus>>(tenant,async (context,token) =>
        {
            await using var cmd = new NpgsqlCommand("""
                select r.id,r.revision,r.sequence_no,i.source_reference,r.amount,r.batch_id,r.closed_at
                from finance_subledger.credit_reservation r join finance_subledger.party_open_item i
                  on (i.tenant_id,i.legal_entity_id,i.id)=(r.tenant_id,r.legal_entity_id,r.credit_item_id)
                where r.tenant_id=$1 and r.legal_entity_id=$2 and r.contract_id=$3 order by r.created_at,r.id
                """,context.Connection,context.Transaction);
            Bind(cmd,tenant.Value,entity,contract);
            await using var r = await cmd.ExecuteReaderAsync(token);
            var result = new List<CreditHoldStatus>();
            while (await r.ReadAsync(token))
                result.Add(new(new(r.GetGuid(0),contract,r.GetInt32(1),r.GetInt32(2),Guid.Parse(r.GetString(3)),r.GetDecimal(4)),
                    !r.IsDBNull(5) ? "Consumed" : r.IsDBNull(6) ? "Reserved" : "Released",r.IsDBNull(5) ? null : r.GetGuid(5)));
            return result;
        },ct);

    public Task<CreditHoldStatus?> ChangeAsync(TenantId tenant, Guid entity, Guid actor, string key, CreditHold hold,
        Guid buyer, string currency, decimal ceiling, bool release, CancellationToken ct) =>
        transactions.ExecuteAsync<CreditHoldStatus?>(tenant,async (context,token) =>
        {
            await using var item = new NpgsqlCommand("""
                select id,open_transaction_amount from finance_subledger.party_open_item
                where tenant_id=$1 and legal_entity_id=$2 and source_type='Payment' and source_reference=$3
                  and polarity='Credit' and direction='Receivable' and ($4 or (party_id=$5 and transaction_currency=$6))
                for update
                """,context.Connection,context.Transaction);
            Bind(item,tenant.Value,entity,hold.PaymentId.ToString("D"),release,buyer,currency);
            await using var row = await item.ExecuteReaderAsync(token);
            if (!await row.ReadAsync(token)) return null;
            var id = row.GetGuid(0);
            var open = row.GetDecimal(1);
            await row.CloseAsync();
            await using var change = new NpgsqlCommand(release ? """
                update finance_subledger.credit_reservation set release_key=$9,released_by=$10,closed_at=now()
                where tenant_id=$1 and legal_entity_id=$2 and id=$3 and credit_item_id=$4 and contract_id=$5
                  and revision=$6 and sequence_no=$7 and amount=$8 and closed_at is null
                  and not exists(select from finance_subledger.credit_reservation where tenant_id=$1 and legal_entity_id=$2 and release_key=$9)
                """ : """
                insert into finance_subledger.credit_reservation
                    (tenant_id,legal_entity_id,id,credit_item_id,contract_id,revision,sequence_no,amount,operation_key,actor_id)
                select $1,$2,$3,$4,$5,$6,$7,$8,$9,$10
                where $8>0 and $8 <= $11-(select coalesce(sum(amount),0) from finance_subledger.credit_reservation
                    where tenant_id=$1 and legal_entity_id=$2 and credit_item_id=$4 and closed_at is null)
                  and $8 <= $12-(select coalesce(sum(amount),0) from finance_subledger.credit_reservation
                    where tenant_id=$1 and legal_entity_id=$2 and contract_id=$5 and revision=$6 and sequence_no=$7 and closed_at is null)
                on conflict do nothing
                """,context.Connection,context.Transaction);
            Bind(change,tenant.Value,entity,hold.Id,id,hold.ContractId,hold.Revision,hold.Sequence,hold.Amount,key,actor);
            if (!release) Bind(change,open,ceiling);
            await change.ExecuteNonQueryAsync(token);
            await using var result = new NpgsqlCommand("""
                select batch_id,closed_at from finance_subledger.credit_reservation
                where tenant_id=$1 and legal_entity_id=$2 and id=$3 and credit_item_id=$4 and contract_id=$5
                  and revision=$6 and sequence_no=$7 and amount=$8
                  and case when $11 then release_key=$9 and released_by=$10 else operation_key=$9 and actor_id=$10 end
                """,context.Connection,context.Transaction);
            Bind(result,tenant.Value,entity,hold.Id,id,hold.ContractId,hold.Revision,hold.Sequence,hold.Amount,key,actor,release);
            await using var r = await result.ExecuteReaderAsync(token);
            return !await r.ReadAsync(token) ? null : new(hold,!r.IsDBNull(0) ? "Consumed" : r.IsDBNull(1) ? "Reserved" : "Released",
                r.IsDBNull(0) ? null : r.GetGuid(0));
        },ct);
}
