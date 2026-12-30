using Modules.RealEstateDevelopment.DTOs;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class PortfolioService(RealEstateDevelopmentService contracts, CollectionService collections)
{
    public async Task<PortfolioCollectionSnapshot> ReadAsync(TenantId tenant, Guid entity,
        DateOnly asOfDate, string currencyCode, Guid? developmentId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Trim().Length != 3)
            throw new RealEstateDevelopmentException("realestate.currency_invalid");
        var currency=currencyCode.Trim().ToUpperInvariant();
        var seen=new HashSet<Guid>();
        var count=0;
        decimal consideration=0,original=0,settled=0,outstanding=0,unissued=0;
        for(var page=1;;page++)
        {
            var batch=await contracts.ListSaleContractsAsync(tenant,entity,developmentId,null,null,null,null,page,100,ct);
            foreach(var summary in batch.Items)
            {
                if(summary.State!="Recorded" || summary.CurrencyCode!=currency || !seen.Add(summary.Id)) continue;
                var contract=await contracts.GetSaleContractAsync(tenant,entity,summary.Id,ct);
                var owner=await collections.PositionsAsync(tenant,entity,summary.Id,ct);
                var mapped=owner.Select(i=>(i.Obligation.Revision,i.Obligation.Sequence)).ToHashSet();
                count++;
                consideration+=contract.TotalConsideration;
                original+=owner.Sum(i=>i.Original);
                settled+=owner.Sum(i=>i.Settled);
                outstanding+=owner.Sum(i=>i.Outstanding);
                unissued+=contract.Schedule.Where(i=>!mapped.Contains((checked((int)contract.Revision),i.Sequence))).Sum(i=>i.Amount);
            }
            if(!batch.HasMore) break;
        }
        return new(entity,asOfDate,currency,count,consideration,original,settled,outstanding,unissued,
            "CurrentOwnerBalancesNotHistoricalAsOf");
    }
}
