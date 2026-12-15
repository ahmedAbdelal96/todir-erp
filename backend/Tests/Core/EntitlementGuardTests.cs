using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Entitlements;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelCoreTests;

public sealed class EntitlementGuardTests
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("entitlement-test-key");
    private static readonly IEntitlementVerifier Verifier = new HmacEntitlementVerifier(new Dictionary<string, byte[]> { ["test"] = Key });

    [Fact]
    public void NewerRevocationCannotBeUndoneByAnOlderSnapshot()
    {
        var tenantId = TenantId.New();
        var guard = new EntitlementGuard(Verifier);
        guard.SetSnapshot(CreateSnapshot(tenantId, 1, ["sales"]));
        Assert.True(guard.IsEntitled(tenantId, "sales"));

        guard.SetSnapshot(CreateSnapshot(tenantId, 2, []));

        Assert.False(guard.IsEntitled(tenantId, "sales"));
        Assert.Throws<InvalidOperationException>(() => guard.SetSnapshot(CreateSnapshot(tenantId, 1, ["sales"])));
        Assert.False(guard.IsEntitled(tenantId, "sales"));
    }

    [Fact]
    public void MissingVerifierAndInvalidSignatureFailClosed()
    {
        var snapshot = CreateSnapshot(TenantId.New(), 1, ["sales"]);
        Assert.Throws<InvalidOperationException>(() => new EntitlementGuard().SetSnapshot(snapshot));

        var guard = new EntitlementGuard(Verifier);
        Assert.Throws<InvalidOperationException>(() => guard.SetSnapshot(snapshot with { Signature = "invalid" }));
        Assert.False(guard.IsEntitled(snapshot.TenantId, "sales"));
    }

    [Fact]
    public void ConflictingSnapshotsCannotReuseARevision()
    {
        var tenantId = TenantId.New();
        var guard = new EntitlementGuard(Verifier);
        guard.SetSnapshot(CreateSnapshot(tenantId, 4, ["sales"]));

        Assert.Throws<InvalidOperationException>(() => guard.SetSnapshot(CreateSnapshot(tenantId, 4, ["purchasing"])));
        Assert.True(guard.IsEntitled(tenantId, "sales"));
        Assert.False(guard.IsEntitled(tenantId, "purchasing"));
    }

    [Fact]
    public void DevelopmentSeedEntitlementUsesAValidDevelopmentOnlySignature()
    {
        var issuedAt = new DateTimeOffset(DateTimeOffset.UtcNow.Ticks - DateTimeOffset.UtcNow.Ticks % 10, TimeSpan.Zero);
        var snapshot = new EntitlementSnapshot(TenantId.New(), 1, issuedAt, issuedAt.AddYears(100), "current",
            new HashSet<string>(["analysis", "inventory"], StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, long>(StringComparer.Ordinal), string.Empty);
        var signed = snapshot with { Signature = DevelopmentEntitlementSigning.Sign(snapshot) };
        Assert.True(new HmacEntitlementVerifier(new Dictionary<string, byte[]> { ["current"] = Encoding.UTF8.GetBytes(DevelopmentEntitlementSigning.SigningKey) }).Verify(signed));
        Assert.False(new HmacEntitlementVerifier(new Dictionary<string, byte[]>()).Verify(signed));
    }

    private static EntitlementSnapshot CreateSnapshot(TenantId tenantId, long version, string[] modules)
    {
        var issuedAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        var validUntil = issuedAt.AddHours(1);
        var snapshot = new EntitlementSnapshot(tenantId, version, issuedAt, validUntil, "test", modules.ToHashSet(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, long>(StringComparer.Ordinal), string.Empty);
        return snapshot with { Signature = Sign(snapshot) };
    }

    private static string Sign(EntitlementSnapshot snapshot)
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
        return Convert.ToBase64String(HMACSHA256.HashData(Key, Encoding.UTF8.GetBytes(canonical)));
    }
}
