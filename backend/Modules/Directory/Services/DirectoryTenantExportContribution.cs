using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Directory.Services;

public sealed class DirectoryTenantExportContribution(DirectoryService directory) : ITenantExportDatasetContribution
{
    public string DatasetCode => "directory.parties";
    public string OwnerModule => "directory";
    public string FileExtension => "csv";
    public Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default)
        => directory.WriteTenantExportCsvAsync(tenantId, destination, cancellationToken);
}
