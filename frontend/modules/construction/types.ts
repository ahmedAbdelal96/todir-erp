export const constructionCollections = [
  "sites", "estimates", "contracts", "work-packages", "activities", "certificates", "funding", "opening-batches"
] as const;

export type ConstructionCollection = typeof constructionCollections[number];
export type Decimal = string;
export type PricingBasis = "UnitRate" | "Fixed" | "Milestone" | "TimeRate" | "EligibleCostPlus" | "FeeOnly";
export type Responsibility = "Company" | "Counterparty" | "Shared" | "NotApplicable";

export interface ConstructionReference {
  id: string;
  code: string;
  name: string;
}

export interface EstimateLine {
  id?: string;
  section?: string;
  description: string;
  basis: PricingBasis;
  unitId?: string;
  quantity?: Decimal;
  materialRate?: Decimal;
  laborRate?: Decimal;
  equipmentRate?: Decimal;
  subcontractRate?: Decimal;
  overheadRate?: Decimal;
  sellingRate?: Decimal;
  fixedAmount?: Decimal;
  marginPercent?: Decimal;
  markupPercent?: Decimal;
  estimatedCost?: Decimal;
  sellingAmount?: Decimal;
}

export interface ContractLine {
  id?: string;
  description: string;
  basis: PricingBasis;
  unitId?: string;
  quantity?: Decimal;
  rate?: Decimal;
  fixedAmount?: Decimal;
  feePercent?: Decimal;
  materialResponsibility: Responsibility;
  amount?: Decimal;
  purchaseOrderId?: string;
  purchaseOrderLineId?: string;
}

export interface CertificateLine {
  contractLineId: string;
  mode: "Current" | "Cumulative";
  requestedQuantity?: Decimal;
  acceptedQuantity?: Decimal;
  requestedAmount?: Decimal;
  acceptedAmount?: Decimal;
  eligibleFundingIds?: string[];
  previousQuantity?: Decimal;
  currentQuantity?: Decimal;
  grossAmount?: Decimal;
}

export interface CertificateAdjustment {
  kind: "Retention" | "RetentionRelease" | "AdvanceRecovery" | "Deduction" | "Addition";
  amount: Decimal;
}

export interface ConstructionDetails {
  currencyCode?: string;
  lines?: Array<EstimateLine | ContractLine | CertificateLine>;
  quotationId?: string;
  customerPartyId?: string;
  direction?: "Customer" | "Subcontract";
  partyId?: string;
  reference?: string;
  signedOn?: string;
  effectiveOn?: string;
  sourceEstimateId?: string;
  assignment?: "Self" | "Subcontract";
  subcontractId?: string;
  subcontractLineId?: string;
  contractLineId?: string;
  quantity?: Decimal;
  workPackageId?: string;
  kind?: string;
  occurredOn?: string;
  unitId?: string;
  sourceReference?: string;
  notes?: string;
  evidenceReference?: string;
  periodStart?: string;
  periodEnd?: string;
  externalReference?: string;
  adjustments?: CertificateAdjustment[];
  grossAmount?: Decimal;
  adjustmentTotal?: Decimal;
  netAmount?: Decimal;
  estimatedCost?: Decimal;
  sellingAmount?: Decimal;
  amount?: Decimal;
  unallocatedAmount?: Decimal;
  paymentId?: string;
  projectCostFactId?: string;
  sourceName?: string;
  rows?: Array<{ rowKey: string; kind: string; contractLineId?: string; quantity?: Decimal; amount?: Decimal; currencyCode?: string; reference?: string }>;
  ownerInvoiceId?: string;
  handoffState?: string;
  allocations?: Array<{ projectId: string; amount: Decimal }>;
}

export interface ConstructionDocument {
  id: string;
  legalEntityId: string;
  number: string;
  name: string;
  projectId?: string | null;
  siteId?: string | null;
  contractId?: string | null;
  state: string;
  version: number;
  createdAt: string;
  details: ConstructionDetails;
}

export interface ConstructionSite {
  id: string;
  legalEntityId: string;
  projectId: string;
  siteCode: string;
  displayName: string;
  state: string;
  version: number;
  createdAt: string;
  handover?: ConstructionSiteHandover | null;
}

export interface ConstructionSiteHandover {
  revision: number;
  handedOverOn: string;
  workScope: string;
  recipient: string;
  unresolvedItems: string[];
  outstandingContractualObligations: string[];
  evidenceFileRefs: string[];
  recordedAt: string;
  recordedBy: string;
  correctionReason?: string | null;
  commercialRetentionSources?: Array<{ certificateId: string; contractId: string; contractNumber: string; currencyCode: string; withheldAmount: Decimal; releasedAmount: Decimal; outstandingAmount: Decimal }> | null;
  financialObligations?: Array<{ certificateId: string; contractId: string; direction: string; invoiceId: string; displayNumber: string; invoiceDate: string; currencyCode: string; invoicedAmount: Decimal; settledAmount: Decimal; openAmount: Decimal }> | null;
  financialObligationCoverage?: "Complete" | "Partial" | "Unavailable" | null;
}

export interface ConstructionCommand {
  name: string;
  projectId?: string;
  siteId?: string;
  contractId?: string;
  details: ConstructionDetails;
}

export interface ConstructionPage {
  items: ConstructionDocument[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ConstructionStatement {
  projectId: string;
  legalEntityId: string;
  readAt: string;
  coverage: string;
  categoryCoverage?: Array<{ category: string; status: "Complete" | "Partial" | "Restricted" | "Unavailable" | "Stale" | "NotApplicable"; sourceModule: string; reason?: string | null }> | null;
  isStale: boolean;
  values: Array<{ kind: string; category: string; currencyCode?: string | null; amount?: Decimal | null; sourceCount: number; sourceUpdatedAt?: string | null; sourceModule?: string }>;
  issues: string[];
  contracts?: ConstructionContractStatement[] | null;
  siteExpenses?: ConstructionSiteExpenseStatementSource[] | null;
  siteAdvances?: ConstructionSiteAdvanceStatementSource[] | null;
  fundingPayments?: Array<{ fundingId: string; siteId?: string | null; paymentId: string; fundingKind: string; paymentNumber: string; direction: string; paymentDate: string; amount: Decimal; projectAllocatedAmount: Decimal; currencyCode: string }> | null;
  inventoryOperations?: Array<{ operationId: string; operationType: string; operationalDate?: string | null; status: string; sourceModule: string; sourceDocumentId?: string | null; quantity: Decimal; valuationAmount?: Decimal | null; currencyCode?: string | null; isReversal: boolean }> | null;
  operationalActivities?: Array<{ activityId: string; siteId: string; siteName: string; activityName: string; activityType: string; occurredOn: string; quantity: Decimal; sourceReference?: string | null }> | null;
    invoiceSources?: Array<{ invoiceId: string; displayNumber: string; currencyCode: string; invoiceDate: string; invoicedAmount: Decimal; settledAmount: Decimal; openAmount: Decimal; sourceCount: number; applications?: Array<{ paymentId: string; paymentNumber: string; currencyCode: string; appliedAmount: Decimal; appliedAt: string }> | null }> | null;
    supplierInvoiceSources?: Array<{ invoiceId: string; displayNumber: string; currencyCode: string; invoiceDate: string; invoicedAmount: Decimal; settledAmount: Decimal; openAmount: Decimal; sourceCount: number; applications?: Array<{ paymentId: string; paymentNumber: string; currencyCode: string; appliedAmount: Decimal; appliedAt: string }> | null }> | null;
}

export interface ConstructionStatementSourceFact {
  id: string;
  kind: string;
  category: string;
  currencyCode: string;
  amount: Decimal;
  effectiveDate: string;
  state: string;
  sourceModule: string;
  sourceType: string;
    sourceId: string;
  versionNumber?: number | null;
}

export interface ConstructionStatementSourcePage {
  items: ConstructionStatementSourceFact[];
  hasMore: boolean;
  page: number;
  pageSize: number;
  coverage?: string;
  issues?: string[];
}

export interface ConstructionSiteExpenseStatementSource {
  linkId: string;
  siteId: string;
  siteName: string;
  expenseId: string;
  merchantName: string;
  expenseDate: string;
  amount: Decimal;
  currencyCode: string;
  state: string;
  version: number;
}

export interface ConstructionSiteExpenseLink {
  id: string;
  siteId: string;
  projectId: string;
  expenseId: string;
  merchantName: string;
  expenseDate: string;
  amount: Decimal;
  currencyCode: string;
  expenseState: string;
  expenseVersion: number;
  linkedAt: string;
  currentProjectId?: string | null;
  associationState?: "Current" | "ProjectChanged" | "ProjectRemoved";
}

export interface ConstructionSiteAdvanceLink {
  id: string;
  siteId: string;
  projectId: string;
  advanceId: string;
  purpose: string;
  amount: Decimal;
  issuedAmount: Decimal;
  appliedAmount: Decimal;
  returnedAmount: Decimal;
  currencyCode: string;
  state: string;
  version: number;
  issuancePaymentId?: string | null;
  linkedAt: string;
}

export interface ConstructionSiteOwnerSourceLink {
  id: string;
  siteId: string;
  projectId: string;
  sourceModule: "expenses" | "purchasing" | "inventory";
  sourceType: "expense" | "purchase-order" | "supplier-invoice" | "inventory-operation";
  sourceId: string;
  displayName: string;
  state: string;
  linkedAt: string;
  contractId?: string | null;
}

export interface ConstructionSiteAdvanceStatementSource {
  linkId: string;
  siteId: string;
  siteName: string;
  advanceId: string;
  purpose: string;
  amount: Decimal;
  issuedAmount: Decimal;
  appliedAmount: Decimal;
  returnedAmount: Decimal;
  currencyCode: string;
  state: string;
  version: number;
  issuancePaymentId?: string | null;
}

export interface ConstructionContractStatement {
  contractId: string;
  number: string;
  name: string;
  direction: string;
  partyId: string;
  currencyCode: string;
  contractValue?: Decimal | null;
  certifiedGross: Decimal;
  certifiedNet: Decimal;
}

export interface ConstructionPortfolioItem {
  projectId: string;
  number: string;
  name: string;
  state: string;
  sites: number;
  activePackages: number;
  recordedActivities: number;
  certifiedDocuments: number;
  financialAccess: boolean;
  financialValues?: ConstructionPortfolioFinancialValue[] | null;
  statementValues?: ConstructionStatement["values"] | null;
  categoryCoverage?: ConstructionStatement["categoryCoverage"];
  coverage: string;
  issues?: string[] | null;
}

export interface ConstructionPortfolioPage {
  items: ConstructionPortfolioItem[];
  page: number;
  pageSize: number;
  hasMore: boolean;
  coverage: string;
  issues: string[];
}

export interface ConstructionPortfolioFinancialValue {
  direction: string;
  currencyCode: string;
  contractValue?: Decimal | null;
  certifiedGross: Decimal;
  certifiedNet: Decimal;
}

export interface OpeningOwnerBatch {
  id: string;
  batchIdentity: string;
  goLiveDate: string;
  baseCurrencyCode: string;
  status: string;
}

export interface OpeningOwnerRow {
  rowKey: string;
  partyId: string;
  direction: string;
  polarity: string;
  sourceReference?: string | null;
  currency: string;
  amount: Decimal;
}
