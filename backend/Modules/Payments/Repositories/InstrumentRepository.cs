using System.Security.Cryptography;
using System.Text.Json;
using Core.Transactions;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Payments;
using Shared.Contracts.Banking;
using Shared.Contracts.Subledger;

namespace Modules.Payments.Repositories;

public sealed class InstrumentRepository(ITransactionCoordinator transactions, IInstrumentBankEvidenceReader banking,
    IBankingTreasuryAccountCapability accounts, TimeProvider clock,
    IReceivableEvidenceReader receivables, ISubledgerCapabilities subledger) : ICustomerInstrumentReader
{
    public Task<IReadOnlyList<CustomerInstrument>> ReadAsync(TenantId tenant, Guid entity, Guid buyer, int offset, int limit, CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<CustomerInstrument>>(tenant,async (context,token) =>
        {
            await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)",context.Connection,context.Transaction);
            scope.Parameters.AddWithValue(entity.ToString("D"));
            await scope.ExecuteNonQueryAsync(token);
            await using var query = new NpgsqlCommand("""
                select distinct on (series_id) snapshot::text,
                    bool_or(event_type='Returned') over (partition by series_id)
                from finance_payments.instrument_event
                where tenant_id=$1 and legal_entity_id=$2 and party_id=$3
                    and coalesce(snapshot->'Face'->>'Outgoing','false')='false'
                order by series_id,version desc limit $4 offset $5
                """,context.Connection,context.Transaction);
            query.Parameters.AddWithValue(tenant.Value);
            query.Parameters.AddWithValue(entity);
            query.Parameters.AddWithValue(buyer);
            query.Parameters.AddWithValue(Math.Clamp(limit,1,101));
            query.Parameters.AddWithValue(offset);
            var rows = new List<CustomerInstrument>();
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var e = JsonSerializer.Deserialize<InstrumentEvent>(reader.GetString(0))!;
                rows.Add(new(e.SeriesId,e.Face.InstrumentId,e.Version,e.State,e.Face.Maturity,e.Face.Currency,e.Face.Amount,reader.GetBoolean(1),e.Face.Allocations));
            }
            return rows;
        },ct);

    public Task<IReadOnlyList<InstrumentCoverage>> CoverageAsync(TenantId tenant, Guid entity, Guid[] items, CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<InstrumentCoverage>>(tenant,async (context,token) =>
        {
            var rows = new List<InstrumentCoverage>();
            if (items.Length == 0) return rows;
            await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)",context.Connection,context.Transaction);
            scope.Parameters.AddWithValue(entity.ToString("D"));
            await scope.ExecuteNonQueryAsync(token);
            // Filter after selecting the current face so a replacement cannot revive its predecessor.
            await using var query = new NpgsqlCommand("""
                select snapshot::text from (
                    select distinct on (series_id) series_id,snapshot from finance_payments.instrument_event
                    where tenant_id=$1 and legal_entity_id=$2 order by series_id,version desc
                ) current_face
                where exists (select from jsonb_array_elements(snapshot->'Face'->'Allocations') a
                              where a->>'OpenItemId'=any($3))
                order by series_id
                """,context.Connection,context.Transaction);
            query.Parameters.AddWithValue(tenant.Value);
            query.Parameters.AddWithValue(entity);
            query.Parameters.AddWithValue(items.Select(i => i.ToString("D")).ToArray());
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                var e = JsonSerializer.Deserialize<InstrumentEvent>(reader.GetString(0))!;
                foreach (var line in e.Face.Allocations!.Where(l => items.Contains(l.OpenItemId)))
                    rows.Add(new(e.SeriesId,e.Face.InstrumentId,line.OpenItemId,e.Face.PartyId,e.Face.Currency,e.State,
                        e.Face.Maturity,line.Amount,e.State is "Returned" or "Cancelled" or "ClearanceEvidenceMatched" ? 0m : line.Amount));
            }
            return rows;
        },ct);

    public Task<InstrumentEvent> RecordAsync(TenantId tenant, Guid entity, Guid series, Guid actor, string key,
        InstrumentCommand input, CancellationToken ct) => transactions.ExecuteAsync<InstrumentEvent>(tenant,async (context,token) =>
    {
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { series,actor,input })));
        await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true),pg_advisory_xact_lock(hashtextextended($2,0))",context.Connection,context.Transaction);
        scope.Parameters.AddWithValue(entity.ToString("D"));
        scope.Parameters.AddWithValue($"{tenant.Value}:{entity}:instrument:{series}");
        await scope.ExecuteNonQueryAsync(token);
        await using var prior = new NpgsqlCommand("""
            select snapshot::text,request_hash,operation_key from finance_payments.instrument_event
            where tenant_id=$1 and legal_entity_id=$2 and (series_id=$3 or operation_key=$4)
            order by (operation_key=$4) desc,version desc limit 1
            """,context.Connection,context.Transaction);
        prior.Parameters.AddWithValue(tenant.Value);
        prior.Parameters.AddWithValue(entity);
        prior.Parameters.AddWithValue(series);
        prior.Parameters.AddWithValue(key);
        InstrumentEvent? previous = null;
        await using (var reader = await prior.ExecuteReaderAsync(token))
        {
            if (await reader.ReadAsync(token))
            {
                previous = JsonSerializer.Deserialize<InstrumentEvent>(reader.GetString(0))!;
                if (reader.GetString(2) == key)
                    return reader.GetString(1) == hash ? previous : throw new PaymentException("payments.idempotency_conflict","The request has changed.");
            }
        }
        if (input.TreasuryAccountId is Guid account)
        {
            if (input.EventType != "Presented" || previous is null ||
                await accounts.GetAsync(tenant,entity,account,token) is not { Type: TreasuryAccountType.Bank, Status: TreasuryAccountStatus.Active } bankAccount ||
                bankAccount.CurrencyCode is { } currency && currency != previous.Face.Currency)
                throw new PaymentException("payments.instrument_account_invalid","Check the presenting bank account and currency.");
        }
        InstrumentBankEvidence? evidence = null;
        InstrumentEvent? presentation = null;
        if (input.StatementLineId is Guid line)
        {
            // Different series must not claim the same statement evidence concurrently.
            await using var guard = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))",context.Connection,context.Transaction);
            guard.Parameters.AddWithValue($"{tenant.Value}:{entity}:instrument-line:{line}");
            await guard.ExecuteNonQueryAsync(token);
            await using var lookup = new NpgsqlCommand("""
                select snapshot::text from finance_payments.instrument_event
                 where tenant_id=$1 and legal_entity_id=$2 and series_id=$3 and event_type='Presented'
                   and not exists (select from finance_payments.instrument_event used
                      where used.tenant_id=$1 and used.legal_entity_id=$2 and used.snapshot->'BankEvidence'->>'StatementLineId'=$4)
                 order by version desc limit 1
                """,context.Connection,context.Transaction);
            lookup.Parameters.AddWithValue(tenant.Value);
            lookup.Parameters.AddWithValue(entity);
            lookup.Parameters.AddWithValue(series);
            lookup.Parameters.AddWithValue(line.ToString("D"));
            if (await lookup.ExecuteScalarAsync(token) is string json)
            {
                presentation = JsonSerializer.Deserialize<InstrumentEvent>(json);
                evidence = await banking.ReadAsync(tenant,entity,line,token);
                if (evidence?.BookingDate > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)) evidence = null;
            }
        }
        var next = InstrumentRules.Next(series,previous,input,evidence,presentation);
        if (input.Face?.Allocations is { } allocations)
        {
            // Serialize different series covering the same invoice. A custody transfer never re-reserves paper.
            var ids = allocations.Select(l => l.OpenItemId).Order().ToArray();
            foreach (var id in ids)
            {
                await using var gate = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))",context.Connection,context.Transaction);
                gate.Parameters.AddWithValue($"{tenant.Value}:{entity}:paper-coverage:{id}");
                await gate.ExecuteNonQueryAsync(token);
            }
            var items = (await receivables.ReadAsync(tenant,entity,ids,token)).ToDictionary(i => i.ItemId);
            var live = (await CoverageAsync(tenant,entity,ids,token)).ToLookup(i => i.OpenItemId);
            foreach (var allocation in allocations)
            {
                decimal? available=null;
                if (items.TryGetValue(allocation.OpenItemId,out var item))
                {
                    if(item.BuyerId==next.Face.PartyId && item.Currency==next.Face.Currency)
                        available=item.Outstanding;
                }
                else
                {
                    // Opening receivables have no historical invoice to recreate.
                    var opening=await subledger.GetOpenItemAsync(tenant,new(entity),allocation.OpenItemId,token);
                    if(opening is { SourceType:"OpeningBalance", Direction:SubledgerDirectionContract.Receivable,
                        Polarity:SubledgerPolarityContract.Debit } && opening.PartyId==next.Face.PartyId &&
                        opening.LegalEntityId==entity && opening.TransactionCurrency==next.Face.Currency)
                        available=decimal.Parse(opening.OpenTransactionAmount,System.Globalization.CultureInfo.InvariantCulture);
                }
                if (!available.HasValue || allocation.Amount > available.Value-live[allocation.OpenItemId].Sum(i => i.ActiveCoverage))
                    throw new PaymentException("payments.instrument_allocation_invalid","Check the remaining uncovered invoice amount.");
            }
        }
        await using var insert = new NpgsqlCommand("""
            insert into finance_payments.instrument_event
            (tenant_id,legal_entity_id,series_id,version,instrument_id,party_id,event_type,occurred_on,evidence_ref,actor_id,operation_key,request_hash,snapshot)
            values ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13::jsonb) on conflict do nothing
            """,context.Connection,context.Transaction);
        object[] args = [tenant.Value,entity,series,next.Version,next.Face.InstrumentId,next.Face.PartyId,next.EventType,
            next.OccurredOn,next.EvidenceReference,actor,key,hash,JsonSerializer.Serialize(next)];
        foreach (var arg in args) insert.Parameters.AddWithValue(arg);
        if (await insert.ExecuteNonQueryAsync(token) != 1)
            throw new PaymentException("payments.instrument_conflict","An instrument or operation already exists.");
        return next;
    },ct);

    public async Task<InstrumentEvidenceReconciliation?> ReconcileAsync(TenantId tenant, Guid entity, Guid series, int version, CancellationToken ct)
    {
        if (version < 1) return null;
        var history = await HistoryAsync(tenant,entity,series,version - 1,ct);
        var entry = history.Count == 0 ? null : history[0];
        if (entry?.Version != version || entry.BankEvidence is not { } recorded) return null;
        var current = await banking.ReadAsync(tenant,entity,recorded.StatementLineId,ct);
        return new(series,version,current == recorded ? "Verified" : "ReconciliationRequired",recorded,current);
    }

    public Task<IReadOnlyList<InstrumentEvent>> HistoryAsync(TenantId tenant, Guid entity, Guid series, int after, CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<InstrumentEvent>>(tenant,async (context,token) =>
        {
            await using var scope = new NpgsqlCommand("select set_config('app.legal_entity_id',$1,true)",context.Connection,context.Transaction);
            scope.Parameters.AddWithValue(entity.ToString("D"));
            await scope.ExecuteNonQueryAsync(token);
            await using var query = new NpgsqlCommand("""
                select snapshot::text from finance_payments.instrument_event
                where tenant_id=$1 and legal_entity_id=$2 and series_id=$3 and version>$4
                order by version limit 100
                """,context.Connection,context.Transaction);
            query.Parameters.AddWithValue(tenant.Value);
            query.Parameters.AddWithValue(entity);
            query.Parameters.AddWithValue(series);
            query.Parameters.AddWithValue(after);
            var rows = new List<InstrumentEvent>();
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) rows.Add(JsonSerializer.Deserialize<InstrumentEvent>(reader.GetString(0))!);
            return rows;
        },ct);
}
