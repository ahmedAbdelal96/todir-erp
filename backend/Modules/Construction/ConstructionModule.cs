using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Authorization;
using Core.IndustryProfiles;
using Core.Modules;
using Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shared.Contracts.Projects;
using Shared.Contracts.Construction;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public static class ConstructionModuleExtensions
{
    public static IServiceCollection AddConstructionModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, ConstructionModuleManifestProvider>();
        services.AddSingleton<ConstructionSiteService>();
        services.AddSingleton<ConstructionStore>();
        services.AddSingleton<ConstructionWorkspaceService>();
        services.AddSingleton<ConstructionSiteTransitions>();
        services.AddSingleton<IConstructionCertificateSourceReader, ConstructionCertificateSourceReader>();
        services.AddSingleton<IConstructionAwardSourceReader, ConstructionAwardSourceReader>();
        services.AddSingleton<IIndustryProfileOwnerSetup>(provider => provider.GetRequiredService<ConstructionSiteService>());
        return services;
    }

    public static WebApplication MapConstructionModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/construction/legal-entities/{legalEntityId:guid}/sites")
            .WithTags("Construction")
            .RequireAuthorization()
            .RequireRateLimiting("api")
            .AddModuleLifecycleEnforcement();

        group.MapGet("", async (Guid legalEntityId, HttpContext http, ConstructionSiteService service, IProjectStatementReader projects, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "construction.site.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var sites=await service.ListAsync(access.Tenant, legalEntityId, ct);
            var visible=new List<ConstructionSiteDto>();
            foreach(var site in sites)
                if(await projects.FindAsync(access.Tenant,legalEntityId,site.ProjectId,access.ActorId,access.MembershipId,ct) is not null) visible.Add(site);
            return Results.Ok(visible);
        }).RequireModuleRead("construction", "construction.site.read");

        group.MapPost("", async (Guid legalEntityId, CreateConstructionSiteRequest request, HttpContext http, ConstructionSiteService service, IProjectStatementReader projects, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "construction.site.create", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            if(await projects.FindAsync(access.Tenant,legalEntityId,request.ProjectId,access.ActorId,access.MembershipId,ct) is null) return Results.Forbid();
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(key)) return Results.Problem(statusCode: 400, title: "construction.idempotency_key_required", extensions: new Dictionary<string, object?> { ["code"] = "construction.idempotency_key_required" });
            try
            {
                var result = await service.CreateAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, key, request, Correlation(http), ct);
                return Results.Created($"/api/v1/construction/legal-entities/{legalEntityId:D}/sites/{result.Id:D}", result);
            }
            catch (ConstructionSiteException exception)
            {
                var status = exception.Code.EndsWith("conflict", StringComparison.Ordinal) ? 409 : exception.Code.EndsWith("not_found", StringComparison.Ordinal) ? 404 : 400;
                return Results.Problem(statusCode: status, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
            }
        }).RequireModuleMutation("construction", "construction.site.create");
        app.MapConstructionWorkspaces();
        app.MapConstructionSiteTransitions();
        app.MapConstructionImports();
        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != entityId)
            return new(new TenantId(tenantValue), actorId, membershipId, false);
        var tenant = new TenantId(tenantValue);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return new(tenant, actorId, membershipId, subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(entityId))));
    }

    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var id) ? id : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}

public sealed class ConstructionModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new(
        "construction", "1.0.0", 1, "L4", "business-module", true, "tenant",
        new(["platform-kernel", "projects", "directory", "catalog", "finbase", "purchasing", "inventory", "expenses", "payments", "invoicing", "subledger", "ledger", "tax"], []),
        new("business_construction", ["construction_site", "construction_site_operation", "construction_site_handover", "construction_site_handover_revision", "construction_site_cash_purchase", "construction_site_owner_source_link", "construction_document", "construction_document_revision", "estimate_revision", "estimate_line", "contract_revision", "contract_line", "work_package", "activity", "certificate", "certificate_line", "certificate_adjustment", "certificate_basis", "funding", "funding_allocation", "opening_batch", "opening_row", "command_receipt", "document_event", "document_number", "owner_handoff", "owner_opening_link"]),
        ["construction.site.read", "construction.site.create", "construction.commercial.read", "construction.commercial.manage", "construction.execution.read", "construction.execution.manage", "construction.certificate.read", "construction.certificate.manage", "construction.funding.read", "construction.funding.manage", "construction.opening.read", "construction.opening.manage", "construction.statement.read", "construction.finance.read", "construction.finance.manage"],
        new(["construction.site-context", "construction.commercial", "construction.execution", "construction.certificate-source", "construction.funding"], ["projects.identity-reference", "projects.source-integration", "directory.party", "purchasing.commitments", "invoicing.source-draft"]), new([], []), new(true, "blocked_if_dependents"));
}

public sealed record CreateConstructionSiteRequest(Guid ProjectId, string SiteCode, string DisplayName);
public sealed record ConstructionSiteDto(Guid Id, Guid LegalEntityId, Guid ProjectId, string SiteCode, string DisplayName, string State, Guid CreatedBy, Guid UpdatedBy, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, ConstructionSiteHandoverDto? Handover = null);
public sealed record ConstructionCashPurchaseRequest(string PurchaseKind, Guid ProjectId, Guid? CategoryVersionId, string MerchantName,
    DateOnly ExpenseDate, decimal Amount, string CurrencyCode, string PaymentSource, string? BusinessPurpose, string IdempotencyKey,
    Guid? PurchaseOrderId = null, string? SupplierInvoiceNumber = null, Guid? SupplierInvoiceId = null,
    IReadOnlyList<ConstructionCashPurchaseReceiptLine>? ReceiptLines = null, Guid? PaymentAccountId = null,
    string? PaymentMethod = null, DateOnly? PaymentDate = null, Guid? SupplierPartyId = null,
    IReadOnlyList<ConstructionDirectGoodsLine>? DirectGoodsLines = null, IReadOnlyList<Guid>? ExistingReceiptIds = null,
    Guid? ExistingPaymentId = null);
public sealed record ConstructionCashPurchaseReceiptLine(Guid PurchaseOrderLineId, decimal Quantity, Guid WarehouseId, Guid? LocationId = null);
public sealed record ConstructionDirectGoodsLine(Guid ProductVariantId, Guid UnitOfMeasureId, decimal Quantity,
    Guid WarehouseId, Guid? LocationId, decimal UnitCost, string CurrencyCode);
public sealed record ConstructionInventoryReceiptOption(Guid Id, Guid ProductVariantId, Guid WarehouseId, Guid? LocationId,
    Guid UnitOfMeasureId, decimal Quantity, decimal UnitCost, string CurrencyCode, DateOnly ReceiptDate, string Label);
public sealed record ConstructionCashPurchaseResult(string IdempotencyKey, string State, Guid? ExpenseId, string? ExpenseState,
    Guid? SiteExpenseLinkId, decimal Amount, string CurrencyCode, string? AttentionCode, Guid? PurchaseOrderId = null,
    IReadOnlyList<Guid>? ReceiptIds = null, Guid? SupplierInvoiceId = null, string? InvoiceState = null,
    Guid? PaymentId = null, string? PaymentState = null, string? PaymentApplicationState = null,
    string? ReceiptDisposition = null, string? InvoiceDisposition = null, string? PaymentDisposition = null);
public sealed class ConstructionSiteException(string code) : Exception(code) { public string Code { get; } = code; }

public sealed class ConstructionSiteService(Npgsql.NpgsqlDataSource dataSource, IAuditWriter auditWriter, IModuleLifecycleEnforcer lifecycle, IProjectReferenceReader projects) : IIndustryProfileOwnerSetup
{
    public string ProfileId => "construction";

    public async Task<IReadOnlyList<ConstructionSiteDto>> ListAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, false, ct);
        if (!decision.Allowed) throw new ConstructionSiteException("construction.module_unavailable");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new Npgsql.NpgsqlCommand("select id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 order by site_code,id", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
        var result = new List<ConstructionSiteDto>();
        await using (var reader = await command.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) result.Add(ReadSite(reader));
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ConstructionSiteDto> CreateAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, string idempotencyKey, CreateConstructionSiteRequest request, Guid correlationId, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, true, ct);
        if (!decision.Allowed) throw new ConstructionSiteException("construction.module_unavailable");
        return await ApplyCoreAsync(new IndustryProfileOwnerSetupRequest(tenant, legalEntityId, OperationId(tenant, legalEntityId, idempotencyKey), actorId, idempotencyKey, string.Empty,
            JsonSerializer.SerializeToElement(new { projectId = request.ProjectId, siteCode = request.SiteCode, displayName = request.DisplayName })), membershipId, correlationId, ct);
    }

    public async Task<IndustryProfileOwnerSetupResult> ApplyAsync(IndustryProfileOwnerSetupRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            var decision = await lifecycle.EvaluateAccessAsync(request.Tenant, ProfileId, request.LegalEntityId, true, cancellationToken);
            if (!decision.Allowed) throw new ConstructionSiteException("construction.module_unavailable");
            return ToOwnerResult(await ApplyCoreAsync(request, null, request.OperationId, cancellationToken));
        }
        catch (ConstructionSiteException exception)
        {
            throw new IndustryProfileOwnerSetupFailureException(exception.Code, false);
        }
    }

    public async Task<IndustryProfileOwnerSetupResult?> FindAsync(TenantId tenant, Guid legalEntityId, Guid operationId, CancellationToken cancellationToken = default)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, false, cancellationToken);
        if (!decision.Allowed) throw new ConstructionSiteException("construction.module_unavailable");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, cancellationToken);
        await using var command = new Npgsql.NpgsqlCommand("select s.id,s.state,s.version from business_construction.construction_site_operation o join business_construction.construction_site s on s.tenant_id=o.tenant_id and s.legal_entity_id=o.legal_entity_id and s.id=o.site_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.operation_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId); command.Parameters.AddWithValue(operationId);
        IndustryProfileOwnerSetupResult? result = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken)) if (await reader.ReadAsync(cancellationToken)) result = new(reader.GetGuid(0).ToString("D"), reader.GetString(1), reader.GetInt64(2));
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<ConstructionSiteDto> ApplyCoreAsync(IndustryProfileOwnerSetupRequest request, Guid? membershipId, Guid correlationId, CancellationToken ct)
    {
        var (projectId, siteCode, displayName) = ReadConfiguration(request.Configuration);
        var key = NormalizeKey(request.IdempotencyKey);
        if (request.OperationId == Guid.Empty || request.ActorId == Guid.Empty) throw new ConstructionSiteException("construction.setup_request_invalid");
        var project = await projects.FindAsync(request.Tenant, projectId, ct);
        if (project is null || project.TenantId != request.Tenant) throw new ConstructionSiteException("construction.project_not_found");
        if (project.LegalEntityId != request.LegalEntityId) throw new ConstructionSiteException("construction.project_entity_conflict");
        var payloadHash = HashPayload(projectId, siteCode, displayName);

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, request.Tenant, request.LegalEntityId, ct);
        // The entity lock serializes setup writes without requiring UPDATE grants for row-lock-only reads.
        await using (var entityLock = new Npgsql.NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            entityLock.Parameters.AddWithValue($"{request.Tenant.Value:D}:{request.LegalEntityId:D}"); await entityLock.ExecuteNonQueryAsync(ct);
        }
        await using (var entity = new Npgsql.NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction))
        {
            entity.Parameters.AddWithValue(request.Tenant.Value); entity.Parameters.AddWithValue(request.LegalEntityId);
            if (!(bool)(await entity.ExecuteScalarAsync(ct) ?? false)) throw new ConstructionSiteException("construction.entity_not_found");
        }
        await using (var prior = new Npgsql.NpgsqlCommand("select o.idempotency_key,o.payload_hash,s.id,s.legal_entity_id,s.project_id,s.site_code,s.display_name,s.state,s.created_by,s.updated_by,s.version,s.created_at,s.updated_at from business_construction.construction_site_operation o join business_construction.construction_site s on s.tenant_id=o.tenant_id and s.legal_entity_id=o.legal_entity_id and s.id=o.site_id where o.tenant_id=$1 and o.legal_entity_id=$2 and (o.operation_id=$3 or o.idempotency_key=$4)", connection, transaction))
        {
            prior.Parameters.AddWithValue(request.Tenant.Value); prior.Parameters.AddWithValue(request.LegalEntityId); prior.Parameters.AddWithValue(request.OperationId); prior.Parameters.AddWithValue(key);
            await using var reader = await prior.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                if (reader.GetString(0) != key || reader.GetString(1) != payloadHash) throw new ConstructionSiteException("construction.idempotency_conflict");
                var result = ReadSite(reader, 2); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
            }
        }
        ConstructionSiteDto? site;
        await using (var existing = new Npgsql.NpgsqlCommand("select id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and site_code=$3", connection, transaction))
        {
            existing.Parameters.AddWithValue(request.Tenant.Value); existing.Parameters.AddWithValue(request.LegalEntityId); existing.Parameters.AddWithValue(siteCode);
            await using var reader = await existing.ExecuteReaderAsync(ct); site = await reader.ReadAsync(ct) ? ReadSite(reader) : null;
        }
        if (site is not null && (site.ProjectId != projectId || site.DisplayName != displayName)) throw new ConstructionSiteException("construction.site_code_conflict");
        var now = DateTimeOffset.UtcNow;
        if (site is null)
        {
            var id = Guid.CreateVersion7();
            await using var insert = new Npgsql.NpgsqlCommand("insert into business_construction.construction_site(tenant_id,id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at) values($1,$2,$3,$4,$5,$6,'Draft',$7,$7,1,$8,$8)", connection, transaction);
            insert.Parameters.AddWithValue(request.Tenant.Value); insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(request.LegalEntityId); insert.Parameters.AddWithValue(projectId); insert.Parameters.AddWithValue(siteCode); insert.Parameters.AddWithValue(displayName); insert.Parameters.AddWithValue(request.ActorId); insert.Parameters.AddWithValue(now); await insert.ExecuteNonQueryAsync(ct);
            site = new(id, request.LegalEntityId, projectId, siteCode, displayName, "Draft", request.ActorId, request.ActorId, 1, now, now);
        }
        await using (var operation = new Npgsql.NpgsqlCommand("insert into business_construction.construction_site_operation(tenant_id,id,legal_entity_id,site_id,operation_id,idempotency_key,payload_hash,actor_id,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", connection, transaction))
        {
            operation.Parameters.AddWithValue(request.Tenant.Value); operation.Parameters.AddWithValue(Guid.CreateVersion7()); operation.Parameters.AddWithValue(request.LegalEntityId); operation.Parameters.AddWithValue(site.Id); operation.Parameters.AddWithValue(request.OperationId); operation.Parameters.AddWithValue(key); operation.Parameters.AddWithValue(payloadHash); operation.Parameters.AddWithValue(request.ActorId); operation.Parameters.AddWithValue(now); await operation.ExecuteNonQueryAsync(ct);
        }
        var audit = new AuditEntry(Guid.CreateVersion7(), request.Tenant, request.LegalEntityId, null, "Human", request.ActorId, membershipId, "construction", "site_setup_applied", "construction_site", site.Id, null,
            JsonSerializer.Serialize(new { site.Id, site.Version, site.State, operationId = request.OperationId, idempotencyKey = key, payloadHash }), null, "api", correlationId, System.Diagnostics.Activity.Current?.Id, now, null);
        if (auditWriter is NpgsqlAuditWriter) await NpgsqlAuditWriter.WriteAsync(connection, transaction, audit, ct); else await auditWriter.WriteAsync(audit, ct);
        await transaction.CommitAsync(ct);
        return site;
    }

    private static async Task SetScopeAsync(Npgsql.NpgsqlConnection connection, Npgsql.NpgsqlTransaction transaction, TenantId tenant, Guid entityId, CancellationToken ct)
    {
        await using var command = new Npgsql.NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D")); command.Parameters.AddWithValue(entityId.ToString("D")); await command.ExecuteNonQueryAsync(ct);
    }

    private static ConstructionSiteDto ReadSite(Npgsql.NpgsqlDataReader reader, int offset = 0) => new(reader.GetGuid(offset), reader.GetGuid(offset + 1), reader.GetGuid(offset + 2), reader.GetString(offset + 3), reader.GetString(offset + 4), reader.GetString(offset + 5), reader.GetGuid(offset + 6), reader.GetGuid(offset + 7), reader.GetInt64(offset + 8), reader.GetFieldValue<DateTimeOffset>(offset + 9), reader.GetFieldValue<DateTimeOffset>(offset + 10));
    private static IndustryProfileOwnerSetupResult ToOwnerResult(ConstructionSiteDto site) => new(site.Id.ToString("D"), site.State, site.Version);
    private static (Guid ProjectId, string SiteCode, string DisplayName) ReadConfiguration(JsonElement config)
    {
        if (config.ValueKind != JsonValueKind.Object || !config.TryGetProperty("projectId", out var project) || !project.TryGetGuid(out var projectId) || !config.TryGetProperty("siteCode", out var code) || code.ValueKind != JsonValueKind.String || !config.TryGetProperty("displayName", out var name) || name.ValueKind != JsonValueKind.String) throw new ConstructionSiteException("construction.setup_configuration_invalid");
        return (projectId, NormalizeCode(code.GetString() ?? string.Empty), NormalizeName(name.GetString() ?? string.Empty));
    }
    private static string NormalizeKey(string key) { var normalized = key?.Trim(); if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 200) throw new ConstructionSiteException("construction.idempotency_key_invalid"); return normalized; }
    private static string NormalizeCode(string code) { var normalized = (code ?? string.Empty).Trim().ToUpperInvariant(); if (normalized.Length is < 1 or > 40 || normalized.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' or '/'))) throw new ConstructionSiteException("construction.site_code_invalid"); return normalized; }
    private static string NormalizeName(string name) { var normalized = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); if (normalized.Length is < 2 or > 160) throw new ConstructionSiteException("construction.site_name_invalid"); return normalized; }
    private static string HashPayload(Guid projectId, string code, string name) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { projectId, siteCode = code, displayName = name })))).ToLowerInvariant();
    private static Guid OperationId(TenantId tenant, Guid entity, string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{NormalizeKey(key)}"))[..16]);
}
