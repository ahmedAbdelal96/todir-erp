using Modules.Expenses.DTOs;
using Modules.Expenses.Repositories;
using Shared.Primitives.Identifiers;

namespace Modules.Expenses.Services;

public sealed class ExpenseService(ExpenseRepository repository) : Shared.Contracts.Expenses.IExpenseFixedAssetCapabilities, Shared.Contracts.Expenses.IExpenseConstructionSourceReader, Shared.Contracts.Expenses.IExpenseConstructionPurchaseCapability
{
    public async Task<Shared.Contracts.Expenses.ConstructionCashPurchaseExpenseResult> CreateConstructionCashPurchaseAsync(TenantId tenant, Guid actorId,
        Shared.Contracts.Expenses.ConstructionCashPurchaseExpenseRequest request, CancellationToken cancellationToken = default)
    {
        var expense = await repository.CreateAsync(tenant, new CreateExpenseRequest(request.LegalEntityId, null,
            request.MerchantName, request.ExpenseDate, request.Amount, request.CurrencyCode, request.PaymentSource,
            request.CategoryVersionId, request.BusinessPurpose, "Construction cash purchase", request.ProjectId,
            null, "ConstructionCashPurchase", false, null, request.IdempotencyKey), cancellationToken);
        return new(expense.Id, expense.ExpenseState, expense.Version, expense.Amount, expense.CurrencyCode);
    }
    public async Task<Shared.Contracts.Expenses.ConstructionCashPurchaseExpenseFinalization> FinalizeConstructionCashPurchaseAsync(
        TenantId tenant, Guid legalEntityId, Guid expenseId, long version, CancellationToken cancellationToken = default)
    {
        var expense = await repository.GetAsync(tenant, legalEntityId, expenseId, cancellationToken)
            ?? throw new ExpenseRepositoryException("expenses.expense_not_found");
        if (expense.ProjectId is null || expense.EmployeeId is not null)
            throw new ExpenseRepositoryException("expenses.construction_purchase_scope_invalid");
        if (expense.ExpenseState == "Draft")
            expense = await repository.TransitionAsync(tenant, legalEntityId, expenseId,
                new ExpenseActionRequest(version), "submit", cancellationToken);
        if (expense.ExpenseState == "Submitted" && expense.ApprovalState is "Approved" or "NotRequired")
            expense = await repository.TransitionAsync(tenant, legalEntityId, expenseId,
                new ExpenseActionRequest(expense.Version), "finalize", cancellationToken);
        return new(expense.Id, expense.ExpenseState, expense.AccountingState, expense.ApprovalState,
            expense.Version, expense.Amount, expense.CurrencyCode);
    }
    public async Task<Shared.Contracts.Expenses.ExpenseConstructionSourceReference?> FindAsync(TenantId tenantId, Guid legalEntityId, Guid expenseId, CancellationToken cancellationToken = default)
    {
        var expense = await repository.GetAsync(tenantId, legalEntityId, expenseId, cancellationToken);
        return expense is null ? null : new(expense.Id, expense.LegalEntityId, expense.ProjectId, expense.EmployeeId,
            expense.ExpenseState, expense.Version, expense.ExpenseDate, expense.Amount, expense.CurrencyCode, expense.MerchantName, expense.CreatedAt);
    }

    public async Task<Shared.Contracts.Expenses.ExpenseConstructionSourceReference?> FindForMemberAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, Guid expenseId, CancellationToken cancellationToken = default)
    {
        ExpenseDto? expense;
        try { expense = await repository.GetSelfForSiteLinkAsync(tenantId, membershipId, legalEntityId, expenseId, cancellationToken); }
        catch (ExpenseRepositoryException error) when (error.Code == "expenses.self_employee_not_found") { return null; }
        return expense is null ? null : new(expense.Id, expense.LegalEntityId, expense.ProjectId, expense.EmployeeId,
            expense.ExpenseState, expense.Version, expense.ExpenseDate, expense.Amount, expense.CurrencyCode, expense.MerchantName, expense.CreatedAt);
    }
    public async Task<Shared.Contracts.Expenses.BusinessAdvanceConstructionSourceReference?> FindAdvanceAsync(TenantId tenantId, Guid legalEntityId, Guid advanceId, CancellationToken cancellationToken = default)
    {
        var advance = await repository.GetAdvanceForSiteLinkAsync(tenantId, legalEntityId, advanceId, cancellationToken);
        return advance is null ? null : ToConstructionAdvanceSource(advance);
    }
    public async Task<Shared.Contracts.Expenses.BusinessAdvanceConstructionSourceReference?> FindAdvanceForMemberAsync(TenantId tenantId, Guid membershipId, Guid legalEntityId, Guid advanceId, CancellationToken cancellationToken = default)
    {
        BusinessAdvanceDto? advance;
        try { advance = await repository.GetSelfAdvanceForSiteLinkAsync(tenantId, membershipId, legalEntityId, advanceId, cancellationToken); }
        catch (ExpenseRepositoryException error) when (error.Code == "expenses.self_employee_not_found") { return null; }
        return advance is null ? null : ToConstructionAdvanceSource(advance);
    }
    private static Shared.Contracts.Expenses.BusinessAdvanceConstructionSourceReference ToConstructionAdvanceSource(BusinessAdvanceDto advance) =>
        new(advance.Id, advance.LegalEntityId, advance.EmployeeId, advance.Purpose, advance.Amount, advance.IssuedAmount,
            advance.AppliedAmount, advance.ReturnedAmount, advance.CurrencyCode, advance.State, advance.Version,
            advance.CreatedAt, advance.IssuancePaymentId);
    public Task<ExpensePage<ExpenseDto>> ListAsync(TenantId tenant, Guid entity, Guid? employeeId, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListAsync(tenant, entity, employeeId, state, search, page, pageSize, ct);
    public Task<ExpenseDto?> GetAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.GetAsync(tenant, entity, id, ct);
    public async Task<Shared.Contracts.Expenses.FixedAssetExpenseSourceSnapshot?> GetFinalizedCapitalSourceAsync(TenantId tenantId, Guid legalEntityId, Guid expenseId, CancellationToken cancellationToken = default)
    {
        var expense = await repository.GetAsync(tenantId, legalEntityId, expenseId, cancellationToken);
        if (expense is null || expense.ExpenseState != "Finalized" || expense.AccountingState != "Posted" || expense.Amount <= 0m) return null;
        return new(expense.Id, expense.LegalEntityId, expense.Amount, expense.CurrencyCode, expense.ExpenseDate, expense.MerchantName, expense.BusinessPurpose, expense.Description, null, expense.FinancialContextSnapshot, expense.TaxSnapshot);
    }
    public Task<ExpensePage<ExpenseDuplicateCandidateDto>> ListDuplicateCandidatesAsync(TenantId tenant, Guid entity, Guid expenseId, int page, int pageSize, CancellationToken ct) => repository.ListDuplicateCandidatesAsync(tenant, entity, expenseId, page, pageSize, ct);
    public Task<IReadOnlyList<ExpenseCategoryDto>> ListCategoriesAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ListCategoriesAsync(tenant, entity, ct);
    public Task<ExpenseCategoryDto> CreateCategoryAsync(TenantId tenant, CreateExpenseCategoryRequest request, CancellationToken ct) => repository.CreateCategoryAsync(tenant, request, ct);
    public Task<ExpenseCategoryDto> ArchiveCategoryAsync(TenantId tenant, Guid entity, Guid categoryId, CancellationToken ct) => repository.ArchiveCategoryAsync(tenant, entity, categoryId, ct);
    public Task<ExpenseCategoryVersionDto> CreateCategoryVersionAsync(TenantId tenant, Guid entity, Guid categoryId, CreateExpenseCategoryVersionRequest request, CancellationToken ct) => repository.CreateCategoryVersionAsync(tenant, entity, categoryId, request, ct);
    public Task<ExpenseCategoryVersionDto> PublishCategoryVersionAsync(TenantId tenant, Guid entity, Guid versionId, PublishExpenseCategoryVersionRequest request, CancellationToken ct) => repository.PublishCategoryVersionAsync(tenant, entity, versionId, request, ct);
    public Task<ExpenseDto> CreateAsync(TenantId tenant, CreateExpenseRequest request, CancellationToken ct) => repository.CreateAsync(tenant, request, ct);
    public Task<ExpenseDto> CreateSelfAsync(TenantId tenant, Guid membershipId, CreateMyExpenseRequest request, CancellationToken ct) => repository.CreateSelfAsync(tenant, membershipId, request, ct);
    public Task<ExpenseDto> SubmitSelfAsync(TenantId tenant, Guid membershipId, Guid entity, Guid expenseId, ExpenseActionRequest request, CancellationToken ct) => repository.SubmitSelfAsync(tenant, membershipId, entity, expenseId, request, ct);
    public Task<MissingReceiptDeclarationDto> DeclareMissingReceiptSelfAsync(TenantId tenant, Guid membershipId, Guid actorId, Guid entity, Guid expenseId, DeclareMissingReceiptRequest request, CancellationToken ct) => repository.DeclareMissingReceiptSelfAsync(tenant, membershipId, actorId, entity, expenseId, request, ct);
    public Task<ExpensePage<ExpenseDto>> ListSelfAsync(TenantId tenant, Guid membershipId, Guid entity, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListSelfAsync(tenant, membershipId, entity, state, search, page, pageSize, ct);
    public Task<ExpensePage<ExpenseCardTransactionDto>> ListSelfCardTransactionsAsync(TenantId tenant, Guid membershipId, Guid entity, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListSelfCardTransactionsAsync(tenant, membershipId, entity, state, search, page, pageSize, ct);
    public Task<ExpenseDto> CreateExpenseFromCardTransactionSelfAsync(TenantId tenant, Guid membershipId, Guid entity, Guid cardId, CreateExpenseFromCardTransactionRequest request, CancellationToken ct) => repository.CreateExpenseFromCardTransactionSelfAsync(tenant, membershipId, entity, cardId, request, ct);
    public Task<ExpensePage<ExpenseReportDto>> ListSelfReportsAsync(TenantId tenant, Guid membershipId, Guid entity, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListSelfReportsAsync(tenant, membershipId, entity, state, search, page, pageSize, ct);
    public Task<ExpensePage<ReimbursementDto>> ListSelfReimbursementsAsync(TenantId tenant, Guid membershipId, Guid entity, int page, int pageSize, CancellationToken ct) => repository.ListSelfReimbursementsAsync(tenant, membershipId, entity, page, pageSize, ct);
    public Task<ExpensePage<BusinessAdvanceDto>> ListSelfAdvancesAsync(TenantId tenant, Guid membershipId, Guid entity, string? state, bool overdue, int page, int pageSize, CancellationToken ct) => repository.ListSelfAdvancesAsync(tenant, membershipId, entity, state, overdue, page, pageSize, ct);
    public Task<BusinessAdvanceDto> CreateSelfAdvanceAsync(TenantId tenant, Guid membershipId, CreateBusinessAdvanceRequest request, CancellationToken ct) => repository.CreateSelfAdvanceAsync(tenant, membershipId, request, ct);
    public Task<ExpensePage<ExpenseEmployeeRepaymentDto>> ListSelfRepaymentsAsync(TenantId tenant, Guid membershipId, Guid entity, string? state, int page, int pageSize, CancellationToken ct) => repository.ListSelfRepaymentsAsync(tenant, membershipId, entity, state, page, pageSize, ct);
    public Task<ExpenseDto> UpdateAsync(TenantId tenant, Guid entity, Guid id, UpdateExpenseRequest request, CancellationToken ct) => repository.UpdateAsync(tenant, entity, id, request, ct);
    public Task<IReadOnlyList<ExpenseItemizationDto>> ListItemizationsAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.ListItemizationsAsync(tenant, entity, id, ct);
    public Task<ExpenseItemizationDto> AddItemizationAsync(TenantId tenant, Guid entity, Guid id, CreateExpenseItemizationRequest request, CancellationToken ct) => repository.AddItemizationAsync(tenant, entity, id, request, ct);
    public Task DeleteItemizationAsync(TenantId tenant, Guid entity, Guid id, Guid itemizationId, CancellationToken ct) => repository.DeleteItemizationAsync(tenant, entity, id, itemizationId, ct);
    public Task DeleteDraftExpenseAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, CancellationToken ct) => repository.DeleteDraftExpenseAsync(tenant, entity, id, actorId, membershipId, ct);
    public Task DeleteSelfDraftAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, CancellationToken ct) => repository.DeleteSelfDraftAsync(tenant, actorId, membershipId, entity, id, ct);
    public Task<ExpenseDto> TransitionAsync(TenantId tenant, Guid entity, Guid id, ExpenseActionRequest request, string action, CancellationToken ct) => repository.TransitionAsync(tenant, entity, id, request, action, ct);
    public Task<IReadOnlyList<ExpenseEvidenceDto>> ListEvidenceAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.ListEvidenceAsync(tenant, entity, id, ct);
    public Task<IReadOnlyList<ExpenseHistoryDto>> ListHistoryAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.ListHistoryAsync(tenant, entity, id, ct);
    public Task<ExpenseEvidenceDto> AddEvidenceAsync(TenantId tenant, Guid entity, Guid id, AddExpenseEvidenceRequest request, CancellationToken ct) => repository.AddEvidenceAsync(tenant, entity, id, request, ct);
    public Task<ExpenseEvidenceUploadIntentDto> CreateEvidenceUploadIntentAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, CreateExpenseEvidenceUploadRequest request, CancellationToken ct) => repository.CreateEvidenceUploadIntentAsync(tenant, actorId, membershipId, entity, id, request, ct);
    public Task<ExpenseEvidenceDto> CompleteEvidenceUploadAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, CompleteExpenseEvidenceUploadRequest request, CancellationToken ct) => repository.CompleteEvidenceUploadAsync(tenant, actorId, membershipId, entity, id, request, ct);
    public Task<ExpenseOcrJobDto> RequestOcrAsync(TenantId tenant, Guid entity, Guid expenseId, Guid evidenceId, CancellationToken ct) => repository.RequestOcrAsync(tenant, entity, expenseId, evidenceId, ct);
    public Task<ExpenseOcrJobDto?> GetOcrAsync(TenantId tenant, Guid entity, Guid expenseId, Guid jobId, CancellationToken ct) => repository.GetOcrAsync(tenant, entity, expenseId, jobId, ct);
    public Task<ExpenseOcrJobDto> RetryOcrAsync(TenantId tenant, Guid entity, Guid expenseId, Guid jobId, CancellationToken ct) => repository.RetryOcrAsync(tenant, entity, expenseId, jobId, ct);
    public Task<ExpenseOcrJobDto> CompleteOcrManuallyAsync(TenantId tenant, Guid entity, Guid expenseId, Guid jobId, CompleteExpenseOcrManuallyRequest request, CancellationToken ct) => repository.CompleteOcrManuallyAsync(tenant, entity, expenseId, jobId, request, ct);
    public Task<MissingReceiptDeclarationDto> DeclareMissingReceiptAsync(TenantId tenant, Guid actorId, Guid entity, Guid id, DeclareMissingReceiptRequest request, CancellationToken ct) => repository.DeclareMissingReceiptAsync(tenant, actorId, entity, id, request, ct);
    public Task<MissingReceiptDeclarationDto?> GetMissingReceiptDeclarationAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.GetMissingReceiptDeclarationAsync(tenant, entity, id, ct);
    public Task<Shared.Contracts.Platform.SignedPlatformFileDownload> CreateEvidenceDownloadAsync(TenantId tenant, Guid entity, Guid expenseId, Guid evidenceId, CancellationToken ct) => repository.CreateEvidenceDownloadAsync(tenant, entity, expenseId, evidenceId, ct);
    public Task<ExpenseParticipantDto> AddParticipantAsync(TenantId tenant, Guid entity, Guid id, AddExpenseParticipantRequest request, CancellationToken ct) => repository.AddParticipantAsync(tenant, entity, id, request, ct);
    public Task<IReadOnlyList<ExpenseParticipantDto>> ListParticipantsAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.ListParticipantsAsync(tenant, entity, id, ct);
    public Task<ExpensePolicyEvaluationDto> EvaluatePolicyAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct) => repository.EvaluatePolicyAsync(tenant, entity, id, ct);
    public Task<ExpenseApprovalDto> RequestApprovalAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, string? reason, CancellationToken ct) => repository.RequestApprovalAsync(tenant, actorId, membershipId, entity, id, reason, ct);
    public Task<ExpenseApprovalDto> DecideApprovalAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, ExpenseApprovalDecisionRequest request, CancellationToken ct) => repository.DecideApprovalAsync(tenant, actorId, membershipId, entity, id, request, ct);
    public Task<ExpensePolicyExceptionDto> RequestPolicyExceptionAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, RequestExpensePolicyExceptionRequest request, CancellationToken ct) => repository.RequestPolicyExceptionAsync(tenant, actorId, membershipId, entity, id, request, ct);
    public Task<ExpensePolicyExceptionDto> DecidePolicyExceptionAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, Guid exceptionId, DecideExpensePolicyExceptionRequest request, CancellationToken ct) => repository.DecidePolicyExceptionAsync(tenant, actorId, membershipId, entity, id, exceptionId, request, ct);
    public Task<ExpensePage<ExpensePolicyExceptionDto>> ListPolicyExceptionsAsync(TenantId tenant, Guid entity, Guid? expenseId, string? state, int page, int pageSize, CancellationToken ct) => repository.ListPolicyExceptionsAsync(tenant, entity, expenseId, state, page, pageSize, ct);
    public Task<ExpensePolicyDto> CreatePolicyAsync(TenantId tenant, CreateExpensePolicyRequest request, CancellationToken ct) => repository.CreatePolicyAsync(tenant, request, ct);
    public Task<ExpensePage<ExpensePolicyDto>> ListPoliciesAsync(TenantId tenant, Guid entity, string? status, string? search, int page, int pageSize, CancellationToken ct) => repository.ListPoliciesAsync(tenant, entity, status, search, page, pageSize, ct);
    public Task<ExpensePage<ExpensePolicyVersionDto>> ListPolicyVersionsAsync(TenantId tenant, Guid entity, Guid policyId, int page, int pageSize, CancellationToken ct) => repository.ListPolicyVersionsAsync(tenant, entity, policyId, page, pageSize, ct);
    public Task<ExpensePolicyVersionDto> CreatePolicyVersionAsync(TenantId tenant, Guid entity, Guid policyId, CreateExpensePolicyVersionRequest request, CancellationToken ct) => repository.CreatePolicyVersionAsync(tenant, entity, policyId, request, ct);
    public Task<ExpensePolicyVersionDto> PublishPolicyVersionAsync(TenantId tenant, Guid entity, Guid versionId, PublishExpensePolicyVersionRequest request, CancellationToken ct) => repository.PublishPolicyVersionAsync(tenant, entity, versionId, request, ct);
    public Task<ExpensePolicyVersionDto> RetirePolicyVersionAsync(TenantId tenant, Guid entity, Guid versionId, CancellationToken ct) => repository.RetirePolicyVersionAsync(tenant, entity, versionId, ct);
    public Task<ExpensePage<ExpenseReportDto>> ListReportsAsync(TenantId tenant, Guid entity, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListReportsAsync(tenant, entity, state, search, page, pageSize, ct);
    public Task<ExpenseReportDto?> GetReportAsync(TenantId tenant, Guid entity, Guid reportId, CancellationToken ct) => repository.GetReportAsync(tenant, entity, reportId, ct);
    public Task<string> ExportReportsCsvAsync(TenantId tenant, Guid entity, string? state, string? search, CancellationToken ct) => repository.ExportReportsCsvAsync(tenant, entity, state, search, ct);
    public Task<ExpenseExceptionSummaryDto> GetExceptionSummaryAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.GetExceptionSummaryAsync(tenant, entity, ct);
    public Task<int> ProcessReminderNotificationsAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ProcessReminderNotificationsAsync(tenant, entity, ct);
    public Task<ExpensePage<ExpenseSpendReportRowDto>> GetSpendReportAsync(TenantId tenant, Guid entity, string groupBy, DateOnly? from, DateOnly? to, string? search, int page, int pageSize, CancellationToken ct) => repository.GetSpendReportAsync(tenant, entity, groupBy, from, to, search, page, pageSize, ct);
    public Task<ExpenseReportDto> CreateReportAsync(TenantId tenant, CreateExpenseReportRequest request, CancellationToken ct) => repository.CreateReportAsync(tenant, request, ct);
    public Task<ExpenseReportItemDto> AddReportItemAsync(TenantId tenant, Guid entity, Guid reportId, AddExpenseReportItemRequest request, CancellationToken ct) => repository.AddReportItemAsync(tenant, entity, reportId, request, ct);
    public Task<ExpenseReportDto> RemoveReportItemAsync(TenantId tenant, Guid entity, Guid reportId, Guid expenseId, CancellationToken ct) => repository.RemoveReportItemAsync(tenant, entity, reportId, expenseId, ct);
    public Task<ExpensePage<ExpenseReportItemDto>> ListReportItemsAsync(TenantId tenant, Guid entity, Guid reportId, int page, int pageSize, CancellationToken ct) => repository.ListReportItemsAsync(tenant, entity, reportId, page, pageSize, ct);
    public Task<ExpenseReportDto> TransitionReportAsync(TenantId tenant, Guid entity, Guid reportId, ExpenseActionRequest request, string action, CancellationToken ct) => repository.TransitionReportAsync(tenant, entity, reportId, request, action, ct);
    public Task<IReadOnlyList<ExpenseReportHistoryDto>> ListReportHistoryAsync(TenantId tenant, Guid entity, Guid reportId, CancellationToken ct) => repository.ListReportHistoryAsync(tenant, entity, reportId, ct);
    public Task<ExpenseImportBatchDto> ImportExpensesAsync(TenantId tenant, ImportExpensesRequest request, CancellationToken ct) => repository.ImportExpensesAsync(tenant, request, ct);
    public Task<ExpenseImportBatchDto?> GetExpenseImportAsync(TenantId tenant, Guid entity, Guid batchId, CancellationToken ct) => repository.GetExpenseImportAsync(tenant, entity, batchId, ct);
    public Task<ExpensePage<ExpenseImportRowDto>> ListExpenseImportRowsAsync(TenantId tenant, Guid entity, Guid batchId, string? status, int page, int pageSize, CancellationToken ct) => repository.ListExpenseImportRowsAsync(tenant, entity, batchId, status, page, pageSize, ct);
    public Task<BusinessAdvanceDto> CreateAdvanceAsync(TenantId tenant, CreateBusinessAdvanceRequest request, CancellationToken ct) => repository.CreateAdvanceAsync(tenant, request, ct);
    public Task<ExpensePage<BusinessAdvanceDto>> ListAdvancesAsync(TenantId tenant, Guid entity, string? state, Guid? employeeId, bool overdue, int page, int pageSize, CancellationToken ct) => repository.ListAdvancesAsync(tenant, entity, state, employeeId, overdue, page, pageSize, ct);
    public Task<BusinessAdvanceDto> TransitionAdvanceAsync(TenantId tenant, Guid entity, Guid id, long version, string action, CancellationToken ct) => repository.TransitionAdvanceAsync(tenant, entity, id, version, action, ct);
    public Task<BusinessAdvanceDto> IssueAdvanceAsync(TenantId tenant, Guid entity, Guid id, Guid actorId, Guid membershipId, IssueBusinessAdvanceRequest request, CancellationToken ct) => repository.IssueAdvanceAsync(tenant, entity, id, actorId, membershipId, request, ct);
    public Task<BusinessAdvanceDto> ApplyAdvanceAsync(TenantId tenant, Guid entity, Guid id, ApplyBusinessAdvanceRequest request, CancellationToken ct) => repository.ApplyAdvanceAsync(tenant, entity, id, request, ct);
    public Task<BusinessAdvanceDto> ReturnAdvanceAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid id, ReturnBusinessAdvanceRequest request, CancellationToken ct) => repository.ReturnAdvanceAsync(tenant, actorId, membershipId, entity, id, request, ct);
    public Task<BusinessAdvanceWriteOffDto> RequestAdvanceWriteOffAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid advanceId, RequestBusinessAdvanceWriteOffRequest request, CancellationToken ct) => repository.RequestAdvanceWriteOffAsync(tenant, actorId, membershipId, entity, advanceId, request, ct);
    public Task<BusinessAdvanceWriteOffDto> DecideAdvanceWriteOffAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid entity, Guid advanceId, DecideBusinessAdvanceWriteOffRequest request, CancellationToken ct) => repository.DecideAdvanceWriteOffAsync(tenant, actorId, membershipId, entity, advanceId, request, ct);
    public Task<ExpenseCardTransactionDto> ImportCardTransactionAsync(TenantId tenant, Guid entity, ImportExpenseCardTransactionRequest request, CancellationToken ct) => repository.ImportCardTransactionAsync(tenant, entity, request, ct);
    public Task<ExpenseDto> CreateExpenseFromCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, CreateExpenseFromCardTransactionRequest request, CancellationToken ct) => repository.CreateExpenseFromCardTransactionAsync(tenant, entity, cardId, request, ct);
    public Task<ExpenseCardTransactionDto> ClearCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, CancellationToken ct) => repository.ClearCardTransactionAsync(tenant, entity, cardId, ct);
    public Task<ExpenseCardTransactionDto> IgnoreCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, CancellationToken ct) => repository.IgnoreCardTransactionAsync(tenant, entity, cardId, ct);
    public Task<ExpenseCardAdjustmentDto> RecordCardAdjustmentAsync(TenantId tenant, Guid entity, Guid cardId, RecordExpenseCardAdjustmentRequest request, CancellationToken ct) => repository.RecordCardAdjustmentAsync(tenant, entity, cardId, request, ct);
    public Task<ExpensePage<ExpenseCardAdjustmentDto>> ListCardAdjustmentsAsync(TenantId tenant, Guid entity, ExpenseCardAdjustmentFilter filter, int page, int pageSize, CancellationToken ct) => repository.ListCardAdjustmentsAsync(tenant, entity, filter, page, pageSize, ct);
    public Task<ExpensePage<ExpenseCardTransactionDto>> ListCardTransactionsAsync(TenantId tenant, Guid entity, string? state, string? search, int page, int pageSize, CancellationToken ct) => repository.ListCardTransactionsAsync(tenant, entity, state, search, page, pageSize, ct);
    public Task<ExpenseCardReconciliationDto> GetCardReconciliationAsync(TenantId tenant, Guid entity, DateOnly? from, DateOnly? to, CancellationToken ct) => repository.GetCardReconciliationAsync(tenant, entity, from, to, ct);
    public Task<ExpenseCardTransactionDto> MatchCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, MatchExpenseCardTransactionRequest request, CancellationToken ct) => repository.MatchCardTransactionAsync(tenant, entity, cardId, request, ct);
    public Task<ExpenseCardTransactionDto> UnmatchDraftCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, CancellationToken ct) => repository.UnmatchDraftCardTransactionAsync(tenant, entity, cardId, ct);
    public Task<ExpenseCardTransactionDto> AllocateCardTransactionAsync(TenantId tenant, Guid entity, Guid cardId, AllocateExpenseCardTransactionRequest request, CancellationToken ct) => repository.AllocateCardTransactionAsync(tenant, entity, cardId, request, ct);
    public Task<ExpenseCardTransactionDto> MarkCardTransactionPersonalAsync(TenantId tenant, Guid entity, Guid cardId, MarkExpenseCardPersonalRequest request, CancellationToken ct) => repository.MarkCardTransactionPersonalAsync(tenant, entity, cardId, request, ct);
    public Task<ExpensePage<ExpenseEmployeeRepaymentDto>> ListEmployeeRepaymentsAsync(TenantId tenant, Guid entity, Guid? employeeId, string? state, int page, int pageSize, CancellationToken ct) => repository.ListEmployeeRepaymentsAsync(tenant, entity, employeeId, state, page, pageSize, ct);
    public Task<ExpenseEmployeeRepaymentDto> SettleEmployeeRepaymentAsync(TenantId tenant, Guid entity, Guid repaymentId, Guid actorId, Guid membershipId, SettleEmployeeRepaymentRequest request, CancellationToken ct) => repository.SettleEmployeeRepaymentAsync(tenant, entity, repaymentId, actorId, membershipId, request, ct);
    public Task<MileageExpenseDetailDto> SetMileageDetailAsync(TenantId tenant, Guid entity, Guid expenseId, SetMileageDetailRequest request, CancellationToken ct) => repository.SetMileageDetailAsync(tenant, entity, expenseId, request, ct);
    public Task<MileageExpenseDetailDto?> GetMileageDetailAsync(TenantId tenant, Guid entity, Guid expenseId, CancellationToken ct) => repository.GetMileageDetailAsync(tenant, entity, expenseId, ct);
    public Task<MileageExpenseDetailDto> SetMileageDetailSelfAsync(TenantId tenant, Guid membershipId, Guid entity, Guid expenseId, SetMileageDetailRequest request, CancellationToken ct) => repository.SetMileageDetailSelfAsync(tenant, membershipId, entity, expenseId, request, ct);
    public Task<MileageExpenseDetailDto?> GetMileageDetailSelfAsync(TenantId tenant, Guid membershipId, Guid entity, Guid expenseId, CancellationToken ct) => repository.GetMileageDetailSelfAsync(tenant, membershipId, entity, expenseId, ct);
    public Task<PerDiemExpenseDetailDto> SetPerDiemDetailAsync(TenantId tenant, Guid entity, Guid expenseId, SetPerDiemDetailRequest request, CancellationToken ct) => repository.SetPerDiemDetailAsync(tenant, entity, expenseId, request, ct);
    public Task<PerDiemExpenseDetailDto> SetPerDiemDetailSelfAsync(TenantId tenant, Guid membershipId, Guid entity, Guid expenseId, SetPerDiemDetailRequest request, CancellationToken ct) => repository.SetPerDiemDetailSelfAsync(tenant, membershipId, entity, expenseId, request, ct);
    public Task<ExpenseRatePolicyDto> CreateRatePolicyAsync(TenantId tenant, CreateExpenseRatePolicyRequest request, CancellationToken ct) => repository.CreateRatePolicyAsync(tenant, request, ct);
    public Task<ExpenseRatePolicyDto> PublishRatePolicyAsync(TenantId tenant, Guid entity, Guid id, PublishExpenseRatePolicyRequest request, CancellationToken ct) => repository.PublishRatePolicyAsync(tenant, entity, id, request, ct);
    public Task<ExpensePage<ExpenseRatePolicyDto>> ListRatePoliciesAsync(TenantId tenant, Guid entity, string? kind, string? status, int page, int pageSize, CancellationToken ct) => repository.ListRatePoliciesAsync(tenant, entity, kind, status, page, pageSize, ct);
    public Task<ExpenseDimensionDto> SetDimensionAsync(TenantId tenant, Guid entity, Guid expenseId, SetExpenseDimensionRequest request, CancellationToken ct) => repository.SetDimensionAsync(tenant, entity, expenseId, request, ct);
    public Task<IReadOnlyList<ExpenseDimensionDto>> ListDimensionsAsync(TenantId tenant, Guid entity, Guid expenseId, CancellationToken ct) => repository.ListDimensionsAsync(tenant, entity, expenseId, ct);
    public Task<ExpenseReimbursementBatchDto> PrepareReimbursementBatchAsync(TenantId tenant, Guid entity, string currency, CancellationToken ct) => repository.PrepareReimbursementBatchAsync(tenant, entity, currency, ct);
    public Task<ExpenseReimbursementBatchDto> PayReimbursementBatchAsync(TenantId tenant, Guid entity, Guid batchId, Guid actorId, Guid membershipId, PayExpenseReimbursementBatchRequest request, CancellationToken ct) => repository.PayReimbursementBatchAsync(tenant, entity, batchId, actorId, membershipId, request.PaymentAccountId, request.Method, request.PaymentDate, request.PostingDate, request.Version, ct);
    public Task<IReadOnlyList<ExpenseReimbursementBatchDto>> ListReimbursementBatchesAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ListReimbursementBatchesAsync(tenant, entity, ct);
}
