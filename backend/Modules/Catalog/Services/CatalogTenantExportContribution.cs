using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Catalog.Services;

public sealed class CatalogTenantExportContribution(CatalogImportService catalog) : ITenantExportDatasetContribution
{
    public string DatasetCode => "catalog.active_products";
    public string OwnerModule => "catalog";
    public string FileExtension => "csv";
    public Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default)
        => catalog.WriteExportCsvAsync(tenantId, null, destination, cancellationToken);
}
