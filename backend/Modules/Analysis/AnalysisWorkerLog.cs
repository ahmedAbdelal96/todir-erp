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
}
