using Core.Transactions;
using Npgsql;
using Shared.Contracts.Projects;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

public sealed class SubledgerInvoiceStatementReader(ITransactionCoordinator coordinator) : ISubledgerInvoiceStatementReader
{
    public Task<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>> ReadSupplierBillApplicationsAsync(TenantId tenantId,
        Guid legalEntityId, Guid invoiceId, CancellationToken cancellationToken = default) =>
        ReadSupplierBillApplicationsAsync(tenantId, legalEntityId, [invoiceId], cancellationToken);

    public Task<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>> ReadSupplierBillApplicationsAsync(TenantId tenantId,
        Guid legalEntityId, IReadOnlyList<Guid> invoiceIds, CancellationToken cancellationToken = default)
    {
        if (invoiceIds.Count > 500) throw new ArgumentOutOfRangeException(nameof(invoiceIds));
        if (invoiceIds.Count == 0) return Task.FromResult<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>>([]);
        return coordinator.ExecuteAsync<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>>(tenantId, async (context, token) =>
        {
            var result = new List<SubledgerSupplierInvoiceApplicationSource>();
            await using var command = new NpgsqlCommand("""
                select bill.source_reference,payment.source_reference,coalesce(payment.source_display_number,'Payment'),
                  trim(bill.transaction_currency),sum(a.credit_applied_amount),max(a.created_at)
                from finance_subledger.party_open_item bill
                join finance_subledger.open_item_application a on a.tenant_id=bill.tenant_id
                  and a.legal_entity_id=bill.legal_entity_id and a.credit_item_id=bill.id
                join finance_subledger.party_open_item payment on payment.tenant_id=a.tenant_id
                  and payment.legal_entity_id=a.legal_entity_id and payment.id=a.debit_item_id
                where bill.tenant_id=$1 and bill.legal_entity_id=$2 and bill.source_type='Bill'
                  and bill.direction='Payable' and bill.polarity='Credit' and lower(bill.source_reference)=any($3::text[])
                  and payment.source_type='Payment' and payment.direction='Payable' and payment.polarity='Debit'
                  and not exists(select 1 from finance_subledger.application_reversal r
                    where r.tenant_id=a.tenant_id and r.legal_entity_id=a.legal_entity_id and r.original_application_id=a.id)
                group by bill.source_reference,payment.source_reference,payment.source_display_number,bill.transaction_currency
                order by max(a.created_at),payment.source_reference
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(invoiceIds.Select(id => id.ToString("D")).ToArray());
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
                if (Guid.TryParse(reader.GetString(0), out var sourceInvoiceId) && Guid.TryParse(reader.GetString(1), out var paymentId))
                    result.Add(new(sourceInvoiceId, paymentId, reader.GetString(2), reader.GetString(3), reader.GetDecimal(4),
                        reader.GetFieldValue<DateTimeOffset>(5)));
            return result;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<SubledgerSupplierInvoiceStatementSource>> ReadSupplierBillsAsync(TenantId tenantId,
        Guid legalEntityId, IReadOnlyList<Guid> invoiceIds, CancellationToken cancellationToken = default)
    {
        if (invoiceIds.Count > 500) throw new ArgumentOutOfRangeException(nameof(invoiceIds));
        if (invoiceIds.Count == 0) return Task.FromResult<IReadOnlyList<SubledgerSupplierInvoiceStatementSource>>([]);
        return coordinator.ExecuteAsync<IReadOnlyList<SubledgerSupplierInvoiceStatementSource>>(tenantId, async (context, token) =>
        {
            await using var command = new NpgsqlCommand("""
                select source_reference,coalesce(max(source_display_number),'Supplier bill'),trim(transaction_currency),
                  min(document_date),sum(original_transaction_amount),sum(settled_transaction_amount),
                  sum(open_transaction_amount),count(*)::int
                from finance_subledger.party_open_item
                where tenant_id=$1 and legal_entity_id=$2 and source_type='Bill' and direction='Payable' and polarity='Credit'
                  and source_reference=any($3::text[])
                group by source_reference,transaction_currency order by min(document_date),source_reference
                """, context.Connection, context.Transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(invoiceIds.Select(id => id.ToString("D")).ToArray());
            var sources = new List<SubledgerSupplierInvoiceStatementSource>();
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                if (!Guid.TryParse(reader.GetString(0), out var invoiceId)) continue;
                sources.Add(new(invoiceId, reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3),
                    reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetInt32(7)));
            }
            return sources;
        }, cancellationToken);
    }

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
            {
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token))
                {
                    matched = reader.GetInt32(5);
                    values.Add(new(reader.GetString(0), reader.GetString(1), reader.GetDecimal(2), reader.GetInt32(3),
                        reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4)));
                }
            }
            var sources = new List<SubledgerInvoiceStatementSource>();
            await using (var sourceCommand = new NpgsqlCommand("""
                with links as (
                  select * from unnest($3::text[],$4::text[],$5::numeric[]) as l(invoice_id,currency,amount)
                ), candidates as (
                  select source_reference,source_display_number,document_date,transaction_currency,
                    original_transaction_amount,settled_transaction_amount,open_transaction_amount
                  from finance_subledger.party_open_item
                  where tenant_id=$1 and legal_entity_id=$2 and source_type='Invoice' and direction='Receivable'
                    and polarity='Debit' and lower(source_reference)=any($3::text[])
                ), verified as (
                  select lower(c.source_reference) reference,trim(c.transaction_currency) currency
                  from candidates c join links l on lower(c.source_reference)=l.invoice_id and trim(c.transaction_currency)=l.currency
                  group by lower(c.source_reference),trim(c.transaction_currency),l.amount
                  having sum(c.original_transaction_amount)=l.amount
                )
                select c.source_reference,coalesce(c.source_display_number,'Invoice'),trim(c.transaction_currency),
                  min(c.document_date),sum(c.original_transaction_amount),sum(c.settled_transaction_amount),
                  sum(c.open_transaction_amount),count(*)::int
                from candidates c join verified v on lower(c.source_reference)=v.reference and trim(c.transaction_currency)=v.currency
                group by c.source_reference,c.source_display_number,c.transaction_currency
                order by min(c.document_date),c.source_reference
                """, context.Connection, context.Transaction))
            {
                sourceCommand.Parameters.AddWithValue(tenantId.Value);
                sourceCommand.Parameters.AddWithValue(legalEntityId);
                sourceCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.InvoiceId.ToString("D")).ToArray());
                sourceCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.CurrencyCode).ToArray());
                sourceCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.AllocatedAmount).ToArray());
                await using var sourceReader = await sourceCommand.ExecuteReaderAsync(token);
                while (await sourceReader.ReadAsync(token))
                {
                    if (!Guid.TryParse(sourceReader.GetString(0), out var invoiceId)) continue;
                    sources.Add(new(invoiceId, sourceReader.GetString(1), sourceReader.GetString(2), sourceReader.GetFieldValue<DateOnly>(3),
                        sourceReader.GetDecimal(4), sourceReader.GetDecimal(5), sourceReader.GetDecimal(6), sourceReader.GetInt32(7)));
                }
            }
            var applications = new List<SubledgerInvoiceApplicationStatementSource>();
            await using (var applicationCommand = new NpgsqlCommand("""
                with links as (
                  select * from unnest($3::text[],$4::text[],$5::numeric[]) as l(invoice_id,currency,amount)
                ), candidates as (
                  select id,source_reference,transaction_currency,original_transaction_amount
                  from finance_subledger.party_open_item
                  where tenant_id=$1 and legal_entity_id=$2 and source_type='Invoice' and direction='Receivable'
                    and polarity='Debit' and lower(source_reference)=any($3::text[])
                ), verified as (
                  select lower(c.source_reference) reference,trim(c.transaction_currency) currency
                  from candidates c join links l on lower(c.source_reference)=l.invoice_id and trim(c.transaction_currency)=l.currency
                  group by lower(c.source_reference),trim(c.transaction_currency),l.amount
                  having sum(c.original_transaction_amount)=l.amount
                )
                select i.source_reference,p.source_reference,coalesce(p.source_display_number,'Payment'),trim(i.transaction_currency),
                  a.debit_applied_amount,a.created_at
                from candidates i join verified v on lower(i.source_reference)=v.reference and trim(i.transaction_currency)=v.currency
                join finance_subledger.open_item_application a on a.tenant_id=$1 and a.legal_entity_id=$2 and a.debit_item_id=i.id
                join finance_subledger.party_open_item p on p.tenant_id=a.tenant_id and p.legal_entity_id=a.legal_entity_id
                  and p.id=a.credit_item_id and p.source_type='Payment'
                where not exists(select 1 from finance_subledger.application_reversal r
                  where r.tenant_id=a.tenant_id and r.legal_entity_id=a.legal_entity_id and r.original_application_id=a.id)
                order by i.source_reference,a.created_at,a.id
                """, context.Connection, context.Transaction))
            {
                applicationCommand.Parameters.AddWithValue(tenantId.Value);
                applicationCommand.Parameters.AddWithValue(legalEntityId);
                applicationCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.InvoiceId.ToString("D")).ToArray());
                applicationCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.CurrencyCode).ToArray());
                applicationCommand.Parameters.AddWithValue(invoiceLinks.Select(link => link.AllocatedAmount).ToArray());
                await using var applicationReader = await applicationCommand.ExecuteReaderAsync(token);
                while (await applicationReader.ReadAsync(token))
                {
                    if (!Guid.TryParse(applicationReader.GetString(0), out var invoiceId)
                        || !Guid.TryParse(applicationReader.GetString(1), out var paymentId)) continue;
                    applications.Add(new(invoiceId, paymentId, applicationReader.GetString(2), applicationReader.GetString(3),
                        applicationReader.GetDecimal(4), applicationReader.GetFieldValue<DateTimeOffset>(5)));
                }
            }
            return new(values, matched, sources, Applications: applications);
        }, cancellationToken);
    }
}
