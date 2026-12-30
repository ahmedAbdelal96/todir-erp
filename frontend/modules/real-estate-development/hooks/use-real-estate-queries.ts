import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useOutletContext } from "react-router-dom";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { isPermissionEffective } from "../../../core/runtime/effective-access.ts";
import { useOptionalLegalEntityContext } from "../../../core/runtime/runtime-provider.tsx";
import { realEstateApi } from "../services/real-estate-api.ts";
import { realEstateKeys } from "./real-estate-keys.ts";
export { realEstateKeys };
import type {
  AmendmentTerms,
  ApplyInstallmentReceipt,
  ChangePropertyReleaseRequest,
  CloseInquiryRequest,
  ConfirmHoldRequest,
  CreateHoldRequest,
  CreateInquiryRequest,
  CreateOfferRequest,
  CreatePaymentPlanRequest,
  CreatePaymentPlanRevisionRequest,
  CreatePriceListRequest,
  CreatePriceListRevisionRequest,
  CreatePropertyLocationRequest,
  CreatePropertyRightRequest,
  CreatePropertyUnitRequest,
  CreateRealEstateDevelopmentRequest,
  CreateReservationRequest,
  CreateSaleContractRequest,
  CreditHold,
  DisputeReservationRequest,
  InstrumentBatch,
  InstrumentCommand,
  IssuedObligation,
  LinkReservationDepositRequest,
  OfferPreviewRequest,
  PropertyAvailabilityQuery,
  QualifyInquiryRequest,
  RecordAmendment,
  ReleasePropertyClaimRequest,
  ReviseOfferRequest,
  RevisePropertySpecificationRequest,
  ScheduleEvent,
  VerifyPropertyAuthorityRequest,
  WithdrawOfferRequest
} from "../types.ts";

export function useRealEstateScope() {
  const outlet = useOutletContext<WorkspaceOutletContext | undefined>();
  const entity = useOptionalLegalEntityContext();
  const access = outlet?.effectiveAccess;
  const entityId = outlet?.legalEntityId ?? entity?.legalEntityId ?? "";
  const baseCurrencyCode = entity?.baseCurrencyCode ?? "EGP";
  return {
    entityId,
    baseCurrencyCode,
    access,
    can: (permission: string, allowReadOnly = true) => isPermissionEffective(access, permission, allowReadOnly)
  };
}

export function useDevelopments(entityId: string) {
  return useQuery({
    queryKey: realEstateKeys.developments(entityId),
    queryFn: ({ signal }) => realEstateApi.listDevelopments(entityId, signal),
    enabled: Boolean(entityId)
  });
}

export function useDevelopment(entityId: string, developmentId: string) {
  return useQuery({
    queryKey: realEstateKeys.development(entityId, developmentId),
    queryFn: ({ signal }) => realEstateApi.getDevelopment(entityId, developmentId, signal),
    enabled: Boolean(entityId && developmentId)
  });
}

export function useLocations(entityId: string, developmentId: string) {
  return useQuery({
    queryKey: realEstateKeys.locations(entityId, developmentId),
    queryFn: ({ signal }) => realEstateApi.listLocations(entityId, developmentId, signal),
    enabled: Boolean(entityId && developmentId)
  });
}

export function useAvailabilitySearch(entityId: string, query: PropertyAvailabilityQuery, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.availability(entityId, query),
    queryFn: ({ signal }) => realEstateApi.searchAvailability(entityId, query, signal),
    enabled: Boolean(entityId && enabled),
    refetchOnWindowFocus: true
  });
}

export function usePropertyDetail(entityId: string, unitId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.propertyDetail(entityId, unitId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getPropertyDetail(entityId, unitId!, signal),
    enabled: Boolean(entityId && unitId)
  });
}

export function usePriceLists(entityId: string, params: { developmentId?: string; state?: string; page?: number; pageSize?: number }, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.priceLists(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listPriceLists(entityId, params, signal),
    enabled: Boolean(entityId && enabled)
  });
}

export function usePriceList(entityId: string, priceListId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.priceList(entityId, priceListId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getPriceList(entityId, priceListId!, signal),
    enabled: Boolean(entityId && priceListId)
  });
}

export function usePaymentPlans(entityId: string, params: { developmentId?: string; state?: string; page?: number; pageSize?: number }, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.paymentPlans(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listPaymentPlans(entityId, params, signal),
    enabled: Boolean(entityId && enabled)
  });
}

export function usePaymentPlan(entityId: string, planId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.paymentPlan(entityId, planId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getPaymentPlan(entityId, planId!, signal),
    enabled: Boolean(entityId && planId)
  });
}

export function useOffers(entityId: string, params: { developmentId?: string; propertyRightId?: string; customerPartyId?: string; state?: string; page?: number; pageSize?: number }) {
  return useQuery({
    queryKey: realEstateKeys.offers(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listOffers(entityId, params, signal),
    enabled: Boolean(entityId)
  });
}

export function useOffer(entityId: string, offerId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.offer(entityId, offerId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getOffer(entityId, offerId!, signal),
    enabled: Boolean(entityId && offerId)
  });
}

export function useInquiries(entityId: string, params: { developmentId?: string; customerPartyId?: string; state?: string; page?: number; pageSize?: number }) {
  return useQuery({
    queryKey: realEstateKeys.inquiries(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listInquiries(entityId, params, signal),
    enabled: Boolean(entityId)
  });
}

export function useReservations(entityId: string, params: { developmentId?: string; state?: string; customerPartyId?: string; depositState?: string; page?: number; pageSize?: number }) {
  return useQuery({
    queryKey: realEstateKeys.reservations(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listReservations(entityId, params, signal),
    enabled: Boolean(entityId),
    refetchOnWindowFocus: true
  });
}

export function useReservation(entityId: string, reservationId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.reservation(entityId, reservationId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getReservation(entityId, reservationId!, signal),
    enabled: Boolean(entityId && reservationId)
  });
}

export function useContracts(entityId: string, params: { developmentId?: string; state?: string; legalEffectState?: string; financeEffectState?: string; page?: number; pageSize?: number }) {
  return useQuery({
    queryKey: realEstateKeys.contracts(entityId, params),
    queryFn: ({ signal }) => realEstateApi.listContracts(entityId, params, signal),
    enabled: Boolean(entityId)
  });
}

export function useContract(entityId: string, contractId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.contract(entityId, contractId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getContract(entityId, contractId!, signal),
    enabled: Boolean(entityId && contractId)
  });
}

export function useContractInstallments(entityId: string, contractId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.contractInstallments(entityId, contractId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getContractInstallments(entityId, contractId!, signal),
    enabled: Boolean(entityId && contractId)
  });
}

export function useRealEstateMutations(entityId: string) {
  const qc = useQueryClient();
  const invalidateAll = () => qc.invalidateQueries({ queryKey: realEstateKeys.all(entityId) });

  return {
    createDevelopment: useMutation({
      mutationFn: (vars: { body: CreateRealEstateDevelopmentRequest; key?: string }) => realEstateApi.createDevelopment(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createLocation: useMutation({
      mutationFn: (vars: { developmentId: string; body: CreatePropertyLocationRequest; key?: string }) => realEstateApi.createLocation(entityId, vars.developmentId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createPropertyUnit: useMutation({
      mutationFn: (vars: { developmentId: string; body: CreatePropertyUnitRequest; key?: string }) => realEstateApi.createPropertyUnit(entityId, vars.developmentId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    revisePropertySpecification: useMutation({
      mutationFn: (vars: { developmentId: string; unitId: string; body: RevisePropertySpecificationRequest; key?: string }) => realEstateApi.revisePropertySpecification(entityId, vars.developmentId, vars.unitId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    verifyPropertyAuthority: useMutation({
      mutationFn: (vars: { developmentId: string; unitId: string; body: VerifyPropertyAuthorityRequest; key?: string }) => realEstateApi.verifyPropertyAuthority(entityId, vars.developmentId, vars.unitId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    changePropertyRelease: useMutation({
      mutationFn: (vars: { developmentId: string; unitId: string; body: ChangePropertyReleaseRequest; key?: string }) => realEstateApi.changePropertyRelease(entityId, vars.developmentId, vars.unitId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createPropertyRight: useMutation({
      mutationFn: (vars: { body: CreatePropertyRightRequest; key?: string }) => realEstateApi.createPropertyRight(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createPriceList: useMutation({
      mutationFn: (vars: { body: CreatePriceListRequest; key?: string }) => realEstateApi.createPriceList(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createPriceListRevision: useMutation({
      mutationFn: (vars: { priceListId: string; body: CreatePriceListRevisionRequest; key?: string }) => realEstateApi.createPriceListRevision(entityId, vars.priceListId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    publishPriceList: useMutation({
      mutationFn: (vars: { priceListId: string; key?: string }) => realEstateApi.publishPriceList(entityId, vars.priceListId, vars.key),
      onSuccess: invalidateAll
    }),
    createPaymentPlan: useMutation({
      mutationFn: (vars: { body: CreatePaymentPlanRequest; key?: string }) => realEstateApi.createPaymentPlan(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createPaymentPlanRevision: useMutation({
      mutationFn: (vars: { planId: string; body: CreatePaymentPlanRevisionRequest; key?: string }) => realEstateApi.createPaymentPlanRevision(entityId, vars.planId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    publishPaymentPlan: useMutation({
      mutationFn: (vars: { planId: string; key?: string }) => realEstateApi.publishPaymentPlan(entityId, vars.planId, vars.key),
      onSuccess: invalidateAll
    }),
    previewOffer: useMutation({
      mutationFn: (body: OfferPreviewRequest) => realEstateApi.previewOffer(entityId, body)
    }),
    createOffer: useMutation({
      mutationFn: (vars: { body: CreateOfferRequest; key?: string }) => realEstateApi.createOffer(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    reviseOffer: useMutation({
      mutationFn: (vars: { offerId: string; body: ReviseOfferRequest; key?: string }) => realEstateApi.reviseOffer(entityId, vars.offerId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    issueOffer: useMutation({
      mutationFn: (vars: { offerId: string; key?: string }) => realEstateApi.issueOffer(entityId, vars.offerId, vars.key),
      onSuccess: invalidateAll
    }),
    withdrawOffer: useMutation({
      mutationFn: (vars: { offerId: string; body: WithdrawOfferRequest; key?: string }) => realEstateApi.withdrawOffer(entityId, vars.offerId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createInquiry: useMutation({
      mutationFn: (vars: { body: CreateInquiryRequest; key?: string }) => realEstateApi.createInquiry(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    qualifyInquiry: useMutation({
      mutationFn: (vars: { inquiryId: string; body: QualifyInquiryRequest; key?: string }) => realEstateApi.qualifyInquiry(entityId, vars.inquiryId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    closeInquiry: useMutation({
      mutationFn: (vars: { inquiryId: string; body: CloseInquiryRequest; key?: string }) => realEstateApi.closeInquiry(entityId, vars.inquiryId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createHold: useMutation({
      mutationFn: (vars: { body: CreateHoldRequest; key?: string }) => realEstateApi.createHold(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    confirmHold: useMutation({
      mutationFn: (vars: { claimId: string; body: ConfirmHoldRequest; key?: string }) => realEstateApi.confirmHold(entityId, vars.claimId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    expireHolds: useMutation({
      mutationFn: () => realEstateApi.expireHolds(entityId),
      onSuccess: invalidateAll
    }),
    createReservation: useMutation({
      mutationFn: (vars: { body: CreateReservationRequest; key?: string }) => realEstateApi.createReservation(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    linkReservationDeposit: useMutation({
      mutationFn: (vars: { reservationId: string; body: LinkReservationDepositRequest; key?: string }) => realEstateApi.linkReservationDeposit(entityId, vars.reservationId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    cancelReservation: useMutation({
      mutationFn: (vars: { reservationId: string; body: ReleasePropertyClaimRequest; key?: string }) => realEstateApi.cancelReservation(entityId, vars.reservationId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    disputeReservation: useMutation({
      mutationFn: (vars: { reservationId: string; body: DisputeReservationRequest; key?: string }) => realEstateApi.disputeReservation(entityId, vars.reservationId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    createContract: useMutation({
      mutationFn: (vars: { body: CreateSaleContractRequest; key?: string }) => realEstateApi.createContract(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    linkIssuedObligation: useMutation({
      mutationFn: (vars: { body: IssuedObligation; key?: string }) => realEstateApi.linkIssuedObligation(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    applyReceipt: useMutation({
      mutationFn: (vars: { body: ApplyInstallmentReceipt; key?: string }) => realEstateApi.applyReceipt(entityId, vars.body, vars.key),
      onSuccess: () => {
        invalidateAll();
        qc.invalidateQueries({ queryKey: ["payments"] });
        qc.invalidateQueries({ queryKey: ["subledger"] });
      }
    }),
    reserveCredit: useMutation({
      mutationFn: (vars: { body: CreditHold; key?: string }) => realEstateApi.reserveCredit(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    releaseCredit: useMutation({
      mutationFn: (vars: { body: CreditHold; key?: string }) => realEstateApi.releaseCredit(entityId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    recordScheduleEvent: useMutation({
      mutationFn: (vars: { contractId: string; body: ScheduleEvent; key?: string }) => realEstateApi.recordScheduleEvent(entityId, vars.contractId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    previewAmendment: useMutation({
      mutationFn: (vars: { contractId: string; body: AmendmentTerms }) => realEstateApi.previewAmendment(entityId, vars.contractId, vars.body)
    }),
    recordAmendment: useMutation({
      mutationFn: (vars: { contractId: string; body: RecordAmendment; key?: string }) => realEstateApi.recordAmendment(entityId, vars.contractId, vars.body, vars.key),
      onSuccess: invalidateAll
    }),
    registerInstrumentBatch: useMutation({
      mutationFn: (vars: { direction: "incoming" | "outgoing"; batch: InstrumentBatch }) => realEstateApi.registerInstrumentBatch(entityId, vars.direction, vars.batch),
      onSuccess: () => {
        invalidateAll();
        qc.invalidateQueries({ queryKey: ["payments"] });
      }
    }),
    recordInstrumentEvent: useMutation({
      mutationFn: (vars: { seriesId: string; body: InstrumentCommand; key?: string }) => realEstateApi.recordInstrumentEvent(entityId, vars.seriesId, vars.body, vars.key),
      onSuccess: () => {
        invalidateAll();
        qc.invalidateQueries({ queryKey: ["payments"] });
      }
    })
  };
}

export function useCollections(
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
  enabled = true
) {
  return useQuery({
    queryKey: realEstateKeys.collections(entityId, params),
    queryFn: ({ signal }) => realEstateApi.getCollections(entityId, params, signal),
    enabled: Boolean(entityId && params.agingDate && enabled)
  });
}

export function useCustomerSources(entityId: string, buyerId: string | null, params: { page?: number; pageSize?: number } = {}, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.customerSources(entityId, buyerId ?? "", params),
    queryFn: ({ signal }) => realEstateApi.getCustomerSources(entityId, buyerId!, params, signal),
    enabled: Boolean(entityId && buyerId && enabled)
  });
}

export function useIssuedObligations(entityId: string, contractId: string | null, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.issuedObligations(entityId, contractId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getIssuedObligations(entityId, contractId!, signal),
    enabled: Boolean(entityId && contractId && enabled)
  });
}

export function useCreditReservations(entityId: string, contractId: string | null, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.creditReservations(entityId, contractId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getCreditReservations(entityId, contractId!, signal),
    enabled: Boolean(entityId && contractId && enabled)
  });
}

export function useAmendments(entityId: string, contractId: string | null, page = 1, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.amendments(entityId, contractId ?? "", page),
    queryFn: ({ signal }) => realEstateApi.listAmendments(entityId, contractId!, page, signal),
    enabled: Boolean(entityId && contractId && enabled)
  });
}

export function useAmendmentReconciliation(entityId: string, contractId: string | null, reviewId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.amendmentReconciliation(entityId, contractId ?? "", reviewId ?? ""),
    queryFn: ({ signal }) => realEstateApi.reconcileAmendment(entityId, contractId!, reviewId!, signal),
    enabled: Boolean(entityId && contractId && reviewId)
  });
}

export function useAmendmentRefund(entityId: string, contractId: string | null, reviewId: string | null) {
  return useQuery({
    queryKey: realEstateKeys.amendmentRefund(entityId, contractId ?? "", reviewId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getAmendmentRefund(entityId, contractId!, reviewId!, signal),
    enabled: Boolean(entityId && contractId && reviewId)
  });
}

export function useInstrumentEvents(entityId: string, seriesId: string | null, afterVersion = 0) {
  return useQuery({
    queryKey: realEstateKeys.instrumentEvents(entityId, seriesId ?? "", afterVersion),
    queryFn: ({ signal }) => realEstateApi.getInstrumentEvents(entityId, seriesId!, afterVersion, signal),
    enabled: Boolean(entityId && seriesId)
  });
}

export function useInstrumentBankEvidence(entityId: string, seriesId: string | null, version: number | null, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.instrumentBankEvidence(entityId, seriesId ?? "", version ?? 0),
    queryFn: ({ signal }) => realEstateApi.getInstrumentBankEvidence(entityId, seriesId!, version!, signal),
    enabled: Boolean(entityId && seriesId && version && enabled),
    retry: false
  });
}

export function usePaymentRefundEligibility(entityId: string, paymentId: string | null, enabled = true) {
  return useQuery({
    queryKey: realEstateKeys.paymentRefundEligibility(entityId, paymentId ?? ""),
    queryFn: ({ signal }) => realEstateApi.getPaymentRefundEligibility(entityId, paymentId!, signal),
    enabled: Boolean(entityId && paymentId && enabled)
  });
}
