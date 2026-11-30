using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Core.Communication;
using Npgsql;
using Shared.Contracts.Communication;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class CommunicationProviderAcceptanceTests
{
    [Fact]
    public async Task MetaAndTwilioAdaptersPersistAndCompleteThroughTheCommunicationGateway()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the communication provider acceptance gate.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for the communication provider acceptance gate.");
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync();
        var tenantId = (Guid)(await new NpgsqlCommand("select id from platform.tenant where slug='atlas-trading'", admin).ExecuteScalarAsync() ?? throw new InvalidOperationException("Atlas tenant is missing."));
        var metaId = Guid.CreateVersion7(); var twilioId = Guid.CreateVersion7();
        var handler = new RecordingProviderHandler();
        try
        {
            await ExecuteAsync(admin, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled) values($1,$2,'WhatsApp','MetaWhatsApp','Meta acceptance','15550000000','meta-ref',127,true),($1,$3,'WhatsApp','TwilioWhatsApp','Twilio acceptance','whatsapp:+15550000001','twilio-ref',127,true)", tenantId, metaId, twilioId);
            await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
            var credentials = new AcceptanceCredentials();
            var gateway = new CommunicationGateway(dataSource, [new MetaWhatsAppAdapter(new AcceptanceFactory(handler), credentials), new TwilioWhatsAppAdapter(new AcceptanceFactory(handler), credentials)]);
            var meta = await gateway.SendAsync(new(new TenantId(tenantId), metaId, "201000000000", "Hello", null, null, "provider-meta-" + Guid.CreateVersion7().ToString("N")));
            var twilio = await gateway.SendAsync(new(new TenantId(tenantId), twilioId, "+201000000001", "", "HX-approved-template", null, "provider-twilio-" + Guid.CreateVersion7().ToString("N"), TemplateLanguage: "{}"));
            var media = await gateway.SendAsync(new(new TenantId(tenantId), twilioId, "+201000000001", "", null, "https://cdn.example.test/file.pdf", "provider-media-" + Guid.CreateVersion7().ToString("N")));
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), meta.OperationId)).Status);
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), twilio.OperationId)).Status);
            Assert.Equal(CommunicationOperationStatus.Sent, (await gateway.ProcessPendingAsync(new TenantId(tenantId), media.OperationId)).Status);
            Assert.Contains(handler.Requests, request => request.Authorization?.Scheme == "Bearer" && request.Body.Contains("\"type\":\"text\"", StringComparison.Ordinal));
            Assert.Contains(handler.Requests, request => request.Authorization?.Scheme == "Basic" && request.Body.Contains("ContentSid=HX-approved-template", StringComparison.Ordinal));
            Assert.Contains(handler.Requests, request => request.Body.Contains("MediaUrl=https%3A%2F%2Fcdn.example.test%2Ffile.pdf", StringComparison.Ordinal));
            Assert.Equal(3, await CountAsync(admin, "select count(*) from platform.communication_outbound_operation where tenant_id=$1 and account_id in ($2,$3) and status='Sent'", tenantId, metaId, twilioId));
        }
        finally
        {
            await ExecuteAsync(admin, "delete from platform.outbox_message where tenant_id=$1 and source_module='communication'", tenantId);
            await ExecuteAsync(admin, "delete from platform.communication_outbound_operation where tenant_id=$1 and account_id in ($2,$3)", tenantId, metaId, twilioId);
            await ExecuteAsync(admin, "delete from platform.communication_account where tenant_id=$1 and id in ($2,$3)", tenantId, metaId, twilioId);
        }
    }

    private sealed class AcceptanceCredentials : ICommunicationCredentialResolver
    {
        public CommunicationProviderCredentials? Resolve(string reference, CommunicationProvider provider) => reference switch
        { "meta-ref" => new("meta-token", null, null), "twilio-ref" => new(null, "AC123", "twilio-token"), _ => null };
    }
    private sealed class AcceptanceFactory(HttpMessageHandler handler) : IHttpClientFactory { public HttpClient CreateClient(string _) => new(handler, false) { BaseAddress = new Uri("https://provider.example.test") }; }
    private sealed class RecordingProviderHandler : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new(request.Headers.Authorization, body));
            return request.RequestUri?.AbsolutePath.Contains("2010-04-01", StringComparison.Ordinal) == true
                ? new(HttpStatusCode.OK) { Content = new StringContent("{\"sid\":\"SM-acceptance\"}") }
                : new(HttpStatusCode.OK) { Content = new StringContent("{\"messages\":[{\"id\":\"wamid-acceptance\"}]}") };
        }
    }
    private sealed record CapturedRequest(AuthenticationHeaderValue? Authorization, string Body);
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values) { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); await command.ExecuteNonQueryAsync(); }
    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql, params object[] values) { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); return (long)(await command.ExecuteScalarAsync() ?? 0L); }
}
