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

public static class IndustryProfileCatalog
{
    public static readonly IReadOnlyList<IndustryProfileDefinition> Definitions =
    [
        new("general-erp", "1.0.0", "industry.general.name", "industry.general.description", "platform-kernel"),
        new("construction", "1.0.0", "industry.construction.name", "industry.construction.description", "construction"),
        new("real-estate-development", "1.0.0", "industry.realEstate.name", "industry.realEstate.description", "real-estate-development"),
        new("mixed", "1.0.0", "industry.mixed.name", "industry.mixed.description", "", true)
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
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await EnsureEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new NpgsqlCommand("select profile_id, selected_version, selection_state, version from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and selection_state <> 'Removed' order by profile_id", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
        var result = new List<IndustryProfileSelection>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) result.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3)));
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<IndustryProfilePreview> PreviewAsync(TenantId tenant, Guid legalEntityId, string profileId, CancellationToken ct)
    {
        var profile = IndustryProfileCatalog.Find(profileId);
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
        var requiredRoots = profile.IsComposite ? new[] { "construction", "real-estate-development" } : profile.RequiredModuleId.Length == 0 ? [] : [profile.RequiredModuleId];
        var missingManifests = requiredRoots.Where(id => !registry.GetAll().Any(item => item.Id == id)).ToArray();
        var reachableModules = requiredRoots.Where(id => registry.GetAll().Any(item => item.Id == id)).SelectMany(Closure).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var missingEntitlements = reachableModules.Where(id => registry.Find(id).Purchasable && (!validSnapshot || !snapshot!.Modules.Contains(id, StringComparer.Ordinal))).ToArray();
        var activeSet = moduleStates.Where(state => state.Status == "Active").Select(state => state.ModuleId).ToHashSet(StringComparer.Ordinal);
        var missingLifecycle = reachableModules.Where(id => !activeSet.Contains(id)).ToArray();
        var blockers = new List<string>();
        if (profile.Id == "general-erp") blockers.Add("industry.general_is_baseline");
        if (missingManifests.Length != 0) blockers.Add("industry.sector_module_unregistered");
        if (snapshot is null || !validSnapshot) blockers.Add("industry.entitlement_unavailable");
        if (missingEntitlements.Length != 0) blockers.Add("industry.entitlement_missing");
        if (missingLifecycle.Length != 0) blockers.Add("industry.module_not_active");
        var registryFingerprint = Fingerprint(string.Join('|', registry.GetAll().OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => $"{m.Id}:{m.Version}:{string.Join(',', m.Dependencies.Hard.Order(StringComparer.Ordinal))}")));
        var selectionFingerprint = string.Join(',', selections.Select(item => $"{item.ProfileId}:{item.ProfileVersion}:{item.State}:{item.Version}"));
        var moduleStateFingerprint = string.Join(',', moduleStates.OrderBy(item => item.ModuleId, StringComparer.Ordinal).Select(item => $"{item.ModuleId}:{item.Status}:{item.Version}:{item.ScopeType}"));
        var fingerprint = Fingerprint($"{tenant.Value:D}|{legalEntityId:D}|{profile.Id}:{profile.Version}|{selectionVersion}|{snapshot?.SnapshotVersion}|{registryFingerprint}|{selectionFingerprint}|{moduleStateFingerprint}|{string.Join(',', missingEntitlements)}|{string.Join(',', missingManifests)}");
        return new(profile.Id, profile.Version, selectionVersion, validSnapshot ? snapshot!.SnapshotVersion : null, registryFingerprint, fingerprint, blockers.Count == 0, selections.Select(item => item.ProfileId).ToArray(), registry.GetAll().Select(m => m.Id).Order(StringComparer.Ordinal).ToArray(), activeSet.Order(StringComparer.Ordinal).ToArray(), moduleStates, missingEntitlements, blockers);

        IEnumerable<string> Closure(string moduleId)
        {
            yield return moduleId;
            foreach (var dependency in registry.GetHardDependencies(moduleId))
                foreach (var nested in Closure(dependency)) yield return nested;
        }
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
        group.MapGet("", () => Results.Ok(IndustryProfileCatalog.Definitions));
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
        return app;
    }

    private static async Task<ProfileAccess?> AccessAsync(HttpContext http, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, string permission, Guid entityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId) || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        var tenant = new TenantId(tenantId); var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return subject is null ? null : new(tenant, actorId, authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new(entityId))));
    }

    private sealed record ProfileAccess(TenantId Tenant, Guid ActorId, bool Allowed);
}
