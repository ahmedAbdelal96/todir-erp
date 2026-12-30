import type { PropertyAvailabilityQuery } from "../types.ts";

export function normalizeRevisionReasonKey(reason: string): string {
  return reason.trim().toLowerCase().replace(/[^a-z0-9]/g, "");
}

export function realEstateErrorKey(code: string): string {
  return `errors.${code}`;
}

export const realEstateKeys = {
  all: (entityId: string) => ["real-estate-development", entityId] as const,
  developments: (entityId: string) => ["real-estate-development", entityId, "developments"] as const,
  development: (entityId: string, developmentId: string) => ["real-estate-development", entityId, "developments", developmentId] as const,
  locations: (entityId: string, developmentId: string) => ["real-estate-development", entityId, "locations", developmentId] as const,
  availability: (entityId: string, query: PropertyAvailabilityQuery) => ["real-estate-development", entityId, "availability", query] as const,
  propertyDetail: (entityId: string, unitId: string) => ["real-estate-development", entityId, "property", unitId] as const,
  priceLists: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "price-lists", params] as const,
  priceList: (entityId: string, priceListId: string) => ["real-estate-development", entityId, "price-list", priceListId] as const,
  paymentPlans: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "payment-plans", params] as const,
  paymentPlan: (entityId: string, planId: string) => ["real-estate-development", entityId, "payment-plan", planId] as const,
  offers: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "offers", params] as const,
  offer: (entityId: string, offerId: string) => ["real-estate-development", entityId, "offer", offerId] as const,
  inquiries: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "inquiries", params] as const,
  reservations: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "reservations", params] as const,
  reservation: (entityId: string, reservationId: string) => ["real-estate-development", entityId, "reservation", reservationId] as const,
  contracts: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "contracts", params] as const,
  contract: (entityId: string, contractId: string) => ["real-estate-development", entityId, "contract", contractId] as const,
  contractInstallments: (entityId: string, contractId: string) => ["real-estate-development", entityId, "contract-installments", contractId] as const,
  collections: (entityId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "collections", params] as const,
  customerSources: (entityId: string, buyerId: string, params: Record<string, unknown>) => ["real-estate-development", entityId, "customer-sources", buyerId, params] as const,
  issuedObligations: (entityId: string, contractId: string) => ["real-estate-development", entityId, "issued-obligations", contractId] as const,
  creditReservations: (entityId: string, contractId: string) => ["real-estate-development", entityId, "credit-reservations", contractId] as const,
  amendments: (entityId: string, contractId: string, page: number) => ["real-estate-development", entityId, "amendments", contractId, page] as const,
  amendmentReconciliation: (entityId: string, contractId: string, reviewId: string) => ["real-estate-development", entityId, "amendment-reconcile", contractId, reviewId] as const,
  amendmentRefund: (entityId: string, contractId: string, reviewId: string) => ["real-estate-development", entityId, "amendment-refund", contractId, reviewId] as const,
  instrumentEvents: (entityId: string, seriesId: string, afterVersion: number) => ["real-estate-development", entityId, "instrument-events", seriesId, afterVersion] as const,
  instrumentBankEvidence: (entityId: string, seriesId: string, version: number) => ["real-estate-development", entityId, "instrument-bank-evidence", seriesId, version] as const,
  paymentRefundEligibility: (entityId: string, paymentId: string) => ["real-estate-development", entityId, "payment-refund-eligibility", paymentId] as const
};
