using Modules.Expenses.Repositories;
using Modules.Expenses.DTOs;
using Modules.Ledger.Repositories;
using Modules.Ledger.Services;
using Core.Transactions;
using Core.Services;
using Modules.Expenses.Services;
using Modules.FinanceBase.Repositories;
using Modules.FinanceBase.Services;
using Npgsql;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Payments;
using Shared.Contracts.Platform;
using Shared.Contracts.Tax;
using Shared.Contracts.Ledger;
using Xunit;
using System.Text.Json;
using System.Globalization;
using System.Net;
using System.Diagnostics;
using System.Text;

namespace Modules.Expenses.Tests;

public sealed class ExpensesPostgresIntegrationTests
{
    private static readonly Guid Atlas = Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b");
    private static readonly Guid Delta = Guid.Parse("3f93b180-d6a9-3e50-9c92-6be0607e96eb");

    [ExpensesFinancialPostgresFact]
    public async Task FinalizationPersistsAuthoritativeFinanceBaseContextAndBaseAmount()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var financeRepository = new FinanceBaseRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var financeBase = new FinanceBaseCapabilities(financeRepository, financialRead, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System)),
            approvals: new TestApprovalCapability(), financeBase: financeBase);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D"));
        await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "FinanceBase context", new(2026, 10, 18), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://expenses/finbase-context"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approvedVersion = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        var finalized = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approvedVersion), "finalize", default);
        Assert.Equal("Posted", finalized.AccountingState);

        await using var persisted = new NpgsqlCommand("select base_currency_code,base_amount,financial_context_snapshot->>'TransactionCurrencyCode',financial_context_snapshot->'RoundingPolicy'->>'MoneyScale' from business_expenses.expense where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection);
        persisted.Parameters.AddWithValue(Atlas); persisted.Parameters.AddWithValue(entity); persisted.Parameters.AddWithValue(created.Id);
        await using var reader = await persisted.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("EGP", reader.GetString(0).Trim());
        Assert.Equal(125m, reader.GetDecimal(1));
        Assert.Equal("EGP", reader.GetString(2));
        Assert.False(reader.IsDBNull(3));
    }

    [ExpensesFinancialPostgresFact]
    public async Task ForeignCurrencyExpenseUsesApprovedFinanceBaseRateInLedger()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var financeRepository = new FinanceBaseRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var financeBase = new FinanceBaseCapabilities(financeRepository, financialRead, TimeProvider.System);
        var ledger = new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), approvals: new TestApprovalCapability(), financeBase: financeBase);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expenseDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var approvedRate = Convert.ToDecimal(await ScalarAsync(connection, "select rate from foundation_finbase.exchange_rate where tenant_id=$1 and legal_entity_id=$2 and from_currency='USD' and to_currency='EGP' and purpose='Accounting' and status='Approved' and effective_date <= $3 order by effective_date desc limit 1", Atlas, entity, expenseDate), CultureInfo.InvariantCulture);
        Assert.True(approvedRate > 0m);
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Foreign currency claim", expenseDate, 10m, "USD", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://expenses/fx-context"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approvedVersion = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        var finalized = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approvedVersion), "finalize", default);

        await using var persisted = new NpgsqlCommand("select e.base_currency_code,e.base_amount,l.currency_code,l.transaction_debit,l.base_debit,l.exchange_rate from business_expenses.expense e join finance_ledger.journal_entry j on j.id=e.ledger_entry_id join finance_ledger.journal_entry_line l on l.journal_entry_id=j.id and l.sequence_no=1 where e.tenant_id=$1 and e.legal_entity_id=$2 and e.id=$3", connection);
        persisted.Parameters.AddWithValue(Atlas); persisted.Parameters.AddWithValue(entity); persisted.Parameters.AddWithValue(created.Id);
        await using var reader = await persisted.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("EGP", reader.GetString(0).Trim());
        Assert.Equal(Math.Round(10m * approvedRate, 2, MidpointRounding.AwayFromZero), reader.GetDecimal(1));
        Assert.Equal("USD", reader.GetString(2));
        Assert.Equal(10m, reader.GetDecimal(3));
        Assert.Equal(reader.GetDecimal(1), reader.GetDecimal(4));
        Assert.Equal(approvedRate, reader.GetDecimal(5));
        Assert.Equal("Posted", finalized.AccountingState);
    }

    [ExpensesFinancialPostgresFact]
    public async Task FinalizationPersistsTaxEngineEvidenceWithoutChangingLedgerGrossAmount()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var tax = new RecordingTaxCapability();
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)),
            approvals: new TestApprovalCapability(), tax: tax);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Tax evidence", new(2026, 10, 19), 100m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://expenses/tax-evidence"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approvedVersion = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approvedVersion), "finalize", default);
        Assert.True(tax.Called);
        await using var persisted = new NpgsqlCommand("select tax_amount,tax_snapshot->'result'->>'RuleSetVersion' from business_expenses.expense where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection);
        persisted.Parameters.AddWithValue(Atlas); persisted.Parameters.AddWithValue(entity); persisted.Parameters.AddWithValue(created.Id);
        await using var reader = await persisted.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(14m, reader.GetDecimal(0));
        Assert.Equal("expense-tax-v1", reader.GetString(1));
    }

    [ExpensesPostgresFact]
    public async Task SeededEmployeeExpenseHasSingleReimbursementObligation()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var setContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection);
        setContext.Transaction = transaction;
        setContext.Parameters.AddWithValue(Atlas.ToString("D"));
        await setContext.ExecuteNonQueryAsync();
        await using var command = new NpgsqlCommand("select count(*), coalesce(sum(amount),0) from business_expenses.expense_reimbursement_obligation where tenant_id=$1 and status in ('Pending', 'Settled') and amount=320", connection);
        command.Transaction = transaction;
        command.Parameters.AddWithValue(Atlas);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(1, reader.GetInt64(0));
        Assert.Equal(320m, reader.GetDecimal(1));
    }

    [ExpensesPostgresFact]
    public async Task ReportDetailReadIsEntityScopedAndReturnsAuthoritativePersistedData()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var report = await repository.CreateReportAsync(new(Atlas), new(entity, null, $"Detail acceptance {Guid.CreateVersion7():N}"), default);
        var detail = await repository.GetReportAsync(new(Atlas), entity, report.Id, default);
        Assert.NotNull(detail);
        Assert.Equal(report.Id, detail!.Id);
        Assert.Equal(report.Title, detail.Title);
        Assert.Equal(report.TotalAmount, detail.TotalAmount);

        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D"));
        await context.ExecuteNonQueryAsync();
        var otherEntity = (Guid)(await ScalarAsync(connection, "select id from platform.legal_entity where tenant_id=$1 and id<>$2 and status='Active' order by id limit 1", Atlas, entity) ?? throw new InvalidOperationException("Atlas requires a second legal entity for scope acceptance."));
        Assert.Null(await repository.GetReportAsync(new(Atlas), otherEntity, report.Id, default));
    }

    [ExpensesPostgresFact]
    public async Task FinanceWorkbenchReadModelsAreBoundedAndCsvEscapesAuthoritativeReportData()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var report = await repository.CreateReportAsync(new(Atlas), new(entity, null, $"Workbench, \"{Guid.CreateVersion7():N}\""), default);

        var page = await repository.ListReportsAsync(new(Atlas), entity, null, "Workbench", 1, 1000, default);
        Assert.True(page.PageSize <= 200);
        Assert.Contains(page.Items, item => item.Id == report.Id && item.Title == report.Title);

        var csv = await repository.ExportReportsCsvAsync(new(Atlas), entity, null, "Workbench", default);
        Assert.Contains("id,title,state,total_amount,currency_code,created_at", csv, StringComparison.Ordinal);
        Assert.Contains("\"Workbench, \"\"", csv, StringComparison.Ordinal);

        var summary = await repository.GetExceptionSummaryAsync(new(Atlas), entity, default);
        Assert.True(summary.PendingApproval >= 0);
        Assert.True(summary.MissingEvidence >= 0);
        Assert.True(summary.OutstandingAdvances >= 0);
    }

    [ExpensesPostgresFact]
    public async Task ExpenseListQueryHasScopedIndexAndBoundedPlan()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D"));
        await context.ExecuteNonQueryAsync();
        await using var index = new NpgsqlCommand("select exists(select 1 from pg_indexes where schemaname='business_expenses' and tablename='expense' and indexname='ix_expenses_expense_list')", connection);
        Assert.True((bool)(await index.ExecuteScalarAsync())!);
        await using var setting = new NpgsqlCommand("set enable_seqscan=off", connection);
        await setting.ExecuteNonQueryAsync();
        await using var planner = new NpgsqlCommand("explain (format json) select id from business_expenses.expense where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b'::uuid and legal_entity_id='aad8a34b-344c-9e5b-8d58-57f182fc6528'::uuid order by created_at desc,id desc offset 0 limit 50", connection);
        var plan = (string)(await planner.ExecuteScalarAsync() ?? string.Empty);
        Assert.True(plan.Contains("ix_expenses_expense_list", StringComparison.Ordinal) || plan.Contains("ix_expenses_expense_state", StringComparison.Ordinal));
    }

    [ExpensesPostgresFact]
    public async Task ExpenseListPaginationIsStableFilteredAndDuplicateFreeWithSmallDataset()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var marker = $"Pagination-{Guid.CreateVersion7():N}";
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D"));
        await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;

        for (var i = 1; i <= 3; i++)
            await repository.CreateAsync(new(Atlas), new(entity, Guid.CreateVersion7(), $"{marker}-{i}", new(2026, 11, i), i * 10m, "EGP", "EmployeePaid", categoryVersion), default);

        var first = await repository.ListAsync(new(Atlas), entity, null, null, marker, 1, 2, default);
        var second = await repository.ListAsync(new(Atlas), entity, null, null, marker, 2, 2, default);
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(2, first.Items.Count);
        Assert.Single(second.Items);
        Assert.Empty(first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
        Assert.Equal(3, first.Items.Select(x => x.Id).Concat(second.Items.Select(x => x.Id)).Distinct().Count());
        Assert.All(first.Items.Concat(second.Items), item => Assert.StartsWith(marker, item.MerchantName, StringComparison.Ordinal));

        var clamped = await repository.ListAsync(new(Atlas), entity, null, null, marker, 1, 1000, default);
        Assert.Equal(200, clamped.PageSize);
        Assert.Equal(3, clamped.Items.Count);
    }

    [ExpensesPostgresFact]
    public async Task RuntimeTenantContextCannotReadOtherTenantExpenses()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var setContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection);
        setContext.Transaction = transaction;
        setContext.Parameters.AddWithValue(Delta.ToString("D"));
        await setContext.ExecuteNonQueryAsync();
        await using var command = new NpgsqlCommand("select count(*) from business_expenses.expense where tenant_id=$1", connection);
        command.Transaction = transaction;
        command.Parameters.AddWithValue(Atlas);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(0, reader.GetInt64(0));
    }

    [ExpensesPostgresFact]
    public async Task CategoryCanBeArchivedWithoutDestroyingHistoricalVersions()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var category = await repository.CreateCategoryAsync(new(Atlas), new(entity, $"ARCH-{Guid.CreateVersion7():N}", "Archive acceptance"), default);
        var draftVersion = await repository.CreateCategoryVersionAsync(new(Atlas), entity, category.Id, new(true, null, new(2026, 1, 1), null), default);
        var publishedVersion = await repository.PublishCategoryVersionAsync(new(Atlas), entity, draftVersion.Id, new(), default);
        var archived = await repository.ArchiveCategoryAsync(new(Atlas), entity, category.Id, default);
        Assert.Equal("Archived", archived.Status);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.CreateAsync(new(Atlas), new(entity, null, "Archived category expense", new(2026, 10, 1), 10m, "EGP", "EmployeePaid", publishedVersion.Id), default));
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.CreateCategoryVersionAsync(new(Atlas), entity, category.Id, new(true, null, new(2027, 1, 1), null), default));
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_category where tenant_id=$1 and id=$2 and status='Archived'", Atlas, category.Id));
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.ArchiveCategoryAsync(new(Atlas), entity, category.Id, default));
    }

    [ExpensesPostgresFact]
    public async Task PublishedPolicyVersionCanBeRetiredWithoutChangingItsRules()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"RET-{Guid.CreateVersion7():N}", "Retirement acceptance"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":900}");
        var version = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2026, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, version.Id, new(), default);
        var retired = await repository.RetirePolicyVersionAsync(new(Atlas), entity, version.Id, default);
        Assert.Equal("Retired", retired.Status);
        Assert.Equal(900m, retired.Rules.GetProperty("maxAmount").GetDecimal());
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.RetirePolicyVersionAsync(new(Atlas), entity, version.Id, default));
    }

    [ExpensesFinancialPostgresFact]
    public async Task FinalizationPostsExpenseAndReversalToLedgerExactlyOnce()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var ledgerRepository = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledgerRepository), approvals: new TestApprovalCapability());
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "اختبار مالي", new(2026, 10, 12), 125m, "EGP", "EmployeePaid", categoryVersion, "رحلة عميل", "اختبار الترحيل"), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://expenses/test-receipt"), default);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='evidence.attached'", Atlas, created.Id));
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approvedVersion = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        var finalized = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approvedVersion), "finalize", default);
        Assert.Equal("Posted", finalized.AccountingState);
        Assert.Equal("ReimbursementPending", finalized.SettlementState);
        var report = await repository.CreateReportAsync(new(Atlas), new(entity, null, "October finance report", "EGP"), default);
        var reportItem = await repository.AddReportItemAsync(new(Atlas), entity, report.Id, new(finalized.Id, 125m), default);
        Assert.Equal(finalized.Id, reportItem.ExpenseId);
        var reportItems = await repository.ListReportItemsAsync(new(Atlas), entity, report.Id, 1, 10, default);
        Assert.Single(reportItems.Items);
        var emptiedReport = await repository.RemoveReportItemAsync(new(Atlas), entity, report.Id, finalized.Id, default);
        Assert.Equal(0m, emptiedReport.TotalAmount);
        await repository.AddReportItemAsync(new(Atlas), entity, report.Id, new(finalized.Id, 125m), default);
        Assert.Contains((await repository.ListReportsAsync(new(Atlas), entity, "Draft", "October finance", 1, 10, default)).Items, item => item.TotalAmount == 125m);
        var currentReport = (await repository.ListReportsAsync(new(Atlas), entity, "Draft", "October finance", 1, 10, default)).Items.Single(item => item.Id == report.Id);
        var submittedReport = await repository.TransitionReportAsync(new(Atlas), entity, report.Id, new(currentReport.Version), "submit", default);
        var approvedReport = await repository.TransitionReportAsync(new(Atlas), entity, report.Id, new(submittedReport.Version), "approve", default);
        var finalizedReport = await repository.TransitionReportAsync(new(Atlas), entity, report.Id, new(approvedReport.Version), "finalize", default);
        Assert.Equal("Finalized", finalizedReport.State);
        Assert.Equal(3, (await repository.ListReportHistoryAsync(new(Atlas), entity, report.Id, default)).Count);
        var posted = await ReadPostingAsync(connection, finalized.Id);
        Assert.Equal(1, posted.EntryCount);
        Assert.Equal(125m, posted.Debit);
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and causation_id=$2 and message_type='ExpenseFinalizedV1'", Atlas, finalized.Id));
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and causation_id=$2 and message_type='ExpenseReimbursementRequestedV1'", Atlas, finalized.Id));
        Assert.Equal(125m, posted.Credit);
        var reversed = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(finalized.Version, "Duplicate claim correction"), "reverse", default);
        Assert.Equal("Reversed", reversed.ExpenseState);
        Assert.Equal("Reversed", reversed.AccountingState);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from finance_ledger.journal_entry_reversal r join business_expenses.expense e on e.tenant_id=$1 and e.id=$2 and r.original_entry_id=e.ledger_entry_id", Atlas, created.Id));
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://expenses/late-receipt"), default));
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.DeclareMissingReceiptAsync(new(Atlas), Guid.NewGuid(), entity, created.Id, new("Late declaration"), default));
    }

    [ExpensesFinancialPostgresFact]
    public async Task BudgetReversalRecoversAfterLedgerCommitBeforePlanningCorrection()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION")!;
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? connectionString;
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var ledger = new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var bucketId = Guid.CreateVersion7();
        var policyId = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();
        var functionName = $"bc01_expense_fail_{Guid.CreateVersion7():N}";
        var triggerName = $"bc01_expense_trigger_{Guid.CreateVersion7():N}";
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync(); await SetTenantAsync(admin, Atlas);
        var planVersion = (Guid)(await ScalarAsync(admin, "select id from business_planning.plan_version where tenant_id=$1 and state='Published' order by id limit 1", Atlas))!;
        var categoryVersion = (Guid)(await ScalarAsync(admin, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var dimensionKey = $"{{\"categoryVersionId\":\"{categoryVersion:D}\",\"costCategory\":\"{bucketId:D}\"}}";
        await ExecuteAsync(admin, "insert into business_planning.budget_control_policy(tenant_id,id,legal_entity_id,name,mode,basis,threshold_percent,active,control_horizon,carryforward_mode,negative_budget_allowed,shadow_mode,opening_reconciled,effective_from) values($1,$2,$3,'BC01 expense recovery','Warn','ActualOpenCommitmentProposed',100,true,'Monthly','None',false,false,true,'2026-11-01')", Atlas, policyId, entity);
        await ExecuteAsync(admin, "insert into business_planning.budget_control_bucket(tenant_id,id,policy_id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,original_budget,currency_code) values($1,$2,$3,$4,$5,'2026-11-01','OPEX',$6::jsonb,100000,'EGP')", Atlas, bucketId, policyId, planVersion, entity, dimensionKey);
        await ExecuteAsync(admin, "insert into business_planning.budget_control_owner_reconciliation(tenant_id,id,bucket_id,state,source_count,expected_actual,expected_commitment,expected_precommitment,discrepancy_amount,source_watermark,completed_at,requested_by) values($1,$2,$3,'Succeeded',0,0,0,0,0,'bc01-expense-recovery-fixture',now(),$4)", Atlas, Guid.CreateVersion7(), bucketId, actor);
        await admin.CloseAsync();

        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), approvals: new TestApprovalCapability(), budgetControl: new Modules.Planning.PlanningBudgetControlCapability());
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "BC01 reversal recovery", new(2026, 11, 12), 30000m, "EGP", "EmployeePaid", categoryVersion, CostCategory: bucketId.ToString("D"), BudgetBucketId: bucketId), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://bc01-expense-recovery"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approved = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        var finalized = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approved), "finalize", default);
        Assert.Equal("Posted", finalized.AccountingState);
        Assert.Equal(30000m, await ScalarAsync(adminConnectionString, "select actual_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", Atlas, bucketId));

        try
        {
            await using (var failureConnection = new NpgsqlConnection(adminConnectionString))
            {
                await failureConnection.OpenAsync(); await SetTenantAsync(failureConnection, Atlas);
                await ExecuteAsync(failureConnection, $"create or replace function public.{functionName}() returns trigger language plpgsql as $$ begin raise exception 'bc01_planning_correction_injected_failure'; end; $$;");
                await ExecuteAsync(failureConnection, $"create trigger {triggerName} before insert on business_planning.budget_consumption_fact for each row execute function public.{functionName}();");
            }
            var reversalFailure = await Record.ExceptionAsync(() => repository.TransitionAsync(new(Atlas), entity, created.Id, new(finalized.Version, "BC01 recovery failure"), "reverse", default));
            Assert.NotNull(reversalFailure);
            Assert.True(reversalFailure!.ToString().Contains("bc01_planning_correction_injected_failure", StringComparison.Ordinal), reversalFailure.ToString());
            var pending = await repository.GetAsync(new(Atlas), entity, created.Id, default);
            Assert.NotNull(pending); Assert.Equal("ReversalPending", pending!.AccountingState);
            Assert.Equal("Failed", await ScalarAsync(adminConnectionString, "select state from business_expenses.expense_budget_reversal_intent where tenant_id=$1 and expense_id=$2", Atlas, created.Id));
            var ledgerEntryId = (Guid)(await ScalarAsync(adminConnectionString, "select ledger_entry_id from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, created.Id))!;
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, "select count(*) from finance_ledger.journal_entry_reversal where tenant_id=$1 and original_entry_id=$2", Atlas, ledgerEntryId), CultureInfo.InvariantCulture));
            Assert.Equal(30000m, await ScalarAsync(adminConnectionString, "select actual_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", Atlas, bucketId));

            await using (var dropConnection = new NpgsqlConnection(adminConnectionString))
            {
                await dropConnection.OpenAsync(); await SetTenantAsync(dropConnection, Atlas);
                await ExecuteAsync(dropConnection, $"drop trigger {triggerName} on business_planning.budget_consumption_fact");
            }
            var recovered = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(pending.Version, "BC01 recovery retry"), "reverse", default);
            Assert.Equal("Reversed", recovered.ExpenseState); Assert.Equal("Reversed", recovered.AccountingState);
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, "select count(*) from finance_ledger.journal_entry_reversal where tenant_id=$1 and original_entry_id=$2", Atlas, ledgerEntryId), CultureInfo.InvariantCulture));
            Assert.Equal("Completed", await ScalarAsync(adminConnectionString, "select state from business_expenses.expense_budget_reversal_intent where tenant_id=$1 and expense_id=$2", Atlas, created.Id));
            Assert.Equal(0m, await ScalarAsync(adminConnectionString, "select actual_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", Atlas, bucketId));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(adminConnectionString); await cleanup.OpenAsync(); await SetTenantAsync(cleanup, Atlas);
            await ExecuteAsync(cleanup, $"drop trigger if exists {triggerName} on business_planning.budget_consumption_fact");
            await ExecuteAsync(cleanup, $"drop function if exists public.{functionName}()");
        }
    }

    [ExpensesFinancialPostgresFact]
    public async Task BudgetReversalLedgerFailureLeavesRetryableIntent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION")!;
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? connectionString;
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var ledger = new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var bucketId = Guid.CreateVersion7();
        var policyId = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var admin = new NpgsqlConnection(adminConnectionString); await admin.OpenAsync(); await SetTenantAsync(admin, Atlas);
        var planVersion = (Guid)(await ScalarAsync(admin, "select id from business_planning.plan_version where tenant_id=$1 and state='Published' order by id limit 1", Atlas))!;
        var categoryVersion = (Guid)(await ScalarAsync(admin, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var dimensionKey = $"{{\"categoryVersionId\":\"{categoryVersion:D}\",\"costCategory\":\"{bucketId:D}\"}}";
        await ExecuteAsync(admin, "insert into business_planning.budget_control_policy(tenant_id,id,legal_entity_id,name,mode,basis,threshold_percent,active,control_horizon,carryforward_mode,negative_budget_allowed,shadow_mode,opening_reconciled,effective_from) values($1,$2,$3,$4,'Warn','ActualOpenCommitmentProposed',100,true,'Monthly','None',false,false,true,'2026-11-01')", Atlas, policyId, entity, $"BC01 expense ledger failure {bucketId:N}");
        await ExecuteAsync(admin, "insert into business_planning.budget_control_bucket(tenant_id,id,policy_id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,original_budget,currency_code) values($1,$2,$3,$4,$5,'2026-11-01','OPEX',$6::jsonb,100000,'EGP')", Atlas, bucketId, policyId, planVersion, entity, dimensionKey);
        await ExecuteAsync(admin, "insert into business_planning.budget_control_owner_reconciliation(tenant_id,id,bucket_id,state,source_count,expected_actual,expected_commitment,expected_precommitment,discrepancy_amount,source_watermark,completed_at,requested_by) values($1,$2,$3,'Succeeded',0,0,0,0,0,$4,now(),$5)", Atlas, Guid.CreateVersion7(), bucketId, $"bc01-expense-ledger-failure-{bucketId:N}", actor);
        await admin.CloseAsync();

        var planning = new Modules.Planning.PlanningBudgetControlCapability();
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), approvals: new TestApprovalCapability(), budgetControl: planning);
        var created = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "BC01 ledger failure recovery", new(2026, 11, 12), 30000m, "EGP", "EmployeePaid", categoryVersion, CostCategory: bucketId.ToString("D"), BudgetBucketId: bucketId), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, created.Id, new("Receipt", "file://bc01-expense-ledger-failure"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(created.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, created.Id, default);
        var approved = await ApproveAsync(repository, new(Atlas), entity, created.Id, submitted.Version);
        var finalized = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(approved), "finalize", default);

        var failing = new ExpenseRepository(dataSource, coordinator, new FailingReverseLedgerPostingCapability(), approvals: new TestApprovalCapability(), budgetControl: planning);
        var failure = await Record.ExceptionAsync(() => failing.TransitionAsync(new(Atlas), entity, created.Id, new(finalized.Version, "BC01 ledger failure"), "reverse", default));
        Assert.NotNull(failure);
        Assert.Contains("bc01_ledger_reversal_injected_failure", failure!.ToString(), StringComparison.Ordinal);
        var pending = await repository.GetAsync(new(Atlas), entity, created.Id, default);
        Assert.Equal("ReversalPending", pending!.AccountingState);
        var ledgerEntryId = (Guid)(await ScalarAsync(adminConnectionString, "select ledger_entry_id from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, created.Id))!;
        Assert.Equal("Failed", await ScalarAsync(adminConnectionString, "select state from business_expenses.expense_budget_reversal_intent where tenant_id=$1 and expense_id=$2", Atlas, created.Id));
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(adminConnectionString, "select count(*) from finance_ledger.journal_entry_reversal where tenant_id=$1 and original_entry_id=$2", Atlas, ledgerEntryId), CultureInfo.InvariantCulture));
        Assert.Equal(30000m, await ScalarAsync(adminConnectionString, "select actual_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", Atlas, bucketId));

        var recovered = await repository.TransitionAsync(new(Atlas), entity, created.Id, new(pending.Version, "BC01 ledger failure retry"), "reverse", default);
        Assert.Equal("Reversed", recovered.ExpenseState);
        Assert.Equal("Reversed", recovered.AccountingState);
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, "select count(*) from finance_ledger.journal_entry_reversal where tenant_id=$1 and original_entry_id=$2", Atlas, ledgerEntryId), CultureInfo.InvariantCulture));
        Assert.Equal("Completed", await ScalarAsync(adminConnectionString, "select state from business_expenses.expense_budget_reversal_intent where tenant_id=$1 and expense_id=$2", Atlas, created.Id));
        Assert.Equal(0m, await ScalarAsync(adminConnectionString, "select actual_total from business_planning.budget_control_bucket where tenant_id=$1 and id=$2", Atlas, bucketId));
    }

    [ExpensesPostgresFact]
    public async Task TypedMileageAndPersonalCardRepaymentRemainReproducibleAndIdempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: new TestApprovalCapability());
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var employee = Guid.NewGuid();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var mileagePolicy = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "Mileage", new(2026, 1, 1), null, "EGP", 7.5m, "Car"), default);
        mileagePolicy = await repository.PublishRatePolicyAsync(new(Atlas), entity, mileagePolicy.Id, new(), default);
        var mileageExpense = await repository.CreateAsync(new(Atlas), new(entity, employee, "Mileage", new(2026, 10, 13), 1m, "EGP", "EmployeePaid", categoryVersion), default);
        var mileage = await repository.SetMileageDetailAsync(new(Atlas), entity, mileageExpense.Id, new(100m, 0m, "KM", "Car", null, mileagePolicy.Id), default);
        Assert.Equal(750m, mileage.CalculatedAmount);
        Assert.Equal(750m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, mileageExpense.Id))!);
        var dimension = await repository.SetDimensionAsync(new(Atlas), entity, mileageExpense.Id, new("COST_CENTER", "CC-001"), default);
        Assert.Equal("CC-001", dimension.ValueCode);
        Assert.Single(await repository.ListDimensionsAsync(new(Atlas), entity, mileageExpense.Id, default));

        var providerReference = $"provider-acceptance-{Guid.CreateVersion7():N}";
        var card = await repository.ImportCardTransactionAsync(new(Atlas), entity, new(providerReference, "Hotel", new(2026, 10, 13), 210m), default);
        var personal = await repository.MarkCardTransactionPersonalAsync(new(Atlas), entity, card.Id, new(employee), default);
        Assert.Equal("Personal", personal.State);
        await repository.MarkCardTransactionPersonalAsync(new(Atlas), entity, card.Id, new(employee), default);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.MarkCardTransactionPersonalAsync(new(Atlas), entity, card.Id, new(Guid.CreateVersion7()), default));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_employee_repayment where tenant_id=$1 and source_reference=$2", Atlas, $"corporate-card:{card.Id:D}"));
        Assert.Equal(210m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense_employee_repayment where tenant_id=$1 and source_reference=$2", Atlas, $"corporate-card:{card.Id:D}"))!);
        var cardPage = await repository.ListCardTransactionsAsync(new(Atlas), entity, "Personal", providerReference, 1, 1, default);
        Assert.Equal(1, cardPage.TotalCount);
        Assert.Single(cardPage.Items);
        var repaymentPage = await repository.ListEmployeeRepaymentsAsync(new(Atlas), entity, employee, "Requested", 1, 10, default);
        Assert.True(repaymentPage.TotalCount >= 1);
        var repositoryWithAdvancePayments = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), advancePayments: new TestAdvancePaymentCapability(), approvals: new TestApprovalCapability());
        var advance = await repositoryWithAdvancePayments.CreateAdvanceAsync(new(Atlas), new(entity, employee, "سلفة رحلة", 500m), default);
        advance = await repositoryWithAdvancePayments.TransitionAdvanceAsync(new(Atlas), entity, advance.Id, advance.Version, "approve", default);
        var advanceAccount = Guid.NewGuid();
        advance = await repositoryWithAdvancePayments.IssueAdvanceAsync(new(Atlas), entity, advance.Id, Guid.NewGuid(), Guid.NewGuid(), new(advanceAccount, "BankTransfer", 500m, new(2026, 10, 14), new(2026, 10, 14), advance.Version), default);
        var merchant = $"Advance expense {advance.Id:N}";
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"ADV-{advance.Id:N}", "Advance approval"), default);
        using var rules = JsonDocument.Parse(JsonSerializer.Serialize(new { requiresApproval = true, merchantNames = new[] { merchant } }));
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2026, 10, 14)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, policyVersion.Id, new(), default);
        var advanceExpense = await repositoryWithAdvancePayments.CreateAsync(new(Atlas), new(entity, employee, merchant, new(2026, 10, 14), 300m, "EGP", "Advance", categoryVersion), default);
        await repositoryWithAdvancePayments.AddEvidenceAsync(new(Atlas), entity, advanceExpense.Id, new("Receipt", "file://expenses/advance"), default);
        var submitted = await repositoryWithAdvancePayments.TransitionAsync(new(Atlas), entity, advanceExpense.Id, new(advanceExpense.Version), "submit", default);
        await ApproveAsync(repositoryWithAdvancePayments, new(Atlas), entity, advanceExpense.Id, submitted.Version);
        advance = await repositoryWithAdvancePayments.ApplyAdvanceAsync(new(Atlas), entity, advance.Id, new(advanceExpense.Id, 300m), default);
        Assert.Equal(300m, advance.AppliedAmount);
        advance = await repositoryWithAdvancePayments.ReturnAdvanceAsync(new(Atlas), Guid.CreateVersion7(), Guid.CreateVersion7(), entity,
            advance.Id, new(200m, advance.Version, advanceAccount, "BankTransfer", new(2026, 10, 14), new(2026, 10, 14)), default);
        Assert.Equal("Settled", advance.State);
        var advancePage = await repository.ListAdvancesAsync(new(Atlas), entity, "Settled", employee, false, 1, 10, default);
        Assert.True(advancePage.TotalCount >= 1);
        var summary = await repository.GetExceptionSummaryAsync(new(Atlas), entity, default);
        Assert.True(summary.PersonalRepaymentDue >= 1);
        Assert.True(summary.OutstandingAdvances >= 0);
        var repayment = repaymentPage.Items.Single(item => item.SourceReference == $"corporate-card:{card.Id:D}");
        var mismatchedPaymentRepository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)),
            repaymentPayments: new MismatchedRepaymentPaymentCapability());
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => mismatchedPaymentRepository.SettleEmployeeRepaymentAsync(new(Atlas), entity, repayment.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), new(Guid.CreateVersion7(), "Cash", repayment.Amount, new(2026, 10, 14), new(2026, 10, 14), repayment.Version), default));
        Assert.Equal("Failed", (await mismatchedPaymentRepository.ListEmployeeRepaymentsAsync(new(Atlas), entity, employee, "Failed", 1, 10, default)).Items.Single(item => item.Id == repayment.Id).State);
    }

    [ExpensesPostgresFact]
    public async Task AdvanceCannotBeSettledBeforeIssuedFundsAreAppliedOrReturned()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: new TestApprovalCapability());
        var advance = await repository.CreateAdvanceAsync(new(Atlas), new(Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528"), Guid.NewGuid(), "Guarded settlement", 90m), default);
        advance = await repository.TransitionAdvanceAsync(new(Atlas), advance.LegalEntityId, advance.Id, advance.Version, "approve", default);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAdvanceAsync(new(Atlas), advance.LegalEntityId, advance.Id, advance.Version, "settle", default));
    }

    [ExpensesFinancialPostgresFact]
    public async Task CrossCurrencyAdvanceApplicationUsesFinanceBaseSnapshotAndIsIdempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var financeRepository = new FinanceBaseRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var financeBase = new FinanceBaseCapabilities(financeRepository, financialRead, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System)),
            advancePayments: new TestAdvancePaymentCapability(), approvals: new TestApprovalCapability(), financeBase: financeBase);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var employee = Guid.NewGuid();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var businessDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var usdToEgp = Convert.ToDecimal(await ScalarAsync(connection, "select rate from foundation_finbase.exchange_rate where tenant_id=$1 and legal_entity_id=$2 and from_currency='USD' and to_currency='EGP' and purpose='Accounting' and status='Approved' and effective_date <= $3 order by effective_date desc limit 1", Atlas, entity, businessDate), CultureInfo.InvariantCulture);
        Assert.True(usdToEgp > 0m);

        var advance = await repository.CreateAdvanceAsync(new(Atlas), new(entity, employee, "International travel advance", 100m, "USD", businessDate.AddDays(30)), default);
        advance = await repository.TransitionAdvanceAsync(new(Atlas), entity, advance.Id, advance.Version, "approve", default);
        advance = await repository.IssueAdvanceAsync(new(Atlas), entity, advance.Id, Guid.NewGuid(), Guid.NewGuid(), new(Guid.NewGuid(), "BankTransfer", 100m, businessDate, businessDate, advance.Version), default);

        var expense = await repository.CreateAsync(new(Atlas), new(entity, employee, "Local travel paid from USD advance", businessDate, 250m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, expense.Id, new("Receipt", "file://expenses/cross-currency-advance"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, expense.Id, new(expense.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Atlas), entity, expense.Id, default);
        await ApproveAsync(repository, new(Atlas), entity, expense.Id, submitted.Version);

        var expectedEquivalent = Math.Round(250m / usdToEgp, 2, MidpointRounding.AwayFromZero);
        advance = await repository.ApplyAdvanceAsync(new(Atlas), entity, advance.Id, new(expense.Id, 250m, "EGP", expectedEquivalent, 1m / usdToEgp, "FinanceBase:Accounting"), default);
        Assert.Equal(expectedEquivalent, advance.AppliedAmount);
        var repeated = await repository.ApplyAdvanceAsync(new(Atlas), entity, advance.Id, new(expense.Id, 250m, "EGP", expectedEquivalent, 1m / usdToEgp, "FinanceBase:Accounting"), default);
        Assert.Equal(advance.AppliedAmount, repeated.AppliedAmount);
        Assert.Equal(advance.Version, repeated.Version);

        await using var persisted = new NpgsqlCommand("select amount,expense_currency_code,advance_equivalent_amount,fx_snapshot->>'rate' from business_expenses.business_advance_application where tenant_id=$1 and advance_id=$2 and expense_id=$3", connection);
        persisted.Parameters.AddWithValue(Atlas); persisted.Parameters.AddWithValue(advance.Id); persisted.Parameters.AddWithValue(expense.Id);
        await using var reader = await persisted.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(250m, reader.GetDecimal(0));
        Assert.Equal("EGP", reader.GetString(1).Trim());
        Assert.Equal(expectedEquivalent, reader.GetDecimal(2));
        Assert.Equal(1m / usdToEgp, decimal.Parse(reader.GetString(3), CultureInfo.InvariantCulture), 12);
        Assert.False(await reader.ReadAsync());
    }

    [ExpensesPostgresFact]
    public async Task IssuedAdvanceWithPastDueDateIsReturnedByOverdueFilter()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), advancePayments: new TestAdvancePaymentCapability(), approvals: new TestApprovalCapability());
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var advance = await repository.CreateAdvanceAsync(new(Atlas), new(entity, Guid.NewGuid(), "Overdue field visit", 180m, "EGP", DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(-2))), default);
        advance = await repository.TransitionAdvanceAsync(new(Atlas), entity, advance.Id, advance.Version, "approve", default);
        advance = await repository.IssueAdvanceAsync(new(Atlas), entity, advance.Id, Guid.NewGuid(), Guid.NewGuid(), new(Guid.NewGuid(), "BankTransfer", 180m, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), advance.Version), default);
        Assert.True(advance.IsOverdue);
        var overdue = await repository.ListAdvancesAsync(new(Atlas), entity, null, advance.EmployeeId, true, 1, 20, default);
        Assert.Contains(overdue.Items, item => item.Id == advance.Id && item.IsOverdue && item.SettlementDueDate == DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(-2)));
    }

    [ExpensesFinancialPostgresFact]
    public async Task BusinessAdvanceWriteOffRequiresApprovalPostsBalancedLedgerAndIsIdempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var financialRead = new NpgsqlLegalEntityFinancialReadStore(dataSource);
        var financeRepository = new FinanceBaseRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var financeBase = new FinanceBaseCapabilities(financeRepository, financialRead, TimeProvider.System);
        var ledger = new LedgerRepository(dataSource, coordinator, financialRead, TimeProvider.System);
        var approvals = new TestApprovalCapability();
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), advancePayments: new TestAdvancePaymentCapability(), approvals: approvals, financeBase: financeBase);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var employee = Guid.CreateVersion7();
        var advance = await repository.CreateAdvanceAsync(new(Atlas), new(entity, employee, "Write-off acceptance", 100m, "EGP", DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(-1))), default);
        advance = await repository.TransitionAdvanceAsync(new(Atlas), entity, advance.Id, advance.Version, "approve", default);
        advance = await repository.IssueAdvanceAsync(new(Atlas), entity, advance.Id, Guid.NewGuid(), Guid.NewGuid(), new(Guid.NewGuid(), "BankTransfer", 100m, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), advance.Version), default);

        var idempotencyKey = $"writeoff-{Guid.CreateVersion7():N}";
        var requested = await repository.RequestAdvanceWriteOffAsync(new(Atlas), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, advance.Id, new(100m, "Employee departed; receivable uncollectible", advance.Version, null, idempotencyKey), default);
        Assert.Equal("PendingApproval", requested.State);
        var replay = await repository.RequestAdvanceWriteOffAsync(new(Atlas), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, advance.Id, new(100m, "Employee departed; receivable uncollectible", advance.Version, null, idempotencyKey), default);
        Assert.Equal(requested.Id, replay.Id);
        Assert.Equal(requested.ApprovalRequestId, replay.ApprovalRequestId);

        var approved = await repository.DecideAdvanceWriteOffAsync(new(Atlas), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, advance.Id, new(requested.ApprovalRequestId!.Value, "Approved", "Finance approved write-off"), default);
        Assert.Equal("Approved", approved.State);
        Assert.Equal("Approved", approved.ApprovalState);
        Assert.NotNull(approved.LedgerFactId);
        Assert.NotNull(approved.LedgerEntryId);
        var settled = (await repository.ListAdvancesAsync(new(Atlas), entity, "Settled", employee, false, 1, 20, default)).Items.Single(item => item.Id == advance.Id);
        Assert.Equal("Settled", settled.State);
        Assert.Equal(100m, settled.WrittenOffAmount);

        await using var persisted = new NpgsqlCommand("select count(*),coalesce(sum(l.debit),0),coalesce(sum(l.credit),0) from finance_ledger.journal_entry j join finance_ledger.journal_entry_line l on l.tenant_id=j.tenant_id and l.journal_entry_id=j.id where j.tenant_id=$1 and j.id=$2", connection);
        persisted.Parameters.AddWithValue(Atlas); persisted.Parameters.AddWithValue(approved.LedgerEntryId!.Value);
        await using var reader = await persisted.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(2L, reader.GetInt64(0));
        Assert.Equal(reader.GetDecimal(1), reader.GetDecimal(2));
        Assert.Equal(100m, reader.GetDecimal(1));
        await reader.CloseAsync();
        var retry = await repository.DecideAdvanceWriteOffAsync(new(Atlas), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, advance.Id, new(requested.ApprovalRequestId.Value, "Approved", "Replay"), default);
        Assert.Equal(approved.Id, retry.Id);
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from finance_ledger.accounting_fact where tenant_id=$1 and id=$2", Atlas, approved.LedgerFactId!.Value));
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from business_expenses.business_advance_write_off_history where tenant_id=$1 and write_off_id=$2 and action='Approved'", Atlas, approved.Id));
        await using var immutable = new NpgsqlCommand("update business_expenses.business_advance_write_off_history set action='Tampered' where tenant_id=$1 and write_off_id=$2 and action='Approved'", connection);
        immutable.Parameters.AddWithValue(Atlas); immutable.Parameters.AddWithValue(approved.Id);
        await Assert.ThrowsAsync<PostgresException>(() => immutable.ExecuteNonQueryAsync());
    }

    [ExpensesPostgresFact]
    public async Task CorporateCardAllocationSupportsSplitExpensesAndIsIdempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var first = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Split hotel", new(2026, 10, 15), 100m, "EGP", "CorporateCard", categoryVersion), default);
        var second = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Split meal", new(2026, 10, 15), 110m, "EGP", "CorporateCard", categoryVersion), default);
        var providerReference = $"allocation-{Guid.CreateVersion7():N}";
        var card = await repository.ImportCardTransactionAsync(new(Atlas), entity, new(providerReference, "Hotel & Meal", new(2026, 10, 15), 210m), default);
        var partial = await repository.AllocateCardTransactionAsync(new(Atlas), entity, card.Id, new(first.Id, 100m), default);
        Assert.Equal("Unmatched", partial.State);
        var allocated = await repository.AllocateCardTransactionAsync(new(Atlas), entity, card.Id, new(second.Id, 110m), default);
        Assert.Equal("Allocated", allocated.State);
        await repository.AllocateCardTransactionAsync(new(Atlas), entity, card.Id, new(second.Id, 110m), default);
        Assert.Equal(2, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_card_allocation where tenant_id=$1 and card_transaction_id=$2", Atlas, card.Id));
        Assert.Equal(210m, (decimal)(await ScalarAsync(connection, "select sum(amount) from business_expenses.expense_card_allocation where tenant_id=$1 and card_transaction_id=$2", Atlas, card.Id))!);
        var unmatched = await repository.UnmatchDraftCardTransactionAsync(new(Atlas), entity, card.Id, default);
        Assert.Equal("Cleared", unmatched.State);
        Assert.Null(unmatched.MatchedExpenseId);
        Assert.Equal(0, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_card_allocation where tenant_id=$1 and card_transaction_id=$2", Atlas, card.Id));
    }

    [ExpensesPostgresFact]
    public async Task CorporateCardPendingClearAndRefundAdjustmentsAreIdempotent()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Card refund", new(2026, 10, 20), 80m, "EGP", "CorporateCard", categoryVersion), default);
        var card = await repository.ImportCardTransactionAsync(new(Atlas), entity, new($"pending-{Guid.CreateVersion7():N}", "  Card   provider  ", new(2026, 10, 20), 80m, "EGP", "Pending"), default);
        Assert.Equal("Card provider", card.MerchantName);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.MatchCardTransactionAsync(new(Atlas), entity, card.Id, new(expense.Id), default));
        card = await repository.ClearCardTransactionAsync(new(Atlas), entity, card.Id, default);
        Assert.Equal("Cleared", card.State);
        var duplicateFeed = await repository.ImportCardTransactionAsync(new(Atlas), entity, new(card.ProviderReference, "Card provider retry", new(2026, 10, 20), 80m, "EGP", "Pending"), default);
        Assert.Equal(card.Id, duplicateFeed.Id);
        Assert.Equal("Cleared", duplicateFeed.State);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.ImportCardTransactionAsync(new(Atlas), entity, new(card.ProviderReference, "Card provider tampered", new(2026, 10, 20), 81m, "EGP", "Cleared"), default));
        var duplicateEvent = await repository.ImportCardTransactionAsync(new(Atlas), entity, new($"duplicate-{Guid.CreateVersion7():N}", "Duplicate feed", new(2026, 10, 20), 12m, "EGP", "Unmatched"), default);
        Assert.Equal("Ignored", (await repository.IgnoreCardTransactionAsync(new(Atlas), entity, duplicateEvent.Id, default)).State);
        Assert.Equal("Ignored", (await repository.ImportCardTransactionAsync(new(Atlas), entity, new(duplicateEvent.ProviderReference, "Duplicate retry", new(2026, 10, 20), 12m, "EGP", "Pending"), default)).State);
        card = await repository.MatchCardTransactionAsync(new(Atlas), entity, card.Id, new(expense.Id), default);
        Assert.Equal("Matched", card.State);
        var reference = $"refund-{Guid.CreateVersion7():N}";
        var first = await repository.RecordCardAdjustmentAsync(new(Atlas), entity, card.Id, new("Refund", reference, 30m, "EGP", "Merchant partial refund"), default);
        var retry = await repository.RecordCardAdjustmentAsync(new(Atlas), entity, card.Id, new("Refund", reference, 30m, "EGP", "Merchant partial refund"), default);
        Assert.Equal(first.Id, retry.Id);
        Assert.Equal("Matched", (await repository.ListCardTransactionsAsync(new(Atlas), entity, null, card.ProviderReference, 1, 10, default)).Items.Single().State);
        var completed = await repository.RecordCardAdjustmentAsync(new(Atlas), entity, card.Id, new("Refund", $"refund-{Guid.CreateVersion7():N}", 50m, "EGP", "Merchant final refund"), default);
        Assert.Equal(80m, (decimal)(await ScalarAsync(connection, "select coalesce(sum(amount),0) from business_expenses.expense_card_adjustment where tenant_id=$1 and card_transaction_id=$2 and state='Applied'", Atlas, card.Id))!);
        Assert.Equal("Applied", completed.State);
        Assert.Equal("Refunded", (await repository.ListCardTransactionsAsync(new(Atlas), entity, "Refunded", card.ProviderReference, 1, 10, default)).Items.Single().State);
        var adjustments = await repository.ListCardAdjustmentsAsync(new(Atlas), entity, new ExpenseCardAdjustmentFilter(card.Id, "Refund", "Applied", "Merchant"), 1, 10, default);
        Assert.Equal(2, adjustments.TotalCount);
        Assert.Equal(2, adjustments.Items.Count);
        Assert.Equal(1, adjustments.Page);
        var sourceCard = await repository.ImportCardTransactionAsync(new(Atlas), entity, new($"create-expense-{Guid.CreateVersion7():N}", "Card-created expense", new(2026, 10, 21), 42m, "EGP", "Cleared"), default);
        var createdFromCard = await repository.CreateExpenseFromCardTransactionAsync(new(Atlas), entity, sourceCard.Id, new(categoryVersion, "Business meal"), default);
        Assert.Equal("CorporateCard", createdFromCard.PaymentSource);
        Assert.Equal(42m, createdFromCard.Amount);
        Assert.Equal("Matched", (await repository.ListCardTransactionsAsync(new(Atlas), entity, "Matched", sourceCard.ProviderReference, 1, 10, default)).Items.Single().State);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.CreateExpenseFromCardTransactionAsync(new(Atlas), entity, sourceCard.Id, new(categoryVersion), default));
    }

    [ExpensesFinancialPostgresFact]
    public async Task CorporateCardProviderCreditAndReversalStatesArePersistedAndReplaySafe()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var reversalReference = $"provider-reversal-{Guid.CreateVersion7():N}";
        var reversed = await repository.ImportCardTransactionAsync(new(Atlas), entity, new(reversalReference, "Provider reversal", DateOnly.FromDateTime(DateTime.UtcNow.Date), 45m, "EGP", "Reversed"), default);
        Assert.Equal("Reversed", reversed.State);
        var replay = await repository.ImportCardTransactionAsync(new(Atlas), entity, new(reversalReference, "Provider reversal corrected", DateOnly.FromDateTime(DateTime.UtcNow.Date), 45m, "EGP", "Reversed"), default);
        Assert.Equal(reversed.Id, replay.Id);
        Assert.Equal("Reversed", replay.State);

        var credited = await repository.ImportCardTransactionAsync(new(Atlas), entity, new($"provider-credit-{Guid.CreateVersion7():N}", "Provider credit", DateOnly.FromDateTime(DateTime.UtcNow.Date), 20m, "EGP", "Cleared"), default);
        var adjustment = await repository.RecordCardAdjustmentAsync(new(Atlas), entity, credited.Id, new("Credit", $"credit-{Guid.CreateVersion7():N}", 20m, "EGP", "Full provider credit"), default);
        Assert.Equal("Credit", adjustment.Kind);
        var creditedRead = (await repository.ListCardTransactionsAsync(new(Atlas), entity, "Credited", credited.ProviderReference, 1, 10, default)).Items.Single();
        Assert.Equal(credited.Id, creditedRead.Id);
        Assert.Equal("Credited", creditedRead.State);
        var reconciliation = await repository.GetCardReconciliationAsync(new(Atlas), entity, DateOnly.FromDateTime(DateTime.UtcNow.Date), DateOnly.FromDateTime(DateTime.UtcNow.Date), default);
        Assert.True(reconciliation.TotalTransactions >= 2);
        Assert.True(reconciliation.ReversedAmount >= 45m);
        Assert.True(reconciliation.CreditedAmount >= 20m);
    }

    [ExpensesPostgresFact]
    public async Task EffectiveRatePoliciesDriveReproducibleMileageAndPerDiemAmounts()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var mileagePolicy = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "Mileage", new(2026, 1, 1), null, "EGP", 7.5m, "Car"), default);
        mileagePolicy = await repository.PublishRatePolicyAsync(new(Atlas), entity, mileagePolicy.Id, new(), default);
        var mileageExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Mileage policy", new(2026, 10, 20), 1m, "EGP", "EmployeePaid", categoryVersion), default);
        var mileage = await repository.SetMileageDetailAsync(new(Atlas), entity, mileageExpense.Id, new(100m, 0m, "KM", "Car", "Cairo-Alex", mileagePolicy.Id), default);
        Assert.Equal(7.5m, mileage.Rate);
        Assert.Equal(mileagePolicy.Id, mileage.RatePolicyVersionId);
        Assert.Equal(750m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, mileageExpense.Id))!);
        var perDiemPolicy = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "PerDiem", new(2026, 1, 1), null, "EGP", 300m, null, "CAI", BreakfastReduction: 50m, LunchReduction: 100m, DinnerReduction: 100m), default);
        perDiemPolicy = await repository.PublishRatePolicyAsync(new(Atlas), entity, perDiemPolicy.Id, new(), default);
        var perDiemExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Per diem policy", new(2026, 10, 20), 1m, "EGP", "EmployeePaid", categoryVersion), default);

        // Scenario 1: Policy-defined meal deductions (2 days, 1 breakfast provided = 300 * 2 - 50 = 550 EGP)
        var perDiem = await repository.SetPerDiemDetailAsync(new(Atlas), entity, perDiemExpense.Id, new(2m, 0m, 1, "CAI", perDiemPolicy.Id), default);
        Assert.Equal(300m, perDiem.DailyRate);
        Assert.Equal(perDiemPolicy.Id, perDiem.RatePolicyVersionId);
        Assert.Equal(550.0000m, perDiem.CalculatedAmount);
        Assert.Equal(550m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, perDiemExpense.Id))!);

        // Scenario 2: Partial travel day (1.5 days, 2 meals: breakfast 50 + lunch 100 = (1.0 * 300 - 150) + (0.5 * 300) = 150 + 150 = 300 EGP)
        var partialPerDiem = await repository.SetPerDiemDetailAsync(new(Atlas), entity, perDiemExpense.Id, new(1.5m, 0m, 2, "CAI", perDiemPolicy.Id), default);
        Assert.Equal(1.5m, partialPerDiem.Days);
        Assert.Equal(300.0000m, partialPerDiem.CalculatedAmount);

        // Scenario 3: Explicit daily lines (line 1: 0.75 partial day factor with lunch = 0.75 * 300 - 100 = 125; line 2: full day with all 3 meals = 300 - 250 = 50 => total 175 EGP)
        var dailyLinesReq = new List<SetPerDiemDailyLineRequest>
        {
            new(new(2026, 10, 20), PartialDayFactor: 0.75m, BreakfastProvided: false, LunchProvided: true, DinnerProvided: false),
            new(new(2026, 10, 21), PartialDayFactor: 1.0m, BreakfastProvided: true, LunchProvided: true, DinnerProvided: true)
        };
        var lineDetail = await repository.SetPerDiemDetailAsync(new(Atlas), entity, perDiemExpense.Id, new(0m, 0m, 0, "CAI", perDiemPolicy.Id, dailyLinesReq), default);
        Assert.Equal(1.75m, lineDetail.Days);
        Assert.Equal(4, lineDetail.ProvidedMeals);
        Assert.Equal(175.0000m, lineDetail.CalculatedAmount);
        Assert.NotNull(lineDetail.DailyLines);
        Assert.Equal(2, lineDetail.DailyLines!.Count);
        Assert.Equal(125.0000m, lineDetail.DailyLines[0].FinalAmount);
        Assert.Equal(50.0000m, lineDetail.DailyLines[1].FinalAmount);
        Assert.NotNull(lineDetail.TripStartAt);
        Assert.NotNull(lineDetail.TripEndAt);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.per_diem_expense_detail where tenant_id=$1 and expense_id=$2 and daily_lines is not null and calculated_amount=$3", Atlas, perDiemExpense.Id, 175m));
        var invalidLine = new List<SetPerDiemDailyLineRequest> { new(new(2026, 10, 20), PartialDayFactor: 1.25m) };
        var lineException = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.SetPerDiemDetailAsync(new(Atlas), entity, perDiemExpense.Id, new(0m, 0m, 0, "CAI", perDiemPolicy.Id, invalidLine), default));
        Assert.Equal("expenses.per_diem_daily_line_invalid", lineException.Message);

        // Scenario 4: Policy with explicit zero reductions (2 days, 2 provided meals with 0 reduction = 300 * 2 = 600 EGP, zero never defaults to invented percentage)
        var zeroReductionPolicy = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "PerDiem", new(2026, 1, 1), null, "EGP", 300m, null, "ALX", BreakfastReduction: 0m, LunchReduction: 0m, DinnerReduction: 0m), default);
        zeroReductionPolicy = await repository.PublishRatePolicyAsync(new(Atlas), entity, zeroReductionPolicy.Id, new(), default);
        var zeroRedExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Zero reduction per diem", new(2026, 10, 20), 1m, "EGP", "EmployeePaid", categoryVersion), default);
        var zeroRedDetail = await repository.SetPerDiemDetailAsync(new(Atlas), entity, zeroRedExpense.Id, new(2m, 0m, 2, "ALX", zeroReductionPolicy.Id), default);
        Assert.Equal(600.0000m, zeroRedDetail.CalculatedAmount);
        Assert.Equal(600m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, zeroRedExpense.Id))!);

        // Scenario 5: Mileage persists original UOM, round-trip selection, and normalized policy distance.
        var milesExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Mileage round trip", new(2026, 10, 20), 1m, "EGP", "EmployeePaid", categoryVersion), default);
        var miles = await repository.SetMileageDetailAsync(new(Atlas), entity, milesExpense.Id, new(10m, 0m, "MILE", "Car", "Cairo-Alex", mileagePolicy.Id, true), default);
        Assert.Equal("MI", miles.DistanceUnit);
        Assert.True(miles.RoundTrip);
        Assert.Equal(32.1869m, miles.CalculatedDistance);
        Assert.Equal(241.4018m, miles.CalculatedAmount);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.mileage_expense_detail where tenant_id=$1 and expense_id=$2 and round_trip=true and calculated_distance=$3 and calculated_amount=$4", Atlas, milesExpense.Id, 32.1869m, 241.4018m));

        // A rate policy in another currency cannot silently calculate a claim.
        var foreignExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Mileage currency guard", new(2026, 10, 20), 1m, "USD", "EmployeePaid", categoryVersion), default);
        var currencyException = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.SetMileageDetailAsync(new(Atlas), entity, foreignExpense.Id, new(10m, 0m, "KM", "Car", null, mileagePolicy.Id), default));
        Assert.Equal("expenses.rate_policy_not_applicable", currencyException.Message);
    }

    [ExpensesPostgresFact]
    public async Task TypedTravelPoliciesBlockConfiguredFuelAndActualMealDoubleClaims()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var employee = Guid.CreateVersion7();
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection)) { context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync(); }
        var baseCategoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var fuelCategory = await repository.CreateCategoryAsync(new(Atlas), new(entity, $"FUEL-{Guid.CreateVersion7():N}", "Fuel receipt"), default);
        var fuelVersion = await repository.CreateCategoryVersionAsync(new(Atlas), entity, fuelCategory.Id, new(true, null, new(2026, 1, 1), null), default);
        await repository.PublishCategoryVersionAsync(new(Atlas), entity, fuelVersion.Id, new(), default);
        var mealCategory = await repository.CreateCategoryAsync(new(Atlas), new(entity, $"MEAL-{Guid.CreateVersion7():N}", "Actual meals"), default);
        var mealVersion = await repository.CreateCategoryVersionAsync(new(Atlas), entity, mealCategory.Id, new(true, null, new(2026, 1, 1), null), default);
        await repository.PublishCategoryVersionAsync(new(Atlas), entity, mealVersion.Id, new(), default);

        var typedPolicy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"TYPED-RULE-{Guid.CreateVersion7():N}", "Typed travel double claims"), default);
        using var typedRules = JsonDocument.Parse($"{{\"fuelCategoryVersionIds\":[\"{fuelVersion.Id:D}\"],\"mileageFuelHandling\":\"Disallow\",\"actualMealCategoryVersionIds\":[\"{mealVersion.Id:D}\"],\"perDiemActualMealHandling\":\"AllowException\"}}");
        var typedPolicyVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, typedPolicy.Id, new(typedRules.RootElement.Clone(), new(2026, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, typedPolicyVersion.Id, new(), default);
        var fuelExpense = await repository.CreateAsync(new(Atlas), new(entity, employee, "Fuel station", new(2026, 11, 6), 20m, "EGP", "EmployeePaid", fuelVersion.Id), default);
        var mileageExpense = await repository.CreateAsync(new(Atlas), new(entity, employee, "Mileage with fuel", new(2026, 11, 6), 1m, "EGP", "EmployeePaid", baseCategoryVersion), default);
        var mileageRate = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "Mileage", new(2026, 1, 1), null, "EGP", 5m, "Car"), default);
        await repository.PublishRatePolicyAsync(new(Atlas), entity, mileageRate.Id, new(), default);
        await repository.SetMileageDetailAsync(new(Atlas), entity, mileageExpense.Id, new(10m, 0m, "KM", "Car", "Cairo-Alex", mileageRate.Id), default);
        var fuelEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, mileageExpense.Id, default);
        Assert.Equal("Blocked", fuelEvaluation.State);
        Assert.Contains("FuelReceiptConflict", fuelEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        _ = fuelExpense;

        var reducePolicy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"TYPED-REDUCE-{Guid.CreateVersion7():N}", "Reduce fuel from mileage"), default);
        using var reduceRules = JsonDocument.Parse($"{{\"merchantNames\":[\"Mileage with fuel\"],\"fuelCategoryVersionIds\":[\"{fuelVersion.Id:D}\"],\"mileageFuelHandling\":\"Reduce\"}}");
        var reduceVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, reducePolicy.Id, new(reduceRules.RootElement.Clone(), new(2026, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, reduceVersion.Id, new(), default);
        var reducedEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, mileageExpense.Id, default);
        Assert.Equal("Warning", reducedEvaluation.State);
        Assert.Contains("FuelReceiptReduced", reducedEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(30m, (decimal)(await ScalarAsync(connection, "select amount from business_expenses.expense where tenant_id=$1 and id=$2", Atlas, mileageExpense.Id))!);
        Assert.Equal(30m, reducedEvaluation.Snapshot.GetProperty("adjustedAmount").GetDecimal());

        var actualMeal = await repository.CreateAsync(new(Atlas), new(entity, employee, "Actual meal", new(2026, 11, 7), 65m, "EGP", "EmployeePaid", mealVersion.Id), default);
        var perDiem = await repository.CreateAsync(new(Atlas), new(entity, employee, "Per diem with meal", new(2026, 11, 7), 1m, "EGP", "EmployeePaid", baseCategoryVersion), default);
        var perDiemRate = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "PerDiem", new(2026, 1, 1), null, "EGP", 300m, null, "CAI"), default);
        await repository.PublishRatePolicyAsync(new(Atlas), entity, perDiemRate.Id, new(), default);
        await repository.SetPerDiemDetailAsync(new(Atlas), entity, perDiem.Id, new(1m, 0m, 0, "CAI", perDiemRate.Id, null, new DateTimeOffset(2026, 11, 7, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 7, 20, 0, 0, TimeSpan.Zero)), default);
        var mealEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, perDiem.Id, default);
        Assert.Equal("Blocked", mealEvaluation.State);
        Assert.Contains("ActualMealExceptionRequired", mealEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        _ = actualMeal;
    }

    [ExpensesPostgresFact]
    public async Task SafeDraftDeletionEnforcesAuthorizationEntityIsolationAndConcurrency()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var otherEntity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var employee = Guid.NewGuid();

        // 1. Create a draft expense with child records (evidence, dimension, participant)
        var draft = await repository.CreateAsync(new(Atlas), new(entity, employee, "Draft for safe delete", new(2026, 10, 22), 250m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, draft.Id, new("Receipt", "file://test/draft-receipt"), default);
        await repository.SetDimensionAsync(new(Atlas), entity, draft.Id, new("PROJECT", "PROJ-101"), default);
        await repository.AddParticipantAsync(new(Atlas), entity, draft.Id, new(null, "Client Contact", "Customer"), default);

        // 2. Entity Isolation: Attempt deletion with another legal entity must fail
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.DeleteDraftExpenseAsync(new(Atlas), otherEntity, draft.Id, default));

        // 3. Safe deletion from matching legal entity succeeds and cascades child records
        var actorId = Guid.CreateVersion7();
        var membershipId = Guid.CreateVersion7();
        await repository.DeleteDraftExpenseAsync(new(Atlas), entity, draft.Id, actorId, membershipId, default);
        Assert.Null(await repository.GetAsync(new(Atlas), entity, draft.Id, default));
        Assert.Equal(0, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_evidence where tenant_id=$1 and expense_id=$2", Atlas, draft.Id));
        Assert.Equal(0, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_dimension where tenant_id=$1 and expense_id=$2", Atlas, draft.Id));
        Assert.Equal(0, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_participant where tenant_id=$1 and expense_id=$2", Atlas, draft.Id));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_deletion_history where tenant_id=$1 and expense_id=$2 and action='draft.deleted' and legal_entity_id=$3 and actor_id=$4 and membership_id=$5", Atlas, draft.Id, entity, actorId, membershipId));

        // 4. Two real overlapping deletes have exactly one winner.
        var concurrentDraft = await repository.CreateAsync(new(Atlas), new(entity, employee, "Concurrent draft delete", new(2026, 10, 23), 275m, "EGP", "EmployeePaid", categoryVersion), default);
        await using var blockerConnection = await dataSource.OpenConnectionAsync();
        await using var blockerContext = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", blockerConnection);
        blockerContext.Parameters.AddWithValue(Atlas.ToString("D"));
        await blockerContext.ExecuteNonQueryAsync();
        await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
        await using var blocker = new NpgsqlCommand("select id from business_expenses.expense where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update", blockerConnection, blockerTransaction);
        blocker.Parameters.AddWithValue(Atlas);
        blocker.Parameters.AddWithValue(entity);
        blocker.Parameters.AddWithValue(concurrentDraft.Id);
        Assert.Equal(concurrentDraft.Id, (Guid)(await blocker.ExecuteScalarAsync())!);

        async Task<string> DeleteAttemptAsync()
        {
            try
            {
                await repository.DeleteDraftExpenseAsync(new(Atlas), entity, concurrentDraft.Id, default);
                return "Deleted";
            }
            catch (ExpenseRepositoryException exception)
            {
                return exception.Message;
            }
        }

        var firstDelete = DeleteAttemptAsync();
        await WaitForExpenseRowLockWaitAsync(dataSource);
        var secondDelete = DeleteAttemptAsync();
        await WaitForExpenseRowLockWaitAsync(dataSource, minimumWaiters: 2);
        await blockerTransaction.CommitAsync();
        var outcomes = await Task.WhenAll(firstDelete, secondDelete);
        Assert.Equal(1, outcomes.Count(outcome => outcome == "Deleted"));
        Assert.Equal(1, outcomes.Count(outcome => outcome == "expenses.expense_not_found"));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_deletion_history where tenant_id=$1 and expense_id=$2 and action='draft.deleted'", Atlas, concurrentDraft.Id));

        // 5. Non-Draft Deletion Protection: Create, attach evidence, and submit an expense -> cannot be deleted
        var nonDraft = await repository.CreateAsync(new(Atlas), new(entity, employee, "Non-draft protection", new(2026, 10, 22), 300m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Atlas), entity, nonDraft.Id, new("Receipt", "file://test/nondraft-receipt"), default);
        await repository.TransitionAsync(new(Atlas), entity, nonDraft.Id, new(nonDraft.Version), "submit", default);
        var ex = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.DeleteDraftExpenseAsync(new(Atlas), entity, nonDraft.Id, default));
        Assert.Equal("expenses.cannot_delete_non_draft", ex.Message);
    }

    [ExpensesPostgresFact]
    public async Task RuntimeRoleCannotMutateExpenseAuditFacts()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();

        Assert.False(await HasTablePrivilegeAsync(connection, "business_expenses.expense_history", "UPDATE"));
        Assert.False(await HasTablePrivilegeAsync(connection, "business_expenses.expense_history", "DELETE"));
        Assert.False(await HasTablePrivilegeAsync(connection, "business_expenses.expense_deletion_history", "UPDATE"));
        Assert.False(await HasTablePrivilegeAsync(connection, "business_expenses.expense_deletion_history", "DELETE"));
        Assert.True(await HasFunctionPrivilegeAsync(connection, "business_expenses.delete_draft_expense(uuid,uuid,uuid)", "EXECUTE"));
        Assert.True(await HasFunctionPrivilegeAsync(connection, "business_expenses.delete_draft_expense_with_actor(uuid,uuid,uuid,uuid,uuid)", "EXECUTE"));
    }

    [ExpensesPostgresFact]
    public async Task EvidenceReplacementPreservesPriorReceiptAndAuditHistory()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Receipt replacement", new(2026, 10, 21), 50m, "EGP", "EmployeePaid", categoryVersion), default);
        var first = await repository.AddEvidenceAsync(new(Atlas), entity, expense.Id, new("Receipt", "file://expenses/original"), default);
        var replacement = await repository.AddEvidenceAsync(new(Atlas), entity, expense.Id, new("Receipt", "file://expenses/replacement", first.Id), default);
        Assert.Equal(first.Id, replacement.ReplacesEvidenceId);
        var evidence = await repository.ListEvidenceAsync(new(Atlas), entity, expense.Id, default);
        Assert.Equal(2, evidence.Count);
        Assert.Equal("Replaced", evidence.Single(item => item.Id == first.Id).Status);
        Assert.Equal("Ready", evidence.Single(item => item.Id == replacement.Id).Status);
        Assert.Equal(2, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='evidence.attached'", Atlas, expense.Id));
    }

    [ExpensesPostgresFact]
    public async Task PublishedExpensePolicyVersionIsCapturedInEvaluationSnapshot()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"TRAVEL-{Guid.CreateVersion7():N}", "Travel policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":1000,\"receiptRequired\":true}");
        var maximumEffective = await ScalarAsync(connection, "select max(effective_from) from business_expenses.expense_policy_version where tenant_id=$1 and legal_entity_id=$2", Delta, entity);
        var policyDate = maximumEffective switch { DateOnly date => date.AddYears(1), DateTime dateTime => DateOnly.FromDateTime(dateTime).AddYears(1), _ => new DateOnly(2090, 1, 1) };
        var version = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(rules.RootElement.Clone(), policyDate), default);
        version = await repository.PublishPolicyVersionAsync(new(Delta), entity, version.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expenseDate = policyDate.AddMonths(1);
        var expense = await repository.CreateAsync(new(Delta), new(entity, Guid.NewGuid(), "Policy test", expenseDate, 125m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/policy-test"), default);
        var evaluation = await repository.EvaluatePolicyAsync(new(Delta), entity, expense.Id, default);
        Assert.Equal("Passed", evaluation.State);
        Assert.Equal(version.Id.ToString("D"), evaluation.Snapshot.GetProperty("policyVersionId").GetString());
        Assert.Equal(1000, evaluation.Snapshot.GetProperty("rules").GetProperty("maxAmount").GetInt32());
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_policy_evaluation where tenant_id=$1 and expense_id=$2 and policy_version_id=$3", Delta, expense.Id, version.Id));
        var overLimit = await repository.CreateAsync(new(Delta), new(entity, Guid.NewGuid(), "Over limit", expenseDate, 1500m, "EGP", "EmployeePaid", categoryVersion), default);
        var blocked = await repository.EvaluatePolicyAsync(new(Delta), entity, overLimit.Id, default);
        Assert.Equal("Blocked", blocked.State);
    }

    [ExpensesPostgresFact]
    public async Task PolicyApplicabilityScopesByEmployeeCategoryAndPaymentSource()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        var employee = Guid.CreateVersion7();
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"SCOPED-{Guid.CreateVersion7():N}", "Scoped policy"), default);
        using var rules = JsonDocument.Parse($"{{\"paymentSources\":[\"EmployeePaid\"],\"employeeIds\":[\"{employee:D}\"],\"categoryVersionIds\":[\"{categoryVersion:D}\"],\"maxAmount\":5000}}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(rules.RootElement.Clone(), new(2095, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(), default);
        var matching = await repository.CreateAsync(new(Delta), new(entity, employee, "Scoped match", new(2095, 2, 1), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        var matchingEvaluation = await repository.EvaluatePolicyAsync(new(Delta), entity, matching.Id, default);
        Assert.Equal(policyVersion.Id.ToString("D"), matchingEvaluation.Snapshot.GetProperty("policyVersionId").GetString());
        var otherEmployee = await repository.CreateAsync(new(Delta), new(entity, Guid.CreateVersion7(), "Different employee", new(2095, 2, 1), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        var otherEmployeeEvaluation = await repository.EvaluatePolicyAsync(new(Delta), entity, otherEmployee.Id, default);
        Assert.NotEqual(policyVersion.Id.ToString("D"), otherEmployeeEvaluation.Snapshot.GetProperty("policyVersionId").GetString());
        var otherPaymentSource = await repository.CreateAsync(new(Delta), new(entity, employee, "Different source", new(2095, 2, 1), 125m, "EGP", "CorporateCard", categoryVersion), default);
        var otherPaymentEvaluation = await repository.EvaluatePolicyAsync(new(Delta), entity, otherPaymentSource.Id, default);
        Assert.NotEqual(policyVersion.Id.ToString("D"), otherPaymentEvaluation.Snapshot.GetProperty("policyVersionId").GetString());
    }

    [ExpensesPostgresFact]
    public async Task RequestApprovalAllowsLegitimateNoPolicyOutcomeAndPersistsNullPolicyReference()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var approvals = new TestApprovalCapability();
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Delta.ToString("D"));
        await context.ExecuteNonQueryAsync();

        var category = await repository.CreateCategoryAsync(new(Delta), new(entity, $"NO-POLICY-{Guid.CreateVersion7():N}", "No-policy category"), default);
        var categoryVersion = await repository.CreateCategoryVersionAsync(new(Delta), entity, category.Id, new(false, null, new(1900, 1, 1), new(1900, 12, 31)), default);
        await repository.PublishCategoryVersionAsync(new(Delta), entity, categoryVersion.Id, new(), default);
        var expense = await repository.CreateAsync(new(Delta), new(entity, null, "No policy expense", new(1900, 6, 1), 25m, "EGP", "EmployeePaid", categoryVersion.Id), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/no-policy"), default);
        await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);

        var evaluation = await repository.EvaluatePolicyAsync(new(Delta), entity, expense.Id, default);
        Assert.Equal("Passed", evaluation.State);
        Assert.Equal(JsonValueKind.Null, evaluation.Snapshot.GetProperty("policyVersionId").ValueKind);
        var pending = await repository.RequestApprovalAsync(new(Delta), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, expense.Id, "No applicable policy", default);

        Assert.Equal("Pending", pending.State);
        Assert.Null(pending.PolicyVersionId);
        Assert.Equal(1, approvals.RequestCount);
    }

    [ExpensesPostgresFact]
    public async Task RequestApprovalPropagatesPolicyEvaluationFailuresAndCreatesNoApprovalRequest()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var approvals = new TestApprovalCapability();
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Delta.ToString("D"));
        await context.ExecuteNonQueryAsync();

        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"FAILURE-{Guid.CreateVersion7():N}", "Evaluation failure policy"), default);
        using var validRules = JsonDocument.Parse("{}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(validRules.RootElement.Clone(), new(1901, 1, 1), new(1901, 12, 31)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, null, "Policy evaluation failure expense", new(1901, 6, 1), 25m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/evaluation-failure"), default);
        await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);

        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION");
        if (string.IsNullOrWhiteSpace(adminConnectionString)) throw new InvalidOperationException("TODIR_P04_ADMIN_CONNECTION is required for the fail-closed policy evaluation acceptance test.");
        await using var adminDataSource = NpgsqlDataSource.Create(adminConnectionString);
        await using var adminConnection = await adminDataSource.OpenConnectionAsync();
        var runtimeUser = new NpgsqlConnectionStringBuilder(connectionString!).Username ?? throw new InvalidOperationException("The Expenses test connection must specify a runtime database user.");
        var quotedRuntimeUser = $"\"{runtimeUser.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        try
        {
            await using (var revoke = new NpgsqlCommand($"revoke select on business_expenses.expense_policy_version from {quotedRuntimeUser}", adminConnection))
                await revoke.ExecuteNonQueryAsync();
            await Assert.ThrowsAsync<PostgresException>(() => repository.RequestApprovalAsync(new(Delta), Guid.CreateVersion7(), Guid.CreateVersion7(), entity, expense.Id, "Should fail closed", default));
            Assert.Equal(0, approvals.RequestCount);
            Assert.True((await ScalarAsync(connection, "select approval_request_id from business_expenses.expense where tenant_id=$1 and legal_entity_id=$2 and id=$3", Delta, entity, expense.Id)) is null or DBNull);
        }
        finally
        {
            await using var grant = new NpgsqlCommand($"grant select on business_expenses.expense_policy_version to {quotedRuntimeUser}", adminConnection);
            await grant.ExecuteNonQueryAsync();
        }
    }

    [ExpensesPostgresFact]
    public async Task FinalizationRejectsMissingOrStalePolicyEvaluation()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: new TestApprovalCapability());
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"STALE-{Guid.CreateVersion7():N}", "Stale policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":1000,\"receiptRequired\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(rules.RootElement.Clone(), new(2031, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, Guid.NewGuid(), "Stale policy", new(2031, 10, 16), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/stale"), default);
        await repository.EvaluatePolicyAsync(new(Delta), entity, expense.Id, default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        var approvedVersion = await ApproveAsync(repository, new(Delta), entity, expense.Id, submitted.Version);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity, expense.Id, new(approvedVersion), "finalize", default));
    }

    [ExpensesPostgresFact]
    public async Task PlatformApprovalLifecycleRequiresAuthorizedDifferentActorAndFinalizes()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var approvals = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var requester = await ReadUserAsync(connection, "admin");
        var decider = await ReadUserAsync(connection, "office");
        await using (var grant = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,a.role_id,p.permission_code from platform.membership_role_assignment a cross join unnest(array['expenses.approve','expenses.submit']::text[]) p(permission_code) where a.tenant_id=$1 and a.membership_id=any($2::uuid[]) on conflict do nothing", connection))
        { grant.Parameters.AddWithValue(Delta); grant.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid, new[] { requester.MembershipId, decider.MembershipId }); await grant.ExecuteNonQueryAsync(); }
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"PLATFORM-{Guid.CreateVersion7():N}", "Platform approval policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":1000,\"receiptRequired\":true,\"requiresApproval\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(rules.RootElement.Clone(), new(2026, 1, 1), new(2026, 12, 31)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(new(2026, 12, 31)), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, Guid.NewGuid(), "Platform approval", new(2026, 10, 20), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/platform-approval"), default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        var pending = await repository.RequestApprovalAsync(new(Delta), requester.IdentityId, requester.MembershipId, entity, expense.Id, "Manager review", default);
        Assert.Equal("Pending", pending.State);
        Assert.Equal(policyVersion.Id, pending.PolicyVersionId);
        var pendingRetry = await repository.RequestApprovalAsync(new(Delta), requester.IdentityId, requester.MembershipId, entity, expense.Id, "Manager review retry", default);
        Assert.Equal(pending.RequestId, pendingRetry.RequestId);
        Assert.Equal("Pending", pendingRetry.State);
        Assert.Equal("Manager review", (string)(await ScalarAsync(connection, "select request_reason from platform.approval_request where tenant_id=$1 and id=$2", Delta, pending.RequestId))!);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.DecideApprovalAsync(new(Delta), decider.IdentityId, decider.MembershipId, entity, Guid.CreateVersion7(), new(pending.RequestId, "Approved", "Wrong expense"), default));
        Assert.Equal("Pending", (await approvals.GetAsync(new(Delta), pending.RequestId, default))!.State);
        var approved = await repository.DecideApprovalAsync(new(Delta), decider.IdentityId, decider.MembershipId, entity, expense.Id, new(pending.RequestId, "Approved", "Reviewed by Finance"), default);
        Assert.Equal("Approved", approved.State);
        var approvedRetry = await repository.DecideApprovalAsync(new(Delta), decider.IdentityId, decider.MembershipId, entity, expense.Id, new(pending.RequestId, "Approved", "Replay"), default);
        Assert.Equal(approved.RequestId, approvedRetry.RequestId);
        var requestAfterDecision = await repository.RequestApprovalAsync(new(Delta), requester.IdentityId, requester.MembershipId, entity, expense.Id, "Replay request", default);
        Assert.Equal(approved.RequestId, requestAfterDecision.RequestId);
        Assert.Equal("Approved", requestAfterDecision.State);
        var finalized = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version + 1), "finalize", default);
        Assert.Equal("Posted", finalized.AccountingState);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from platform.approval_request where tenant_id=$1 and id=$2 and state='Approved' and decided_by=$3", Delta, pending.RequestId, decider.IdentityId));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='Approved'", Delta, expense.Id));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and message_type='ExpenseApprovalDecidedV1' and causation_id=$2", Delta, expense.Id));
    }

    [ExpensesPostgresFact]
    public async Task ApprovedExpenseFinalizationRejectsMissingStaleAndInvalidApprovalReferences()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var approvals = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)),
            approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await SetTenantAsync(connection, Delta);
        var requester = await ReadUserAsync(connection, "admin");
        var decider = await ReadUserAsync(connection, "office");
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"APPROVAL-REF-{Guid.CreateVersion7():N}", "Approval reference validation"), default);
        using var rules = JsonDocument.Parse("{\"requiresApproval\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id,
            new(rules.RootElement.Clone(), new(2026, 1, 1), new(2026, 12, 31)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(new(2026, 12, 31)), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection,
            "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1",
            Delta, entity))!;

        async Task<(Guid ExpenseId, Guid RequestId, long FinalizeVersion)> CreateApprovedExpense(string scenario)
        {
            var expense = await repository.CreateAsync(new(Delta), new(entity, Guid.NewGuid(), scenario,
                new(2026, 10, 21), 126m, "EGP", "EmployeePaid", categoryVersion), default);
            await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", $"file://expenses/{scenario}"), default);
            var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
            var pending = await repository.RequestApprovalAsync(new(Delta), requester.IdentityId, requester.MembershipId,
                entity, expense.Id, scenario, default);
            var approved = await repository.DecideApprovalAsync(new(Delta), decider.IdentityId, decider.MembershipId,
                entity, expense.Id, new(pending.RequestId, "Approved", "Approved under the published expense policy"), default);
            Assert.Equal("Approved", approved.State);
            return (expense.Id, pending.RequestId, submitted.Version + 1);
        }

        var missing = await CreateApprovedExpense("Missing approval reference");
        await ExecuteAsync(connection,
            "update business_expenses.expense set approval_request_id=null where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Delta, entity, missing.ExpenseId);
        var missingError = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity,
            missing.ExpenseId, new(missing.FinalizeVersion), "finalize", default));
        Assert.Equal("expenses.platform_approval_required", missingError.Code);

        var stale = await CreateApprovedExpense("Stale approval reference");
        await ExecuteAsync(connection,
            "update platform.approval_request set resource_version=resource_version+100 where tenant_id=$1 and id=$2",
            Delta, stale.RequestId);
        var staleError = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity,
            stale.ExpenseId, new(stale.FinalizeVersion), "finalize", default));
        Assert.Equal("expenses.platform_approval_stale_or_invalid", staleError.Code);

        var invalid = await CreateApprovedExpense("Invalid approval reference");
        await ExecuteAsync(connection,
            "update business_expenses.expense set approval_request_id=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            Delta, entity, invalid.ExpenseId, Guid.CreateVersion7());
        var invalidError = await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity,
            invalid.ExpenseId, new(invalid.FinalizeVersion), "finalize", default));
        Assert.Equal("expenses.platform_approval_stale_or_invalid", invalidError.Code);
        foreach (var expenseId in new[] { missing.ExpenseId, stale.ExpenseId, invalid.ExpenseId })
        {
            var preserved = await repository.GetAsync(new(Delta), entity, expenseId, default);
            Assert.NotNull(preserved);
            Assert.Equal("Submitted", preserved.ExpenseState);
            Assert.NotEqual("Posted", preserved.AccountingState);
        }
    }

    [ExpensesPostgresFact]
    public async Task NotRequiredExpenseWithoutPlatformApprovalCapabilityReachesLedgerPosting()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await SetTenantAsync(connection, Delta);
        var directPolicy = await repository.CreatePolicyAsync(new(Delta),
            new(entity, $"DIRECT-{Guid.CreateVersion7():N}", "Authorized direct expense"), default);
        using var directRules = JsonDocument.Parse("{\"requiresApproval\":false,\"paymentSources\":[\"EmployeePaid\"]}");
        var directPolicyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, directPolicy.Id,
            new(directRules.RootElement.Clone(), new(2027, 1, 1), new(2027, 12, 31)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, directPolicyVersion.Id, new(new(2027, 12, 31)), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection,
            "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1",
            Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, Guid.CreateVersion7(), "Authorized direct operation",
            new(2027, 10, 22), 27m, "EGP", "EmployeePaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/direct-without-approval"), default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        await repository.EvaluatePolicyAsync(new(Delta), entity, expense.Id, default);
        Assert.Equal("NotRequired", submitted.ApprovalState);
        Assert.Null(submitted.ApprovalRequestId);
        var blockedByLedgerConfiguration = await Assert.ThrowsAsync<ExpenseRepositoryException>(() =>
            repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version), "finalize", default));
        Assert.StartsWith("ledger.", blockedByLedgerConfiguration.Code, StringComparison.Ordinal);
        var preserved = await repository.GetAsync(new(Delta), entity, expense.Id, default);
        Assert.NotNull(preserved);
        Assert.Equal("Submitted", preserved.ExpenseState);
        Assert.NotEqual("Posted", preserved.AccountingState);
    }

    [ExpensesPostgresFact]
    public async Task LegacyApproveTransitionCannotBypassPlatformApprovalWorkflow()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var approvals = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, null, "Legacy approval guard", new(2026, 11, 1), 25m, "EGP", "CompanyPaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/legacy-approval-guard"), default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version), "approve", default));
        Assert.Equal("Pending", (await repository.GetAsync(new(Delta), entity, expense.Id, default))!.ApprovalState);
    }

    [ExpensesPostgresFact]
    public async Task ApprovalFailsClosedWhenPlatformCapabilityIsUnavailable()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, null, "No approval capability", new(2026, 11, 2), 20m, "EGP", "CompanyPaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/no-approval-capability"), default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version), "approve", default));
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version), "reject", default));
        await using (var tamper = new NpgsqlCommand("update business_expenses.expense set approval_state='Approved' where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection))
        { tamper.Parameters.AddWithValue(Delta); tamper.Parameters.AddWithValue(entity); tamper.Parameters.AddWithValue(expense.Id); await tamper.ExecuteNonQueryAsync(); }
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Delta), entity, expense.Id, new(submitted.Version), "finalize", default));
        await using (var restore = new NpgsqlCommand("update business_expenses.expense set approval_state='Pending' where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection))
        { restore.Parameters.AddWithValue(Delta); restore.Parameters.AddWithValue(entity); restore.Parameters.AddWithValue(expense.Id); await restore.ExecuteNonQueryAsync(); }
        Assert.Equal("Pending", (await repository.GetAsync(new(Delta), entity, expense.Id, default))!.ApprovalState);
    }

    [ExpensesPostgresFact]
    public async Task ApprovalRequesterNeedsSubmitPermissionButCannotDecide()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync();
        var office = await ReadUserAsync(connection, "office");
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var permission = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,a.role_id,'expenses.submit' from platform.membership_role_assignment a where a.tenant_id=$1 and a.membership_id=$2 on conflict do nothing", connection);
        permission.Parameters.AddWithValue(Delta); permission.Parameters.AddWithValue(office.MembershipId); await permission.ExecuteNonQueryAsync();
        var approvals = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);
        var request = await approvals.RequestAsync(new(Delta), office.IdentityId, office.MembershipId, entity, "expenses", "expense", Guid.CreateVersion7(), 1, null, "Employee submission", "expenses.submit", default);
        Assert.Equal("Pending", request.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => approvals.DecideAsync(new(Delta), office.IdentityId, office.MembershipId, request.Id, "Approved", "Self approval", default));
        Assert.Equal("Pending", (await approvals.GetAsync(new(Delta), request.Id, default))!.State);
    }

    [ExpensesPostgresFact]
    public async Task PolicyExceptionUsesPlatformApprovalAndAllowsOnlyApprovedFinding()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var approvals = new NpgsqlPlatformApprovalCapability(dataSource, TimeProvider.System);
        var ledger = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledger), approvals: approvals);
        var entity = Guid.Parse("bbdcc188-1acc-805e-8721-f43308540a4d");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection)) { context.Parameters.AddWithValue(Delta.ToString("D")); await context.ExecuteNonQueryAsync(); }
        var requester = await ReadUserAsync(connection, "admin");
        var decider = await ReadUserAsync(connection, "office");
        await using (var grant = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,a.role_id,p.permission_code from platform.membership_role_assignment a cross join unnest(array['expenses.submit','expenses.approve']::text[]) p(permission_code) where a.tenant_id=$1 and a.membership_id=any($2::uuid[]) on conflict do nothing", connection))
        { grant.Parameters.AddWithValue(Delta); grant.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid, new[] { requester.MembershipId, decider.MembershipId }); await grant.ExecuteNonQueryAsync(); }
        var policy = await repository.CreatePolicyAsync(new(Delta), new(entity, $"EXCEPTION-{Guid.CreateVersion7():N}", "Exception policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":100,\"receiptRequired\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Delta), entity, policy.Id, new(rules.RootElement.Clone(), new(2026, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Delta), entity, policyVersion.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Delta, entity))!;
        var expense = await repository.CreateAsync(new(Delta), new(entity, null, "Policy exception", new(2026, 11, 4), 125m, "EGP", "CompanyPaid", categoryVersion), default);
        await repository.AddEvidenceAsync(new(Delta), entity, expense.Id, new("Receipt", "file://expenses/exception"), default);
        var submitted = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(expense.Version), "submit", default);
        var blocked = await repository.EvaluatePolicyAsync(new(Delta), entity, expense.Id, default);
        Assert.Equal("Blocked", blocked.State);
        var exception = await repository.RequestPolicyExceptionAsync(new(Delta), requester.IdentityId, requester.MembershipId, entity, expense.Id, new("MaxAmountExceeded", "Approved business exception for urgent travel", submitted.Version), default);
        Assert.Equal("Pending", exception.State);
        var approvedException = await repository.DecidePolicyExceptionAsync(new(Delta), decider.IdentityId, decider.MembershipId, entity, expense.Id, exception.Id, new(exception.ApprovalRequestId!.Value, "Approved", "Finance exception approved"), default);
        Assert.Equal("Approved", approvedException.State);
        var approval = await repository.RequestApprovalAsync(new(Delta), requester.IdentityId, requester.MembershipId, entity, expense.Id, "Business review", default);
        var approved = await repository.DecideApprovalAsync(new(Delta), decider.IdentityId, decider.MembershipId, entity, expense.Id, new(approval.RequestId, "Approved", "Reviewed"), default);
        var finalized = await repository.TransitionAsync(new(Delta), entity, expense.Id, new(approved.ResourceVersion + 1), "finalize", default);
        Assert.Equal("Finalized", finalized.ExpenseState);
        Assert.Equal("Warning", finalized.PolicyState);
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_policy_exception where tenant_id=$1 and expense_id=$2 and state='Approved'", Delta, expense.Id));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='policy.exception.decided'", Delta, expense.Id));
    }

    [ExpensesPostgresFact]
    public async Task OcrProviderFailureIsDurableRetryableAndSupportsManualFallback()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: new TestApprovalCapability(), ocrProvider: new FailingOcrProvider());
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "OCR receipt", new(2026, 10, 22), 55m, "EGP", "EmployeePaid", categoryVersion), default);
        var evidenceId = Guid.CreateVersion7(); var fileRef = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into business_expenses.expense_evidence(tenant_id,id,legal_entity_id,expense_id,evidence_type,file_reference,status) values($1,$2,$3,$4,'Receipt',$5,'Ready')", connection))
        { insert.Parameters.AddWithValue(Atlas); insert.Parameters.AddWithValue(evidenceId); insert.Parameters.AddWithValue(entity); insert.Parameters.AddWithValue(expense.Id); insert.Parameters.AddWithValue(fileRef.ToString("D")); await insert.ExecuteNonQueryAsync(); }
        var job = await repository.RequestOcrAsync(new(Atlas), entity, expense.Id, evidenceId, default);
        Assert.Equal("Requested", job.State);
        await repository.ProcessOcrJobAsync(new(Atlas), entity, expense.Id, job.Id, evidenceId, default);
        var failed = (await repository.GetOcrAsync(new(Atlas), entity, expense.Id, job.Id, default))!;
        Assert.Equal("Failed", failed.State);
        Assert.Equal("expenses.ocr_provider_unavailable", failed.FailureCode);
        var retried = await repository.RetryOcrAsync(new(Atlas), entity, expense.Id, job.Id, default);
        Assert.Equal("Requested", retried.State);
        using var suggestions = JsonDocument.Parse("{\"merchantName\":\"Manual merchant\",\"amount\":55}");
        var manual = await repository.CompleteOcrManuallyAsync(new(Atlas), entity, expense.Id, job.Id, new(suggestions.RootElement.Clone(), "Provider unavailable; reviewed by Finance"), default);
        Assert.Equal("Manual", manual.State);
        Assert.Equal("Manual merchant", manual.Suggestions!.Value.GetProperty("merchantName").GetString());
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='ocr.manual'", Atlas, expense.Id));
        await using (var finalized = new NpgsqlCommand("update business_expenses.expense set expense_state='Finalized' where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection))
        { finalized.Parameters.AddWithValue(Atlas); finalized.Parameters.AddWithValue(entity); finalized.Parameters.AddWithValue(expense.Id); await finalized.ExecuteNonQueryAsync(); }
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.RequestOcrAsync(new(Atlas), entity, expense.Id, evidenceId, default));
    }

    [ExpensesPostgresFact]
    public async Task OcrProviderSuccessPersistsNonAuthoritativeSuggestions()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), ocrProvider: new SuccessfulOcrProvider());
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "OCR success", new(2026, 10, 23), 65m, "EGP", "EmployeePaid", categoryVersion), default);
        var evidenceId = Guid.CreateVersion7(); var fileRef = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into business_expenses.expense_evidence(tenant_id,id,legal_entity_id,expense_id,evidence_type,file_reference,status) values($1,$2,$3,$4,'Receipt',$5,'Ready')", connection))
        { insert.Parameters.AddWithValue(Atlas); insert.Parameters.AddWithValue(evidenceId); insert.Parameters.AddWithValue(entity); insert.Parameters.AddWithValue(expense.Id); insert.Parameters.AddWithValue(fileRef.ToString("D")); await insert.ExecuteNonQueryAsync(); }
        var job = await repository.RequestOcrAsync(new(Atlas), entity, expense.Id, evidenceId, default);
        await repository.ProcessOcrJobAsync(new(Atlas), entity, expense.Id, job.Id, evidenceId, default);
        var completed = (await repository.GetOcrAsync(new(Atlas), entity, expense.Id, job.Id, default))!;
        Assert.Equal("Succeeded", completed.State);
        Assert.Equal("OCR success", completed.Suggestions!.Value.GetProperty("merchantName").GetString());
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='ocr.completed'", Atlas, expense.Id));
    }

    [ExpensesPostgresFact]
    public async Task OcrProviderRetryRecoversAfterTransientFailure()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), ocrProvider: new FlakyOcrProvider());
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection)) { context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync(); }
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "OCR retry", new(2026, 10, 24), 70m, "EGP", "EmployeePaid", categoryVersion), default);
        var evidenceId = Guid.CreateVersion7(); var fileRef = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into business_expenses.expense_evidence(tenant_id,id,legal_entity_id,expense_id,evidence_type,file_reference,status) values($1,$2,$3,$4,'Receipt',$5,'Ready')", connection))
        { insert.Parameters.AddWithValue(Atlas); insert.Parameters.AddWithValue(evidenceId); insert.Parameters.AddWithValue(entity); insert.Parameters.AddWithValue(expense.Id); insert.Parameters.AddWithValue(fileRef.ToString("D")); await insert.ExecuteNonQueryAsync(); }
        var job = await repository.RequestOcrAsync(new(Atlas), entity, expense.Id, evidenceId, default);
        await Assert.ThrowsAsync<ExpenseOcrProviderException>(() => repository.ProcessOcrJobAsync(new(Atlas), entity, expense.Id, job.Id, evidenceId, default, rethrowProviderFailure: true));
        Assert.Equal("Failed", (await repository.GetOcrAsync(new(Atlas), entity, expense.Id, job.Id, default))!.State);
        await repository.RetryOcrAsync(new(Atlas), entity, expense.Id, job.Id, default);
        await repository.ProcessOcrJobAsync(new(Atlas), entity, expense.Id, job.Id, evidenceId, default);
        var recovered = (await repository.GetOcrAsync(new(Atlas), entity, expense.Id, job.Id, default))!;
        Assert.Equal("Succeeded", recovered.State);
        Assert.Equal(2, recovered.AttemptCount);
        Assert.Equal("Recovered merchant", recovered.Suggestions!.Value.GetProperty("merchantName").GetString());
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='ocr.completed'", Atlas, expense.Id));
    }

    [ExpensesWorkerFact]
    public async Task RealWorkerRetriesConfiguredOcrProviderAndPersistsSuccess()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection)) { context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync(); }
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Worker OCR", new(2026, 11, 5), 77m, "EGP", "EmployeePaid", categoryVersion), default);
        var evidenceId = Guid.CreateVersion7(); var fileReference = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into business_expenses.expense_evidence(tenant_id,id,legal_entity_id,expense_id,evidence_type,file_reference,status) values($1,$2,$3,$4,'Receipt',$5,'Ready')", connection))
        { insert.Parameters.AddWithValue(Atlas); insert.Parameters.AddWithValue(evidenceId); insert.Parameters.AddWithValue(entity); insert.Parameters.AddWithValue(expense.Id); insert.Parameters.AddWithValue(fileReference.ToString("D")); await insert.ExecuteNonQueryAsync(); }

        var port = GetFreeTcpPort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var providerEndpoint = $"http://127.0.0.1:{port}/extract";
        var providerTask = ServeTransientOcrAsync(listener, fileReference);
        using var worker = StartExpensesWorker(connectionString!, providerEndpoint);
        try
        {
            var job = await repository.RequestOcrAsync(new(Atlas), entity, expense.Id, evidenceId, default);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(35);
            ExpenseOcrJobDto? completed = null;
            while (DateTimeOffset.UtcNow < deadline)
            {
                completed = await repository.GetOcrAsync(new(Atlas), entity, expense.Id, job.Id, default);
                if (completed?.State == "Succeeded") break;
                await Task.Delay(500);
            }
            Assert.NotNull(completed);
            Assert.Equal("Succeeded", completed!.State);
            Assert.True(completed.AttemptCount >= 2, $"Expected a transient failure before success, attempts={completed.AttemptCount}.");
            Assert.Equal("Worker OCR", completed.Suggestions!.Value.GetProperty("merchantName").GetString());
            Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_history where tenant_id=$1 and expense_id=$2 and action='ocr.completed'", Atlas, expense.Id));
        }
        finally
        {
            listener.Stop();
            try { await providerTask; } catch (HttpListenerException) { }
            if (!worker.HasExited) { try { worker.Kill(true); } catch (InvalidOperationException) { } await worker.WaitForExitAsync(); }
        }
    }

    [ExpensesPostgresFact]
    public async Task ExpenseImportPersistsRowOutcomesAndReplaysIdempotently()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var ledgerRepository = new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(ledgerRepository));
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var legacy1 = $"legacy-1-{Guid.CreateVersion7():N}";
        var legacy2 = $"legacy-2-{Guid.CreateVersion7():N}";
        var request = new ImportExpensesRequest(entity, $"expenses-test-{Guid.CreateVersion7():N}", [new(legacy1, null, "Imported Merchant", new DateOnly(2026, 10, 20), 42m, "EGP", "EmployeePaid", categoryVersion), new(legacy2, null, "Broken", new DateOnly(2026, 10, 20), -1m, "EGP", "EmployeePaid", Guid.CreateVersion7())]);
        var batch = await repository.ImportExpensesAsync(new(Atlas), request, default);
        Assert.Equal("CompletedWithErrors", batch.State); Assert.Equal(1, batch.CreatedCount); Assert.Equal(1, batch.ErrorCount);
        var rows = await repository.ListExpenseImportRowsAsync(new(Atlas), entity, batch.Id, null, 1, 10, default);
        Assert.Equal(2, rows.TotalCount);
        Assert.Equal("Created", rows.Items.Single(row => row.ExternalReference == legacy1).Status);
        Assert.Equal("Error", rows.Items.Single(row => row.ExternalReference == legacy2).Status);
        Assert.Equal("expenses.import_row_invalid", rows.Items.Single(row => row.ExternalReference == legacy2).ErrorCode);
        var replay = await repository.ImportExpensesAsync(new(Atlas), request, default); Assert.Equal(batch.Id, replay.Id); Assert.Equal(batch.CreatedCount, replay.CreatedCount);
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from business_expenses.expense_import_row where tenant_id=$1 and batch_id=$2 and status='Created'", Atlas, batch.Id));
        var duplicateBatch = await repository.ImportExpensesAsync(new(Atlas), new ImportExpensesRequest(entity, $"expenses-duplicate-{Guid.CreateVersion7():N}", [new(legacy1, null, "Duplicate external reference", new DateOnly(2026, 10, 20), 42m, "EGP", "EmployeePaid", categoryVersion)]), default);
        Assert.Equal("CompletedWithErrors", duplicateBatch.State);
        Assert.Equal(0, duplicateBatch.CreatedCount);
        Assert.Equal("expenses.import_duplicate_external_reference", (await repository.ListExpenseImportRowsAsync(new(Atlas), entity, duplicateBatch.Id, "Error", 1, 10, default)).Items.Single().ErrorCode);
    }

    [ExpensesPostgresFact]
    public async Task DuplicateCandidatesArePersistedAndBoundedToTheSameLegalEntity()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var employee = Guid.CreateVersion7();
        var amount = 975m + (DateTime.UtcNow.Ticks % 1000000) / 10000m;
        var original = await repository.CreateAsync(new(Atlas), new(entity, employee, "Cairo Hotel", new(2026, 10, 25), amount, "EGP", "EmployeePaid", categoryVersion), default);
        var duplicate = await repository.CreateAsync(new(Atlas), new(entity, employee, "Cairo Hotel", new(2026, 10, 25), amount, "EGP", "EmployeePaid", categoryVersion), default);
        var candidates = await repository.ListDuplicateCandidatesAsync(new(Atlas), entity, original.Id, 1, 10, default);
        var match = Assert.Single(candidates.Items, item => item.ExpenseId == duplicate.Id);
        Assert.Equal("EmployeeDateAmount", match.MatchReason);
        Assert.True(candidates.TotalCount >= 1);
        Assert.Equal(1, candidates.Page);
        Assert.Equal(10, candidates.PageSize);
    }

    [ExpensesPostgresFact]
    public async Task PolicyAndRateConfigurationListsArePagedAndEntityScoped()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var suffix = Guid.CreateVersion7().ToString("N");
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"LIST-{suffix}", "Paged travel policy"), default);
        var policies = await repository.ListPoliciesAsync(new(Atlas), entity, "Active", $"LIST-{suffix}", 1, 1, default);
        Assert.Contains(policies.Items, item => item.Id == policy.Id);
        Assert.Equal(1, policies.PageSize);
        using var rules = JsonDocument.Parse("{\"maxAmount\":5000,\"receiptRequired\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2099, 1, 1)), default);
        var versions = await repository.ListPolicyVersionsAsync(new(Atlas), entity, policy.Id, 1, 10, default);
        Assert.Contains(versions.Items, item => item.Id == policyVersion.Id);
        var rate = await repository.CreateRatePolicyAsync(new(Atlas), new(entity, "Mileage", new(2099, 12, 1), null, "EGP", 4.25m, "Car"), default);
        var rates = await repository.ListRatePoliciesAsync(new(Atlas), entity, "Mileage", "Draft", 1, 200, default);
        Assert.Contains(rates.Items, item => item.Id == rate.Id);
        Assert.Equal(200, rates.PageSize);
    }

    [ExpensesPostgresFact]
    public async Task PolicyCurrencyAndMerchantConditionsAreTypedAndVersioned()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"TYPED-{Guid.CreateVersion7():N}", "Typed merchant and currency policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":1000,\"currencyCodes\":[\"EGP\"],\"merchantNames\":[\"Trusted Merchant\"]}");
        var version = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), DateOnly.FromDateTime(DateTime.UtcNow.Date)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, version.Id, new(), default);
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Trusted Merchant", DateOnly.FromDateTime(DateTime.UtcNow.Date), 1250m, "EGP", "EmployeePaid", categoryVersion), default);
        var evaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, expense.Id, default);
        Assert.Equal("Blocked", evaluation.State);
        Assert.Equal(version.Id, Guid.Parse(evaluation.Snapshot.GetProperty("policyVersionId").GetString()!));
        Assert.Equal("EGP", evaluation.Snapshot.GetProperty("currencyCode").GetString());
    }

    [ExpensesPostgresFact]
    public async Task ReceiptRequiredPolicyFailsClosedUntilMissingReceiptExceptionIsDeclared()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"RECEIPT-{Guid.CreateVersion7():N}", "Receipt exception policy"), default);
        using var rules = JsonDocument.Parse("{\"receiptRequired\":true}");
        var policyVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2097, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, policyVersion.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expenseDate = new DateOnly(2097, 2, 1);
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Receipt exception", expenseDate, 40m, "EGP", "EmployeePaid", categoryVersion), default);
        var blocked = await repository.EvaluatePolicyAsync(new(Atlas), entity, expense.Id, default);
        Assert.Equal("Blocked", blocked.State);
        Assert.Equal("ReceiptRequired", blocked.Snapshot.GetProperty("findings")[0].GetString());
        await repository.DeclareMissingReceiptAsync(new(Atlas), Guid.NewGuid(), entity, expense.Id, new("Supplier receipt unavailable"), default);
        await repository.DeclareMissingReceiptAsync(new(Atlas), Guid.NewGuid(), entity, expense.Id, new("Supplier receipt unavailable"), default);
        var warning = await repository.EvaluatePolicyAsync(new(Atlas), entity, expense.Id, default);
        Assert.Equal("Warning", warning.State);
        Assert.Equal("ReceiptException", warning.Snapshot.GetProperty("findings")[0].GetString());
        Assert.Equal("Supplier receipt unavailable", warning.Snapshot.GetProperty("missingReceiptExceptionReason").GetString());
        Assert.Equal(1L, await ScalarLongAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and message_type='ExpenseMissingReceiptDeclaredV1' and causation_id=$2", Atlas, expense.Id));
    }

    [ExpensesPostgresFact]
    public async Task TypedPolicyThresholdAndBlockedMerchantProduceExplainableFindings()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"TYPED-{Guid.CreateVersion7():N}", "Threshold and merchant policy"), default);
        using var rules = JsonDocument.Parse("{\"receiptThreshold\":100,\"blockedMerchantNames\":[\"Forbidden Merchant\"]}");
        var version = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2099, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, version.Id, new(), default);
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var blocked = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Forbidden Merchant", new(2099, 2, 1), 125m, "EGP", "EmployeePaid", categoryVersion), default);
        var blockedEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, blocked.Id, default);
        Assert.Equal("Blocked", blockedEvaluation.State);
        Assert.Contains("ReceiptRequired", blockedEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("MerchantBlocked", blockedEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(x => x.GetString()));
        var belowThreshold = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), "Allowed Merchant", new(2099, 2, 2), 80m, "EGP", "EmployeePaid", categoryVersion), default);
        var belowEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, belowThreshold.Id, default);
        Assert.Equal("Passed", belowEvaluation.State);
    }

    [ExpensesPostgresFact]
    public async Task TypedPolicyBlockingRulesEnforceParticipantsSourcesCurrenciesAndMissingReceiptExceptions()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)), approvals: new TestApprovalCapability());
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var employee = Guid.CreateVersion7();
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var category = await repository.CreateCategoryAsync(new(Atlas), new(entity, $"TYPED-{Guid.CreateVersion7():N}", "Typed policy category"), default);
        var categoryVersion = (await repository.CreateCategoryVersionAsync(new(Atlas), entity, category.Id, new(true, null, new(2090, 1, 1), null), default)).Id;
        await repository.PublishCategoryVersionAsync(new(Atlas), entity, categoryVersion, new(), default);
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"BLOCK-{Guid.CreateVersion7():N}", "Typed blocking policy"), default);
        using var rules = JsonDocument.Parse($"{{\"requiresParticipants\":true,\"blockedPaymentSources\":[\"CorporateCard\"],\"blockedCurrencyCodes\":[\"USD\"],\"blockedEmployeeIds\":[\"{employee:D}\"],\"blockedCategoryVersionIds\":[\"{categoryVersion:D}\"],\"receiptRequired\":true,\"allowMissingReceiptException\":false}}");
        var version = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2099, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, version.Id, new(), default);

        var employeeBlocked = await repository.CreateAsync(new(Atlas), new(entity, employee, "Typed rules", new(2099, 2, 1), 75m, "EGP", "EmployeePaid", categoryVersion), default);
        var evaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, employeeBlocked.Id, default);
        Assert.Equal("Blocked", evaluation.State);
        var findings = evaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(item => item.GetString()).ToArray();
        Assert.Contains("EmployeeBlocked", findings);
        Assert.Contains("CategoryBlocked", findings);
        Assert.Contains("ParticipantsRequired", findings);
        Assert.Contains("ReceiptRequired", findings);

        await repository.AddEvidenceAsync(new(Atlas), entity, employeeBlocked.Id, new("Receipt", "file://expenses/typed-rules"), default);
        await repository.AddParticipantAsync(new(Atlas), entity, employeeBlocked.Id, new(null, "Customer contact"), default);
        var stillBlocked = await repository.EvaluatePolicyAsync(new(Atlas), entity, employeeBlocked.Id, default);
        Assert.Equal("Blocked", stillBlocked.State);
        Assert.DoesNotContain("ParticipantsRequired", stillBlocked.Snapshot.GetProperty("findings").EnumerateArray().Select(item => item.GetString()));

        var cardBlocked = await repository.CreateAsync(new(Atlas), new(entity, Guid.CreateVersion7(), "Card source", new(2099, 2, 2), 75m, "EGP", "CorporateCard", categoryVersion), default);
        var cardEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, cardBlocked.Id, default);
        Assert.Contains("PaymentSourceBlocked", cardEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(item => item.GetString()));
        var currencyBlocked = await repository.CreateAsync(new(Atlas), new(entity, Guid.CreateVersion7(), "Currency source", new(2099, 2, 3), 75m, "USD", "CompanyPaid", categoryVersion), default);
        var currencyEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, currencyBlocked.Id, default);
        Assert.Contains("CurrencyBlocked", currencyEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(item => item.GetString()));

        var exceptionPolicy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"EXC-{Guid.CreateVersion7():N}", "Receipt exception policy"), default);
        using var exceptionRules = JsonDocument.Parse("{\"receiptRequired\":true,\"allowMissingReceiptException\":false}");
        var exceptionVersion = await repository.CreatePolicyVersionAsync(new(Atlas), entity, exceptionPolicy.Id, new(exceptionRules.RootElement.Clone(), new(2098, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, exceptionVersion.Id, new(), default);
        var exceptionExpense = await repository.CreateAsync(new(Atlas), new(entity, Guid.CreateVersion7(), "No receipt exception", new(2098, 2, 1), 40m, "EGP", "CompanyPaid", categoryVersion), default);
        await repository.DeclareMissingReceiptAsync(new(Atlas), Guid.CreateVersion7(), entity, exceptionExpense.Id, new("Receipt is unavailable"), default);
        var exceptionEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, exceptionExpense.Id, default);
        Assert.Equal("Blocked", exceptionEvaluation.State);
        Assert.Contains("ReceiptExceptionNotAllowed", exceptionEvaluation.Snapshot.GetProperty("findings").EnumerateArray().Select(item => item.GetString()));

        var finalizationBlocked = await repository.CreateAsync(new(Atlas), new(entity, Guid.CreateVersion7(), "Policy blocked finalization", new(2099, 2, 5), 40m, "EGP", "CompanyPaid", categoryVersion), default);
        await repository.DeclareMissingReceiptAsync(new(Atlas), Guid.CreateVersion7(), entity, finalizationBlocked.Id, new("Receipt is unavailable"), default);
        var submitted = await repository.TransitionAsync(new(Atlas), entity, finalizationBlocked.Id, new(finalizationBlocked.Version), "submit", default);
        var finalizationEvaluation = await repository.EvaluatePolicyAsync(new(Atlas), entity, finalizationBlocked.Id, default);
        Assert.Equal("Blocked", finalizationEvaluation.State);
        await Assert.ThrowsAsync<ExpenseRepositoryException>(() => repository.TransitionAsync(new(Atlas), entity, finalizationBlocked.Id, new(submitted.Version), "finalize", default));
    }

    [ExpensesPostgresFact]
    public async Task ReminderScanEmitsDurableIdempotentEmployeeActionEvents()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var categoryVersion = (Guid)(await ScalarAsync(connection, "select v.id from business_expenses.expense_category_version v join business_expenses.expense_category c on c.tenant_id=v.tenant_id and c.id=v.category_id where v.tenant_id=$1 and c.legal_entity_id=$2 and v.status='Published' order by v.effective_from desc limit 1", Atlas, entity))!;
        var expense = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), $"Reminder {Guid.CreateVersion7():N}", DateOnly.FromDateTime(DateTime.UtcNow.Date), 35m, "EGP", "EmployeePaid", categoryVersion), default);
        Assert.True(await repository.ProcessReminderNotificationsAsync(new(Atlas), entity, default) >= 1);
        Assert.Equal(0, await repository.ProcessReminderNotificationsAsync(new(Atlas), entity, default));
        Assert.Equal(1, await ScalarLongAsync(connection, "select count(*) from platform.outbox_message where tenant_id=$1 and message_type='ExpenseReminderV1' and payload->>'SourceId'=$2", Atlas, expense.Id.ToString("D")));
    }

    [ExpensesPostgresFact]
    public async Task PublishedPolicyVersionsAreImmutableForHistoricalReproducibility()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator, new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)));
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var policy = await repository.CreatePolicyAsync(new(Atlas), new(entity, $"IMMUTABLE-{Guid.CreateVersion7():N}", "Immutable policy"), default);
        using var rules = JsonDocument.Parse("{\"maxAmount\":500}");
        var version = await repository.CreatePolicyVersionAsync(new(Atlas), entity, policy.Id, new(rules.RootElement.Clone(), new(2098, 1, 1)), default);
        await repository.PublishPolicyVersionAsync(new(Atlas), entity, version.Id, new(), default);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection); context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        await using var update = new NpgsqlCommand("update business_expenses.expense_policy_version set rules='{}'::jsonb where tenant_id=$1 and id=$2", connection);
        update.Parameters.AddWithValue(Atlas); update.Parameters.AddWithValue(version.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        Assert.Equal("23514", error.SqlState);
    }

    [ExpensesFinancialPostgresFact]
    public async Task SpendReportGroupsFinalizedExpensesWithPersistedFinancialTotals()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        var coordinator = new NpgsqlTransactionCoordinator(dataSource);
        var repository = new ExpenseRepository(dataSource, coordinator,
            new LedgerTransactionCapability(new LedgerRepository(dataSource, coordinator, new NpgsqlLegalEntityFinancialReadStore(dataSource), TimeProvider.System)),
            approvals: new TestApprovalCapability());
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection);
        context.Parameters.AddWithValue(Atlas.ToString("D")); await context.ExecuteNonQueryAsync();
        var entity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
        var reportDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var reportCategory = await repository.CreateCategoryAsync(new(Atlas), new(entity, $"REPORT-{Guid.CreateVersion7():N}", "Spend report acceptance"), default);
        var reportCategoryVersion = await repository.CreateCategoryVersionAsync(new(Atlas), entity, reportCategory.Id, new CreateExpenseCategoryVersionRequest(true, null, reportDate, null), default);
        var categoryVersion = (await repository.PublishCategoryVersionAsync(new(Atlas), entity, reportCategoryVersion.Id, new PublishExpenseCategoryVersionRequest(), default)).Id;
        var first = await repository.CreateAsync(new(Atlas), new(entity, Guid.NewGuid(), $"Spend report employee {Guid.CreateVersion7():N}", reportDate, 110m, "EGP", "EmployeePaid", categoryVersion), default);
        var second = await repository.CreateAsync(new(Atlas), new(entity, null, $"Spend report company {Guid.CreateVersion7():N}", reportDate, 90m, "EGP", "CompanyPaid", categoryVersion), default);
        foreach (var expense in new[] { first, second })
        {
            await repository.AddEvidenceAsync(new(Atlas), entity, expense.Id, new("Receipt", $"file://expenses/report-{expense.Id:D}"), default);
            var submitted = await repository.TransitionAsync(new(Atlas), entity, expense.Id, new(expense.Version), "submit", default);
            await repository.EvaluatePolicyAsync(new(Atlas), entity, expense.Id, default);
            var approvedVersion = await ApproveAsync(repository, new(Atlas), entity, expense.Id, submitted.Version);
            await repository.TransitionAsync(new(Atlas), entity, expense.Id, new(approvedVersion), "finalize", default);
        }

        var report = await repository.GetSpendReportAsync(new(Atlas), entity, "category", reportDate, reportDate, reportCategory.Code, 1, 10, default);
        var row = Assert.Single(report.Items);
        Assert.Equal(1, report.TotalCount);
        Assert.Equal(reportCategory.Code, row.GroupKey);
        Assert.Equal(200m, row.OriginalAmount);
        Assert.Equal(200m, row.BaseAmount);
        Assert.Equal(2, row.ExpenseCount);
    }

    private static async Task<(Guid IdentityId, Guid MembershipId)> ReadUserAsync(NpgsqlConnection connection, string prefix)
    {
        await using var command = new NpgsqlCommand("select i.id,m.id from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id where i.tenant_id=$1 and i.login_prefix=$2 and m.status='Active'", connection);
        command.Parameters.AddWithValue(Delta); command.Parameters.AddWithValue(prefix);
        await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetGuid(0), reader.GetGuid(1));
    }

    private static async Task ServeTransientOcrAsync(HttpListener listener, Guid targetFileReference = default)
    {
        var targetCalls = 0;
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                var isTarget = true;
                if (targetFileReference != default)
                {
                    using var streamReader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
                    var raw = await streamReader.ReadToEndAsync();
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.TryGetProperty("fileReference", out var prop) && prop.TryGetGuid(out var fRef))
                            isTarget = (fRef == targetFileReference);
                    }
                    catch { }
                }

                if (isTarget && Interlocked.Increment(ref targetCalls) == 1)
                {
                    context.Response.StatusCode = 503;
                    context.Response.Close();
                    continue;
                }
                var body = Encoding.UTF8.GetBytes("{\"suggestions\":{\"merchantName\":\"Worker OCR\",\"amount\":77}}");
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            }
        }
        catch (HttpListenerException) when (!listener.IsListening) { }
        catch (ObjectDisposedException) when (!listener.IsListening) { }
    }

    private static Process StartExpensesWorker(string connectionString, string providerEndpoint)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("The repository root could not be located for the Expenses Worker acceptance process.");
        var worker = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet", "run --project backend/Worker/Worker.csproj --no-build --no-restore")
            {
                WorkingDirectory = repository.FullName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        worker.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development";
        worker.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString;
        worker.StartInfo.Environment["TODIR_EXPENSES_OCR_PROVIDER_URL"] = providerEndpoint;
        worker.StartInfo.Environment["TODIR_RABBITMQ_HOST"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "127.0.0.1";
        worker.StartInfo.Environment["TODIR_RABBITMQ_PORT"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT") ?? "5672";
        worker.StartInfo.Environment["TODIR_RABBITMQ_USER"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        worker.StartInfo.Environment["TODIR_RABBITMQ_PASSWORD"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? "todir-dev-only";
        worker.StartInfo.Environment["TODIR_RABBITMQ_VHOST"] = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        worker.Start();
        return worker;
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitForExpenseRowLockWaitAsync(NpgsqlDataSource dataSource, int minimumWaiters = 1)
    {
        var deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5;
        while (Stopwatch.GetTimestamp() < deadline)
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            await using var command = new NpgsqlCommand("select count(*) from pg_stat_activity where wait_event_type='Lock' and state='active' and query ilike '%business_expenses.expense%' and query ilike '%for update%'", connection);
            var waiters = Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            if (waiters >= minimumWaiters) return;
            await Task.Delay(25);
        }

        throw new TimeoutException($"Expected at least {minimumWaiters} Expenses row-lock waiter(s), but the overlap was not observed.");
    }

    private static async Task<bool> HasTablePrivilegeAsync(NpgsqlConnection connection, string table, string privilege)
    {
        await using var command = new NpgsqlCommand("select has_table_privilege(current_user,$1,$2)", connection);
        command.Parameters.AddWithValue(table);
        command.Parameters.AddWithValue(privilege);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<bool> HasFunctionPrivilegeAsync(NpgsqlConnection connection, string signature, string privilege)
    {
        await using var command = new NpgsqlCommand("select has_function_privilege(current_user,$1,$2)", connection);
        command.Parameters.AddWithValue(signature);
        command.Parameters.AddWithValue(privilege);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, params object[] values)
    { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); return await command.ExecuteScalarAsync(); }
    private static async Task<object?> ScalarAsync(string connectionString, string sql, params object[] values)
    { await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync(); await SetTenantAsync(connection, Atlas); return await ScalarAsync(connection, sql, values); }
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    { await using var command = new NpgsqlCommand(sql, connection); foreach (var value in values) command.Parameters.AddWithValue(value); await command.ExecuteNonQueryAsync(); }
    private static async Task SetTenantAsync(NpgsqlConnection connection, Guid tenant)
    { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1::text,false)", connection); command.Parameters.AddWithValue(tenant.ToString("D")); await command.ExecuteNonQueryAsync(); }
    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql, params object[] values)
    { return Convert.ToInt64(await ScalarAsync(connection, sql, values), System.Globalization.CultureInfo.InvariantCulture); }
    private static async Task<(long EntryCount, decimal Debit, decimal Credit)> ReadPostingAsync(NpgsqlConnection connection, Guid expenseId)
    {
        await using var command = new NpgsqlCommand("select count(distinct e.id),coalesce(sum(l.debit),0),coalesce(sum(l.credit),0) from business_expenses.expense x join finance_ledger.journal_entry e on e.tenant_id=x.tenant_id and e.id=x.ledger_entry_id join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.journal_entry_id=e.id where x.tenant_id=$1 and x.id=$2", connection); command.Parameters.AddWithValue(Atlas); command.Parameters.AddWithValue(expenseId); await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync()); return (reader.GetInt64(0), reader.GetDecimal(1), reader.GetDecimal(2));
    }

    private static async Task<long> ApproveAsync(ExpenseRepository repository, TenantId tenant, Guid entity, Guid expenseId, long submittedVersion)
    {
        var requester = Guid.CreateVersion7();
        var requesterMembership = Guid.CreateVersion7();
        var decider = Guid.CreateVersion7();
        var deciderMembership = Guid.CreateVersion7();
        var pending = await repository.RequestApprovalAsync(tenant, requester, requesterMembership, entity, expenseId, "Test request", default);
        var decision = await repository.DecideApprovalAsync(tenant, decider, deciderMembership, entity, expenseId, new(pending.RequestId, "Approved", "Test decision"), default);
        Assert.Equal(submittedVersion, decision.ResourceVersion);
        return decision.ResourceVersion + 1;
    }

    private sealed class TestApprovalCapability : IPlatformApprovalCapability
    {
        private readonly Dictionary<Guid, PlatformApprovalRequestResult> requests = [];

        public int RequestCount => requests.Count;

        public Task<PlatformApprovalRequestResult> RequestAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId, string ownerModule, string ownerEntityType, Guid ownerEntityId, long resourceVersion, Guid? policyVersionId, string? reason, string requesterPermission = "platform.approval.request", CancellationToken cancellationToken = default)
        {
            var result = new PlatformApprovalRequestResult(Guid.CreateVersion7(), legalEntityId, ownerModule, ownerEntityType, ownerEntityId, resourceVersion, policyVersionId, "Pending", null, reason, DateTimeOffset.UtcNow, null);
            requests[result.Id] = result;
            return Task.FromResult(result);
        }

        public Task<PlatformApprovalRequestResult> DecideAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid requestId, string decision, string? reason, CancellationToken cancellationToken = default)
        {
            var current = requests[requestId];
            var result = current with { State = decision, DecidedBy = actorId, DecisionReason = reason, DecidedAt = DateTimeOffset.UtcNow };
            requests[requestId] = result;
            return Task.FromResult(result);
        }

        public Task<PlatformApprovalRequestResult?> GetAsync(TenantId tenantId, Guid requestId, CancellationToken cancellationToken = default) => Task.FromResult(requests.GetValueOrDefault(requestId));
    }

    private sealed class FailingOcrProvider : IExpenseOcrProvider
    {
        public Task<ExpenseOcrResult> ExtractAsync(TenantId tenant, Guid fileReference, CancellationToken cancellationToken = default) =>
            throw new ExpenseOcrProviderException("expenses.ocr_provider_unavailable", "test provider unavailable");
    }

    private sealed class FailingReverseLedgerPostingCapability : ITransactionalLedgerPostingCapability
    {
        private static Task<LedgerPostingResult> FailAsync() => Task.FromException<LedgerPostingResult>(new InvalidOperationException("bc01_ledger_reversal_injected_failure"));

        public Task<LedgerPostingResult> PostExplicitAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, ExplicitLedgerPostingPayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostPayrollAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, PayrollPostedPayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostExpenseAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, ExpenseRecognizedPayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> ReverseAsync(TenantId tenantId, LegalEntityId legalEntityId, Guid originalEntryId, DateOnly reversalDate, DateOnly? autoReversalDate, string reason, Guid actorId, Guid correlationId, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostSettlementFxDifferenceAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, SettlementFxDifferencePayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostSettlementWriteOffAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, SettlementWriteOffPayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostPosCashSaleAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, PosCashSalePostingPayload payload, CancellationToken cancellationToken = default) => FailAsync();
        public Task<LedgerPostingResult> PostBankOriginatedAsync(ITransactionContext context, AccountingFactEnvelope<IAccountingFactPayload> fact, BankOriginatedFinancialEventPayload payload, CancellationToken cancellationToken = default) => FailAsync();
    }

    private sealed class SuccessfulOcrProvider : IExpenseOcrProvider
    {
        public Task<ExpenseOcrResult> ExtractAsync(TenantId tenant, Guid fileReference, CancellationToken cancellationToken = default)
        {
            using var suggestions = JsonDocument.Parse("{\"merchantName\":\"OCR success\",\"amount\":65}");
            return Task.FromResult(new ExpenseOcrResult(suggestions.RootElement.Clone()));
        }
    }

    private sealed class FlakyOcrProvider : IExpenseOcrProvider
    {
        private int attempts;

        public Task<ExpenseOcrResult> ExtractAsync(TenantId tenant, Guid fileReference, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref attempts) == 1)
                throw new ExpenseOcrProviderException("expenses.ocr_provider_unavailable", "transient test failure");
            using var suggestions = JsonDocument.Parse("{\"merchantName\":\"Recovered merchant\",\"amount\":70}");
            return Task.FromResult(new ExpenseOcrResult(suggestions.RootElement.Clone()));
        }
    }

    [Fact]
    public async Task ConfiguredOcrProviderUsesTenantScopedRequestAndReturnsSuggestions()
    {
        var tenant = new TenantId(Guid.CreateVersion7());
        var fileReference = Guid.CreateVersion7();
        var handler = new OcrHttpHandler();
        using var client = new HttpClient(handler);
        var provider = new ConfiguredExpenseOcrProvider(client, "https://ocr.test/extract");

        var result = await provider.ExtractAsync(tenant, fileReference);

        Assert.Equal("Acme", result.Suggestions.GetProperty("merchant").GetString());
        Assert.Equal(tenant.Value, handler.TenantId);
        Assert.Equal(fileReference, handler.FileReference);
    }

    private sealed class OcrHttpHandler : HttpMessageHandler
    {
        public Guid TenantId { get; private set; }
        public Guid FileReference { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            TenantId = document.RootElement.GetProperty("tenantId").GetGuid();
            FileReference = document.RootElement.GetProperty("fileReference").GetGuid();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"suggestions\":{\"merchant\":\"Acme\"}}", System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class RecordingTaxCapability : ITaxCapabilities
    {
        public bool Called { get; private set; }
        public Task<TaxResultContract> CalculateAsync(TaxContextContract context, CancellationToken cancellationToken = default)
        {
            Called = true;
            var explanation = new TaxExplanationContract("local-test", "1", context.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "EG-C", "Registered", null, null, null, ["VAT"], "PerLine", "Expense tax test");
            return Task.FromResult(new TaxResultContract("Evaluated", "Standard", "100", "14", "114", [], "EG-C", "Registered", "expense-tax-v1", "expense-calc-v1", explanation));
        }

        public async Task<IReadOnlyList<TaxResultContract>> CalculateBatchAsync(IReadOnlyList<TaxContextContract> contexts, CancellationToken cancellationToken = default)
        {
            var results = new List<TaxResultContract>(contexts.Count);
            foreach (var context in contexts) results.Add(await CalculateAsync(context, cancellationToken));
            return results;
        }

        public Task<TaxSnapshotContract> CaptureSnapshotAsync(TaxSnapshotCaptureContract snapshot, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceDocumentValidationResult> ValidateInvoiceDocumentAsync(InvoiceDocumentValidationRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class TestAdvancePaymentCapability : IBusinessAdvancePaymentCapability
    {
        public Task<BusinessAdvancePaymentResult> IssueBusinessAdvanceAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid correlationId, Guid legalEntityId, Guid advanceId, Guid paymentAccountId, string method, decimal amount, string currencyCode, DateOnly paymentDate, DateOnly postingDate, string idempotencyKey, CancellationToken cancellationToken) => Task.FromResult(new BusinessAdvancePaymentResult(Guid.CreateVersion7(), amount, currencyCode, "Completed"));
        public Task<BusinessAdvancePaymentResult> ReturnBusinessAdvanceAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid correlationId, Guid legalEntityId, Guid advanceId, Guid paymentAccountId, string method, decimal amount, string currencyCode, DateOnly paymentDate, DateOnly postingDate, string idempotencyKey, CancellationToken cancellationToken) => Task.FromResult(new BusinessAdvancePaymentResult(Guid.CreateVersion7(), amount, currencyCode, "Completed"));
    }

    private sealed class MismatchedRepaymentPaymentCapability : IEmployeeRepaymentPaymentCapability
    {
        public Task<EmployeeRepaymentPaymentResult> ReceiveEmployeeRepaymentAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid correlationId, Guid legalEntityId, Guid repaymentId, Guid paymentAccountId, string method, decimal amount, string currencyCode, DateOnly paymentDate, DateOnly postingDate, string idempotencyKey, CancellationToken cancellationToken)
            => Task.FromResult(new EmployeeRepaymentPaymentResult(Guid.CreateVersion7(), amount - 1m, currencyCode, "Completed"));
    }

    private sealed class ExpensesPostgresFactAttribute : FactAttribute
    {
        public ExpensesPostgresFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION"))) Skip = "Set TODIR_EXPENSES_TEST_CONNECTION for PostgreSQL acceptance."; }
    }

    private sealed class ExpensesWorkerFactAttribute : FactAttribute
    {
        public ExpensesWorkerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_EXPENSES_TEST_CONNECTION"))) Skip = "Set TODIR_EXPENSES_TEST_CONNECTION for PostgreSQL acceptance.";
            else if (!string.Equals(Environment.GetEnvironmentVariable("TODIR_EXPENSES_RUN_WORKER_ACCEPTANCE"), "1", StringComparison.Ordinal)) Skip = "Set TODIR_EXPENSES_RUN_WORKER_ACCEPTANCE=1 with RabbitMQ for optional live Worker acceptance.";
        }
    }

    private sealed class ExpensesFinancialPostgresFactAttribute : FactAttribute
    {
        public ExpensesFinancialPostgresFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION"))) Skip = "Set TODIR_EXPENSES_FINANCIAL_TEST_CONNECTION for isolated financial acceptance."; }
    }
}
