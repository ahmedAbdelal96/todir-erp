import { ApiError, generateKey, httpClient } from "../../../core/api/http-client.ts";
import type {
  AcquirePropertyClaimRequest,
  AmendmentPreview,
  AmendmentReconciliation,
  AmendmentRecord,
  AmendmentTerms,
  ApplyInstallmentReceipt,
  ChangePropertyReleaseRequest,
  CloseInquiryRequest,
  CollectionPosition,
  CollectionStatement,
  ConfirmHoldRequest,
  ContractInstallmentsDto,
  CreateHoldRequest,
  CreateInquiryRequest,
  CreateOfferRequest,
  CreatePaymentPlanRequest,
  CreatePaymentPlanRevisionRequest,
  CreatePriceListRequest,
  CreatePriceListRevisionRequest,
  CreatePropertyLocationRequest,
  CreatePropertyRightRequest,
  CreatePropertyRightResult,
  CreatePropertyUnitRequest,
  CreateRealEstateDevelopmentRequest,
  CreateReservationRequest,
  CreateSaleContractRequest,
  CreditHold,
  CreditHoldStatus,
  CrmLeadLookupItem,
  CrmOpportunityLookupItem,
  CustomerCollectionSources,
  InstrumentBatch,
  InstrumentBatchResult,
  InstrumentCommand,
  InstrumentEvent,
  InstrumentEvidenceReconciliation,
  IssuedObligation,
  PaymentRefundEligibilityView,
  RecordAmendment,
  RefundPosition,
  ScheduleEvent,
  SubledgerApplicationResult,
  DisputeReservationRequest,
  ExpireHoldsResult,
  InquiryDto,
  InquiryPage,
  LinkReservationDepositRequest,
  OfferDto,
  OfferPage,
  OfferPreviewRequest,
  OfferPreviewResult,
  PaymentPlanDto,
  PaymentPlanPage,
  PaymentPlanVersionDto,
  PriceListDto,
  PriceListPage,
  PriceListVersionDto,
  PropertyAvailabilityPage,
  PropertyAvailabilityQuery,
  PropertyClaimResult,
  PropertyDetailDto,
  PropertyLocationDto,
  PropertyRightDetailDto,
  PropertyUnitDto,
  PropertyUnitRevisionDto,
  QualifyInquiryRequest,
  RealEstateDevelopmentDto,
  ReleasePropertyClaimRequest,
  ReservationDetailDto,
  ReservationPage,
  ReviseOfferRequest,
  RevisePropertySpecificationRequest,
  SaleContractDto,
  SaleContractPage,
  VerifyPropertyAuthorityRequest,
  WithdrawOfferRequest
} from "../types.ts";

function base(entityId: string): string {
  return "/api/v1/real-estate-development/legal-entities/" + encodeURIComponent(entityId);
}

function queryString(values: Record<string, string | number | undefined | null>): string {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== null && value !== "") {
      query.set(key, String(value));
    }
  }
  const text = query.toString();
  return text ? "?" + text : "";
}

function postCommand(idempotencyKey?: string) {
  const key = idempotencyKey ?? generateKey();
  return {
    method: "POST",
    idempotencyKey: key,
    headers: { "Idempotency-Key": key }
  } as const;
}

export function extractRealEstateErrorCode(error: unknown): string | null {
  if (error instanceof ApiError) {
    const code = error.problemDetails?.code;
    if (typeof code === "string" && code.length > 0) return code;
    const title = error.problemDetails?.title;
    if (typeof title === "string" && title.startsWith("realestate.")) return title;
  }
  return null;
}

export const realEstateApi = {
  // Developments (R01)
  listDevelopments(entityId: string, signal?: AbortSignal): Promise<readonly RealEstateDevelopmentDto[]> {
    return httpClient(base(entityId) + "/developments", { ...(signal ? { signal } : {}) });
  },
  getDevelopment(entityId: string, developmentId: string, signal?: AbortSignal): Promise<RealEstateDevelopmentDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId), { ...(signal ? { signal } : {}) });
  },
  createDevelopment(entityId: string, body: CreateRealEstateDevelopmentRequest, key?: string): Promise<RealEstateDevelopmentDto> {
    return httpClient(base(entityId) + "/developments", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Locations & Units (R01)
  listLocations(entityId: string, developmentId: string, signal?: AbortSignal): Promise<readonly PropertyLocationDto[]> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/locations", { ...(signal ? { signal } : {}) });
  },
  createLocation(entityId: string, developmentId: string, body: CreatePropertyLocationRequest, key?: string): Promise<PropertyLocationDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/locations", { ...postCommand(key), body: JSON.stringify(body) });
  },
  createPropertyUnit(entityId: string, developmentId: string, body: CreatePropertyUnitRequest, key?: string): Promise<PropertyUnitDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties", { ...postCommand(key), body: JSON.stringify(body) });
  },
  getPropertyDetail(entityId: string, unitId: string, signal?: AbortSignal): Promise<PropertyDetailDto> {
    return httpClient(base(entityId) + "/properties/" + encodeURIComponent(unitId), { ...(signal ? { signal } : {}) });
  },
  listPropertyRevisions(entityId: string, developmentId: string, unitId: string, signal?: AbortSignal): Promise<readonly PropertyUnitRevisionDto[]> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties/" + encodeURIComponent(unitId) + "/revisions", { ...(signal ? { signal } : {}) });
  },
  revisePropertySpecification(entityId: string, developmentId: string, unitId: string, body: RevisePropertySpecificationRequest, key?: string): Promise<PropertyUnitDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties/" + encodeURIComponent(unitId) + "/revisions", { ...postCommand(key), body: JSON.stringify(body) });
  },
  verifyPropertyAuthority(entityId: string, developmentId: string, unitId: string, body: VerifyPropertyAuthorityRequest, key?: string): Promise<PropertyUnitDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties/" + encodeURIComponent(unitId) + "/verify-authority", { ...postCommand(key), body: JSON.stringify(body) });
  },
  changePropertyRelease(entityId: string, developmentId: string, unitId: string, body: ChangePropertyReleaseRequest, key?: string): Promise<PropertyUnitDto> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties/" + encodeURIComponent(unitId) + "/release", { ...postCommand(key), body: JSON.stringify(body) });
  },
  listPropertyRights(entityId: string, developmentId: string, unitId: string, signal?: AbortSignal): Promise<readonly PropertyRightDetailDto[]> {
    return httpClient(base(entityId) + "/developments/" + encodeURIComponent(developmentId) + "/properties/" + encodeURIComponent(unitId) + "/rights", { ...(signal ? { signal } : {}) });
  },
  createPropertyRight(entityId: string, body: CreatePropertyRightRequest, key?: string): Promise<CreatePropertyRightResult> {
    return httpClient(base(entityId) + "/property-rights", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Availability (T02)
  searchAvailability(entityId: string, query: PropertyAvailabilityQuery, signal?: AbortSignal): Promise<PropertyAvailabilityPage> {
    return httpClient(base(entityId) + "/properties/availability" + queryString({ ...query }), { ...(signal ? { signal } : {}) });
  },

  // Pricing & Payment Plans (R02)
  listPriceLists(entityId: string, params: { developmentId?: string; state?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<PriceListPage> {
    return httpClient(base(entityId) + "/price-lists" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getPriceList(entityId: string, priceListId: string, signal?: AbortSignal): Promise<PriceListDto> {
    return httpClient(base(entityId) + "/price-lists/" + encodeURIComponent(priceListId), { ...(signal ? { signal } : {}) });
  },
  createPriceList(entityId: string, body: CreatePriceListRequest, key?: string): Promise<{ id: string; state: string }> {
    return httpClient(base(entityId) + "/price-lists", { ...postCommand(key), body: JSON.stringify(body) });
  },
  createPriceListRevision(entityId: string, priceListId: string, body: CreatePriceListRevisionRequest, key?: string): Promise<PriceListVersionDto> {
    return httpClient(base(entityId) + "/price-lists/" + encodeURIComponent(priceListId) + "/revisions", { ...postCommand(key), body: JSON.stringify(body) });
  },
  publishPriceList(entityId: string, priceListId: string, key?: string): Promise<{ id: string; state: string }> {
    return httpClient(base(entityId) + "/price-lists/" + encodeURIComponent(priceListId) + "/publish", { ...postCommand(key), body: JSON.stringify({}) });
  },

  listPaymentPlans(entityId: string, params: { developmentId?: string; state?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<PaymentPlanPage> {
    return httpClient(base(entityId) + "/payment-plan-templates" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getPaymentPlan(entityId: string, planId: string, signal?: AbortSignal): Promise<PaymentPlanDto> {
    return httpClient(base(entityId) + "/payment-plan-templates/" + encodeURIComponent(planId), { ...(signal ? { signal } : {}) });
  },
  createPaymentPlan(entityId: string, body: CreatePaymentPlanRequest, key?: string): Promise<{ id: string; state: string }> {
    return httpClient(base(entityId) + "/payment-plan-templates", { ...postCommand(key), body: JSON.stringify(body) });
  },
  createPaymentPlanRevision(entityId: string, planId: string, body: CreatePaymentPlanRevisionRequest, key?: string): Promise<PaymentPlanVersionDto> {
    return httpClient(base(entityId) + "/payment-plan-templates/" + encodeURIComponent(planId) + "/revisions", { ...postCommand(key), body: JSON.stringify(body) });
  },
  publishPaymentPlan(entityId: string, planId: string, key?: string): Promise<{ id: string; state: string }> {
    return httpClient(base(entityId) + "/payment-plan-templates/" + encodeURIComponent(planId) + "/publish", { ...postCommand(key), body: JSON.stringify({}) });
  },

  // Offers (R02)
  previewOffer(entityId: string, body: OfferPreviewRequest): Promise<OfferPreviewResult> {
    return httpClient(base(entityId) + "/offers/preview", { method: "POST", body: JSON.stringify(body) });
  },
  listOffers(entityId: string, params: { developmentId?: string; propertyRightId?: string; customerPartyId?: string; state?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<OfferPage> {
    return httpClient(base(entityId) + "/offers" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getOffer(entityId: string, offerId: string, signal?: AbortSignal): Promise<OfferDto> {
    return httpClient(base(entityId) + "/offers/" + encodeURIComponent(offerId), { ...(signal ? { signal } : {}) });
  },
  createOffer(entityId: string, body: CreateOfferRequest, key?: string): Promise<OfferDto> {
    return httpClient(base(entityId) + "/offers", { ...postCommand(key), body: JSON.stringify(body) });
  },
  reviseOffer(entityId: string, offerId: string, body: ReviseOfferRequest, key?: string): Promise<OfferDto> {
    return httpClient(base(entityId) + "/offers/" + encodeURIComponent(offerId) + "/revisions", { ...postCommand(key), body: JSON.stringify(body) });
  },
  issueOffer(entityId: string, offerId: string, key?: string): Promise<OfferDto> {
    return httpClient(base(entityId) + "/offers/" + encodeURIComponent(offerId) + "/issue", { ...postCommand(key), body: JSON.stringify({}) });
  },
  withdrawOffer(entityId: string, offerId: string, body: WithdrawOfferRequest, key?: string): Promise<OfferDto> {
    return httpClient(base(entityId) + "/offers/" + encodeURIComponent(offerId) + "/withdraw", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Inquiries (R03)
  listInquiries(entityId: string, params: { developmentId?: string; customerPartyId?: string; state?: string; crmLeadId?: string; crmOpportunityId?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<InquiryPage> {
    return httpClient(base(entityId) + "/interests" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getInquiry(entityId: string, inquiryId: string, signal?: AbortSignal): Promise<InquiryDto> {
    return httpClient(base(entityId) + "/interests/" + encodeURIComponent(inquiryId), { ...(signal ? { signal } : {}) });
  },
  createInquiry(entityId: string, body: CreateInquiryRequest, key?: string): Promise<InquiryDto> {
    return httpClient(base(entityId) + "/interests", { ...postCommand(key), body: JSON.stringify(body) });
  },
  qualifyInquiry(entityId: string, inquiryId: string, body: QualifyInquiryRequest, key?: string): Promise<InquiryDto> {
    return httpClient(base(entityId) + "/interests/" + encodeURIComponent(inquiryId) + "/qualify", { ...postCommand(key), body: JSON.stringify(body) });
  },
  closeInquiry(entityId: string, inquiryId: string, body: CloseInquiryRequest, key?: string): Promise<InquiryDto> {
    return httpClient(base(entityId) + "/interests/" + encodeURIComponent(inquiryId) + "/close", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Holds, Reservations & Claims (R03)
  listReservations(entityId: string, params: { developmentId?: string; state?: string; customerPartyId?: string; depositState?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<ReservationPage> {
    return httpClient(base(entityId) + "/reservations" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getReservation(entityId: string, reservationId: string, signal?: AbortSignal): Promise<ReservationDetailDto> {
    return httpClient(base(entityId) + "/reservations/" + encodeURIComponent(reservationId), { ...(signal ? { signal } : {}) });
  },
  getHold(entityId: string, claimId: string, signal?: AbortSignal): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/holds/" + encodeURIComponent(claimId), { ...(signal ? { signal } : {}) });
  },
  createHold(entityId: string, body: CreateHoldRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/holds", { ...postCommand(key), body: JSON.stringify(body) });
  },
  confirmHold(entityId: string, claimId: string, body: ConfirmHoldRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/holds/" + encodeURIComponent(claimId) + "/confirm", { ...postCommand(key), body: JSON.stringify(body) });
  },
  expireHolds(entityId: string): Promise<ExpireHoldsResult> {
    return httpClient(base(entityId) + "/holds/expire", { method: "POST", body: JSON.stringify({}) });
  },
  createReservation(entityId: string, body: CreateReservationRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/reservations", { ...postCommand(key), body: JSON.stringify(body) });
  },
  linkReservationDeposit(entityId: string, reservationId: string, body: LinkReservationDepositRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/reservations/" + encodeURIComponent(reservationId) + "/deposit", { ...postCommand(key), body: JSON.stringify(body) });
  },
  cancelReservation(entityId: string, reservationId: string, body: ReleasePropertyClaimRequest, key?: string): Promise<ReservationDetailDto> {
    return httpClient(base(entityId) + "/reservations/" + encodeURIComponent(reservationId) + "/cancel", { ...postCommand(key), body: JSON.stringify(body) });
  },
  disputeReservation(entityId: string, reservationId: string, body: DisputeReservationRequest, key?: string): Promise<ReservationDetailDto> {
    return httpClient(base(entityId) + "/reservations/" + encodeURIComponent(reservationId) + "/dispute", { ...postCommand(key), body: JSON.stringify(body) });
  },
  acquireClaim(entityId: string, body: AcquirePropertyClaimRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/claims", { ...postCommand(key), body: JSON.stringify(body) });
  },
  releaseClaim(entityId: string, claimId: string, body: ReleasePropertyClaimRequest, key?: string): Promise<PropertyClaimResult> {
    return httpClient(base(entityId) + "/claims/" + encodeURIComponent(claimId) + "/release", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Sales Contracts (R04)
  listContracts(entityId: string, params: { developmentId?: string; state?: string; legalEffectState?: string; financeEffectState?: string; propertyRightId?: string; page?: number; pageSize?: number }, signal?: AbortSignal): Promise<SaleContractPage> {
    return httpClient(base(entityId) + "/contracts" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getContract(entityId: string, contractId: string, signal?: AbortSignal): Promise<SaleContractDto> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId), { ...(signal ? { signal } : {}) });
  },
  getContractInstallments(entityId: string, contractId: string, signal?: AbortSignal): Promise<ContractInstallmentsDto> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/installments", { ...(signal ? { signal } : {}) });
  },
  createContract(entityId: string, body: CreateSaleContractRequest, key?: string): Promise<SaleContractDto> {
    return httpClient(base(entityId) + "/contracts", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // Owner Lookups (CRM)
  listCrmLeads(entityId: string, signal?: AbortSignal): Promise<{ items: readonly CrmLeadLookupItem[] }> {
    return httpClient("/api/v1/crm/legal-entities/" + encodeURIComponent(entityId) + "/leads?page=1&pageSize=50", { ...(signal ? { signal } : {}) });
  },
  listCrmOpportunities(entityId: string, signal?: AbortSignal): Promise<{ items: readonly CrmOpportunityLookupItem[] }> {
    return httpClient("/api/v1/crm/legal-entities/" + encodeURIComponent(entityId) + "/opportunities?page=1&pageSize=50", { ...(signal ? { signal } : {}) });
  },

  // --- R05–R06 Collections, Credit Holds & Schedule Events ---
  getCollections(
    entityId: string,
    params: {
      agingDate: string;
      contractId?: string;
      buyerId?: string;
      propertyRightId?: string;
      search?: string;
      component?: string;
      dueFrom?: string;
      dueTo?: string;
      maturity?: string;
      page?: number;
      pageSize?: number;
    },
    signal?: AbortSignal
  ): Promise<CollectionStatement> {
    return httpClient(base(entityId) + "/collections" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getCustomerSources(entityId: string, buyerId: string, params: { page?: number; pageSize?: number } = {}, signal?: AbortSignal): Promise<CustomerCollectionSources> {
    return httpClient(base(entityId) + "/collections/customers/" + encodeURIComponent(buyerId) + "/sources" + queryString(params), { ...(signal ? { signal } : {}) });
  },
  getIssuedObligations(entityId: string, contractId: string, signal?: AbortSignal): Promise<readonly CollectionPosition[]> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/issued-obligations", { ...(signal ? { signal } : {}) });
  },
  linkIssuedObligation(entityId: string, body: IssuedObligation, key?: string): Promise<IssuedObligation> {
    return httpClient(base(entityId) + "/issued-obligations", { ...postCommand(key), body: JSON.stringify(body) });
  },
  applyReceipt(entityId: string, body: ApplyInstallmentReceipt, key?: string): Promise<SubledgerApplicationResult> {
    return httpClient(base(entityId) + "/receipt-applications", { ...postCommand(key), body: JSON.stringify(body) });
  },
  getCreditReservations(entityId: string, contractId: string, signal?: AbortSignal): Promise<readonly CreditHoldStatus[]> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/credit-reservations", { ...(signal ? { signal } : {}) });
  },
  reserveCredit(entityId: string, body: CreditHold, key?: string): Promise<CreditHoldStatus> {
    return httpClient(base(entityId) + "/credit-reservations/reserve", { ...postCommand(key), body: JSON.stringify(body) });
  },
  releaseCredit(entityId: string, body: CreditHold, key?: string): Promise<CreditHoldStatus> {
    return httpClient(base(entityId) + "/credit-reservations/release", { ...postCommand(key), body: JSON.stringify(body) });
  },
  recordScheduleEvent(entityId: string, contractId: string, body: ScheduleEvent, key?: string): Promise<ScheduleEvent> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/schedule-events", { ...postCommand(key), body: JSON.stringify(body) });
  },

  // --- R06 Amendments (Reschedule, Early Settlement, Assignment, Swap, Cancellation/Refund) ---
  previewAmendment(entityId: string, contractId: string, body: AmendmentTerms): Promise<AmendmentPreview> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/amendments/preview", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
  },
  recordAmendment(entityId: string, contractId: string, body: RecordAmendment, key?: string): Promise<AmendmentRecord> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/amendments", { ...postCommand(key), body: JSON.stringify(body) });
  },
  listAmendments(entityId: string, contractId: string, page = 1, signal?: AbortSignal): Promise<readonly AmendmentRecord[]> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/amendments" + queryString({ page }), { ...(signal ? { signal } : {}) });
  },
  reconcileAmendment(entityId: string, contractId: string, reviewId: string, signal?: AbortSignal): Promise<AmendmentReconciliation> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/amendments/" + encodeURIComponent(reviewId), { ...(signal ? { signal } : {}) });
  },
  getAmendmentRefund(entityId: string, contractId: string, reviewId: string, signal?: AbortSignal): Promise<RefundPosition> {
    return httpClient(base(entityId) + "/contracts/" + encodeURIComponent(contractId) + "/amendments/" + encodeURIComponent(reviewId) + "/refund", { ...(signal ? { signal } : {}) });
  },

  // --- R05 Payments Instruments & Refund Eligibility ---
  registerInstrumentBatch(entityId: string, direction: "incoming" | "outgoing", batch: InstrumentBatch): Promise<InstrumentBatchResult> {
    return httpClient("/api/v1/payments/legal-entities/" + encodeURIComponent(entityId) + "/instruments/batches/" + direction, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(batch)
    });
  },
  getInstrumentEvents(entityId: string, seriesId: string, afterVersion = 0, signal?: AbortSignal): Promise<readonly InstrumentEvent[]> {
    return httpClient("/api/v1/payments/legal-entities/" + encodeURIComponent(entityId) + "/instruments/" + encodeURIComponent(seriesId) + "/events" + queryString({ afterVersion }), { ...(signal ? { signal } : {}) });
  },
  recordInstrumentEvent(entityId: string, seriesId: string, body: InstrumentCommand, key?: string): Promise<InstrumentEvent> {
    return httpClient("/api/v1/payments/legal-entities/" + encodeURIComponent(entityId) + "/instruments/" + encodeURIComponent(seriesId) + "/events", { ...postCommand(key), body: JSON.stringify(body) });
  },
  getInstrumentBankEvidence(entityId: string, seriesId: string, version: number, signal?: AbortSignal): Promise<InstrumentEvidenceReconciliation> {
    return httpClient("/api/v1/payments/legal-entities/" + encodeURIComponent(entityId) + "/instruments/" + encodeURIComponent(seriesId) + "/events/" + version + "/bank-evidence", { ...(signal ? { signal } : {}) });
  },
  getPaymentRefundEligibility(entityId: string, paymentId: string, signal?: AbortSignal): Promise<PaymentRefundEligibilityView> {
    return httpClient("/api/v1/payments/legal-entities/" + encodeURIComponent(entityId) + "/" + encodeURIComponent(paymentId) + "/refund-eligibility", { ...(signal ? { signal } : {}) });
  }
};
