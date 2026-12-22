extern alias WorkerAssembly;

using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Core.Messaging;
using Core.Services;
using Core.Transactions;
using Modules.Compliance.Adapters;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;
using Modules.Invoicing.Repositories;
using Npgsql;
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;
using ComplianceWorker = WorkerAssembly::Worker.InvoiceComplianceConsumer;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ComplianceOutboxLifecycleIntegrationTests
{
    private readonly ITestOutputHelper output;

    public ComplianceOutboxLifecycleIntegrationTests(ITestOutputHelper output) => this.output = output;

    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid Entity = Guid.Parse("d8eb39bb-b048-7c5d-bacd-e3a923eee21c");
    private static readonly Guid OtherEntity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly Guid OtherTenant = Guid.Parse("4a734035-1754-4819-b33e-4cd684feb41d");
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost", "::1"];

    [Fact]
    public async Task PublishedInvoiceEventsUseDurableInboxAndSimulatedEtaLifecycle()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION to canonical local todir as erp_app.");
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.Equal("todir", settings.Database, ignoreCase: true);
        Assert.Equal("erp_app", settings.Username, ignoreCase: true);
        Assert.Contains(settings.Host, LoopbackHosts, StringComparer.OrdinalIgnoreCase);

        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var invoicingRepository = new InvoicingRepository(dataSource, new NpgsqlTransactionCoordinator(dataSource), TimeProvider.System);
        var invoices = new TestInvoiceSnapshotCapability(invoicingRepository);
        var candidates = await FindCandidatesAsync(dataSource, invoices);
        Assert.True(candidates.Count >= 5, "A correction source plus three separate outcomes and its correction need five unsubmitted finalized receivable events.");

        var correction = candidates.FirstOrDefault(candidate => candidate.Snapshot.DocumentType is "CreditNote" or "DebitNote"
            && candidate.Snapshot.CorrectionSourceInvoiceId is not null);
        output.WriteLine("Eligible unused candidates: " + string.Join(", ", candidates.Select(candidate => $"{candidate.Snapshot.DocumentType}:{candidate.Snapshot.InvoiceId:D}:source={candidate.Snapshot.CorrectionSourceInvoiceId:D}")));
        Assert.NotNull(correction);
        var sourceInvoiceId = correction!.Snapshot.CorrectionSourceInvoiceId!.Value;
        var original = candidates.SingleOrDefault(candidate => candidate.Snapshot.InvoiceId == sourceInvoiceId);
        Assert.NotNull(original);
        var invoiceCandidates = candidates.Where(candidate => candidate.Snapshot.DocumentType == "Invoice" && candidate.Snapshot.InvoiceId != sourceInvoiceId).Take(3).ToArray();
        Assert.Equal(3, invoiceCandidates.Length);
        output.WriteLine("Controlled persisted Outbox fixtures: " + string.Join(", ", new[] { original!, correction! }.Concat(invoiceCandidates)
            .Select(candidate => $"invoice={candidate.Snapshot.InvoiceId:D}/outbox={candidate.Message.MessageId:D}/type={candidate.Snapshot.DocumentType}")));

        using var certificate = CreateTestCertificate();
        const string certificatePassword = "integration-test-only";
        const string secretReference = "platform-secret://compliance-integration-test";
        const string certificateReference = "platform-certificate://compliance-integration-test";
        var certificateValue = JsonSerializer.Serialize(new
        {
            PfxBase64 = Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, certificatePassword)),
            Password = certificatePassword
        });
        var protectedValues = new TestProtectedValues(secretReference, certificateReference, "integration-client-secret", certificateValue);
        var handler = new SimulatedEtaHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://eta-local.test/") };
        var httpFactory = new TestHttpClientFactory(http);
        var tokenProvider = new EtaOAuthTokenProvider(httpFactory, TimeProvider.System);
        var eta = new EgyptEtaAdapter(http, tokenProvider, new TestOnlyNonStatutoryMapping());
        var adapter = new TestOnlyMappingGateAdapter(eta);
        var registry = new TestAdapterRegistry(adapter);
        var signer = new CadesBesComplianceDocumentSigner(protectedValues);
        var secrets = new TestSecretResolver(secretReference, certificateReference, "integration-client-secret", certificateValue);
        var service = new ComplianceService(dataSource, invoices, signer, secrets, registry, TimeProvider.System);
        var inbox = new NpgsqlInboxStore(dataSource);
        var worker = new ComplianceWorker(service, inbox);
        var actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var membership = await FindAdminMembershipAsync(dataSource);
        var config = new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "integration-test-client",
            secretReference, certificateReference, true);

        try
        {
            await service.ConfigureSandboxAsync(Tenant, actor, membership, config, Guid.CreateVersion7());

            handler.Mode = SubmissionMode.Accept;
            var firstDelivery = worker.ConsumePublishedMessageAsync(original!.Message);
            var overlappingDelivery = worker.ConsumePublishedMessageAsync(original.Message);
            var deliveryErrors = await Task.WhenAll(ObserveAsync(firstDelivery), ObserveAsync(overlappingDelivery));
            Assert.All(deliveryErrors.Where(error => error is not null), error => Assert.IsType<InboxLeaseHeldException>(error));
            var acceptedPending = await service.GetAsync(Tenant, Entity, sourceInvoiceId);
            Assert.Equal(ComplianceDocumentState.PendingValidation, acceptedPending.State);
            AssertEtaSignatureIsValid(handler.LastSubmissionBody);
            var acceptedCalls = handler.SubmissionCount;

            await worker.ConsumePublishedMessageAsync(original.Message);
            Assert.Equal(acceptedCalls, handler.SubmissionCount);
            handler.SetReconciliationStatus("Valid");
            var acceptedValid = await service.ReconcileAsync(Tenant, actor, membership, Entity, sourceInvoiceId, Guid.CreateVersion7());
            Assert.Equal(ComplianceDocumentState.Valid, acceptedValid.State);

            handler.Mode = SubmissionMode.Accept;
            await worker.ConsumePublishedMessageAsync(correction.Message);
            Assert.Equal(ComplianceDocumentState.PendingValidation, (await service.GetAsync(Tenant, Entity, correction.Snapshot.InvoiceId)).State);
            Assert.Contains($"\"referenceUUID\":\"{acceptedValid.ExternalDocumentId}\"", handler.LastSubmissionBody, StringComparison.Ordinal);

            handler.Mode = SubmissionMode.Reject;
            await worker.ConsumePublishedMessageAsync(invoiceCandidates[0].Message);
            Assert.Equal(ComplianceDocumentState.Rejected, (await service.GetAsync(Tenant, Entity, invoiceCandidates[0].Snapshot.InvoiceId)).State);

            handler.Mode = SubmissionMode.Unknown;
            await worker.ConsumePublishedMessageAsync(invoiceCandidates[1].Message);
            var unknown = await service.GetAsync(Tenant, Entity, invoiceCandidates[1].Snapshot.InvoiceId);
            Assert.Equal(ComplianceDocumentState.Unknown, unknown.State);
            var beforeUnknownReplay = handler.SubmissionCount;
            await worker.ConsumePublishedMessageAsync(invoiceCandidates[1].Message);
            Assert.Equal(beforeUnknownReplay, handler.SubmissionCount);
            var reconciledUnknown = await service.ReconcileAsync(Tenant, actor, membership, Entity, invoiceCandidates[1].Snapshot.InvoiceId, Guid.CreateVersion7());
            Assert.Equal(ComplianceDocumentState.Valid, reconciledUnknown.State);
            Assert.Equal(beforeUnknownReplay, handler.SubmissionCount);

            handler.Mode = SubmissionMode.Accept;
            var cancelInvoice = invoiceCandidates[2].Snapshot.InvoiceId;
            await worker.ConsumePublishedMessageAsync(invoiceCandidates[2].Message);
            var pendingCancel = await service.GetAsync(Tenant, Entity, cancelInvoice);
            Assert.Equal(ComplianceDocumentState.PendingValidation, pendingCancel.State);
            handler.SetReconciliationStatus("Valid");
            var validForCancel = await service.ReconcileAsync(Tenant, actor, membership, Entity, cancelInvoice, Guid.CreateVersion7());
            Assert.Equal(ComplianceDocumentState.Valid, validForCancel.State);
            var cancellation = await service.CancelAsync(Tenant, actor, membership, Entity, cancelInvoice, "Integration acceptance cancellation", Guid.CreateVersion7());
            Assert.Equal(ComplianceDocumentState.CancelPending, cancellation.State);
            var cancelled = await service.ReconcileAsync(Tenant, actor, membership, Entity, cancelInvoice, Guid.CreateVersion7());
            Assert.Equal(ComplianceDocumentState.Cancelled, cancelled.State);

            Assert.Equal(ComplianceDocumentState.NotConfigured, (await service.GetAsync(new(OtherTenant), Entity, sourceInvoiceId)).State);
            Assert.Equal(ComplianceDocumentState.NotConfigured, (await service.GetAsync(Tenant, OtherEntity, sourceInvoiceId)).State);
            await Assert.ThrowsAsync<ComplianceException>(() => service.PrepareAndSubmitAsync(Tenant, OtherEntity, sourceInvoiceId));
        }
        finally
        {
            await service.ConfigureSandboxAsync(Tenant, actor, membership, config with { Enabled = false }, Guid.CreateVersion7());
        }
    }

    [Fact]
    public async Task ComplianceStatusApiRequiresAnAuthenticatedRequest()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION to canonical local todir as erp_app.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", connectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var response = await client.GetAsync($"/api/v1/compliance/invoices/{Guid.CreateVersion7():D}?legalEntityId={Entity:D}");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<List<Candidate>> FindCandidatesAsync(NpgsqlDataSource dataSource, IInvoiceComplianceSnapshotCapability invoices)
    {
        var messages = new List<OutboxPublishedMessage>();
        await using (var connection = await dataSource.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            { tenant.Parameters.AddWithValue(Tenant.Value.ToString("D")); await tenant.ExecuteNonQueryAsync(); }
            await using var command = new NpgsqlCommand("""
                select id,message_type,payload::text,occurred_at,correlation_id,causation_id,source_module,trace_parent,attempts
                from platform.outbox_message
                where tenant_id=$1 and message_type='InvoiceComplianceRequestedV1' and status in ('Pending','Published')
                  and payload->>'legalEntityId'=$2
                  and not exists (
                    select 1 from business_compliance.document_submission submission
                    where submission.tenant_id=platform.outbox_message.tenant_id
                      and submission.legal_entity_id=$2::uuid
                      and submission.invoice_id=(platform.outbox_message.payload->>'invoiceId')::uuid
                      and submission.provider_code='eta-einvoicing'
                  )
                order by occurred_at desc limit 100
                """, connection, transaction);
            command.Parameters.AddWithValue(Tenant.Value); command.Parameters.AddWithValue(Entity.ToString("D"));
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                messages.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), Tenant, reader.GetFieldValue<DateTimeOffset>(3),
                    reader.GetGuid(4), reader.GetGuid(5), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetInt32(8)));
            await reader.CloseAsync();
            await transaction.CommitAsync();
        }

        var results = new List<Candidate>();
        var seen = new HashSet<Guid>();
        foreach (var message in messages)
        {
            using var payload = JsonDocument.Parse(message.Payload);
            if (!payload.RootElement.TryGetProperty("invoiceId", out var invoiceIdValue) || invoiceIdValue.ValueKind != JsonValueKind.String ||
                !Guid.TryParse(invoiceIdValue.GetString(), out var invoiceId) || !seen.Add(invoiceId)) continue;
            var snapshot = await invoices.GetInvoiceComplianceSnapshotAsync(Tenant, Entity, invoiceId);
            if (snapshot is null || snapshot.Direction != "Receivable" || snapshot.Lines.Any(line => line.Taxes.Count == 0)) continue;
            results.Add(new(message, snapshot));
        }
        return results;
    }

    private static async Task<Guid> FindAdminMembershipAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        { tenant.Parameters.AddWithValue(Tenant.Value.ToString("D")); await tenant.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("select m.id from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 and i.login_prefix='admin' limit 1", connection, transaction);
        command.Parameters.AddWithValue(Tenant.Value);
        var value = await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Development administrator membership is missing.");
        await transaction.CommitAsync();
        return (Guid)value;
    }

    private static async Task<Exception?> ObserveAsync(Task task)
    {
        try { await task; return null; }
        catch (Exception error) { return error; }
    }

    private static X509Certificate2 CreateTestCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Compliance Integration Test Only", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static void AssertEtaSignatureIsValid(string submissionBody)
    {
        using var payload = JsonDocument.Parse(submissionBody);
        var signature = payload.RootElement.GetProperty("documents")[0].GetProperty("signatures")[0].GetProperty("value").GetString();
        Assert.False(string.IsNullOrWhiteSpace(signature));
        var cms = new SignedCms();
        cms.Decode(Convert.FromBase64String(signature!));
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Single(cms.SignerInfos);
        Assert.Contains("1.2.840.113549.1.9.16.2.47", cms.SignerInfos[0].SignedAttributes
            .Cast<CryptographicAttributeObject>().Select(attribute => attribute.Oid?.Value));
    }

    private sealed record Candidate(OutboxPublishedMessage Message, InvoiceComplianceSnapshotContract Snapshot);

    private sealed class TestInvoiceSnapshotCapability(InvoicingRepository repository) : IInvoiceComplianceSnapshotCapability
    {
        public Task<InvoiceComplianceSnapshotContract?> GetInvoiceComplianceSnapshotAsync(TenantId tenantId, Guid legalEntityId, Guid invoiceId, CancellationToken cancellationToken = default) =>
            repository.GetComplianceSnapshotAsync(tenantId, legalEntityId, invoiceId, cancellationToken);
    }

    private sealed class TestProtectedValues(string secretReference, string certificateReference, string secret, string certificate)
        : IPlatformProtectedValueResolver
    {
        public ValueTask<string?> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<string?>(reference == secretReference ? secret : reference == certificateReference ? certificate : null);
    }

    private sealed class TestSecretResolver(string clientSecretReference, string certificateReference, string secret, string certificate) : IComplianceSecretResolver
    {
        public ValueTask<string> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken) =>
            reference == clientSecretReference ? ValueTask.FromResult(secret) :
            reference == certificateReference ? ValueTask.FromResult(certificate) :
            ValueTask.FromException<string>(new ComplianceException("test.secret_reference_invalid", "Test protected reference was not registered."));
    }

    private sealed class TestOnlyNonStatutoryMapping : IEtaDocumentMappingProfile
    {
        public string Version => "integration-non-statutory-test-v1";
        public bool IsStatutorilyApproved => false;
        public EtaDocumentMappingResult Map(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId) =>
            new(JsonSerializer.Serialize(new
            {
                documentType = snapshot.DocumentType,
                internalID = snapshot.DocumentNumber,
                issueDate = snapshot.DocumentDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                currency = snapshot.CurrencyCode,
                net = snapshot.NetAmount,
                tax = snapshot.TaxAmount,
                gross = snapshot.GrossAmount,
                references = correctionExternalDocumentId is null ? Array.Empty<object>() : new[] { new { referenceUUID = correctionExternalDocumentId } }
            }), []);
    }

    private sealed class TestOnlyMappingGateAdapter(EgyptEtaAdapter inner) : IInvoiceComplianceCountryAdapter
    {
        public ComplianceProviderCapabilities Capabilities => inner.Capabilities;
        public PreparedComplianceDocument TransformAndValidate(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId = null)
        {
            var prepared = inner.TransformAndValidate(snapshot, correctionExternalDocumentId);
            return prepared with { Issues = prepared.Issues.Where(issue => issue.Code != "eta.mapping_pack_not_approved").ToArray() };
        }
        public Task<ComplianceExternalResult> SubmitAsync(PreparedComplianceDocument document, ReadOnlyMemory<byte> signature, string idempotencyKey, EtaProviderCredentials credentials, CancellationToken cancellationToken) => inner.SubmitAsync(document, signature, idempotencyKey, credentials, cancellationToken);
        public Task<ComplianceExternalResult> ReconcileAsync(string internalDocumentId, DateOnly issueDate, string? externalSubmissionId, string? externalDocumentId, EtaProviderCredentials credentials, CancellationToken cancellationToken) => inner.ReconcileAsync(internalDocumentId, issueDate, externalSubmissionId, externalDocumentId, credentials, cancellationToken);
        public Task<ComplianceExternalResult> CancelAsync(string externalDocumentId, string reason, EtaProviderCredentials credentials, CancellationToken cancellationToken) => inner.CancelAsync(externalDocumentId, reason, credentials, cancellationToken);
    }

    private sealed class TestAdapterRegistry(IInvoiceComplianceCountryAdapter adapter) : IComplianceAdapterRegistry
    {
        public IInvoiceComplianceCountryAdapter Resolve(string countryCode, string providerCode) =>
            countryCode == "EG" && providerCode == "eta-einvoicing" ? adapter : throw new ComplianceException("test.provider_not_registered", "Only the test ETA adapter is registered.");
    }

    private sealed class TestHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private enum SubmissionMode { Accept, Reject, Unknown }

    private sealed class SimulatedEtaHandler : HttpMessageHandler
    {
        private int submissionCount;
        private string currentInternalId = "";
        private string currentExternalId = "";
        private string currentSubmissionId = "";
        private string currentStatus = "Valid";
        public SubmissionMode Mode { get; set; }
        public int SubmissionCount => Volatile.Read(ref submissionCount);
        public string LastSubmissionBody { get; private set; } = "";
        public void SetReconciliationStatus(string status) => currentStatus = status;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path.EndsWith("/connect/token", StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, "{\"access_token\":\"integration-token\",\"expires_in\":3600}");
            if (request.Method == HttpMethod.Post && path.Contains("documentsubmissions", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref submissionCount);
                LastSubmissionBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                using var body = JsonDocument.Parse(LastSubmissionBody);
                currentInternalId = body.RootElement.GetProperty("documents")[0].GetProperty("internalID").GetString()!;
                currentExternalId = "test-doc-" + currentInternalId;
                currentSubmissionId = "test-submission-" + currentInternalId;
                await Task.Delay(120, cancellationToken);
                if (Mode == SubmissionMode.Unknown)
                {
                    currentStatus = "Valid";
                    throw new HttpRequestException("simulated response lost after provider acceptance");
                }
                if (Mode == SubmissionMode.Reject)
                    return new(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("test-only rejection") };
                currentStatus = "Submitted";
                return Json(HttpStatusCode.Accepted, JsonSerializer.Serialize(new
                {
                    submissionUUID = currentSubmissionId,
                    acceptedDocuments = new[] { new { internalId = currentInternalId, uuid = currentExternalId, longId = "test-long-id" } }
                }));
            }
            if (request.Method == HttpMethod.Put && path.Contains("/documents/state/", StringComparison.Ordinal))
            {
                currentStatus = "Cancelled";
                return new(HttpStatusCode.OK);
            }
            if (request.Method == HttpMethod.Get)
            {
                var document = new { internalId = currentInternalId, uuid = currentExternalId, submissionUUID = currentSubmissionId, status = currentStatus };
                return path.Contains("/search", StringComparison.Ordinal)
                    ? Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { result = new[] { document }, metadata = new { } }))
                    : Json(HttpStatusCode.OK, JsonSerializer.Serialize(document));
            }
            return new(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
