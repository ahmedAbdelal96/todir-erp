using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public interface IPlatformProtectedValueResolver
{
    ValueTask<string?> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resolves opaque references through the host's protected configuration provider.
/// Production hosts must supply a secret-provider-backed IConfiguration source.
/// </summary>
public sealed class PlatformProtectedValueResolver(IConfiguration configuration) : IPlatformProtectedValueResolver
{
    public ValueTask<string?> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tenantId.Value == Guid.Empty || legalEntityId.Value == Guid.Empty || string.IsNullOrWhiteSpace(reference) || reference.Length > 500 ||
            !(reference.StartsWith("platform-secret://", StringComparison.Ordinal) ||
              reference.StartsWith("platform-certificate://", StringComparison.Ordinal)))
            return ValueTask.FromException<string?>(new InvalidOperationException("The protected platform reference is invalid."));

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
        return ValueTask.FromResult(configuration[$"Platform:ProtectedValues:{tenantId.Value:D}:{legalEntityId.Value:D}:{digest}"]);
    }
}
