using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Analysis;

public sealed record CollectionsAnalysisQuery(
    Guid LegalEntityId,
    Guid? BranchId,
    IReadOnlyCollection<Guid>? PartyIds,
    DateOnly? AsOfDate,
    int Limit,
    DateOnly? DueBefore,
    string? Cursor);

public sealed record CollectionsAnalysisFact(
    Guid LegalEntityId,
    Guid PartyId,
    Guid SourceItemId,
    string SourceType,
    string SourceReference,
    string? SourceDisplayNumber,
    DateOnly DocumentDate,
    DateOnly PostingDate,
    DateOnly DueDate,
    string TransactionCurrency,
    decimal OriginalTransactionAmount,
    decimal SettledTransactionAmount,
    decimal OpenTransactionAmount,
    string BaseCurrency,
    decimal OriginalBaseAmount,
    decimal SettledBaseAmount,
    decimal OpenBaseAmount,
    string Status,
    long SourceVersion,
    string Polarity = "Debit",
    string? PartyDisplayName = null);

public sealed record CollectionsAnalysisPage(
    IReadOnlyList<CollectionsAnalysisFact> Items,
    string? NextCursor,
    bool Complete,
    IReadOnlyList<string> Warnings,
    string SourceWatermark);

public interface ICollectionsAnalysisReadCapability
{
    Task<CollectionsAnalysisPage> ListReceivableFactsAsync(
        TenantId tenantId,
        CollectionsAnalysisQuery query,
        CancellationToken cancellationToken = default);
}
