using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Expenses;

public sealed record ConstructionCashPurchaseExpenseRequest(Guid LegalEntityId, Guid CategoryVersionId,
    string MerchantName, DateOnly ExpenseDate, decimal Amount, string CurrencyCode, string PaymentSource,
    Guid ProjectId, string? BusinessPurpose, string IdempotencyKey);

public sealed record ConstructionCashPurchaseExpenseResult(Guid ExpenseId, string ExpenseState, long Version,
    decimal Amount, string CurrencyCode);

public sealed record ConstructionCashPurchaseExpenseFinalization(Guid ExpenseId, string ExpenseState,
    string AccountingState, string ApprovalState, long Version, decimal Amount, string CurrencyCode);

public interface IExpenseConstructionPurchaseCapability
{
    Task<ConstructionCashPurchaseExpenseResult> CreateConstructionCashPurchaseAsync(TenantId tenant, Guid actorId,
        ConstructionCashPurchaseExpenseRequest request, CancellationToken cancellationToken = default);
    Task<ConstructionCashPurchaseExpenseFinalization> FinalizeConstructionCashPurchaseAsync(TenantId tenant,
        Guid legalEntityId, Guid expenseId, long version, CancellationToken cancellationToken = default);
}
