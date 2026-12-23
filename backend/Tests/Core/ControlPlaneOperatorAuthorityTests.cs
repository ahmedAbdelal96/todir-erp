using Core.ControlPlane;
using Xunit;

namespace Core.Tests;

public sealed class ControlPlaneOperatorAuthorityTests
{
    [Fact]
    public async Task UnavailableAuthorityDeniesAllOperatorAccess()
    {
        var authority = new UnavailableControlPlaneOperatorAuthority();

        Assert.Empty(await authority.LoadPermissionsAsync(Guid.NewGuid()));
        Assert.False(await authority.IsAuthorizedAsync(Guid.NewGuid(), "control_plane.customer.read"));
    }

    [Fact]
    public async Task UnavailableAuthorityDeniesEmptyIdentityAndPermission()
    {
        var authority = new UnavailableControlPlaneOperatorAuthority();

        Assert.Empty(await authority.LoadPermissionsAsync(Guid.Empty));
        Assert.False(await authority.IsAuthorizedAsync(Guid.Empty, "control_plane.customer.read"));
        Assert.False(await authority.IsAuthorizedAsync(Guid.NewGuid(), " "));
    }
}
