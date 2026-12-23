using Core.ControlPlane;
using Xunit;

namespace Core.Tests;

public sealed class ControlPlaneTenantAccessPolicyTests
{
    [Fact]
    public async Task MissingCommercialPersistenceAuthorityFailsClosed()
    {
        var policy = new NoControlPlaneTenantAccessPolicy();

        Assert.False(await policy.IsRequestAllowedAsync(Guid.NewGuid(), Guid.NewGuid(), false));
        Assert.False(await policy.IsRequestAllowedAsync(Guid.NewGuid(), Guid.NewGuid(), true));
    }

    [Fact]
    public void LegacyTenantWithoutCommercialRecordKeepsCurrentAccess()
    {
        Assert.True(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(false, false, false, false, false));
    }

    [Fact]
    public void CurrentPaidTrialOrScheduledRenewalTermAllowsOrdinaryUsers()
    {
        Assert.True(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(true, true, false, false, false));
    }

    [Fact]
    public void ExpiredTenantDeniesOrdinaryUsersAndUnmarkedEndpoints()
    {
        Assert.False(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(true, false, false, false, true));
        Assert.False(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(true, false, false, true, false));
    }

    [Fact]
    public void ExpiredTenantAllowsOnlyDesignatedAdministratorOnLimitedEndpoint()
    {
        Assert.True(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(true, false, false, true, true));
    }

    [Fact]
    public void ManualBlockDeniesEveryoneRegardlessOfTermOrAdministrator()
    {
        Assert.False(NpgsqlControlPlaneTenantAccessPolicy.Evaluate(false, true, true, true, true));
    }
}
