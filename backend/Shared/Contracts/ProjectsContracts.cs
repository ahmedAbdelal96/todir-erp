using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Projects;

public sealed record ProjectCapitalizationRequest(TenantId TenantId, Guid LegalEntityId, Guid ProjectId, Guid CostFactId, decimal Amount, string CurrencyCode, string IdempotencyKey, Guid ActorId);
public sealed record ProjectCapitalizationResult(string State, string? ExternalReference, string? FailureCode);

public interface IProjectCapitalizationCapability
{
    Task<ProjectCapitalizationResult> RequestAsync(ProjectCapitalizationRequest request, CancellationToken cancellationToken = default);
}

public sealed record ProjectReference(TenantId TenantId, Guid ProjectId, Guid LegalEntityId, string State);

/// <summary>Allows an authorized consuming module to validate a project reference without reading Projects-owned storage.</summary>
public interface IProjectReferenceReader
{
    Task<ProjectReference?> FindAsync(TenantId tenantId, Guid projectId, CancellationToken cancellationToken = default);
    Task<bool> ContainsTaskAsync(TenantId tenantId, Guid projectId, Guid taskId, CancellationToken cancellationToken = default);
}

public sealed record ProjectCostFactContract(Guid ProjectId, string SourceModule, string SourceType, string SourceId, string CostCategory,
    decimal BaseAmount, string BaseCurrency, DateOnly FactDate, Guid FactId, Guid? CorrectionOfFactId = null,
    decimal? OriginalAmount = null, string? OriginalCurrency = null, string State = "Finalized");
public sealed record ProjectCostFactIngress(TenantId TenantId, Guid ActorId, Guid ProjectId, Guid? TaskId, string SourceModule, string SourceType, string SourceId, string? SourceLineRef, string CostCategory, string OriginalCurrency, decimal OriginalAmount, string BaseCurrency, decimal BaseAmount, decimal? ExchangeRate, DateOnly FactDate, string IdempotencyKey, Guid? CorrectionOfId = null, Guid? LegalEntityId = null);
public interface IProjectCostFactReader
{
    Task<IReadOnlyList<ProjectCostFactContract>> ListAsync(TenantId tenantId, Guid projectId, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default);
}
public interface IProjectCostFactWriter
{
    Task<ProjectCostFactContract> RecordAsync(ProjectCostFactIngress request, Guid correlationId, CancellationToken cancellationToken = default);
}

public sealed record ProjectCommitmentIngress(TenantId TenantId, Guid ProjectId, string SourceModule, string SourceId,
    DateOnly CommitmentDate, string CurrencyCode, decimal CommittedAmount, decimal ActualizedAmount, string IdempotencyKey, Guid? LegalEntityId = null);

public sealed record CreateProjectFromConstructionAwardRequest(Guid LegalEntityId, Guid EstimateId, int AwardedRevision,
    string IdempotencyKey, string? Name = null);

/// <summary>Typed source integration seam. Source modules remain owners of their facts; Projects owns only its projections.</summary>
public interface IProjectSourceIntegrationCapabilities
{
    Task<Guid> CreateFromConstructionAwardAsync(TenantId tenant, Guid actor, Guid membership,
        CreateProjectFromConstructionAwardRequest request, Guid correlationId, CancellationToken cancellationToken = default);
    Task<Guid> RequestConstructionInvoiceAsync(TenantId tenant, Guid actor, Guid membership, Guid legalEntityId,
        Guid certificateId, decimal amount, string idempotencyKey, Guid correlationId, CancellationToken cancellationToken = default);
    Task<ProjectCostFactContract> RecordCostAsync(ProjectCostFactIngress request, Guid correlationId, CancellationToken cancellationToken = default);
    Task ApplySupplierInvoiceActualAsync(TenantId tenant, Guid actorId, Guid projectId, string purchaseOrderId, string invoiceId, decimal amount,
        string currencyCode, DateOnly factDate, Guid? legalEntityId, Guid correlationId, CancellationToken cancellationToken = default);
    Task ApplySupplierInvoiceCorrectionAsync(TenantId tenant, Guid actorId, Guid projectId, string purchaseOrderId, string correctionInvoiceId,
        string originalInvoiceId, decimal amount, string currencyCode, DateOnly factDate, Guid? legalEntityId, Guid correlationId,
        CancellationToken cancellationToken = default);
    Task<ProjectCostFactContract?> RecordReversalAsync(TenantId tenant, Guid actor, Guid projectId, string sourceModule,
        string sourceId, decimal originalCurrencyAmount, string originalCurrencyCode, decimal baseAmount,
        string baseCurrencyCode, DateOnly factDate, string idempotencyKey, Guid correlationId,
        CancellationToken cancellationToken = default);
    Task RecordCommitmentAsync(ProjectCommitmentIngress request, CancellationToken cancellationToken = default);
    Task CancelCommitmentAsync(TenantId tenant, Guid projectId, string sourceModule, string sourceId, CancellationToken cancellationToken = default);
    Task CompleteInvoiceAsync(TenantId tenant, Guid projectId, Guid invoiceRequestId, Guid invoiceId, decimal invoicedAmount, string currencyCode, CancellationToken cancellationToken = default);
    Task<bool> ApplyInvoiceCorrectionAsync(TenantId tenant, Guid projectId, Guid correctionInvoiceId, Guid originalInvoiceId, decimal amount, string currencyCode, CancellationToken cancellationToken = default);
    Task ApplyCapitalHandoffResultAsync(TenantId tenant, Guid handoffId, string state, string? externalReference, CancellationToken cancellationToken = default);
}
