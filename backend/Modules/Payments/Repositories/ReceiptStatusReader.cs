using Core.Transactions;
using Npgsql;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Repositories;

public sealed class ReceiptStatusReader(ITransactionCoordinator transactions) : IReceiptStatusReader
{
    public Task<IReadOnlyList<RefundEvidence>> ReadRefundsAsync(TenantId tenant,Guid entity,Guid receipt,Guid review,CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<RefundEvidence>>(tenant,async (context,token) =>
        {
            await using var query = new NpgsqlCommand("""
                select p.id,p.payment_number,r.amount,trim(r.currency_code),
                  case when r.status='Completed' and p.business_state='Completed' then 'Paid'
                       when r.status='Pending' then 'Pending' else p.business_state end,p.payment_date
                from finance_payments.payment_refund r
                join finance_payments.payment p on p.tenant_id=r.tenant_id and p.legal_entity_id=r.legal_entity_id and p.id=r.refund_payment_id
                where r.tenant_id=$1 and r.legal_entity_id=$2 and r.original_payment_id=$3 and r.reason_code=$4
                  and p.payment_type='CustomerRefund' and p.direction='Outgoing'
                order by p.payment_date,p.id limit 201
                """,context.Connection,context.Transaction);
            query.Parameters.AddWithValue(tenant.Value);
            query.Parameters.AddWithValue(entity);
            query.Parameters.AddWithValue(receipt);
            query.Parameters.AddWithValue($"RE-{review:N}");
            var rows = new List<RefundEvidence>();
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                rows.Add(new(reader.GetGuid(0),reader.GetString(1),reader.GetDecimal(2),reader.GetString(3),reader.GetString(4),reader.GetFieldValue<DateOnly>(5)));
            return rows;
        },ct);

    public Task<IReadOnlyList<ReceiptStatus>> ReadReceiptsAsync(TenantId tenant, Guid entity, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length > 2000) throw new ArgumentOutOfRangeException(nameof(ids));
        return transactions.ExecuteAsync<IReadOnlyList<ReceiptStatus>>(tenant,async (context,token) =>
        {
            await using var cmd = new NpgsqlCommand("""
                select id,party_id,payment_number,payment_date,business_state,method,amount,trim(currency_code),subledger_item_id,
                    exists(select from finance_payments.payment_refund r where r.tenant_id=p.tenant_id and r.legal_entity_id=p.legal_entity_id
                        and r.original_payment_id=p.id and r.status in ('Pending','Completed'))
                from finance_payments.payment p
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
                    reader.GetString(4),reader.GetString(5),reader.GetDecimal(6),reader.GetString(7),reader.IsDBNull(8) ? null : reader.GetGuid(8),reader.GetBoolean(9)));
            return rows;
        },ct);
    }
}
