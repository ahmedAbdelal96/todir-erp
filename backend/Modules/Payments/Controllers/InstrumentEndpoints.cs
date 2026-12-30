using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Services;

namespace Modules.Payments;

public static partial class PaymentsModuleExtensions
{
    private static void MapInstruments(RouteGroupBuilder group)
    {
        foreach (var outgoing in new[] { false,true })
        {
            var required = outgoing ? "payments.outgoing.create" : "payments.incoming.create";
            var direction = outgoing ? "outgoing" : "incoming";
            group.MapPost("/legal-entities/{entityId:guid}/instruments/batches/" + direction,
                async (Guid entityId, InstrumentBatch batch, HttpContext http, InstrumentService service,
                    IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
            {
                var access = await AuthorizeAsync(http,subjects,authorizer,required,entityId,null,ct);
                if (access is null) return Results.Unauthorized();
                if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId))
                    return Results.Forbid();
                if (batch.BatchId == Guid.Empty || batch.Rows is null or { Count: < 1 or > 100 } ||
                    batch.Rows.Any(r => r is null || r.RowId == Guid.Empty || r.Command is null) ||
                    batch.Rows.Select(r => r.RowId).Distinct().Count() != batch.Rows.Count)
                    return Render(new PaymentException("payments.instrument_batch_invalid","Provide distinct row identities."));
                if (batch.Rows.Any(r => r.Command.Face?.Allocations != null) &&
                    (await AuthorizeAsync(http,subjects,authorizer,"subledger.statement.read",entityId,null,ct))?.Allowed != true)
                    return Results.Forbid();
                return Results.Ok(await service.RegisterBatchAsync(access.Tenant,entityId,access.ActorId,batch,outgoing,ct));
            }).RequireModuleMutation("payments",required).Produces<InstrumentBatchResult>();
        }
        const string route = "/legal-entities/{entityId:guid}/instruments/{seriesId:guid}/events";
        group.MapPost(route,async (Guid entityId, Guid seriesId, InstrumentCommand input, HttpContext http, InstrumentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var permission = input.EventType switch
            {
                "Issued" => "payments.outgoing.create",
                "Cancelled" or "Replaced" => "payments.cancel_pending",
                "ClearanceReported" or "Returned" => "payments.provider.reconcile",
                _ => "payments.incoming.create"
            };
            var access = await AuthorizeAsync(http,subjects,authorizer,permission,entityId,null,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId))
                return Results.Forbid();
            if (input.EventType is not ("Received" or "Issued") &&
                (await service.HistoryAsync(access.Tenant,entityId,seriesId,0,ct)) is not [{ Face.Outgoing: false }, ..] &&
                (await AuthorizeAsync(http,subjects,authorizer,"payments.outgoing.create",entityId,null,ct))?.Allowed != true)
                return Results.Forbid();
            if (input.Face?.Allocations is not null &&
                (await AuthorizeAsync(http,subjects,authorizer,"subledger.statement.read",entityId,null,ct))?.Allowed != true)
                return Results.Forbid();
            if (input.TreasuryAccountId.HasValue || input.StatementLineId.HasValue)
            {
                var permissionRequired = input.StatementLineId.HasValue ? "banking.statements.read" : "banking.accounts.read";
                if ((await AuthorizeAsync(http,subjects,authorizer,permissionRequired,entityId,null,ct))?.Allowed != true ||
                    !(await lifecycle.EvaluateAccessAsync(access.Tenant,"banking",entityId,false,ct)).Allowed)
                    return Results.Forbid();
            }
            try
            {
                return Results.Ok(await service.RecordAsync(access.Tenant,entityId,seriesId,access.ActorId,
                    http.Request.Headers["Idempotency-Key"].ToString(),input,ct));
            }
            catch (PaymentException error) { return Render(error); }
        }).RequireModuleMutation("payments","payments.incoming.create").Produces<InstrumentEvent>();
        group.MapGet(route,async (Guid entityId, Guid seriesId, int? afterVersion, HttpContext http, InstrumentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"payments.read",entityId,null,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId))
                return Results.Forbid();
            var history = await service.HistoryAsync(access.Tenant,entityId,seriesId,afterVersion ?? 0,ct);
            if (history.Any(e => e.TreasuryAccountId.HasValue) &&
                ((await AuthorizeAsync(http,subjects,authorizer,"banking.statements.read",entityId,null,ct))?.Allowed != true ||
                 !(await lifecycle.EvaluateAccessAsync(access.Tenant,"banking",entityId,false,ct)).Allowed))
                return Results.Ok(history.Select(e => e with { TreasuryAccountId = null, BankEvidence = null }));
            return Results.Ok(history);
        }).RequireModuleRead("payments","payments.read").Produces<IReadOnlyList<InstrumentEvent>>();
        group.MapGet(route + "/{version:int}/bank-evidence",async (Guid entityId, Guid seriesId, int version, HttpContext http,
            InstrumentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer,
            IModuleLifecycleEnforcer lifecycle, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"payments.read",entityId,null,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId) ||
                (await AuthorizeAsync(http,subjects,authorizer,"banking.statements.read",entityId,null,ct))?.Allowed != true ||
                !(await lifecycle.EvaluateAccessAsync(access.Tenant,"banking",entityId,false,ct)).Allowed)
                return Results.Forbid();
            var result = await service.ReconcileAsync(access.Tenant,entityId,seriesId,version,ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireModuleRead("payments","payments.read").Produces<InstrumentEvidenceReconciliation>().Produces(404);
    }
}
