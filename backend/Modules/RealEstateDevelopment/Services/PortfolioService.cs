using Modules.RealEstateDevelopment.DTOs;
using Shared.Contracts.Subledger;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class PortfolioService(RealEstateDevelopmentService contracts, CollectionService collections,
    ISubledgerCapabilities ledger, TimeProvider clock, Repositories.OpeningRepository openings)
{
    public async Task<PortfolioCollectionSnapshot> ReadAsync(TenantId tenant, Guid entity,
        DateOnly asOfDate, string currencyCode, Guid? developmentId, CancellationToken ct, bool historical=false)
    {
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Trim().Length != 3)
            throw new RealEstateDevelopmentException("realestate.currency_invalid");
        var currency=currencyCode.Trim().ToUpperInvariant();
        var now=clock.GetUtcNow();
        var today=DateOnly.FromDateTime(now.UtcDateTime);
        if(asOfDate==default || asOfDate>today)
            throw new RealEstateDevelopmentException("realestate.portfolio_date_invalid");
        historical |= asOfDate<today;
        var sources=new List<PortfolioSource>();
        var itemIds=new HashSet<Guid>();
        var seen=new HashSet<Guid>();
        var count=0;
        decimal historic=0;
        decimal consideration=0,original=0,settled=0,outstanding=0,unissued=0;
        for(var page=1;;page++)
        {
            var batch=await contracts.ListSaleContractsAsync(tenant,entity,developmentId,null,null,null,null,page,100,ct);
            var links=await openings.LinksAsync(tenant,entity,batch.Items.Select(x=>x.Id).ToArray(),ct);
            foreach(var summary in batch.Items)
            {
                if(summary.SignedOn>asOfDate || summary.CurrencyCode!=currency || !seen.Add(summary.Id)) continue;
                if(asOfDate<today && (summary.Revision!=1 || summary.State!="Recorded"))
                    throw new RealEstateDevelopmentException("realestate.portfolio_revision_history_unavailable",409);
                if(summary.State!="Recorded" || summary.LegalEffectState is "Blocked" or "Rejected") continue;
                var contract=await contracts.GetSaleContractAsync(tenant,entity,summary.Id,ct);
                var owner=await collections.PositionsAsync(tenant,entity,summary.Id,ct);
                if(contract.Revision!=summary.Revision || contract.State!=summary.State)
                    throw new RealEstateDevelopmentException("realestate.portfolio_changed",409);
                var items=new List<PortfolioItem>();
                var mapped=new HashSet<int>();
                foreach(var row in owner)
                {
                    var link=row.Obligation;
                    if(!itemIds.Add(link.OpenItemId) || row.Currency!=currency || link.Revision!=contract.Revision)
                        throw new RealEstateDevelopmentException("realestate.portfolio_source_conflict",409);
                    if(historical)
                    {
                        var item=await ledger.GetOpenItemAsync(tenant,new(entity),link.OpenItemId,ct);
                        if(item==null || item.RowVersion!=row.OwnerVersion || item.TransactionCurrency!=currency ||
                            row.Applications.Where(a=>a.ReversedOn==null).Sum(a=>a.Applied)!=row.Settled ||
                            row.Original!=row.Settled+row.Outstanding)
                            throw new RealEstateDevelopmentException("realestate.portfolio_history_unavailable",409);
                        if(item.PostingDate>asOfDate) continue;
                        var active=row.Applications.Where(a=>a.AppliedOn<=asOfDate &&
                            (a.ReversedOn==null || a.ReversedOn>asOfDate)).ToArray();
                        var applied=active.Sum(a=>a.Applied);
                        if(applied<0 || applied>row.Original)
                            throw new RealEstateDevelopmentException("realestate.portfolio_source_conflict",409);
                        items.Add(new(link.InvoiceId,link.OpenItemId,row.OwnerVersion,item.PostingDate,row.Original,
                            applied,row.Original-applied,active.Select(a=>a.ApplicationId).ToArray()));
                        settled+=applied;
                        outstanding+=row.Original-applied;
                    }
                    else
                    {
                        settled+=row.Settled;
                        outstanding+=row.Outstanding;
                    }
                    original+=row.Original;
                    mapped.Add(link.Sequence);
                }
                if(links.TryGetValue(contract.Id,out var opening))
                {
                    var entry=await ledger.GetOpenItemAsync(tenant,new(entity),opening.Item,ct);
                    if(entry==null || opening.Cutoff>asOfDate || opening.Row.Revision!=contract.Revision ||
                        entry.TransactionCurrency!=currency || entry.PartyId!=opening.Row.BuyerId || owner.Count!=0 ||
                        !itemIds.Add(opening.Item))
                        throw new RealEstateDevelopmentException("realestate.portfolio_source_conflict",409);
                    var remaining=decimal.Parse(entry.OpenTransactionAmount,System.Globalization.CultureInfo.InvariantCulture);
                    var applied=opening.Row.OpeningAr-remaining;
                    if(asOfDate<today && applied!=0)
                        throw new RealEstateDevelopmentException("realestate.portfolio_history_unavailable",409);
                    historic+=opening.Row.HistoricalAggregate!.Value;
                    original+=opening.Row.OpeningAr;
                    outstanding+=remaining;
                    settled+=applied;
                    items.Add(new(null,entry.Id,entry.RowVersion,entry.PostingDate,opening.Row.OpeningAr,applied,remaining,[]));
                    unissued+=opening.Row.Future;
                }
                else unissued+=contract.Schedule.Where(i=>!mapped.Contains(i.Sequence)).Sum(i=>i.Amount);
                if(historical) sources.Add(new(contract.Id,contract.Revision,contract.PropertyRightId,contract.TotalConsideration,items));
                count++;
                consideration+=contract.TotalConsideration;
            }
            if(!batch.HasMore) break;
        }
        return new(entity,asOfDate,currency,count,consideration,original,settled,outstanding,unissued,
            historical?"PostingAndApplicationDates":"CurrentOwnerBalancesNotHistoricalAsOf",historical?sources:null,now,historic);
    }
}
