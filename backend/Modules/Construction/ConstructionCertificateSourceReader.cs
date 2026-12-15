using Shared.Contracts.Construction;
using Shared.Primitives.Identifiers;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

// This reader has no dependency on finance services, so owner integration cannot form a DI cycle.
public sealed class ConstructionCertificateSourceReader(ConstructionStore store) : IConstructionCertificateSourceReader
{
    public Task<ConstructionCertificateSource?> GetCertificateSourceAsync(TenantId tenant,Guid legalEntityId,Guid certificateId,CancellationToken cancellationToken=default) =>
        store.InScopeAsync(tenant,legalEntityId,false,async(c,t)=>
        {
            var doc=await GetAsync(c,t,tenant,legalEntityId,"certificates",certificateId,cancellationToken);
            if(doc is null || doc.State!="Certified" || doc.ContractId is null || doc.ProjectId is null) return null;
            var cert=ConstructionJson.Read<CertificateDetails>(doc.Details);
            // A commercial adjustment has no approved financial mapping until the policy is signed.
            if(cert.CertifiedOn is null || cert.NetAmount<=0 || (cert.Adjustments?.Count??0)>0) return null;
            var raw=await ScalarAsync(c,t,"""
                select details::text from business_construction.construction_document_revision
                where tenant_id=$1 and legal_entity_id=$2 and document_id=$3 and revision=$4
                """,cancellationToken,tenant.Value,legalEntityId,doc.ContractId.Value,cert.ContractRevision) as string;
            if(raw is null) return null;
            using var json=System.Text.Json.JsonDocument.Parse(raw);
            var contract=ConstructionJson.Read<ContractDetails>(json.RootElement);
            var lines=new List<ConstructionCertificateSourceLine>();
            foreach(var line in cert.Lines)
            {
                var term=contract.Lines.FirstOrDefault(x=>x.Id==line.ContractLineId);
                if(term is null || line.GrossAmount<=0) return null;
                var quantity=line.CurrentQuantity>0?line.CurrentQuantity:1m;
                var rate=line.CurrentQuantity>0?term.Rate:line.GrossAmount;
                lines.Add(new(line.ContractLineId,line.GrossAmount,line.GrossAmount,quantity,term.Description,term.UnitCode,rate,term.PurchaseOrderLineId));
            }
            return new ConstructionCertificateSource(certificateId,legalEntityId,doc.ProjectId.Value,doc.ContractId.Value,
                cert.ContractRevision,contract.Direction,contract.PartyId,contract.CurrencyCode,cert.CertifiedOn.Value,
                cert.ExternalReference,Hash(new {certificateId,cert.ContractRevision,cert.CertifiedOn,cert.Lines,cert.Adjustments}),
                lines,contract.PurchaseOrderId);
        },cancellationToken);
}
