using System.Security.Cryptography;
using System.Text;
using Core.Services;
using Microsoft.Extensions.Configuration;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Core.Tests;

public sealed class PlatformProtectedValueResolverTests
{
    [Fact]
    public async Task ProtectedValueIsBoundToTenantAndLegalEntity()
    {
        var tenantId = new TenantId(Guid.NewGuid());
        var otherTenantId = new TenantId(Guid.NewGuid());
        var legalEntityId = new LegalEntityId(Guid.NewGuid());
        var otherLegalEntityId = new LegalEntityId(Guid.NewGuid());
        const string reference = "platform-secret://opaque-reference";
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"Platform:ProtectedValues:{tenantId.Value:D}:{legalEntityId.Value:D}:{digest}"] = "scoped-test-secret"
            })
            .Build();
        var resolver = new PlatformProtectedValueResolver(configuration);

        Assert.Equal("scoped-test-secret", await resolver.ResolveAsync(tenantId, legalEntityId, reference));
        Assert.Null(await resolver.ResolveAsync(otherTenantId, legalEntityId, reference));
        Assert.Null(await resolver.ResolveAsync(tenantId, otherLegalEntityId, reference));
    }

    [Fact]
    public async Task ProtectedValueResolverRejectsMissingScopeAndUnprotectedReference()
    {
        var resolver = new PlatformProtectedValueResolver(new ConfigurationBuilder().Build());
        var tenantId = new TenantId(Guid.NewGuid());
        var legalEntityId = new LegalEntityId(Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync(default, legalEntityId, "platform-secret://ref").AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync(tenantId, default, "platform-secret://ref").AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync(tenantId, legalEntityId, "plain-text-key").AsTask());
    }
}
