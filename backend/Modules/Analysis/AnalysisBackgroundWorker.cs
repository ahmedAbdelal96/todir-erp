using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class AnalysisBackgroundWorker(AnalysisRepository repository, CollectionsHygieneAnalyzer analyzer, ILogger<AnalysisBackgroundWorker> logger, IConfiguration configuration) : BackgroundService
{
    private readonly string workerId = $"analysis-{Environment.MachineName}-{Guid.CreateVersion7():N}";
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = configuration.GetValue("TODIR_ANALYSIS_WORKER_ENABLED", true);
        if (!enabled) { AnalysisWorkerLog.Disabled(logger); return; }
        var interval = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_POLL_SECONDS", 2), 1, 60));
        var lease = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_LEASE_SECONDS", 120), 30, 900));
        using var gate = new SemaphoreSlim(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_MAX_CONCURRENCY", 1), 1, 4));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await gate.WaitAsync(0, stoppingToken))
                {
                    var claim = await repository.ClaimNextJobAsync(workerId, lease, stoppingToken);
                    if (claim is null) gate.Release(); else _ = ProcessAsync(claim, gate, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { AnalysisWorkerLog.ClaimFailed(logger, exception); }
            await Task.Delay(interval, stoppingToken);
        }
    }

    private async Task ProcessAsync(AnalysisJobClaim claim, SemaphoreSlim gate, CancellationToken ct)
    {
        try
        {
            if (await repository.IsCancelRequestedAsync(claim, ct)) { await repository.MarkCancelledAsync(claim, ct); return; }
            var request = await repository.LoadRequestAsync(new TenantId(claim.TenantId), claim.RunId, ct) ?? throw new AnalysisException("analysis.request_missing", "The analysis request could not be loaded.");
            var work = await analyzer.AnalyzeAsync(new TenantId(claim.TenantId), claim, request, ct);
            if (await repository.IsCancelRequestedAsync(claim, ct)) { await repository.MarkCancelledAsync(claim, ct); return; }
            await repository.SaveWorkAsync(new TenantId(claim.TenantId), claim, work, work.Result.SourceWatermark, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception exception)
        {
            AnalysisWorkerLog.JobFailed(logger, exception, claim.JobId);
            try { await repository.MarkFailedAsync(new TenantId(claim.TenantId), claim, "analysis.processing_failed", exception.Message, retryable: false, CancellationToken.None); } catch (Exception saveException) { AnalysisWorkerLog.FailurePersist(logger, saveException); }
        }
        finally { gate.Release(); }
    }
}
