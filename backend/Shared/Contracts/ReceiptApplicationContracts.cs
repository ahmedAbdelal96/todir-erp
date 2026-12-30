using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Payments;

public sealed record ReceiptTarget(Guid OpenItemId, decimal Amount);
public sealed record ApplyCustomerReceipt(Guid EntityId, Guid PartyId, string Currency, Guid PaymentId,
    DateOnly ApplicationDate, DateOnly SettlementDate, string OperationKey, IReadOnlyList<ReceiptTarget> Targets, CreditHold? Hold = null);
public sealed record ReceiptApplicationOutcome(SubledgerApplicationResult? Application, string? ErrorCode);
public interface ICustomerReceiptApplications
{
    Task<CreditHoldStatus?> ReserveAsync(TenantId tenant, Guid entity, Guid actor, string key, CreditHold hold,
        Guid buyer, string currency, decimal ceiling, CancellationToken ct);
    Task<ReceiptApplicationOutcome> ApplyAsync(TenantId tenant, Guid actor, Guid membership, Guid correlation,
        ApplyCustomerReceipt request, CancellationToken ct);
}
