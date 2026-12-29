using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.IndustryProfiles;
using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class DevelopmentIdentityService(
    DevelopmentIdentityRepository repository,
    IModuleLifecycleEnforcer lifecycle) : IIndustryProfileOwnerSetup
{
    public string ProfileId => "real-estate-development";

    public async Task<IReadOnlyList<DevelopmentIdentityDto>> ListAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, false, ct);
        if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
        return await repository.ListAsync(tenant, legalEntityId, ct);
    }

    public async Task<DevelopmentIdentityDto> CreateAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        string idempotencyKey,
        string developmentCode,
        string displayName,
        Guid correlationId,
        CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ProfileId, legalEntityId, true, ct);
        if (!decision.Allowed) throw new DevelopmentIdentityException("realestate.module_unavailable");
        var normalizedKey = NormalizeKey(idempotencyKey);
        var normalizedCode = NormalizeCode(developmentCode);
        var normalizedName = NormalizeName(displayName);
        var payloadHash = HashPayload(normalizedCode, normalizedName);
        var operationId = DeterministicOperationId(tenant, legalEntityId, normalizedKey);
        if (legalEntityId == Guid.Empty || operationId == Guid.Empty || actorId == Guid.Empty)
            throw new DevelopmentIdentityException("realestate.setup_request_invalid");

        return await repository.ApplyCoreAsync(
            tenant, legalEntityId, operationId, actorId, normalizedKey, normalizedCode, normalizedName, payloadHash,
            membershipId, correlationId, ct);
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
            if (request.LegalEntityId == Guid.Empty || request.OperationId == Guid.Empty || request.ActorId == Guid.Empty)
                throw new DevelopmentIdentityException("realestate.setup_request_invalid");

            var dto = await repository.ApplyCoreAsync(
                request.Tenant, request.LegalEntityId, request.OperationId, request.ActorId, key, code, name, hash,
                null, request.OperationId, cancellationToken);
            return ToOwnerResult(dto);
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
        return await repository.FindAsync(tenant, legalEntityId, operationId, cancellationToken);
    }

    private static IndustryProfileOwnerSetupResult ToOwnerResult(DevelopmentIdentityDto result) =>
        new(result.Id.ToString("D"), result.State, result.Version);

    private static string NormalizeKey(string key)
    {
        var normalized = key?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 200)
            throw new DevelopmentIdentityException("realestate.idempotency_key_invalid");
        return normalized;
    }

    private static string NormalizeCode(string value)
    {
        var normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length is < 1 or > 40 || normalized.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' or '/')))
            throw new DevelopmentIdentityException("realestate.development_code_invalid");
        return normalized;
    }

    private static string NormalizeName(string value)
    {
        var normalized = string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (normalized.Length is < 2 or > 160)
            throw new DevelopmentIdentityException("realestate.display_name_invalid");
        return normalized;
    }

    private static (string Code, string Name) ReadConfiguration(JsonElement configuration)
    {
        if (configuration.ValueKind != JsonValueKind.Object
            || !configuration.TryGetProperty("developmentCode", out var code) || code.ValueKind != JsonValueKind.String
            || !configuration.TryGetProperty("displayName", out var name) || name.ValueKind != JsonValueKind.String)
            throw new DevelopmentIdentityException("realestate.setup_configuration_invalid");
        return (NormalizeCode(code.GetString() ?? string.Empty), NormalizeName(name.GetString() ?? string.Empty));
    }

    private static string HashPayload(string code, string name) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { developmentCode = code, displayName = name })))).ToLowerInvariant();

    private static Guid DeterministicOperationId(TenantId tenant, Guid entity, string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Value:D}|{entity:D}|{key}"))[..16]);
}
