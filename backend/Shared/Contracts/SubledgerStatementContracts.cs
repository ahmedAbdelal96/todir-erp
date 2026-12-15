using Shared.Primitives.Identifiers;
using Shared.Contracts.Projects;

namespace Shared.Contracts.Subledger;

public sealed record SubledgerInvoiceStatementValue(string Kind, string CurrencyCode, decimal Amount, int SourceCount, DateTimeOffset? SourceUpdatedAt);
public sealed record SubledgerInvoiceStatement(IReadOnlyList<SubledgerInvoiceStatementValue> Values, int MatchedInvoiceCount);

/// <summary>Reads current receivable and cash-application facts for verified invoice sources.</summary>
public interface ISubledgerInvoiceStatementReader
{
    Task<SubledgerInvoiceStatement> ReadAsync(TenantId tenantId, Guid legalEntityId, IReadOnlyList<ProjectInvoiceStatementLink> invoiceLinks,
        CancellationToken cancellationToken = default);
}
