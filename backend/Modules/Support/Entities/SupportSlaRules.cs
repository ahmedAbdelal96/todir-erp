namespace Modules.Support.Entities;

public enum SupportSlaPauseReason { WaitingCustomer, ApprovedExternalDependency }
public enum SupportSlaState { OnTrack, AtRisk, Breached, Completed }

public sealed record SupportBusinessCalendar(
    string TimeZone,
    IReadOnlySet<DayOfWeek> WorkingDays,
    TimeOnly DailyStart,
    TimeOnly DailyEnd,
    IReadOnlySet<DateOnly> Holidays);

public sealed record SupportSlaPolicy(
    TimeSpan? FirstResponseTarget,
    TimeSpan? NextResponseTarget,
    TimeSpan ResolutionTarget,
    string PausePolicy);

public static class SupportSlaRules
{
    public static bool AllowsPause(SupportSlaPolicy policy, SupportSlaPauseReason reason) => policy.PausePolicy switch
    {
        "WaitingCustomer" => reason == SupportSlaPauseReason.WaitingCustomer,
        "WaitingCustomerAndApprovedDependency" => true,
        _ => false
    };

    public static DateTimeOffset AddBusinessTime(DateTimeOffset start, TimeSpan target, SupportBusinessCalendar calendar)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(target, TimeSpan.Zero);
        if (target == TimeSpan.Zero) return start;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.TimeZone);
        var local = TimeZoneInfo.ConvertTime(start, zone);
        var remaining = target;
        for (var iterations = 0; remaining > TimeSpan.Zero; iterations++)
        {
            if (iterations > 3700) throw new InvalidOperationException($"Support SLA calendar could not find a working interval from {start:o} using {calendar.TimeZone}; local={local:o}, remaining={remaining}, day={local.DayOfWeek}, time={TimeOnly.FromDateTime(local.DateTime)}.");
            if (!calendar.WorkingDays.Contains(local.DayOfWeek) || calendar.Holidays.Contains(DateOnly.FromDateTime(local.DateTime)))
            {
                local = NextDay(local, calendar.DailyStart);
                continue;
            }
            if (TimeOnly.FromDateTime(local.DateTime) >= calendar.DailyEnd)
            {
                local = NextDay(local, calendar.DailyStart);
                continue;
            }
            if (TimeOnly.FromDateTime(local.DateTime) < calendar.DailyStart)
                local = WithTime(local, calendar.DailyStart);
            var available = calendar.DailyEnd - TimeOnly.FromDateTime(local.DateTime);
            var consumed = remaining <= available ? remaining : available;
            local = local.Add(consumed);
            remaining -= consumed;
            if (remaining > TimeSpan.Zero) local = NextDay(local, calendar.DailyStart);
        }
        return local.ToUniversalTime();
    }

    public static SupportSlaState Evaluate(DateTimeOffset now, DateTimeOffset dueAt, DateTimeOffset? completedAt, TimeSpan atRiskWindow)
    {
        if (completedAt is not null) return SupportSlaState.Completed;
        if (now >= dueAt) return SupportSlaState.Breached;
        return dueAt - now <= atRiskWindow ? SupportSlaState.AtRisk : SupportSlaState.OnTrack;
    }

    private static DateTimeOffset NextDay(DateTimeOffset value, TimeOnly time) => new(value.Date.AddDays(1).Add(time.ToTimeSpan()), value.Offset);
    private static DateTimeOffset WithTime(DateTimeOffset value, TimeOnly time) => new(value.Date.Add(time.ToTimeSpan()), value.Offset);
}
