using Microsoft.Extensions.Logging;

namespace Modules.Analysis;

internal static partial class AnalysisPerformanceLog
{
    [LoggerMessage(EventId = 4100, Level = LogLevel.Information, Message = "ANALYSIS_PERF phase={Phase} runId={RunId} atUtc={AtUtc:O}")]
    public static partial void Phase(ILogger logger, string phase, Guid runId, DateTimeOffset atUtc);
}
