using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Payments;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class CollectionService(CollectionRepository links, RealEstateDevelopmentService contracts,
    IReceivableEvidenceReader receivables, ICustomerReceiptApplications payments, IModuleLifecycleEnforcer lifecycle,
    ICustomerCreditReader credits, ICustomerInstrumentReader instruments, TimeProvider clock, IReceiptStatusReader receipts)
{
    public async Task<ScheduleEvent> RecordEventAsync(TenantId tenant, Guid entity, Guid contract, Guid actor,
        string key, ScheduleEvent input, CancellationToken ct)
    {
        var sale = await contracts.GetSaleContractAsync(tenant,entity,contract,ct);
        var line = sale.Schedule.SingleOrDefault(l => l.Sequence == input.Sequence);
        if (sale.Revision != input.Revision || line is not { DueDateBasis: "EventTriggered", TriggerReference: not null } ||
            line.TriggerReference != input.TriggerReference || input.OccurrenceDate < sale.SignedOn ||
            input.OccurrenceDate > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            throw new RealEstateDevelopmentException("realestate.trigger_mismatch",409);
        input = input with { EvidenceReference = RealEstateCommercialRules.NormalizeReference(input.EvidenceReference,500,"realestate.evidence_required") };
        if (!await links.RecordEventAsync(tenant,entity,contract,actor,RealEstateCommercialRules.NormalizeKey(key),input,ct))
            throw new RealEstateDevelopmentException("realestate.trigger_conflict",409);
        return input;
    }

    public async Task<CustomerCollectionSources> SourcesAsync(TenantId tenant, Guid entity, Guid buyer, int page, int size, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,false,ct);
        var offset = Offset(page,size);
        if ((await links.ScheduleAsync(tenant,entity,null,buyer,0,1,ct)).Count == 0)
            throw new RealEstateDevelopmentException("realestate.contract_unavailable",404);
        var credit = await credits.ReadAsync(tenant,entity,buyer,offset,size+1,ct);
        var paper = await instruments.ReadAsync(tenant,entity,buyer,offset,size+1,ct);
        var ids = credit.Where(c => c.PaymentId.HasValue).Select(c => c.PaymentId!.Value).Distinct().ToArray();
        var sources = (await receipts.ReadReceiptsAsync(tenant,entity,ids,ct)).ToDictionary(p => p.PaymentId);
        var positions = credit.Take(size).Select(c =>
        {
            var source = c.PaymentId is Guid id ? sources.GetValueOrDefault(id) : null;
            var matched = source != null && source.PartyId == buyer && source.Currency == c.Currency &&
                source.Amount == c.Original && source.CreditItemId == c.CreditItemId;
            var usable = matched && source is { State: "Completed", Method: "Cash" or "BankTransfer", RefundRestricted: false };
            return new CreditPosition(c.PaymentId,c.CreditItemId,c.Currency,c.Original,usable ? c.Remaining : null,
                c.SourceReference,matched ? source!.State : "Unverified",c.Reserved,usable ? c.Remaining-c.Reserved : null);
        }).ToArray();
        return new(positions,credit.Count > size,paper.Take(size).ToArray(),paper.Count > size);
    }

    private static int Offset(int page, int size) => page is >= 1 and <= 10000 && size is >= 1 and <= 100
        ? (page-1)*size : throw new RealEstateDevelopmentException("realestate.page_invalid");

    public async Task<CollectionStatement> StatementAsync(TenantId tenant, Guid entity, Guid? contract, Guid? buyer,
        DateOnly agingDate, int page, int size, Guid? right, string? search, string? component,
        DateOnly? dueFrom, DateOnly? dueTo, string? maturityFilter, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,false,ct);
        if (agingDate == default) throw new RealEstateDevelopmentException("realestate.aging_date_required");
        if (search?.Length > 150 || component?.Length > 80 || dueFrom > dueTo ||
            maturityFilter is not (null or "Conditional" or "Settled" or "Future" or "Due" or "Overdue" or "PastDateUnverified"))
            throw new RealEstateDevelopmentException("realestate.collection_filter_invalid");
        var rows = await links.ScheduleAsync(tenant,entity,contract,buyer,Offset(page,size),size+1,ct,right,search?.Trim(),component?.Trim());
        var ids = rows.Take(size).Where(r => r.Link != null).Select(r => r.Link!.OpenItemId).ToArray();
        var items = (await receivables.ReadAsync(tenant,entity,ids,ct)).ToDictionary(i => i.ItemId);
        var result = new List<StatementInstallment>();
        var paper = (await instruments.CoverageAsync(tenant,entity,ids,ct)).ToLookup(i => i.OpenItemId);
        foreach (var r in rows.Take(size))
        {
            var line = RealEstateCommercialRules.ResolveSignedMaturity(r.Line,r.SignedOn);
            CollectionPosition? position = null;
            if (r.Link is { } m && items.TryGetValue(m.OpenItemId,out var item) && item.InvoiceId == m.InvoiceId &&
                item.BuyerId == m.BuyerId && item.Currency == line.CurrencyCode && item.Original == line.Amount && item.DueDate == line.DueDate)
                position = new(m,item.Currency,item.Original,item.Settled,item.Outstanding,item.DueDate,item.ScheduleReference,item.Version,item.Applications);
            var coverage = position is not null ? "Verified" : r.Link is null ? "Unlinked" : "Unavailable";
            var maturity = line.DueDate is null ? "Conditional" : position?.Outstanding == 0m ? "Settled" :
                line.DueDate > agingDate ? "Future" : line.DueDate == agingDate ? "Due" :
                position is null ? "PastDateUnverified" : "Overdue";
            // Filter owner-derived states only after reconciliation. HasMore advances through source pages.
            if (maturityFilter != null && maturity != maturityFilter ||
                dueFrom.HasValue && !(line.DueDate >= dueFrom) || dueTo.HasValue && !(line.DueDate <= dueTo)) continue;
            result.Add(new(r.ContractId,r.Number,r.Revision,line.Sequence,line.ComponentCode,line.Amount,line.CurrencyCode,
                line.DueDate,maturity,coverage,position?.Outstanding,position,
                position is null ? [] : paper[position.Obligation.OpenItemId]
                    .Where(i => i.BuyerId == position.Obligation.BuyerId && i.Currency == position.Currency).ToArray(),
                r.PropertyRightId,r.UnitCode,r.Buyers));
        }
        var paymentIds = result.SelectMany(i => i.Source?.Applications ?? []).Where(a => a.CreditType == "Payment")
            .Select(a => Guid.TryParse(a.CreditReference,out var id) ? id : Guid.Empty).Distinct().ToArray();
        var evidence = await receipts.ReadReceiptsAsync(tenant,entity,paymentIds,ct);
        return new(agingDate,result,rows.Count > size,result.Count == 0 ? "NoData" :
            result.All(r => r.Source != null) && evidence.Count == paymentIds.Length ? "VerifiedPage" : "Incomplete",evidence);
    }

    private async Task CheckAsync(TenantId tenant, Guid entity, bool write, CancellationToken ct)
    {
        foreach (var module in new[] { "real-estate-development", "payments", "subledger", "invoicing" })
        {
            var access = await lifecycle.EvaluateAccessAsync(tenant, module, entity, write && module != "invoicing", ct);
            if (!access.Allowed) throw new RealEstateDevelopmentException("realestate.collection_owner_unavailable", 403);
        }
    }

    public async Task<IssuedObligation> LinkAsync(TenantId tenant, Guid entity, Guid actor, string key, IssuedObligation link, CancellationToken ct)
    {
        await CheckAsync(tenant, entity, true, ct);
        link = link with { Evidence = RealEstateCommercialRules.NormalizeReference(link.Evidence,500,"realestate.evidence_required") };
        var contract = await contracts.GetSaleContractAsync(tenant, entity, link.ContractId, ct);
        var row = contract.Schedule.SingleOrDefault(x => x.Sequence == link.Sequence);
        var item = (await receivables.ReadAsync(tenant, entity, [link.OpenItemId], ct)).SingleOrDefault();
        if (contract.Revision != link.Revision || contract.State != "Recorded" || row?.DueDate is null ||
            !contract.Parties.Any(p => p.PartyId == link.BuyerId && p.RoleCode is "Buyer" or "CoBuyer") ||
            item is null || item.InvoiceId != link.InvoiceId || item.BuyerId != link.BuyerId ||
            item.Currency != row.CurrencyCode || item.Original != row.Amount || item.DueDate != row.DueDate)
            throw new RealEstateDevelopmentException("realestate.issued_item_mismatch",409);
        if (!await links.LinkAsync(tenant,entity,actor,RealEstateCommercialRules.NormalizeKey(key),link,ct))
            throw new RealEstateDevelopmentException("realestate.obligation_link_conflict",409);
        return link;
    }

    public async Task<IReadOnlyList<CollectionPosition>> PositionsAsync(TenantId tenant, Guid entity, Guid contractId, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,false,ct);
        var contract = await contracts.GetSaleContractAsync(tenant,entity,contractId,ct);
        if (contract.State != "Recorded") throw new RealEstateDevelopmentException("realestate.contract_unavailable",409);
        var mapped = await links.ReadAsync(tenant,entity,[contractId],ct);
        var items = (await receivables.ReadAsync(tenant,entity,mapped.Select(m => m.OpenItemId).ToArray(),ct)).ToDictionary(i => i.ItemId);
        return mapped.Select(m => items.TryGetValue(m.OpenItemId,out var item) && item.InvoiceId == m.InvoiceId && item.BuyerId == m.BuyerId
            ? new CollectionPosition(m,item.Currency,item.Original,item.Settled,item.Outstanding,item.DueDate,item.ScheduleReference,item.Version,item.Applications)
            : throw new RealEstateDevelopmentException("realestate.receivable_unavailable",409)).ToArray();
    }

    public async Task<IReadOnlyList<CreditHoldStatus>> HoldsAsync(TenantId tenant, Guid entity, Guid contract, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,false,ct);
        await contracts.GetSaleContractAsync(tenant,entity,contract,ct);
        return await credits.HoldsAsync(tenant,entity,contract,ct);
    }

    public async Task<CreditHoldStatus> ChangeHoldAsync(TenantId tenant, Guid entity, Guid actor, string key,
        CreditHold hold, bool release, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,true,ct);
        key = RealEstateCommercialRules.NormalizeKey(key);
        if (hold.Id == Guid.Empty || hold.Amount <= 0 || decimal.Round(hold.Amount,6) != hold.Amount)
            throw new RealEstateDevelopmentException("realestate.reservation_invalid");
        var sale = await contracts.GetSaleContractAsync(tenant,entity,hold.ContractId,ct);
        static RealEstateDevelopmentException Conflict() => new("realestate.credit_reservation_conflict",409);
        return await links.WithTargetLockAsync(tenant,entity,hold,async issued =>
        {
            if (release)
                return await credits.ChangeAsync(tenant,entity,actor,key,hold,Guid.Empty,"",0,true,ct) ?? throw Conflict();
            var line = sale.Schedule.SingleOrDefault(l => l.Sequence == hold.Sequence);
            var receipt = (await receipts.ReadReceiptsAsync(tenant,entity,[hold.PaymentId],ct)).SingleOrDefault();
            if (line is null || sale.Revision != hold.Revision || receipt is null ||
                !sale.Parties.Any(p => p.PartyId == receipt.PartyId && p.RoleCode is "Buyer" or "CoBuyer")) throw Conflict();
            return await payments.ReserveAsync(tenant,entity,actor,key,hold,receipt.PartyId,line.CurrencyCode,
                issued ? 0m : line.Amount,ct) ?? throw Conflict();
        },ct);
    }

    public async Task<SubledgerApplicationResult> ApplyAsync(TenantId tenant, Guid entity, Guid actor, Guid membership, Guid correlation,
        string key, ApplyInstallmentReceipt request, CancellationToken ct)
    {
        await CheckAsync(tenant,entity,true,ct);
        if (request.Lines is null or { Count: < 1 or > 50 } || request.Lines.Any(l => l is null || l.Amount <= 0) ||
            request.Lines.Select(l => (l.ContractId,l.Sequence)).Distinct().Count() != request.Lines.Count ||
            request.ApplicationDate == default || request.SettlementDate == default)
            throw new RealEstateDevelopmentException("realestate.allocation_invalid");
        var mapped = await links.ReadAsync(tenant,entity,request.Lines.Select(l => l.ContractId).Distinct().ToArray(),ct,request.PaymentId);
        var selected = request.Lines.Select(line => mapped.SingleOrDefault(m => m.ContractId == line.ContractId &&
            m.Sequence == line.Sequence && m.Revision == line.Revision)
            ?? throw new RealEstateDevelopmentException("realestate.issued_item_required",409)).ToArray();
        var items = (await receivables.ReadAsync(tenant,entity,selected.Select(s => s.OpenItemId).ToArray(),ct)).ToDictionary(i => i.ItemId);
        if (selected.Any(s => s.BuyerId != selected[0].BuyerId || !items.TryGetValue(s.OpenItemId,out var item) ||
            item.InvoiceId != s.InvoiceId || item.BuyerId != s.BuyerId) || items.Values.Select(i => i.Currency).Distinct().Count() != 1)
            throw new RealEstateDevelopmentException("realestate.issued_item_mismatch",409);
        // Subledger owns the atomic batch, including recovery after a committed response is lost.
        var operation = "re-" + RealEstateCommercialRules.Hash(new { entity, key = RealEstateCommercialRules.NormalizeKey(key) });
        var targets = selected.Select((m,index) => new ReceiptTarget(m.OpenItemId,request.Lines[index].Amount)).ToArray();
        if (request.ReservationId.HasValue && targets.Length != 1)
            throw new RealEstateDevelopmentException("realestate.reservation_invalid");
        CreditHold? hold = request.ReservationId is Guid id ? new(id,selected[0].ContractId,selected[0].Revision,
            selected[0].Sequence,request.PaymentId,targets[0].Amount) : null;
        var result = await payments.ApplyAsync(tenant,actor,membership,correlation,
            new(entity,selected[0].BuyerId,items.Values.First().Currency,request.PaymentId,request.ApplicationDate,
                request.SettlementDate,operation,targets,hold),ct);
        return result.Application ?? throw new RealEstateDevelopmentException(result.ErrorCode ?? "realestate.application_failed",409);
    }
}
