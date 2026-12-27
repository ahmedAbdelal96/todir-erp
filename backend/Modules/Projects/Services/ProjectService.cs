using Modules.Projects.DTOs;
using Modules.Projects.Repositories;
using Modules.Projects.Entities;
using Shared.Primitives.Identifiers;
using Shared.Contracts.Projects;
using Shared.Contracts.Invoicing;
using Shared.Contracts.Subledger;
using Shared.Contracts.Construction;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Todir.Sales.Contracts;

namespace Modules.Projects.Services;

public sealed class ProjectService(ProjectsRepository repository, IInvoicingSourceCapabilities invoicing, ISalesQuotationCapabilities sales, ISubledgerCapabilities? subledger = null, IConstructionCertificateSourceReader? construction = null, IConstructionAwardSourceReader? constructionAwards = null) : IProjectCapitalizationCapability, IProjectReferenceReader, IProjectCostFactReader, IProjectCostFactWriter, IProjectSourceIntegrationCapabilities
{
    public async Task<Guid> CreateFromConstructionAwardAsync(TenantId tenant, Guid actor, Guid membership,
        CreateProjectFromConstructionAwardRequest request, Guid correlationId, CancellationToken cancellationToken = default)
    {
        if (constructionAwards is null || request.EstimateId == Guid.Empty || request.LegalEntityId == Guid.Empty ||
            request.AwardedRevision < 1 || string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 200)
            throw new ProjectException("projects.construction_source_invalid");
        var source = await constructionAwards.GetAwardSourceAsync(tenant, request.LegalEntityId, request.EstimateId, cancellationToken);
        if (source is null || source.EstimateId != request.EstimateId || source.LegalEntityId != request.LegalEntityId ||
            source.Revision != request.AwardedRevision || source.CustomerPartyId == Guid.Empty || source.AwardedValue <= 0 ||
            decimal.Round(source.AwardedValue, 4) != source.AwardedValue)
            throw new ProjectException("projects.construction_source_not_eligible");
        var name = (request.Name ?? source.Name).Trim();
        if (name.Length is < 1 or > 200) throw new ProjectException("projects.name_invalid");
        return await repository.CreateFromConstructionAwardAsync(tenant, actor, request, source, name, correlationId, cancellationToken);
    }
    public async Task<Guid> RequestConstructionInvoiceAsync(TenantId tenant, Guid actor, Guid membership, Guid legalEntityId,
        Guid certificateId, decimal amount, string idempotencyKey, Guid correlationId, CancellationToken cancellationToken = default)
    {
        if (construction is null || certificateId == Guid.Empty || amount <= 0 || decimal.Round(amount, 4) != amount ||
            string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200)
            throw new ProjectException("projects.construction_source_invalid");
        var source = await construction.GetCertificateSourceAsync(tenant, legalEntityId, certificateId, cancellationToken);
        if (source is null || source.LegalEntityId != legalEntityId || source.CertificateId != certificateId || source.Direction != "Customer" ||
            source.PartyId == Guid.Empty || string.IsNullOrWhiteSpace(source.Fingerprint) || source.Lines.Count is < 1 or > 1000 ||
            source.Lines.Any(line => line.NetAmount <= 0 || line.NetAmount != line.GrossAmount || decimal.Round(line.NetAmount, 4) != line.NetAmount) ||
            source.Lines.Select(line => line.ContractLineId).Distinct().Count() != source.Lines.Count)
            throw new ProjectException("projects.construction_source_not_eligible");
        var total = source.Lines.Sum(line => line.NetAmount);
        if (amount > total) throw new ProjectException("projects.invoice_amount_invalid");
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"construction:{certificateId:D}:{idempotencyKey.Trim()}"))).ToLowerInvariant();
        var prepared = await repository.PrepareConstructionInvoiceAsync(tenant, actor, source, total, amount, key, correlationId, cancellationToken);
        if (prepared.Request.InvoiceId is { } existingInvoice) return existingInvoice;
        var remaining = amount;
        var skip = prepared.PreviouslyInvoiced;
        var lines = new List<InvoiceSourceLineContract>();
        foreach (var line in source.Lines.OrderBy(line => line.ContractLineId))
        {
            var consumed = Math.Min(skip, line.NetAmount); skip -= consumed;
            var portion = Math.Min(remaining, line.NetAmount - consumed); remaining -= portion;
            if (portion > 0) lines.Add(new(null, null, "EA", line.Description, "1", portion.ToString(CultureInfo.InvariantCulture), null,
                "ProjectBilling", $"{certificateId:D}:{line.ContractLineId:D}"));
        }
        if (remaining != 0) throw new ProjectException("projects.invoice_allocation_mismatch");
        var date = prepared.RequestDate;
        var draft = new InvoiceSourceDocumentContract("projects", source.ProjectId, $"ProjectBilling:{prepared.Request.Id:D}",
            $"construction:{prepared.Request.Id:D}", "Receivable", legalEntityId, null, source.PartyId, null, date, date, date,
            source.CertifiedOn, source.CurrencyCode, "Exclusive", null, null, null, lines);
        var invoice = await invoicing.CreateDraftFromSourceAsync(tenant, actor, membership, draft, correlationId, cancellationToken);
        await repository.ApplyInvoiceResultAsync(tenant, actor, prepared.Request.Id, new("Accepted", invoice), cancellationToken);
        return invoice;
    }
    public Task<string> GetDatabaseNameAsync(TenantId tenant, CancellationToken ct) => repository.GetDatabaseNameAsync(tenant, ct);

    public Task<ProjectDetail> CreateAsync(TenantId tenant, Guid actor, Guid membership, CreateProjectRequest request, Guid correlationId, CancellationToken ct) => repository.CreateAsync(tenant, actor, membership, request, correlationId, ct);
    public async Task<ProjectDetail> CreateFromSalesSourceAsync(TenantId tenant, Guid actor, Guid membership, CreateProjectFromSalesSourceRequest request, Guid correlationId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 200) throw new ProjectException("projects.idempotency_key_invalid");
        var source = await sales.GetAcceptedQuotationAsync(tenant, request.LegalEntityId, request.QuotationId, request.AcceptedRevision, ct)
            ?? throw new ProjectException("projects.sales_source_not_accepted");
        return await repository.CreateFromSalesSourceAsync(tenant, actor, membership, request, source, correlationId, ct);
    }
    public Task<PagedResult<ProjectListItem>> ListAsync(TenantId tenant, Guid legalEntityId, string? search, string? state, string? projectType, int page, int pageSize, CancellationToken ct) => repository.ListAsync(tenant, legalEntityId, search, state, projectType, page, pageSize, ct);
    public Task<ProjectDetail?> GetAsync(TenantId tenant, Guid projectId, CancellationToken ct) => repository.GetAsync(tenant, projectId, ct);
    public async Task<ProjectReference?> FindAsync(TenantId tenantId, Guid projectId, CancellationToken cancellationToken = default)
    {
        var project = await repository.GetAsync(tenantId, projectId, cancellationToken);
        return project is null ? null : new ProjectReference(tenantId, project.Id, project.LegalEntityId, project.LifecycleState);
    }
    public Task<bool> ContainsTaskAsync(TenantId tenantId, Guid projectId, Guid taskId, CancellationToken cancellationToken = default) =>
        repository.ContainsTaskAsync(tenantId, projectId, taskId, cancellationToken);
    public Task<ProjectDetail> UpdateAsync(TenantId tenant, Guid actor, Guid projectId, UpdateProjectRequest request, CancellationToken ct) => repository.UpdateAsync(tenant, actor, projectId, request, ct);
    public Task<ProjectDetail> TransitionAsync(TenantId tenant, Guid actor, Guid projectId, string state, long version, CancellationToken ct) => repository.TransitionAsync(tenant, actor, projectId, state, version, ct);
    public Task<ProjectTaskView> AddTaskAsync(TenantId tenant, Guid actor, Guid projectId, CreateProjectTaskRequest request, CancellationToken ct) => repository.AddTaskAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectTaskView>> ListTasksAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListTasksAsync(tenant, projectId, page, pageSize, ct);
    public Task<TaskDependencyView> AddDependencyAsync(TenantId tenant, Guid actor, Guid projectId, CreateTaskDependencyRequest request, CancellationToken ct) => repository.AddDependencyAsync(tenant, actor, projectId, request, ct);
    public Task<MilestoneView> AddMilestoneAsync(TenantId tenant, Guid actor, Guid projectId, CreateMilestoneRequest request, CancellationToken ct) => repository.AddMilestoneAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<MilestoneView>> ListMilestonesAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListMilestonesAsync(tenant, projectId, page, pageSize, ct);
    public Task<MilestoneView> MilestoneActionAsync(TenantId tenant, Guid actor, Guid milestoneId, string action, MilestoneActionRequest request, CancellationToken ct) => repository.MilestoneActionAsync(tenant, actor, milestoneId, action, request, ct);
    public Task<ProjectTeamMemberView> AddTeamMemberAsync(TenantId tenant, Guid actor, Guid projectId, AddProjectTeamMemberRequest request, CancellationToken ct) => repository.AddTeamMemberAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectTeamMemberView>> ListTeamAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListTeamAsync(tenant, projectId, page, pageSize, ct);
    public Task<TimeEntryView> CreateTimeAsync(TenantId tenant, Guid actor, CreateTimeEntryRequest request, CancellationToken ct) => repository.CreateTimeAsync(tenant, actor, request, ct);
    public Task<TimeEntryView> TimeActionAsync(TenantId tenant, Guid actor, Guid timeId, string action, TimeActionRequest request, CancellationToken ct) => repository.TimeActionAsync(tenant, actor, timeId, action, request.Version, request.Reason, ct);
    public Task<PagedResult<TimeEntryView>> ListTimeAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListTimeAsync(tenant, projectId, page, pageSize, ct);
    public Task<RateCardView> CreateRateCardAsync(TenantId tenant, Guid actor, CreateRateCardRequest request, CancellationToken ct) => repository.CreateRateCardAsync(tenant, actor, request, ct);
    public Task<BudgetView> CreateBudgetAsync(TenantId tenant, Guid actor, Guid projectId, CreateBudgetRequest request, CancellationToken ct) => repository.CreateBudgetAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<BudgetView>> ListBudgetsAsync(TenantId tenant, Guid projectId, int page = 1, int pageSize = 50, CancellationToken ct = default) => repository.ListBudgetsAsync(tenant, projectId, page, pageSize, ct);
    public Task<PagedResult<BillableChargeView>> ListChargesAsync(TenantId tenant, Guid projectId, int page = 1, int pageSize = 50, CancellationToken ct = default) => repository.ListChargesAsync(tenant, projectId, page, pageSize, ct);
    public Task<BudgetVersionView> CreateBudgetRevisionAsync(TenantId tenant, Guid actor, Guid projectId, Guid budgetId, CreateBudgetRevisionRequest request, CancellationToken ct) => repository.CreateBudgetRevisionAsync(tenant, actor, projectId, budgetId, request, ct);
    public Task<BudgetVersionView> ApproveBudgetVersionAsync(TenantId tenant, Guid actor, Guid budgetVersionId, CancellationToken ct) => repository.ApproveBudgetVersionAsync(tenant, actor, budgetVersionId, ct);
    public Task<ForecastView> CreateForecastAsync(TenantId tenant, Guid actor, Guid projectId, CreateForecastRequest request, CancellationToken ct) => repository.CreateForecastAsync(tenant, actor, projectId, request, ct);
    public Task<CostFactView> RecordCostFactAsync(TenantId tenant, Guid actor, RecordCostFactRequest request, Guid correlationId, CancellationToken ct) => repository.RecordCostFactAsync(tenant, actor, request, correlationId, ct);
    public Task<CommitmentView> RecordCommitmentAsync(TenantId tenant, RecordCommitmentRequest request, CancellationToken ct) => repository.UpsertCommitmentAsync(tenant, request, ct);
    public async Task<FinancialSummary> GetSummaryAsync(TenantId tenant, Guid projectId, CancellationToken ct)
    {
        var summary = await repository.SummaryAsync(tenant, projectId, ct);
        if (subledger is null) return summary;
        var collected = 0m;
        var outstanding = 0m;
        var settlementCurrency = summary.CurrencyCode;
        foreach (var (invoiceId, legalEntityId) in await repository.ListInvoiceSourcesAsync(tenant, projectId, ct))
        {
            var settlement = await subledger.GetSourceSettlementSummaryAsync(tenant, new(legalEntityId), "Invoice", invoiceId, ct);
            if (settlement is null) continue;
            if (string.IsNullOrWhiteSpace(settlement.TransactionCurrency)) throw new ProjectException("projects.settlement_currency_missing");
            settlementCurrency ??= settlement.TransactionCurrency.Trim().ToUpperInvariant();
            if (!string.Equals(settlementCurrency, settlement.TransactionCurrency.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ProjectException("projects.settlement_currency_mismatch");
            collected += ParseMoney(settlement.SettledAmount, "settled");
            outstanding += ParseMoney(settlement.OpenAmount, "open");
        }
        return summary with { Collected = collected, Outstanding = outstanding, CurrencyCode = settlementCurrency };
    }

    private static decimal ParseMoney(string value, string field)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0m
            ? parsed
            : throw new ProjectException($"projects.settlement_{field}_amount_invalid");
    public Task<BillingRuleView> CreateBillingRuleAsync(TenantId tenant, Guid actor, Guid projectId, CreateBillingRuleRequest request, CancellationToken ct) => repository.CreateBillingRuleAsync(tenant, actor, projectId, request, ct);
    public Task<BillableChargeView> CreateChargeAsync(TenantId tenant, Guid actor, CreateBillableChargeRequest request, CancellationToken ct) => repository.CreateChargeAsync(tenant, actor, request, ct);
    public async Task<InvoiceRequestView> RequestInvoiceAsync(TenantId tenant, Guid actor, Guid membership, RequestInvoiceRequest request, Guid correlationId, CancellationToken ct)
    {
        var project = await repository.GetAsync(tenant, request.ProjectId, ct) ?? throw new ProjectException("projects.project_not_found");
        if (project.CustomerPartyId is null) throw new ProjectException("projects.customer_required");
        var invoiceRequest = await repository.RequestInvoiceAsync(tenant, actor, request, correlationId, ct);
        if (invoiceRequest.State is "Accepted" or "Completed" or "Rejected" or "Cancelled") return invoiceRequest;
        var charges = await repository.ListInvoiceChargeSourcesAsync(tenant, request.ProjectId, request.ChargeIds, ct);
        var source = new InvoiceSourceDocumentContract("projects", request.ProjectId, $"ProjectBilling:{invoiceRequest.Id:D}", request.IdempotencyKey, "Receivable", project.LegalEntityId, null,
            project.CustomerPartyId.Value, null, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow), null,
            request.CurrencyCode.ToUpperInvariant(), "Exclusive", null, null, null, charges.Select(charge => new InvoiceSourceLineContract(null, null, "EA", charge.Description, "1", charge.BillableAmount.ToString(System.Globalization.CultureInfo.InvariantCulture), null, "ProjectBilling", charge.Id.ToString("D"))).ToArray());
        var invoiceId = await invoicing.CreateDraftFromSourceAsync(tenant, actor, membership, source, correlationId, ct);
        return await repository.ApplyInvoiceResultAsync(tenant, actor, invoiceRequest.Id, new ApplyInvoiceResultRequest("Accepted", invoiceId), ct);
    }
    public Task<InvoiceRequestView> ApplyInvoiceResultAsync(TenantId tenant, Guid actor, Guid invoiceRequestId, ApplyInvoiceResultRequest request, CancellationToken ct) => repository.ApplyInvoiceResultAsync(tenant, actor, invoiceRequestId, request, ct);
    public Task<PagedResult<ChangeRequestView>> ListChangesAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListChangesAsync(tenant, projectId, page, pageSize, ct);
    public Task<ChangeRequestView> CreateChangeAsync(TenantId tenant, Guid actor, Guid projectId, CreateChangeRequest request, CancellationToken ct) => repository.CreateChangeAsync(tenant, actor, projectId, request, ct);
    public Task<ChangeRequestView> DecideChangeAsync(TenantId tenant, Guid actor, Guid projectId, Guid changeId, ChangeDecisionRequest request, CancellationToken ct) => repository.DecideChangeAsync(tenant, actor, projectId, changeId, request, ct);
    public Task<CloseView> GetCloseReadinessAsync(TenantId tenant, Guid projectId, CancellationToken ct) => repository.CloseReadinessAsync(tenant, projectId, ct);
    public Task<CloseView> CloseAsync(TenantId tenant, Guid actor, Guid projectId, CancellationToken ct) => repository.CloseAsync(tenant, actor, projectId, ct);
    public Task<CloseView> ReopenAsync(TenantId tenant, Guid actor, Guid projectId, CancellationToken ct) => repository.ReopenAsync(tenant, actor, projectId, ct);
    public Task<CapitalHandoffView> CreateCapitalHandoffAsync(TenantId tenant, Guid actor, Guid projectId, CapitalHandoffRequest request, Guid correlationId, CancellationToken ct) => repository.CreateCapitalHandoffAsync(tenant, actor, projectId, request, correlationId, ct);

    public async Task<ProjectCapitalizationResult> RequestAsync(ProjectCapitalizationRequest request, CancellationToken cancellationToken = default)
    {
        var handoff = await repository.CreateCapitalHandoffAsync(request.TenantId, request.ActorId, request.ProjectId,
            new CapitalHandoffRequest(request.CostFactId, request.Amount, request.CurrencyCode, request.IdempotencyKey),
            Guid.CreateVersion7(), cancellationToken);
        return new(handoff.State, handoff.ExternalReference, null);
    }

    public Task<IReadOnlyList<ProjectCostFactContract>> ListAsync(TenantId tenantId, Guid projectId, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default) => repository.ListCostFactsAsync(tenantId, projectId, from, to, cancellationToken);

    public async Task<ProjectCostFactContract> RecordAsync(ProjectCostFactIngress request, Guid correlationId, CancellationToken cancellationToken = default)
    {
        var result = await repository.RecordCostFactAsync(request.TenantId, request.ActorId,
            new RecordCostFactRequest(request.ProjectId, request.TaskId, request.SourceModule, request.SourceType, request.SourceId, request.SourceLineRef,
                request.CostCategory, request.OriginalCurrency, request.OriginalAmount, request.BaseCurrency, request.BaseAmount, request.ExchangeRate,
                request.FactDate, request.IdempotencyKey, request.CorrectionOfId, request.LegalEntityId), correlationId, cancellationToken);
        return new(result.ProjectId, result.SourceModule, result.SourceType, result.SourceId, result.CostCategory, result.BaseAmount, result.BaseCurrency,
            request.FactDate, result.Id, result.CorrectionOfId, result.OriginalAmount, result.OriginalCurrency, result.State);
    }

    public Task<ProjectCostFactContract> RecordCostAsync(ProjectCostFactIngress request, Guid correlationId, CancellationToken cancellationToken = default) => RecordAsync(request, correlationId, cancellationToken);
    public Task ApplySupplierInvoiceActualAsync(TenantId tenant, Guid actorId, Guid projectId, string purchaseOrderId, string invoiceId, decimal amount,
        string currencyCode, DateOnly factDate, Guid? legalEntityId, Guid correlationId, CancellationToken cancellationToken = default)
        => repository.ApplySupplierInvoiceActualAsync(tenant, actorId, projectId, purchaseOrderId, invoiceId, amount, currencyCode, factDate, legalEntityId, correlationId, cancellationToken);
    public Task ApplySupplierInvoiceCorrectionAsync(TenantId tenant, Guid actorId, Guid projectId, string purchaseOrderId, string correctionInvoiceId,
        string originalInvoiceId, decimal amount, string currencyCode, DateOnly factDate, Guid? legalEntityId, Guid correlationId, CancellationToken cancellationToken = default)
        => repository.ApplySupplierInvoiceCorrectionAsync(tenant, actorId, projectId, purchaseOrderId, correctionInvoiceId, originalInvoiceId, amount, currencyCode, factDate, legalEntityId, correlationId, cancellationToken);

    public async Task<ProjectCostFactContract?> RecordReversalAsync(TenantId tenant, Guid actor, Guid projectId,
        string sourceModule, string sourceId, decimal originalCurrencyAmount, string originalCurrencyCode,
        decimal baseAmount, string baseCurrencyCode, DateOnly factDate, string idempotencyKey, Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        var result = await repository.RecordReversalAsync(tenant, actor, projectId, sourceModule, sourceId,
            originalCurrencyAmount, originalCurrencyCode, baseAmount, baseCurrencyCode, factDate, idempotencyKey,
            correlationId, cancellationToken);
        return result is null ? null : new(result.ProjectId, result.SourceModule, result.SourceType, result.SourceId, result.CostCategory,
            result.BaseAmount, result.BaseCurrency, factDate, result.Id, result.CorrectionOfId, result.OriginalAmount, result.OriginalCurrency, result.State);
    }

    public async Task RecordCommitmentAsync(ProjectCommitmentIngress request, CancellationToken cancellationToken = default)
    {
        await repository.UpsertCommitmentAsync(request.TenantId,
            new RecordCommitmentRequest(request.ProjectId, request.SourceModule, request.SourceId, request.CommitmentDate,
                request.CurrencyCode, request.CommittedAmount, request.ActualizedAmount, request.IdempotencyKey, request.LegalEntityId), cancellationToken);
    }

    public Task CancelCommitmentAsync(TenantId tenant, Guid projectId, string sourceModule, string sourceId, CancellationToken cancellationToken = default) => repository.CancelCommitmentAsync(tenant, projectId, sourceModule, sourceId, cancellationToken);
    public Task CompleteInvoiceAsync(TenantId tenant, Guid projectId, Guid invoiceRequestId, Guid invoiceId, decimal invoicedAmount, string currencyCode, CancellationToken cancellationToken = default) => repository.CompleteInvoiceAsync(tenant, projectId, invoiceRequestId, invoiceId, invoicedAmount, currencyCode, cancellationToken);
    public Task<bool> ApplyInvoiceCorrectionAsync(TenantId tenant, Guid projectId, Guid correctionInvoiceId, Guid originalInvoiceId, decimal amount, string currencyCode, CancellationToken cancellationToken = default) => repository.ApplyInvoiceCorrectionAsync(tenant, projectId, correctionInvoiceId, originalInvoiceId, amount, currencyCode, cancellationToken);
    public Task ApplyCapitalHandoffResultAsync(TenantId tenant, Guid handoffId, string state, string? externalReference, CancellationToken cancellationToken = default) => repository.ApplyCapitalHandoffResultAsync(tenant, handoffId, state, externalReference, cancellationToken);
    public Task<ProjectTemplateView> CreateTemplateAsync(TenantId tenant, Guid actor, CreateProjectTemplateRequest request, CancellationToken ct) => repository.CreateTemplateAsync(tenant, actor, request, ct);
    public Task<PagedResult<ProjectTemplateView>> ListTemplatesAsync(TenantId tenant, Guid? legalEntityId, int page, int pageSize, CancellationToken ct) => repository.ListTemplatesAsync(tenant, legalEntityId, page, pageSize, ct);
    public Task<ProjectResourceRequirementView> AddResourceRequirementAsync(TenantId tenant, Guid actor, Guid projectId, CreateResourceRequirementRequest request, CancellationToken ct) => repository.AddResourceRequirementAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectResourceRequirementView>> ListResourceRequirementsAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListResourceRequirementsAsync(tenant, projectId, page, pageSize, ct);
    public Task<ProjectResourceAllocationView> AllocateResourceAsync(TenantId tenant, Guid actor, Guid projectId, AllocateProjectResourceRequest request, CancellationToken ct) => repository.AllocateResourceAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectResourceAllocationView>> ListResourceAllocationsAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListResourceAllocationsAsync(tenant, projectId, page, pageSize, ct);
    public Task<ProjectDeliverableView> AddDeliverableAsync(TenantId tenant, Guid actor, Guid projectId, CreateProjectDeliverableRequest request, CancellationToken ct) => repository.AddDeliverableAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectDeliverableView>> ListDeliverablesAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListDeliverablesAsync(tenant, projectId, page, pageSize, ct);
    public Task<ProjectDeliverableView> DeliverableActionAsync(TenantId tenant, Guid actor, Guid deliverableId, string action, DeliverableActionRequest request, CancellationToken ct) => repository.DeliverableActionAsync(tenant, actor, deliverableId, action, request, ct);
    public Task<ProjectDocumentView> AddDocumentAsync(TenantId tenant, Guid actor, Guid projectId, CreateProjectDocumentRequest request, CancellationToken ct) => repository.AddDocumentAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectDocumentView>> ListDocumentsAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListDocumentsAsync(tenant, projectId, page, pageSize, ct);
    public Task<PagedResult<ProjectTimelineEventView>> ListTimelineAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListTimelineAsync(tenant, projectId, page, pageSize, ct);
    public Task<BillingPlanLineView> AddBillingPlanLineAsync(TenantId tenant, Guid actor, Guid projectId, CreateBillingPlanLineRequest request, CancellationToken ct) => repository.AddBillingPlanLineAsync(tenant, actor, projectId, request, ct);
    public Task<IReadOnlyList<BillableChargeView>> GenerateBillingChargesAsync(TenantId tenant, Guid actor, Guid projectId, Guid billingRuleId, CancellationToken ct) => repository.GenerateBillingChargesAsync(tenant, actor, projectId, billingRuleId, ct);
    public Task<ProjectBaselineView> CreateBaselineAsync(TenantId tenant, Guid actor, Guid projectId, CreateProjectBaselineRequest request, CancellationToken ct) => repository.CreateBaselineAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectBaselineView>> ListBaselinesAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListBaselinesAsync(tenant, projectId, page, pageSize, ct);
    public Task<ProjectCloseExceptionView> AddCloseExceptionAsync(TenantId tenant, Guid actor, Guid projectId, CreateCloseExceptionRequest request, CancellationToken ct) => repository.AddCloseExceptionAsync(tenant, actor, projectId, request, ct);
    public Task<PagedResult<ProjectCloseExceptionView>> ListCloseExceptionsAsync(TenantId tenant, Guid projectId, int page, int pageSize, CancellationToken ct) => repository.ListCloseExceptionsAsync(tenant, projectId, page, pageSize, ct);
    public Task<ProjectCloseExceptionView> ResolveCloseExceptionAsync(TenantId tenant, Guid actor, Guid exceptionId, CancellationToken ct) => repository.ResolveCloseExceptionAsync(tenant, actor, exceptionId, ct);
    public Task<PagedResult<ProjectPortfolioItem>> ListPortfolioAsync(TenantId tenant, Guid legalEntityId, int page, int pageSize, CancellationToken ct) => repository.ListPortfolioAsync(tenant, legalEntityId, page, pageSize, ct);
    public Task<IReadOnlyList<ProjectResourceLoadView>> ListResourceLoadAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct) => repository.ListResourceLoadAsync(tenant, legalEntityId, ct);
}
