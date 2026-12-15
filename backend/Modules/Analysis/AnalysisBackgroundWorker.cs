using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System.Net.Sockets;
using System.Collections.Concurrent;
using Core.Modules;
using Core.Authorization;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

public sealed class AnalysisWorkerRuntimeState
{
    private int started;
    private int enabled;
    private int stopping;
    private long lastHeartbeatUtcTicks;

    public bool IsReady
    {
        get
        {
            if (Volatile.Read(ref started) != 1 || Volatile.Read(ref enabled) != 1 || Volatile.Read(ref stopping) == 1) return false;
            var ticks = Volatile.Read(ref lastHeartbeatUtcTicks);
            return ticks != 0 && DateTime.UtcNow.Ticks - ticks <= TimeSpan.FromMinutes(3).Ticks;
        }
    }

    internal void Started(bool isEnabled)
    {
        Volatile.Write(ref enabled, isEnabled ? 1 : 0);
        Volatile.Write(ref stopping, 0);
        Volatile.Write(ref lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
        Volatile.Write(ref started, 1);
    }

    internal void Heartbeat() => Volatile.Write(ref lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
    internal void Stopping() => Volatile.Write(ref stopping, 1);
}

public sealed class AnalysisBackgroundWorker(AnalysisRepository repository, AnalysisDefinitionRegistry definitions, IModuleLifecycleEnforcer lifecycle, ILogger<AnalysisBackgroundWorker> logger, IConfiguration configuration, AnalysisWorkerRuntimeState runtimeState, IAuthorizationSubjectStore authorizationSubjects, IPermissionAuthorizer permissionAuthorizer) : BackgroundService
{
    private readonly string workerId = $"analysis-{Environment.MachineName}-{Guid.CreateVersion7():N}";
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = configuration.GetValue("TODIR_ANALYSIS_WORKER_ENABLED", true);
        runtimeState.Started(enabled);
        if (!enabled) { AnalysisWorkerLog.Disabled(logger); return; }
        var interval = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_POLL_SECONDS", 2), 1, 60));
        var lease = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_LEASE_SECONDS", 120), 30, 900));
        using var gate = new SemaphoreSlim(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_MAX_CONCURRENCY", 1), 1, 4));
        var running = new ConcurrentDictionary<Guid, Task>();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                runtimeState.Heartbeat();
                try
                {
                    if (await gate.WaitAsync(0, stoppingToken))
                    {
                        AnalysisJobClaim? claim;
                        try { claim = await repository.ClaimNextJobAsync(workerId, lease, stoppingToken); }
                        catch { gate.Release(); throw; }
                        if (claim is null) gate.Release();
                        else
                        {
                            var jobId = claim.JobId;
                            var task = ProcessAsync(claim, gate, stoppingToken);
                            running[jobId] = task;
                            _ = task.ContinueWith(completed => { running.TryRemove(jobId, out var removed); }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception exception) { AnalysisWorkerLog.ClaimFailed(logger, exception); }
                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            runtimeState.Stopping();
            try { await Task.WhenAll(running.Values); }
            catch (Exception exception) { AnalysisWorkerLog.ShutdownDrainFailed(logger, exception); }
        }
    }

    private async Task ProcessAsync(AnalysisJobClaim claim, SemaphoreSlim gate, CancellationToken ct)
    {
        using var jobCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var monitorCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var timeout = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS", 300), 30, 3600));
        jobCts.CancelAfter(timeout);
        var lease = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("TODIR_ANALYSIS_LEASE_SECONDS", 120), 30, 900));
        var leaseLost = false;
        var cancelRequested = false;
        var renewal = RenewLeaseAsync(claim, lease, jobCts, () => leaseLost = true, monitorCts.Token);
        var cancellation = MonitorCancellationAsync(claim, jobCts, () => cancelRequested = true, monitorCts.Token);
        try
        {
            AnalysisPerformanceLog.Phase(logger, "job-claimed", claim.RunId, DateTimeOffset.UtcNow);
            if (await repository.IsCancelRequestedAsync(claim, jobCts.Token)) { cancelRequested = true; await repository.MarkCancelledAsync(claim, CancellationToken.None); return; }
            var authorizedSources = await EnsureLifecycleAsync(claim, jobCts.Token);
            claim = claim with { AuthorizedSourceModules = authorizedSources };
            var request = await repository.LoadRequestAsync(new TenantId(claim.TenantId), claim.RunId, jobCts.Token) ?? throw new AnalysisException("analysis.request_missing", "The analysis request could not be loaded.");
            var work = await definitions.Get(request.Code).AnalyzeAsync(new TenantId(claim.TenantId), claim, request, jobCts.Token);
            if (cancelRequested || await repository.IsCancelRequestedAsync(claim, jobCts.Token)) { await repository.MarkCancelledAsync(claim, CancellationToken.None); return; }
            var publicationSources = await EnsureLifecycleAsync(claim, jobCts.Token);
            if (!authorizedSources.SetEquals(publicationSources))
                throw new AnalysisException("analysis.authorization_revoked", "Access to an analysis source changed before publication.");
            AnalysisPerformanceLog.Phase(logger, "publication-started", claim.RunId, DateTimeOffset.UtcNow);
            await repository.SaveWorkAsync(new TenantId(claim.TenantId), claim, work, work.Result.SourceWatermark, jobCts.Token);
            AnalysisPerformanceLog.Phase(logger, "publication-completed", claim.RunId, DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            if (cancelRequested) await TryMarkCancelledAsync(claim);
            else if (!leaseLost) await TryMarkFailedAsync(claim, "analysis.timeout", "The analysis job exceeded its execution timeout.", retryable: true);
        }
        catch (AnalysisException exception) when (exception.Code == "analysis.cancelled") { await TryMarkCancelledAsync(claim); }
        catch (AnalysisException exception) when (exception.Code == "analysis.lease_lost") { AnalysisWorkerLog.LeaseLost(logger, claim.JobId); }
        catch (AnalysisException exception) { await TryMarkFailedAsync(claim, exception.Code, exception.Message, retryable: false); }
        catch (Exception exception)
        {
            AnalysisWorkerLog.JobFailed(logger, exception, claim.JobId);
            await TryMarkFailedAsync(claim, "analysis.processing_failed", exception.Message, IsRetryable(exception));
        }
        finally
        {
            monitorCts.Cancel();
            try { await Task.WhenAll(renewal, cancellation); } catch (OperationCanceledException) { }
            gate.Release();
        }
    }

    private async Task RenewLeaseAsync(AnalysisJobClaim claim, TimeSpan lease, CancellationTokenSource jobCts, Action markLeaseLost, CancellationToken monitorToken)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(500, lease.TotalMilliseconds / 3));
        try
        {
            while (await Task.Delay(interval, monitorToken).ContinueWith(task => task.Status == TaskStatus.RanToCompletion, CancellationToken.None))
            {
                if (!await repository.RenewLeaseAsync(claim, lease, monitorToken))
                {
                    markLeaseLost();
                    jobCts.Cancel();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (monitorToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            AnalysisWorkerLog.LeaseRenewalFailed(logger, exception, claim.JobId);
            markLeaseLost();
            jobCts.Cancel();
        }
    }

    private async Task MonitorCancellationAsync(AnalysisJobClaim claim, CancellationTokenSource jobCts, Action markCancelled, CancellationToken monitorToken)
    {
        try
        {
            while (await Task.Delay(TimeSpan.FromMilliseconds(500), monitorToken).ContinueWith(task => task.Status == TaskStatus.RanToCompletion, CancellationToken.None))
            {
                if (await repository.IsCancelRequestedAsync(claim, monitorToken))
                {
                    markCancelled();
                    jobCts.Cancel();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (monitorToken.IsCancellationRequested) { }
        catch (Exception exception) { AnalysisWorkerLog.CancellationMonitorFailed(logger, exception, claim.JobId); }
    }

    private async Task TryMarkCancelledAsync(AnalysisJobClaim claim)
    {
        try { await repository.MarkCancelledAsync(claim, CancellationToken.None); }
        catch (Exception exception) { AnalysisWorkerLog.FailurePersist(logger, exception); }
    }

    private async Task TryMarkFailedAsync(AnalysisJobClaim claim, string code, string detail, bool retryable)
    {
        try { await repository.MarkFailedAsync(new TenantId(claim.TenantId), claim, code, detail, retryable, CancellationToken.None); }
        catch (Exception saveException) { AnalysisWorkerLog.FailurePersist(logger, saveException); }
    }

    private static bool IsRetryable(Exception exception) => AnalysisRepository.IsRetryableException(exception);

    private async Task<IReadOnlySet<string>> EnsureLifecycleAsync(AnalysisJobClaim claim, CancellationToken ct)
    {
        if (!await lifecycle.CanMutateAsync(new TenantId(claim.TenantId), "analysis", claim.LegalEntityId, ct))
            throw new AnalysisException("analysis.module_unavailable", "Analysis processing is not available for this business scope.");
        var security = await repository.GetRunSecurityAsync(new TenantId(claim.TenantId), claim.RunId, ct);
        if (security is not { } scoped || scoped.Code != InventoryIntelligenceAnalyzer.Code) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!await lifecycle.CanMutateAsync(new TenantId(claim.TenantId), "inventory", scoped.LegalEntityId, ct))
            throw new AnalysisException("analysis.inventory_source_unavailable", "Inventory analysis is not available for this business scope.");
        var subject = await authorizationSubjects.LoadAsync(new TenantId(claim.TenantId), scoped.RequestedByMembership, ct);
        var scope = scoped.BranchId is { } branch
            ? PermissionScope.ForBranch(new TenantId(claim.TenantId), new(scoped.LegalEntityId), new(branch))
            : PermissionScope.ForLegalEntity(new TenantId(claim.TenantId), new(scoped.LegalEntityId));
        if (subject is null || !permissionAuthorizer.Authorize(subject, "analysis.inventory-intelligence.run.create", scope)
            || !permissionAuthorizer.Authorize(subject, "inventory.stock.read", scope))
            throw new AnalysisException("analysis.authorization_revoked", "Analysis access changed before processing.");
        var request = await repository.LoadRequestAsync(new TenantId(claim.TenantId), claim.RunId, ct);
        if (request?.IncludeFinancialValues == true &&
            (!permissionAuthorizer.Authorize(subject, "analysis.inventory-intelligence.value.read", scope)
             || !permissionAuthorizer.Authorize(subject, "inventory.cost.read", scope)
             || !permissionAuthorizer.Authorize(subject, "inventory.valuation.read", scope)))
            throw new AnalysisException("analysis.authorization_revoked", "Financial access changed before processing.");

        var tenantId = new TenantId(claim.TenantId);
        var authorized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await AddIfAuthorizedAsync("sales", ["sales.order.read"]);
        await AddIfAuthorizedAsync("purchasing", ["purchasing.po.read"]);
        await AddIfAuthorizedAsync("manufacturing", ["manufacturing.production.read", "manufacturing.material.read"]);
        return authorized;

        async Task AddIfAuthorizedAsync(string moduleId, IReadOnlyList<string> readPermissions)
        {
            var module = await lifecycle.EvaluateAccessAsync(tenantId, moduleId, scoped.LegalEntityId, false, ct);
            if (!module.Allowed) return;
            if (readPermissions.Any(permission => permissionAuthorizer.Authorize(subject, permission, scope))) authorized.Add(moduleId);
        }
    }
}
