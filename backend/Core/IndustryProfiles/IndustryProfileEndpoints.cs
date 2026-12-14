using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Core.Authorization;
using Core.Entitlements;
using Core.Modules;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.IndustryProfiles;

public sealed record IndustryProfileDefinition(string Id, string Version, string NameKey, string DescriptionKey, string RequiredModuleId, bool IsComposite = false);
public sealed record IndustryModuleLifecycleState(string ModuleId, string Status, long Version, string ScopeType);
public sealed record IndustryProfilePreview(string ProfileId, string ProfileVersion, long SelectionVersion, long? EntitlementVersion, string RegistryFingerprint, string Fingerprint, bool CanConfirm, IReadOnlyList<string> SelectedActivities, IReadOnlyList<string> AvailableModules, IReadOnlyList<string> ActiveModules, IReadOnlyList<IndustryModuleLifecycleState> ModuleStates, IReadOnlyList<string> MissingEntitlements, IReadOnlyList<string> Blockers);
public sealed record IndustryProfileSelection(string ProfileId, string ProfileVersion, string State, long Version);
public sealed record IndustryProfileOwnerSetupRequest(TenantId Tenant, Guid LegalEntityId, Guid OperationId, Guid ActorId, string IdempotencyKey, string PayloadHash, JsonElement Configuration);
public sealed record IndustryProfileOwnerSetupResult(string OwnerReference, string State, long Version);
public sealed class IndustryProfileOwnerSetupFailureException(string code, bool retryable) : Exception(code)
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;
}

/// <summary>Owner modules implement this contract for their own schema; Platform only coordinates the durable profile operation.</summary>
public interface IIndustryProfileOwnerSetup
{
    string ProfileId { get; }
    Task<IndustryProfileOwnerSetupResult> ApplyAsync(IndustryProfileOwnerSetupRequest request, CancellationToken cancellationToken = default);
    Task<IndustryProfileOwnerSetupResult?> FindAsync(TenantId tenant, Guid legalEntityId, Guid operationId, CancellationToken cancellationToken = default);
}

public static class IndustryProfileCatalog
{
    public static readonly IReadOnlyList<IndustryProfileDefinition> Definitions =
    [
        new("construction", "1.0.0", "industry.construction.name", "industry.construction.description", "construction"),
        new("real-estate-development", "1.0.0", "industry.realEstate.name", "industry.realEstate.description", "real-estate-development")
    ];

    public static IndustryProfileDefinition Find(string id) => Definitions.SingleOrDefault(item => item.Id == id)
        ?? throw new KeyNotFoundException("industry.profile_not_found");
}

public sealed class NpgsqlIndustryProfileQueries(
    NpgsqlDataSource dataSource,
    IModuleRegistry registry,
    IEntitlementSnapshotStore entitlementStore,
    IEntitlementVerifier entitlementVerifier)
{
    public async Task<IReadOnlyList<IndustryProfileSelection>> ListAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        var entitled = await EntitledProfilesAsync(tenant, ct);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await EnsureEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new NpgsqlCommand("select profile_id, selected_version, selection_state, version from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and selection_state <> 'Removed' order by profile_id", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
        var result = new List<IndustryProfileSelection>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
            {
                var profileId = reader.GetString(0);
                if (entitled.Contains(profileId)) result.Add(new(profileId, reader.GetString(1), reader.GetString(2), reader.GetInt64(3)));
            }
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<IReadOnlyList<IndustryProfileDefinition>> AvailableAsync(TenantId tenant, CancellationToken ct)
    {
        var entitled = await EntitledProfilesAsync(tenant, ct);
        return IndustryProfileCatalog.Definitions.Where(profile => entitled.Contains(profile.Id)).ToArray();
    }

    public async Task<IndustryProfilePreview> PreviewAsync(TenantId tenant, Guid legalEntityId, string profileId, CancellationToken ct)
    {
        var profile = IndustryProfileCatalog.Find(profileId);
        var entitledProfiles = await EntitledProfilesAsync(tenant, ct);
        if (!entitledProfiles.Contains(profile.Id)) throw new KeyNotFoundException("industry.profile_not_found");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await EnsureEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var selections = new List<IndustryProfileSelection>();
        long selectionVersion = 0;
        await using (var command = new NpgsqlCommand("select profile_id,selected_version,selection_state,version from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and selection_state <> 'Removed' order by profile_id", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var selection = new IndustryProfileSelection(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3));
                selections.Add(selection);
                selectionVersion = Math.Max(selectionVersion, selection.Version);
            }
        }

        var moduleStates = new List<IndustryModuleLifecycleState>();
        await using (var command = new NpgsqlCommand("select distinct on (module_id) module_id,status,version,scope_type from platform.module_instance where tenant_id=$1 and (scope_type='tenant' or (scope_type='legal_entity' and scope_id=$2)) order by module_id,case when scope_type='legal_entity' then 0 else 1 end", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) moduleStates.Add(new(reader.GetString(0), reader.GetString(1), reader.GetInt64(2), reader.GetString(3)));
        }
        await transaction.CommitAsync(ct);

        var snapshot = await entitlementStore.LoadLatestAsync(tenant, ct);
        var validSnapshot = snapshot is not null && entitlementVerifier.Verify(snapshot);
        string[] requiredRoots = [profile.RequiredModuleId];
        var missingManifests = requiredRoots.Where(id => !registry.GetAll().Any(item => item.Id == id)).ToArray();
        var reachableModules = requiredRoots.Where(id => registry.GetAll().Any(item => item.Id == id)).SelectMany(Closure).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var missingEntitlements = reachableModules.Where(id => registry.Find(id).Purchasable && (!validSnapshot || !snapshot!.Modules.Contains(id, StringComparer.Ordinal))).ToArray();
        var activeSet = moduleStates.Where(state => state.Status == "Active").Select(state => state.ModuleId).ToHashSet(StringComparer.Ordinal);
        var missingLifecycle = reachableModules.Where(id => !activeSet.Contains(id)).ToArray();
        var blockers = new List<string>();
        if (missingManifests.Length != 0) blockers.Add("industry.sector_module_unregistered");
        if (snapshot is null || !validSnapshot) blockers.Add("industry.entitlement_unavailable");
        if (missingEntitlements.Length != 0) blockers.Add("industry.entitlement_missing");
        if (missingLifecycle.Length != 0) blockers.Add("industry.module_not_active");
        var registryFingerprint = Fingerprint(string.Join('|', registry.GetAll().OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => $"{m.Id}:{m.Version}:{string.Join(',', m.Dependencies.Hard.Order(StringComparer.Ordinal))}")));
        var selectionFingerprint = string.Join(',', selections.Select(item => $"{item.ProfileId}:{item.ProfileVersion}:{item.State}:{item.Version}"));
        var moduleStateFingerprint = string.Join(',', moduleStates.OrderBy(item => item.ModuleId, StringComparer.Ordinal).Select(item => $"{item.ModuleId}:{item.Status}:{item.Version}:{item.ScopeType}"));
        var fingerprint = Fingerprint($"{tenant.Value:D}|{legalEntityId:D}|{profile.Id}:{profile.Version}|{selectionVersion}|{snapshot?.SnapshotVersion}|{registryFingerprint}|{selectionFingerprint}|{moduleStateFingerprint}|{string.Join(',', missingEntitlements)}|{string.Join(',', missingManifests)}");
        var visibleModules = reachableModules.ToHashSet(StringComparer.Ordinal);
        return new(profile.Id, profile.Version, selectionVersion, validSnapshot ? snapshot!.SnapshotVersion : null, registryFingerprint, fingerprint, blockers.Count == 0, selections.Where(item => entitledProfiles.Contains(item.ProfileId)).Select(item => item.ProfileId).ToArray(), reachableModules, activeSet.Where(visibleModules.Contains).Order(StringComparer.Ordinal).ToArray(), moduleStates.Where(state => visibleModules.Contains(state.ModuleId)).ToArray(), missingEntitlements, blockers);

        IEnumerable<string> Closure(string moduleId)
        {
            yield return moduleId;
            foreach (var dependency in registry.GetHardDependencies(moduleId))
                foreach (var nested in Closure(dependency)) yield return nested;
        }
    }

    private async Task<HashSet<string>> EntitledProfilesAsync(TenantId tenant, CancellationToken ct)
    {
        var snapshot = await entitlementStore.LoadLatestAsync(tenant, ct);
        if (snapshot is null || !entitlementVerifier.Verify(snapshot)) return new(StringComparer.Ordinal);
        return IndustryProfileCatalog.Definitions
            .Where(profile => registry.GetAll().Any(module => module.Id == profile.RequiredModuleId)
                && snapshot.Modules.Contains(profile.RequiredModuleId))
            .Select(profile => profile.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    public async Task EnsureEntityAccessAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await EnsureEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        await transaction.CommitAsync(ct);
    }

    internal static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task EnsureEntityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entityId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select 1 from platform.legal_entity where tenant_id=$1 and id=$2 and status='Active'", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId);
        if (await command.ExecuteScalarAsync(ct) is null) throw new KeyNotFoundException("industry.entity_not_found");
    }

    private static string Fingerprint(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

public static class IndustryProfileEndpoints
{
    public static WebApplication MapIndustryProfiles(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/platform/industry-profiles").WithTags("Platform Industry Profiles").RequireAuthorization().RequireRateLimiting("api");
        group.MapGet("", () => Results.NotFound());
        group.MapGet("/legal-entities/{legalEntityId:guid}/available", async (Guid legalEntityId, HttpContext http, NpgsqlIndustryProfileQueries profiles, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try
            {
                await profiles.EnsureEntityAccessAsync(access.Tenant, legalEntityId, ct);
                return Results.Ok(await profiles.AvailableAsync(access.Tenant, ct));
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });
        group.MapGet("/legal-entities/{legalEntityId:guid}", async (Guid legalEntityId, HttpContext http, NpgsqlIndustryProfileQueries profiles, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await profiles.ListAsync(access.Tenant, legalEntityId, ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });
        group.MapGet("/legal-entities/{legalEntityId:guid}/preview/{profileId}", async (Guid legalEntityId, string profileId, HttpContext http, NpgsqlIndustryProfileQueries profiles, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await profiles.PreviewAsync(access.Tenant, legalEntityId, profileId, ct)); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { code = ex.Message }); }
        });
        group.MapPost("/legal-entities/{legalEntityId:guid}/confirm", async (Guid legalEntityId, ConfirmIndustryProfileRequest request, HttpContext http, NpgsqlIndustryProfileApplication application, NpgsqlIndustryProfileQueries profiles, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try
            {
                await profiles.EnsureEntityAccessAsync(access.Tenant, legalEntityId, ct);
                if (!(await profiles.AvailableAsync(access.Tenant, ct)).Any(profile => profile.Id == request.ProfileId)) return Results.NotFound();
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            var ownerPermission = OwnerPermission(request.ProfileId, write: request.Mode != "RemoveSelection");
            if (ownerPermission is null) return Results.NotFound();
            var ownerAccess = await AccessAsync(http, subjects, authorizer, ownerPermission, legalEntityId, ct);
            if (ownerAccess is null) return Results.Unauthorized(); if (!ownerAccess.Allowed) return Results.Forbid();
            var headerKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(headerKey) && !string.Equals(headerKey.Trim(), request.IdempotencyKey?.Trim(), StringComparison.Ordinal))
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "industry.idempotency_key_mismatch", extensions: new Dictionary<string, object?> { ["code"] = "industry.idempotency_key_mismatch" });
            try { return Results.Ok(await application.ConfirmAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, request, ct)); }
            catch (IndustryProfileOperationException exception) { return Results.Problem(statusCode: exception.StatusCode, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });
        group.MapGet("/legal-entities/{legalEntityId:guid}/operations/{operationId:guid}", async (Guid legalEntityId, Guid operationId, HttpContext http, NpgsqlIndustryProfileApplication application, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await application.GetAsync(access.Tenant, legalEntityId, operationId, ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });
        group.MapPost("/legal-entities/{legalEntityId:guid}/operations/{operationId:guid}/resume", async (Guid legalEntityId, Guid operationId, HttpContext http, NpgsqlIndustryProfileApplication application, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AccessAsync(http, subjects, authorizer, "platform.settings.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try
            {
                var operation = await application.GetAsync(access.Tenant, legalEntityId, operationId, ct);
                var ownerPermission = OwnerPermission(operation.ProfileId, write: true);
                if (ownerPermission is null) return Results.NotFound();
                var ownerAccess = await AccessAsync(http, subjects, authorizer, ownerPermission, legalEntityId, ct);
                if (ownerAccess is null) return Results.Unauthorized(); if (!ownerAccess.Allowed) return Results.Forbid();
                return Results.Ok(await application.ResumeAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, operationId, null, ct));
            }
            catch (IndustryProfileOperationException exception) { return Results.Problem(statusCode: exception.StatusCode, title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });
        return app;
    }

    private static async Task<ProfileAccess?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return subject is null ? null : new(tenant, actorId, membershipId, authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new(entityId))));
    }

    private static string? OwnerPermission(string profileId, bool write) => profileId switch
    {
        "construction" => write ? "construction.site.create" : "construction.site.read",
        "real-estate-development" => write ? "realestate.development.create" : "realestate.development.read",
        _ => null
    };

    private sealed record ProfileAccess(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}
