using Modules.RealEstateDevelopment.DTOs;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class CollectionRepository(NpgsqlDataSource source)
{
    public Task<T> WithTargetLockAsync<T>(TenantId tenant, Guid entity, Shared.Contracts.Payments.CreditHold hold,
        Func<bool,Task<T>> execute, CancellationToken ct) => ScopedAsync(tenant,entity,async (db,tx) =>
    {
        await using var gate = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))",db,tx);
        gate.Parameters.AddWithValue($"{tenant.Value:D}:{entity:D}");
        await gate.ExecuteNonQueryAsync(ct);
        await using var target = new NpgsqlCommand("""
            select id from business_real_estate.sale_contract c
            where tenant_id=$1 and legal_entity_id=$2 and id=$3 and current_revision=$4 and state='Recorded'
              and legal_effect_state not in ('Rejected','Blocked')
              and not exists(select from business_real_estate.reservation r where r.tenant_id=$1 and r.legal_entity_id=$2
                 and r.deposit_payment_id=$5 and (r.id is distinct from c.reservation_id or r.state <> 'Converted'
                 or r.deposit_state not in ('VerifiedPending','VerifiedCleared'))) for update
            """,db,tx);
        foreach (var value in new object[]{tenant.Value,entity,hold.ContractId,hold.Revision,hold.PaymentId})
            target.Parameters.AddWithValue(value);
        if (await target.ExecuteScalarAsync(ct) is null) throw new RealEstateDevelopmentException("realestate.reservation_target_invalid",409);
        await using var linked = new NpgsqlCommand("""
            select exists(select from business_real_estate.issued_obligation where tenant_id=$1 and legal_entity_id=$2
                and contract_id=$3 and sequence_no=$4)
            """,db,tx);
        foreach (var value in new object[]{tenant.Value,entity,hold.ContractId,hold.Sequence}) linked.Parameters.AddWithValue(value);
        return await execute((bool)(await linked.ExecuteScalarAsync(ct))!);
    },ct);

    public Task<bool> RecordEventAsync(TenantId tenant, Guid entity, Guid contract, Guid actor, string key, ScheduleEvent input,
        CancellationToken ct) => ScopedAsync(tenant,entity,async (db,tx) =>
    {
        await using var insert = new NpgsqlCommand("""
            with current_contract as (
                select id from business_real_estate.sale_contract
                where tenant_id=$1 and legal_entity_id=$2 and id=$3 and current_revision=$4 and state='Recorded'
                    and legal_effect_state not in ('Rejected','Blocked') for update
            )
            insert into business_real_estate.schedule_event
                (tenant_id,legal_entity_id,contract_id,revision,sequence_no,occurrence_date,trigger_reference,evidence_reference,actor_id,operation_key)
            select $1,$2,id,$4,$5,$6,$7,$8,$9,$10 from current_contract on conflict do nothing
            """,db,tx);
        object[] args = [tenant.Value,entity,contract,input.Revision,input.Sequence,input.OccurrenceDate,input.TriggerReference,input.EvidenceReference,actor,key];
        foreach (var arg in args) insert.Parameters.AddWithValue(arg);
        if (await insert.ExecuteNonQueryAsync(ct) == 1) return true;
        await using var replay = new NpgsqlCommand("""
            select exists(select from business_real_estate.schedule_event where tenant_id=$1 and legal_entity_id=$2
              and contract_id=$3 and revision=$4 and sequence_no=$5 and occurrence_date=$6 and trigger_reference=$7
              and evidence_reference=$8 and actor_id=$9 and operation_key=$10)
            """,db,tx);
        foreach (var arg in args) replay.Parameters.AddWithValue(arg);
        return (bool)(await replay.ExecuteScalarAsync(ct))!;
    },ct);

    public Task<List<CollectionScheduleRow>> ScheduleAsync(TenantId tenant, Guid entity, Guid? contract, Guid? buyer,
        int offset, int limit, CancellationToken ct, Guid? right = null, string? search = null, string? component = null) => ScopedAsync(tenant,entity,async (db,tx) =>
    {
        await using var query = new NpgsqlCommand("""
            select c.id,c.contract_number,c.current_revision,c.signed_on,s.line::text,
                   o.sequence_no,o.invoice_id,o.open_item_id,o.buyer_id,o.evidence,e.occurrence_date,
                   c.property_right_id,u.unit_code,array(select distinct p.party_id from business_real_estate.contract_party_role p
                       where p.tenant_id=c.tenant_id and p.legal_entity_id=c.legal_entity_id and p.contract_id=c.id
                         and p.role_code in ('Buyer','CoBuyer') order by p.party_id)
            from business_real_estate.sale_contract c
            left join business_real_estate.property_right pr on pr.tenant_id=c.tenant_id and pr.legal_entity_id=c.legal_entity_id and pr.id=c.property_right_id
            left join business_real_estate.property_unit u on u.tenant_id=c.tenant_id and u.legal_entity_id=c.legal_entity_id and u.id=pr.unit_id
            join business_real_estate.sale_contract_revision v on v.tenant_id=c.tenant_id and v.legal_entity_id=c.legal_entity_id
                and v.contract_id=c.id and v.revision=c.current_revision
            cross join lateral jsonb_array_elements(v.schedule_snapshot) with ordinality s(line,ordinal)
            left join business_real_estate.schedule_event e on e.tenant_id=c.tenant_id and e.legal_entity_id=c.legal_entity_id
                and e.contract_id=c.id and e.revision<=v.revision and e.sequence_no=(s.line->>'Sequence')::integer
            left join business_real_estate.issued_obligation o on o.tenant_id=c.tenant_id and o.legal_entity_id=c.legal_entity_id
                and o.contract_id=c.id and o.revision<=v.revision and o.sequence_no=(s.line->>'Sequence')::integer
            where c.tenant_id=$1 and c.legal_entity_id=$2 and ($3::uuid is null or c.id=$3)
                and ($7::uuid is null or c.property_right_id=$7)
                and ($8::text is null or strpos(lower(c.contract_number),lower($8))>0 or strpos(lower(u.unit_code),lower($8))>0)
                and ($9::text is null or s.line->>'ComponentCode'=$9)
                and c.state='Recorded' and c.legal_effect_state not in ('Blocked','Rejected')
                and ($4::uuid is null or exists(select from business_real_estate.contract_party_role p
                    where p.tenant_id=c.tenant_id and p.legal_entity_id=c.legal_entity_id and p.contract_id=c.id
                        and p.party_id=$4 and p.role_code in ('Buyer','CoBuyer')))
            order by c.signed_on desc,c.id,s.ordinal limit $5 offset $6
            """,db,tx);
        object[] args = [tenant.Value,entity,(object?)contract ?? DBNull.Value,(object?)buyer ?? DBNull.Value,limit,offset,
            (object?)right ?? DBNull.Value,(object?)search ?? DBNull.Value,(object?)component ?? DBNull.Value];
        foreach (var arg in args) query.Parameters.AddWithValue(arg);
        var rows = new List<CollectionScheduleRow>();
        await using var r = await query.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var line = System.Text.Json.JsonSerializer.Deserialize<ContractScheduleInput>(r.GetString(4))
                ?? throw new RealEstateDevelopmentException("realestate.contract_snapshot_unavailable",409);
            if (!r.IsDBNull(10) && line.DueDateBasis == "EventTriggered") line = line with { DueDate = r.GetFieldValue<DateOnly>(10) };
            rows.Add(new(r.GetGuid(0),r.GetString(1),r.GetInt32(2),r.GetFieldValue<DateOnly>(3),line,
                r.IsDBNull(5) ? null : new(r.GetGuid(0),r.GetInt32(2),r.GetInt32(5),r.GetGuid(6),r.GetGuid(7),r.GetGuid(8),r.GetString(9)),
                r.GetGuid(11),r.IsDBNull(12) ? null : r.GetString(12),r.GetFieldValue<Guid[]>(13)));
        }
        return rows;
    },ct);

    private async Task<T> ScopedAsync<T>(TenantId tenant, Guid entity, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> action, CancellationToken ct)
    {
        await using var db = await source.OpenConnectionAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", db, tx);
        scope.Parameters.AddWithValue(tenant.Value.ToString("D"));
        scope.Parameters.AddWithValue(entity.ToString("D"));
        await scope.ExecuteNonQueryAsync(ct);
        var result = await action(db, tx);
        await tx.CommitAsync(ct);
        return result;
    }

    public Task<bool> LinkAsync(TenantId tenant, Guid entity, Guid actor, string key, IssuedObligation link, CancellationToken ct) =>
        ScopedAsync(tenant, entity, async (db, tx) =>
        {
            await using var insert = new NpgsqlCommand("""
                with eligible as (
                  select id from business_real_estate.sale_contract
                  where tenant_id=$1 and legal_entity_id=$2 and id=$3 and current_revision=$4
                    and state='Recorded' and legal_effect_state not in ('Rejected','Blocked') for update
                )
                insert into business_real_estate.issued_obligation
                  (tenant_id,legal_entity_id,contract_id,revision,sequence_no,invoice_id,open_item_id,buyer_id,evidence,operation_key,actor_id)
                select $1,$2,id,$4,$5,$6,$7,$8,$9,$10,$11 from eligible on conflict do nothing
                """, db, tx);
            object[] args = [tenant.Value,entity,link.ContractId,link.Revision,link.Sequence,link.InvoiceId,link.OpenItemId,link.BuyerId,link.Evidence,key,actor];
            foreach (var value in args) insert.Parameters.AddWithValue(value);
            if (await insert.ExecuteNonQueryAsync(ct) == 1) return true;
            await using var replay = new NpgsqlCommand("""
                select exists(select from business_real_estate.issued_obligation
                where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 and revision=$4 and sequence_no=$5
                  and invoice_id=$6 and open_item_id=$7 and buyer_id=$8 and evidence=$9 and operation_key=$10 and actor_id=$11)
                """, db, tx);
            foreach (var value in args) replay.Parameters.AddWithValue(value);
            return (bool)(await replay.ExecuteScalarAsync(ct))!;
        }, ct);

    public Task<List<IssuedObligation>> ReadAsync(TenantId tenant, Guid entity, Guid[] contracts, CancellationToken ct, Guid? receipt = null) =>
        ScopedAsync(tenant, entity, async (db, tx) =>
        {
            await using var command = new NpgsqlCommand("""
                select o.contract_id,c.current_revision,o.sequence_no,o.invoice_id,o.open_item_id,o.buyer_id,o.evidence
                from business_real_estate.issued_obligation o
                join business_real_estate.sale_contract c on c.tenant_id=o.tenant_id and c.legal_entity_id=o.legal_entity_id
                  and c.id=o.contract_id and c.current_revision>=o.revision
                where o.tenant_id=$1 and o.legal_entity_id=$2 and o.contract_id=any($3)
                  and c.state='Recorded' and c.legal_effect_state not in ('Rejected','Blocked')
                  and not exists (
                    select from business_real_estate.reservation r
                    where r.tenant_id=c.tenant_id and r.legal_entity_id=c.legal_entity_id and r.deposit_payment_id=$4::uuid
                      and (r.id is distinct from c.reservation_id or r.state <> 'Converted'
                        or r.deposit_state not in ('VerifiedPending','VerifiedCleared')))
                order by o.contract_id,o.sequence_no
                """, db, tx);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(contracts);
            command.Parameters.AddWithValue((object?)receipt ?? DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<IssuedObligation>();
            while (await reader.ReadAsync(ct))
                rows.Add(new(reader.GetGuid(0),reader.GetInt32(1),reader.GetInt32(2),reader.GetGuid(3),reader.GetGuid(4),reader.GetGuid(5),reader.GetString(6)));
            return rows;
        }, ct);
}
