using Modules.Support.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Worker;

/// <summary>Processes indexed Support SLA deadlines in bounded tenant cycles; it never creates one timer per case.</summary>
public sealed class SupportSlaMonitorWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<SupportSlaMonitorWorker> logger) : BackgroundService
{
    private static readonly Action<ILogger, Exception?> CycleFailed = LoggerMessage.Define(
        LogLevel.Error,
        new EventId(7411, "SupportSlaMonitorCycleFailed"),
        "Support SLA monitor cycle failed; indexed deadlines remain eligible for retry.");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await RunCycleAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception exception)
            {
                CycleFailed(logger, exception);
            }
        }
    }

    public static async Task RunCycleAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var scopes = services.GetRequiredService<SupportScheduledWorkRepository>();
        var operational = services.GetRequiredService<SupportOperationalRepository>();
        foreach (var (tenant, _) in await scopes.ListScheduledScopesAsync(cancellationToken))
            await operational.MonitorSlaAsync(tenant, Guid.Empty, cancellationToken);
    }
}
