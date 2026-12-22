using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;

namespace Modules.Compliance.Contracts;

public enum ComplianceDocumentState { NotConfigured, NotSubmitted, Ready, Submitting, Submitted, PendingValidation, Valid, Invalid, Rejected, CancelPending, Cancelled, Unknown, FailedRetryable }
public sealed record ComplianceProviderCapabilities(string CountryCode, string ProviderCode, string AdapterVersion, IReadOnlySet<string> DocumentTypes, bool SupportsCancellation);
public sealed record ComplianceIssue(string Code, string Message);
public sealed record PreparedComplianceDocument(string DocumentType, string InternalDocumentId, int SnapshotSchemaVersion, string SnapshotHash,
    string DocumentJson, string CanonicalContent, string PayloadHash, IReadOnlyList<ComplianceIssue> Issues,
    Guid? CorrectionSourceInvoiceId = null, string? CorrectionSourceExternalDocumentId = null);
public sealed record ComplianceExternalResult(ComplianceDocumentState State, string? SubmissionId = null, string? DocumentId = null,
    string? LongId = null, string? SafeCode = null, string? SafeMessage = null, DateTimeOffset? OccurredAt = null);
public sealed record EtaProviderCredentials(string ClientId, string ClientSecret, string SigningCertificateReference, string Environment);
public sealed record ComplianceSubmissionView(Guid InvoiceId, Guid LegalEntityId, string ProviderCode, string DocumentType,
    ComplianceDocumentState State, string? ExternalSubmissionId, string? ExternalDocumentId, string? SafeErrorCode,
    string? SafeErrorMessage, DateTimeOffset UpdatedAt);
public sealed record ComplianceConfigurationRequest(Guid LegalEntityId, string CountryCode, string ProviderCode, string Environment,
    string ClientId, string ClientSecretReference, string SigningCertificateReference, bool Enabled);
public sealed record ComplianceCancellationRequest(string Reason);
public sealed record ComplianceConfigurationView(Guid Id, Guid LegalEntityId, string CountryCode, string ProviderCode, string Environment,
    string Status, long Version);
public sealed record EtaDocumentMappingResult(string DocumentJson, IReadOnlyList<ComplianceIssue> Issues);

public interface IEtaDocumentMappingProfile
{
    string Version { get; }
    bool IsStatutorilyApproved { get; }
    EtaDocumentMappingResult Map(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId);
}

public interface IComplianceDocumentSigner
{
    bool IsAvailable { get; }
    Task<byte[]> SignCadesBesAsync(TenantId tenantId, LegalEntityId legalEntityId, ReadOnlyMemory<byte> canonicalDocument,
        string certificateReference, CancellationToken cancellationToken);
}

public interface IComplianceCertificateResolver
{
    Task<System.Security.Cryptography.X509Certificates.X509Certificate2> ResolveAsync(string certificateReference, CancellationToken cancellationToken);
}

public interface IInvoiceComplianceCountryAdapter
{
    ComplianceProviderCapabilities Capabilities { get; }
    PreparedComplianceDocument TransformAndValidate(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId = null);
    Task<ComplianceExternalResult> SubmitAsync(PreparedComplianceDocument document, ReadOnlyMemory<byte> signature, string idempotencyKey, EtaProviderCredentials credentials, CancellationToken cancellationToken);
    Task<ComplianceExternalResult> ReconcileAsync(string internalDocumentId, DateOnly issueDate, string? externalSubmissionId, string? externalDocumentId, EtaProviderCredentials credentials, CancellationToken cancellationToken);
    Task<ComplianceExternalResult> CancelAsync(string externalDocumentId, string reason, EtaProviderCredentials credentials, CancellationToken cancellationToken);
}

public interface IComplianceAdapterRegistry
{
    IInvoiceComplianceCountryAdapter Resolve(string countryCode, string providerCode);
}

public interface IEtaAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(EtaProviderCredentials credentials, CancellationToken cancellationToken);
}

public interface IComplianceSecretResolver
{
    ValueTask<string> ResolveAsync(TenantId tenantId, LegalEntityId legalEntityId, string reference, CancellationToken cancellationToken);
}

public sealed class ComplianceException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
