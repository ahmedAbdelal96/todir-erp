using System.Text.Json;
using Core.Transactions;
using Modules.RealEstateDevelopment.DTOs;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class AmendmentRepository(ITransactionCoordinator transactions, Shared.Contracts.Payments.ICustomerCreditReader credits)
{
    public Task<AmendmentRecord> ActionAsync(TenantId tenant,Guid entity,Guid contract,Guid action,CancellationToken ct) =>
        transactions.ExecuteAsync<AmendmentRecord>(tenant,async (context,token) =>
        {
            await ScopeAsync(context,entity,token);
            await using var query = Command(context,"""
                select snapshot::text from business_real_estate.contract_amendment
                where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 and id=$4
                """,tenant.Value,entity,contract,action);
            return await query.ExecuteScalarAsync(token) is string value ? JsonSerializer.Deserialize<AmendmentRecord>(value)! :
                throw new RealEstateDevelopmentException("realestate.amendment_missing",404);
        },ct);

    public Task<string> CheckRightsAsync(TenantId tenant, Guid entity, Guid contract, Guid target, CancellationToken ct) =>
        transactions.ExecuteAsync<string>(tenant,async (context,token) =>
        {
            await ScopeAsync(context,entity,token);
            return await TargetAsync(context,tenant,entity,contract,target,token);
        },ct);

    private static async Task<string> TargetAsync(ITransactionContext context,TenantId tenant,Guid entity,Guid contract,Guid target,CancellationToken ct)
    {
        await using var rights = Command(context,"""
            select concat(r.version,':',p.version,':',d.version,':',a.version)
            from business_real_estate.sale_contract c
            join business_real_estate.property_right a on a.tenant_id=c.tenant_id and a.legal_entity_id=c.legal_entity_id and a.id=c.property_right_id
            join business_real_estate.property_right r on r.tenant_id=c.tenant_id and r.legal_entity_id=c.legal_entity_id and r.id=$4
            join business_real_estate.property_unit p on p.tenant_id=r.tenant_id and p.legal_entity_id=r.legal_entity_id and p.id=r.unit_id
            join business_real_estate.development d on d.tenant_id=r.tenant_id and d.legal_entity_id=r.legal_entity_id and d.id=r.development_id
            where c.tenant_id=$1 and c.legal_entity_id=$2 and c.id=$3 and a.active and r.active and r.id<>a.id
              and d.legal_seller_party_id=c.legal_seller_party_id and d.authority_state='Verified'
              and p.release_state='Released' and p.operational_state='Active'
              and exists(select from business_real_estate.property_right_atom t
                where t.tenant_id=$1 and t.legal_entity_id=$2 and t.property_right_id=$4)
              and not exists(select from business_real_estate.property_right_atom t
                join business_real_estate.active_right_slot s on s.tenant_id=t.tenant_id and s.legal_entity_id=t.legal_entity_id and s.atom_id=t.atom_id
                where t.tenant_id=$1 and t.legal_entity_id=$2 and t.property_right_id=$4)
            for share of r,p,d,a
            """,tenant.Value,entity,contract,target);
        return await rights.ExecuteScalarAsync(ct) as string ?? throw new RealEstateDevelopmentException("realestate.swap_target_unavailable",409);
    }

    private static NpgsqlCommand Command(ITransactionContext context, string sql, params object[] args)
    {
        var command = new NpgsqlCommand(sql,context.Connection,context.Transaction);
        foreach (var arg in args) command.Parameters.AddWithValue(arg);
        return command;
    }

    private static async Task ScopeAsync(ITransactionContext context, Guid entity, CancellationToken ct)
    {
        await using var scope = Command(context,"select set_config('app.legal_entity_id',$1,true)",entity.ToString("D"));
        await scope.ExecuteNonQueryAsync(ct);
    }

    public Task<IReadOnlyList<AmendmentRecord>> HistoryAsync(TenantId tenant,Guid entity,Guid contract,int offset,CancellationToken ct) =>
        transactions.ExecuteAsync<IReadOnlyList<AmendmentRecord>>(tenant,async (context,token) =>
        {
            await ScopeAsync(context,entity,token);
            await using var query = Command(context,"""
                select snapshot::text from business_real_estate.contract_amendment
                where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3
                order by created_at desc,id limit 20 offset $4
                """,tenant.Value,entity,contract,offset);
            var results = new List<AmendmentRecord>();
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) results.Add(JsonSerializer.Deserialize<AmendmentRecord>(reader.GetString(0))!);
            return results;
        },ct);

    public Task<AmendmentRecord?> SaveAsync(TenantId tenant, Guid entity, Guid actor, Guid contract, string key, string hash,
        AmendmentPreview? preview, CancellationToken ct) =>
        transactions.ExecuteAsync<AmendmentRecord?>(tenant,async (context,token) =>
        {
            await ScopeAsync(context,entity,token);
            if (preview != null)
            {
                await using var gate = Command(context,"select pg_advisory_xact_lock(hashtextextended($1,0))",
                    $"{tenant.Value}:{entity}:amendment:{key}");
                await gate.ExecuteNonQueryAsync(token);
            }
            await using var prior = Command(context,"""
                select request_hash,snapshot::text from business_real_estate.contract_amendment
                where tenant_id=$1 and legal_entity_id=$2 and operation_key=$3
                """,tenant.Value,entity,key);
            await using (var reader = await prior.ExecuteReaderAsync(token))
            {
                if (await reader.ReadAsync(token))
                    return reader.GetString(0) == hash ? JsonSerializer.Deserialize<AmendmentRecord>(reader.GetString(1)) :
                        throw new RealEstateDevelopmentException("realestate.idempotency_conflict",409);
            }
            if (preview == null) return null;
            var terms = preview.Terms;
            // Use the same claim serialization boundary as hold, conversion and direct sale.
            await using var rightsGate = Command(context,"select pg_advisory_xact_lock(hashtextextended($1,0))",$"{tenant.Value:D}:{entity:D}");
            await rightsGate.ExecuteNonQueryAsync(token);
            if (terms.TargetRightId is Guid target && preview.RightsVersion != await TargetAsync(context,tenant,entity,contract,target,token))
                throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
            await using var locked = Command(context,"""
                select current_revision from business_real_estate.sale_contract where tenant_id=$1 and legal_entity_id=$2
                    and id=$3 and state='Recorded' and legal_effect_state not in ('Blocked','Rejected') for update
                """,tenant.Value,entity,contract);
            if ((await locked.ExecuteScalarAsync(token)) is not int revision || revision != terms.ExpectedRevision)
                throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
            if (terms.Kind is "Cancellation" or "Termination" or "Release" or "Refund")
            {
                await using var duplicate = Command(context,"""
                    select exists(select from business_real_estate.contract_amendment
                        where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 and kind=$4 and prior_revision=$5)
                    """,tenant.Value,entity,contract,terms.Kind,revision);
                if ((bool)(await duplicate.ExecuteScalarAsync(token))!)
                    throw new RealEstateDevelopmentException("realestate.action_already_recorded",409);
            }
            var record = new AmendmentRecord(Guid.CreateVersion7(),preview);
            if (preview.State == "CommercialRevision")
            {
                if (await credits.HasReservationAsync(tenant,entity,contract,token))
                    throw new RealEstateDevelopmentException("realestate.amendment_rows_protected",409);
                // Copy untouched raw rows, including unresolved triggers, without materializing read-time dates.
                await using var revise = Command(context,"""
                    insert into business_real_estate.sale_contract_revision
                      (tenant_id,id,legal_entity_id,contract_id,revision,currency_code,total_consideration,
                       commercial_snapshot,schedule_snapshot,source_offer_revision_id,reason,created_by)
                    select tenant_id,$5,legal_entity_id,contract_id,revision+1,currency_code,total_consideration,
                      commercial_snapshot || jsonb_build_object('amendmentId',$6::uuid,'previousRevision',revision),
                      coalesce((select jsonb_agg(line order by ordinal) from jsonb_array_elements(schedule_snapshot)
                        with ordinality s(line,ordinal) where not ((line->>'Sequence')::integer=any($7))), '[]'::jsonb) || $8::jsonb,
                      source_offer_revision_id,$9,$10
                    from business_real_estate.sale_contract_revision v
                    where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 and revision=$4
                    and not exists(select from business_real_estate.issued_obligation o
                      where o.tenant_id=$1 and o.legal_entity_id=$2 and o.contract_id=$3 and o.sequence_no=any($7))
                    and not exists(select from business_real_estate.schedule_event e
                      where e.tenant_id=$1 and e.legal_entity_id=$2 and e.contract_id=$3 and e.sequence_no=any($7))
                    """,tenant.Value,entity,contract,revision,Guid.CreateVersion7(),record.Id,terms.Sequences!.ToArray(),
                    JsonSerializer.Serialize(terms.Replacements),terms.Reason,actor);
                if (await revise.ExecuteNonQueryAsync(token) != 1) throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
                await using var advance = Command(context,"""
                    update business_real_estate.sale_contract set current_revision=current_revision+1
                    where tenant_id=$1 and legal_entity_id=$2 and id=$3 and current_revision=$4
                    """,tenant.Value,entity,contract,revision);
                if (await advance.ExecuteNonQueryAsync(token) != 1) throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
            }
            await using var insert = Command(context,"""
                insert into business_real_estate.contract_amendment
                    (tenant_id,legal_entity_id,contract_id,id,prior_revision,result_revision,kind,state,effective_on,
                     operation_key,request_hash,snapshot,actor_id)
                values ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12::jsonb,$13)
                """,tenant.Value,entity,contract,record.Id,revision,preview.ResultRevision,terms.Kind,preview.State,
                terms.EffectiveOn,key,hash,JsonSerializer.Serialize(record),actor);
            await insert.ExecuteNonQueryAsync(token);
            return record;
        },ct);
}
