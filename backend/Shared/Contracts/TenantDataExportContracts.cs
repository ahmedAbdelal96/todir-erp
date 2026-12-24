using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Platform;

public sealed record TenantExportDatasetResult(string DatasetCode, string OwnerModule, long RecordCount,
    long ByteCount, string Sha256, string Status, string? FailureCode = null);

/// <summary>Each owner serializes only its own tenant data and reports the exact result written.</summary>
public interface ITenantExportDatasetContribution
{
    string DatasetCode { get; }
    string OwnerModule { get; }
    string FileExtension { get; }
    // Explicit owner attestation, never inferred from the presence of one dataset.
    bool CoversEntireOwner => false;
    Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default);
}

public sealed record TenantDataExportJob(Guid Id, TenantId TenantId, Guid RequestedBy, string Status,
    int Attempt, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt, Guid? FileId, long? FileSize,
    string? Sha256, IReadOnlyList<TenantExportDatasetResult> Coverage, string? FailureCode);

public sealed record TenantDataExportRequest(string IdempotencyKey);

public interface ITenantDataExportOrchestrator
{
    Task ProcessPendingAsync(CancellationToken cancellationToken = default);
    Task ProcessTenantPendingAsync(TenantId tenantId, CancellationToken cancellationToken = default);
    Task<TenantDataExportJob> RequestAsync(TenantId tenantId, Guid requesterId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TenantDataExportJob>> ListAsync(TenantId tenantId, int limit = 10, CancellationToken cancellationToken = default);
    Task<TenantDataExportJob> RetryAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default);
    Task<TenantDataExportJob?> GetAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default);
    Task<Stream?> OpenDownloadAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default);
}

public sealed record GeneratedTenantExportFile(Guid FileId, Guid ExportId, long SizeBytes, string Sha256,
    string ContentType, string FileName);

public interface IPlatformGeneratedTenantExportFileStore
{
    Task<GeneratedTenantExportFile> StoreAsync(TenantId tenantId, Guid actorId, Guid exportId, Guid leaseToken, string fileName,
        Stream content, IReadOnlyList<TenantExportDatasetResult> coverage, CancellationToken cancellationToken = default);
    Task<Stream?> ReadAsync(TenantId tenantId, Guid exportId, Guid fileId, CancellationToken cancellationToken = default);
}
