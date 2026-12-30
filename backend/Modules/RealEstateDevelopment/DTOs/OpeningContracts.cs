namespace Modules.RealEstateDevelopment.DTOs;

public sealed record OpeningRow(string RowKey, Guid ContractId, long Revision, Guid BuyerId,
    decimal? HistoricalAggregate, decimal OpeningAr, decimal Future, string Evidence,
    string? PendingChequeReference, Guid? OwnerLineId);
public sealed record OpeningManifest(string SourceSystem, DateOnly Cutoff, string Currency,
    Guid? SubledgerBatchId, decimal HistoricalControl, decimal ArControl, IReadOnlyList<OpeningRow> Rows);
public sealed record OpeningResult(Guid Id, OpeningManifest Manifest, string State, IReadOnlyList<string> Issues);
