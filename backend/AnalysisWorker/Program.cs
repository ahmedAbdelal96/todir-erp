using Core.Hosting;
using Microsoft.AspNetCore.Builder;
using Modules.Analysis;
using Modules.Directory;
using Modules.FinanceBase;
using Modules.Ledger;
using Modules.Subledger;
using Shared.BuildingBlocks.Observability;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddRepositoryConfiguration(builder.Environment.ContentRootPath, builder.Environment.EnvironmentName);
builder.Services.AddObservability("AnalysisWorker", builder.Environment.EnvironmentName);
builder.WebHost.UseUrls(builder.Configuration["TODIR_ANALYSIS_WORKER_HEALTH_URL"] ?? "http://127.0.0.1:5092");
builder.Services.AddRouting();
builder.Services.AddCore(builder.Configuration);
builder.Services.AddDirectoryModule();
builder.Services.AddFinanceBaseModule();
builder.Services.AddLedgerModule();
builder.Services.AddSubledgerModule();
builder.Services.AddAnalysisModule();
builder.Services.AddHostedService<AnalysisBackgroundWorker>();

var app = builder.Build();
var connectionString = builder.Configuration.GetRuntimeConnectionString() ?? throw new InvalidOperationException("analysis.database_connection_required");
await AnalysisWorkerDatabaseReadiness.WaitForSchemaAsync(connectionString, CancellationToken.None);
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (IServiceProvider services, CancellationToken ct) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    if (!configuration.GetValue("TODIR_ANALYSIS_WORKER_ENABLED", true)) return Results.StatusCode(503);
    var dataSource = services.GetService<NpgsqlDataSource>();
    return dataSource is not null && await AnalysisWorkerDatabaseReadiness.IsReadyAsync(dataSource, ct) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503);
});
await app.RunAsync();
