using System.Text.Json;
using Core.Authorization;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Modules.Inventory.Services;
using Shared.Primitives.Identifiers;
using System.Text;
using Xunit;

namespace Modules.Inventory.Tests;

public sealed class InventoryClosureTests
{
    [Fact]
    public void OptionalExpectedConversionSnapshotPreservesLegacyIdempotencyPayloadShape()
    {
        var request = new ConfirmStockMovementRequest(Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            Guid.CreateVersion7(), 2m, new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11),
            "stable-key", "manufacturing", Guid.CreateVersion7());

        var legacyJson = JsonSerializer.Serialize(request);
        var snapshotJson = JsonSerializer.Serialize(request with { ExpectedConversionFactorSnapshot = 1.25m });

        Assert.DoesNotContain("ExpectedConversionFactorSnapshot", legacyJson, StringComparison.Ordinal);
        Assert.Contains("\"ExpectedConversionFactorSnapshot\":1.25", snapshotJson, StringComparison.Ordinal);
    }

    [Fact]
    public void ApprovalModesHaveExplicitPostingStates()
    {
        Assert.Equal("DirectConfirm", AdjustmentApprovalMode.DirectConfirm.ToString());
        Assert.Equal("ApprovalRequired", AdjustmentApprovalMode.ApprovalRequired.ToString());
        Assert.Equal("PendingApproval", AdjustmentRequestStatus.PendingApproval.ToString());
        Assert.Equal("Posted", AdjustmentRequestStatus.Posted.ToString());
    }

    [Fact]
    public void BranchScopedInventoryPermissionCannotCrossWarehouseBranch()
    {
        var tenant = TenantId.New();
        var entity = new LegalEntityId(Guid.CreateVersion7());
        var permittedBranch = new BranchId(Guid.CreateVersion7());
        var otherBranch = new BranchId(Guid.CreateVersion7());
        var roleId = Guid.CreateVersion7();
        var membershipId = Guid.CreateVersion7();
        var subject = new AuthorizationSubject(tenant, membershipId,
            [new MembershipRoleAssignment(tenant, membershipId, roleId, PermissionScope.ForBranch(tenant, entity, permittedBranch))],
            [new Role(roleId, tenant, "warehouse-operator", "Warehouse operator", false, true, 1)],
            [new RolePermissionEntry(tenant, roleId, "inventory.receipt.confirm")], 1);
        var authorizer = new PermissionAuthorizer();

        Assert.True(authorizer.Authorize(subject, "inventory.receipt.confirm", PermissionScope.ForBranch(tenant, entity, permittedBranch)));
        Assert.False(authorizer.Authorize(subject, "inventory.receipt.confirm", PermissionScope.ForBranch(tenant, entity, otherBranch)));
        Assert.False(authorizer.Authorize(subject, "inventory.receipt.confirm", PermissionScope.ForLegalEntity(tenant, entity)));
    }

    [Fact]
    public void InventoryExportCsvQuotesFieldsAndNeutralizesSpreadsheetFormulas()
    {
        var csv = Encoding.UTF8.GetString(InventoryService.SerializeCsvForTesting("name,quantity,variance", [["A, \"quoted\" item", "=1+1", "-12.50"]]));

        Assert.Equal("name,quantity,variance\r\n\"A, \"\"quoted\"\" item\",\"'=1+1\",\"-12.50\"\r\n", csv);
    }

    [Fact]
    public void InventoryExportCsvPreservesAllRowsAcrossSmallPageSizedPopulations()
    {
        var rows = Enumerable.Range(1, 30).Select(index => new[] { index.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToArray();

        var csv = Encoding.UTF8.GetString(InventoryService.SerializeCsvForTesting("value", rows));

        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(31, lines.Length);
        Assert.Equal("\"30\"", lines[^1]);
    }

    [Fact]
    public void InventoryExportPermissionsRemainBranchBoundAndValuationRequiresCostRead()
    {
        var tenant = TenantId.New();
        var entity = new LegalEntityId(Guid.CreateVersion7());
        var branch = new BranchId(Guid.CreateVersion7());
        var roleId = Guid.CreateVersion7();
        var membershipId = Guid.CreateVersion7();
        var subject = new AuthorizationSubject(tenant, membershipId,
            [new MembershipRoleAssignment(tenant, membershipId, roleId, PermissionScope.ForBranch(tenant, entity, branch))],
            [new Role(roleId, tenant, "inventory-export-reader", "Inventory export reader", false, true, 1)],
            [new RolePermissionEntry(tenant, roleId, "inventory.stock.read"), new RolePermissionEntry(tenant, roleId, "inventory.history.read"), new RolePermissionEntry(tenant, roleId, "inventory.valuation.read")], 1);
        var authorizer = new PermissionAuthorizer();

        Assert.True(authorizer.Authorize(subject, "inventory.stock.read", PermissionScope.ForBranch(tenant, entity, branch)));
        Assert.False(authorizer.Authorize(subject, "inventory.stock.read", PermissionScope.ForBranch(tenant, entity, new BranchId(Guid.CreateVersion7()))));
        Assert.True(authorizer.Authorize(subject, "inventory.valuation.read", PermissionScope.ForBranch(tenant, entity, branch)));
        Assert.False(authorizer.Authorize(subject, "inventory.cost.read", PermissionScope.ForBranch(tenant, entity, branch)));

        var costReader = subject with { Permissions = [.. subject.Permissions, new RolePermissionEntry(tenant, roleId, "inventory.cost.read")] };
        Assert.True(authorizer.Authorize(costReader, "inventory.valuation.read", PermissionScope.ForBranch(tenant, entity, branch))
            && authorizer.Authorize(costReader, "inventory.cost.read", PermissionScope.ForBranch(tenant, entity, branch)));
    }
}
