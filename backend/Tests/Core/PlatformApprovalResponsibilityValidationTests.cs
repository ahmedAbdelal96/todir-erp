using Core.Services;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Core.Tests;

public sealed class PlatformApprovalResponsibilityValidationTests
{
    [Theory]
    [InlineData("Individual", 0)]
    [InlineData("Individual", 2)]
    [InlineData("Pool", 0)]
    [InlineData("Other", 1)]
    public async Task InvalidAssignmentShapeFailsBeforeDatabaseAccess(string mode, int memberCount)
    {
        await using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1");
        var capability = new NpgsqlPlatformApprovalResponsibilityCapability(source, TimeProvider.System);
        var request = new SaveApprovalResponsibilityRequest(mode, Enumerable.Range(0, memberCount).Select(_ => Guid.CreateVersion7()).ToArray(),
            DateTimeOffset.UtcNow, null, null, "Test assignment");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => capability.SaveAsync(
            new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            "purchasing", "purchase_requisition", request));

        Assert.Equal("platform.approval_responsibility_request_invalid", exception.Message);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1, 0)]
    [InlineData(1, 51)]
    [InlineData(int.MaxValue, 50)]
    public async Task InvalidOrUnboundedCandidatePageFailsBeforeDatabaseAccess(int page, int pageSize)
    {
        await using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1");
        var capability = new NpgsqlPlatformApprovalResponsibilityCapability(source, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => capability.GetCandidatesAsync(
            new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), "purchasing", "purchase_requisition",
            null, page, pageSize));

        Assert.Equal("platform.approval_responsibility_paging_invalid", exception.Message);
    }
}
