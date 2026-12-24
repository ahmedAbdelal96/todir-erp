using Quartz;
using Shared.Contracts.Platform;

namespace Worker;

/// <summary>Consumes persisted tenant export requests outside the HTTP request lifecycle.</summary>
[DisallowConcurrentExecution]
public sealed class ControlPlaneTenantExportJob(ITenantDataExportOrchestrator exports) : IJob
{
    public static readonly JobKey Key = new("control-plane-tenant-export", "control-plane");
    public static readonly TriggerKey Trigger = new("control-plane-tenant-export-scan", "control-plane");

    public Task Execute(IJobExecutionContext context) => exports.ProcessPendingAsync(context.CancellationToken);
}
