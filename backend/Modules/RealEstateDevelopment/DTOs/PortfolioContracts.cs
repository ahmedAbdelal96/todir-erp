namespace Modules.RealEstateDevelopment.DTOs;

public sealed record PortfolioCollectionSnapshot(Guid LegalEntityId, DateOnly AsOfDate, string CurrencyCode,
    int ContractCount, decimal ContractConsideration, decimal IssuedOriginal,
    decimal IssuedSettled, decimal IssuedOutstanding, decimal UnissuedContractual,
    string Coverage);
