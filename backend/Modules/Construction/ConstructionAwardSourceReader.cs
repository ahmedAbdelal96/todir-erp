using Shared.Contracts.Construction;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed class ConstructionAwardSourceReader(ConstructionStore store) : IConstructionAwardSourceReader
{
    public async Task<ConstructionAwardSource?> GetAwardSourceAsync(TenantId tenant,Guid legalEntityId,Guid estimateId,CancellationToken cancellationToken=default)
    {
        var doc=await store.GetAsync(tenant,legalEntityId,"estimates",estimateId,cancellationToken);
        if(doc?.State!="Awarded") return null;
        var estimate=ConstructionJson.Read<EstimateDetails>(doc.Details);
        if(estimate.CustomerPartyId is not {} customer || estimate.AwardedOn is not {} date) return null;
        return new(doc.Id,legalEntityId,doc.Revision,customer,doc.Name,estimate.CurrencyCode,
            estimate.Lines.Sum(x=>x.SellingAmount??0),date);
    }
}
