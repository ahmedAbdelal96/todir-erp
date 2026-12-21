using Modules.Compliance.Contracts;

namespace Modules.Compliance.Services;

public sealed class ComplianceAdapterRegistry(IEnumerable<IInvoiceComplianceCountryAdapter> adapters) : IComplianceAdapterRegistry
{
    private readonly Dictionary<(string CountryCode, string ProviderCode), IInvoiceComplianceCountryAdapter> registered =
        adapters.ToDictionary(adapter => (adapter.Capabilities.CountryCode, adapter.Capabilities.ProviderCode));

    public IInvoiceComplianceCountryAdapter Resolve(string countryCode, string providerCode) =>
        registered.TryGetValue((countryCode, providerCode), out var adapter)
            ? adapter
            : throw new ComplianceException("compliance.adapter_unavailable", "No enabled provider adapter is registered for this country and provider.");
}
