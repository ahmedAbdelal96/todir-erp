export type InventoryState = "NonStocked" | "StockTracked";
export type TrackingMode = "Quantity" | "Lot" | "Serial";
export type ValuationMode = "NonValuated" | "Perpetual";
export type CostingMethod = "MovingAverage" | "FIFO";
export type NegativeStockPolicy = "Disallow" | "AllowWithWarningAndPermission" | "Allow";
export type LocationTrackingMode = "WarehouseOnly" | "Locations" | "HierarchicalLocations";
export type WarehouseStatus = "Active" | "Suspended" | "Archived";
export type StockStatus =
  | "Available"
  | "QualityHold"
  | "Quarantine"
  | "Damaged"
  | "ReturnsInspection"
  | "Blocked"
  | "ScrapPending"
  | "InTransit";
export type MovementKind =
  | "Receipt"
  | "Issue"
  | "Transfer"
  | "Return"
  | "Adjustment"
  | "Opening"
  | "Reversal"
  | "StatusChange";
export type OperationStatus = "Draft" | "Confirmed" | "Reversed";
export type ReservationMode = "Disabled" | "Advisory" | "Enforced";
export type ReservationStatus = "Active" | "Released" | "Consumed" | "Expired" | "Cancelled";
export type TransferMode = "Instant" | "InTransit";
export type PhysicalCountMode = "Simple" | "Full" | "Cycle" | "Blind";
export type AdjustmentDirection = "Increase" | "Decrease";
export type AdjustmentReason =
  | "CountDifference"
  | "Damage"
  | "Loss"
  | "FoundStock"
  | "DataCorrection"
  | "Scrap"
  | "UomCorrection"
  | "OtherApproved";
export type AdjustmentApprovalMode = "DirectConfirm" | "ApprovalRequired";
export type AdjustmentRequestStatus =
  | "Draft"
  | "PendingApproval"
  | "Approved"
  | "Posted"
  | "Rejected"
  | "Cancelled";

export interface Warehouse {
  readonly id: string;
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly code: string;
  readonly name: string;
  readonly locationMode: LocationTrackingMode;
  readonly defaultLocationId: string;
  readonly status: WarehouseStatus;
  readonly branchId?: string | null;
  readonly pickingEnabled: boolean;
  readonly putawayEnabled: boolean;
  readonly version: number;
}

export interface InventoryLocation {
  readonly id: string;
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly warehouseId: string;
  readonly parentLocationId?: string | null;
  readonly code: string;
  readonly name: string;
  readonly locationType?: string;
  readonly barcode?: string | null;
  readonly hidden: boolean;
  readonly canHoldStock: boolean;
  readonly canReceiveInto: boolean;
  readonly canPickFrom: boolean;
  readonly active: boolean;
}

export interface InventoryProfile {
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly productVariantId: string;
  readonly state: InventoryState;
  readonly tracking: TrackingMode;
  readonly valuation: ValuationMode;
  readonly costing?: CostingMethod | null;
  readonly negativeStock: NegativeStockPolicy;
  readonly defaultWarehouseId?: string | null;
  readonly reservationMode: ReservationMode;
  readonly version: number;
}

export interface InventoryTrackingView {
  readonly productVariantId: string;
  readonly tracking: TrackingMode;
}

export interface InventoryTraceabilityOption {
  readonly id: string;
  readonly reference: string;
}

export interface InventoryReceiptTraceabilityOptions {
  readonly lots: readonly InventoryTraceabilityOption[];
  readonly serials: readonly InventoryTraceabilityOption[];
}

export interface StockBalance {
  readonly productVariantId: string;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly onHandBaseQuantity: number;
  readonly reservedBaseQuantity: number;
  readonly availableBaseQuantity: number;
  readonly version: number;
  readonly lastMovementSequence: number;
}

export interface InventoryBalanceSummary {
  readonly positionCount: number;
  readonly variantCount: number;
  readonly stockedVariantCount: number;
  readonly reservedVariantCount: number;
  readonly lowOrCriticalVariantCount: number;
  readonly inTransitVariantCount: number;
  readonly activeNegativeConditionCount: number;
}

export interface InventoryBalancesPage {
  readonly items: readonly StockBalance[];
  readonly hasMore: boolean;
  readonly nextCursor?: string | null;
}

export interface IssueStockBatchLineRequest {
  readonly lineId: string;
  readonly movement: ConfirmStockMovementRequest;
}

export interface IssueStockBatchRequest {
  readonly documentId: string;
  readonly lines: readonly IssueStockBatchLineRequest[];
  readonly purposeCode?: "InternalConsumption" | "DepartmentUse" | "Samples" | "AuthorizedManual";
}

export interface IssueStockBatchResult {
  readonly documentId: string;
  readonly operations: readonly InventoryOperationResult[];
  readonly idempotentReplay: boolean;
}

export interface InventoryMovement {
  readonly id: string;
  readonly operationId: string;
  readonly sequence: number;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly enteredQuantity: number;
  readonly enteredUomId: string;
  readonly conversionFactorSnapshot: number;
  readonly baseQuantity: number;
  readonly signedBaseQuantity: number;
  readonly movementType: string;
  readonly sourceModule: string;
  readonly sourceDocumentId?: string | null;
  readonly legacyReference?: string | null;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly effectiveAt: string;
}

export interface InventoryMovementPage {
  readonly items: readonly InventoryMovement[];
  readonly hasMore: boolean;
}

export interface InventoryAsOf {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly onHandBaseQuantity: number;
}

export interface NegativeStockCondition {
  readonly id: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly status: string;
  readonly shortfallBaseQuantity: number;
  readonly openedByMovementId: string;
  readonly lastSeenMovementId: string;
  readonly resolvedByMovementId?: string | null;
  readonly openedAt: string;
  readonly resolvedAt?: string | null;
}

export interface ProductLocatorItem {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly locationId: string;
  readonly locationPath: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly onHand: number;
  readonly reserved: number;
  readonly available: number;
}

export interface PhysicalCount {
  readonly id: string;
  readonly number: string;
  readonly status: string;
  readonly lines: number;
  readonly countedLines: number;
  readonly varianceQuantity: number;
  readonly locationScopeId?: string | null;
}

export interface PhysicalCountListItem extends PhysicalCount {
  readonly warehouseId: string;
  readonly warehouseName: string;
  readonly locationScopeName?: string | null;
  readonly mode: string;
}

export interface PhysicalCountsPage {
  readonly items: readonly PhysicalCountListItem[];
  readonly totalCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface PhysicalCountLine {
  readonly id: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly stockStatus: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly expected?: number | null;
  readonly counted?: number | null;
  readonly difference?: number | null;
  readonly enteredBy?: string | null;
  readonly enteredAt?: string | null;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
  readonly baseUomCode?: string | null;
}

export interface PhysicalCountLinesPage {
  readonly items: readonly PhysicalCountLine[];
  readonly totalCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface EnterPhysicalCountScanRequest {
  readonly code: string;
  readonly commandId: string;
  readonly quantity?: number;
}

export interface PhysicalCountScanResult {
  readonly summary: PhysicalCount;
  readonly lineId: string;
}

export interface TraceabilityRecord {
  readonly id: string;
  readonly productVariantId: string;
  readonly reference: string;
  readonly status: string;
}

export interface InventoryLot {
  readonly id: string;
  readonly productVariantId: string;
  readonly lotNumber: string;
  readonly manufacturedOn?: string | null;
  readonly expiresOn?: string | null;
  readonly supplierReference?: string | null;
  readonly status: string;
  readonly quantity: number;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
}

export interface InventorySerial {
  readonly id: string;
  readonly productVariantId: string;
  readonly serialNumber: string;
  readonly status: string;
  readonly currentWarehouseId?: string | null;
  readonly currentWarehouseName?: string | null;
  readonly currentLocationId?: string | null;
  readonly currentLocationName?: string | null;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
}

export interface InventoryTransfer {
  readonly id: string;
  readonly productVariantId: string;
  readonly sourceWarehouseId: string;
  readonly sourceWarehouseName: string;
  readonly destinationWarehouseId: string;
  readonly destinationWarehouseName: string;
  readonly mode: string;
  readonly requestedQuantity: number;
  readonly shippedQuantity: number;
  readonly receivedQuantity: number;
  readonly status: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
}

export interface InventoryReservation {
  readonly id: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly warehouseName: string;
  readonly locationId?: string | null;
  readonly requestedQuantity: number;
  readonly reservedQuantity: number;
  readonly sourceModule: string;
  readonly sourceDocumentId: string;
  readonly sourceLineId?: string | null;
  readonly status: string;
  readonly expiresAt?: string | null;
  readonly createdAt: string;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
}

export interface AdjustmentRequest {
  readonly id: string;
  readonly legalEntityId: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly quantity: number;
  readonly direction: AdjustmentDirection;
  readonly reason: AdjustmentReason;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly approvalMode: AdjustmentApprovalMode;
  readonly status: AdjustmentRequestStatus;
  readonly createdBy: string;
  readonly approvedBy?: string | null;
  readonly postedOperationId?: string | null;
  readonly productDisplayName?: string | null;
  readonly productSku?: string | null;
}

export interface InventoryPolicy {
  readonly legalEntityId: string;
  readonly adjustmentApprovalMode: AdjustmentApprovalMode;
  readonly separationOfDuties: boolean;
  readonly operationalCutoffDate?: string | null;
  readonly version: number;
}

export interface InventoryOperationResult {
  readonly operationId: string;
  readonly operationNumber: string;
  readonly status: string;
  readonly movementIds: readonly string[];
  readonly idempotentReplay: boolean;
}

export interface ReceiveStockBatchLineRequest {
  readonly lineId: string;
  readonly movement: ConfirmStockMovementRequest;
}

export interface ReceiveStockBatchRequest {
  readonly documentId: string;
  readonly lines: readonly ReceiveStockBatchLineRequest[];
}

export interface ReceiveStockBatchResult {
  readonly documentId: string;
  readonly operations: readonly InventoryOperationResult[];
  readonly idempotentReplay: boolean;
}

export interface OpeningStockBatchLineRequest {
  readonly externalLineIdentity: string;
  readonly movement: ConfirmStockMovementRequest;
  readonly legacyReference?: string | null;
}

export interface CreateOpeningStockBatchRequest {
  readonly idempotencyKey: string;
  readonly lines: readonly OpeningStockBatchLineRequest[];
}

export interface CorrectOpeningStockBatchLineRequest {
  readonly expectedRequestHash: string;
  readonly movement: ConfirmStockMovementRequest;
}

export interface OpeningStockBatchLineView {
  readonly id: string;
  readonly externalLineIdentity: string;
  readonly lineNumber: number;
  readonly status: "Draft" | "Failed" | "Posted";
  readonly operationId: string | null;
  readonly errorCode: string | null;
  readonly requestHash: string;
  readonly legacyReference?: string | null;
}

export interface OpeningStockBatchView {
  readonly id: string;
  readonly legalEntityId: string;
  readonly status: "Draft" | "PartiallyPosted" | "Posted" | "Failed";
  readonly totalLines: number;
  readonly postedLines: number;
  readonly failedLines: number;
  readonly lines: readonly OpeningStockBatchLineView[];
  readonly idempotentReplay: boolean;
}

export interface OpeningStockBatchLineValidation {
  readonly lineId: string;
  readonly externalLineIdentity: string;
  readonly isValid: boolean;
  readonly errorCode: string | null;
}

export interface OpeningStockBatchValidationView {
  readonly batchId: string;
  readonly validLines: number;
  readonly invalidLines: number;
  readonly lines: readonly OpeningStockBatchLineValidation[];
}

export interface ReservationResult {
  readonly reservationId: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId: string;
  readonly requestedQuantity: number;
  readonly reservedQuantity: number;
  readonly status: string;
  readonly idempotentReplay: boolean;
}

export interface TransferResult {
  readonly transferId: string;
  readonly status: string;
  readonly requestedQuantity: number;
  readonly shippedQuantity: number;
  readonly receivedQuantity: number;
  readonly idempotentReplay: boolean;
}

export interface InventoryValuationSnapshot {
  readonly productVariantId: string;
  readonly quantity: number;
  readonly carryingValue: number;
  readonly currencyCode: string;
  readonly costingMethod: string;
  readonly asOfDate: string;
}

export interface InventoryReconciliationSnapshot {
  readonly legalEntityId: string;
  readonly asOfDate: string;
  readonly inventoryValue: number;
  readonly ledgerValue: number;
  readonly difference: number;
  readonly currencyCode: string;
  readonly status: string;
  readonly diagnostics: readonly string[];
}

export interface CreateInventoryValueCorrectionRequest {
  readonly productVariantId: string;
  readonly signedValueDelta: number;
  readonly currencyCode: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
  readonly reasonCode: string;
  readonly originalReceiptMovementId?: string | null;
}

export interface InventoryValueCorrection {
  readonly id: string;
  readonly legalEntityId: string;
  readonly productVariantId: string;
  readonly correctionScope: string;
  readonly costingMethod: string;
  readonly requestedSignedValueDelta: number;
  readonly postedSignedValueDelta: number;
  readonly unappliedConsumedValueDelta: number;
  readonly quantitySnapshot: number;
  readonly currencyCode: string;
  readonly postingDate: string;
  readonly sourceDocumentReference: string;
  readonly sourceLineReference?: string | null;
  readonly originalReceiptMovementId?: string | null;
  readonly reasonCode: string;
  readonly status: string;
  readonly createdBy: string;
  readonly approvedBy?: string | null;
  readonly accountingFactId?: string | null;
  readonly createdAt: string;
  readonly approvedAt?: string | null;
}

export interface InventoryLocationSuggestion {
  readonly warehouseId: string;
  readonly locationId: string;
  readonly locationCode: string;
  readonly availableQuantity?: number | null;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly reason: string;
}

export interface InventoryScanResult {
  readonly kind: string;
  readonly recordId: string;
  readonly productVariantId?: string | null;
  readonly warehouseId?: string | null;
  readonly reference: string;
  readonly status: string;
}

export interface CreateWarehouseRequest {
  readonly code: string;
  readonly name: string;
  readonly locationMode: LocationTrackingMode;
  readonly branchId?: string | null;
  readonly pickingEnabled?: boolean;
  readonly putawayEnabled?: boolean;
}

export interface ConfigureWarehousePickingRequest {
  readonly enabled: boolean;
  readonly expectedVersion: number;
}

export interface ConfigureWarehousePutawayRequest {
  readonly enabled: boolean;
  readonly expectedVersion: number;
}

export interface ChangeWarehouseStatusRequest {
  readonly status: WarehouseStatus;
}

export interface CreateLocationRequest {
  readonly warehouseId: string;
  readonly parentLocationId?: string | null;
  readonly code: string;
  readonly name: string;
  readonly locationType: string;
  readonly barcode?: string | null;
  readonly canHoldStock: boolean;
  readonly canReceiveInto: boolean;
  readonly canPickFrom: boolean;
}

export interface MoveLocationRequest {
  readonly parentLocationId?: string | null;
}

export interface CreateInventoryProfileRequest {
  readonly productVariantId: string;
  readonly state: InventoryState;
  readonly tracking: TrackingMode;
  readonly valuation: ValuationMode;
  readonly costing?: CostingMethod | null;
  readonly negativeStock: NegativeStockPolicy;
  readonly defaultWarehouseId?: string | null;
  readonly reservationMode: ReservationMode;
}

export interface ConfirmStockMovementRequest {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly enteredUomId: string;
  readonly enteredQuantity: number;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
  readonly sourceModule?: string | null;
  readonly sourceDocumentId?: string | null;
  readonly status?: StockStatus;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly unitCost?: number | null;
  readonly currencyCode?: string | null;
  readonly expectedConversionFactorSnapshot?: number | null;
  readonly projectId?: string | null;
}

export interface ChangeStockStatusRequest {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly enteredUomId: string;
  readonly enteredQuantity: number;
  readonly fromStatus: StockStatus;
  readonly toStatus: StockStatus;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
}

export interface AdjustStockRequest {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly enteredUomId: string;
  readonly quantity: number;
  readonly direction: AdjustmentDirection;
  readonly reason: AdjustmentReason;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
  readonly status?: StockStatus;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly unitCost?: number | null;
  readonly currencyCode?: string | null;
}

export interface CreateAdjustmentRequest {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly enteredUomId: string;
  readonly quantity: number;
  readonly direction: AdjustmentDirection;
  readonly reason: AdjustmentReason;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
  readonly status?: StockStatus;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
  readonly unitCost?: number | null;
  readonly currencyCode?: string | null;
}

export interface UpdateInventoryPolicyRequest {
  readonly adjustmentApprovalMode: AdjustmentApprovalMode;
  readonly separationOfDuties: boolean;
  readonly operationalCutoffDate?: string | null;
}

export interface ReverseInventoryOperationRequest {
  readonly operationId: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly idempotencyKey: string;
}

export interface ResolveInventoryScanRequest {
  readonly code: string;
}

export interface CreatePhysicalCountRequest {
  readonly warehouseId: string;
  readonly mode?: PhysicalCountMode | string;
  readonly locationScopeId?: string | null;
}

export interface EnterCountLineRequest {
  readonly countedBaseQuantity: number;
  readonly countedUnitCost?: number | null;
}

export interface EnterCountLineBatchItem extends EnterCountLineRequest {
  readonly lineId: string;
}

export interface EnterCountLinesBatchRequest {
  readonly lines: readonly EnterCountLineBatchItem[];
}

export interface CountLineEntryError {
  readonly lineId: string;
  readonly code: string;
}

export interface EnterCountLinesBatchResult {
  readonly summary: PhysicalCount;
  readonly errors: readonly CountLineEntryError[];
}

export interface AddCountLineRequest {
  readonly productVariantId: string;
  readonly locationId: string;
  readonly stockStatus?: string;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
}

export interface CreateLotRequest {
  readonly productVariantId: string;
  readonly lotNumber: string;
  readonly manufacturedOn?: string | null;
  readonly expiresOn?: string | null;
  readonly supplierReference?: string | null;
}

export interface CreateSerialRequest {
  readonly productVariantId: string;
  readonly serialNumber: string;
}

export interface CreateTransferRequest {
  readonly productVariantId: string;
  readonly sourceWarehouseId: string;
  readonly sourceLocationId?: string | null;
  readonly destinationWarehouseId: string;
  readonly destinationLocationId?: string | null;
  readonly enteredUomId: string;
  readonly enteredQuantity: number;
  readonly mode: TransferMode | string;
  readonly idempotencyKey: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly sourceDocumentId?: string | null;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
}

export interface ReceiveTransferRequest {
  readonly quantity: number;
  readonly idempotencyKey: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly destinationStatus?: "Available" | "Damaged";
}

export interface TransferDocumentLineRequest {
  readonly productVariantId: string;
  readonly enteredUomId: string;
  readonly enteredQuantity: number;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
}

export interface CreateTransferDocumentRequest {
  readonly sourceWarehouseId: string;
  readonly sourceLocationId?: string | null;
  readonly destinationWarehouseId: string;
  readonly destinationLocationId?: string | null;
  readonly mode: TransferMode | string;
  readonly idempotencyKey: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly lines: readonly TransferDocumentLineRequest[];
}

export interface TransferDocumentLineView {
  readonly id: string;
  readonly lineNumber: number;
  readonly transferId: string;
  readonly productVariantId: string;
  readonly requestedQuantity: number;
  readonly shippedQuantity: number;
  readonly receivedQuantity: number;
  readonly status: string;
}

export interface TransferDocumentView {
  readonly id: string;
  readonly sourceWarehouseId: string;
  readonly destinationWarehouseId: string;
  readonly mode: string;
  readonly status: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly lines: readonly TransferDocumentLineView[];
  readonly idempotentReplay?: boolean;
}

export interface ReserveStockRequest {
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly locationId?: string | null;
  readonly quantity: number;
  readonly sourceModule: string;
  readonly sourceDocumentId: string;
  readonly sourceLineId?: string | null;
  readonly idempotencyKey: string;
  readonly expiresAt?: string | null;
  readonly lotId?: string | null;
  readonly serialId?: string | null;
}
