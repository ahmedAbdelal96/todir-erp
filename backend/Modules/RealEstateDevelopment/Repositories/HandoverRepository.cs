using System.Security.Cryptography;
using System.Text.Json;
using Modules.RealEstateDevelopment.DTOs;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class HandoverRepository(NpgsqlDataSource source)
{
    public async Task<IReadOnlyList<HandoverEvent>> ReadAsync(TenantId tenant,Guid entity,Guid contract,CancellationToken ct)
    {
        await using var db=await source.OpenConnectionAsync(ct);
        await using var tx=await db.BeginTransactionAsync(ct);
        await Scope(db,tx,tenant,entity,ct);
        await using var cmd=new NpgsqlCommand("""
            select id,contract_revision,property_right_id,event_kind,occurred_on,evidence_reference,
                   support_case_id,project_state,created_at,appointment_on,recipient_party_id,authority_reference,checklist_reference,file_ref,file_sha256
            from business_real_estate.handover_event
            where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 order by created_at,id
            """,db,tx);
        Add(cmd,tenant.Value,entity,contract);
        var rows=new List<HandoverEvent>();
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))
            rows.Add(new(reader.GetGuid(0),contract,reader.GetInt32(1),reader.GetGuid(2),reader.GetString(3),
                reader.GetFieldValue<DateOnly>(4),reader.GetString(5),reader.IsDBNull(6)?null:reader.GetGuid(6),
                reader.GetString(7),reader.GetFieldValue<DateTimeOffset>(8),
                reader.IsDBNull(9)?null:reader.GetFieldValue<DateOnly>(9),reader.IsDBNull(10)?null:reader.GetGuid(10),
                reader.IsDBNull(11)?null:reader.GetString(11),reader.IsDBNull(12)?null:reader.GetString(12),
                reader.IsDBNull(13)?null:reader.GetGuid(13),reader.IsDBNull(14)?null:reader.GetString(14)));
        return rows;
    }

    public async Task<HandoverEvent> RecordAsync(TenantId tenant,Guid entity,Guid contract,Guid right,int revision,
        Guid actor,string key,string projectState,RecordHandoverEvent request,string? digest,CancellationToken ct)
    {
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {contract,request})));
        await using var db=await source.OpenConnectionAsync(ct);
        await using var tx=await db.BeginTransactionAsync(ct);
        await Scope(db,tx,tenant,entity,ct);
        await using(var gate=new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))",db,tx))
        {
            gate.Parameters.AddWithValue($"{tenant.Value}:{entity}:{contract}:handover");
            await gate.ExecuteNonQueryAsync(ct);
        }
        // Keys are unique across all contracts in an entity.
        await using(var operation=new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))",db,tx))
        {
            operation.Parameters.AddWithValue($"{tenant.Value}:{entity}:handover-key:{key}");
            await operation.ExecuteNonQueryAsync(ct);
        }
        await using(var prior=new NpgsqlCommand("""
            select id,contract_revision,property_right_id,event_kind,occurred_on,evidence_reference,
                   support_case_id,project_state,created_at,request_hash,appointment_on,recipient_party_id,authority_reference,checklist_reference,file_ref,file_sha256
            from business_real_estate.handover_event
            where tenant_id=$1 and legal_entity_id=$2 and operation_key=$3
            """,db,tx))
        {
            Add(prior,tenant.Value,entity,key);
            await using var reader=await prior.ExecuteReaderAsync(ct);
            if(await reader.ReadAsync(ct))
            {
                if(reader.GetString(9)!=hash) throw new RealEstateDevelopmentException("realestate.handover_idempotency_conflict",409);
                return new(reader.GetGuid(0),contract,reader.GetInt32(1),reader.GetGuid(2),reader.GetString(3),
                    reader.GetFieldValue<DateOnly>(4),reader.GetString(5),reader.IsDBNull(6)?null:reader.GetGuid(6),
                    reader.GetString(7),reader.GetFieldValue<DateTimeOffset>(8),
                    reader.IsDBNull(10)?null:reader.GetFieldValue<DateOnly>(10),reader.IsDBNull(11)?null:reader.GetGuid(11),
                    reader.IsDBNull(12)?null:reader.GetString(12),reader.IsDBNull(13)?null:reader.GetString(13),
                    reader.IsDBNull(14)?null:reader.GetGuid(14),reader.IsDBNull(15)?null:reader.GetString(15));
            }
        }
        await using(var history=new NpgsqlCommand("""
            select event_kind,occurred_on,support_case_id,file_ref,contract_revision,property_right_id,appointment_on from business_real_estate.handover_event where tenant_id=$1 and legal_entity_id=$2
              and contract_id=$3 order by created_at,id
            """,db,tx))
        {
            Add(history,tenant.Value,entity,contract);
            var kinds=new List<string>();
            DateOnly? appointment=null;
            await using var reader=await history.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct))
            {
                var kind=reader.GetString(0);
                if(request.FileRef.HasValue && !reader.IsDBNull(3) && reader.GetGuid(3)==request.FileRef)
                    throw new RealEstateDevelopmentException("realestate.handover_file_already_linked",409);
                if(reader.GetGuid(5)!=right || kind=="ClearanceRecorded" && reader.GetInt32(4)!=revision) continue;
                if(kind=="AppointmentScheduled") appointment=reader.GetFieldValue<DateOnly>(6);
                if(request.SupportCaseId.HasValue && !reader.IsDBNull(2) && reader.GetGuid(2)==request.SupportCaseId)
                    throw new RealEstateDevelopmentException("realestate.handover_case_already_linked",409);
                if(kind is "KeysDelivered" or "KeysReturned" &&
                   request.EventKind is "KeysDelivered" or "KeysReturned" or "DefectReported" or "SignedHandoverEvidence" &&
                   reader.GetFieldValue<DateOnly>(1)>request.OccurredOn)
                    throw new RealEstateDevelopmentException("realestate.handover_sequence_invalid",409);
                kinds.Add(kind);
            }
            var scheduled=kinds.LastOrDefault(k=>k is "AppointmentScheduled" or "AppointmentCancelled" or "InspectionDeclined" or "NoShow" or "KeysDelivered")=="AppointmentScheduled";
            var delivered=kinds.LastOrDefault(k=>k is "KeysDelivered" or "KeysReturned")=="KeysDelivered";
            if(request.EventKind=="KeysDelivered" && delivered ||
               request.EventKind=="KeysReturned" && !delivered ||
               request.EventKind=="ClearanceRecorded" && kinds.Contains("ClearanceRecorded") ||
               request.EventKind is "DefectReported" or "SignedHandoverEvidence" && !delivered ||
               request.EventKind=="AppointmentScheduled" && (scheduled || delivered) ||
               request.EventKind is "AppointmentCancelled" or "NoShow" && !scheduled ||
               request.EventKind=="NoShow" && appointment>request.OccurredOn)
                throw new RealEstateDevelopmentException("realestate.handover_sequence_invalid",409);
        }
        var id=Guid.CreateVersion7();
        DateTimeOffset recordedAt;
        await using(var insert=new NpgsqlCommand("""
            insert into business_real_estate.handover_event
              (tenant_id,legal_entity_id,id,contract_id,contract_revision,property_right_id,event_kind,
               occurred_on,evidence_reference,support_case_id,actor_id,operation_key,request_hash,project_state,
               appointment_on,recipient_party_id,authority_reference,checklist_reference,file_ref,file_sha256)
            select $1,$2,$3,c.id,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$15,$16,$17,$18,$19,$20
            from business_real_estate.sale_contract c where c.tenant_id=$1 and c.legal_entity_id=$2
              and c.id=$14 and c.current_revision=$4 and c.property_right_id=$5 and c.state='Recorded'
            for share of c
            returning created_at
            """,db,tx))
        {
            Add(insert,tenant.Value,entity,id,revision,right,request.EventKind,request.OccurredOn,
                request.EvidenceReference,(object?)request.SupportCaseId??DBNull.Value,actor,key,hash,projectState,contract,
                (object?)request.AppointmentOn??DBNull.Value,(object?)request.RecipientPartyId??DBNull.Value,
                (object?)request.AuthorityReference??DBNull.Value,(object?)request.ChecklistReference??DBNull.Value,
                (object?)request.FileRef??DBNull.Value,(object?)digest??DBNull.Value);
            await using var saved=await insert.ExecuteReaderAsync(ct);
            if(!await saved.ReadAsync(ct))
                throw new RealEstateDevelopmentException("realestate.handover_contract_changed",409);
            recordedAt=saved.GetFieldValue<DateTimeOffset>(0);
        }
        await tx.CommitAsync(ct);
        return new(id,contract,revision,right,request.EventKind,request.OccurredOn,request.EvidenceReference,
            request.SupportCaseId,projectState,recordedAt,request.AppointmentOn,request.RecipientPartyId,
            request.AuthorityReference,request.ChecklistReference,request.FileRef,digest);
    }

    private static async Task Scope(NpgsqlConnection db,NpgsqlTransaction tx,TenantId tenant,Guid entity,CancellationToken ct)
    {
        await using var scope=new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)",db,tx);
        Add(scope,tenant.Value.ToString("D"),entity.ToString("D"));
        await scope.ExecuteNonQueryAsync(ct);
    }
    private static void Add(NpgsqlCommand command,params object[] values)
    {
        foreach(var value in values) command.Parameters.AddWithValue(value);
    }
}
