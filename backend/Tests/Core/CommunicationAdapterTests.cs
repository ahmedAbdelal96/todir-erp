using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Core.Communication;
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
