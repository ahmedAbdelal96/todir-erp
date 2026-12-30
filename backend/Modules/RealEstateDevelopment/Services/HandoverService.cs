using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Projects;
using Shared.Contracts.Support;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public sealed class HandoverService(HandoverRepository repository,RealEstateDevelopmentService contracts,
    CollectionService collections,IProjectReferenceReader projects,IRealEstateSupportCaseReader supportCases,TimeProvider clock)
{
    public async Task<HandoverPosition> ReadAsync(TenantId tenant,Guid entity,Guid contract,CancellationToken ct)
    {
        var sale=await contracts.GetSaleContractAsync(tenant,entity,contract,ct);
        var development=await contracts.GetDevelopmentAsync(tenant,entity,sale.DevelopmentId,ct);
        var project=await projects.FindAsync(tenant,development.ProjectId,ct);
        var events=await repository.ReadAsync(tenant,entity,contract,ct);
        var issued=await collections.PositionsAsync(tenant,entity,contract,ct);
        var issuedSequences=issued.Select(i=>(i.Obligation.Revision,i.Obligation.Sequence)).ToHashSet();
        var today=DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var unissued=sale.Schedule.Where(s=>!issuedSequences.Contains((checked((int)sale.Revision),s.Sequence))).ToArray();
        var lastPossession=events.LastOrDefault(e=>e.EventKind is "KeysDelivered" or "KeysReturned")?.EventKind;
        var lastAppointment=events.LastOrDefault(e=>e.EventKind is "AppointmentScheduled" or "AppointmentCancelled" or "InspectionDeclined" or "KeysDelivered");
        return new(contract,lastPossession=="KeysDelivered"?"Delivered":lastPossession=="KeysReturned"?"Returned":"NotDelivered",
            events.Any(e=>e.EventKind=="ClearanceRecorded" && e.ContractRevision==sale.Revision && e.PropertyRightId==sale.PropertyRightId),issued.Count==0?null:issued.Sum(i=>i.Outstanding),
            issued.Count==0?"NoIssuedItems":unissued.Length>0?"Partial":"OwnerVerified",project?.State??"Unavailable",events,
            lastAppointment?.EventKind=="AppointmentScheduled"?lastAppointment.AppointmentOn:null,
            unissued.Where(s=>s.DueDate is DateOnly due && due<=today).Sum(s=>s.Amount),
            unissued.Where(s=>s.DueDate is DateOnly due && due>today).Sum(s=>s.Amount),
            unissued.Where(s=>s.DueDate is null).Sum(s=>s.Amount));
    }

    public async Task<HandoverEvent> RecordAsync(TenantId tenant,Guid entity,Guid contract,Guid actor,string key,
        RecordHandoverEvent request,CancellationToken ct)
    {
        key=RealEstateCommercialRules.NormalizeKey(key);
        if(request.RecipientPartyId==Guid.Empty || request.SupportCaseId==Guid.Empty ||
           request.EventKind is not ("AppointmentScheduled" or "AppointmentCancelled" or "KeysDelivered" or "KeysReturned" or "ClearanceRecorded" or "DefectReported" or "InspectionDeclined") ||
           request.OccurredOn==default || request.OccurredOn>DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) ||
           string.IsNullOrWhiteSpace(request.EvidenceReference) || request.EvidenceReference.Length>500 ||
           request.EventKind=="DefectReported" && request.SupportCaseId is null ||
           request.EventKind!="DefectReported" && request.SupportCaseId is not null ||
           request.EventKind=="AppointmentScheduled" && (request.AppointmentOn is null || request.AppointmentOn<request.OccurredOn) ||
           request.EventKind!="AppointmentScheduled" && request.AppointmentOn is not null ||
           request.EventKind=="KeysDelivered" && (request.RecipientPartyId is null || string.IsNullOrWhiteSpace(request.ChecklistReference)) ||
           request.EventKind!="KeysDelivered" && (request.RecipientPartyId is not null || request.AuthorityReference is not null || request.ChecklistReference is not null) ||
           request.AuthorityReference?.Length>500 || request.ChecklistReference?.Length>500)
            throw new RealEstateDevelopmentException("realestate.handover_event_invalid");
        var sale=await contracts.GetSaleContractAsync(tenant,entity,contract,ct);
        if(sale.State!="Recorded" || sale.LegalEffectState is "Blocked" or "Rejected" ||
           request.OccurredOn<sale.SignedOn || sale.Revision>int.MaxValue)
            throw new RealEstateDevelopmentException("realestate.handover_contract_invalid",409);
        var development=await contracts.GetDevelopmentAsync(tenant,entity,sale.DevelopmentId,ct);
        var project=await projects.FindAsync(tenant,development.ProjectId,ct);
        if(project is null || project.LegalEntityId!=entity)
            throw new RealEstateDevelopmentException("realestate.handover_project_unavailable",409);
        if(request.EventKind=="KeysDelivered" &&
           !sale.Parties.Any(p=>p.RoleCode=="Buyer" && p.PartyId==request.RecipientPartyId) &&
           string.IsNullOrWhiteSpace(request.AuthorityReference))
            throw new RealEstateDevelopmentException("realestate.handover_recipient_authority_required",409);
        if(request.EventKind=="DefectReported")
        {
            var buyers=sale.Parties.Where(p=>p.RoleCode=="Buyer").Select(p=>p.PartyId).Distinct().ToArray();
            var linked=false;
            foreach(var buyer in buyers)
                if(await supportCases.IsLinkedToContractAsync(tenant,entity,contract,buyer,request.SupportCaseId!.Value,ct))
                { linked=true; break; }
            if(!linked) throw new RealEstateDevelopmentException("realestate.handover_support_case_mismatch",409);
        }
        // Readiness and legal clearance remain separate owner decisions. Recording keys never changes title or AR.
        return await repository.RecordAsync(tenant,entity,contract,sale.PropertyRightId,checked((int)sale.Revision),
            actor,key,project.State,request,ct);
    }
}
