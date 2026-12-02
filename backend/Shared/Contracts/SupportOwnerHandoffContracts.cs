using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Support;

public sealed record SupportSalesReturnLine(Guid? SourceLineId, Guid? ProductVariantId, decimal Quantity, string Description,
    Guid? UnitOfMeasureId = null, Guid? WarehouseId = null, Guid? LocationId = null, string StockStatus = "Available",
    Guid? LotId = null, Guid? SerialId = null);

public sealed record SupportSalesReturnRequest(Guid LegalEntityId, Guid? BranchId, Guid CustomerPartyId, Guid? SourceDocumentId,
    string SourceDocumentType, IReadOnlyList<SupportSalesReturnLine> Lines, string Reason, string IdempotencyKey);

public sealed record SupportRefundReviewRequest(Guid LegalEntityId, Guid CustomerPartyId, Guid OriginalPaymentId,
    Guid PaymentAccountId, string Amount, string ReasonCode, DateOnly RequestedDate, string IdempotencyKey);

public sealed record SupportCommercialReferralRequest(Guid LegalEntityId, Guid CustomerPartyId, string DisplayName,
    string? Email, string? Phone, string Reason, string IdempotencyKey);

public interface ISalesSupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateReturnFromSupportAsync(TenantId tenantId, Guid actorId,
        SupportHandoffOwnerRequest request, SupportSalesReturnRequest salesRequest, CancellationToken cancellationToken = default);
    Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default);
}

public interface IPaymentsSupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateRefundReviewFromSupportAsync(TenantId tenantId, Guid actorId,
        SupportHandoffOwnerRequest request, SupportRefundReviewRequest refundRequest, CancellationToken cancellationToken = default);
    Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default);
}

public interface ICrmSupportHandoffCapability
{
    Task<SupportHandoffOwnerResult> CreateReferralFromSupportAsync(TenantId tenantId, Guid actorId,
        SupportHandoffOwnerRequest request, SupportCommercialReferralRequest referralRequest, CancellationToken cancellationToken = default);
    Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default);
}
