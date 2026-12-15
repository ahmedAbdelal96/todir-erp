using System.Globalization;
using System.Text.Json;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shared.Contracts.Projects;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed record OpeningOwnerRowMapping(string RowKey, string OwnerRowKey);
public sealed record OpeningOwnerReconciliationRequest(long Version, Guid SubledgerBatchId, IReadOnlyList<OpeningOwnerRowMapping> Rows);
public sealed record OpeningOwnerRow(string RowKey, Guid PartyId, string Direction, string Polarity, string SourceReference, string Currency, decimal Amount);

public static class ConstructionOpeningReconciliation
{
    public static WebApplication MapConstructionOpeningReconciliation(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}")
            .WithTags("Construction").RequireAuthorization().RequireRateLimiting("api").AddModuleLifecycleEnforcement();

        group.MapGet("/opening-owner-batches", async (Guid legalEntityId, string? search, HttpContext http,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, ISubledgerCapabilities owner, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, legalEntityId, subjects, authorizer, ct);
            if (access is null || !access.Allowed) return Results.Forbid();
            var batches = await owner.SearchFinalizedOpeningBatchesAsync(access.Tenant, access.MembershipId, new LegalEntityId(legalEntityId), search, ct);
            return Results.Ok(batches);
        }).RequireModuleRead("construction", "construction.opening.manage");

        group.MapGet("/opening-owner-batches/{batchId:guid}", async (Guid legalEntityId, Guid batchId, HttpContext http,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, ISubledgerCapabilities owner, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, legalEntityId, subjects, authorizer, ct);
            if (access is null || !access.Allowed) return Results.Forbid();
            var entity = new LegalEntityId(legalEntityId);
            var batch = await owner.GetOpeningSubledgerBatchAsync(access.Tenant, entity, batchId, ct);
            if (batch?.Status != "Finalized") return Results.NotFound();
            var rows = await owner.GetOpeningSubledgerLinesAsync(access.Tenant, access.MembershipId, entity, batchId, ct);
            return Results.Ok(new { Batch = batch, Rows = rows.Where(r => r.OpenItemId.HasValue).Select(r => MapRow(r)) });
        }).RequireModuleRead("construction", "construction.opening.manage");

        group.MapPost("/opening-batches/{id:guid}/reconcile-owner", async (Guid legalEntityId, Guid id,
            OpeningOwnerReconciliationRequest request, HttpContext http, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, ISubledgerCapabilities owner, ConstructionStore store,
            IProjectStatementReader projects, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, legalEntityId, subjects, authorizer, ct);
            if (access is null || !access.Allowed) return Results.Forbid();
            if (request.Rows is null || request.Rows.Count is < 1 or > 500 ||
                request.Rows.Any(r => string.IsNullOrWhiteSpace(r.RowKey) || string.IsNullOrWhiteSpace(r.OwnerRowKey)) ||
                request.Rows.Select(r => r.RowKey).Distinct(StringComparer.Ordinal).Count() != request.Rows.Count ||
                request.Rows.Select(r => r.OwnerRowKey).Distinct(StringComparer.Ordinal).Count() != request.Rows.Count)
                return Results.BadRequest();
            var entity = new LegalEntityId(legalEntityId);
            var batch = await owner.GetOpeningSubledgerBatchAsync(access.Tenant, entity, request.SubledgerBatchId, ct);
            if (batch?.Status != "Finalized") return Results.Conflict(new { code = "construction.owner_opening_not_finalized" });
            var validation = await owner.ValidateOpeningSubledgerBatchAsync(access.Tenant, access.MembershipId, entity, batch.Id, ct);
            if (!validation.IsBalanced) return Results.Conflict(new { code = "construction.owner_opening_unbalanced" });
            var ownerRows = (await owner.GetOpeningSubledgerLinesAsync(access.Tenant, access.MembershipId, entity, batch.Id, ct))
                .ToDictionary(r => r.RowKey, StringComparer.Ordinal);
            try
            {
                var count = await store.InScopeAsync(access.Tenant, legalEntityId, true, async (c, t) =>
                {
                    Guid? projectId, contractId;
                    long version;
                    string state;
                    OpeningDetails opening;
                    await using (var command = ConstructionStore.Command(c, t, """
                        select d.project_id,d.contract_id,d.version,d.state,r.details::text
                        from business_construction.construction_document d join business_construction.construction_document_revision r
                          on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id and r.document_id=d.id and r.revision=d.revision
                        where d.tenant_id=$1 and d.legal_entity_id=$2 and d.id=$3 and d.kind='opening-batches' for update of d
                        """, access.Tenant.Value, legalEntityId, id))
                    await using (var reader = await command.ExecuteReaderAsync(ct))
                    {
                        if (!await reader.ReadAsync(ct)) throw new ConstructionException("construction.document_not_found");
                        projectId = reader.IsDBNull(0) ? null : reader.GetGuid(0);
                        contractId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                        version = reader.GetInt64(2);
                        state = reader.GetString(3);
                        using var json = JsonDocument.Parse(reader.GetString(4));
                        opening = ConstructionJson.Read<OpeningDetails>(json.RootElement);
                    }
                    if (version != request.Version || state != "Validated" || projectId is null || contractId is null)
                        throw new ConstructionException("construction.opening_conflict");
                    if (await projects.FindAsync(access.Tenant, legalEntityId, projectId.Value, access.ActorId, access.MembershipId, ct) is null)
                        throw new ConstructionException("construction.project_not_found");
                    Guid party;
                    string direction;
                    await using (var command = ConstructionStore.Command(c, t, """
                        select r.party_id,r.direction from business_construction.construction_document d
                        join business_construction.contract_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
                          and r.document_id=d.id and r.revision=d.revision
                        where d.tenant_id=$1 and d.legal_entity_id=$2 and d.id=$3 and d.project_id=$4
                        """, access.Tenant.Value, legalEntityId, contractId.Value, projectId.Value))
                    await using (var reader = await command.ExecuteReaderAsync(ct))
                    {
                        if (!await reader.ReadAsync(ct)) throw new ConstructionException("construction.opening_contract_invalid");
                        party = reader.GetGuid(0); direction = reader.GetString(1) == "Customer" ? "Receivable" : "Payable";
                    }
                    var financial = opening.Rows.Where(r => r.Kind is "Receivable" or "Payable").ToDictionary(r => r.RowKey, StringComparer.Ordinal);
                    if (financial.Count != request.Rows.Count) throw new ConstructionException("construction.opening_mapping_incomplete");
                    foreach (var mapping in request.Rows)
                    {
                        if (!financial.TryGetValue(mapping.RowKey, out var row) || !ownerRows.TryGetValue(mapping.OwnerRowKey, out var source)
                            || source.OpenItemId is null || row.Kind != direction || source.Command.PartyId != party
                            || source.Command.Direction.ToString() != direction || source.Command.Polarity.ToString() != (direction == "Receivable" ? "Debit" : "Credit")
                            || source.Command.TransactionCurrency != row.CurrencyCode || source.Command.SourceReference != row.Reference
                            || !decimal.TryParse(source.Command.TransactionAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                            || amount != row.Amount)
                            throw new ConstructionException("construction.opening_mapping_mismatch");
                        await ConstructionStore.ExecuteAsync(c, t, """
                            insert into business_construction.owner_opening_link
                              (tenant_id,legal_entity_id,document_id,revision,row_key,owner_batch_id,owner_row_key,owner_open_item_id,verified_by)
                            select tenant_id,legal_entity_id,document_id,revision,row_key,$5,$6,$7,$8
                            from business_construction.opening_row where tenant_id=$1 and legal_entity_id=$2 and document_id=$3 and row_key=$4
                              and revision=(select revision from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=$3)
                            on conflict do nothing
                            """, ct, access.Tenant.Value, legalEntityId, id, mapping.RowKey, batch.Id, mapping.OwnerRowKey, source.OpenItemId.Value, access.ActorId);
                        await using var check = ConstructionStore.Command(c, t, """
                            select exists(select 1 from business_construction.owner_opening_link
                            where tenant_id=$1 and legal_entity_id=$2 and document_id=$3 and row_key=$4 and owner_batch_id=$5 and owner_row_key=$6)
                            """, access.Tenant.Value, legalEntityId, id, mapping.RowKey, batch.Id, mapping.OwnerRowKey);
                        if (await check.ExecuteScalarAsync(ct) is not true) throw new ConstructionException("construction.opening_mapping_conflict");
                    }
                    return request.Rows.Count;
                }, ct);
                return Results.Ok(new { LinkedRows = count });
            }
            catch (ConstructionException ex)
            {
                return Results.Conflict(new { code = ex.Code });
            }
        }).RequireModuleMutation("construction", "construction.opening.manage");
        return app;
    }

    private static OpeningOwnerRow MapRow(OpeningSubledgerStoredLine r) => new(r.RowKey, r.Command.PartyId,
        r.Command.Direction.ToString(), r.Command.Polarity.ToString(), r.Command.SourceReference, r.Command.TransactionCurrency,
        decimal.Parse(r.Command.TransactionAmount, CultureInfo.InvariantCulture));

    private static async Task<ConstructionAccessResult?> AuthorizeAsync(HttpContext http, Guid entity,
        IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct)
    {
        var access = await ConstructionAccess.AuthorizeAsync(http, subjects, authorizer, "construction.opening.manage", entity, ct);
        if (access is null || !access.Allowed) return access;
        var subject = await subjects.LoadAsync(access.Tenant, access.MembershipId, ct);
        var scope = PermissionScope.ForLegalEntity(access.Tenant, new LegalEntityId(entity));
        return access with { Allowed = subject is not null && authorizer.Authorize(subject, "construction.finance.read", scope)
            && authorizer.Authorize(subject, "subledger.opening.manage", scope) };
    }
}
