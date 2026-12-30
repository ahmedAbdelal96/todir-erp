namespace Modules.RealEstateDevelopment.DTOs;

public sealed record PortfolioCollectionSnapshot(Guid LegalEntityId, DateOnly AsOfDate, string CurrencyCode,
    int ContractCount, decimal ContractConsideration, decimal IssuedOriginal,
    decimal IssuedSettled, decimal IssuedOutstanding, decimal UnissuedContractual,
    string Coverage, IReadOnlyList<PortfolioSource>? Sources = null, DateTimeOffset? GeneratedAt = null,
    decimal HistoricalAggregate = 0m);

public sealed record PortfolioSource(Guid ContractId, long Revision, Guid PropertyRightId, decimal Consideration,
    IReadOnlyList<PortfolioItem> Items);

public sealed record PortfolioItem(Guid? InvoiceId, Guid OpenItemId, long OwnerVersion, DateOnly PostedOn,
    decimal Original, decimal Settled, decimal Outstanding, IReadOnlyList<Guid> ApplicationIds);
