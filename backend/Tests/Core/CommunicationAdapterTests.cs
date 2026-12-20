using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Core.Communication;
using Microsoft.Extensions.Configuration;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Core.Tests;

public sealed class CommunicationAdapterTests
{
    [Fact]
    public async Task MetaAdapterUsesBearerAuthAndSupportsTextTemplateAndMedia()
    {
        var handler = new RecordingHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent("{\"messages\":[{\"id\":\"wamid.1\"}]}") });
        var adapter = new MetaWhatsAppAdapter(new StubFactory(handler), new StubCredentials(new("meta-token", null, null)));
        var account = Account(CommunicationProvider.MetaWhatsApp, "meta-ref", CommunicationCapabilities.SendText | CommunicationCapabilities.SendTemplate | CommunicationCapabilities.SendMedia);

        var text = await adapter.SendAsync(account, new(account.TenantId, account.Id, "201000000000", "Hello", null, null, "k1"));
        var template = await adapter.SendAsync(account, new(account.TenantId, account.Id, "201000000000", "", "hello_world", null, "k2", TemplateLanguage: "en_US"));
        var media = await adapter.SendAsync(account, new(account.TenantId, account.Id, "201000000000", "", null, "https://cdn.example.test/file.pdf", "k3"));

        Assert.Equal(CommunicationOperationStatus.Sent, text.Status);
        Assert.Equal("wamid.1", text.ProviderReference);
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization?.Scheme);
        Assert.Contains("\"type\":\"template\"", handler.Requests[1].Body, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"document\"", handler.Requests[2].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwilioAdapterUsesBasicAuthMediaAndContentTemplate()
    {
        var handler = new RecordingHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent("{\"sid\":\"SM123\"}") });
        var adapter = new TwilioWhatsAppAdapter(new StubFactory(handler), new StubCredentials(new(null, "AC123", "auth-token")));
        var account = Account(CommunicationProvider.TwilioWhatsApp, "twilio-ref", CommunicationCapabilities.SendText | CommunicationCapabilities.SendTemplate | CommunicationCapabilities.SendMedia);

        var result = await adapter.SendAsync(account, new(account.TenantId, account.Id, "+201000000000", "", "HX123", null, "k1"));
        var media = await adapter.SendAsync(account, new(account.TenantId, account.Id, "+201000000000", "", null, "https://cdn.example.test/file.jpg", "k2"));

        Assert.Equal(CommunicationOperationStatus.Sent, result.Status);
        Assert.Equal("SM123", result.ProviderReference);
        Assert.Equal("Basic", handler.Requests[0].Headers.Authorization?.Scheme);
        Assert.Contains("ContentSid=HX123", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("MediaUrl=https%3A%2F%2Fcdn.example.test%2Ffile.jpg", handler.Requests[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProviderFailuresAreClassifiedAndTransportFailuresRemainUncertain()
    {
        var handler = new RecordingHandler(_ => new(HttpStatusCode.Unauthorized));
        var adapter = new MetaWhatsAppAdapter(new StubFactory(handler), new StubCredentials(new("meta-token", null, null)));
        var account = Account(CommunicationProvider.MetaWhatsApp, "meta-ref", CommunicationCapabilities.SendText);
        var result = await adapter.SendAsync(account, new(account.TenantId, account.Id, "201000000000", "Hello", null, null, "k1"));
        Assert.Equal(CommunicationOperationStatus.Failed, result.Status);
        Assert.Equal("communication.provider_authentication_failed", result.ErrorCode);
    }

    [Fact]
    public async Task RateLimitIsRetryableButServerFailureIsUncertain()
    {
        var rateLimited = new MetaWhatsAppAdapter(new StubFactory(new RecordingHandler(_ => new(HttpStatusCode.TooManyRequests))), new StubCredentials(new("meta-token", null, null)));
        var uncertain = new MetaWhatsAppAdapter(new StubFactory(new RecordingHandler(_ => new(HttpStatusCode.InternalServerError))), new StubCredentials(new("meta-token", null, null)));
        var account = Account(CommunicationProvider.MetaWhatsApp, "meta-ref", CommunicationCapabilities.SendText);
        var request = new SendCommunicationRequest(account.TenantId, account.Id, "201000000000", "Hello", null, null, "same-key");

        Assert.Equal(CommunicationOperationStatus.Pending, (await rateLimited.SendAsync(account, request)).Status);
        Assert.Equal(CommunicationOperationStatus.Unknown, (await uncertain.SendAsync(account, request)).Status);
    }

    [Fact]
    public async Task EmailRelayUsesConfiguredSecureHttpContractAndClassifiesOutcomes()
    {
        var handler = new RecordingHandler(_ => new(HttpStatusCode.Accepted) { Content = new StringContent("{\"id\":\"relay-1\"}") });
        var adapter = new EmailCommunicationAdapter(new StubFactory(handler), new StubCredentials(new("relay-secret", null, null)), Configuration("https://relay.example.test/send", "Production"));
        var account = new CommunicationAccount(new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), CommunicationChannel.Email, CommunicationProvider.Email, "Relay", "sender@example.test", "email-ref", CommunicationCapabilities.SendText, true, null);
        var request = new SendCommunicationRequest(account.TenantId, account.Id, "recipient@example.test", "Localized notice", null, null, "email-k1");

        var result = await adapter.SendAsync(account, request);

        Assert.True(adapter.IsAvailable);
        Assert.Equal(CommunicationOperationStatus.Sent, result.Status);
        Assert.Equal("relay-1", result.ProviderReference);
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization?.Scheme);
        Assert.Contains("recipient@example.test", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("relay-secret", result.ErrorCode ?? string.Empty, StringComparison.Ordinal);

        var limited = new EmailCommunicationAdapter(new StubFactory(new RecordingHandler(_ => new(HttpStatusCode.TooManyRequests))), new StubCredentials(new("relay-secret", null, null)), Configuration("https://relay.example.test/send", "Production"));
        Assert.Equal(CommunicationOperationStatus.Pending, (await limited.SendAsync(account, request)).Status);
    }

    [Fact]
    public async Task EmailRelayFailsClosedForMissingCredentialsAndUnsecuredRemoteEndpoint()
    {
        var account = new CommunicationAccount(new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), CommunicationChannel.Email, CommunicationProvider.Email, "Relay", "sender@example.test", "email-ref", CommunicationCapabilities.SendText, true, null);
        var request = new SendCommunicationRequest(account.TenantId, account.Id, "recipient@example.test", "Notice", null, null, "email-k2");
        var unconfigured = new EmailCommunicationAdapter(new StubFactory(new RecordingHandler(_ => new(HttpStatusCode.OK))), new StubCredentials(new("relay-secret", null, null)), Configuration("http://relay.example.test/send", "Production"));
        Assert.False(unconfigured.IsAvailable);
        Assert.Equal("communication.email_adapter_not_configured", (await unconfigured.SendAsync(account, request)).ErrorCode);

        var noCredential = new EmailCommunicationAdapter(new StubFactory(new RecordingHandler(_ => new(HttpStatusCode.OK))), new StubCredentials(new(null, null, null)), Configuration("https://relay.example.test/send", "Production"));
        Assert.Equal("communication.credential_unavailable", (await noCredential.SendAsync(account, request)).ErrorCode);
    }

    private static IConfiguration Configuration(string endpoint, string environment) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["TODIR_COMMUNICATION_EMAIL_ENDPOINT"] = endpoint,
        ["ASPNETCORE_ENVIRONMENT"] = environment
    }).Build();

    private static CommunicationAccount Account(CommunicationProvider provider, string reference, CommunicationCapabilities capabilities) =>
        new(new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), CommunicationChannel.WhatsApp, provider, "Test", "15550000000", reference, capabilities, true, null);

    private sealed class StubCredentials(CommunicationProviderCredentials credentials) : ICommunicationCredentialResolver
    { public CommunicationProviderCredentials? Resolve(string _, CommunicationProvider __) => credentials; }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    { public HttpClient CreateClient(string _) => new(handler, disposeHandler: false) { BaseAddress = new Uri("https://provider.example.test") }; }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new(request.Method, request.Headers, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return responder(request);
        }
    }

    private sealed record CapturedRequest(HttpMethod Method, HttpRequestHeaders Headers, string Body);
}
