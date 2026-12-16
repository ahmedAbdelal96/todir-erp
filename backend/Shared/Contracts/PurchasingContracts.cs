using Shared.Primitives.Identifiers;
using Shared.Contracts.Invoicing;

namespace Shared.Contracts.Purchasing;

public sealed record PurchaseOrderSourceLine(Guid? ProductVariantId, Guid? UnitOfMeasureId, string? UnitCode, string Description, string Quantity, string UnitPrice, string? SourceLineReference);
public sealed record PurchaseOrderInvoiceSource(Guid PurchaseOrderId, string Purpose, string IdempotencyKey, Guid LegalEntityId, Guid? BranchId, Guid SupplierPartyId, DateOnly DocumentDate, DateOnly PostingDate, DateOnly TaxDate, string CurrencyCode, IReadOnlyList<PurchaseOrderSourceLine> Lines, string? SupplierInvoiceNumber);

public interface IPurchasingSourceCapabilities
{
    Task<Guid> RequestConstructionSupplierInvoiceAsync(TenantId tenant, Guid actor, Guid membership, Guid legalEntityId,
        Guid certificateId, string supplierInvoiceNumber, DateOnly documentDate, string idempotencyKey,
        Guid correlationId, CancellationToken cancellationToken = default);
    Task<PurchaseOrderInvoiceSource?> GetInvoiceSourceAsync(TenantId tenantId, Guid legalEntityId, Guid purchaseOrderId, CancellationToken cancellationToken = default);
}

public sealed record FixedAssetPurchasingSourceLine(Guid? ProductVariantId, Guid? UnitOfMeasureId, string? UnitCode,
    string Description, string Quantity, string FinalUnitPrice, string NetAmount, string? SourceLineReference,
    decimal ReceivedQuantity = 0m);

public sealed record FixedAssetPurchasingSourceSnapshot(Guid PurchaseOrderId, Guid SupplierInvoiceId,
    IReadOnlyList<Guid> ReceiptIds, Guid LegalEntityId, Guid? BranchId, Guid SupplierPartyId,
    DateOnly DocumentDate, DateOnly PostingDate, DateOnly TaxDate, string CurrencyCode,
    string SupplierInvoiceNumber, decimal EligibleAmount, IReadOnlyList<FixedAssetPurchasingSourceLine> Lines,
    InvoiceComplianceSnapshotContract InvoiceEvidence, string ReceiptState = "Received");

public interface IPurchasingFixedAssetCapabilities
{
    Task<FixedAssetPurchasingSourceSnapshot?> GetFinalizedCapitalizationSourceAsync(TenantId tenantId,
        Guid legalEntityId, Guid purchaseOrderId, CancellationToken cancellationToken = default);
}

public interface IPurchasingReadCapabilities
{
    Task<bool> IsPurchaseOrderApprovedAsync(TenantId tenantId, Guid legalEntityId, Guid purchaseOrderId, CancellationToken cancellationToken = default);
    Task<ApprovedPurchaseOrderSource?> FindApprovedOrderAsync(TenantId tenantId, Guid legalEntityId, Guid purchaseOrderId,
        CancellationToken cancellationToken = default);
    Task<LinkedPurchaseInvoiceSource?> FindLinkedInvoiceAsync(TenantId tenantId, Guid legalEntityId, Guid invoiceId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LinkedPurchaseInvoiceReference>> ListLinkedProjectInvoicesAsync(TenantId tenantId, Guid legalEntityId,
        Guid projectId, CancellationToken cancellationToken = default);
    Task<ApprovedPurchaseOrderPage> SearchApprovedProjectOrdersAsync(TenantId tenantId, Guid legalEntityId, Guid projectId,
        string? search, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record ApprovedPurchaseOrderSource(Guid PurchaseOrderId, Guid LegalEntityId, Guid? ProjectId, Guid SupplierPartyId,
    string CurrencyCode, IReadOnlyList<ApprovedPurchaseOrderSourceLine> Lines);
public sealed record LinkedPurchaseInvoiceSource(Guid InvoiceId, Guid PurchaseOrderId, Guid LegalEntityId, Guid? ProjectId,
    Guid SupplierPartyId, string CurrencyCode, int InvoiceSequence, string PurchaseDescription);
public sealed record LinkedPurchaseInvoiceReference(Guid InvoiceId, Guid PurchaseOrderId, int InvoiceSequence,
    Guid SupplierPartyId, DateOnly OrderDate, string CurrencyCode, string PurchaseDescription);
public sealed record ApprovedPurchaseOrderSourceLine(Guid LineId, string Description, string? UnitCode, bool IsService,
    decimal OrderedQuantity, decimal AvailableQuantity, decimal UnitPrice);
public sealed record ApprovedPurchaseOrderReference(Guid PurchaseOrderId, Guid SupplierPartyId, DateOnly OrderDate, string Description, string CurrencyCode);
public sealed record ApprovedPurchaseOrderPage(IReadOnlyList<ApprovedPurchaseOrderReference> Items, int Page, int PageSize, bool HasMore);

public sealed record ManufacturingSubcontractSourceSnapshot(Guid PurchaseOrderId, Guid LegalEntityId,
    Guid SupplierPartyId, string CurrencyCode, decimal AuthorizedAmount, string State);

public interface IManufacturingSubcontractSourceCapabilities
{
    Task<ManufacturingSubcontractSourceSnapshot?> GetManufacturingSubcontractSourceAsync(TenantId tenantId,
        Guid legalEntityId, Guid purchaseOrderId, CancellationToken cancellationToken = default);
}

public sealed record PurchaseLandedCostLine(Guid PurchaseOrderLineId, Guid? ProductVariantId, decimal Quantity, decimal UnitPrice, string CurrencyCode);
public sealed record PurchaseLandedCostContext(Guid PurchaseOrderId, Guid LegalEntityId, Guid SupplierPartyId, string CurrencyCode, IReadOnlyList<PurchaseLandedCostLine> Lines);

public interface IPurchasingLandedCostCapabilities
{
    Task<PurchaseLandedCostContext?> GetLandedCostContextAsync(TenantId tenantId, Guid legalEntityId, Guid purchaseOrderId, CancellationToken cancellationToken = default);
}
