using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Projects;

public sealed record ProjectStatementValue(string Kind, string Category, string CurrencyCode, decimal Amount,
    int SourceCount, DateTimeOffset? SourceUpdatedAt);

public sealed record ProjectStatementSnapshot(Guid ProjectId, Guid LegalEntityId, DateTimeOffset ReadAt,
    IReadOnlyList<ProjectStatementValue> Values, bool HasApprovedForecast, IReadOnlyList<ProjectInvoiceStatementLink> InvoiceLinks,
    bool HasCompleteInvoiceLinks, bool HasInvoiceCorrections);

public sealed record ProjectInvoiceStatementLink(Guid InvoiceId, string CurrencyCode, decimal AllocatedAmount);

public sealed record ProjectStatementSourceFact(Guid Id, string Kind, string Category, string CurrencyCode,
    decimal Amount, DateOnly EffectiveDate, string State, string SourceModule, string SourceType, int? VersionNumber = null);

public sealed record ProjectStatementSourcePage(IReadOnlyList<ProjectStatementSourceFact> Items, bool HasMore,
    int Page, int PageSize);

public sealed record ProjectSelectionReference(Guid Id, string Number, string Name, string State);

/// <summary>Projects supplies current owner facts without exposing its private storage.</summary>
public interface IProjectStatementReader
{
    Task<ProjectStatementSnapshot?> ReadAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        CancellationToken cancellationToken = default);
    Task<ProjectStatementSourcePage?> ReadStatementSourcesAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, string kind, string category, string currencyCode, int page, int pageSize,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProjectSelectionReference>> SearchAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int limit, CancellationToken cancellationToken = default);
    Task<ProjectSelectionReference?> FindAsync(TenantId tenantId, Guid legalEntityId, Guid projectId, Guid actorId,
        Guid membershipId, CancellationToken cancellationToken = default);
}
