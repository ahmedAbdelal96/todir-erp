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

    Task<BusinessAdvanceConstructionSourceReference?> FindAdvanceAsync(TenantId tenantId, Guid legalEntityId,
        Guid advanceId, CancellationToken cancellationToken = default);

    Task<BusinessAdvanceConstructionSourceReference?> FindAdvanceForMemberAsync(TenantId tenantId, Guid membershipId,
        Guid legalEntityId, Guid advanceId, CancellationToken cancellationToken = default);
}

public sealed record BusinessAdvanceConstructionSourceReference(Guid AdvanceId, Guid LegalEntityId, Guid EmployeeId,
    string Purpose, decimal Amount, decimal IssuedAmount, decimal AppliedAmount, decimal ReturnedAmount,
    string CurrencyCode, string State, long Version, DateTimeOffset CreatedAt, Guid? IssuancePaymentId);
