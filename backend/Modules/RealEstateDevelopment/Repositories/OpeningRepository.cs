using System.Text.Json;
using Modules.RealEstateDevelopment.DTOs;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class OpeningRepository(NpgsqlDataSource source)
{
    public async Task<Dictionary<Guid,(Guid Item,DateOnly Cutoff,OpeningRow Row)>> LinksAsync(
        TenantId tenant, Guid entity, Guid[] contracts, CancellationToken ct)
    {
        await using var db=await source.OpenConnectionAsync(ct);
        await using var tx=await db.BeginTransactionAsync(ct);
        await using var scope=new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)",db,tx);
        scope.Parameters.AddWithValue(tenant.Value.ToString());
        scope.Parameters.AddWithValue(entity.ToString());
        await scope.ExecuteNonQueryAsync(ct);
        await using var query=new NpgsqlCommand("""
            select l.contract_id,l.item_id,(m.payload->>'Cutoff')::date,r.value::text
            from business_real_estate.opening_link l join business_real_estate.opening_manifest m
            on m.tenant_id=l.tenant_id and m.legal_entity_id=l.legal_entity_id and m.id=l.batch_id
            cross join lateral jsonb_array_elements(m.payload->'Rows') r
            where l.contract_id=any($1) and r.value->>'RowKey'=l.row_key
            """,db,tx);
        query.Parameters.AddWithValue(contracts);
        await using var reader=await query.ExecuteReaderAsync(ct);
        var result=new Dictionary<Guid,(Guid,DateOnly,OpeningRow)>();
        while(await reader.ReadAsync(ct))
            result.Add(reader.GetGuid(0),(reader.GetGuid(1),reader.GetFieldValue<DateOnly>(2),
                JsonSerializer.Deserialize<OpeningRow>(reader.GetString(3))!));
        return result;
    }

    public async Task<(Guid Id, OpeningManifest Data, bool Linked)> AccessAsync(TenantId tenant, Guid entity,
        Guid actor, Guid id, string? key, OpeningManifest? input, Dictionary<Guid,Guid>? items, CancellationToken ct)
    {
        await using var db = await source.OpenConnectionAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        NpgsqlCommand Query(string sql, params object[] args)
        {
            var cmd = new NpgsqlCommand(sql,db,tx);
            foreach(var arg in args) cmd.Parameters.AddWithValue(arg);
            return cmd;
        }
        await using(var scope = Query("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)",
            tenant.Value.ToString(),entity.ToString()))
            await scope.ExecuteNonQueryAsync(ct);
        if(input != null)
        {
            await using var save = Query("""
                insert into business_real_estate.opening_manifest(tenant_id,legal_entity_id,id,operation_key,payload,actor_id)
                values($1,$2,$3,$4,$5::jsonb,$6) on conflict do nothing
                """,tenant.Value,entity,id,key!,JsonSerializer.Serialize(input),actor);
            await save.ExecuteNonQueryAsync(ct);
        }
        if(items!=null)
        {
            await using var gate=Query("select pg_advisory_xact_lock(hashtextextended($1,0))", $"{tenant.Value}:{entity}:opening:{id}");
            await gate.ExecuteNonQueryAsync(ct);
        }
        await using var read = Query("""
            select id,payload::text,exists(select from business_real_estate.opening_link where batch_id=m.id),
                ($3::jsonb is null or payload=$3::jsonb)
            from business_real_estate.opening_manifest m
            where (case when $1::text is null then id=$2 else operation_key=$1 end)
            """,(object?)key??DBNull.Value,id,input==null?DBNull.Value:JsonSerializer.Serialize(input));
        await using var reader = await read.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.opening_missing",404);
        if(!reader.GetBoolean(3)) throw new RealEstateDevelopmentException("realestate.opening_conflict",409);
        id=reader.GetGuid(0);
        var data=JsonSerializer.Deserialize<OpeningManifest>(reader.GetString(1))!;
        var linked=reader.GetBoolean(2);
        await reader.CloseAsync();
        if(!linked && items!=null)
        {
            foreach(var row in data.Rows.OrderBy(r=>r.ContractId))
            {
                await using var link=Query("""
                    insert into business_real_estate.opening_link
                    (tenant_id,legal_entity_id,batch_id,source_system,row_key,contract_id,item_id,actor_id)
                    select tenant_id,legal_entity_id,$1,$2,$3,id,$4,$5 from business_real_estate.sale_contract
                    where id=$6 and current_revision=$7 and state='Recorded' for update
                    on conflict do nothing
                    """,id,data.SourceSystem,row.RowKey,items[row.ContractId],actor,row.ContractId,row.Revision);
                if(await link.ExecuteNonQueryAsync(ct)!=1) throw new RealEstateDevelopmentException("realestate.opening_conflict",409);
            }
            linked=true;
        }
        await tx.CommitAsync(ct);
        return (id,data,linked);
    }
}
