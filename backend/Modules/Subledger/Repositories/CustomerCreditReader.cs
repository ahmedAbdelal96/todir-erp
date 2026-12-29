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
                select source_reference,id,trim(transaction_currency),original_transaction_amount,open_transaction_amount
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
                    reader.GetDecimal(3),reader.GetDecimal(4),reference));
            }
            return rows;
        },ct);
}
