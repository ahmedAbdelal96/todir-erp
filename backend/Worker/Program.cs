using Core.Hosting;
using Core.Scheduling;
using Modules.Sample;
using MassTransit;
using Worker;
using Modules.Catalog;
using Modules.Directory;
using Modules.FinanceBase;
using Modules.Pricing;
using Modules.Payments;
using Modules.Banking;
using Modules.Ledger;
using Modules.Subledger;
using Modules.Inventory;
using Modules.Sales;
using Modules.Purchasing;
using Modules.Accounting.Controllers;
using Modules.Construction;
using Modules.RealEstateDevelopment;
using Modules.Planning;
using Modules.Analysis;
using Modules.Invoicing.Controllers;
using Modules.Tax;
using Modules.Hr;
using Modules.Payroll;
using Modules.CRM;
using Modules.Expenses;
using Modules.POS;
using Modules.Projects;
using Modules.Manufacturing;
using Modules.FixedAssets;
using Modules.Support;
using Modules.Compliance.Controllers;
using Modules.Service;
using Modules.Quality;
using Modules.FixedAssets.Controllers;
using Quartz;
using Shared.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Net;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddRepositoryConfiguration(builder.Environment.ContentRootPath, builder.Environment.EnvironmentName);
builder.Services.AddObservability(builder.Environment.ApplicationName, builder.Environment.EnvironmentName);
var metricsEnabled = builder.Configuration.GetValue<bool>("TODIR_WORKER_METRICS_ENABLED");
builder.WebHost.UseUrls(metricsEnabled
    ? builder.Configuration["TODIR_WORKER_METRICS_URL"] ?? "http://127.0.0.1:5081"
    : "http://127.0.0.1:0");
var connectionString = builder.Configuration.GetRuntimeConnectionString();
if (!string.IsNullOrWhiteSpace(connectionString))
    await DatabaseReadiness.WaitForPlatformSchemaAsync(connectionString, CancellationToken.None);

builder.Services.AddRouting();
builder.Services.AddCore(builder.Configuration, bus =>
{
    SampleModuleExtensions.ConfigureSampleMessaging(bus);
    PosModuleExtensions.ConfigurePosMessaging(bus);
    bus.AddConsumer<CatalogProjectionConsumer, CatalogProjectionConsumerDefinition>();
    bus.AddConsumer<CatalogImportConsumer, CatalogImportConsumerDefinition>();
    bus.AddConsumer<PaymentProviderOperationConsumer, PaymentProviderOperationConsumerDefinition>();
    bus.AddConsumer<BankingExternalFeedConsumer, BankingExternalFeedConsumerDefinition>();
    bus.AddConsumer<BankingPosSettlementConsumer, BankingPosSettlementConsumerDefinition>();
    bus.AddConsumer<BankingProviderSettlementConsumer, BankingProviderSettlementConsumerDefinition>();
    bus.AddConsumer<BankingOriginatedEventConsumer, BankingOriginatedEventConsumerDefinition>();
    bus.AddConsumer<HrMembershipDeactivationConsumer, HrMembershipDeactivationConsumerDefinition>();
    bus.AddConsumer<PayrollLedgerPostingConsumer, PayrollLedgerPostingConsumerDefinition>();
    bus.AddConsumer<PayrollPaymentRequestedConsumer, PayrollPaymentRequestedConsumerDefinition>();
    bus.AddConsumer<PayrollPaymentReconciliationConsumer, PayrollPaymentReconciliationConsumerDefinition>();
    bus.AddConsumer<CrmExternalEventConsumer, CrmExternalEventConsumerDefinition>();
    bus.AddConsumer<ExpensesOcrConsumer, ExpensesOcrConsumerDefinition>();
    bus.AddConsumer<ExpensesNotificationConsumer, ExpensesNotificationConsumerDefinition>();
    bus.AddConsumer<PurchasingApprovalNotificationConsumer, PurchasingApprovalNotificationConsumerDefinition>();
    bus.AddConsumer<SupportCaseAssignmentNotificationConsumer, SupportCaseAssignmentNotificationConsumerDefinition>();
    bus.AddConsumer<ProjectsNotificationConsumer, ProjectsNotificationConsumerDefinition>();
    bus.AddConsumer<ProjectsSourceEventConsumer, ProjectsSourceEventConsumerDefinition>();
    bus.AddConsumer<ProjectCapitalHandoffConsumer, ProjectCapitalHandoffConsumerDefinition>();
    bus.AddConsumer<ManufacturingIntegrationConsumer, ManufacturingIntegrationConsumerDefinition>();
    bus.AddConsumer<QualityIntegrationConsumer, QualityIntegrationConsumerDefinition>();
    bus.AddConsumer<CacheInvalidationConsumer, CacheInvalidationConsumerDefinition>();
    bus.AddConsumer<SupportCommunicationInboundConsumer, SupportCommunicationInboundConsumerDefinition>();
    bus.AddConsumer<InvoiceComplianceConsumer, InvoiceComplianceConsumerDefinition>();
    bus.AddConsumer<CommunicationOutboundConsumer, CommunicationOutboundConsumerDefinition>();
});
builder.Services.AddSampleModule();
builder.Services.AddCatalogModule();
builder.Services.AddDirectoryModule();
builder.Services.AddFinanceBaseModule();
builder.Services.AddPricingModule();
builder.Services.AddLedgerModule();
builder.Services.AddSubledgerModule();
builder.Services.AddPaymentsModule();
builder.Services.AddBankingModule();
builder.Services.AddInventoryModule();
builder.Services.AddInvoicingModule();
builder.Services.AddComplianceModule(builder.Configuration);
builder.Services.AddSalesModule();
builder.Services.AddPurchasingModule();
builder.Services.AddAccountingModule();
builder.Services.AddConstructionModule();
builder.Services.AddRealEstateDevelopmentModule();
builder.Services.AddPlanningModule();
builder.Services.AddAnalysisModule();
builder.Services.AddTaxModule();
builder.Services.AddHrModule();
builder.Services.AddPayrollModule();
builder.Services.AddCrmModule();
builder.Services.AddExpensesModule();
builder.Services.AddPosModule();
builder.Services.AddProjectsModule();
builder.Services.AddManufacturingModule();
builder.Services.AddQualityModule();
builder.Services.AddFixedAssetsModule();
builder.Services.AddServiceModule();
builder.Services.AddSupportModule();
builder.Services.AddScheduling(builder.Configuration, options =>
{
    options.AddJob<ControlPlaneExpiryJob>(job => job
        .WithIdentity(ControlPlaneExpiryJob.Key)
        .StoreDurably()
        .RequestRecovery());
    options.AddTrigger(trigger => trigger
        .ForJob(ControlPlaneExpiryJob.Key)
        .WithIdentity(ControlPlaneExpiryJob.Trigger)
        .WithCronSchedule("0 0/5 * * * ?", schedule => schedule
            .InTimeZone(TimeZoneInfo.Utc)
            .WithMisfireHandlingInstructionFireAndProceed()));
    options.AddJob<ControlPlaneTenantExportJob>(job => job
        .WithIdentity(ControlPlaneTenantExportJob.Key)
        .StoreDurably()
        .RequestRecovery());
    options.AddTrigger(trigger => trigger
        .ForJob(ControlPlaneTenantExportJob.Key)
        .WithIdentity(ControlPlaneTenantExportJob.Trigger)
        .WithCronSchedule("0/30 * * * * ?", schedule => schedule
            .InTimeZone(TimeZoneInfo.Utc)
            .WithMisfireHandlingInstructionFireAndProceed()));
    options.AddJob<ControlPlaneOffboardingRecoveryJob>(job => job
        .WithIdentity(ControlPlaneOffboardingRecoveryJob.Key)
        .StoreDurably()
        .RequestRecovery());
    options.AddTrigger(trigger => trigger
        .ForJob(ControlPlaneOffboardingRecoveryJob.Key)
        .WithIdentity(ControlPlaneOffboardingRecoveryJob.Trigger)
        .WithCronSchedule("0/30 * * * * ?", schedule => schedule
            .InTimeZone(TimeZoneInfo.Utc)
            .WithMisfireHandlingInstructionFireAndProceed()));
    options.AddJob<HrExpiryReminderJob>(job => job
        .WithIdentity(HrExpiryReminderJob.Key)
        .StoreDurably()
        .RequestRecovery());
    options.AddTrigger(trigger => trigger
        .ForJob(HrExpiryReminderJob.Key)
        .WithIdentity(HrExpiryReminderJob.Trigger)
        .WithCronSchedule("0 0 2 * * ?", schedule => schedule
            .InTimeZone(TimeZoneInfo.Utc)
            .WithMisfireHandlingInstructionFireAndProceed()));
    options.AddJob<ExpensesReminderJob>(job => job
        .WithIdentity(ExpensesReminderJob.Key)
        .StoreDurably()
        .RequestRecovery());
    options.AddTrigger(trigger => trigger
        .ForJob(ExpensesReminderJob.Key)
        .WithIdentity(ExpensesReminderJob.Trigger)
        .WithCronSchedule("0 */15 * * * ?", schedule => schedule
            .InTimeZone(TimeZoneInfo.Utc)
            .WithMisfireHandlingInstructionFireAndProceed()));
});
builder.Services.AddHostedService<OutboxDispatchWorker>();
builder.Services.AddHostedService<FinanceBaseRateSyncWorker>();
builder.Services.AddHostedService<PricingScheduledActivationWorker>();
builder.Services.AddHostedService<InventoryReservationExpiryWorker>();
builder.Services.AddHostedService<ServiceMaintenanceWorker>();
builder.Services.AddHostedService<SupportSlaMonitorWorker>();
WorkerMetrics.MarkCycleStarted();
var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", () => WorkerMetrics.IsReady()
    ? Results.Ok(new { status = "ready" })
    : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
if (metricsEnabled)
{
    app.Use(async (context, next) =>
    {
        if (!context.Request.Path.Equals("/internal/metrics", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var configuredToken = builder.Configuration["TODIR_METRICS_TOKEN"];
        var suppliedToken = context.Request.Headers.Authorization.ToString();
        var authorized = !string.IsNullOrWhiteSpace(configuredToken)
            ? CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes($"Bearer {configuredToken}"),
                Encoding.UTF8.GetBytes(suppliedToken))
            : context.Connection.RemoteIpAddress is not null && IPAddress.IsLoopback(context.Connection.RemoteIpAddress);
        if (!authorized)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    });
    app.MapPrometheusScrapingEndpoint("/internal/metrics");
}
await app.RunAsync();
