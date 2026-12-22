using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Core.Services;
using Modules.Compliance.Adapters;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;
using Xunit;

namespace Tests.Modules.Compliance;

public sealed class EgyptEtaAdapterTests
{
    [Fact]
    public void TransformationCopiesImmutableFinancialFactsWithoutTaxRecalculation()
    {
        var adapter = Create(new StubHandler(_ => new(HttpStatusCode.Accepted)));
        var prepared = adapter.TransformAndValidate(Snapshot());
        Assert.Contains(prepared.Issues, issue => issue.Code == "eta.mapping_pack_not_approved");
        Assert.Contains("\"tax\":\"15.00\"", prepared.DocumentJson, StringComparison.Ordinal);
        Assert.Contains("\"gross\":\"115.00\"", prepared.DocumentJson, StringComparison.Ordinal);
        Assert.Equal(64, prepared.PayloadHash.Length);
        Assert.Equal("Invoice", prepared.DocumentType);
    }

    [Fact]
    public void EtaSerializationIsCaseInvariantAndPreservesNumberLexemesAndArrayNames()
    {
        using var upper = System.Text.Json.JsonDocument.Parse("{\"lines\":[{\"amount\":0.00},{\"amount\":1.0}],\"name\":\"A\\\"B\"}");
        using var lower = System.Text.Json.JsonDocument.Parse("{\"LINES\":[{\"AMOUNT\":0.00},{\"AMOUNT\":1.0}],\"NAME\":\"A\\\"B\"}");
        Assert.Equal(EtaDocumentSerializer.Serialize(upper.RootElement), EtaDocumentSerializer.Serialize(lower.RootElement));
        Assert.Equal("\"LINES\"\"LINES\"\"AMOUNT\"\"0.00\"\"LINES\"\"AMOUNT\"\"1.0\"\"NAME\"\"A\\\"B\"", EtaDocumentSerializer.Serialize(upper.RootElement));
    }

    [Theory]
    [InlineData("Payable", "eta.b2b.direction_unsupported")]
    [InlineData("Receivable", "eta.tax_evidence_missing")]
    public void IncompleteOrUnsupportedSnapshotFailsClosed(string direction, string issue)
    {
        var adapter = Create(new StubHandler(_ => new(HttpStatusCode.Accepted)));
        var snapshot = Snapshot() with { Direction = direction };
        if (issue == "eta.tax_evidence_missing") snapshot = snapshot with { Lines = [snapshot.Lines[0] with { Taxes = [] }] };
        Assert.Contains(adapter.TransformAndValidate(snapshot).Issues, value => value.Code == issue);
    }

    [Fact]
    public void TestOnlyMappingProfileCarriesCorrectionLineageAndKeepsFinancialAmounts()
    {
        var adapter = new EgyptEtaAdapter(new HttpClient(new StubHandler(_ => new(HttpStatusCode.Accepted))) { BaseAddress = new("https://eta.test/") },
            new StubTokens(), new SyntheticEtaMappingProfile());
        var snapshot = Snapshot() with { DocumentType = "CreditNote", CorrectionSourceInvoiceId = Guid.NewGuid() };
        var prepared = adapter.TransformAndValidate(snapshot, "contract-double-document-001");

        Assert.Contains(prepared.Issues, issue => issue.Code == "eta.mapping_pack_not_approved");
        Assert.Equal(snapshot.CorrectionSourceInvoiceId, prepared.CorrectionSourceInvoiceId);
        Assert.Equal("contract-double-document-001", prepared.CorrectionSourceExternalDocumentId);
        Assert.Contains("\"referenceUUID\":\"contract-double-document-001\"", prepared.DocumentJson, StringComparison.Ordinal);
        Assert.Contains("\"tax\":\"15.00\"", prepared.DocumentJson, StringComparison.Ordinal);
        Assert.Contains("\"gross\":\"115.00\"", prepared.DocumentJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Http202IsPendingValidationAndDuplicateIsUnknown()
    {
        string? capturedBody = null;
        string? capturedScheme = null;
        string? capturedKey = null;
        var accepted = Create(new StubHandler(request => { capturedScheme = request.Headers.Authorization?.Scheme; capturedKey = request.Headers.GetValues("Idempotency-Key").Single(); capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult(); return new(HttpStatusCode.Accepted) { Content = new StringContent("{\"submissionUUID\":\"s-1\",\"acceptedDocuments\":[{\"internalId\":\"INV-1\",\"uuid\":\"d-1\"}]}") }; }));
        var result = await accepted.SubmitAsync(new("Invoice", "INV-1", 1, new string('b', 64), "{\"internalId\":\"INV-1\"}", "INV-1", new string('a', 64), []), Encoding.UTF8.GetBytes("sig"), "stable-key", Credentials(), CancellationToken.None);
        Assert.Equal(ComplianceDocumentState.PendingValidation, result.State);
        Assert.Equal("s-1", result.SubmissionId);
        Assert.Equal("d-1", result.DocumentId);
        Assert.Equal("Bearer", capturedScheme);
        Assert.Equal("stable-key", capturedKey);
        using (var body = System.Text.Json.JsonDocument.Parse(capturedBody!))
            Assert.Equal("I", body.RootElement.GetProperty("documents")[0].GetProperty("signatures")[0].GetProperty("type").GetString());

        var duplicate = Create(new StubHandler(_ => new(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("DuplicateSubmission") }));
        result = await duplicate.SubmitAsync(new("Invoice", "INV-1", 1, new string('b', 64), "{}", "{}", new string('a', 64), []), Encoding.UTF8.GetBytes("sig"), "stable-key", Credentials(), CancellationToken.None);
        Assert.Equal(ComplianceDocumentState.Unknown, result.State);
    }

    [Fact]
    public async Task TransportTimeoutIsUnknownAndNeverClaimedAsRetryable()
    {
        var adapter = Create(new StubHandler(_ => throw new HttpRequestException("network detail")));
        var result = await adapter.SubmitAsync(new("Invoice", "INV-1", 1, new string('b', 64), "{}", "{}", new string('a', 64), []), Encoding.UTF8.GetBytes("sig"), "stable-key", Credentials(), CancellationToken.None);
        Assert.Equal(ComplianceDocumentState.Unknown, result.State);
        Assert.DoesNotContain("network detail", result.SafeMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReconciliationUsesAuthenticatedEtaSearchAndMapsFinalValidationSeparately()
    {
        string? path = null;
        string? scheme = null;
        var adapter = Create(new StubHandler(request =>
        {
            path = request.RequestUri?.ToString();
            scheme = request.Headers.Authorization?.Scheme;
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"result\":[{\"internalId\":\"INV-TEST-1\",\"uuid\":\"contract-double-document-001\",\"submissionUUID\":\"contract-double-submission-001\",\"status\":\"Valid\"}],\"metadata\":{}}") };
        }));

        var result = await adapter.ReconcileAsync("INV-TEST-1", new DateOnly(2026, 1, 2), null, null, Credentials(), CancellationToken.None);
        Assert.Equal(ComplianceDocumentState.Valid, result.State);
        Assert.Equal("contract-double-document-001", result.DocumentId);
        Assert.Equal("contract-double-submission-001", result.SubmissionId);
        Assert.Equal("Bearer", scheme);
        Assert.Contains("issueDateFrom=2026-01-02T00:00:00Z", Uri.UnescapeDataString(path!), StringComparison.Ordinal);
        Assert.Contains("internalID=INV-TEST-1", path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationUsesEtaAuthenticatedRouteAndRemainsPendingUntilReconciled()
    {
        string? path = null;
        string? scheme = null;
        string? body = null;
        var adapter = Create(new StubHandler(request =>
        {
            path = request.RequestUri?.ToString();
            scheme = request.Headers.Authorization?.Scheme;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new(HttpStatusCode.OK);
        }));

        var result = await adapter.CancelAsync("contract-double-document-001", "test reason", Credentials(), CancellationToken.None);
        Assert.Equal(ComplianceDocumentState.CancelPending, result.State);
        Assert.Equal("Bearer", scheme);
        Assert.Contains("documents/state/contract-double-document-001/state", path, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"cancelled\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EtaOAuthUsesClientCredentialsAndCachesOnlyUntilExpiryWindow()
    {
        var calls = 0;
        string? capturedUrl = null;
        string? capturedScheme = null;
        string? capturedBody = null;
        var client = new HttpClient(new StubHandler(request => { calls++; capturedUrl = request.RequestUri?.ToString(); capturedScheme = request.Headers.Authorization?.Scheme; capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult(); return new(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"provider-token\",\"expires_in\":3600}") }; }));
        var provider = new EtaOAuthTokenProvider(new StubHttpClientFactory(client), TimeProvider.System);
        Assert.Equal("provider-token", await provider.GetAccessTokenAsync(Credentials(), CancellationToken.None));
        Assert.Equal("provider-token", await provider.GetAccessTokenAsync(Credentials(), CancellationToken.None));
        Assert.Equal(1, calls);
        Assert.Equal("https://id.preprod.eta.gov.eg/connect/token", capturedUrl);
        Assert.Equal("Basic", capturedScheme);
        Assert.Contains("grant_type=client_credentials", capturedBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CadesBesSignerProducesVerifiableSignedCmsWithSigningCertificateV2()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Compliance Test Only", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        const string reference = "platform-certificate://unit-test-generated";
        const string password = "test-only-password";
        var encodedCertificate = Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, password));
        var secretValue = JsonSerializer.Serialize(new { PfxBase64 = encodedCertificate, Password = password });
        var tenantId = new TenantId(Guid.NewGuid());
        var legalEntityId = new LegalEntityId(Guid.NewGuid());
        var signer = new CadesBesComplianceDocumentSigner(new StubProtectedValues(tenantId, legalEntityId, reference, secretValue));

        var encoded = await signer.SignCadesBesAsync(tenantId, legalEntityId, Encoding.UTF8.GetBytes("ETA canonical test bytes"), reference, CancellationToken.None);
        var cms = new SignedCms();
        cms.Decode(encoded);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Contains(cms.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>(), attribute => attribute.Oid?.Value == "1.2.840.113549.1.9.16.2.47");
        Assert.Equal("ETA canonical test bytes", Encoding.UTF8.GetString(cms.ContentInfo.Content));
    }

    private static EgyptEtaAdapter Create(HttpMessageHandler handler) => new(new HttpClient(handler) { BaseAddress = new("https://eta.test/") }, new StubTokens(), new UnconfiguredEtaDocumentMappingProfile());
    private static EtaProviderCredentials Credentials() => new("client", "secret", "cert-ref", "Sandbox");
    private static InvoiceComplianceSnapshotContract Snapshot()
    {
        var tax = new InvoiceFrozenTaxComponentContract("VAT", "VAT", "Standard", "100.00", "15.00", "{\"packVersion\":1}");
        var line = new InvoiceFrozenLineContract(Guid.NewGuid(), 1, null, "Service", "1", null, "EA", null, "100.00", "{}", "100.00", "15.00", "115.00", [], [tax]);
        return new(1, Guid.NewGuid(), Guid.NewGuid(), "Receivable", "Invoice", "INV-TEST-1", new(2026, 1, 2), new(2026, 1, 2), new(2026, 1, 2), null,
            "EGP", "TaxExclusive", "{\"customer\":true}", null, null, "100.00", "100.00", "0.00", "0.00", "15.00", "115.00", [line], [], []);
    }
    private sealed class StubTokens : IEtaAccessTokenProvider { public Task<string> GetAccessTokenAsync(EtaProviderCredentials credentials, CancellationToken cancellationToken) => Task.FromResult("fake-token"); }
    private sealed class StubProtectedValues(TenantId expectedTenantId, LegalEntityId expectedLegalEntityId, string expectedReference, string value) : IPlatformProtectedValueResolver
    {
        public ValueTask<string?> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken = default) =>
            tenantId == expectedTenantId && legalEntityId == expectedLegalEntityId && reference == expectedReference
                ? ValueTask.FromResult<string?>(value)
                : ValueTask.FromResult<string?>(null);
    }
    private sealed class SyntheticEtaMappingProfile : IEtaDocumentMappingProfile
    {
        public string Version => "synthetic-contract-fixture-v1";
        public bool IsStatutorilyApproved => false;
        public EtaDocumentMappingResult Map(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId)
        {
            var document = new
            {
                documentType = "synthetic-test-document",
                internalID = snapshot.DocumentNumber,
                tax = snapshot.TaxAmount,
                gross = snapshot.GrossAmount,
                lines = snapshot.Lines.Select(line => new { line.Description, line.Quantity, line.UnitCode, line.NetAmount, line.TaxAmount }),
                references = correctionExternalDocumentId is null ? Array.Empty<object>() : [new { referenceUUID = correctionExternalDocumentId }]
            };
            return new(JsonSerializer.Serialize(document), []);
        }
    }
    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory { public HttpClient CreateClient(string name) => client; }
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request)); }
}
