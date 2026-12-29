using Core.Transactions;
using Npgsql;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Repositories;

public sealed class ReceiptStatusReader(ITransactionCoordinator transactions) : IReceiptStatusReader
{
    public Task<IReadOnlyList<ReceiptStatus>> ReadReceiptsAsync(TenantId tenant, Guid entity, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length > 2000) throw new ArgumentOutOfRangeException(nameof(ids));
        return transactions.ExecuteAsync<IReadOnlyList<ReceiptStatus>>(tenant,async (context,token) =>
        {
            await using var cmd = new NpgsqlCommand("""
                select id,party_id,payment_number,payment_date,business_state,method,amount,trim(currency_code),subledger_item_id
                from finance_payments.payment
                where tenant_id=$1 and legal_entity_id=$2 and id=any($3) and direction='Incoming'
                  and payment_type in ('CustomerReceipt','CustomerAdvance') and party_id is not null
                """,context.Connection,context.Transaction);
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(entity);
            cmd.Parameters.AddWithValue(ids);
            var rows = new List<ReceiptStatus>();
            await using var reader = await cmd.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                rows.Add(new(reader.GetGuid(0),reader.GetGuid(1),reader.GetString(2),reader.GetFieldValue<DateOnly>(3),
                    reader.GetString(4),reader.GetString(5),reader.GetDecimal(6),reader.GetString(7),reader.IsDBNull(8) ? null : reader.GetGuid(8)));
            return rows;
        },ct);
    }
}
