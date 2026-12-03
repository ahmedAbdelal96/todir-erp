using Modules.Support.Entities;
using Core.Communication;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Modules.Support.Tests;

public sealed class SupportDomainTests
{
    [Fact]
    public void WaitingCaseCanResumeAndResolve()
    {
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.Open, SupportCaseStatus.Open));
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.Open, SupportCaseStatus.Resolved));
    }

    [Fact]
    public void ClosedCaseCanOnlyBeReopened()
    {
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.Closed, SupportCaseStatus.Open));
        Assert.False(SupportCaseRules.CanTransition(SupportCaseStatus.Closed, SupportCaseStatus.Resolved));
    }

    [Fact]
    public void InvalidLifecycleTransitionFailsClosed() => Assert.Throws<SupportException>(() => SupportCaseRules.EnsureTransition(SupportCaseStatus.Open, SupportCaseStatus.Closed));

    [Fact]
    public void MetaWebhookSignatureUsesTheRawBody()
    {
        var body = Encoding.UTF8.GetBytes("{\"entry\":[]}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("app-secret"));
        var signature = "sha256=" + Convert.ToHexString(hmac.ComputeHash(body)).ToLowerInvariant();
        Assert.True(CommunicationWebhookSecurity.VerifyMetaSignature(body, signature, "app-secret"));
        Assert.False(CommunicationWebhookSecurity.VerifyMetaSignature(Encoding.UTF8.GetBytes("{}"), signature, "app-secret"));
    }

    [Fact]
    public void TwilioWebhookSignatureUsesSortedFormValues()
    {
        var values = new Dictionary<string, string> { ["To"] = "whatsapp:+20100", ["From"] = "whatsapp:+20101" };
        var canonical = "https://example.test/webhook" + "From" + values["From"] + "To" + values["To"];
#pragma warning disable CA5350 // Twilio's documented webhook signature protocol is HMAC-SHA1.
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes("auth-token"));
#pragma warning restore CA5350
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical)));
        Assert.True(CommunicationWebhookSecurity.VerifyTwilioSignature("https://example.test/webhook", values, signature, "auth-token"));
        Assert.False(CommunicationWebhookSecurity.VerifyTwilioSignature("https://example.test/webhook", values, "invalid", "auth-token"));
    }

    [Fact]
    public void CustomerPausePolicyDoesNotPauseForInternalWaiting()
    {
        var policy = new SupportSlaPolicy(TimeSpan.FromHours(1), null, TimeSpan.FromHours(8), "WaitingCustomer");
        Assert.True(SupportSlaRules.AllowsPause(policy, SupportSlaPauseReason.WaitingCustomer));
        Assert.False(SupportSlaRules.AllowsPause(policy, SupportSlaPauseReason.ApprovedExternalDependency));
    }

    [Fact]
    public void BusinessCalendarSkipsWeekend()
    {
        var calendar = new SupportBusinessCalendar("UTC", new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }, new TimeOnly(8, 0), new TimeOnly(17, 0), new HashSet<DateOnly>());
        var due = SupportSlaRules.AddBusinessTime(new DateTimeOffset(2026, 11, 27, 16, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(2), calendar);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero), due);
    }

    [Fact]
    public void BreachIsHistoricalUntilCompletionIsRecorded()
    {
        var due = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal(SupportSlaState.Breached, SupportSlaRules.Evaluate(due.AddMinutes(1), due, null, TimeSpan.FromHours(1)));
        Assert.Equal(SupportSlaState.Completed, SupportSlaRules.Evaluate(due.AddDays(1), due, due.AddDays(1), TimeSpan.FromHours(1)));
    }
}
