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

// --- R05–R06 Collections, Credit Holds, Statements, Instruments & Amendments ---

export interface IssuedObligation {
  contractId: string;
  revision: number;
  sequence: number;
  invoiceId: string;
  openItemId: string;
  buyerId: string;
  evidence: string;
}

export interface InstallmentAllocation {
  contractId: string;
  revision: number;
  sequence: number;
  amount: number;
}

export interface ApplyInstallmentReceipt {
  paymentId: string;
  applicationDate: string;
  settlementDate: string;
  lines: readonly InstallmentAllocation[];
  reservationId?: string | null;
}

export interface SubledgerApplicationResult {
  batchId: string;
  applicationIds: readonly string[];
  alreadyApplied?: boolean;
}

export interface ApplicationEvidence {
  applicationId: string;
  batchId: string;
  creditItemId: string;
  creditType: string;
  creditReference: string;
  applied: number;
  appliedOn: string;
  reversedOn: string | null;
  creditRemaining: number;
  creditCurrency: string;
}

export interface CollectionPosition {
  obligation: IssuedObligation;
  currency: string;
  original: number;
  settled: number;
  outstanding: number;
  dueDate: string;
  scheduleReference: string | null;
  ownerVersion: number;
  applications: readonly ApplicationEvidence[];
}

export interface CreditHold {
  id: string;
  contractId: string;
  revision: number;
  sequence: number;
  paymentId: string;
  amount: number;
}

export interface CreditHoldStatus {
  hold: CreditHold;
  state: "Reserved" | "Released" | "Consumed" | string;
  applicationBatchId: string | null;
}

export interface ScheduleEvent {
  revision: number;
  sequence: number;
  occurrenceDate: string;
  triggerReference: string;
  evidenceReference: string;
}

export interface InstrumentAllocation {
  openItemId: string;
  amount: number;
}

export interface InstrumentCoverage {
  seriesId: string;
  instrumentId: string;
  openItemId: string;
  buyerId: string;
  currency: string;
  state: string;
  maturity: string;
  faceAllocation: number;
  activeCoverage: number;
}

export interface CustomerInstrument {
  seriesId: string;
  instrumentId: string;
  version: number;
  state: string;
  maturity: string;
  currency: string;
  amount: number;
  previouslyReturned: boolean;
  allocations?: readonly InstrumentAllocation[] | null;
}

export interface ReceiptStatus {
  paymentId: string;
  partyId: string;
  paymentNumber: string;
  paymentDate: string;
  state: string;
  method: string;
  amount: number;
  currency: string;
  creditItemId: string | null;
  refundRestricted: boolean;
}

export interface RefundEvidence {
  refundPaymentId: string;
  paymentNumber: string;
  amount: number;
  currency: string;
  state: string;
  paymentDate: string;
}

export interface InstrumentBankEvidence {
  treasuryAccountId: string;
  statementId: string;
  statementLineId: string;
  statementVersion: number;
  lineVersion: number;
  bookingDate: string;
  direction: string;
  classification: string;
  amount: number;
  currency: string;
  reference: string;
}

export type StatementMaturity = "Conditional" | "Future" | "Due" | "Overdue" | "Settled" | "PastDateUnverified";
export type RowCoverage = "Unlinked" | "Unavailable" | "Verified";
export type PageCoverage = "NoData" | "Incomplete" | "VerifiedPage";

export interface StatementInstallment {
  contractId: string;
  contractNumber: string;
  revision: number;
  sequence: number;
  component: string;
  contractAmount: number;
  currency: string;
  dueDate: string | null;
  maturity: StatementMaturity | string;
  coverage: RowCoverage | string;
  outstanding: number | null;
  source: CollectionPosition | null;
  instruments: readonly InstrumentCoverage[];
  propertyRightId: string;
  unitCode: string | null;
  buyers: readonly string[];
}

export interface CollectionStatement {
  agingDate: string;
  items: readonly StatementInstallment[];
  hasMore: boolean;
  coverage: PageCoverage | string;
  receipts: readonly ReceiptStatus[];
}

export interface CreditPosition {
  paymentId: string | null;
  creditItemId: string;
  currency: string;
  original: number;
  remaining: number | null;
  sourceReference: string;
  state: string;
  reserved: number;
  available: number | null;
}

export interface CustomerCollectionSources {
  credits: readonly CreditPosition[];
  moreCredits: boolean;
  instruments: readonly CustomerInstrument[];
  moreInstruments: boolean;
}

export type AmendmentKind = "Reschedule" | "EarlySettlement" | "Assignment" | "Swap" | "Cancellation" | "Termination" | "Release" | "Refund";

export interface AmendmentTerms {
  kind: AmendmentKind | string;
  expectedRevision: number;
  effectiveOn: string;
  reason: string;
  authorityReference: string;
  evidenceReference: string;
  sequences?: readonly number[] | null;
  replacements?: readonly ContractScheduleInput[] | null;
  concession?: number;
  newBuyerId?: string | null;
  privateConsideration?: number | null;
  targetRightId?: string | null;
  replacementPrice?: number | null;
  refundRequested?: number | null;
  priorActionId?: string | null;
  refundReceiptId?: string | null;
  proposedCarry?: number | null;
  obligationTreatment?: "Preserve" | "TransferRequested" | string | null;
  concessionComponent?: string | null;
}

export interface RecordAmendment {
  terms: AmendmentTerms;
  previewToken: string;
  execute?: boolean;
}

export interface SettlementComponent {
  component: string;
  scheduled: number;
  applied: number;
  issuedOpen: number;
  proposedConcession: number;
  proposedRemaining: number;
}

export interface AmendmentImpact {
  contractState: string;
  possessionState: string;
  propertyEffect: string;
  financialEffect: string;
  restriction: string | null;
  hasReservedCredit: boolean;
  instruments: readonly InstrumentCoverage[];
  refundSource: ReceiptStatus | null;
  attributedReceiptAmount: number | null;
  settlementComponents?: readonly SettlementComponent[] | null;
}

export interface AmendmentPreview {
  contractId: string;
  currency: string;
  terms: AmendmentTerms;
  state: string;
  resultRevision: number;
  originalConsideration: number;
  applied: number;
  commercialRemaining: number;
  proposedRemaining: number;
  confirmedOpen: number | null;
  before: readonly ContractScheduleInput[];
  proposed: readonly ContractScheduleInput[];
  issued: readonly CollectionPosition[];
  buyers: readonly string[];
  originalRightId: string;
  previewToken: string;
  proposedBuyerName?: string | null;
  priceDifference?: number | null;
  rightsVersion?: string | null;
  impact?: AmendmentImpact | null;
}

export interface AmendmentRecord {
  id: string;
  preview: AmendmentPreview;
}

export interface RefundPosition {
  reviewId: string;
  originalPaymentId: string;
  currency: string;
  requested: number;
  paid: number;
  pending: number;
  remainingRequested: number;
  state: "Requested" | "PaymentPending" | "PartiallyPaid" | "Paid" | "ReconciliationRequired" | string;
  payments: readonly RefundEvidence[];
  uncommittedRequest: number;
}

export interface AmendmentReconciliation {
  recorded: AmendmentRecord;
  currentRevision: number;
  contractState: string;
  legalEffectState: string;
  possessionState: string;
  currentRightId: string;
  reviewState: string;
  ownerBalancesChanged: boolean;
  currentIssued: readonly CollectionPosition[];
  refund: RefundPosition | null;
}

export interface ChequeFace {
  instrumentId: string;
  partyId: string;
  beneficiary: string;
  bank: string;
  numberLastFour: string;
  maturity: string;
  amount: number;
  currency: string;
  allocations?: readonly InstrumentAllocation[] | null;
  outgoing?: boolean;
}

export interface InstrumentCommand {
  eventType: "Received" | "Issued" | "Transferred" | "Presented" | "ClearanceReported" | "Returned" | "Replaced" | "Cancelled" | string;
  expectedVersion: number;
  occurredOn: string;
  custodian: string;
  evidenceReference: string;
  face?: ChequeFace | null;
  treasuryAccountId?: string | null;
  statementLineId?: string | null;
}

export interface InstrumentRow {
  rowId: string;
  command: InstrumentCommand;
}

export interface InstrumentBatch {
  batchId: string;
  rows: readonly InstrumentRow[];
}

export interface InstrumentEvent {
  seriesId: string;
  version: number;
  eventType: string;
  state: string;
  occurredOn: string;
  custodian: string;
  evidenceReference: string;
  face: ChequeFace;
  replacedInstrumentId: string | null;
  financialEffect: string;
  treasuryAccountId?: string | null;
  bankEvidence?: InstrumentBankEvidence | null;
}

export interface InstrumentRowResult {
  rowId: string;
  status: "Accepted" | "Rejected" | "Unknown" | string;
  errorCode: string | null;
  recorded: InstrumentEvent | null;
}

export interface InstrumentBatchResult {
  batchId: string;
  accepted: number;
  rejected: number;
  unknown: number;
  remaining: number;
  rows: readonly InstrumentRowResult[];
}

export interface InstrumentEvidenceReconciliation {
  seriesId: string;
  version: number;
  status: "Verified" | "ReconciliationRequired" | string;
  recorded: InstrumentBankEvidence;
  current: InstrumentBankEvidence | null;
}

export interface PaymentRefundEligibilityView {
  paymentId: string;
  number: string;
  legalEntityId: string;
  partyId: string | null;
  paymentAccountId: string;
  currencyCode: string;
  originalAmount: number;
  alreadyRequestedOrRefundedAmount: number;
  remainingRefundableAmount: number;
  eligible: boolean;
  paymentDate: string;
  businessState: string;
}
