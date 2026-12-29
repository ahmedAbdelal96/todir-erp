using System.Security.Cryptography;
using System.Text.Json;
using Core.Transactions;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Payments;

namespace Modules.Payments.Repositories;

public sealed class InstrumentRepository(ITransactionCoordinator transactions) : ICustomerInstrumentReader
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
                        e.Face.Maturity,line.Amount,e.State is "Returned" or "Cancelled" ? 0m : line.Amount));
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
        var next = InstrumentRules.Next(series,previous,input);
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
