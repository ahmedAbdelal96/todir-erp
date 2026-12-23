using Core.ControlPlane;
using Npgsql;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Core.Tests;

public sealed class ControlPlaneProvisioningTests
{
    [Fact]
    public async Task UnavailableProvisioningFailsClosedForEveryOperation()
    {
        var provisioning = new UnavailableControlPlaneProvisioning();
        var request = new ControlPlaneProvisioningRequest("sample", "Sample", "sample.example.com", "Sample LLC", "EG", "EGP", "Africa/Cairo", "ar-EG", "MAIN", "Main", "Admin", "admin");

        await Assert.ThrowsAsync<ControlPlaneProvisioningException>(() => provisioning.CreateAsync(Guid.NewGuid(), "request-key-123", request));
        await Assert.ThrowsAsync<ControlPlaneProvisioningException>(() => provisioning.ExecuteAsync(Guid.NewGuid(), Guid.NewGuid(), request));
        await Assert.ThrowsAsync<ControlPlaneProvisioningException>(() => provisioning.LoadAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ControlPlaneProvisioningException>(() => provisioning.RetryAsync(Guid.NewGuid(), Guid.NewGuid()));
        await Assert.ThrowsAsync<ControlPlaneProvisioningException>(() => provisioning.ResetAdministratorCredentialAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task PublicInquiryRejectsInvalidPayloadBeforeDatabaseAccess()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1");
        var inquiries = new NpgsqlControlPlaneInquiryService(dataSource, TimeProvider.System);
        var request = new PublicControlPlaneInquiryRequest("Person", null, null, "12345abc", "Contact", null);

        var error = await Assert.ThrowsAsync<ControlPlaneInquiryException>(() => inquiries.SubmitPublicAsync("valid-key-123", request));

        Assert.Equal("public.inquiry.phone_invalid", error.Code);
    }

    [Fact]
    public async Task PublicInquiryRequiresAContactMethodBeforeDatabaseAccess()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1");
        var inquiries = new NpgsqlControlPlaneInquiryService(dataSource, TimeProvider.System);
        var request = new PublicControlPlaneInquiryRequest("Person", null, null, null, "Demo", null);

        var error = await Assert.ThrowsAsync<ControlPlaneInquiryException>(() => inquiries.SubmitPublicAsync("valid-key-123", request));

        Assert.Equal("public.inquiry.request_invalid", error.Code);
    }

    [Fact]
    public async Task CustomerServiceRejectsInvalidLifecycleAndPagingBeforeDatabaseAccess()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1");
        var customers = new NpgsqlControlPlaneCustomerService(dataSource, TimeProvider.System);

        var stageError = await Assert.ThrowsAsync<ControlPlaneInquiryException>(() => customers.ChangeStageAsync(Guid.NewGuid(), Guid.NewGuid(), 1, "Unknown", null));
        var pageError = await Assert.ThrowsAsync<ControlPlaneInquiryException>(() => customers.ListAsync(null, null, null, null, 1, 101));

        Assert.Equal("control_plane.stage_invalid", stageError.Code);
        Assert.Equal("platform.pagination_invalid", pageError.Code);
    }

    [Fact]
    public async Task CommercialAndCollectionRulesRejectInvalidWritesBeforeDatabaseAccess()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1");
        var commercial = new NpgsqlControlPlaneCommercialService(dataSource, TimeProvider.System, new ConfigurationBuilder().Build());
        var collections = new NpgsqlControlPlaneCollections(dataSource, TimeProvider.System);

        var planError = await Assert.ThrowsAsync<ControlPlaneCommercialException>(() => commercial.SavePlanAsync(Guid.Empty, null, new("?bad", "Bad", "Public", true, 0m, "EGP", "Month", 1, [new("Module", "sales")], 0)));
        var planFilterError = await Assert.ThrowsAsync<ControlPlaneCommercialException>(() => commercial.ListAdminPlansAsync(null, "InvalidVisibility", null, null, 1, 20));
        var trialError = await Assert.ThrowsAsync<ControlPlaneCommercialException>(() => commercial.IssueTrialAsync(Guid.Empty, new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(-1), null, "trial-key-123")));
        var scheduleError = await Assert.ThrowsAsync<ControlPlaneCollectionException>(() => collections.CreateScheduleAsync(Guid.Empty, Guid.NewGuid(), [new(DateTimeOffset.UtcNow, 10m)]));
        var receiptError = await Assert.ThrowsAsync<ControlPlaneCollectionException>(() => collections.RecordReceiptAsync(Guid.Empty, Guid.NewGuid(), new(0m, "EGP", DateTimeOffset.UtcNow, "Cash", null, null, [], "receipt-key-123")));

        Assert.Equal("control_plane.plan_request_invalid", planError.Code);
        Assert.Equal("control_plane.plan_filter_invalid", planFilterError.Code);
        Assert.Equal("control_plane.contract_request_invalid", trialError.Code);
        Assert.Equal("control_plane.installment_schedule_invalid", scheduleError.Code);
        Assert.Equal("control_plane.receipt_invalid", receiptError.Code);
    }
}
