using Modules.Support.Entities;
using Core.Communication;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Modules.Support.Tests;

public sealed class SupportDomainTests
{
    [Fact]
    public void WaitingCaseCanResumeAndResolve() {
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.Waiting, SupportCaseStatus.InProgress));
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.InProgress, SupportCaseStatus.Resolved));
    }

    [Fact]
    public void ClosedCaseCanOnlyBeReopened() {
        Assert.True(SupportCaseRules.CanTransition(SupportCaseStatus.Closed, SupportCaseStatus.Open));
        Assert.False(SupportCaseRules.CanTransition(SupportCaseStatus.Closed, SupportCaseStatus.Resolved));
    }

    [Fact]
    public void InvalidLifecycleTransitionFailsClosed() => Assert.Throws<SupportException>(() => SupportCaseRules.EnsureTransition(SupportCaseStatus.Open, SupportCaseStatus.Closed));

    [Fact]
    public void MetaWebhookSignatureUsesTheRawBody() {
        var body = Encoding.UTF8.GetBytes("{\"entry\":[]}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("app-secret"));
        var signature = "sha256=" + Convert.ToHexString(hmac.ComputeHash(body)).ToLowerInvariant();
        Assert.True(CommunicationWebhookSecurity.VerifyMetaSignature(body, signature, "app-secret"));
        Assert.False(CommunicationWebhookSecurity.VerifyMetaSignature(Encoding.UTF8.GetBytes("{}"), signature, "app-secret"));
    }

    [Fact]
    public void TwilioWebhookSignatureUsesSortedFormValues() {
        var values = new Dictionary<string, string> { ["To"] = "whatsapp:+20100", ["From"] = "whatsapp:+20101" };
        var canonical = "https://example.test/webhook" + "From" + values["From"] + "To" + values["To"];
#pragma warning disable CA5350 // Twilio's documented webhook signature protocol is HMAC-SHA1.
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes("auth-token"));
#pragma warning restore CA5350
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical)));
        Assert.True(CommunicationWebhookSecurity.VerifyTwilioSignature("https://example.test/webhook", values, signature, "auth-token"));
        Assert.False(CommunicationWebhookSecurity.VerifyTwilioSignature("https://example.test/webhook", values, "invalid", "auth-token"));
    }
}
