using Core.ControlPlane;
using Quartz;

namespace Worker;

[DisallowConcurrentExecution]
public sealed class ControlPlaneOffboardingRecoveryJob(ControlPlaneOffboardingRecovery recovery) : IJob
{
    public static readonly JobKey Key = new("control-plane-offboarding", "control-plane");
    public static readonly TriggerKey Trigger = new("control-plane-offboarding-scan", "control-plane");

    public Task Execute(IJobExecutionContext context) => recovery.ProcessPendingAsync(context.CancellationToken);
}
