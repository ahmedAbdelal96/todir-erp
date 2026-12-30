using System.Globalization;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class OpeningService(OpeningRepository repo, RealEstateDevelopmentService contracts,
    ISubledgerCapabilities ledger, CollectionService collections, Shared.Contracts.Payments.ICustomerInstrumentReader instruments)
{
    public async Task<OpeningResult> ProcessAsync(TenantId tenant, Guid entity, Guid actor, Guid membership,
        Guid id, string? key, OpeningManifest? input, bool commit, CancellationToken ct)
    {
        if(input!=null && (string.IsNullOrWhiteSpace(input.SourceSystem) || input.Cutoff==default ||
            input.Currency is not {Length:3} || input.Rows is not {Count:>0 and <=100} ||
            input.Rows.Any(r=>r==null || string.IsNullOrWhiteSpace(r.RowKey) || r.RowKey!=r.RowKey.Trim() ||
                string.IsNullOrWhiteSpace(r.Evidence) || r.OpeningAr<0 || r.Future<0 || r.HistoricalAggregate<0) ||
            input.Rows.DistinctBy(r=>r.RowKey).Count()!=input.Rows.Count ||
            input.Rows.DistinctBy(r=>r.ContractId).Count()!=input.Rows.Count))
            throw new RealEstateDevelopmentException("realestate.opening_invalid");
        var batch=await repo.AccessAsync(tenant,entity,actor,id,key,input,null,ct);
        var data=batch.Data;
        if(batch.Linked) return new(batch.Id,data,"Linked",[]);
        var issues=new List<string>();
        if(data.Rows.Sum(r=>r.HistoricalAggregate)!=data.HistoricalControl ||
            data.Rows.Sum(r=>r.OpeningAr)!=data.ArControl) issues.Add("ControlMismatch");
        var owner=data.SubledgerBatchId is Guid ownerId
            ? await ledger.GetOpeningSubledgerBatchAsync(tenant,new(entity),ownerId,ct) : null;
        IReadOnlyList<OpeningSubledgerStoredLine> lines=[];
        if(owner is {Status:"Finalized"} && owner.GoLiveDate==data.Cutoff)
            lines=await ledger.GetOpeningSubledgerLinesAsync(tenant,membership,new(entity),owner.Id,ct);
        else issues.Add("FinalizedOpeningRequired");
        var items=new Dictionary<Guid,Guid>();
        foreach(var row in data.Rows)
        {
            var sale=await contracts.GetSaleContractAsync(tenant,entity,row.ContractId,ct);
            if(sale.Revision!=row.Revision || sale.State!="Recorded" || sale.SignedOn>data.Cutoff ||
                sale.CurrencyCode!=data.Currency || !sale.Parties.Any(p=>p.RoleCode=="Buyer" && p.PartyId==row.BuyerId) ||
                row.HistoricalAggregate+row.OpeningAr+row.Future!=sale.TotalConsideration ||
                (await collections.PositionsAsync(tenant,entity,row.ContractId,ct)).Count!=0)
                issues.Add($"{row.RowKey}:ContractMismatch");
            var line=lines.SingleOrDefault(l=>l.Id==row.OwnerLineId);
            if(line?.OpenItemId is Guid item && line.Command.PartyId==row.BuyerId &&
                line.Command.Direction==SubledgerDirectionContract.Receivable &&
                line.Command.Polarity==SubledgerPolarityContract.Debit && line.Command.TransactionCurrency==data.Currency &&
                line.Command.RowKey==row.RowKey &&
                decimal.TryParse(line.Command.TransactionAmount,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount)
                && amount==row.OpeningAr) items.Add(row.ContractId,item);
            else issues.Add($"{row.RowKey}:OwnerLineRequired");
            if(row.PendingChequeReference!=null)
            {
                if(!items.TryGetValue(row.ContractId,out var openId) ||
                    !Guid.TryParse(row.PendingChequeReference,out var series) ||
                    !(await instruments.CoverageAsync(tenant,entity,[openId],ct)).Any(i=>
                        i.SeriesId==series && i.OpenItemId==openId && i.BuyerId==row.BuyerId &&
                        i.Currency==data.Currency && i.ActiveCoverage>0 && i.Maturity>data.Cutoff))
                    issues.Add($"{row.RowKey}:InstrumentReviewRequired");
            }
        }
        if(commit && issues.Count==0)
            batch=await repo.AccessAsync(tenant,entity,actor,id,null,null,items,ct);
        return new(batch.Id,data,batch.Linked?"Linked":issues.Count==0?"Validated":"Restricted",issues);
    }
}
