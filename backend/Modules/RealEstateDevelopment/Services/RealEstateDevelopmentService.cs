using System.Text.RegularExpressions;
using Core.Modules;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Repositories;
using Shared.Contracts.Crm;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Payments;
using Shared.Contracts.Projects;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

/// <summary>Application orchestration boundary for the real-estate registry, pricing, offers, reservations, and contracts.</summary>
public sealed class RealEstateDevelopmentService(
    RealEstateDevelopmentRepository repository,
    IModuleLifecycleEnforcer lifecycle,
    IProjectReferenceReader projects,
    IDirectoryCapabilities directory,
    ICompletedPaymentSourceReader payments,
    IFinanceBaseCapabilities financeBase,
    ICrmRealEstateContextReader? crm = null)
{
    private const string ModuleId = "real-estate-development";

    public async Task<IReadOnlyList<RealEstateDevelopmentDto>> ListDevelopmentsAsync(TenantId tenant, Guid legalEntityId,
        Guid actorId, Guid membershipId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListDevelopmentsAsync(tenant, legalEntityId, ct);
    }

    public async Task<RealEstateDevelopmentDto> GetDevelopmentAsync(TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, entity, false, ct);
        return await repository.GetDevelopmentAsync(tenant, entity, id, ct);
    }

    public async Task<RealEstateDevelopmentDto> CreateDevelopmentAsync(TenantId tenant, Guid legalEntityId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, CreateRealEstateDevelopmentRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var project = await projects.FindAsync(tenant, request.ProjectId, ct);
        if (project is null || project.LegalEntityId != legalEntityId)
            throw new RealEstateDevelopmentException("realestate.project_scope_invalid", 404);
        if (!await directory.IsActivePartyAsync(tenant, request.LegalSellerPartyId, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.seller_party_unavailable", 400);

        var code = RealEstateCommercialRules.NormalizeCode(request.DevelopmentCode);
        var name = RealEstateCommercialRules.NormalizeName(request.DisplayName);
        var jurisdiction = RealEstateCommercialRules.NormalizeJurisdiction(request.JurisdictionCode);
        var authorityReference = RealEstateCommercialRules.NormalizeOptionalReference(request.SellerAuthorityReference, 500);
        var evidenceReference = RealEstateCommercialRules.NormalizeOptionalReference(request.AuthorityEvidenceReference, 500);
        var authorityState = authorityReference is not null && evidenceReference is not null ? "EvidenceRecorded" : "Unverified";
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { request.ProjectId, request.LegalSellerPartyId, code, name, jurisdiction, authorityReference, evidenceReference });

        return await repository.CreateDevelopmentAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            request.ProjectId, request.LegalSellerPartyId, code, name, jurisdiction,
            authorityReference, evidenceReference, authorityState, ct);
    }

    public async Task<PropertyUnitDto> CreatePropertyUnitAsync(TenantId tenant, Guid legalEntityId, Guid developmentId,
        Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey, CreatePropertyUnitRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var code = RealEstateCommercialRules.NormalizeCode(request.UnitCode);
        if (!RealEstateCommercialRules.SupportedUnitTypes.Contains(request.UnitType))
            throw new RealEstateDevelopmentException("realestate.property_type_invalid");
        if (!RealEstateCommercialRules.SupportedPurposes.Contains(request.Purpose))
            throw new RealEstateDevelopmentException("realestate.property_purpose_invalid");
        if (request.PlannedArea is <= 0 || request.MeasuredArea is <= 0)
            throw new RealEstateDevelopmentException("realestate.property_area_invalid");
        if (request.PlannedArea.HasValue && (string.IsNullOrWhiteSpace(request.AreaUnitCode) || string.IsNullOrWhiteSpace(request.MeasurementBasis)))
            throw new RealEstateDevelopmentException("realestate.property_area_basis_required");
        var evidence = RealEstateCommercialRules.NormalizeReference(request.PropertyIdentityEvidenceReference, 500, "realestate.property_evidence_required");
        var hash = RealEstateCommercialRules.Hash(new
        {
            developmentId, unitCode = code, request.UnitType, request.Purpose, request.LocationId,
            request.PlannedArea, request.MeasuredArea, request.AreaUnitCode, request.MeasurementBasis,
            request.ExpectedDeliveryDate, propertyIdentityEvidenceReference = evidence
        });

        return await repository.CreatePropertyUnitAsync(
            tenant, legalEntityId, developmentId, actorId, membershipId, correlationId,
            key, hash, code, request, evidence, ct);
    }

    public async Task<PropertyLocationDto> CreatePropertyLocationAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, CreatePropertyLocationRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var kind = (request.LocationKind ?? "").Trim();
        if (kind is not ("Parcel" or "Phase" or "Building" or "Floor" or "Section"))
            throw new RealEstateDevelopmentException("realestate.location_kind_invalid");
        var code = RealEstateCommercialRules.NormalizeCode(request.LocationCode);
        var name = RealEstateCommercialRules.NormalizeName(request.DisplayName);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { request.DevelopmentId, request.ParentLocationId, kind, code, name });

        return await repository.CreatePropertyLocationAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            request.DevelopmentId, request.ParentLocationId, kind, code, name, ct);
    }

    public async Task<IReadOnlyList<PropertyLocationDto>> ListPropertyLocationsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListPropertyLocationsAsync(tenant, legalEntityId, developmentId, ct);
    }

    public async Task<PropertyAvailabilityPage> SearchPropertiesAsync(TenantId tenant, Guid legalEntityId, Guid actorId,
        Guid membershipId, PropertyAvailabilityQuery query, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.SearchPropertiesAsync(tenant, legalEntityId, query, ct);
    }

    public async Task<PropertyDetailDto> GetPropertyDetailAsync(TenantId tenant, Guid legalEntityId, Guid unitId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetPropertyDetailAsync(tenant, legalEntityId, unitId, ct);
    }

    public async Task<IReadOnlyList<PropertyUnitRevisionDto>> ListPropertyRevisionsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, Guid unitId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListPropertyRevisionsAsync(tenant, legalEntityId, developmentId, unitId, ct);
    }

    public async Task<IReadOnlyList<PropertyRightDetailDto>> ListPropertyRightsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, Guid unitId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListPropertyRightsAsync(tenant, legalEntityId, developmentId, unitId, ct);
    }

    public async Task<PropertyUnitDto> RevisePropertySpecificationAsync(TenantId tenant, Guid legalEntityId, Guid developmentId,
        Guid unitId, Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey,
        RevisePropertySpecificationRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedVersion < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        if (request.PlannedArea is <= 0 || request.MeasuredArea is <= 0)
            throw new RealEstateDevelopmentException("realestate.property_area_invalid");
        if (request.PlannedArea is null && request.MeasuredArea is null && request.ExpectedDeliveryDate is null && request.MeasurementBasis is null)
            throw new RealEstateDevelopmentException("realestate.property_revision_empty");
        var specRef = RealEstateCommercialRules.NormalizeReference(request.SpecificationReference, 500, "realestate.property_evidence_required");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new
        {
            developmentId, unitId, request.PlannedArea, request.MeasuredArea,
            request.AreaUnitCode, request.MeasurementBasis, request.ExpectedDeliveryDate,
            specRef, reason, request.ExpectedVersion
        });

        return await repository.RevisePropertySpecificationAsync(
            tenant, legalEntityId, developmentId, unitId, actorId, membershipId, correlationId,
            key, hash, request, specRef, reason, ct);
    }

    public async Task<PropertyUnitDto> RecordAuthorityAsync(TenantId tenant, Guid legalEntityId, Guid developmentId,
        Guid unitId, Guid actorId, Guid membershipId, Guid correlationId, VerifyPropertyAuthorityRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedVersion < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        var authority = RealEstateCommercialRules.NormalizeReference(request.AuthorityReference, 500, "realestate.authority_reference_required");
        var evidence = RealEstateCommercialRules.NormalizeReference(request.EvidenceReference, 500, "realestate.authority_evidence_required");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);

        return await repository.RecordAuthorityAsync(
            tenant, legalEntityId, developmentId, unitId, actorId, membershipId, correlationId,
            authority, evidence, reason, request.ExpectedVersion, ct);
    }

    public async Task<PropertyUnitDto> ChangeReleaseAsync(TenantId tenant, Guid legalEntityId, Guid developmentId,
        Guid unitId, Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey,
        ChangePropertyReleaseRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.TargetState is not ("Released" or "Withdrawn" or "Blocked"))
            throw new RealEstateDevelopmentException("realestate.release_state_invalid");
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var authority = RealEstateCommercialRules.NormalizeReference(request.AuthorityReference, 500, "realestate.authority_reference_required");
        var evidence = RealEstateCommercialRules.NormalizeReference(request.EvidenceReference, 500, "realestate.authority_evidence_required");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var hash = RealEstateCommercialRules.Hash(new { developmentId, unitId, request.TargetState, authority, evidence, reason, request.ExpectedVersion });

        return await repository.ChangeReleaseAsync(
            tenant, legalEntityId, developmentId, unitId, actorId, membershipId, correlationId,
            key, hash, request.TargetState, authority, evidence, reason, request.ExpectedVersion, ct);
    }

    public async Task<CreatePropertyRightResult> AddPropertyRightAsync(TenantId tenant, Guid legalEntityId, Guid developmentId,
        Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey, CreatePropertyRightRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ConflictAtomIds.Count == 0 || request.ConflictAtomIds.Count > 100)
            throw new RealEstateDevelopmentException("realestate.right_atoms_invalid");
        if (request.RightKind is not ("Unit" or "Building" or "Plot" or "Parking" or "Storage" or "ExclusiveUse" or "Bundle"))
            throw new RealEstateDevelopmentException("realestate.right_kind_invalid");
        if (request.IndependenceVerified && request.RightKind is not ("Parking" or "Storage" or "Plot"))
            throw new RealEstateDevelopmentException("realestate.right_independence_not_applicable");
        var authority = RealEstateCommercialRules.NormalizeReference(request.AuthorityReference, 500, "realestate.authority_reference_required");
        var evidence = RealEstateCommercialRules.NormalizeReference(request.EvidenceReference, 500, "realestate.authority_evidence_required");
        var atomIds = request.ConflictAtomIds.Distinct().Order().ToArray();
        if (atomIds.Length != request.ConflictAtomIds.Count)
            throw new RealEstateDevelopmentException("realestate.right_atoms_duplicate", 409);
        var rightCode = RealEstateCommercialRules.NormalizeCode(request.RightCode);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new
        {
            developmentId, request.UnitId, code = rightCode, request.RightKind,
            request.IsExclusive, request.IndependenceVerified, authority, evidence, atomIds
        });

        return await repository.AddPropertyRightAsync(
            tenant, legalEntityId, developmentId, actorId, membershipId, correlationId,
            key, hash, rightCode, request, authority, evidence, atomIds, ct);
    }

    public async Task<PropertyClaimResult> AcquireClaimAsync(TenantId tenant, Guid legalEntityId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, AcquirePropertyClaimRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ClaimKind is not ("TemporaryHold" or "Reservation"))
            throw new RealEstateDevelopmentException("realestate.claim_kind_invalid");
        if (request.PropertyRightIds.Count == 0 || request.PropertyRightIds.Count > 100)
            throw new RealEstateDevelopmentException("realestate.claim_rights_required");
        if (request.ClaimKind == "TemporaryHold" && request.HoldMinutes is < 5 or > 1440)
            throw new RealEstateDevelopmentException("realestate.hold_duration_invalid");
        if (request.ClaimKind == "Reservation" && request.HoldMinutes is not null)
            throw new RealEstateDevelopmentException("realestate.reservation_expiry_not_allowed");
        var rights = request.PropertyRightIds.Distinct().Order().ToArray();
        if (rights.Length != request.PropertyRightIds.Count)
            throw new RealEstateDevelopmentException("realestate.claim_rights_duplicate", 409);
        if (request.CustomerPartyId is { } partyId && !await directory.IsActivePartyAsync(tenant, partyId, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.customer_party_unavailable", 400);

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(request);

        return await repository.AcquireClaimAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId,
            key, hash, rights, request, ct);
    }

    public async Task<PropertyClaimResult> ReleaseClaimAsync(TenantId tenant, Guid legalEntityId, Guid claimId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, ReleasePropertyClaimRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var hash = RealEstateCommercialRules.Hash(new { claimId, reason, request.ExpectedVersion });

        return await repository.ReleaseClaimAsync(
            tenant, legalEntityId, claimId, actorId, membershipId, correlationId,
            key, hash, reason, request.ExpectedVersion, ct);
    }

    public async Task<PropertyClaimResult> LinkReservationDepositAsync(TenantId tenant, Guid legalEntityId, Guid reservationId,
        Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey, LinkReservationDepositRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var source = await payments.FindCompletedPaymentAsync(tenant, legalEntityId, request.PaymentId, ct);
        if (source is null || source.LegalEntityId != legalEntityId || source.Direction != "Incoming" || source.Amount <= 0)
            throw new RealEstateDevelopmentException("realestate.deposit_source_unavailable", 409);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { reservationId, request.PaymentId });
        var currency = RealEstateCommercialRules.NormalizeCurrency(source.CurrencyCode);

        return await repository.LinkReservationDepositAsync(
            tenant, legalEntityId, reservationId, actorId, membershipId, correlationId,
            key, hash, source, currency, request.ExpectedVersion, ct);
    }

    public async Task<InquiryDto> CreateInquiryAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, CreateInquiryRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        _ = await repository.GetDevelopmentAsync(tenant, legalEntityId, request.DevelopmentId, ct);
        if (request.CrmLeadId is not null && request.CrmOpportunityId is not null)
            throw new RealEstateDevelopmentException("realestate.crm_reference_ambiguous", 400);

        CrmRealEstateContext? crmContext = null;
        if (request.CrmLeadId is { } leadId)
            crmContext = crm is null ? null : await crm.ReadLeadContextAsync(tenant, legalEntityId, leadId, actorId, ct);
        if (request.CrmOpportunityId is { } opportunityId)
            crmContext = crm is null ? null : await crm.ReadOpportunityContextAsync(tenant, legalEntityId, opportunityId, actorId, ct);
        if ((request.CrmLeadId is not null || request.CrmOpportunityId is not null) && (crmContext is null || crmContext.LegalEntityId != legalEntityId))
            throw new RealEstateDevelopmentException("realestate.crm_reference_unavailable", 404);

        var customerPartyId = request.CustomerPartyId ?? crmContext?.PartyId;
        if (request.CustomerPartyId is { } suppliedParty && crmContext?.PartyId is { } crmParty && suppliedParty != crmParty)
            throw new RealEstateDevelopmentException("realestate.crm_party_mismatch", 409);
        if (customerPartyId is { } customer && !await directory.IsActivePartyAsync(tenant, customer, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.customer_party_unavailable", 400);

        var channel = (request.ChannelCode ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(channel, "^[A-Z][A-Z0-9_]{0,39}$", RegexOptions.CultureInvariant))
            throw new RealEstateDevelopmentException("realestate.inquiry_channel_invalid");

        var source = RealEstateCommercialRules.NormalizeOptionalReference(request.SourceReference, 500);
        var notes = RealEstateCommercialRules.NormalizeOptionalReference(request.Notes, 2000);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { request.DevelopmentId, customerPartyId, channel, source, notes, request.CrmLeadId, request.CrmOpportunityId });

        return await repository.CreateInquiryAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            request.DevelopmentId, customerPartyId, request.CrmLeadId, request.CrmOpportunityId,
            channel, source, notes, ct);
    }

    public async Task<PropertyClaimResult> ConfirmHoldAsync(TenantId tenant, Guid legalEntityId, Guid claimId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, ConfirmHoldRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var number = RealEstateCommercialRules.NormalizeReservationNumber(request.ReservationNumber);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { claimId, number, request.InquiryId, request.OfferId, request.ExpectedVersion });

        return await repository.ConfirmHoldAsync(
            tenant, legalEntityId, claimId, actorId, membershipId, correlationId,
            key, hash, number, request, ct);
    }

    public async Task<Guid> CreatePriceListAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid correlationId,
        string idempotencyKey, CreatePriceListRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var code = RealEstateCommercialRules.NormalizeCode(request.Code);
        var name = RealEstateCommercialRules.NormalizeName(request.DisplayName);
        var currency = RealEstateCommercialRules.NormalizeCurrency(request.CurrencyCode);
        if (request.EffectiveTo is { } end && end < request.EffectiveFrom)
            throw new RealEstateDevelopmentException("realestate.price_validity_invalid");
        if (request.Rules.Count is < 1 or > 500)
            throw new RealEstateDevelopmentException("realestate.price_rules_required");
        var rules = request.Rules.Select(RealEstateCommercialRules.NormalizePriceRule).ToArray();
        if (rules.Select(rule => (rule.ScopeKind, rule.ScopeReference, rule.UnitType)).Distinct().Count() != rules.Length)
            throw new RealEstateDevelopmentException("realestate.price_rule_ambiguous", 409);

        var financialContext = await financeBase.ResolveCalculationContextAsync(
            tenant, new LegalEntityId(legalEntityId), currency, FinancialCalculationPurpose.Sales, request.EffectiveFrom, ct)
            ?? throw new RealEstateDevelopmentException("realestate.financial_context_unavailable", 409);

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { request.DevelopmentId, code, name, currency, request.EffectiveFrom, request.EffectiveTo, rules });

        return await repository.CreatePriceListAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            request.DevelopmentId, code, name, currency, request.EffectiveFrom, request.EffectiveTo,
            rules, financialContext.RoundingPolicy.Version, ct);
    }

    public async Task<Guid> CreatePaymentPlanAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid correlationId,
        string idempotencyKey, CreatePaymentPlanRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var code = RealEstateCommercialRules.NormalizeCode(request.Code);
        var name = RealEstateCommercialRules.NormalizeName(request.DisplayName);
        var currency = RealEstateCommercialRules.NormalizeCurrency(request.CurrencyCode);
        if (request.Lines.Count is < 1 or > 200)
            throw new RealEstateDevelopmentException("realestate.payment_plan_lines_required");
        var lines = request.Lines.Select(RealEstateCommercialRules.NormalizePlanLine).OrderBy(line => line.Sequence).ToArray();
        if (lines.Select(line => line.Sequence).Distinct().Count() != lines.Length)
            throw new RealEstateDevelopmentException("realestate.payment_plan_sequence_conflict", 409);
        if (lines.Count(line => line.AllocationKind == "Residual") > 1)
            throw new RealEstateDevelopmentException("realestate.payment_plan_residual_conflict");
        if (lines.Sum(line => line.Percentage ?? 0m) > 100m)
            throw new RealEstateDevelopmentException("realestate.payment_plan_percent_exceeded");
        if (!RealEstateCommercialRules.IsPaymentPlanComplete(lines))
            throw new RealEstateDevelopmentException("realestate.payment_plan_residual_required");

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { request.DevelopmentId, code, name, currency, lines });

        return await repository.CreatePaymentPlanAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            request.DevelopmentId, code, name, currency, lines, ct);
    }

    public async Task PublishPriceListAsync(TenantId tenant, Guid legalEntityId, Guid priceListId, Guid actorId,
        Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        await repository.PublishPriceListAsync(tenant, legalEntityId, priceListId, actorId, membershipId, correlationId, ct);
    }

    public async Task PublishPaymentPlanAsync(TenantId tenant, Guid legalEntityId, Guid planId, Guid actorId,
        Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        await repository.PublishPaymentPlanAsync(tenant, legalEntityId, planId, actorId, membershipId, correlationId, ct);
    }

    public async Task<OfferPreviewResult> PreviewOfferAsync(TenantId tenant, Guid legalEntityId, OfferPreviewRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        if (request.ValidUntil < request.PriceDate) throw new RealEstateDevelopmentException("realestate.offer_validity_invalid");
        if (request.DiscountAmount < 0) throw new RealEstateDevelopmentException("realestate.discount_invalid");
        if (request.DiscountAmount > 0 && string.IsNullOrWhiteSpace(request.DiscountReason))
            throw new RealEstateDevelopmentException("realestate.discount_reason_required");
        if (request.CustomerPartyId is { } party && !await directory.IsActivePartyAsync(tenant, party, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.customer_party_unavailable", 400);

        var listCurrency = await repository.ReadPriceListCurrencyAsync(tenant, legalEntityId, request.PriceListVersionId, ct);
        var context = await financeBase.ResolveCalculationContextAsync(
            tenant, new LegalEntityId(legalEntityId), listCurrency, FinancialCalculationPurpose.Sales, request.PriceDate, ct)
            ?? throw new RealEstateDevelopmentException("realestate.financial_context_unavailable", 409);

        return await repository.PreviewOfferAsync(tenant, legalEntityId, request, context, ct);
    }

    public async Task<OfferDto> CreateOfferAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, CreateOfferRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(request);

        var replay = await repository.FindOfferReplayAsync(tenant, legalEntityId, key, hash, ct);
        if (replay is not null) return replay;

        var terms = await PreviewOfferAsync(tenant, legalEntityId, request.Terms, ct);
        if (!StringComparer.Ordinal.Equals(terms.SnapshotFingerprint, request.ExpectedSnapshotFingerprint))
            throw new RealEstateDevelopmentException("realestate.offer_preview_stale", 409);

        return await repository.CreateOfferAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash, request, terms, ct);
    }

    public async Task<OfferDto> GetOfferAsync(TenantId tenant, Guid legalEntityId, Guid offerId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetOfferAsync(tenant, legalEntityId, offerId, ct);
    }

    public async Task<PriceListPage> ListPriceListsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListPriceListsAsync(tenant, legalEntityId, developmentId, state, page, pageSize, ct);
    }

    public async Task<PriceListDto> GetPriceListAsync(TenantId tenant, Guid legalEntityId, Guid priceListId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetPriceListAsync(tenant, legalEntityId, priceListId, ct);
    }

    public async Task<PriceListVersionDto> CreatePriceListRevisionAsync(TenantId tenant, Guid legalEntityId, Guid priceListId,
        Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey, CreatePriceListRevisionRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.EffectiveTo is { } end && end < request.EffectiveFrom)
            throw new RealEstateDevelopmentException("realestate.price_validity_invalid");
        if (request.Rules.Count is < 1 or > 500)
            throw new RealEstateDevelopmentException("realestate.price_rules_required");
        var rules = request.Rules.Select(RealEstateCommercialRules.NormalizePriceRule).ToArray();
        if (rules.Select(rule => (rule.ScopeKind, rule.ScopeReference, rule.UnitType)).Distinct().Count() != rules.Length)
            throw new RealEstateDevelopmentException("realestate.price_rule_ambiguous", 409);

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { priceListId, request.EffectiveFrom, request.EffectiveTo, rules });

        return await repository.CreatePriceListRevisionAsync(
            tenant, legalEntityId, priceListId, actorId, membershipId, correlationId, key, hash,
            request.EffectiveFrom, request.EffectiveTo, rules, ct);
    }

    public async Task<PaymentPlanPage> ListPaymentPlansAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListPaymentPlansAsync(tenant, legalEntityId, developmentId, state, page, pageSize, ct);
    }

    public async Task<PaymentPlanDto> GetPaymentPlanAsync(TenantId tenant, Guid legalEntityId, Guid planId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetPaymentPlanAsync(tenant, legalEntityId, planId, ct);
    }

    public async Task<PaymentPlanVersionDto> CreatePaymentPlanRevisionAsync(TenantId tenant, Guid legalEntityId, Guid planId,
        Guid actorId, Guid membershipId, Guid correlationId, string idempotencyKey, CreatePaymentPlanRevisionRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.Lines.Count is < 1 or > 200)
            throw new RealEstateDevelopmentException("realestate.payment_plan_lines_required");
        var lines = request.Lines.Select(RealEstateCommercialRules.NormalizePlanLine).OrderBy(line => line.Sequence).ToArray();
        if (lines.Select(line => line.Sequence).Distinct().Count() != lines.Length)
            throw new RealEstateDevelopmentException("realestate.payment_plan_sequence_conflict", 409);
        if (lines.Count(line => line.AllocationKind == "Residual") > 1)
            throw new RealEstateDevelopmentException("realestate.payment_plan_residual_conflict");
        if (lines.Sum(line => line.Percentage ?? 0m) > 100m)
            throw new RealEstateDevelopmentException("realestate.payment_plan_percent_exceeded");
        if (!RealEstateCommercialRules.IsPaymentPlanComplete(lines))
            throw new RealEstateDevelopmentException("realestate.payment_plan_residual_required");

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { planId, lines });

        return await repository.CreatePaymentPlanRevisionAsync(
            tenant, legalEntityId, planId, actorId, membershipId, correlationId, key, hash, lines, ct);
    }

    public async Task<OfferPage> ListOffersAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, Guid? propertyRightId, Guid? customerPartyId, string? state, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListOffersAsync(tenant, legalEntityId, developmentId, propertyRightId, customerPartyId, state, page, pageSize, ct);
    }

    public async Task<OfferDto> ReviseOfferAsync(TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, ReviseOfferRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedRevision < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(request);

        var terms = await PreviewOfferAsync(tenant, legalEntityId, request.Terms, ct);
        if (!StringComparer.Ordinal.Equals(terms.SnapshotFingerprint, request.ExpectedSnapshotFingerprint))
            throw new RealEstateDevelopmentException("realestate.offer_preview_stale", 409);

        return await repository.ReviseOfferAsync(
            tenant, legalEntityId, offerId, actorId, membershipId, correlationId, key, hash, request, terms, ct);
    }

    public async Task<OfferDto> IssueOfferAsync(TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { offerId, action = "issue" });
        return await repository.IssueOfferAsync(tenant, legalEntityId, offerId, actorId, membershipId, correlationId, key, hash, ct);
    }

    public async Task<OfferDto> WithdrawOfferAsync(TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, WithdrawOfferRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedRevision < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { offerId, reason, request.ExpectedRevision });
        return await repository.WithdrawOfferAsync(tenant, legalEntityId, offerId, actorId, membershipId, correlationId, key, hash, reason, request.ExpectedRevision, ct);
    }

    public async Task<SaleContractDto> RecordSaleContractAsync(TenantId tenant, Guid legalEntityId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, CreateSaleContractRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var number = RealEstateCommercialRules.NormalizeCode(request.ContractNumber);
        var evidence = RealEstateCommercialRules.NormalizeReference(request.EvidenceReference, 500, "realestate.contract_evidence_required");
        var currency = RealEstateCommercialRules.NormalizeCurrency(request.CurrencyCode);
        if (request.TotalConsideration <= 0) throw new RealEstateDevelopmentException("realestate.contract_amount_invalid");
        if (request.SignedOn == default || request.SignedOn > DateOnly.FromDateTime(DateTime.UtcNow)) throw new RealEstateDevelopmentException("realestate.contract_signature_date_invalid");
        if (request.Parties.Count is < 1 or > 20 || request.Schedule.Count is < 1 or > 200)
            throw new RealEstateDevelopmentException("realestate.contract_parties_or_schedule_required");

        var parties = request.Parties.Select(RealEstateCommercialRules.NormalizeContractParty).ToArray();
        if (!parties.Any(party => party.RoleCode == "Buyer") || parties.Select(party => (party.PartyId, party.RoleCode)).Distinct().Count() != parties.Length)
            throw new RealEstateDevelopmentException("realestate.contract_buyer_roles_invalid");

        var shares = parties.Where(party => party.RoleCode is "Buyer" or "CoBuyer").Select(party => party.OwnershipShare).ToArray();
        if (shares.Any(share => share.HasValue) && (shares.Any(share => !share.HasValue) || shares.Sum(share => share ?? 0m) != 100m))
            throw new RealEstateDevelopmentException("realestate.contract_ownership_shares_invalid");

        var schedule = request.Schedule.Select(RealEstateCommercialRules.NormalizeContractSchedule).OrderBy(line => line.Sequence).ToArray();
        if (schedule.Select(line => line.Sequence).Distinct().Count() != schedule.Length
            || schedule.Any(line => line.CurrencyCode != currency)
            || schedule.Sum(line => line.Amount) != request.TotalConsideration)
            throw new RealEstateDevelopmentException("realestate.contract_schedule_total_mismatch");

        var partyIds = parties.Select(party => party.PartyId).Distinct().ToArray();
        var visibleNames = await directory.ReadVisiblePartyDisplayNamesAsync(tenant, partyIds, legalEntityId, ct);
        if (partyIds.Any(id => !visibleNames.ContainsKey(id)))
            throw new RealEstateDevelopmentException("realestate.contract_party_unavailable", 409);

        var development = await repository.GetDevelopmentAsync(tenant, legalEntityId, request.DevelopmentId, ct);
        if (!await directory.IsActivePartyAsync(tenant, development.LegalSellerPartyId, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.seller_party_unavailable", 409);

        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new
        {
            request.DevelopmentId, request.PropertyRightId, number, request.ReservationId, request.OfferId, request.OfferRevisionId,
            request.SignedOn, evidence, currency, request.TotalConsideration, parties, schedule, request.CommercialTermsReference
        });

        return await repository.RecordSaleContractAsync(
            tenant, legalEntityId, actorId, membershipId, correlationId, key, hash,
            number, evidence, currency, request, parties, schedule, visibleNames,
            development.LegalSellerPartyId, ct);
    }

    public async Task<SaleContractDto> GetSaleContractAsync(TenantId tenant, Guid legalEntityId, Guid contractId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetSaleContractAsync(tenant, legalEntityId, contractId, ct);
    }

    public async Task<InquiryPage> ListInquiriesAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, Guid? customerPartyId,
        string? state, Guid? crmLeadId, Guid? crmOpportunityId, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListInquiriesAsync(tenant, legalEntityId, developmentId, customerPartyId, state, crmLeadId, crmOpportunityId, page, pageSize, ct);
    }

    public async Task<InquiryDto> GetInquiryAsync(TenantId tenant, Guid legalEntityId, Guid inquiryId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetInquiryAsync(tenant, legalEntityId, inquiryId, ct);
    }

    public async Task<InquiryDto> QualifyInquiryAsync(TenantId tenant, Guid legalEntityId, Guid inquiryId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, QualifyInquiryRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.CustomerPartyId is { } customer && !await directory.IsActivePartyAsync(tenant, customer, legalEntityId, ct))
            throw new RealEstateDevelopmentException("realestate.customer_party_unavailable", 400);
        var notes = RealEstateCommercialRules.NormalizeOptionalReference(request.Notes, 2000);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { inquiryId, request.CustomerPartyId, notes });
        return await repository.QualifyInquiryAsync(tenant, legalEntityId, inquiryId, actorId, membershipId, correlationId, key, hash, request.CustomerPartyId, notes, ct);
    }

    public async Task<InquiryDto> CloseInquiryAsync(TenantId tenant, Guid legalEntityId, Guid inquiryId, Guid actorId, Guid membershipId,
        Guid correlationId, string idempotencyKey, CloseInquiryRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { inquiryId, reason });
        return await repository.CloseInquiryAsync(tenant, legalEntityId, inquiryId, actorId, membershipId, correlationId, key, hash, reason, ct);
    }

    public async Task<ReservationPage> ListReservationsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state,
        Guid? customerPartyId, string? depositState, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListReservationsAsync(tenant, legalEntityId, developmentId, state, customerPartyId, depositState, page, pageSize, ct);
    }

    public async Task<ReservationDetailDto> GetReservationAsync(TenantId tenant, Guid legalEntityId, Guid reservationId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetReservationAsync(tenant, legalEntityId, reservationId, ct);
    }

    public async Task<PropertyClaimResult> GetClaimAsync(TenantId tenant, Guid legalEntityId, Guid claimId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetClaimAsync(tenant, legalEntityId, claimId, ct);
    }

    public async Task<ReservationDetailDto> CancelReservationAsync(TenantId tenant, Guid legalEntityId, Guid reservationId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, ReleasePropertyClaimRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedVersion < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { reservationId, reason, request.ExpectedVersion });
        return await repository.CancelReservationAsync(tenant, legalEntityId, reservationId, actorId, membershipId, correlationId, key, hash, reason, request.ExpectedVersion, ct);
    }

    public async Task<ReservationDetailDto> DisputeReservationAsync(TenantId tenant, Guid legalEntityId, Guid reservationId, Guid actorId,
        Guid membershipId, Guid correlationId, string idempotencyKey, DisputeReservationRequest request, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        if (request.ExpectedVersion < 1) throw new RealEstateDevelopmentException("realestate.version_invalid");
        var reason = RealEstateCommercialRules.NormalizeReason(request.Reason);
        var key = RealEstateCommercialRules.NormalizeKey(idempotencyKey);
        var hash = RealEstateCommercialRules.Hash(new { reservationId, reason, request.ExpectedVersion });
        return await repository.DisputeReservationAsync(tenant, legalEntityId, reservationId, actorId, membershipId, correlationId, key, hash, reason, request.ExpectedVersion, ct);
    }

    public async Task<ExpireHoldsResult> ExpireElapsedHoldsAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, true, ct);
        return await repository.ExpireElapsedHoldsAsync(tenant, legalEntityId, actorId, membershipId, correlationId, ct);
    }

    public async Task<SaleContractPage> ListSaleContractsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state,
        string? legalEffectState, string? financeEffectState, Guid? propertyRightId, int page, int pageSize, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.ListSaleContractsAsync(tenant, legalEntityId, developmentId, state, legalEffectState, financeEffectState, propertyRightId, page, pageSize, ct);
    }

    public async Task<ContractInstallmentsDto> GetContractInstallmentsAsync(TenantId tenant, Guid legalEntityId, Guid contractId, CancellationToken ct)
    {
        await EnsureAccessAsync(tenant, legalEntityId, false, ct);
        return await repository.GetContractInstallmentsAsync(tenant, legalEntityId, contractId, ct);
    }

    private async Task EnsureAccessAsync(TenantId tenant, Guid legalEntityId, bool write, CancellationToken ct)
    {
        var decision = await lifecycle.EvaluateAccessAsync(tenant, ModuleId, legalEntityId, write, ct);
        if (!decision.Allowed) throw new RealEstateDevelopmentException("realestate.module_unavailable", 403);
    }
}
