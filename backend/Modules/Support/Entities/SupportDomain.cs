namespace Modules.Support.Entities;

public enum SupportCaseStatus { New, Open, Resolved, Closed, Cancelled, Merged }
public enum SupportPriority { Low, Normal, High, Urgent }
public enum SupportSeverity { Minor, Normal, Major, Critical }
public enum SupportChannel { Manual, Email, WhatsApp, Phone, Portal, Chat }
public enum SupportMessageVisibility { Customer, Internal }

public static class SupportCaseRules
{
    public static bool CanTransition(SupportCaseStatus from, SupportCaseStatus to) => (from, to) switch
    {
        (SupportCaseStatus.New, SupportCaseStatus.Open or SupportCaseStatus.Cancelled) => true,
        (SupportCaseStatus.Open, SupportCaseStatus.Open or SupportCaseStatus.Resolved or SupportCaseStatus.Closed or SupportCaseStatus.Cancelled or SupportCaseStatus.Merged) => true,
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
