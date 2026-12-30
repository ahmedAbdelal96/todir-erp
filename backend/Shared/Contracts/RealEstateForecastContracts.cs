using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Banking;

public sealed record OwnerCashForecastLine(string SourceModule, string SourceDocumentId, string SourceLineId,
    string SourceVersion, Guid LegalEntityId, DateOnly DueDate, string Direction, decimal Amount,
    string CurrencyCode, string SourceKind, string Coverage);

public interface IOwnerCashForecastSource
{
    string SourceModule { get; }
    Task<IReadOnlyList<OwnerCashForecastLine>> ReadAsync(TenantId tenant, Guid legalEntityId,
        DateOnly asOfDate, DateOnly horizonEndDate, CancellationToken ct);
}
