using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Projects;

public sealed record ProjectStatementValue(string Kind, string Category, string CurrencyCode, decimal Amount,
    int SourceCount, DateTimeOffset? SourceUpdatedAt);

public sealed record ProjectStatementScope(DateOnly? FromDate = null, DateOnly? ToDate = null,
    string? CurrencyCode = null, IReadOnlyList<string>? States = null, IReadOnlyList<string>? SourceIds = null,
    IReadOnlyList<string>? SourceModules = null, IReadOnlyList<ProjectStatementSourceReference>? SourceReferences = null);

public sealed record ProjectStatementSourceReference(string SourceModule, string SourceId);

public sealed record ProjectStatementSnapshot(Guid ProjectId, Guid LegalEntityId, DateTimeOffset ReadAt,
    IReadOnlyList<ProjectStatementValue> Values, bool HasApprovedForecast, IReadOnlyList<ProjectInvoiceStatementLink> InvoiceLinks,
    bool HasCompleteInvoiceLinks, bool HasInvoiceCorrections,
    IReadOnlyList<ProjectStatementSourceReference>? SourceReferences = null);

public sealed record ProjectInvoiceStatementLink(Guid InvoiceId, string CurrencyCode, decimal AllocatedAmount);

public sealed record ProjectStatementSourceFact(Guid Id, string Kind, string Category, string CurrencyCode,
    decimal Amount, DateOnly EffectiveDate, string State, string SourceModule, string SourceType,
    string SourceId, int? VersionNumber = null);

public sealed record ProjectStatementSourcePage(IReadOnlyList<ProjectStatementSourceFact> Items, bool HasMore,
    int Page, int PageSize, string Coverage = "Complete", IReadOnlyList<string>? Issues = null);

public sealed record ProjectSelectionReference(Guid Id, string Number, string Name, string State);
public sealed record ProjectSelectionPage(IReadOnlyList<ProjectSelectionReference> Items, int Page, int PageSize, bool HasMore);

/// <summary>Projects supplies current owner facts without exposing its private storage.</summary>
public interface IProjectStatementReader
{
    Task<ProjectStatementSnapshot?> ReadAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        CancellationToken cancellationToken = default);
    Task<ProjectStatementSnapshot?> ReadScopedAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, bool includeCosts, bool includeForecast, bool includeBilling,
        ProjectStatementScope scope, CancellationToken cancellationToken = default);
    Task<ProjectStatementSourcePage?> ReadStatementSourcesAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, string kind, string category, string currencyCode, int page, int pageSize,
        CancellationToken cancellationToken = default);
    Task<ProjectStatementSourcePage?> ReadStatementSourcesScopedAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        Guid actorId, Guid membershipId, string kind, string category, string currencyCode, int page, int pageSize,
        ProjectStatementScope scope, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProjectSelectionReference>> SearchAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int limit, CancellationToken cancellationToken = default);
    Task<ProjectSelectionPage> SearchPageAsync(TenantId tenantId, Guid legalEntityId, Guid actorId,
        Guid membershipId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ProjectSelectionReference?> FindAsync(TenantId tenantId, Guid legalEntityId, Guid projectId, Guid actorId,
        Guid membershipId, CancellationToken cancellationToken = default);
}
