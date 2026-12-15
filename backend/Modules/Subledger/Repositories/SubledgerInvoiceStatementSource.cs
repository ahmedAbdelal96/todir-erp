using Core.Transactions;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

public sealed class SubledgerInvoiceStatementSource(ITransactionCoordinator coordinator) : ISubledgerInvoiceStatementReader
{
    public Task<SubledgerInvoiceStatement> ReadAsync(TenantId tenantId, Guid legalEntityId, IReadOnlyList<ProjectInvoiceStatementLink> invoiceLinks,
        CancellationToken cancellationToken = default)
    {
        if (invoiceLinks.Count > 500) throw new ArgumentOutOfRangeException(nameof(invoiceLinks));
        return coordinator.ExecuteAsync<SubledgerInvoiceStatement>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                with links as (
                  select * from unnest($3::text[],$4::text[],$5::numeric[]) as l(invoice_id,currency,amount)
                ), candidates as (
                  select id,source_reference,transaction_currency,original_transaction_amount,settled_transaction_amount,
                         open_transaction_amount,created_at
                  from finance_subledger.party_open_item
                  where tenant_id=$1 and legal_entity_id=$2 and source_type='Invoice' and direction='Receivable'
                    and polarity='Debit' and lower(source_reference)=any($3::text[])
                ), verified as (
                  select lower(c.source_reference) reference,trim(c.transaction_currency) currency
                  from candidates c join links l on lower(c.source_reference)=l.invoice_id and trim(c.transaction_currency)=l.currency
                  group by lower(c.source_reference),trim(c.transaction_currency),l.amount
                  having sum(c.original_transaction_amount)=l.amount
                ), invoices as (
                  select c.* from candidates c join verified v on lower(c.source_reference)=v.reference and trim(c.transaction_currency)=v.currency
                ), cash as (
                  select i.transaction_currency currency, sum(a.debit_applied_amount) amount, count(*)::int source_count,
                         max(a.created_at) updated_at
                  from invoices i join finance_subledger.open_item_application a
                    on a.tenant_id=$1 and a.legal_entity_id=$2 and a.debit_item_id=i.id
                  join finance_subledger.party_open_item c on c.tenant_id=a.tenant_id and c.legal_entity_id=a.legal_entity_id
                    and c.id=a.credit_item_id and c.source_type='Payment'
                  where not exists(select 1 from finance_subledger.application_reversal r
                    where r.tenant_id=a.tenant_id and r.legal_entity_id=a.legal_entity_id and r.original_application_id=a.id)
                  group by i.transaction_currency
                ), vals as (
                  select 'Invoiced'::text kind,transaction_currency currency,sum(original_transaction_amount) amount,
                    count(*)::int source_count,max(created_at) updated_at from invoices group by transaction_currency
                  union all select 'OpenReceivable',transaction_currency,sum(open_transaction_amount),count(*)::int,null::timestamptz
                    from invoices group by transaction_currency
                  union all select 'SettledReceivable',transaction_currency,sum(settled_transaction_amount),count(*)::int,null::timestamptz
                    from invoices group by transaction_currency
                  union all select 'CashApplied',currency,amount,source_count,updated_at from cash
                )
                select kind,trim(currency),amount,source_count,updated_at,(select count(distinct source_reference)::int from invoices)
                from vals order by kind,currency
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(invoiceLinks.Select(link => link.InvoiceId.ToString("D")).ToArray());
            command.Parameters.AddWithValue(invoiceLinks.Select(link => link.CurrencyCode).ToArray());
            command.Parameters.AddWithValue(invoiceLinks.Select(link => link.AllocatedAmount).ToArray());
            var values = new List<SubledgerInvoiceStatementValue>();
            var matched = 0;
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                matched = reader.GetInt32(5);
                values.Add(new(reader.GetString(0), reader.GetString(1), reader.GetDecimal(2), reader.GetInt32(3),
                    reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4)));
            }
            return new(values, matched);
        }, cancellationToken);
    }
}
