using System.Security.Cryptography;
using System.Text;
using Core.Authorization;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed class ConstructionSiteTransitions(ConstructionStore store,IProjectStatementReader projects,IAuditWriter audit)
{
    private static async Task<ConstructionSiteDto?> ReadAsync(Npgsql.NpgsqlConnection c,Npgsql.NpgsqlTransaction t,TenantId tenant,Guid entity,Guid id,CancellationToken ct)
    {
        await using var cmd=Command(c,t,"""
          select id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at
          from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and id=$3
          """,tenant.Value,entity,id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?new(r.GetGuid(0),r.GetGuid(1),r.GetGuid(2),r.GetString(3),r.GetString(4),r.GetString(5),
            r.GetGuid(6),r.GetGuid(7),r.GetInt64(8),r.GetFieldValue<DateTimeOffset>(9),r.GetFieldValue<DateTimeOffset>(10)):null;
    }
    public Task<ConstructionSiteDto?> GetAsync(TenantId tenant,Guid entity,Guid id,Guid actor,Guid membership,CancellationToken ct) =>
        store.InScopeAsync(tenant,entity,false,async(c,t)=>
        {
            var site=await ReadAsync(c,t,tenant,entity,id,ct);
            return site is not null && await projects.FindAsync(tenant,entity,site.ProjectId,actor,membership,ct) is not null ? site : null;
        },ct);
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
            if(site.Version!=request.Version || site.State is not ("Draft" or "Active")) throw new ConstructionException("construction.version_conflict");
            if(action is not ("complete" or "cancel")) throw new ConstructionException("construction.action_invalid");
            if(action=="cancel" && string.IsNullOrWhiteSpace(request.Reason)) throw new ConstructionException("construction.reason_required");
            var open=await ScalarAsync(c,t,"""
              select exists(select 1 from business_construction.construction_document
               where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and
                (kind='work-packages' and state='Active' or $4='cancel' and state not in ('Cancelled','Corrected')))
              """,ct,tenant.Value,entity,id,action);
            if(open is true) throw new ConstructionException("construction.site_has_work_conflict");
            var state=action=="complete"?"Completed":"Cancelled";
            await ExecuteAsync(c,t,"update business_construction.construction_site set state=$4,version=version+1,updated_by=$5,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3",
                ct,tenant.Value,entity,id,state,actor);
            var operation=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{key}"))[..16]);
            await ExecuteAsync(c,t,"""
              insert into business_construction.construction_site_operation(tenant_id,id,legal_entity_id,site_id,operation_id,idempotency_key,payload_hash,actor_id)
              values($1,$2,$3,$4,$5,$6,$7,$8)
              """,ct,tenant.Value,Guid.CreateVersion7(),entity,id,operation,key,hash,actor);
            var entry=new AuditEntry(Guid.CreateVersion7(),tenant,entity,null,"Human",actor,membership,"construction",
                "site_"+action,"construction_site",id,null,System.Text.Json.JsonSerializer.Serialize(new {state,request.Reason}),null,"api",
                Guid.CreateVersion7(),System.Diagnostics.Activity.Current?.Id,DateTimeOffset.UtcNow,null);
            if(audit is NpgsqlAuditWriter pg) await NpgsqlAuditWriter.WriteAsync(c,t,entry,ct); else await audit.WriteAsync(entry,ct);
            return await ReadAsync(c,t,tenant,entity,id,ct) ?? throw new InvalidOperationException("Site missing");
        },ct);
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
        return app;
    }
}
