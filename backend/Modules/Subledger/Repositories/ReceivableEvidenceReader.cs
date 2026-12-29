using Core.Transactions;
using Npgsql;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

public sealed class ReceivableEvidenceReader(ITransactionCoordinator coordinator) : IReceivableEvidenceReader
{
    public Task<IReadOnlyList<InvoiceItemEvidence>> ReadAsync(TenantId tenant, Guid entity, Guid[] items, CancellationToken ct)
    {
        if (items.Length > 200) throw new ArgumentOutOfRangeException(nameof(items));
        return coordinator.ExecuteAsync<IReadOnlyList<InvoiceItemEvidence>>(tenant, async (context, token) =>
        {
            // A single snapshot keeps reversals, applied totals and remaining credit consistent.
            await using var cmd = new NpgsqlCommand("""
                select i.id,i.source_reference,i.party_id,trim(i.transaction_currency),i.original_transaction_amount,
                       i.settled_transaction_amount,i.open_transaction_amount,i.due_date,i.source_schedule_reference,
                       i.row_version,i.status,a.id,a.batch_id,c.id,c.source_type,c.source_reference,
                       a.debit_applied_amount,a.application_date,r.effective_date,c.open_transaction_amount,trim(c.transaction_currency)
                from finance_subledger.party_open_item i
                left join finance_subledger.open_item_application a on a.tenant_id=i.tenant_id and a.legal_entity_id=i.legal_entity_id and a.debit_item_id=i.id
                left join finance_subledger.party_open_item c on c.tenant_id=a.tenant_id and c.legal_entity_id=a.legal_entity_id and c.id=a.credit_item_id
                left join finance_subledger.application_reversal r on r.tenant_id=a.tenant_id and r.legal_entity_id=a.legal_entity_id and r.original_application_id=a.id
                where i.tenant_id=$1 and i.legal_entity_id=$2 and i.id=any($3) and i.source_type='Invoice'
                  and i.direction='Receivable' and i.polarity='Debit'
                order by i.id,a.application_date,a.id limit 2001
                """, context.Connection, context.Transaction);
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(entity);
            cmd.Parameters.AddWithValue(items);
            await using var row = await cmd.ExecuteReaderAsync(token);
            var result = new List<InvoiceItemEvidence>();
            var history = new List<ApplicationEvidence>();
            var count = 0;
            while (await row.ReadAsync(token))
            {
                if (++count > 2000) return Array.Empty<InvoiceItemEvidence>();
                if (!Guid.TryParse(row.GetString(1), out var invoice)) continue;
                if (result.Count == 0 || result[^1].ItemId != row.GetGuid(0))
                {
                    history = [];
                    result.Add(new(row.GetGuid(0),invoice,row.GetGuid(2),row.GetString(3),row.GetDecimal(4),
                        row.GetDecimal(5),row.GetDecimal(6),row.GetFieldValue<DateOnly>(7),row.IsDBNull(8) ? null : row.GetString(8),
                        row.GetInt64(9),row.GetString(10),history));
                }
                if (!row.IsDBNull(11))
                    history.Add(new(row.GetGuid(11),row.GetGuid(12),row.GetGuid(13),row.GetString(14),row.GetString(15),
                        row.GetDecimal(16),row.GetFieldValue<DateOnly>(17),row.IsDBNull(18) ? null : row.GetFieldValue<DateOnly>(18),
                        row.GetDecimal(19),row.GetString(20)));
            }
            return result;
        }, ct);
    }
}
