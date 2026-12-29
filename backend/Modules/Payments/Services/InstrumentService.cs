using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Services;

public sealed class InstrumentService(InstrumentRepository repository, IDirectoryCapabilities directory, IFinanceBaseCapabilities finance,
    Shared.Contracts.Subledger.IReceivableEvidenceReader receivables)
{
    public async Task<InstrumentEvent> RecordAsync(TenantId tenant, Guid entity, Guid series, Guid actor, string key, InstrumentCommand input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 180 || input.OccurredOn == default)
            throw new PaymentException("payments.instrument_request_invalid","Supply an operation reference and event date.");
        if (input.Face is { } face)
        {
            if (face.Currency is not { Length: 3 } || !await directory.IsActivePartyAsync(tenant,face.PartyId,entity,ct))
                throw new PaymentException("payments.instrument_party_invalid","Check the party and currency.");
            var context = await finance.ResolveCalculationContextAsync(tenant,new(entity),face.Currency,FinancialCalculationPurpose.Accounting,input.OccurredOn,ct);
            if (context is null || decimal.Round(face.Amount,context.RoundingPolicy.MoneyScale) != face.Amount)
                throw new PaymentException("payments.instrument_amount_invalid","Check the currency and amount.");
            if (face.Allocations is { } lines)
            {
                static PaymentException Invalid() => new("payments.instrument_allocation_invalid","Check the invoices and cheque amounts.");
                if (lines.Count is < 1 or > 100 || lines.Any(l => l is null || l.OpenItemId == Guid.Empty || l.Amount <= 0 ||
                    decimal.Round(l.Amount,context.RoundingPolicy.MoneyScale) != l.Amount) ||
                    lines.Select(l => l.OpenItemId).Distinct().Count() != lines.Count) throw Invalid();
                var items = (await receivables.ReadAsync(tenant,entity,lines.Select(l => l.OpenItemId).ToArray(),ct))
                    .ToDictionary(i => i.ItemId);
                // Paper references the original debt. Subsequent settlements must not invalidate custody history.
                var remaining = face.Amount;
                foreach (var line in lines)
                {
                    if (line.Amount > remaining || !items.TryGetValue(line.OpenItemId,out var item) ||
                        item.BuyerId != face.PartyId || item.Currency != face.Currency || line.Amount > item.Original) throw Invalid();
                    remaining -= line.Amount;
                }
            }
        }
        return await repository.RecordAsync(tenant,entity,series,actor,key.Trim(),input,ct);
    }

    public Task<IReadOnlyList<InstrumentEvent>> HistoryAsync(TenantId tenant, Guid entity, Guid series, int after, CancellationToken ct) =>
        repository.HistoryAsync(tenant,entity,series,after,ct);
}
