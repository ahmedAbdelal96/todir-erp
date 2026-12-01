using Microsoft.Extensions.Logging;

namespace Modules.Analysis;

internal static partial class AnalysisWorkerLog
{
    [LoggerMessage(1, LogLevel.Warning, "Analysis worker is disabled by configuration.")]
    public static partial void Disabled(ILogger logger);
    [LoggerMessage(2, LogLevel.Error, "Analysis job claim failed.")]
    public static partial void ClaimFailed(ILogger logger, Exception exception);
    [LoggerMessage(3, LogLevel.Error, "Analysis job {JobId} failed.")]
    public static partial void JobFailed(ILogger logger, Exception exception, Guid jobId);
    [LoggerMessage(4, LogLevel.Error, "Could not persist analysis failure.")]
    public static partial void FailurePersist(ILogger logger, Exception exception);
    [LoggerMessage(5, LogLevel.Warning, "Analysis job {JobId} lost its lease before publication.")]
    public static partial void LeaseLost(ILogger logger, Guid jobId);
    [LoggerMessage(6, LogLevel.Error, "Analysis job {JobId} lease renewal failed.")]
    public static partial void LeaseRenewalFailed(ILogger logger, Exception exception, Guid jobId);
    [LoggerMessage(7, LogLevel.Error, "Analysis job {JobId} cancellation monitor failed.")]
    public static partial void CancellationMonitorFailed(ILogger logger, Exception exception, Guid jobId);
    [LoggerMessage(8, LogLevel.Error, "Analysis worker shutdown drain failed.")]
    public static partial void ShutdownDrainFailed(ILogger logger, Exception exception);
}
