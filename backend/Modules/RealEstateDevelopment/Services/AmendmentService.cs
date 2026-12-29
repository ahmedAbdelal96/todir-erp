using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Payments;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Directory;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class AmendmentService(RealEstateDevelopmentService contracts, CollectionService collections,
    AmendmentRepository repository, ICustomerInstrumentReader instruments, IFinanceBaseCapabilities finance, TimeProvider clock,
    IDirectoryCapabilities directory, IReceiptStatusReader receiptReader)
{
    public async Task<AmendmentPreview> PreviewAsync(TenantId tenant, Guid entity, Guid id, AmendmentTerms terms, CancellationToken ct)
    {
        if (terms == null) throw Invalid();
        var sale = await contracts.GetSaleContractAsync(tenant,entity,id,ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (sale.State != "Recorded" || sale.LegalEffectState is "Blocked" or "Rejected" || sale.Revision != terms.ExpectedRevision)
            throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
        if (terms.EffectiveOn < sale.SignedOn || terms.EffectiveOn > today) throw Invalid();
        terms = terms with
        {
            Reason = RealEstateCommercialRules.NormalizeReason(terms.Reason),
            AuthorityReference = RealEstateCommercialRules.NormalizeReference(terms.AuthorityReference,200,"realestate.authority_required"),
            EvidenceReference = RealEstateCommercialRules.NormalizeReference(terms.EvidenceReference,500,"realestate.evidence_required")
        };
        var context = await finance.ResolveCalculationContextAsync(tenant,new(entity),sale.CurrencyCode,
            FinancialCalculationPurpose.Accounting,terms.EffectiveOn,ct) ?? throw Invalid();
        var scale = context.RoundingPolicy.MoneyScale;
        var issued = await collections.PositionsAsync(tenant,entity,id,ct);
        var buyers = sale.Parties.Where(p => p.RoleCode is "Buyer" or "CoBuyer").Select(p => p.PartyId).Order().ToArray();
        var applied = issued.Sum(i => i.Settled);
        var remaining = sale.TotalConsideration - applied;
        var state = "PendingReview";
        var proposed = sale.Schedule;
        string? proposedBuyer = null;
        string? rightsVersion = null;
        if ((terms.Kind != "Assignment" && (terms.NewBuyerId != null || terms.PrivateConsideration != null)) ||
            (terms.Kind != "Swap" && (terms.TargetRightId != null || terms.ReplacementPrice != null)) ||
            (terms.Kind != "Reschedule" && (terms.Sequences != null || terms.Replacements != null)) ||
            (terms.Kind != "EarlySettlement" && terms.Concession != 0) ||
            (terms.Kind != "Refund" && terms.RefundRequested != null) ||
            ((terms.Kind is "Termination" or "Release" or "Refund") != terms.PriorActionId.HasValue)) throw Invalid();
        switch (terms.Kind)
        {
            case "Reschedule":
                if (terms.Sequences is not { Count: > 0 and <= 200 } selected || terms.Replacements is not { Count: > 0 and <= 200 } replacements ||
                    terms.Concession != 0 || selected.Distinct().Count() != selected.Count || replacements.Any(l => l == null)) throw Invalid();
                var old = sale.Schedule.Where(l => selected.Contains(l.Sequence)).ToArray();
                var revised = replacements.Select(RealEstateCommercialRules.NormalizeContractSchedule).OrderBy(l => l.Sequence).ToArray();
                if (old.Length != selected.Count || sale.Schedule.Count - old.Length + revised.Length > 200 ||
                    revised.Select(l => l.Sequence).Distinct().Count() != revised.Length ||
                    revised.Any(l => l.Sequence <= sale.Schedule.Max(r => r.Sequence) || l.CurrencyCode != sale.CurrencyCode ||
                        l.DueDateBasis != "FixedDate" || l.DueDate <= today || l.Amount <= 0 || decimal.Round(l.Amount,scale) != l.Amount) ||
                    old.Concat(revised).GroupBy(l => l.ComponentCode).Any(g =>
                        old.Where(l => l.ComponentCode == g.Key).Sum(l => l.Amount) != revised.Where(l => l.ComponentCode == g.Key).Sum(l => l.Amount)))
                    throw Invalid();
                terms = terms with { Replacements = revised };
                proposed = sale.Schedule.Except(old).Concat(revised).ToArray();
                var used = old.Any(l => l.DueDate is null || l.DueDate <= today || l.DueDateBasis == "EventTriggered") ||
                    issued.Any(i => selected.Contains(i.Obligation.Sequence));
                // Until explicit coverage is available, do not amend around a potentially committed instrument.
                foreach (var buyer in buyers)
                {
                    var paper = await instruments.ReadAsync(tenant,entity,buyer,0,101,ct);
                    used |= paper.Count > 100 || paper.Any(p => p.State != "Cancelled");
                }
                state = used ? "Restricted" : "CommercialRevision";
                break;
            case "EarlySettlement":
                if (terms.Replacements != null || terms.Sequences != null || terms.Concession < 0 || terms.Concession > remaining ||
                    decimal.Round(terms.Concession,scale) != terms.Concession || remaining <= 0) throw Invalid();
                break;
            case "Assignment":
                if (terms.NewBuyerId is not Guid buyerId || buyers.Contains(buyerId) ||
                    terms.PrivateConsideration is { } amount && (amount < 0 || decimal.Round(amount,scale) != amount) ||
                    !await directory.IsActivePartyAsync(tenant,buyerId,entity,ct)) throw Invalid();
                var names = await directory.ReadVisiblePartyDisplayNamesAsync(tenant,[buyerId],entity,ct);
                if (!names.TryGetValue(buyerId,out proposedBuyer)) throw Invalid();
                break;
            case "Swap":
                if (terms.TargetRightId is not Guid target || target == sale.PropertyRightId ||
                    terms.ReplacementPrice is not decimal price || price <= 0 || decimal.Round(price,scale) != price) throw Invalid();
                rightsVersion = await repository.CheckRightsAsync(tenant,entity,id,target,ct);
                break;
            case "Cancellation":
                break;
            case "Termination":
            case "Release":
            case "Refund":
                var prior = await repository.ActionAsync(tenant,entity,id,terms.PriorActionId!.Value,ct);
                if (prior.Preview.ResultRevision != sale.Revision || prior.Preview.Terms.EffectiveOn > terms.EffectiveOn ||
                    prior.Preview.Terms.Kind != (terms.Kind == "Release" ? "Termination" : "Cancellation")) throw Invalid();
                if (terms.Kind == "Refund")
                {
                    if (terms.RefundRequested is not decimal refund || refund <= 0 || decimal.Round(refund,scale) != refund ||
                        sale.DepositPaymentId is not Guid receipt || sale.DepositCurrencyCode != sale.CurrencyCode) throw Invalid();
                    var original = (await receiptReader.ReadReceiptsAsync(tenant,entity,[receipt],ct)).SingleOrDefault();
                    if (original is not { State: "Completed", Method: "BankTransfer" or "Cash" } ||
                        !buyers.Contains(original.PartyId) || original.Currency != sale.CurrencyCode || refund > original.Amount)
                        throw new RealEstateDevelopmentException("realestate.refund_source_unavailable",409);
                }
                // An evidenced request cannot by itself terminate the sale, free a right or create a payable.
                state = "Restricted";
                break;
            default: throw Invalid();
        }
        var preview = new AmendmentPreview(id,sale.CurrencyCode,terms,state,terms.ExpectedRevision + (state == "CommercialRevision" ? 1 : 0),
            sale.TotalConsideration,applied,remaining,(terms.ReplacementPrice ?? sale.TotalConsideration) - applied - terms.Concession,
            issued.Count == 0 ? null : issued.Sum(i => i.Outstanding),sale.Schedule,proposed,issued,buyers,sale.PropertyRightId,"",
            proposedBuyer,terms.ReplacementPrice - sale.TotalConsideration,rightsVersion);
        return preview with { PreviewToken = RealEstateCommercialRules.Hash(preview) };
    }

    public async Task<AmendmentRecord> RecordAsync(TenantId tenant, Guid entity, Guid id, Guid actor, string key, RecordAmendment request, CancellationToken ct)
    {
        key = RealEstateCommercialRules.NormalizeKey(key);
        var hash = RealEstateCommercialRules.Hash(new { actor,id,request });
        var existing = await repository.SaveAsync(tenant,entity,actor,id,key,hash,null,ct);
        if (existing != null) return existing;
        var preview = await PreviewAsync(tenant,entity,id,request.Terms,ct);
        if (preview.PreviewToken != request.PreviewToken) throw new RealEstateDevelopmentException("realestate.amendment_stale",409);
        return (await repository.SaveAsync(tenant,entity,actor,id,key,hash,preview,ct))!;
    }

    public Task<IReadOnlyList<AmendmentRecord>> HistoryAsync(TenantId tenant,Guid entity,Guid contract,int page,CancellationToken ct) =>
        page is < 1 or > 10000 ? throw Invalid() : repository.HistoryAsync(tenant,entity,contract,(page-1)*20,ct);

    public async Task<RefundPosition> RefundAsync(TenantId tenant, Guid entity, Guid contract, Guid review, CancellationToken ct)
    {
        var sale = await contracts.GetSaleContractAsync(tenant,entity,contract,ct);
        var record = await repository.ActionAsync(tenant,entity,contract,review,ct);
        if (record.Preview.Terms is not { Kind: "Refund", RefundRequested: decimal requested } ||
            sale.DepositPaymentId is not Guid receipt) throw Invalid();
        var rows = await receiptReader.ReadRefundsAsync(tenant,entity,receipt,review,ct);
        if (rows.Count > 200 || rows.Any(r => r.Currency != sale.CurrencyCode))
            throw new RealEstateDevelopmentException("realestate.refund_evidence_incomplete",409);
        var paid = rows.Where(r => r.State == "Paid").Sum(r => r.Amount);
        var pending = rows.Where(r => r.State == "Pending").Sum(r => r.Amount);
        return new(review,receipt,sale.CurrencyCode,requested,paid,pending,Math.Max(0,requested-paid),
            paid+pending > requested ? "ReconciliationRequired" : paid == requested ? "Paid" :
            paid > 0 ? "PartiallyPaid" : pending > 0 ? "PaymentPending" : "Requested",rows);
    }

    private static RealEstateDevelopmentException Invalid() => new("realestate.amendment_invalid",422);
}
