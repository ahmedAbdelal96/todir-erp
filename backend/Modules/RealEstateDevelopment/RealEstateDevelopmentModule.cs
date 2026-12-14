using Core.Authorization;
using Core.IndustryProfiles;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment;

public static class RealEstateDevelopmentModuleExtensions
{
    public static IServiceCollection AddRealEstateDevelopmentModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleManifestProvider, RealEstateDevelopmentModuleManifestProvider>();
        services.AddSingleton<DevelopmentIdentityService>();
        services.AddSingleton<IIndustryProfileOwnerSetup>(provider => provider.GetRequiredService<DevelopmentIdentityService>());
        return services;
    }

    public static WebApplication MapRealEstateDevelopmentModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}/identities")
            .WithTags("Real Estate Development")
            .RequireAuthorization()
            .RequireRateLimiting("api")
            .AddModuleLifecycleEnforcement();

        group.MapGet("", async (Guid legalEntityId, HttpContext http, DevelopmentIdentityService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var result = await service.ListAsync(access.Tenant, legalEntityId, ct);
            return Results.Ok(result);
        }).RequireModuleRead("real-estate-development", "realestate.development.read");

        group.MapPost("", async (Guid legalEntityId, CreateDevelopmentIdentityRequest request, HttpContext http, DevelopmentIdentityService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.create", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(key)) return Results.Problem(statusCode: 400, title: "realestate.idempotency_key_required", extensions: new Dictionary<string, object?> { ["code"] = "realestate.idempotency_key_required" });
            try
            {
                var result = await service.CreateAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, key, request.DevelopmentCode, request.DisplayName, Correlation(http), ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/identities", result);
            }
            catch (DevelopmentIdentityException exception)
            {
                var status = exception.Code.EndsWith("conflict", StringComparison.Ordinal) ? 409 : 400;
                return Results.Problem(statusCode: status, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
            }
        }).RequireModuleMutation("real-estate-development", "realestate.development.create");

        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid legalEntityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != legalEntityId)
            return new(new TenantId(tenantValue), actorId, membershipId, false);
        var tenant = new TenantId(tenantValue);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return new(tenant, actorId, membershipId, subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId))));
    }

    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var id) ? id : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}

public sealed class RealEstateDevelopmentModuleManifestProvider : IModuleManifestProvider
{
    public ModuleManifest Manifest { get; } = new(
        "real-estate-development", "1.0.0", 1, "L4", "business-module", true, "tenant",
        new(["platform-kernel", "directory"], []),
        new("business_real_estate", ["development_identity", "development_identity_operation"]),
        ["realestate.development.read", "realestate.development.create"],
        new(["real-estate-development.identity-setup"], []), new([], []), new(true, "blocked_if_dependents"));
}

public sealed record CreateDevelopmentIdentityRequest(string DevelopmentCode, string DisplayName);
public sealed record DevelopmentIdentityDto(Guid Id, Guid LegalEntityId, string DevelopmentCode, string DisplayName, string State, Guid CreatedBy, Guid UpdatedBy, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed class DevelopmentIdentityException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class DevelopmentIdentityService(Npgsql.NpgsqlDataSource dataSource, Core.Services.IAuditWriter auditWriter, IModuleLifecycleEnforcer lifecycle) : IIndustryProfileOwnerSetup
{
    public string ProfileId => "real-estate-development";

    public async Task<IReadOnlyList<DevelopmentIdentityDto>> ListAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, false, ct);
        if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new Npgsql.NpgsqlCommand("select id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 order by development_code,id", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
        var result = new List<DevelopmentIdentityDto>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) result.Add(ReadIdentity(reader));
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<DevelopmentIdentityDto> CreateAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, string idempotencyKey, string developmentCode, string displayName, Guid correlationId, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, true, ct);
        if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
        var normalizedKey = NormalizeKey(idempotencyKey);
        var normalizedCode = NormalizeCode(developmentCode);
        var normalizedName = NormalizeName(displayName);
        var payloadHash = HashPayload(normalizedCode, normalizedName);
        return await ApplyCoreAsync(new IndustryProfileOwnerSetupRequest(tenant, legalEntityId, DeterministicOperationId(tenant, legalEntityId, normalizedKey), actorId, normalizedKey, payloadHash,
            JsonSerializer.SerializeToElement(new { developmentCode = normalizedCode, displayName = normalizedName })), membershipId, correlationId, ct);
    }

    public async Task<IndustryProfileOwnerSetupResult> ApplyAsync(IndustryProfileOwnerSetupRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            var decision = await lifecycle.EvaluateAccessAsync(request.Tenant, ProfileId, request.LegalEntityId, true, cancellationToken);
            if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
            var key = NormalizeKey(request.IdempotencyKey);
            var (code, name) = ReadConfiguration(request.Configuration);
            var hash = HashPayload(code, name);
            if (request.OperationId == Guid.Empty || request.ActorId == Guid.Empty) throw new DevelopmentIdentityException("realestate.setup_request_invalid");
            return ToOwnerResult(await ApplyCoreAsync(request with { IdempotencyKey = key, PayloadHash = hash }, null, request.OperationId, cancellationToken));
        }
        catch (DevelopmentIdentityException exception)
        {
            throw new IndustryProfileOwnerSetupFailureException(exception.Code, false);
        }
    }

    public async Task<IndustryProfileOwnerSetupResult?> FindAsync(TenantId tenant, Guid legalEntityId, Guid operationId, CancellationToken cancellationToken = default)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, false, cancellationToken);
        if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, cancellationToken);
        await using var command = new Npgsql.NpgsqlCommand("select i.id,i.state,i.version from business_real_estate.development_identity_operation o join business_real_estate.development_identity i on i.tenant_id=o.tenant_id and i.id=o.identity_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.operation_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId); command.Parameters.AddWithValue(operationId);
        IndustryProfileOwnerSetupResult? result = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            if (await reader.ReadAsync(cancellationToken)) result = new(reader.GetGuid(0).ToString("D"), reader.GetString(1), reader.GetInt64(2));
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<DevelopmentIdentityDto> ApplyCoreAsync(IndustryProfileOwnerSetupRequest request, Guid? membershipId, Guid correlationId, CancellationToken ct)
    {
        if (request.LegalEntityId == Guid.Empty || request.OperationId == Guid.Empty || request.ActorId == Guid.Empty) throw new DevelopmentIdentityException("realestate.setup_request_invalid");
        var normalizedKey = NormalizeKey(request.IdempotencyKey);
        var (developmentCode, name) = ReadConfiguration(request.Configuration);
        var payloadHash = HashPayload(developmentCode, name);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, request.Tenant, request.LegalEntityId, ct);
        // The entity lock serializes setup writes without requiring UPDATE grants for row-lock-only reads.
        await using (var entityLock = new Npgsql.NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            entityLock.Parameters.AddWithValue($"{request.Tenant.Value:D}:{request.LegalEntityId:D}");
            await entityLock.ExecuteNonQueryAsync(ct);
        }
        await using (var entity = new Npgsql.NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction))
        {
            entity.Parameters.AddWithValue(request.Tenant.Value); entity.Parameters.AddWithValue(request.LegalEntityId);
            if (!(bool)(await entity.ExecuteScalarAsync(ct) ?? false)) throw new DevelopmentIdentityException("realestate.entity_not_found");
        }

        await using (var prior = new Npgsql.NpgsqlCommand("select o.idempotency_key,o.payload_hash,i.id,i.legal_entity_id,i.development_code,i.display_name,i.state,i.created_by,i.updated_by,i.version,i.created_at,i.updated_at from business_real_estate.development_identity_operation o join business_real_estate.development_identity i on i.tenant_id=o.tenant_id and i.id=o.identity_id where o.tenant_id=$1 and o.legal_entity_id=$2 and (o.operation_id=$3 or o.idempotency_key=$4)", connection, transaction))
        {
            prior.Parameters.AddWithValue(request.Tenant.Value); prior.Parameters.AddWithValue(request.LegalEntityId); prior.Parameters.AddWithValue(request.OperationId); prior.Parameters.AddWithValue(normalizedKey);
            await using var reader = await prior.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var same = reader.GetString(0) == normalizedKey && reader.GetString(1) == payloadHash;
                if (!same) throw new DevelopmentIdentityException("realestate.idempotency_conflict");
                var result = ReadIdentity(reader, 2);
                await reader.CloseAsync();
                await transaction.CommitAsync(ct);
                return result;
            }
        }

        DevelopmentIdentityDto? identity;
        await using (var existing = new Npgsql.NpgsqlCommand("select id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 and development_code=$3", connection, transaction))
        {
            existing.Parameters.AddWithValue(request.Tenant.Value); existing.Parameters.AddWithValue(request.LegalEntityId); existing.Parameters.AddWithValue(developmentCode);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            identity = await reader.ReadAsync(ct) ? ReadIdentity(reader) : null;
        }

        if (identity is not null && identity.DisplayName != name)
            throw new DevelopmentIdentityException("realestate.development_code_conflict");

        var now = DateTimeOffset.UtcNow;
        if (identity is null)
        {
            var id = Guid.CreateVersion7();
            await using var insert = new Npgsql.NpgsqlCommand("insert into business_real_estate.development_identity(tenant_id,id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at) values($1,$2,$3,$4,$5,'Draft',$6,$6,1,$7,$7)", connection, transaction);
            insert.Parameters.AddWithValue(request.Tenant.Value); insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(request.LegalEntityId); insert.Parameters.AddWithValue(developmentCode); insert.Parameters.AddWithValue(name); insert.Parameters.AddWithValue(request.ActorId); insert.Parameters.AddWithValue(now);
            await insert.ExecuteNonQueryAsync(ct);
            identity = new(id, request.LegalEntityId, developmentCode, name, "Draft", request.ActorId, request.ActorId, 1, now, now);
        }

        await using (var operation = new Npgsql.NpgsqlCommand("insert into business_real_estate.development_identity_operation(tenant_id,id,legal_entity_id,identity_id,operation_id,idempotency_key,payload_hash,actor_id,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", connection, transaction))
        {
            operation.Parameters.AddWithValue(request.Tenant.Value); operation.Parameters.AddWithValue(Guid.CreateVersion7()); operation.Parameters.AddWithValue(request.LegalEntityId); operation.Parameters.AddWithValue(identity.Id); operation.Parameters.AddWithValue(request.OperationId); operation.Parameters.AddWithValue(normalizedKey); operation.Parameters.AddWithValue(payloadHash); operation.Parameters.AddWithValue(request.ActorId); operation.Parameters.AddWithValue(now);
            await operation.ExecuteNonQueryAsync(ct);
        }

        var audit = new Core.Services.AuditEntry(Guid.CreateVersion7(), request.Tenant, request.LegalEntityId, null, "Human", request.ActorId, membershipId, "real-estate-development", "identity_setup_applied", "development_identity", identity.Id,
            null, JsonSerializer.Serialize(new { identity.Id, identity.Version, identity.State, operationId = request.OperationId, idempotencyKey = normalizedKey, payloadHash }), null, "api", correlationId, System.Diagnostics.Activity.Current?.Id, now, null);
        if (auditWriter is Core.Services.NpgsqlAuditWriter) await Core.Services.NpgsqlAuditWriter.WriteAsync(connection, transaction, audit, ct);
        else await auditWriter.WriteAsync(audit, ct);
        await transaction.CommitAsync(ct);
        return identity;
    }

    private static async Task SetScopeAsync(Npgsql.NpgsqlConnection connection, Npgsql.NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var command = new Npgsql.NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D")); command.Parameters.AddWithValue(legalEntityId.ToString("D")); await command.ExecuteNonQueryAsync(ct);
    }

    private static DevelopmentIdentityDto ReadIdentity(Npgsql.NpgsqlDataReader reader, int offset = 0) => new(reader.GetGuid(offset), reader.GetGuid(offset + 1), reader.GetString(offset + 2), reader.GetString(offset + 3), reader.GetString(offset + 4), reader.GetGuid(offset + 5), reader.GetGuid(offset + 6), reader.GetInt64(offset + 7), reader.GetFieldValue<DateTimeOffset>(offset + 8), reader.GetFieldValue<DateTimeOffset>(offset + 9));
    private static IndustryProfileOwnerSetupResult ToOwnerResult(DevelopmentIdentityDto result) => new(result.Id.ToString("D"), result.State, result.Version);
    private static string NormalizeKey(string key) { var normalized = key?.Trim(); if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 200) throw new DevelopmentIdentityException("realestate.idempotency_key_invalid"); return normalized; }
    private static string NormalizeCode(string value) { var normalized = (value ?? string.Empty).Trim().ToUpperInvariant(); if (normalized.Length is < 1 or > 40 || normalized.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' or '/'))) throw new DevelopmentIdentityException("realestate.development_code_invalid"); return normalized; }
    private static string NormalizeName(string value) { var normalized = string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); if (normalized.Length is < 2 or > 160) throw new DevelopmentIdentityException("realestate.display_name_invalid"); return normalized; }
    private static (string Code, string Name) ReadConfiguration(JsonElement configuration)
    {
        if (configuration.ValueKind != JsonValueKind.Object || !configuration.TryGetProperty("developmentCode", out var code) || code.ValueKind != JsonValueKind.String || !configuration.TryGetProperty("displayName", out var name) || name.ValueKind != JsonValueKind.String) throw new DevelopmentIdentityException("realestate.setup_configuration_invalid");
        return (NormalizeCode(code.GetString() ?? string.Empty), NormalizeName(name.GetString() ?? string.Empty));
    }
    private static string HashPayload(string code, string name) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { developmentCode = code, displayName = name })))).ToLowerInvariant();
    private static Guid DeterministicOperationId(TenantId tenant, Guid entity, string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{key}"))[..16]);
}
