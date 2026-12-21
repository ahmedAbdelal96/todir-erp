using Core.Entitlements;
using Core.Hosting;
using Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Core.Tests;

public sealed class PlatformSecurityConfigurationTests
{
    [Fact]
    public void StagingRejectsMissingEntitlementHmacKeyAtRegistration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ASPNETCORE_ENVIRONMENT"] = "Staging" })
            .Build();

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCore(configuration));

        Assert.Equal("platform.entitlement_hmac_key_invalid", error.Message);
    }

    [Theory]
    [InlineData(DevelopmentEntitlementSigning.SigningKey)]
    [InlineData("too-short")]
    [InlineData("ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")]
    public void StagingRejectsDevelopmentWeakAndInvalidHmacKeys(string key)
    {
        var configuration = Configuration("Staging", key);

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCore(configuration));

        Assert.Equal("platform.entitlement_hmac_key_invalid", error.Message);
    }

    [Fact]
    public void StagingAcceptsA32ByteHexHmacKey()
    {
        var rawKey = RandomNumberGenerator.GetBytes(32);
        var key = Convert.ToHexString(rawKey);
        var services = new ServiceCollection();

        services.AddCore(Configuration("Staging", key));
        using var provider = services.BuildServiceProvider();

        var issuedAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        var unsigned = new EntitlementSnapshot(
            new Shared.Primitives.Identifiers.TenantId(Guid.NewGuid()),
            1,
            issuedAt,
            issuedAt.AddHours(1),
            "current",
            new HashSet<string>(["ledger"], StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, long>(),
            string.Empty);
        var canonical = System.Text.Json.JsonSerializer.Serialize(new
        {
            tenant = unsigned.TenantId.Value,
            snapshot = unsigned.SnapshotVersion,
            issued = unsigned.IssuedAt,
            valid = unsigned.ValidUntil,
            modules = unsigned.Modules.OrderBy(value => value, StringComparer.Ordinal),
            features = unsigned.Features.OrderBy(value => value, StringComparer.Ordinal),
            limits = unsigned.Limits.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        });
        var signature = Convert.ToBase64String(HMACSHA256.HashData(rawKey, Encoding.UTF8.GetBytes(canonical)));
        var signed = unsigned with { Signature = signature };

        Assert.True(provider.GetRequiredService<IEntitlementVerifier>().Verify(signed));
    }

    private static IConfiguration Configuration(string environment, string key) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ASPNETCORE_ENVIRONMENT"] = environment,
            ["TODIR_ENTITLEMENT_HMAC_KEY"] = key
        })
        .Build();
}
