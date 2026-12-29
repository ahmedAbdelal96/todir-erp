using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Services;

public sealed class InstrumentService(InstrumentRepository repository, IDirectoryCapabilities directory, IFinanceBaseCapabilities finance)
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
        }
        return await repository.RecordAsync(tenant,entity,series,actor,key.Trim(),input,ct);
    }

    public Task<IReadOnlyList<InstrumentEvent>> HistoryAsync(TenantId tenant, Guid entity, Guid series, int after, CancellationToken ct) =>
        repository.HistoryAsync(tenant,entity,series,after,ct);
}
