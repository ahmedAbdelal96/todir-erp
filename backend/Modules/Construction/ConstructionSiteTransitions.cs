using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed class ConstructionSiteTransitions(ConstructionStore store,IProjectStatementReader projects,IAuditWriter audit,
    Shared.Contracts.Platform.IPlatformFileReferenceCapability? files = null)
{
    private static async Task<ConstructionSiteDto?> ReadAsync(Npgsql.NpgsqlConnection c,Npgsql.NpgsqlTransaction t,TenantId tenant,Guid entity,Guid id,CancellationToken ct)
    {
        await using var cmd=Command(c,t,"""
          select id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at
          from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and id=$3
          """,tenant.Value,entity,id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var site = new ConstructionSiteDto(r.GetGuid(0),r.GetGuid(1),r.GetGuid(2),r.GetString(3),r.GetString(4),r.GetString(5),
            r.GetGuid(6),r.GetGuid(7),r.GetInt64(8),r.GetFieldValue<DateTimeOffset>(9),r.GetFieldValue<DateTimeOffset>(10));
        await r.DisposeAsync();
        await using var handover = Command(c,t,"""
          select v.revision,v.handed_over_on,v.work_scope,v.recipient,v.unresolved_items::text,
                 v.outstanding_contractual_obligations::text,v.evidence_file_refs,v.recorded_at,v.recorded_by,v.correction_reason
          from business_construction.construction_site_handover h
          join business_construction.construction_site_handover_revision v
            on v.tenant_id=h.tenant_id and v.legal_entity_id=h.legal_entity_id and v.site_id=h.site_id and v.revision=h.revision
          where h.tenant_id=$1 and h.legal_entity_id=$2 and h.site_id=$3
          """,tenant.Value,entity,id);
        await using var handoverReader = await handover.ExecuteReaderAsync(ct);
        if (!await handoverReader.ReadAsync(ct)) return site;
        using var unresolvedJson=System.Text.Json.JsonDocument.Parse(handoverReader.GetString(4));
        using var obligationsJson=System.Text.Json.JsonDocument.Parse(handoverReader.GetString(5));
        var details=new ConstructionSiteHandoverDto(handoverReader.GetInt32(0),handoverReader.GetFieldValue<DateOnly>(1),
            handoverReader.GetString(2),handoverReader.GetString(3),unresolvedJson.RootElement.Deserialize<string[]>(ConstructionJson.Options)??[],
            obligationsJson.RootElement.Deserialize<string[]>(ConstructionJson.Options)??[],handoverReader.GetFieldValue<Guid[]>(6),
            handoverReader.GetFieldValue<DateTimeOffset>(7),handoverReader.GetGuid(8),handoverReader.IsDBNull(9)?null:handoverReader.GetString(9));
        return site with { Handover=details };
    }
    public Task<ConstructionSiteDto?> GetAsync(TenantId tenant,Guid entity,Guid id,Guid actor,Guid membership,CancellationToken ct) =>
        store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var site=await ReadAsync(c,t,tenant,entity,id,ct);
            return site is not null && await projects.FindAsync(tenant,entity,site.ProjectId,actor,membership,ct) is not null ? site : null;
        },ct);
    public async Task<Shared.Contracts.Platform.SignedPlatformFileDownload?> CreateHandoverDownloadAsync(TenantId tenant,Guid entity,Guid id,
        Guid fileRef,Guid actor,Guid membership,CancellationToken ct)
    {
        var site=await GetAsync(tenant,entity,id,actor,membership,ct);
        if(site?.Handover is null || !site.Handover.EvidenceFileRefs.Contains(fileRef) || files is null) return null;
        return await files.CreateReadyDownloadAsync(tenant,fileRef,"construction","site-handover",id,TimeSpan.FromMinutes(5),ct);
    }
    public Task<ConstructionSiteDto> TransitionAsync(TenantId tenant,Guid entity,Guid id,Guid actor,Guid membership,string action,
        ConstructionActionRequest request,string? rawKey,CancellationToken ct)
    {
        var key=Key(rawKey);
        var hash=Hash(new {action,id,request});
        return store.InScopeAsync(tenant,entity,true,async(c,t)=>
        {
            var site=await ReadAsync(c,t,tenant,entity,id,ct) ?? throw new ConstructionException("construction.site_not_found");
            if(await projects.FindAsync(tenant,entity,site.ProjectId,actor,membership,ct) is null) throw new ConstructionException("construction.site_not_found");
            await using(var cmd=Command(c,t,"select site_id,payload_hash from business_construction.construction_site_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",tenant.Value,entity,key))
            await using(var r=await cmd.ExecuteReaderAsync(ct))
            {
                if(await r.ReadAsync(ct))
                {
                    if(r.GetGuid(0)!=id || r.GetString(1)!=hash) throw new ConstructionException("construction.idempotency_conflict");
                    return site;
                }
            }
            var correctingHandover=action=="correct-handover";
            if(site.Version!=request.Version || (correctingHandover ? site.State!="Completed" || site.Handover is null : site.State is not ("Draft" or "Active"))) throw new ConstructionException("construction.version_conflict");
            if(action is not ("complete" or "cancel" or "correct-handover")) throw new ConstructionException("construction.action_invalid");
            if(action=="cancel" && string.IsNullOrWhiteSpace(request.Reason)) throw new ConstructionException("construction.reason_required");
            if(correctingHandover && string.IsNullOrWhiteSpace(request.Reason)) throw new ConstructionException("construction.reason_required");
            if(correctingHandover && request.Reason!.Trim().Length>1000) throw new ConstructionException("construction.reason_invalid");
            ConstructionSiteHandoverRequest? handoverRequest=null;
            if(action is "complete" or "correct-handover")
            {
                if(request.Details is null) throw new ConstructionException("construction.handover_required");
                handoverRequest=ConstructionJson.Read<ConstructionSiteHandoverRequest>(request.Details.Value);
                handoverRequest=NormalizeHandover(handoverRequest);
                foreach(var fileRef in handoverRequest.EvidenceFileRefs!)
                    if(files is null || await files.VerifyReadyReferenceAsync(tenant,fileRef,"construction","site-handover",id,ct) is null)
                        throw new ConstructionException("construction.handover_evidence_unverified");
            }
            var open=action=="correct-handover"?false:await ScalarAsync(c,t,"""
              select exists(select 1 from business_construction.construction_document
               where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and
                (kind='work-packages' and state='Active' or $4='cancel' and state not in ('Cancelled','Corrected')))
              """,ct,tenant.Value,entity,id,action);
            if(open is true) throw new ConstructionException("construction.site_has_work_conflict");
            var state=action is "complete" or "correct-handover"?"Completed":"Cancelled";
            var nextVersion=site.Version+1;
            await ExecuteAsync(c,t,"update business_construction.construction_site set state=$4,version=$5,updated_by=$6,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",
                ct,tenant.Value,entity,id,state,nextVersion,actor);
            if(handoverRequest is not null)
            {
                var revision=correctingHandover?site.Handover!.Revision+1:1;
                await ExecuteAsync(c,t,"""
                  insert into business_construction.construction_site_handover_revision
                    (tenant_id,legal_entity_id,site_id,revision,handed_over_on,work_scope,recipient,unresolved_items,
                     outstanding_contractual_obligations,evidence_file_refs,recorded_by,correction_reason)
                  values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9::jsonb,$10,$11,$12)
                  """,ct,tenant.Value,entity,id,revision,handoverRequest.HandedOverOn,handoverRequest.WorkScope,handoverRequest.Recipient,
                    System.Text.Json.JsonSerializer.Serialize(handoverRequest.UnresolvedItems,ConstructionJson.Options),
                    System.Text.Json.JsonSerializer.Serialize(handoverRequest.OutstandingContractualObligations,ConstructionJson.Options),
                    handoverRequest.EvidenceFileRefs!.ToArray(),actor,correctingHandover?request.Reason!.Trim():null);
                if(correctingHandover)
                    await ExecuteAsync(c,t,"update business_construction.construction_site_handover set revision=$4 where tenant_id=$1 and legal_entity_id=$2 and site_id=$3",
                        ct,tenant.Value,entity,id,revision);
                else
                    await ExecuteAsync(c,t,"insert into business_construction.construction_site_handover(tenant_id,legal_entity_id,site_id,revision) values($1,$2,$3,1)",ct,tenant.Value,entity,id);
            }
            var operation=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{key}"))[..16]);
            await ExecuteAsync(c,t,"""
              insert into business_construction.construction_site_operation(tenant_id,id,legal_entity_id,site_id,operation_id,idempotency_key,payload_hash,actor_id)
              values($1,$2,$3,$4,$5,$6,$7,$8)
              """,ct,tenant.Value,Guid.CreateVersion7(),entity,id,operation,key,hash,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_"+action,"construction_site",id,null,System.Text.Json.JsonSerializer.Serialize(new {state,request.Reason,handover=handoverRequest}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            return await ReadAsync(c,t,tenant,entity,id,ct) ?? throw new InvalidOperationException("Site missing");
        },ct);
    }

    private static ConstructionSiteHandoverRequest NormalizeHandover(ConstructionSiteHandoverRequest request)
    {
        var workScope=request.WorkScope?.Trim()??string.Empty;
        var recipient=request.Recipient?.Trim()??string.Empty;
        if(request.HandedOverOn==default || workScope.Length is < 2 or > 2000 || recipient.Length is < 2 or > 200)
            throw new ConstructionException("construction.handover_details_invalid");
        static string[] NormalizeList(IReadOnlyList<string>? source) => (source??[]).Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>x!.Trim()).Where(x=>x.Length>0).Distinct(StringComparer.Ordinal).ToArray();
        var unresolved=NormalizeList(request.UnresolvedItems);
        var obligations=NormalizeList(request.OutstandingContractualObligations);
        if(unresolved.Any(x=>x.Length>500) || obligations.Any(x=>x.Length>500) || unresolved.Length>40 || obligations.Length>40)
            throw new ConstructionException("construction.handover_details_invalid");
        var refs=(request.EvidenceFileRefs??[]).Distinct().ToArray();
        if(refs.Length>10 || refs.Any(x=>x==Guid.Empty)) throw new ConstructionException("construction.handover_details_invalid");
        return request with { WorkScope=workScope,Recipient=recipient,UnresolvedItems=unresolved,OutstandingContractualObligations=obligations,EvidenceFileRefs=refs };
    }
}

public static class ConstructionSiteEndpoints
{
    public static WebApplication MapConstructionSiteTransitions(this WebApplication app)
    {
        var group=app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}/sites")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();
        group.MapGet("/{id:guid}",async(Guid legalEntityId,Guid id,HttpContext http,ConstructionSiteTransitions sites,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var site=await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct);
            return site is null ? Results.NotFound() : Results.Ok(site);
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/actions/{action}",async(Guid legalEntityId,Guid id,string action,ConstructionActionRequest request,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            try { return Results.Ok(await sites.TransitionAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,action,request,
                http.Request.Headers["Idempotency-Key"].FirstOrDefault(),ct)); }
            catch(ConstructionException e) { return Results.Problem(statusCode:e.Code.EndsWith("conflict",StringComparison.Ordinal)?409:
                e.Code.EndsWith("not_found",StringComparison.Ordinal)?404:400,title:e.Code,extensions:new Dictionary<string,object?> {["code"]=e.Code}); }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapPost("/{id:guid}/handover-evidence/upload-intents",async(Guid legalEntityId,Guid id,ConstructionSiteHandoverUploadRequest request,
            HttpContext http,ConstructionSiteTransitions sites,Shared.Contracts.Platform.IPlatformFileUploadCapability files,
            IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var site=await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct);
            if(site is null) return Results.NotFound();
            try
            {
                var intent=await files.CreateUploadIntentAsync(a.Tenant,a.ActorId,a.MembershipId,"construction","site-handover",id,
                    request.FileName,request.ContentType,request.SizeBytes,"internal",ct);
                return intent is null ? Results.Problem(statusCode:503,title:"construction.handover_upload_unavailable") : Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{id:D}/handover-evidence/uploads/{intent.FileRef:D}",intent);
            }
            catch(Shared.Contracts.Platform.PlatformFileStorageUnavailableException) { return Results.Problem(statusCode:503,title:"construction.handover_upload_unavailable"); }
            catch(Core.Services.PlatformFileContentRejectedException) { return Results.BadRequest(new {code="construction.handover_upload_invalid"}); }
        }).RequireModuleMutation("construction","construction.site.create");
        group.MapGet("/{id:guid}/handover-evidence/{fileRef:guid}/download",async(Guid legalEntityId,Guid id,Guid fileRef,
            HttpContext http,ConstructionSiteTransitions sites,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.read",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            var download=await sites.CreateHandoverDownloadAsync(a.Tenant,legalEntityId,id,fileRef,a.ActorId,a.MembershipId,ct);
            return download is null?Results.NotFound():Results.Redirect(download.Url);
        }).RequireModuleRead("construction","construction.site.read");
        group.MapPost("/{id:guid}/handover-evidence/uploads/{fileRef:guid}/complete",async(Guid legalEntityId,Guid id,Guid fileRef,
            HttpContext http,ConstructionSiteTransitions sites,Shared.Contracts.Platform.IPlatformFileUploadCapability uploads,
            Shared.Contracts.Platform.IPlatformFileReferenceCapability files,IAuthorizationSubjectStore subjects,IPermissionAuthorizer auth,CancellationToken ct)=>
        {
            var a=await ConstructionAccess.AuthorizeAsync(http,subjects,auth,"construction.site.create",legalEntityId,ct);
            if(a is null) return Results.Unauthorized();
            if(!a.Allowed) return Results.Forbid();
            if(await sites.GetAsync(a.Tenant,legalEntityId,id,a.ActorId,a.MembershipId,ct) is null) return Results.NotFound();
            var result=await uploads.CompleteUploadAsync(a.Tenant,a.ActorId,a.MembershipId,"construction","site-handover",id,fileRef,ct);
            if(result is null || !result.Ready || result.Rejected) return Results.Conflict(new {code=result?.ReasonCode??"construction.handover_evidence_not_ready"});
            var verified=await files.VerifyReadyReferenceAsync(a.Tenant,fileRef,"construction","site-handover",id,ct);
            return verified is null ? Results.Conflict(new {code="construction.handover_evidence_not_ready"}) : Results.Ok(new {fileRef=verified.FileRef,ready=true});
        }).RequireModuleMutation("construction","construction.site.create");
        return app;
    }
}
