using Core.Services;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Core.Tests;

public sealed class PlatformApprovalOwnerRegistryTests
{
    [Theory]
    [InlineData("planning", "submission_unit", "planning.versions.approve")]
    [InlineData("planning", "budget_override", "planning.budget_control.override.approve")]
    [InlineData("purchasing", "purchase_requisition", "purchasing.request.approve")]
    [InlineData("expenses", "expense", "expenses.approve")]
    [InlineData("expenses", "expense_policy_exception", "expenses.approve")]
    [InlineData("expenses", "business_advance_write_off", "expenses.approve")]
    [InlineData("fixed-assets", "asset-impairment", "assets.impair")]
    [InlineData("fixed-assets", "asset-revaluation", "assets.revalue")]
    public void RegisteredOwnerEntityPairResolvesToItsOwnerPermission(string owner, string entityType, string permission) =>
        Assert.Equal(permission, NpgsqlPlatformApprovalCapability.EnsureSupportedOwner(owner, entityType));

    [Theory]
    [InlineData("unknown", "expense")]
    [InlineData("planning", "unregistered_entity")]
    [InlineData("purchasing", "purchase_order")]
    [InlineData("expenses", "unknown_entity")]
    [InlineData("fixed-assets", "unknown_entity")]
    public async Task UnsupportedOwnerPairFailsBeforeDatabaseMutation(string owner, string entityType)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1");
        var capability = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => capability.RequestAsync(
            new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            owner, entityType, Guid.CreateVersion7(), 1, null, "reason"));

        Assert.Equal("platform.approval_owner_unsupported", exception.Message);
    }
}
