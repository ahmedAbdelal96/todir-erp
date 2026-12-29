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
        const string route = "/legal-entities/{entityId:guid}/instruments/{seriesId:guid}/events";
        group.MapPost(route,async (Guid entityId, Guid seriesId, InstrumentCommand input, HttpContext http, InstrumentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var permission = input.EventType switch
            {
                "Cancelled" or "Replaced" => "payments.cancel_pending",
                "ClearanceReported" or "Returned" => "payments.provider.reconcile",
                _ => "payments.incoming.create"
            };
            var access = await AuthorizeAsync(http,subjects,authorizer,permission,entityId,null,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId))
                return Results.Forbid();
            if (input.Face?.Allocations is not null &&
                (await AuthorizeAsync(http,subjects,authorizer,"subledger.statement.read",entityId,null,ct))?.Allowed != true)
                return Results.Forbid();
            try
            {
                return Results.Ok(await service.RecordAsync(access.Tenant,entityId,seriesId,access.ActorId,
                    http.Request.Headers["Idempotency-Key"].ToString(),input,ct));
            }
            catch (PaymentException error) { return Render(error); }
        }).RequireModuleMutation("payments","payments.incoming.create").Produces<InstrumentEvent>();
        group.MapGet(route,async (Guid entityId, Guid seriesId, int? afterVersion, HttpContext http, InstrumentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http,subjects,authorizer,"payments.read",entityId,null,ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed || (Guid.TryParse(http.User.FindFirst("legal_entity_id")?.Value,out var claim) && claim != entityId))
                return Results.Forbid();
            return Results.Ok(await service.HistoryAsync(access.Tenant,entityId,seriesId,afterVersion ?? 0,ct));
        }).RequireModuleRead("payments","payments.read").Produces<IReadOnlyList<InstrumentEvent>>();
    }
}
