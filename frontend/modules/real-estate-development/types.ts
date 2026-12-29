export type UnitType = "Apartment" | "Villa" | "Commercial" | "Plot" | "Building" | "LandParcel" | "Other";
export type PropertyPurpose = "Residential" | "Commercial" | "MixedUse" | "Parking" | "Storage" | "Land" | "Other";
export type LocationKind = "Parcel" | "Phase" | "Building" | "Floor" | "Zone";
export type ReleaseState = "Unreleased" | "Released" | "Withdrawn" | "Blocked";
export type AvailabilityStatus = "Unreleased" | "Available" | "Held" | "Reserved" | "Contracted" | "Disputed" | "Withdrawn" | "Blocked";
export type AuthorityState = "Unverified" | "EvidenceRecorded" | "Verified" | "Rejected";
export type RightKind = "Unit" | "Building" | "Parking" | "Storage" | "Bundled" | "ExclusiveUse";
export type PriceRuleScopeKind = "Development" | "UnitType" | "Location" | "Unit";
export type AllocationKind = "Percentage" | "FixedAmount" | "Residual";
export type DueDateBasis = "FixedDate" | "ContractDate" | "Handover" | "CustomEvent";
export type ContractPartyRoleCode = "Buyer" | "CoBuyer" | "Representative" | "Beneficiary" | "Payer";
export type LiabilityBasis = "Unspecified" | "Individual" | "Joint" | "Several" | "JointAndSeveral" | "Other";

export interface RealEstateDevelopmentDto {
  id: string;
  legalEntityId: string;
  projectId: string;
  legalSellerPartyId: string;
  developmentCode: string;
  displayName: string;
  jurisdictionCode: string;
  authorityState: AuthorityState | string;
  state: string;
  version: number;
}

export interface CreateRealEstateDevelopmentRequest {
  projectId: string;
  legalSellerPartyId: string;
  developmentCode: string;
  displayName: string;
  jurisdictionCode: string;
  sellerAuthorityReference?: string | null;
  authorityEvidenceReference?: string | null;
}

export interface PropertyLocationDto {
  id: string;
  developmentId: string;
  parentLocationId: string | null;
  locationKind: LocationKind | string;
  locationCode: string;
  displayName: string;
  sortOrder: number;
  version: number;
}

export interface CreatePropertyLocationRequest {
  developmentId: string;
  parentLocationId?: string | null;
  locationKind: LocationKind | string;
  locationCode: string;
  displayName: string;
}

export interface PropertyUnitDto {
  id: string;
  developmentId: string;
  unitCode: string;
  unitType: UnitType | string;
  purpose: PropertyPurpose | string;
  plannedArea: number | null;
  measuredArea: number | null;
  areaUnitCode: string | null;
  measurementBasis: string | null;
  expectedDeliveryDate: string | null;
  releaseState: ReleaseState | string;
  operationalState: string;
  version: number;
  propertyRightId: string;
  availabilityStatus: AvailabilityStatus | string;
  rightKind: RightKind | string;
  rightCode: string;
  locationId: string | null;
}

export interface CreatePropertyUnitRequest {
  unitCode: string;
  unitType: UnitType | string;
  purpose: PropertyPurpose | string;
  locationId?: string | null;
  plannedArea?: number | null;
  measuredArea?: number | null;
  areaUnitCode?: string | null;
  measurementBasis?: string | null;
  expectedDeliveryDate?: string | null;
  propertyIdentityEvidenceReference: string;
}

export interface PropertyUnitRevisionDto {
  id: string;
  revision: number;
  specificationReference: string | null;
  plannedArea: number | null;
  measuredArea: number | null;
  measurementBasis: string | null;
  expectedDeliveryDate: string | null;
  reason: string;
  createdAt: string;
}

export interface RevisePropertySpecificationRequest {
  plannedArea?: number | null;
  measuredArea?: number | null;
  areaUnitCode?: string | null;
  measurementBasis?: string | null;
  expectedDeliveryDate?: string | null;
  specificationReference: string;
  reason: string;
  expectedVersion: number;
}

export interface PropertyRightDetailDto {
  propertyRightId: string;
  unitId: string;
  rightCode: string;
  rightKind: RightKind | string;
  isExclusive: boolean;
  isIndependenceVerified: boolean;
  active: boolean;
  availabilityStatus: AvailabilityStatus | string;
  conflictAtomIds: readonly string[];
}

export interface PropertyDetailDto {
  unit: PropertyUnitDto;
  locationPath: readonly PropertyLocationDto[];
  revisions: readonly PropertyUnitRevisionDto[];
  rights: readonly PropertyRightDetailDto[];
}

export interface PropertyAvailabilityQuery {
  developmentId?: string;
  projectId?: string;
  unitType?: string;
  releaseState?: string;
  availabilityStatus?: string;
  locationId?: string;
  minArea?: number;
  maxArea?: number;
  search?: string;
  sortBy?: "unitCode" | "area" | "deliveryDate";
  sortDir?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface PropertyAvailabilityPage {
  items: readonly PropertyUnitDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface VerifyPropertyAuthorityRequest {
  authorityReference: string;
  evidenceReference: string;
  reason: string;
  expectedVersion: number;
}

export interface ChangePropertyReleaseRequest {
  targetState: "Released" | "Withdrawn" | "Blocked";
  authorityReference: string;
  evidenceReference: string;
  reason: string;
  expectedVersion: number;
}

export interface CreatePropertyRightRequest {
  developmentId: string;
  unitId: string;
  rightCode: string;
  rightKind: RightKind | string;
  isExclusive: boolean;
  independenceVerified: boolean;
  authorityReference: string;
  evidenceReference: string;
  conflictAtomIds: readonly string[];
}

export interface CreatePropertyRightResult {
  propertyRightId: string;
  rightCode: string;
  atomCount: number;
  version: number;
}

export interface PriceRuleInput {
  scopeKind: PriceRuleScopeKind | string;
  scopeReference?: string | null;
  unitType?: string | null;
  fixedPrice?: number | null;
  areaRate?: number | null;
  areaBasis?: string | null;
  includedPremium: number;
}

export interface CreatePriceListRequest {
  developmentId: string;
  code: string;
  displayName: string;
  currencyCode: string;
  effectiveFrom: string;
  effectiveTo?: string | null;
  rules: readonly PriceRuleInput[];
}

export interface CreatePriceListRevisionRequest {
  effectiveFrom: string;
  effectiveTo?: string | null;
  rules: readonly PriceRuleInput[];
}

export interface PriceListVersionDto {
  id: string;
  revision: number;
  effectiveFrom: string;
  effectiveTo: string | null;
  versionState: string;
  rules: readonly PriceRuleInput[];
}

export interface PriceListSummaryDto {
  id: string;
  developmentId: string;
  code: string;
  displayName: string;
  currencyCode: string;
  state: string;
  version: number;
  currentVersionId: string;
  currentRevision: number;
  effectiveFrom: string;
  effectiveTo: string | null;
}

export interface PriceListDto extends PriceListSummaryDto {
  versions: readonly PriceListVersionDto[];
}

export interface PriceListPage {
  items: readonly PriceListSummaryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface PaymentPlanLineInput {
  sequence: number;
  allocationKind: AllocationKind | string;
  amount?: number | null;
  percentage?: number | null;
  dueDateBasis: DueDateBasis | string;
  dueDate?: string | null;
  daysAfterBasis?: number | null;
  componentCode: string;
}

export interface CreatePaymentPlanRequest {
  developmentId: string;
  code: string;
  displayName: string;
  currencyCode: string;
  lines: readonly PaymentPlanLineInput[];
}

export interface CreatePaymentPlanRevisionRequest {
  lines: readonly PaymentPlanLineInput[];
}

export interface PaymentPlanVersionDto {
  id: string;
  revision: number;
  versionState: string;
  lines: readonly PaymentPlanLineInput[];
}

export interface PaymentPlanSummaryDto {
  id: string;
  developmentId: string;
  code: string;
  displayName: string;
  currencyCode: string;
  state: string;
  version: number;
  currentVersionId: string;
  currentRevision: number;
}

export interface PaymentPlanDto extends PaymentPlanSummaryDto {
  versions: readonly PaymentPlanVersionDto[];
}

export interface PaymentPlanPage {
  items: readonly PaymentPlanSummaryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface OfferPreviewRequest {
  propertyRightId: string;
  priceListVersionId: string;
  paymentPlanVersionId: string;
  customerPartyId?: string | null;
  priceDate: string;
  validUntil: string;
  discountAmount: number;
  discountReason?: string | null;
}

export interface OfferScheduleLine {
  sequence: number;
  componentCode: string;
  allocationKind: AllocationKind | string;
  amount: number;
  currencyCode: string;
  dueDate: string | null;
  dueDateBasis: DueDateBasis | string;
}

export interface OfferPreviewResult {
  propertyRightId: string;
  propertyUnitId: string;
  unitCode: string;
  priceListVersionId: string;
  paymentPlanVersionId: string;
  basePrice: number;
  discountAmount: number;
  negotiatedPrice: number;
  currencyCode: string;
  priceDate: string;
  validUntil: string;
  schedule: readonly OfferScheduleLine[];
  snapshotFingerprint: string;
  propertyVersion: number;
  priceListRevision: number;
  paymentPlanRevision: number;
}

export interface CreateOfferRequest {
  terms: OfferPreviewRequest;
  expectedSnapshotFingerprint: string;
}

export interface ReviseOfferRequest {
  terms: OfferPreviewRequest;
  expectedSnapshotFingerprint: string;
  expectedRevision: number;
}

export interface WithdrawOfferRequest {
  reason: string;
  expectedRevision: number;
}

export interface OfferDto {
  id: string;
  revision: number;
  state: string;
  terms: OfferPreviewResult;
  createdAt: string;
}

export interface OfferSummaryDto {
  id: string;
  developmentId: string;
  propertyRightId: string;
  customerPartyId: string | null;
  currentRevision: number;
  state: string;
  validUntil: string | null;
  currencyCode: string;
  negotiatedPrice: number;
  createdAt: string;
}

export interface OfferPage {
  items: readonly OfferSummaryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface CreateInquiryRequest {
  developmentId: string;
  customerPartyId?: string | null;
  channelCode: string;
  sourceReference?: string | null;
  notes?: string | null;
  crmLeadId?: string | null;
  crmOpportunityId?: string | null;
}

export interface InquiryDto {
  id: string;
  developmentId: string;
  customerPartyId: string | null;
  channelCode: string;
  state: string;
  sourceReference: string | null;
  createdAt: string;
  crmLeadId?: string | null;
  crmOpportunityId?: string | null;
}

export interface InquiryPage {
  items: readonly InquiryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface QualifyInquiryRequest {
  customerPartyId?: string | null;
  notes?: string | null;
}

export interface CloseInquiryRequest {
  reason: string;
}

export interface AcquirePropertyClaimRequest {
  developmentId: string;
  propertyRightIds: readonly string[];
  customerPartyId?: string | null;
  claimKind: string;
  holdMinutes?: number | null;
  inquiryId?: string | null;
  offerId?: string | null;
  sourceReference?: string | null;
  expectedDevelopmentVersion: number;
}

export interface CreateHoldRequest {
  developmentId: string;
  propertyRightIds: readonly string[];
  customerPartyId?: string | null;
  holdMinutes: number;
  inquiryId?: string | null;
  offerId?: string | null;
  sourceReference?: string | null;
  expectedDevelopmentVersion: number;
}

export interface ConfirmHoldRequest {
  reservationNumber: string;
  inquiryId?: string | null;
  offerId?: string | null;
  expectedVersion: number;
}

export interface CreateReservationRequest {
  developmentId: string;
  propertyRightIds: readonly string[];
  customerPartyId?: string | null;
  inquiryId?: string | null;
  offerId?: string | null;
  sourceReference?: string | null;
  expectedDevelopmentVersion: number;
}

export interface PropertyClaimResult {
  claimId: string;
  claimKind: string;
  claimState: string;
  expiresAt: string | null;
  atomCount: number;
  version: number;
  replayed: boolean;
}

export interface ReleasePropertyClaimRequest {
  reason: string;
  expectedVersion: number;
}

export interface LinkReservationDepositRequest {
  paymentId: string;
  expectedVersion: number;
}

export interface DisputeReservationRequest {
  reason: string;
  expectedVersion: number;
}

export interface ReservationSummaryDto {
  id: string;
  claimId: string;
  developmentId: string;
  reservationNumber: string;
  state: string;
  depositState: string;
  depositPaymentId: string | null;
  depositAmount: number | null;
  depositCurrencyCode: string | null;
  customerPartyId: string | null;
  inquiryId: string | null;
  offerId: string | null;
  expectedVersion: number;
  createdAt: string;
}

export interface ReservationDetailDto extends ReservationSummaryDto {
  claimVersion: number;
  propertyRightIds: readonly string[];
}

export interface ReservationPage {
  items: readonly ReservationSummaryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface ExpireHoldsResult {
  expiredCount: number;
}

export interface ContractPartyInput {
  partyId: string;
  roleCode: ContractPartyRoleCode | string;
  ownershipShare?: number | null;
  liabilityBasis: LiabilityBasis | string;
  authorityReference?: string | null;
}

export interface ContractScheduleInput {
  sequence: number;
  amount: number;
  currencyCode: string;
  dueDateBasis: DueDateBasis | string;
  dueDate?: string | null;
  componentCode: string;
}

export interface CreateSaleContractRequest {
  developmentId: string;
  propertyRightId: string;
  contractNumber: string;
  reservationId?: string | null;
  offerId?: string | null;
  offerRevisionId?: string | null;
  signedOn: string;
  evidenceReference: string;
  currencyCode: string;
  totalConsideration: number;
  parties: readonly ContractPartyInput[];
  schedule: readonly ContractScheduleInput[];
  commercialTermsReference?: string | null;
}

export interface SaleContractPartyDto {
  partyId: string;
  roleCode: ContractPartyRoleCode | string;
  ownershipShare: number | null;
  liabilityBasis: LiabilityBasis | string;
  partyNameSnapshot: string;
}

export interface SaleContractSummaryDto {
  id: string;
  contractNumber: string;
  developmentId: string;
  propertyRightId: string;
  reservationId: string | null;
  offerId: string | null;
  state: string;
  legalEffectState: string;
  financeEffectState: string;
  signedOn: string;
  effectiveOn: string | null;
  currencyCode: string;
  totalConsideration: number;
  revision: number;
}

export interface SaleContractDto extends SaleContractSummaryDto {
  parties: readonly SaleContractPartyDto[];
  schedule: readonly ContractScheduleInput[];
  depositPaymentId?: string | null;
  depositAmount?: number | null;
  depositCurrencyCode?: string | null;
  possessionState: string;
}

export interface SaleContractPage {
  items: readonly SaleContractSummaryDto[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface ContractInstallmentsDto {
  contractId: string;
  contractNumber: string;
  revision: number;
  currencyCode: string;
  totalConsideration: number;
  depositPaymentId: string | null;
  depositAmount: number | null;
  depositCurrencyCode: string | null;
  installments: readonly ContractScheduleInput[];
}

export interface CrmLeadLookupItem {
  id: string;
  title?: string;
  displayName?: string;
  contactName?: string;
  email?: string;
  phone?: string;
  status?: string;
}

export interface CrmOpportunityLookupItem {
  id: string;
  title?: string;
  name?: string;
  partyId?: string | null;
  stage?: string;
  status?: string;
}
