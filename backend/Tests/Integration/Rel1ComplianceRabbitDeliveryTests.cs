extern alias WorkerAssembly;

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Core.Messaging;
using Core.Services;
using Core.Transactions;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modules.Compliance.Contracts;
using Modules.Compliance.Services;
using Modules.Invoicing.Repositories;
using Npgsql;
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;
using ComplianceWorker = WorkerAssembly::Worker.InvoiceComplianceConsumer;
using WorkerConsumerDefinition = WorkerAssembly::Worker.InvoiceComplianceConsumerDefinition;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class Rel1ComplianceRabbitDeliveryTests(ITestOutputHelper output)
{
    private static readonly TenantId Tenant = new(Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf101"));
    private static readonly Guid Entity = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf102");
    private static readonly Guid Invoice = Guid.Parse("01a29983-0a38-7953-92e4-3b505443ffa0");
    private static readonly Guid Operator = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf104");
    private static readonly Guid Membership = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf106");
    private const string ClientSecretReference = "platform-secret://rel1-r107-rabbit";
    private const string CertificateReference = "platform-certificate://rel1-r107-rabbit";
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost", "::1"];

    [Fact]
    public async Task PersistedRel1OutboxEventTravelsThroughRabbitToWorkerInboxAndCompliance()
    {
        var runtime = Required("TODIR_DATABASE_CONNECTION");
        var admin = Required("TODIR_P04_ADMIN_CONNECTION");
        var host = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "127.0.0.1";
        var port = int.TryParse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT"), out var configuredPort) ? configuredPort : 5672;
        var user = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var password = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? "todir-dev-only";
        var vhost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        var connectionString = new NpgsqlConnectionStringBuilder(runtime);
        Assert.Equal("todir", connectionString.Database, ignoreCase: true);
        Assert.Equal("erp_app", connectionString.Username, ignoreCase: true);
        Assert.Contains(connectionString.Host, LoopbackHosts, StringComparer.OrdinalIgnoreCase);

        await using var dataSource = NpgsqlDataSource.Create(runtime);
        var repository = new InvoicingRepository(dataSource, new NpgsqlTransactionCoordinator(dataSource), TimeProvider.System);
        var snapshots = new SnapshotCapability(repository);
        using var certificate = CreateTestCertificate();
        const string certificatePassword = "r107-rabbit-test-only";
        var protectedCertificate = JsonSerializer.Serialize(new
        {
            PfxBase64 = Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, certificatePassword)),
            Password = certificatePassword
        });
        var secrets = new TestSecrets(protectedCertificate);
        var provider = new SimulatedEtaProvider();
        var signer = new CadesBesComplianceDocumentSigner(new TestProtectedValues(protectedCertificate));
        var compliance = new ComplianceService(dataSource, snapshots, signer, secrets,
            new TestAdapterRegistry(provider), TimeProvider.System);
        var message = await ReadPersistedOutboxAsync(admin, Tenant, Invoice, Entity);
        Assert.Equal("InvoiceComplianceRequestedV1", message.MessageType);
        Assert.Equal(Tenant, message.TenantId);
        var alreadyProcessed = await InboxCountAsync(admin, message.MessageId) == 1;
        var priorAttemptCount = await SubmissionAttemptCountAsync(admin, Invoice);
        var priorView = alreadyProcessed ? await compliance.GetAsync(Tenant, Entity, Invoice) : null;

        var configuration = new ComplianceConfigurationRequest(Entity, "EG", "eta-einvoicing", "Sandbox", "rel1-r107-test-client",
            ClientSecretReference, CertificateReference, true);
        IBusControl? consumerBus = null;
        try
        {
            await compliance.ConfigureSandboxAsync(Tenant, Operator, Membership, configuration, Guid.CreateVersion7());
            var rabbitUri = new UriBuilder("rabbitmq", host)
            {
                Port = port,
                Path = $"/{Uri.EscapeDataString(vhost.StartsWith('/') ? vhost : "/" + vhost)}"
            }.Uri;
            var services = new ServiceCollection();
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            services.AddSingleton<IInboxStore>(new NpgsqlInboxStore(dataSource));
            services.AddSingleton(compliance);
            services.AddMassTransit(registration =>
            {
                registration.AddConsumer<ComplianceWorker, WorkerConsumerDefinition>();
                registration.UsingRabbitMq((context, bus) =>
                {
                    bus.Host(rabbitUri, settings => { settings.Username(user); settings.Password(password); });
                    bus.ConfigureEndpoints(context);
                });
            });
            await using var providerServices = services.BuildServiceProvider(validateScopes: true);
            consumerBus = providerServices.GetRequiredService<IBusControl>();
            await consumerBus.StartAsync();

            var producer = Bus.Factory.CreateUsingRabbitMq(bus => bus.Host(rabbitUri, settings =>
            {
                settings.Username(user);
                settings.Password(password);
            }));
            await producer.StartAsync();
            try
            {
                await producer.Publish(message, context =>
                {
                    context.MessageId = message.MessageId;
                    context.Headers.Set("message_type", message.MessageType);
                    context.Headers.Set("tenant_id", Tenant.Value.ToString("D"));
                    context.Headers.Set("correlation_id", message.CorrelationId.ToString("D"));
                    context.Headers.Set("causation_id", message.CausationId.ToString("D"));
                });
            }
            finally { await producer.StopAsync(); }

            await WaitUntilAsync(async () => await InboxProcessedAsync(admin, message.MessageId), TimeSpan.FromSeconds(25));
            Assert.Equal(alreadyProcessed ? 0 : 1, provider.SubmissionCount);
            Assert.True(provider.SignatureWasPresent == !alreadyProcessed,
                "A first delivery must pass the generated CAdES signature; replay must have no provider effect.");
            var result = await compliance.GetAsync(Tenant, Entity, Invoice);
            Assert.Equal(priorView?.State ?? ComplianceDocumentState.PendingValidation, result.State);
            Assert.Equal(priorView?.ExternalSubmissionId ?? provider.ExternalSubmissionId, result.ExternalSubmissionId);
            Assert.Equal(priorView?.ExternalDocumentId ?? provider.ExternalDocumentId, result.ExternalDocumentId);
            Assert.Equal(1, await InboxCountAsync(admin, message.MessageId));
            Assert.Equal(priorAttemptCount + (alreadyProcessed ? 0 : 1), await SubmissionAttemptCountAsync(admin, Invoice));
            output.WriteLine($"tenant={Tenant.Value:D}; entity={Entity:D}; invoice={Invoice:D}; outbox={message.MessageId:D}; type={message.MessageType}; source={message.SourceModule}");
            output.WriteLine($"rabbit={host}:{port}{vhost}; workerEndpoint={ComplianceWorker.EndpointName}; inbox=processed; firstDelivery={!alreadyProcessed}; providerCalls={provider.SubmissionCount}; complianceState={result.State}; externalSubmission={result.ExternalSubmissionId}; externalDocument={result.ExternalDocumentId}; signature={!alreadyProcessed}");
        }
        finally
        {
            if (consumerBus is not null) await consumerBus.StopAsync();
            await compliance.ConfigureSandboxAsync(Tenant, Operator, Membership, configuration with { Enabled = false }, Guid.CreateVersion7());
        }
    }

    private static async Task<OutboxPublishedMessage> ReadPersistedOutboxAsync(string connectionString, TenantId tenant, Guid invoice, Guid entity)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var tenantContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            tenantContext.Parameters.AddWithValue(tenant.Value.ToString("D"));
            await tenantContext.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("select id,message_type,payload::text,tenant_id,occurred_at,correlation_id,causation_id,source_module,trace_parent,attempts from platform.outbox_message where tenant_id=$1 and message_type='InvoiceComplianceRequestedV1' and payload->>'invoiceId'=$2 and payload->>'legalEntityId'=$3 order by occurred_at desc limit 1", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(invoice.ToString("D"));
        command.Parameters.AddWithValue(entity.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("The finalized REL1 invoice has no persisted Compliance Outbox event.");
        var message = new OutboxPublishedMessage(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), new TenantId(reader.GetGuid(3)),
            reader.GetFieldValue<DateTimeOffset>(4), reader.GetGuid(5), reader.GetGuid(6), reader.GetString(7),
            reader.IsDBNull(8) ? null : reader.GetString(8), reader.GetInt32(9));
        await reader.CloseAsync();
        await transaction.CommitAsync();
        return message;
    }

    private static async Task<bool> InboxProcessedAsync(string connectionString, Guid messageId) =>
        await InboxCountAsync(connectionString, messageId) == 1;

    private static async Task<int> InboxCountAsync(string connectionString, Guid messageId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from platform.inbox_message where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3 and processed_at is not null", connection);
        command.Parameters.AddWithValue(Tenant.Value);
        command.Parameters.AddWithValue(ComplianceWorker.EndpointName);
        command.Parameters.AddWithValue(messageId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> SubmissionAttemptCountAsync(string connectionString, Guid invoiceId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select coalesce(sum(s.attempt_count),0) from business_compliance.document_submission s where s.tenant_id=$1 and s.legal_entity_id=$2 and s.invoice_id=$3", connection);
        command.Parameters.AddWithValue(Tenant.Value);
        command.Parameters.AddWithValue(Entity);
        command.Parameters.AddWithValue(invoiceId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var end = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < end)
        {
            if (await predicate()) return;
            await Task.Delay(200);
        }
        Assert.Fail("RabbitMQ did not deliver the persisted Compliance event to the Worker Inbox before timeout.");
    }

    private static X509Certificate2 CreateTestCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=REL1 R107 Rabbit Test Only", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} for REL1 Rabbit acceptance.");

    private sealed class SnapshotCapability(InvoicingRepository repository) : IInvoiceComplianceSnapshotCapability
    {
        public Task<InvoiceComplianceSnapshotContract?> GetInvoiceComplianceSnapshotAsync(TenantId tenantId, Guid legalEntityId, Guid invoiceId, CancellationToken cancellationToken = default) =>
            repository.GetComplianceSnapshotAsync(tenantId, legalEntityId, invoiceId, cancellationToken);
    }

    private sealed class TestSecrets(string certificate) : IComplianceSecretResolver
    {
        public ValueTask<string> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken) => reference switch
        {
            ClientSecretReference => ValueTask.FromResult("rel1-r107-simulated-secret"),
            CertificateReference => ValueTask.FromResult(certificate),
            _ => ValueTask.FromException<string>(new ComplianceException("test.protected_reference_unknown", "Unknown test reference."))
        };

    }

    private sealed class TestProtectedValues(string certificate) : IPlatformProtectedValueResolver
    {
        public ValueTask<string?> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken = default) =>
            reference == CertificateReference ? ValueTask.FromResult<string?>(certificate) :
            reference == ClientSecretReference ? ValueTask.FromResult<string?>("rel1-r107-simulated-secret") :
            ValueTask.FromResult<string?>(null);
    }

    private sealed class SimulatedEtaProvider : IInvoiceComplianceCountryAdapter
    {
        private int submissionCount;
        public int SubmissionCount => Volatile.Read(ref submissionCount);
        public bool SignatureWasPresent { get; private set; }
        public string ExternalSubmissionId { get; } = "REL1-R107-BROKER-SUBMISSION";
        public string ExternalDocumentId { get; } = "REL1-R107-BROKER-DOCUMENT";
        public ComplianceProviderCapabilities Capabilities { get; } = new("EG", "eta-einvoicing", "rel1-r107-local-test-double", new HashSet<string>(StringComparer.Ordinal) { "Invoice", "CreditNote", "DebitNote" }, true);

        public PreparedComplianceDocument TransformAndValidate(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId = null)
        {
            var content = JsonSerializer.Serialize(new { testOnly = true, snapshot.InvoiceId, snapshot.LegalEntityId, snapshot.DocumentType, snapshot.DocumentNumber, snapshot.NetAmount, snapshot.TaxAmount, snapshot.GrossAmount });
            return new(snapshot.DocumentType, snapshot.DocumentNumber, snapshot.SchemaVersion,
                Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot))), content, content,
                Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))), [], snapshot.CorrectionSourceInvoiceId, correctionExternalDocumentId);
        }

        public Task<ComplianceExternalResult> SubmitAsync(PreparedComplianceDocument document, ReadOnlyMemory<byte> signature, string idempotencyKey, EtaProviderCredentials credentials, CancellationToken cancellationToken)
        {
            Assert.Contains("testOnly", document.DocumentJson, StringComparison.Ordinal);
            SignatureWasPresent = signature.Length > 0;
            Interlocked.Increment(ref submissionCount);
            return Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.PendingValidation, ExternalSubmissionId, ExternalDocumentId,
                SafeMessage: "Accepted by isolated local provider test double.", OccurredAt: DateTimeOffset.UtcNow));
        }

        public Task<ComplianceExternalResult> ReconcileAsync(string internalDocumentId, DateOnly issueDate, string? externalSubmissionId, string? externalDocumentId, EtaProviderCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.PendingValidation, ExternalSubmissionId, ExternalDocumentId));

        public Task<ComplianceExternalResult> CancelAsync(string externalDocumentId, string reason, EtaProviderCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(new ComplianceExternalResult(ComplianceDocumentState.CancelPending, ExternalSubmissionId, ExternalDocumentId));
    }

    private sealed class TestAdapterRegistry(IInvoiceComplianceCountryAdapter adapter) : IComplianceAdapterRegistry
    {
        public IInvoiceComplianceCountryAdapter Resolve(string countryCode, string providerCode) =>
            countryCode == "EG" && providerCode == "eta-einvoicing" ? adapter : throw new ComplianceException("test.provider_not_registered", "The local provider test double is not registered for this capability.");
    }
}
