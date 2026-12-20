export interface PurchaseOrderLineRequest {
  productVariantId?: string | null;
  unitOfMeasureId?: string | null;
  unitCode?: string | null;
  description: string;
  quantity: number;
  unitPrice?: number | null;
  priceOverrideReason?: string | null;
  productTemplateId?: string | null;
}

export interface CreatePurchaseOrderRequest {
  legalEntityId: string;
  branchId?: string | null;
  supplierPartyId: string;
  currencyCode: string;
  orderDate: string;
  priceListId?: string | null;
  approvalRequired?: boolean | null;
  lines: PurchaseOrderLineRequest[];
}

export interface UpdatePurchaseOrderRequest {
  version: number;
  supplierPartyId: string;
  currencyCode: string;
  orderDate: string;
  lines: PurchaseOrderLineRequest[];
}

export interface PurchaseOrderCommandRequest {
  version: number;
  idempotencyKey: string;
  reason?: string | null;
}

export interface PurchaseRequisitionWorkItem {
  id: string;
  requestedDate: string;
  currencyCode: string;
  totalAmount: number;
  version: number;
  state: string;
  approvalRequestId: string;
  summary: string;
}
export interface PurchaseRequisitionView {
  id: string;
  legalEntityId: string;
  supplierPartyId: string;
  currencyCode: string;
  requestedDate: string;
  state: string;
  approvalState: string;
  version: number;
  totalAmount: number;
  projectId?: string | null;
  budgetBucketId?: string | null;
}
export interface PurchaseRequisitionWorkPage {
  items: PurchaseRequisitionWorkItem[];
  nextBefore: string | null;
  nextBeforeId: string | null;
}
export interface ApprovalResponsibilityMember {
  membershipId: string;
  displayName: string;
  membershipActive: boolean;
  hasApprovalPermission: boolean;
  eligible: boolean;
  ineligibleReason: string | null;
}
export interface ApprovalResponsibilityConfiguration {
  legalEntityId: string;
  ownerModule: string;
  ownerEntityType: string;
  routingStatus: "Missing" | "Scheduled" | "Configured" | "Ambiguous" | string;
  assignmentMode: "Individual" | "Pool" | null;
  policyVersionId: string | null;
  version: number | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  members: ApprovalResponsibilityMember[];
  unroutedPendingCount: number;
}
export interface ApprovalResponsibilityCandidatesPage {
  items: ApprovalResponsibilityMember[];
  page: number;
  pageSize: number;
  totalCount: number;
}
export interface ApprovalResponsibilityHistoryItem {
  action: "Created" | "Reassigned" | "Revoked" | "Superseded" | string;
  actorDisplayName: string;
  reason: string | null;
  version: number | null;
  occurredAt: string;
}
export interface ApprovalResponsibilityHistoryPage {
  items: ApprovalResponsibilityHistoryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
}
export interface LegacyPurchaseRequisitionRecoveryItem {
  id: string;
  requestedDate: string;
  currencyCode: string;
  totalAmount: number;
  version: number;
  lineCount: number;
}
export interface LegacyPurchaseRequisitionRecoveryPage {
  items: LegacyPurchaseRequisitionRecoveryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
}
export interface SaveApprovalResponsibilityRequest {
  assignmentMode: "Individual" | "Pool";
  membershipIds: string[];
  effectiveFrom: string;
  effectiveTo: string | null;
  expectedVersion: number | null;
  reason: string;
}

export interface PurchaseInvoiceLineRequest {
  purchaseOrderLineId: string;
  quantity: number;
}

export interface CreateSupplierInvoiceRequest {
  version: number;
  idempotencyKey: string;
  documentDate: string;
  postingDate: string;
  taxDate: string;
  supplierInvoiceNumber?: string | null;
  lines?: PurchaseInvoiceLineRequest[] | null;
}

export interface SupplierPurchaseProfileRequest {
  legalEntityId: string;
  supplierPartyId: string;
  supplierCode?: string | null;
  paymentTermId?: string | null;
  defaultCurrencyCode?: string | null;
  defaultPriceListId?: string | null;
  defaultBuyerId?: string | null;
  defaultWarehouseId?: string | null;
  leadTimeDays?: number | null;
  supplierReferenceRequired: boolean;
  purchasePriceContextJson?: string | null;
}

export interface SupplierPurchaseProfileView {
  legalEntityId: string;
  supplierPartyId: string;
  supplierCode?: string | null;
  paymentTermId?: string | null;
  defaultCurrencyCode?: string | null;
  defaultPriceListId?: string | null;
  defaultBuyerId?: string | null;
  defaultWarehouseId?: string | null;
  leadTimeDays?: number | null;
  supplierReferenceRequired: boolean;
  version: number;
}

export interface PurchaseSettingsRequest {
  legalEntityId: string;
  approvalRequired: boolean;
  approvalThreshold?: number | null;
  overReceiptPolicy: "Disallow" | "Tolerance" | "Approval" | string;
  overReceiptTolerance: number;
  invoiceWithoutReceipt: boolean;
  threeWayMatching: boolean;
  buyerApproverSeparation: boolean;
  quantityTolerance: number;
  priceAbsoluteTolerance: number;
  pricePercentageTolerance: number;
  taxTolerance: number;
  invoiceEligibilityBasis: "PO" | "Receipt" | string;
}

export interface PurchaseSettingsView {
  legalEntityId: string;
  approvalRequired: boolean;
  approvalThreshold?: number | null;
  overReceiptPolicy: string;
  overReceiptTolerance: number;
  invoiceWithoutReceipt: boolean;
  threeWayMatching: boolean;
  buyerApproverSeparation: boolean;
  quantityTolerance: number;
  priceAbsoluteTolerance: number;
  pricePercentageTolerance: number;
  taxTolerance: number;
  invoiceEligibilityBasis: string;
  defaultLeadTimeDays?: number | null | undefined;
}

export interface PurchaseReceiptLineRequest {
  purchaseOrderLineId: string;
  productVariantId: string;
  warehouseId: string;
  locationId?: string | null;
  unitOfMeasureId: string;
  quantity: number;
  lotId?: string | null;
  serialId?: string | null;
}

export interface ReceivePurchaseOrderRequest {
  legalEntityId: string;
  version: number;
  idempotencyKey: string;
  operationalDate: string;
  postingDate: string;
  lines: PurchaseReceiptLineRequest[];
}

export interface PurchaseReceiptResult {
  purchaseOrderId: string;
  receiptIds: string[];
  version: number;
  receiptState: string;
}

export interface MatchPurchaseOrderRequest {
  version: number;
  supplierInvoiceId: string;
  basis: "TwoWay" | "ThreeWay" | "Disabled" | string;
  quantityTolerance: number;
  priceAbsoluteTolerance: number;
  pricePercentageTolerance: number;
  taxTolerance: number;
  idempotencyKey: string;
  approveException?: boolean;
  reason?: string | null;
}

export interface PurchaseMatchView {
  id: string;
  purchaseOrderId: string;
  supplierInvoiceId: string;
  basis: string;
  state: "Matched" | "WithinTolerance" | "Variance" | "Blocked" | "ApprovedException" | string;
  varianceAmount: number;
  sourceVersion: number;
  detailsJson: string;
}

export interface SupplierReturnLineRequest {
  purchaseOrderLineId: string;
  quantity: number;
  productVariantId?: string | null;
  unitOfMeasureId?: string | null;
  warehouseId?: string | null;
  locationId?: string | null;
  lotId?: string | null;
  serialId?: string | null;
}

export interface CreateSupplierReturnRequest {
  version: number;
  resolution: "PhysicalReturn" | "SupplierCredit" | "ServiceCredit" | string;
  reason: string;
  lines: SupplierReturnLineRequest[];
  originalInvoiceId?: string | null;
}

export interface SupplierReturnView {
  id: string;
  purchaseOrderId: string;
  supplierPartyId: string;
  state: "Draft" | "Approved" | "Executed" | "Cancelled" | string;
  resolution: string;
  reason: string;
  version: number;
  creditNoteId?: string | null;
  inventoryOperations?: string[];
}

export interface PurchaseOrderLineView {
  id: string;
  sequence: number;
  productVariantId?: string | null;
  unitOfMeasureId?: string | null;
  unitCode?: string | null;
  description: string;
  orderedQuantity: number;
  unitPrice: number;
  invoicedQuantity: number;
  cancelledQuantity: number;
  priceEvidence?: string | null;
  receivedQuantity: number;
  closedShortQuantity: number;
  invoiceUnitPrice?: number | null | undefined;
  varianceNote?: string | null | undefined;
  isInventoryTracked?: boolean | undefined;
  receiptEligible?: boolean | undefined;
  isStocked?: boolean | undefined;
  requiresInventoryMovement?: boolean | undefined;
  stockBehavior?: "StockTracked" | "NonStock" | "Service" | string | undefined;
  inventoryTrackingMode?: "Quantity" | "Lot" | "Serial" | "None" | string | undefined;
  lineType?: "Stocked" | "Service" | "NonStock" | string | undefined;
  productType?: "Goods" | "Service" | string | undefined;
}

export interface PurchaseOrderView {
  id: string;
  legalEntityId: string;
  branchId?: string | null;
  supplierPartyId: string;
  currencyCode: string;
  orderDate: string;
  state: "Draft" | "PendingApproval" | "Approved" | "Sent" | "Open" | "PartiallyCompleted" | "Completed" | "Cancelled" | "Closed" | string;
  approvalState: "NotRequired" | "Pending" | "Approved" | "Rejected" | string;
  receiptState: "NotReceived" | "PartiallyReceived" | "Received" | "Closed" | string;
  invoicingState: "NotInvoiced" | "PartiallyInvoiced" | "Invoiced" | string;
  matchingState?: "NotRequired" | "Matched" | "WithinTolerance" | "Variance" | "Blocked" | "ApprovedException" | string;
  version: number;
  netTotal: number;
  lines: PurchaseOrderLineView[];
  createdAt: string;
  updatedAt: string;
  documentNumber?: string | null;
  linkedSupplierInvoiceIds?: string[] | null;
  projectId?: string | null;
  taskId?: string | null;
  costCategory?: string | null;
  budgetBucketId?: string | null;
}

export interface PurchaseOrderListItem {
  id: string;
  supplierPartyId: string;
  orderDate: string;
  state: string;
  currencyCode: string;
  netTotal: number;
  version: number;
  updatedAt: string;
  receiptState?: string;
  invoicingState?: string;
  approvalState?: string;
  matchingState?: string;
  poNumber?: string;
  documentNumber?: string | null;
  lines?: PurchaseOrderLineView[] | undefined;
}

export interface PurchaseOrderPage {
  items: PurchaseOrderListItem[];
  page: number;
  pageSize: number;
  hasMore: boolean;
  totalCount?: number;
}

export interface PurchaseOrderManagementSummary {
  readonly states: readonly { readonly state: string; readonly count: number }[];
  readonly openCommitmentsByCurrency: readonly { readonly currencyCode: string; readonly openNetCommitment: string }[];
}

export interface PurchaseInvoiceLinkView {
  invoiceId: string;
  purpose: string;
  idempotencyKey: string;
  createdAt: string;
}

export interface ApproveAndBillRequest {
  approval: PurchaseOrderCommandRequest;
  invoice: CreateSupplierInvoiceRequest;
}

export interface ReceiveAndBillRequest {
  receipt: ReceivePurchaseOrderRequest;
  invoice: CreateSupplierInvoiceRequest;
}

export interface LandedCostContextView {
  purchaseOrderId: string;
  legalEntityId: string;
  supplierPartyId: string;
  currencyCode: string;
  lines: {
    lineId: string;
    productVariantId?: string | null;
    receivedQuantity: number;
    unitPrice: number;
    currencyCode: string;
  }[];
}

export interface PurchasingTimelineEvent {
  id: string;
  eventType: string;
  fromState?: string | null;
  toState: string;
  reason?: string | null;
  actorName?: string | null;
  occurredAt: string;
  documentRef?: string | null;
}
