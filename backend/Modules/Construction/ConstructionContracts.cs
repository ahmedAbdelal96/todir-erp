using System.Text.Json;
using System.Text.Json.Serialization;

namespace Modules.Construction;

public sealed record ConstructionDocumentRequest(string Name, Guid? ProjectId, Guid? SiteId, Guid? ContractId, JsonElement Details);
public sealed record ConstructionActionRequest(long Version, string? Reason, JsonElement? Details);
public sealed record ConstructionSiteHandoverRequest(DateOnly HandedOverOn, string WorkScope, string Recipient,
    IReadOnlyList<string>? UnresolvedItems = null, IReadOnlyList<string>? OutstandingContractualObligations = null,
    IReadOnlyList<Guid>? EvidenceFileRefs = null);
public sealed record ConstructionSiteHandoverDto(int Revision, DateOnly HandedOverOn, string WorkScope, string Recipient,
    IReadOnlyList<string> UnresolvedItems, IReadOnlyList<string> OutstandingContractualObligations,
    IReadOnlyList<Guid> EvidenceFileRefs, DateTimeOffset RecordedAt, Guid RecordedBy, string? CorrectionReason = null,
    IReadOnlyList<ConstructionSiteRetentionSource>? CommercialRetentionSources = null,
    IReadOnlyList<ConstructionSiteFinancialObligation>? FinancialObligations = null, string? FinancialObligationCoverage = null);
public sealed record ConstructionSiteRetentionSource(Guid CertificateId, Guid ContractId, string ContractNumber,
    string CurrencyCode, decimal WithheldAmount, decimal ReleasedAmount, decimal OutstandingAmount);
public sealed record ConstructionSiteFinancialObligation(Guid CertificateId, Guid ContractId, string Direction, Guid InvoiceId,
    string DisplayNumber, DateOnly InvoiceDate, string CurrencyCode, decimal InvoicedAmount, decimal SettledAmount, decimal OpenAmount);
public sealed record ConstructionSiteHandoverUploadRequest(string FileName, string ContentType, long SizeBytes);
public sealed record ConstructionSiteExpenseLinkRequest(Guid ExpenseId, string IdempotencyKey);
public sealed record ConstructionSiteExpenseLinkDto(Guid Id, Guid SiteId, Guid ProjectId, Guid ExpenseId,
    string MerchantName, DateOnly ExpenseDate, decimal Amount, string CurrencyCode, string ExpenseState,
    long ExpenseVersion, DateTimeOffset LinkedAt, Guid? CurrentProjectId = null, string AssociationState = "Current");
public sealed record ConstructionSiteAdvanceLinkRequest(Guid AdvanceId, string IdempotencyKey);
public sealed record CorrectConstructionSiteExpenseLinkRequest(Guid ExpenseId, Guid TargetSiteId, string IdempotencyKey, string Reason);
public sealed record ConstructionSiteAdvanceLinkDto(Guid Id, Guid SiteId, Guid ProjectId, Guid AdvanceId,
    string Purpose, decimal Amount, decimal IssuedAmount, decimal AppliedAmount, decimal ReturnedAmount,
    string CurrencyCode, string State, long Version, Guid? IssuancePaymentId, DateTimeOffset LinkedAt);
public sealed record ConstructionSiteOwnerSourceLinkRequest(string SourceModule, string SourceType, Guid SourceId, string IdempotencyKey,
    Guid? ContractId = null);
public sealed record ConstructionSiteOwnerSourceLinkDto(Guid Id, Guid SiteId, Guid ProjectId, string SourceModule,
    string SourceType, Guid SourceId, string DisplayName, string State, DateTimeOffset LinkedAt, Guid? ContractId = null);
public sealed record ConstructionDocumentDto(Guid Id, Guid LegalEntityId, string Number, string Name, Guid? ProjectId,
    Guid? SiteId, Guid? ContractId, Guid? CorrectionOfId, string State, long Version, int Revision, DateTimeOffset CreatedAt, JsonElement Details);
public sealed record ConstructionPage(IReadOnlyList<ConstructionDocumentDto> Items, int TotalCount, int Page, int PageSize);
public sealed record ConstructionReference(Guid Id, string Code, string Name);

public sealed record EstimateDetails(string CurrencyCode, IReadOnlyList<EstimateLine> Lines, Guid? QuotationId = null,
    Guid? CustomerPartyId = null, DateOnly? AwardedOn = null);
public sealed record EstimateAwardRequest(Guid? ProjectId = null, string? CreateProjectName = null, DateOnly? AwardedOn = null);
public sealed record EstimateLine(Guid? Id, string? Section, string Description, string Basis, Guid? UnitId = null,
    decimal? Quantity = null, decimal? MaterialRate = null, decimal? LaborRate = null, decimal? EquipmentRate = null,
    decimal? SubcontractRate = null, decimal? OverheadRate = null, decimal? SellingRate = null,
    decimal? FixedAmount = null, decimal? MarginPercent = null, decimal? MarkupPercent = null,
    decimal? EstimatedCost = null, decimal? SellingAmount = null, Guid? ProductVariantId = null);
public sealed record ContractDetails(string Direction, Guid PartyId, string CurrencyCode, DateOnly EffectiveOn,
    IReadOnlyList<ContractLine> Lines, string? Reference = null, DateOnly? SignedOn = null,
    Guid? SourceEstimateId = null, Guid? PurchaseOrderId = null);
public sealed record ContractLine(Guid? Id, string Description, string Basis, string MaterialResponsibility,
    Guid? UnitId = null, string? UnitCode = null, decimal? Quantity = null, decimal? Rate = null,
    decimal? FixedAmount = null, decimal? FeePercent = null, Guid? PurchaseOrderLineId = null, decimal? Amount = null);
public sealed record WorkPackageDetails(Guid ContractLineId, string Assignment, Guid? SubcontractId = null, decimal? Quantity = null,
    Guid? SubcontractLineId = null);
public sealed record ActivityDetails(Guid? WorkPackageId, string Kind, DateOnly OccurredOn, decimal? Quantity = null,
    Guid? UnitId = null, string? SourceReference = null, string? Notes = null, string? EvidenceReference = null);
public sealed record CertificateDetails(DateOnly PeriodStart, DateOnly PeriodEnd, IReadOnlyList<CertificateLine> Lines,
    IReadOnlyList<CertificateAdjustment>? Adjustments = null, string? EvidenceReference = null,
    string? ExternalReference = null, decimal GrossAmount = 0, decimal AdjustmentTotal = 0, decimal NetAmount = 0,
    int ContractRevision = 0, DateOnly? CertifiedOn = null, Guid? OwnerInvoiceId = null, string? Direction = null);
public sealed record CertificateLine(Guid ContractLineId, string Mode, decimal? RequestedQuantity = null,
    decimal? AcceptedQuantity = null, decimal? RequestedAmount = null, decimal? AcceptedAmount = null,
    decimal PreviousQuantity = 0, decimal CurrentQuantity = 0, decimal GrossAmount = 0, IReadOnlyList<Guid>? EligibleFundingIds = null);
public sealed record CertificateAdjustment(string Kind, decimal Amount);
public sealed record FundingDetails(string Kind, decimal Amount, string CurrencyCode, DateOnly OccurredOn,
    Guid? PaymentId = null, string? Reference = null, string? Notes = null,
    IReadOnlyList<FundingAllocation>? Allocations = null, decimal UnallocatedAmount = 0, Guid? ProjectCostFactId = null);
public sealed record FundingAllocation(Guid ProjectId, decimal Amount);
public sealed record OpeningDetails(string SourceName, IReadOnlyList<OpeningRow> Rows);
public sealed record OpeningRow(string RowKey, string Kind, Guid? ContractLineId = null, decimal? Quantity = null,
    decimal? Amount = null, string? CurrencyCode = null, string? Reference = null);
public sealed record HandoffDetails(string? SupplierInvoiceNumber = null, DateOnly? SupplierInvoiceDate = null, decimal? Amount = null);
public sealed record EstimateQuotationRequest(Guid PartyId, DateOnly QuoteDate, DateOnly? ValidUntil = null);

public sealed class ConstructionException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

internal static class ConstructionJson
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        PropertyNameCaseInsensitive = true
    };
    internal static T Read<T>(JsonElement element) where T : class
    {
        try { return element.Deserialize<T>(Options) ?? throw new ConstructionException("construction.details_required"); }
        catch (JsonException) { throw new ConstructionException("construction.details_invalid"); }
    }
    internal static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value, Options);
}
