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

public sealed record CollectionsAnalysisPartyIdentityRead(
    IReadOnlyDictionary<Guid, string> Names,
    DateTimeOffset ReadAt);

public interface ICollectionsAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }

    Task<CollectionsAnalysisPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);

    Task<CollectionsAnalysisPartyIdentityRead> ReadVisiblePartyDisplayNamesAsync(
        IReadOnlyCollection<Guid> partyIds,
        CancellationToken cancellationToken = default);
}

public interface ICollectionsAnalysisReadCapability
{
    Task<ICollectionsAnalysisReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        CollectionsAnalysisQuery query,
        CancellationToken cancellationToken = default);
}

public static class CollectionsAnalysisEvidenceIdentity
{
    public static string For(string sourceType, Guid sourceItemId) => $"{sourceType}|{sourceItemId:D}";

    public static string? For(string? sourceType, Guid? sourceItemId)
        => sourceType is null || sourceItemId is null ? null : For(sourceType, sourceItemId.Value);
}
