using Shared.Primitives.Identifiers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Core.Entitlements;

public sealed record EntitlementSnapshot(TenantId TenantId, long SnapshotVersion, DateTimeOffset IssuedAt, DateTimeOffset ValidUntil, string KeyId, IReadOnlySet<string> Modules, IReadOnlySet<string> Features, IReadOnlyDictionary<string, long> Limits, string Signature);
public sealed record CapabilityContext(TenantId TenantId, string? ModuleId = null, string? ScopeId = null);
public interface IEntitlementGuard { bool IsEntitled(TenantId tenantId, string moduleId); void SetSnapshot(EntitlementSnapshot snapshot); }
public interface IEntitlementVerifier { bool Verify(EntitlementSnapshot snapshot); }
public sealed class HmacEntitlementVerifier(IReadOnlyDictionary<string, byte[]> keys) : IEntitlementVerifier
{
    public bool Verify(EntitlementSnapshot snapshot)
    {
        var now = DateTimeOffset.UtcNow;
        if (snapshot.SnapshotVersion <= 0 || snapshot.IssuedAt > now || snapshot.ValidUntil <= now || snapshot.ValidUntil <= snapshot.IssuedAt ||
            !keys.TryGetValue(snapshot.KeyId, out var key)) return false;
        var canonical = JsonSerializer.Serialize(new
        {
            tenant = snapshot.TenantId.Value,
            snapshot = snapshot.SnapshotVersion,
            issued = snapshot.IssuedAt,
            valid = snapshot.ValidUntil,
            modules = snapshot.Modules.OrderBy(value => value, StringComparer.Ordinal),
            features = snapshot.Features.OrderBy(value => value, StringComparer.Ordinal),
            limits = snapshot.Limits.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        });
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(snapshot.Signature), HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(canonical))); } catch (FormatException) { return false; }
    }
}

/// <summary>Signing material for local Development Seed only; production deployments must supply their governed key.</summary>
public static class DevelopmentEntitlementSigning
{
    public const string SigningKey = "TODIR-LOCAL-DEVELOPMENT-ONLY-ENTITLEMENT-KEY-v1";

    public static string Sign(EntitlementSnapshot snapshot)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            tenant = snapshot.TenantId.Value,
            snapshot = snapshot.SnapshotVersion,
            issued = snapshot.IssuedAt,
            valid = snapshot.ValidUntil,
            modules = snapshot.Modules.OrderBy(value => value, StringComparer.Ordinal),
            features = snapshot.Features.OrderBy(value => value, StringComparer.Ordinal),
            limits = snapshot.Limits.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        });
        return Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SigningKey), Encoding.UTF8.GetBytes(canonical)));
    }
}

public sealed class EntitlementGuard(IEntitlementVerifier? verifier = null) : IEntitlementGuard
{
    private readonly Dictionary<TenantId, EntitlementSnapshot> snapshots = [];
    private readonly object gate = new();
    public bool IsEntitled(TenantId tenantId, string moduleId) { lock (gate) return snapshots.TryGetValue(tenantId, out var snapshot) && verifier?.Verify(snapshot) == true && snapshot.Modules.Contains(moduleId, StringComparer.OrdinalIgnoreCase); }
    public void SetSnapshot(EntitlementSnapshot snapshot)
    {
        if (verifier?.Verify(snapshot) != true) throw new InvalidOperationException("entitlement.invalid_signature");
        lock (gate)
        {
            if (snapshots.TryGetValue(snapshot.TenantId, out var current))
            {
                if (snapshot.SnapshotVersion < current.SnapshotVersion) throw new InvalidOperationException("entitlement.stale_snapshot");
                if (snapshot.SnapshotVersion == current.SnapshotVersion && !string.Equals(snapshot.Signature, current.Signature, StringComparison.Ordinal))
                    throw new InvalidOperationException("entitlement.conflicting_snapshot");
            }
            snapshots[snapshot.TenantId] = snapshot;
        }
    }
}
public interface ICapabilityProvider { string Capability { get; } }
public interface ICapabilityResolver { T Resolve<T>(CapabilityContext context) where T : class; bool IsAvailable<T>(CapabilityContext context) where T : class; }
public sealed class CapabilityResolver(IEnumerable<ICapabilityProvider> providers) : ICapabilityResolver
{
    private readonly IReadOnlyList<ICapabilityProvider> providers = providers.ToArray();
    public T Resolve<T>(CapabilityContext context) where T : class
    {
        var provider = providers.OfType<T>().FirstOrDefault(candidate => candidate is IScopedCapabilityProvider scoped ? scoped.IsAvailable(context) : true);
        return provider ?? throw new InvalidOperationException("capability.unavailable");
    }
    public bool IsAvailable<T>(CapabilityContext context) where T : class => providers.OfType<T>().Any(candidate => candidate is not IScopedCapabilityProvider scoped || scoped.IsAvailable(context));
}

public interface IScopedCapabilityProvider
{
    bool IsAvailable(CapabilityContext context);
}
