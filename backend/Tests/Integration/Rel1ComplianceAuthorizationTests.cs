using System.Security.Claims;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using System.Text.Json;
using Core.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;
using Modules.Invoicing.Repositories;
using Npgsql;
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;
using System.Text.Encodings.Web;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class Rel1ComplianceAuthorizationTests(ITestOutputHelper output)
{
    private static readonly Guid Tenant = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf101");
    private static readonly Guid Entity = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf102");
    private static readonly Guid OtherEntity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly Guid OtherTenant = Guid.Parse("4a734035-1754-4819-b33e-4cd684feb41d");
    private static readonly Guid Invoice = Guid.Parse("01a29983-0a38-7953-92e4-3b505443ffa0");
    private static readonly Guid OperatorIdentity = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf104");
    private static readonly Guid OperatorMembership = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf106");
    private static readonly Guid ReaderIdentity = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf105");
    private static readonly Guid ReaderMembership = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf107");
    private const string Scheme = "Rel1AcceptanceTestIdentity";

    [Fact]
    public async Task ExistingRel1IdentitiesAreAuthorizedPerCompliancePermissionAndScope()
    {
        var runtime = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for REL1 authorization acceptance.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtime)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Core.Entitlements.DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty)
            .ConfigureTestServices(services =>
            {
                services.AddAuthentication(Scheme).AddScheme<AuthenticationSchemeOptions, Rel1IdentityHandler>(Scheme, _ => { });
                services.AddAuthorization(options => options.DefaultPolicy = new AuthorizationPolicyBuilder(Scheme)
                    .RequireAuthenticatedUser().AddRequirements(new Core.Identity.SessionAuthorityRequirement()).Build());
                services.AddSingleton<IAuthorizationHandler, AcceptanceSessionHandler>();
                services.RemoveAll<Modules.Compliance.Contracts.IComplianceAdapterRegistry>();
                services.AddSingleton<Modules.Compliance.Contracts.IComplianceAdapterRegistry, LocalAcceptanceAdapterRegistry>();
                services.RemoveAll<IComplianceSecretResolver>();
                services.AddSingleton<IComplianceSecretResolver, LocalAcceptanceSecretResolver>();
                services.RemoveAll<IComplianceDocumentSigner>();
                services.AddSingleton<IComplianceDocumentSigner, LocalAcceptanceSigner>();
            }));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        client.DefaultRequestHeaders.Add("X-REL1-IDENTITY", "operator");
        var csrf = await ReadCsrfAsync(client);
        using var configAllowed = await SendWithCsrfAsync(client, HttpMethod.Put, "/api/v1/compliance/providers/egypt-eta",
            new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "rel1-r107-auth-only",
                "platform-secret://rel1-r107-auth-only", "platform-certificate://rel1-r107-auth-only", true), csrf);
        Assert.True(configAllowed.StatusCode == System.Net.HttpStatusCode.OK,
            $"Operator configuration request returned {(int)configAllowed.StatusCode}: {await configAllowed.Content.ReadAsStringAsync()}");
        client.DefaultRequestHeaders.Remove("X-REL1-IDENTITY");
        client.DefaultRequestHeaders.Add("X-REL1-IDENTITY", "reader");
        csrf = await ReadCsrfAsync(client);
        using var configDenied = await SendWithCsrfAsync(client, HttpMethod.Put, "/api/v1/compliance/providers/egypt-eta",
            new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "rel1-r107-auth-only",
                "platform-secret://rel1-r107-auth-only", "platform-certificate://rel1-r107-auth-only", false), csrf);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, configDenied.StatusCode);

        using var readerStatus = await client.GetAsync($"/api/v1/compliance/invoices/{Invoice:D}?legalEntityId={Entity:D}");
        Assert.Equal(System.Net.HttpStatusCode.OK, readerStatus.StatusCode);
        using var readerSubmitDenied = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/submit?legalEntityId={Entity:D}", null, csrf);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, readerSubmitDenied.StatusCode);
        using var readerReconcileDenied = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/reconcile?legalEntityId={Entity:D}", null, csrf);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, readerReconcileDenied.StatusCode);
        using var readerCancelDenied = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/cancel?legalEntityId={Entity:D}", new ComplianceCancellationRequest("test denial"), csrf);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, readerCancelDenied.StatusCode);

        client.DefaultRequestHeaders.Remove("X-REL1-IDENTITY");
        client.DefaultRequestHeaders.Add("X-REL1-IDENTITY", "operator");
        csrf = await ReadCsrfAsync(client);
        using var operatorStatus = await client.GetAsync($"/api/v1/compliance/invoices/{Invoice:D}?legalEntityId={Entity:D}");
        Assert.Equal(System.Net.HttpStatusCode.OK, operatorStatus.StatusCode);
        using var operatorSubmit = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/submit?legalEntityId={Entity:D}", null, csrf);
        Assert.Equal(System.Net.HttpStatusCode.OK, operatorSubmit.StatusCode);
        using var wrongEntityStatus = await client.GetAsync($"/api/v1/compliance/invoices/{Invoice:D}?legalEntityId={OtherEntity:D}");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, wrongEntityStatus.StatusCode);
        using var operatorReconcile = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/reconcile?legalEntityId={Entity:D}", null, csrf);
        Assert.Equal(System.Net.HttpStatusCode.OK, operatorReconcile.StatusCode);
        using var operatorCancel = await SendWithCsrfAsync(client, HttpMethod.Post,
            $"/api/v1/compliance/invoices/{Invoice:D}/cancel?legalEntityId={Entity:D}", new ComplianceCancellationRequest("REL1 R107 route authorization test"), csrf);
        Assert.Equal(System.Net.HttpStatusCode.OK, operatorCancel.StatusCode);

        var disableCsrf = await ReadCsrfAsync(client);
        using var disableConfiguration = await SendWithCsrfAsync(client, HttpMethod.Put, "/api/v1/compliance/providers/egypt-eta",
            new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "rel1-r107-auth-only",
                "platform-secret://rel1-r107-auth-only", "platform-certificate://rel1-r107-auth-only", false), disableCsrf);
        Assert.Equal(System.Net.HttpStatusCode.OK, disableConfiguration.StatusCode);

        client.DefaultRequestHeaders.Remove("X-REL1-IDENTITY");
        client.DefaultRequestHeaders.Add("X-REL1-IDENTITY", "cross-tenant");
        csrf = await ReadCsrfAsync(client);
        using var wrongTenantStatus = await client.GetAsync($"/api/v1/compliance/invoices/{Invoice:D}?legalEntityId={Entity:D}");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, wrongTenantStatus.StatusCode);
        using var wrongTenantConfigure = await SendWithCsrfAsync(client, HttpMethod.Put, "/api/v1/compliance/providers/egypt-eta",
            new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "rel1-r107-auth-only",
                "platform-secret://rel1-r107-auth-only", "platform-certificate://rel1-r107-auth-only", false), csrf);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, wrongTenantConfigure.StatusCode);

        output.WriteLine($"operator={OperatorIdentity:D}/{OperatorMembership}; reader={ReaderIdentity:D}/{ReaderMembership}; tenant={Tenant:D}; entity={Entity:D}; invoice={Invoice:D}");
        output.WriteLine("API authorization: operator config/status/submit/reconcile/cancel=allowed; reader status=allowed and config/submit/reconcile/cancel=403; wrong legal entity and cross-tenant claims=403.");
    }

    private static async Task<string> ReadCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return json!.RootElement.GetProperty("token").GetString()!;
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, HttpMethod method, string uri, object? content, string token)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (content is not null) request.Content = System.Net.Http.Json.JsonContent.Create(content);
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private sealed class AcceptanceSessionHandler : AuthorizationHandler<Core.Identity.SessionAuthorityRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, Core.Identity.SessionAuthorityRequirement requirement)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }
    }

    private sealed class Rel1IdentityHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = Request.Headers["X-REL1-IDENTITY"].ToString();
            var (tenant, identityId, membershipId) = identity switch
            {
                "operator" => (Tenant, OperatorIdentity, OperatorMembership),
                "reader" => (Tenant, ReaderIdentity, ReaderMembership),
                "cross-tenant" => (OtherTenant, OperatorIdentity, OperatorMembership),
                _ => ((Guid?)null, (Guid?)null, (Guid?)null)
            };
            if (tenant is null || identityId is null || membershipId is null) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, identityId.Value.ToString("D")),
                new Claim("tenant_id", tenant.Value.ToString("D")),
                new Claim("membership_id", membershipId.Value.ToString("D"))
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    private sealed class LocalAcceptanceAdapterRegistry : IComplianceAdapterRegistry
    {
        private readonly IInvoiceComplianceCountryAdapter adapter = new LocalAcceptanceAdapter();
        public IInvoiceComplianceCountryAdapter Resolve(string countryCode, string providerCode) =>
            countryCode == "EG" && providerCode == "eta-einvoicing" ? adapter : throw new ComplianceException("test.provider_not_registered", "The local acceptance provider is not registered.");
    }

    private sealed class LocalAcceptanceSecretResolver : IComplianceSecretResolver
    {
        public ValueTask<string> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken) =>
            reference is "platform-secret://rel1-r107-auth-only" or "platform-certificate://rel1-r107-auth-only"
                ? ValueTask.FromResult("development-test-only")
                : ValueTask.FromException<string>(new ComplianceException("test.protected_reference_unknown", "Unknown local acceptance reference."));
    }

    private sealed class LocalAcceptanceSigner : IComplianceDocumentSigner
    {
        public bool IsAvailable => true;
        public Task<byte[]> SignCadesBesAsync(TenantId tenantId, LegalEntityId legalEntityId, ReadOnlyMemory<byte> canonicalDocument,
            string certificateReference, CancellationToken cancellationToken) =>
            Task.FromResult(new byte[] { 0x01 });
    }

    private sealed class LocalAcceptanceAdapter : IInvoiceComplianceCountryAdapter
    {
        public ComplianceProviderCapabilities Capabilities { get; } = new("EG", "eta-einvoicing", "rel1-r107-auth-test-only", new HashSet<string>(StringComparer.Ordinal) { "Invoice", "CreditNote", "DebitNote" }, true);
        public PreparedComplianceDocument TransformAndValidate(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId = null)
        {
            var content = JsonSerializer.Serialize(new { testOnly = true, snapshot.InvoiceId, snapshot.LegalEntityId, snapshot.DocumentType, snapshot.DocumentNumber, snapshot.NetAmount, snapshot.TaxAmount, snapshot.GrossAmount });
            var snapshotHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));
            var payloadHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));
            return new(snapshot.DocumentType, snapshot.DocumentNumber, snapshot.SchemaVersion, snapshotHash, content, content, payloadHash, [], snapshot.CorrectionSourceInvoiceId, correctionExternalDocumentId);
        }
        public Task<ComplianceExternalResult> SubmitAsync(PreparedComplianceDocument document, ReadOnlyMemory<byte> signature, string idempotencyKey, EtaProviderCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.PendingValidation, "REL1-R107-AUTH-SUBMISSION", "REL1-R107-AUTH-DOCUMENT"));
        public Task<ComplianceExternalResult> ReconcileAsync(string internalDocumentId, DateOnly issueDate, string? externalSubmissionId, string? externalDocumentId, EtaProviderCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.PendingValidation, "REL1-R107-AUTH-SUBMISSION", "REL1-R107-AUTH-DOCUMENT"));
        public Task<ComplianceExternalResult> CancelAsync(string externalDocumentId, string reason, EtaProviderCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.CancelPending, "REL1-R107-AUTH-SUBMISSION", "REL1-R107-AUTH-DOCUMENT"));
    }
}
