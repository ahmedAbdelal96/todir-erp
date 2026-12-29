using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Payments;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class CollectionService(CollectionRepository links, RealEstateDevelopmentService contracts,
    IReceivableEvidenceReader receivables, ICustomerReceiptApplications payments, IModuleLifecycleEnforcer lifecycle)
{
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
        var result = await payments.ApplyAsync(tenant,actor,membership,correlation,
            new(entity,selected[0].BuyerId,items.Values.First().Currency,request.PaymentId,request.ApplicationDate,
                request.SettlementDate,operation,targets),ct);
        return result.Application ?? throw new RealEstateDevelopmentException(result.ErrorCode ?? "realestate.application_failed",409);
    }
}
