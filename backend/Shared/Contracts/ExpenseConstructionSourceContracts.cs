using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Expenses;

public sealed record ExpenseConstructionSourceReference(Guid ExpenseId, Guid LegalEntityId, Guid? ProjectId,
    Guid? EmployeeId, string State, long Version, DateOnly ExpenseDate, decimal Amount, string CurrencyCode,
    string MerchantName, DateTimeOffset CreatedAt);

/// <summary>Exposes the minimum expense facts needed to validate an authorized Construction site link.</summary>
public interface IExpenseConstructionSourceReader
{
    Task<ExpenseConstructionSourceReference?> FindAsync(TenantId tenantId, Guid legalEntityId, Guid expenseId,
        CancellationToken cancellationToken = default);

    Task<ExpenseConstructionSourceReference?> FindForMemberAsync(TenantId tenantId, Guid membershipId,
        Guid legalEntityId, Guid expenseId, CancellationToken cancellationToken = default);
}
