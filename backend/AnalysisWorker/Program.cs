using Core.Hosting;
using Microsoft.AspNetCore.Builder;
using Modules.Analysis;
using Modules.Directory;
using Modules.FinanceBase;
using Modules.Subledger;
using Shared.BuildingBlocks.Observability;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddRepositoryConfiguration(builder.Environment.ContentRootPath, builder.Environment.EnvironmentName);
builder.Services.AddObservability("AnalysisWorker", builder.Environment.EnvironmentName);
builder.WebHost.UseUrls(builder.Configuration["TODIR_ANALYSIS_WORKER_HEALTH_URL"] ?? "http://127.0.0.1:5092");
builder.Services.AddRouting();
builder.Services.AddCore(builder.Configuration);
builder.Services.AddDirectoryModule();
builder.Services.AddFinanceBaseModule();
builder.Services.AddSubledgerModule();
builder.Services.AddAnalysisModule();
builder.Services.AddHostedService<AnalysisBackgroundWorker>();

var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", (IServiceProvider services) => services.GetService<Npgsql.NpgsqlDataSource>() is null ? Results.StatusCode(503) : Results.Ok(new { status = "ready" }));
await app.RunAsync();
