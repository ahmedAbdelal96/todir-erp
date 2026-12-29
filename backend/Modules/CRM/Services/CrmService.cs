using System.Security.Cryptography;
using System.Text;
using Core.Services;
using Modules.CRM.DTOs;
using Modules.CRM.Repositories;
using Shared.Contracts.Directory;
using Shared.Contracts.Support;
using Shared.Primitives.Identifiers;
using Todir.Sales.Contracts;

namespace Modules.CRM.Services;

public sealed class CrmService(CrmRepository repository, IDirectoryCapabilities directory, IDirectoryPartyWriteCapabilities directoryWrite, IAuditWriter auditWriter, ISalesQuotationCapabilities? sales = null) : Shared.Contracts.ManufacturingPlanning.IManufacturingDemandCapabilities, ICrmSupportHandoffCapability, Shared.Contracts.Crm.ICrmRealEstateContextReader
{
    public async Task<Shared.Contracts.Crm.CrmRealEstateContext?> ReadLeadContextAsync(TenantId tenant, Guid legalEntityId, Guid leadId, Guid actorId, CancellationToken cancellationToken)
    {
        try
        {
            var lead = await GetLeadAsync(tenant, legalEntityId, leadId, actorId, false, cancellationToken);
            return lead is null ? null : new(lead.LegalEntityId, lead.Id, "Lead", lead.PartyId, lead.Status);
        }
        catch (CrmException exception) when (exception.Code is "crm.record_forbidden" or "crm.lead_not_found") { return null; }
    }

    public async Task<Shared.Contracts.Crm.CrmRealEstateContext?> ReadOpportunityContextAsync(TenantId tenant, Guid legalEntityId, Guid opportunityId, Guid actorId, CancellationToken cancellationToken)
    {
        try
        {
            var opportunity = await GetOpportunityAsync(tenant, legalEntityId, opportunityId, actorId, false, cancellationToken);
            return opportunity is null ? null : new(opportunity.LegalEntityId, opportunity.Id, "Opportunity", opportunity.PartyId, opportunity.Status);
        }
        catch (CrmException exception) when (exception.Code is "crm.record_forbidden" or "crm.opportunity_not_found") { return null; }
    }

    public async Task<SupportHandoffOwnerResult> CreateReferralFromSupportAsync(TenantId tenantId, Guid actorId,
        SupportHandoffOwnerRequest request, SupportCommercialReferralRequest referralRequest, CancellationToken cancellationToken = default)
    {
        var lead = await CreateLeadAsync(tenantId, actorId, new CreateLeadRequest(referralRequest.LegalEntityId,
            referralRequest.DisplayName, null, referralRequest.Email, referralRequest.Phone, "Support", actorId, null, "High", null, referralRequest.Reason),
            request.IdempotencyKey, manager: true, cancellationToken);
        return new(lead.Id, "Lead", lead.Status, false);
    }

    public Task<SupportHandoffOwnerStatus?> GetStatusFromSupportAsync(TenantId tenantId, Guid ownerObjectId, CancellationToken cancellationToken = default)
        => repository.GetLeadSupportStatusAsync(tenantId, ownerObjectId, cancellationToken);
    public Task<CrmPage<LeadDto>> ListLeadsAsync(TenantId tenant, Guid entity, Guid? actor, string? status, string? search, int page, int size, string? scope, CancellationToken ct) => repository.ListLeadsAsync(tenant, entity, actor, status, search, page, size, scope, ct);
    public async Task<LeadDto?> GetLeadAsync(TenantId tenant, Guid entity, Guid id, Guid actor, bool manager, CancellationToken ct) { var lead = await repository.GetLeadAsync(tenant, entity, id, ct); if (lead is not null) await EnsureVisibleAsync(tenant, entity, lead.OwnerId, lead.TeamId, actor, manager, ct); return lead; }
    public async Task<LeadDto> CreateLeadAsync(TenantId tenant, Guid actor, CreateLeadRequest request, string key, bool manager, CancellationToken ct) { if (!manager && request.OwnerId is Guid owner && owner != actor) throw new CrmException("crm.record_forbidden"); var result = await repository.CreateLeadAsync(tenant, actor, request with { OwnerId = request.OwnerId ?? actor }, key, ct); await AuditAsync(tenant, actor, request.LegalEntityId, "lead.created", "Lead", result.Id, null, result); return result; }
    public async Task<ImportLeadsResult> ImportLeadsAsync(TenantId tenant, Guid actor, Guid entity, ImportLeadsRequest request, bool manager, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Csv)) throw new CrmException("crm.import_empty");
        var rows = request.Csv.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (rows.Length < 2) throw new CrmException("crm.import_header_required");
        var headers = rows[0].Split(',').Select(x => x.Trim().ToLowerInvariant()).ToArray();
        var required = new[] { "displayname", "email", "phone", "source" };
        if (!required.Any(x => headers.Contains(x, StringComparer.Ordinal))) throw new CrmException("crm.import_contact_columns_required");
        var imported = 0; var duplicates = 0; var errors = new List<string>();
        for (var i = 1; i < rows.Length; i++)
        {
            var cells = rows[i].Split(','); string Value(string name) { var index = Array.IndexOf(headers, name); return index >= 0 && index < cells.Length ? cells[index].Trim().Trim('"') : string.Empty; }
            try
            {
                var result = await CreateLeadAsync(tenant, actor, new(entity, Value("displayname"), Value("companyname"), Null(Value("email")), Null(Value("phone")), string.IsNullOrWhiteSpace(Value("source")) ? "Import" : Value("source"), null, null, string.IsNullOrWhiteSpace(Value("priority")) ? "Normal" : Value("priority")), $"import-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Csv))).ToLowerInvariant()}-{i}", manager, ct);
                imported++; if (result.DuplicateCandidateIds.Count > 0) duplicates++;
            }
            catch (CrmException ex) { errors.Add($"row {i + 1}: {ex.Code}"); }
        }
        return new(imported, duplicates, errors);
        static string? Null(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
    }
    public async Task<LeadDto> UpdateLeadAsync(TenantId tenant, Guid actor, Guid entity, Guid id, UpdateLeadRequest request, bool manager, CancellationToken ct) { var current = await repository.GetLeadAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.UpdateLeadAsync(tenant, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "lead.updated", "Lead", id, current, result); return result; }
    public async Task<LeadDto> AssignLeadAsync(TenantId tenant, Guid actor, Guid entity, Guid id, AssignLeadRequest request, bool manager, CancellationToken ct) { var current = await repository.GetLeadAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.AssignLeadAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "lead.assigned", "Lead", id, current, result); return result; }
    public async Task<LeadDto> QualifyLeadAsync(TenantId tenant, Guid actor, Guid entity, Guid id, QualifyLeadRequest request, bool manager, CancellationToken ct)
    { var current = await repository.GetLeadAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); if (request.PartyId is Guid party && !await directory.IsActivePartyAsync(tenant, party, entity, ct)) throw new CrmException("crm.party_not_active"); var result = await repository.QualifyLeadAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "lead.qualified", "Lead", id, current, result); return result; }
    public async Task<LeadDto> DisqualifyLeadAsync(TenantId tenant, Guid actor, Guid entity, Guid id, DisqualifyLeadRequest request, bool manager, CancellationToken ct) { var current = await repository.GetLeadAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.DisqualifyLeadAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "lead.disqualified", "Lead", id, current, result); return result; }

    public async Task<OpportunityDto> ConvertLeadAsync(TenantId tenant, Guid actor, Guid membership, Guid entity, Guid leadId, ConvertLeadRequest request, bool manager, CancellationToken ct)
    {
        var lead = await repository.GetLeadAsync(tenant, entity, leadId, ct) ?? throw new CrmException("crm.lead_not_found");
        await EnsureVisibleAsync(tenant, entity, lead.OwnerId, lead.TeamId, actor, manager, ct);
        var existingConversion = await repository.FindConversionAsync(tenant, entity, leadId, ct);
        if (existingConversion is Guid existing) return await repository.GetOpportunityAsync(tenant, entity, existing, ct) ?? throw new CrmException("crm.conversion_missing");
        if (lead.Status != "Qualified") throw new CrmException("crm.lead_not_qualified");
        var partyId = request.ExistingPartyId;
        if (partyId is null)
        {
            if (string.IsNullOrWhiteSpace(request.NewPartyName) || string.IsNullOrWhiteSpace(request.NewPartyType)) throw new CrmException("crm.party_required");
            partyId = await directoryWrite.CreateCustomerPartyAsync(tenant, actor, membership, new(request.NewPartyType, request.NewPartyName, request.NewPartyName, null, null), request.IdempotencyKey, ct);
        }
        if (!await directory.IsActivePartyAsync(tenant, partyId.Value, entity, ct)) throw new CrmException("crm.party_not_active");
        await directoryWrite.EnsureCustomerRoleAsync(tenant, actor, membership, partyId.Value, entity, ct);
        var opportunity = await repository.CreateOpportunityAsync(tenant, actor, new(entity, partyId, leadId, request.PipelineId, request.StageId, request.OpportunityName, request.EstimatedAmount, request.CurrencyCode, request.ExpectedCloseDate), ct);
        await repository.CompleteLeadConversionAsync(tenant, actor, entity, leadId, partyId.Value, opportunity.Id, request.IdempotencyKey, request.Version, ct);
        return opportunity;
    }

    public Task<CrmPage<OpportunityDto>> ListOpportunitiesAsync(TenantId tenant, Guid entity, Guid? actor, string? status, Guid? pipeline, string? search, int page, int size, string? scope, CancellationToken ct) => repository.ListOpportunitiesAsync(tenant, entity, actor, status, pipeline, search, page, size, scope, ct);
    public async Task<OpportunityDto?> GetOpportunityAsync(TenantId tenant, Guid entity, Guid id, Guid actor, bool manager, CancellationToken ct) { var opportunity = await repository.GetOpportunityAsync(tenant, entity, id, ct); if (opportunity is not null) await EnsureVisibleAsync(tenant, entity, opportunity.OwnerId, opportunity.TeamId, actor, manager, ct); return opportunity; }
    public async Task<OpportunityDto> CreateOpportunityAsync(TenantId tenant, Guid actor, CreateOpportunityRequest request, bool manager, CancellationToken ct) { if (!manager && request.OwnerId is Guid owner && owner != actor) throw new CrmException("crm.record_forbidden"); var result = await repository.CreateOpportunityAsync(tenant, actor, request with { OwnerId = request.OwnerId ?? actor }, ct); await AuditAsync(tenant, actor, request.LegalEntityId, "opportunity.created", "Opportunity", result.Id, null, result); return result; }
    public async Task<OpportunityDto> UpdateOpportunityAsync(TenantId tenant, Guid actor, Guid entity, Guid id, UpdateOpportunityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.UpdateOpportunityAsync(tenant, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.updated", "Opportunity", id, current, result); return result; }
    public async Task<OpportunityDto> MoveStageAsync(TenantId tenant, Guid actor, Guid entity, Guid id, MoveOpportunityStageRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.MoveStageAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.stage_changed", "Opportunity", id, current, result); return result; }
    public async Task<OpportunityDto> MarkWonAsync(TenantId tenant, Guid actor, Guid entity, Guid id, CloseOpportunityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.MarkWonAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.won", "Opportunity", id, current, result); return result; }
    public async Task<OpportunityDto> MarkLostAsync(TenantId tenant, Guid actor, Guid entity, Guid id, CloseOpportunityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.MarkLostAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.lost", "Opportunity", id, current, result); return result; }
    public async Task<OpportunityDto> ReopenAsync(TenantId tenant, Guid actor, Guid entity, Guid id, long version, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.ReopenAsync(tenant, actor, entity, id, version, ct); await AuditAsync(tenant, actor, entity, "opportunity.reopened", "Opportunity", id, current, result); return result; }
    public Task<CrmPage<ActivityDto>> ListActivitiesAsync(TenantId tenant, Guid entity, Guid? actor, string? state, int page, int size, string? scope, CancellationToken ct) => repository.ListActivitiesAsync(tenant, entity, actor, state, page, size, scope, ct);
    public Task<CrmPage<ActivityDto>> ListSellerActivitiesAsync(TenantId tenant, Guid entity, Guid? actor, string mode, bool allAuthorized, int page, int size, CancellationToken ct) => repository.ListSellerActivitiesAsync(tenant, entity, actor, mode, allAuthorized, page, size, ct);
    public async Task<ActivityDto> CreateActivityAsync(TenantId tenant, Guid actor, CreateActivityRequest request, bool manager, CancellationToken ct) { if (!manager && request.OwnerId is Guid owner && owner != actor) throw new CrmException("crm.record_forbidden"); var result = await repository.CreateActivityAsync(tenant, actor, request with { OwnerId = request.OwnerId ?? actor }, ct); await AuditAsync(tenant, actor, request.LegalEntityId, "activity.created", "Activity", result.Id, null, result); return result; }
    public async Task<ActivityDto> UpdateActivityAsync(TenantId tenant, Guid actor, Guid entity, Guid id, UpdateActivityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetActivityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.activity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, null, actor, manager, ct); var result = await repository.UpdateActivityAsync(tenant, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "activity.updated", "Activity", id, current, result); return result; }
    public async Task<ActivityDto> CompleteActivityAsync(TenantId tenant, Guid actor, Guid entity, Guid id, CompleteActivityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetActivityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.activity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, null, actor, manager, ct); var result = await repository.CompleteActivityAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "activity.completed", "Activity", id, current, result); return result; }
    public async Task<ActivityDto> CancelActivityAsync(TenantId tenant, Guid actor, Guid entity, Guid id, long version, bool manager, CancellationToken ct) { var current = await repository.GetActivityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.activity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, null, actor, manager, ct); var result = await repository.CancelActivityAsync(tenant, entity, id, version, ct); await AuditAsync(tenant, actor, entity, "activity.cancelled", "Activity", id, current, result); return result; }
    public Task<IReadOnlyList<PipelineDto>> ListPipelinesAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ListPipelinesAsync(tenant, entity, ct);
    public Task<PipelineDto> CreatePipelineAsync(TenantId tenant, CreatePipelineRequest request, CancellationToken ct) => repository.CreatePipelineAsync(tenant, request, ct);
    public Task<PipelineStageDto> CreateStageAsync(TenantId tenant, Guid entity, Guid pipelineId, CreateStageRequest request, CancellationToken ct) => repository.CreateStageAsync(tenant, entity, pipelineId, request, ct);
    public async Task<PipelineDto> UpdatePipelineAsync(TenantId tenant, Guid actor, Guid entity, Guid pipelineId, UpdatePipelineRequest request, CancellationToken ct) { var result = await repository.UpdatePipelineAsync(tenant, entity, pipelineId, request, ct); await AuditAsync(tenant, actor, entity, "pipeline.updated", "Pipeline", pipelineId, null, result); return result; }
    public async Task<IReadOnlyList<PipelineStageDto>> ReorderStagesAsync(TenantId tenant, Guid actor, Guid entity, Guid pipelineId, ReorderStagesRequest request, CancellationToken ct) { var result = await repository.ReorderStagesAsync(tenant, entity, pipelineId, request, ct); await AuditAsync(tenant, actor, entity, "pipeline.stages_reordered", "Pipeline", pipelineId, null, result); return result; }
    public Task<IReadOnlyList<TeamDto>> ListTeamsAsync(TenantId tenant, Guid entity, CancellationToken ct) => repository.ListTeamsAsync(tenant, entity, ct);
    public Task<TeamDto> CreateTeamAsync(TenantId tenant, CreateTeamRequest request, CancellationToken ct) => repository.CreateTeamAsync(tenant, request, ct);
    public Task<IReadOnlyList<TeamMemberDto>> ListTeamMembersAsync(TenantId tenant, Guid entity, Guid teamId, CancellationToken ct) => repository.ListTeamMembersAsync(tenant, entity, teamId, ct);
    public Task<TeamMemberDto> AddTeamMemberAsync(TenantId tenant, Guid entity, Guid teamId, AddTeamMemberRequest request, CancellationToken ct) => repository.AddTeamMemberAsync(tenant, entity, teamId, request, ct);
    public Task EndTeamMemberAsync(TenantId tenant, Guid entity, Guid teamId, Guid userId, CancellationToken ct) => repository.EndTeamMemberAsync(tenant, entity, teamId, userId, ct);
    public Task<IReadOnlyList<CustomFieldDefinitionDto>> ListCustomFieldDefinitionsAsync(TenantId tenant, Guid entity, string entityType, CancellationToken ct) => repository.ListCustomFieldDefinitionsAsync(tenant, entity, entityType, ct);
    public async Task<CustomFieldDefinitionDto> CreateCustomFieldDefinitionAsync(TenantId tenant, Guid actor, CreateCustomFieldDefinitionRequest request, CancellationToken ct) { var result = await repository.CreateCustomFieldDefinitionAsync(tenant, request, ct); await AuditAsync(tenant, actor, request.LegalEntityId, "custom-field.created", "CustomFieldDefinition", result.Id, null, result); return result; }
    public async Task<IReadOnlyList<CustomFieldValueDto>> ListCustomFieldValuesAsync(TenantId tenant, Guid actor, Guid entity, string entityType, Guid entityId, bool manager, CancellationToken ct) { if (entityType == "Lead") { var lead = await repository.GetLeadAsync(tenant, entity, entityId, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, lead.OwnerId, lead.TeamId, actor, manager, ct); } else { var opportunity = await repository.GetOpportunityAsync(tenant, entity, entityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, opportunity.OwnerId, opportunity.TeamId, actor, manager, ct); } return await repository.ListCustomFieldValuesAsync(tenant, entity, entityType, entityId, ct); }
    public async Task<IReadOnlyList<CustomFieldValueDto>> SetCustomFieldValuesAsync(TenantId tenant, Guid actor, Guid entity, SetCustomFieldValueRequest request, bool manager, CancellationToken ct) { if (request.EntityType == "Lead") { var lead = await repository.GetLeadAsync(tenant, entity, request.EntityId, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, lead.OwnerId, lead.TeamId, actor, manager, ct); } else if (request.EntityType == "Opportunity") { var opportunity = await repository.GetOpportunityAsync(tenant, entity, request.EntityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, opportunity.OwnerId, opportunity.TeamId, actor, manager, ct); } var result = await repository.SetCustomFieldValuesAsync(tenant, actor, entity, request, ct); await AuditAsync(tenant, actor, entity, "custom-field.values.updated", request.EntityType, request.EntityId, null, result); return result; }
    public async Task<IReadOnlyList<OpportunityInterestDto>> ListOpportunityInterestsAsync(TenantId tenant, Guid actor, Guid entity, Guid opportunityId, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, opportunityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); return await repository.ListOpportunityInterestsAsync(tenant, entity, opportunityId, ct); }
    public async Task<OpportunityInterestDto> AddOpportunityInterestAsync(TenantId tenant, Guid actor, Guid entity, Guid opportunityId, UpsertOpportunityInterestRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, opportunityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.AddOpportunityInterestAsync(tenant, entity, opportunityId, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.interest_added", "Opportunity", opportunityId, null, result); return result; }
    public async Task<IReadOnlyList<OpportunityContactRoleDto>> ListOpportunityContactRolesAsync(TenantId tenant, Guid actor, Guid entity, Guid opportunityId, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, opportunityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); return await repository.ListOpportunityContactRolesAsync(tenant, entity, opportunityId, ct); }
    public async Task<OpportunityContactRoleDto> AddOpportunityContactRoleAsync(TenantId tenant, Guid actor, Guid entity, Guid opportunityId, UpsertOpportunityContactRoleRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, opportunityId, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.AddOpportunityContactRoleAsync(tenant, entity, opportunityId, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.contact_role_updated", "Opportunity", opportunityId, null, result); return result; }
    public Task<CrmPage<CrmExternalEventDto>> ListExternalEventsAsync(TenantId tenant, Guid entity, string? messageType, int page, int size, CancellationToken ct) => repository.ListExternalEventsAsync(tenant, entity, messageType, page, size, ct);
    public Task<ForecastDto> ForecastAsync(TenantId tenant, Guid entity, DateOnly? from, DateOnly? to, string currency, CancellationToken ct) => repository.ForecastAsync(tenant, entity, from, to, currency, ct);
    public Task<IReadOnlyList<Shared.Contracts.ManufacturingPlanning.ManufacturingDemandSnapshot>> ListAcceptedDemandAsync(TenantId tenant, Guid legalEntityId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) => repository.ListAcceptedManufacturingDemandAsync(tenant, legalEntityId, from, to, cancellationToken);
    public Task<CrmReportDto> ReportAsync(TenantId tenant, Guid entity, Guid? actor, string currency, bool allAuthorized, CancellationToken ct) => repository.ReportAsync(tenant, entity, allAuthorized ? null : actor, currency, ct);
    public async Task<ForecastDto> CreateForecastSnapshotAsync(TenantId tenant, Guid actor, Guid entity, CreateForecastSnapshotRequest request, CancellationToken ct) { var result = await repository.CreateForecastSnapshotAsync(tenant, actor, entity, request, ct); await AuditAsync(tenant, actor, entity, "forecast.snapshot_created", "ForecastSnapshot", Guid.CreateVersion7(), null, result); return result; }
    public Task<CrmPage<OpportunityDto>> PipelineInspectionAsync(TenantId tenant, Guid entity, string? status, Guid? pipeline, string? search, int page, int size, string scope, Guid? actor, CancellationToken ct) => repository.ListOpportunitiesAsync(tenant, entity, actor, status, pipeline, search, page, size, scope, ct);
    public async Task<Customer360Dto?> Customer360Async(TenantId tenant, Guid entity, Guid partyId, CancellationToken ct)
    { var workspace = await repository.Customer360Async(tenant, entity, partyId, ct); if (workspace is null) return null; var snapshot = await directory.ReadInvoiceSnapshotAsync(tenant, partyId, entity, ct); return snapshot is null ? workspace : workspace with { DisplayName = snapshot.DisplayName }; }
    public async Task<Guid> CreateQuotationAsync(TenantId tenant, Guid actor, Guid entity, Guid opportunityId, QuoteHandoffRequest request, bool manager, CancellationToken ct)
    {
        if (sales is null) throw new CrmException("crm.sales_capability_unavailable");
        var opportunity = await repository.GetOpportunityAsync(tenant, entity, opportunityId, ct) ?? throw new CrmException("crm.opportunity_not_found");
        await EnsureVisibleAsync(tenant, entity, opportunity.OwnerId, opportunity.TeamId, actor, manager, ct);
        if (opportunity.PartyId is null) throw new CrmException("crm.opportunity_party_required");
        var existing = await repository.GetQuoteLinkAsync(tenant, entity, opportunityId, "CreateQuotation", ct);
        if (existing is not null) return existing.Value;
        var quote = await sales.CreateDraftQuotationAsync(tenant, actor, new(entity, opportunity.PartyId.Value, request.CurrencyCode, request.QuoteDate, request.ValidUntil, request.Lines.Select(line => new SalesCommercialLine(line.ProductVariantId, line.UnitOfMeasureId, line.Description, line.Quantity, line.UnitPrice, line.DiscountAmount, line.UomCode)).ToArray(), request.CustomerReference, request.IdempotencyKey), ct);
        await repository.RecordQuoteLinkAsync(tenant, entity, opportunityId, quote, request.IdempotencyKey, ct);
        await AuditAsync(tenant, actor, entity, "opportunity.quotation_created", "Opportunity", opportunityId, null, new { quoteId = quote });
        return quote;
    }
    public async Task<OpportunityDto> AssignOpportunityAsync(TenantId tenant, Guid actor, Guid entity, Guid id, AssignOpportunityRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.AssignOpportunityAsync(tenant, actor, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.assigned", "Opportunity", id, current, result); return result; }
    public async Task<OpportunityDto> SetForecastCategoryAsync(TenantId tenant, Guid actor, Guid entity, Guid id, ForecastCategoryRequest request, bool manager, CancellationToken ct) { var current = await repository.GetOpportunityAsync(tenant, entity, id, ct) ?? throw new CrmException("crm.opportunity_not_found"); await EnsureVisibleAsync(tenant, entity, current.OwnerId, current.TeamId, actor, manager, ct); var result = await repository.SetForecastCategoryAsync(tenant, entity, id, request, ct); await AuditAsync(tenant, actor, entity, "opportunity.forecast_category_updated", "Opportunity", id, current, result); return result; }
    public async Task<LeadDto> MergeLeadsAsync(TenantId tenant, Guid actor, Guid entity, MergeLeadsRequest request, bool manager, CancellationToken ct) { var source = await repository.GetLeadAsync(tenant, entity, request.SourceLeadId, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, source.OwnerId, source.TeamId, actor, manager, ct); var target = await repository.GetLeadAsync(tenant, entity, request.TargetLeadId, ct) ?? throw new CrmException("crm.lead_not_found"); await EnsureVisibleAsync(tenant, entity, target.OwnerId, target.TeamId, actor, manager, ct); var result = await repository.MergeLeadsAsync(tenant, actor, entity, request, ct); await AuditAsync(tenant, actor, entity, "lead.merged", "Lead", request.SourceLeadId, source, result); return result; }

    private async Task EnsureVisibleAsync(TenantId tenant, Guid entity, Guid? ownerId, Guid? teamId, Guid actor, bool manager, CancellationToken ct)
    {
        if (manager || ownerId == actor) return;
        if (teamId is Guid team && await repository.IsActiveTeamMemberAsync(tenant, entity, team, actor, ct)) return;
        throw new CrmException("crm.record_forbidden");
    }

    private Task AuditAsync(TenantId tenant, Guid actor, Guid entity, string action, string entityType, Guid entityId, object? before, object? after)
        => auditWriter.WriteAsync(new AuditEntry(Guid.CreateVersion7(), tenant, entity, null, "Human", actor, null, "crm", action, entityType, entityId, before is null ? null : System.Text.Json.JsonSerializer.Serialize(before), after is null ? null : System.Text.Json.JsonSerializer.Serialize(after), null, "api", Guid.CreateVersion7(), null, DateTimeOffset.UtcNow, null));
}
