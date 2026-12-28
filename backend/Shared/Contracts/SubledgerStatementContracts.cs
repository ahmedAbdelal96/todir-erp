using Shared.Primitives.Identifiers;
using Shared.Contracts.Projects;

namespace Shared.Contracts.Subledger;

public sealed record SubledgerInvoiceStatementValue(string Kind, string CurrencyCode, decimal Amount, int SourceCount, DateTimeOffset? SourceUpdatedAt);
public sealed record SubledgerInvoiceStatementSource(Guid InvoiceId, string DisplayNumber, string CurrencyCode,
    DateOnly InvoiceDate, decimal InvoicedAmount, decimal SettledAmount, decimal OpenAmount, int SourceCount);
public sealed record SubledgerSupplierInvoiceStatementSource(Guid InvoiceId, string DisplayNumber, string CurrencyCode,
    DateOnly InvoiceDate, decimal InvoicedAmount, decimal SettledAmount, decimal OpenAmount, int SourceCount);
public sealed record SubledgerSupplierInvoiceApplicationSource(Guid InvoiceId, Guid PaymentId, string PaymentNumber,
    string CurrencyCode, decimal AppliedAmount, DateTimeOffset AppliedAt);
public sealed record SubledgerInvoiceApplicationStatementSource(Guid InvoiceId, Guid PaymentId, string PaymentNumber,
    string CurrencyCode, decimal AppliedAmount, DateTimeOffset AppliedAt);
public sealed record SubledgerInvoiceStatement(IReadOnlyList<SubledgerInvoiceStatementValue> Values, int MatchedInvoiceCount,
    IReadOnlyList<SubledgerInvoiceStatementSource>? Sources = null,
    IReadOnlyList<SubledgerSupplierInvoiceStatementSource>? SupplierSources = null,
    IReadOnlyList<SubledgerInvoiceApplicationStatementSource>? Applications = null);

/// <summary>Reads current receivable and cash-application facts for verified invoice sources.</summary>
public interface ISubledgerInvoiceStatementReader
{
    Task<SubledgerInvoiceStatement> ReadAsync(TenantId tenantId, Guid legalEntityId, IReadOnlyList<ProjectInvoiceStatementLink> invoiceLinks,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubledgerSupplierInvoiceStatementSource>> ReadSupplierBillsAsync(TenantId tenantId, Guid legalEntityId,
        IReadOnlyList<Guid> invoiceIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>> ReadSupplierBillApplicationsAsync(TenantId tenantId,
        Guid legalEntityId, Guid invoiceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubledgerSupplierInvoiceApplicationSource>> ReadSupplierBillApplicationsAsync(TenantId tenantId,
        Guid legalEntityId, IReadOnlyList<Guid> invoiceIds, CancellationToken cancellationToken = default);
}
