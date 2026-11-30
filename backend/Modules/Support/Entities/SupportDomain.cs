namespace Modules.Support.Entities;

public enum SupportCaseStatus { Open, InProgress, Waiting, Resolved, Closed }
public enum SupportPriority { Low, Normal, High, Urgent }
public enum SupportSeverity { Minor, Normal, Major, Critical }
public enum SupportChannel { Manual, Email, WhatsApp, Phone, Portal, Chat }
public enum SupportMessageVisibility { Customer, Internal }

public static class SupportCaseRules
{
    public static bool CanTransition(SupportCaseStatus from, SupportCaseStatus to) => (from, to) switch
    {
        (SupportCaseStatus.Open, SupportCaseStatus.InProgress or SupportCaseStatus.Waiting or SupportCaseStatus.Resolved) => true,
        (SupportCaseStatus.InProgress, SupportCaseStatus.Waiting or SupportCaseStatus.Resolved) => true,
        (SupportCaseStatus.Waiting, SupportCaseStatus.InProgress or SupportCaseStatus.Resolved) => true,
        (SupportCaseStatus.Resolved, SupportCaseStatus.Open or SupportCaseStatus.Closed) => true,
        (SupportCaseStatus.Closed, SupportCaseStatus.Open) => true,
        _ => false
    };

    public static void EnsureTransition(SupportCaseStatus from, SupportCaseStatus to)
    {
        if (!CanTransition(from, to)) throw new SupportException("support.invalid_case_transition");
    }
}

public sealed class SupportException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
