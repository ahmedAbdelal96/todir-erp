using Modules.Payments.DTOs;
using Modules.Payments.Entities;
using Modules.Payments.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Primitives.Identifiers;

namespace Modules.Payments.Services;

public sealed class InstrumentService(InstrumentRepository repository, IDirectoryCapabilities directory, IFinanceBaseCapabilities finance)
{
    public async Task<InstrumentBatchResult> RegisterBatchAsync(TenantId tenant, Guid entity, Guid actor, InstrumentBatch batch,
        bool outgoing, CancellationToken ct)
    {
        var results = new List<InstrumentRowResult>();
        foreach (var row in batch.Rows)
        {
            var input = row.Command;
            try
            {
                if (input.EventType != (outgoing ? "Issued" : "Received") || input.ExpectedVersion != 0 ||
                    input.Face is null || input.Face.Outgoing != outgoing || input.StatementLineId != null || input.TreasuryAccountId != null)
                    throw new PaymentException("payments.instrument_row_invalid","Check the direction and physical cheque.");
                var recorded = await RecordAsync(tenant,entity,input.Face.InstrumentId,actor,
                    $"paper:{batch.BatchId:N}:{row.RowId:N}",input,ct);
                results.Add(new(row.RowId,"Accepted",null,recorded));
            }
            catch (PaymentException error) { results.Add(new(row.RowId,"Rejected",error.Code,null)); }
            catch (Exception error) when (error is TimeoutException or System.Data.Common.DbException)
            {
                // Stop on an uncertain commit. Replaying this row resolves the durable owner outcome.
                results.Add(new(row.RowId,"Unknown","payments.instrument_retry_required",null));
                break;
            }
        }
        return new(batch.BatchId,results.Count(r => r.Status=="Accepted"),results.Count(r => r.Status=="Rejected"),
            results.Count(r => r.Status=="Unknown"),batch.Rows.Count-results.Count,results);
    }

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
                var remaining = face.Amount;
                foreach (var line in lines)
                {
                    if (line.Amount > remaining) throw Invalid();
                    remaining -= line.Amount;
                }
            }
        }
        return await repository.RecordAsync(tenant,entity,series,actor,key.Trim(),input,ct);
    }

    public Task<InstrumentEvidenceReconciliation?> ReconcileAsync(TenantId tenant, Guid entity, Guid series, int version, CancellationToken ct) =>
        repository.ReconcileAsync(tenant,entity,series,version,ct);

    public Task<IReadOnlyList<InstrumentEvent>> HistoryAsync(TenantId tenant, Guid entity, Guid series, int after, CancellationToken ct) =>
        repository.HistoryAsync(tenant,entity,series,after,ct);
}
