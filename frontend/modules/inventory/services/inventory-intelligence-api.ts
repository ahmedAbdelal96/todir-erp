import { generateKey, httpClient, type RequestOptions } from "../../../core/api/http-client.ts";

export const INVENTORY_INTELLIGENCE_CODE = "inventory-intelligence" as const;

export interface InventoryAnalysisRunRequest {
  readonly legalEntityId: string;
  readonly branchId: string | null;
  readonly asOfDate: string;
  readonly fromDate: string;
  readonly toDate: string;
  readonly code: typeof INVENTORY_INTELLIGENCE_CODE;
  readonly warehouseId: string | null;
  readonly expiryHorizonDays: number;
  readonly pageSize: number;
  readonly includeFinancialValues: boolean;
}

export interface InventoryAnalysisRun {
  readonly id: string;
  readonly code: string;
  readonly status: "Queued" | "Running" | "Completed" | "Failed" | "Cancelled" | string;
  readonly legalEntityId: string;
  readonly requestedAt: string;
  readonly completedAt?: string | null;
  readonly warnings: readonly string[];
  readonly failureCode?: string | null;
  readonly branchId?: string | null;
  readonly fromDate?: string | null;
  readonly toDate?: string | null;
  readonly asOfDate?: string | null;
  readonly warehouseId?: string | null;
  readonly expiryHorizonDays?: number | null;
  readonly includeFinancialValues?: boolean | null;
}

export interface InventoryAnalysisRunPage {
  readonly items: readonly InventoryAnalysisRun[];
  readonly nextCursor?: string | null;
}

export interface InventoryAnalysisMetric {
  readonly code: string;
  readonly amount: string | number;
  readonly unitCode: string;
  readonly currencyCode?: string | null;
  readonly count: number;
  readonly subjectLabel?: string | null;
  readonly categoryId?: string | null;
  readonly categoryLabel?: string | null;
  readonly observedOn?: string | null;
}

export interface InventoryAnalysisDetails {
  readonly completeness: "Complete" | "PartialWithWarnings" | "NotReady" | string;
  readonly snapshotDate: string;
  readonly activityFrom: string;
  readonly activityTo: string;
  readonly branchId?: string | null;
  readonly warehouseId?: string | null;
  readonly expiryHorizonDays?: number | null;
  readonly includeFinancialValues?: boolean | null;
  readonly sourceReadAtUtc: string;
  readonly isolationLevel: string;
  readonly readOnly: boolean;
  readonly populationBoundaryProven: boolean;
  readonly watermarkAvailable: boolean;
  readonly suppressedMetrics: readonly string[];
  readonly metrics: readonly InventoryAnalysisMetric[];
  readonly unavailableSources: readonly string[];
  readonly policyVersion: string;
  /** Persisted business dimensions; absent on results created before this contract. */
  readonly projections?: InventoryAnalysisProjections | null;
}

export type InventoryAnalysisQuantity = string | number;

export interface InventoryAnalysisProjections {
  readonly summary: {
    readonly carryingValueByCurrency: readonly { readonly currencyCode: string; readonly amount: InventoryAnalysisQuantity }[];
    readonly productsWithUncoveredDemand: number;
    readonly productsWithPositiveStockNoObservedConsumption: number;
    readonly nonmovingCarryingValueByCurrency: readonly { readonly currencyCode: string; readonly amount: InventoryAnalysisQuantity }[];
    readonly expiredLotCount: number;
    readonly nearExpiryLotCount: number;
    readonly materialOperationalExceptionCount: number;
  };
  readonly availability: readonly {
    readonly productVariantId: string; readonly productLabel: string; readonly categoryId: string | null; readonly categoryLabel: string | null;
    readonly scopeKind: "Warehouse" | "AuthorizedInventoryScope"; readonly warehouseId: string | null; readonly warehouseLabel: string | null;
    readonly unitCode: string; readonly physicalQuantity: InventoryAnalysisQuantity; readonly reservedQuantity: InventoryAnalysisQuantity;
    readonly freeQuantity: InventoryAnalysisQuantity; readonly confirmedDemandQuantity: InventoryAnalysisQuantity | null;
    readonly uncoveredDemandQuantity: InventoryAnalysisQuantity | null; readonly demandStatus: "Complete" | "Partial" | "Unavailable";
    readonly openSupplyQuantity: InventoryAnalysisQuantity | null; readonly coveredDemandQuantity?: InventoryAnalysisQuantity | null;
    readonly coveredDemandPercentage?: number | null; readonly uncoveredDemandPercentage?: number | null;
  }[];
  readonly movement: readonly {
    readonly productVariantId: string; readonly productLabel: string; readonly categoryId: string | null; readonly categoryLabel: string | null;
    readonly scopeKind: "Warehouse" | "AuthorizedInventoryScope"; readonly warehouseId: string | null; readonly warehouseLabel: string | null;
    readonly unitCode: string; readonly currentStockQuantity: InventoryAnalysisQuantity; readonly grossIssueQuantity: InventoryAnalysisQuantity;
    readonly netEligibleConsumptionQuantity: InventoryAnalysisQuantity; readonly lastEligibleConsumptionDate: string | null;
    readonly coverageDays: number | null; readonly carryingValue: InventoryAnalysisQuantity | null; readonly currencyCode: string | null;
  }[];
  readonly productValues: readonly { readonly productVariantId: string; readonly productLabel: string; readonly categoryId: string | null; readonly categoryLabel: string | null; readonly currencyCode: string; readonly carryingValue: InventoryAnalysisQuantity }[];
  readonly categoryValues: readonly { readonly categoryId: string; readonly categoryLabel: string; readonly currencyCode: string; readonly carryingValue: InventoryAnalysisQuantity }[];
  readonly lotRisks: readonly {
    readonly productVariantId: string; readonly productLabel: string; readonly categoryId: string | null; readonly categoryLabel: string | null;
    readonly warehouseId: string | null; readonly warehouseLabel: string | null; readonly lotId: string; readonly lotNumber: string;
    readonly expiresOn: string; readonly quantity: InventoryAnalysisQuantity; readonly unitCode: string; readonly risk: "Expired" | "NearExpiry";
  }[];
  readonly operationalRisks: readonly {
    readonly productVariantId: string; readonly productLabel: string; readonly warehouseId: string | null; readonly warehouseLabel: string | null;
    readonly lotId: string | null; readonly unitCode: string; readonly quantity: InventoryAnalysisQuantity; readonly status: string;
    readonly kind: "RestrictedStock" | "NegativeStock" | "RepeatedAdjustment" | "InTransit";
  }[];
}

/** Stable row identity for rendering product facts without grouping by translated labels. */
export function inventoryProjectionIdentity(productVariantId: string, scopeKind: string, warehouseId: string | null, unitCode: string, lotId?: string | null): string {
  return [productVariantId, scopeKind, warehouseId ?? "authorized-scope", unitCode, lotId ?? ""].join("|");
}

export function inventoryProductDisplayName(
  localized: { readonly nameAr?: string | null; readonly nameEn?: string | null; readonly displayName?: string | null } | undefined,
  savedLabel: string,
  language: string
): string {
  const languageName = language.startsWith("ar") ? localized?.nameAr : localized?.nameEn;
  return languageName?.trim() || localized?.displayName?.trim() || savedLabel;
}

export function inventoryExpiryRecommendationRisk(
  recommendation: Pick<InventoryAnalysisRecommendation, "lotId" | "productVariantId">,
  lotRisks: InventoryAnalysisProjections["lotRisks"] | undefined
): "Expired" | "NearExpiry" | null {
  if (!recommendation.lotId || !lotRisks) return null;
  return lotRisks.find((risk) => risk.lotId === recommendation.lotId &&
    (!recommendation.productVariantId || risk.productVariantId === recommendation.productVariantId))?.risk ?? null;
}

/** Signed calendar-day distance from the persisted analysis snapshot to expiry. */
export function inventoryDaysUntilExpiryAtSnapshot(expiresOn: string, snapshotDate: string): number | null {
  const expiry = Date.parse(`${expiresOn}T00:00:00.000Z`);
  const snapshot = Date.parse(`${snapshotDate}T00:00:00.000Z`);
  if (!Number.isFinite(expiry) || !Number.isFinite(snapshot)) return null;
  return Math.round((expiry - snapshot) / 86_400_000);
}

/** Compares persisted base-ten values without converting the ranked amounts to binary floats. */
export function compareInventoryDecimal(left: string | number, right: string | number): number {
  const parse = (value: string | number) => {
    const match = /^([+-]?)(\d+)(?:\.(\d+))?$/.exec(String(value).trim());
    if (!match) return null;
    const integer = match[2]!.replace(/^0+(?=\d)/, "");
    const fraction = (match[3] ?? "").replace(/0+$/, "");
    const zero = integer === "0" && fraction.length === 0;
    return { negative: match[1] === "-" && !zero, integer, fraction };
  };
  const a = parse(left);
  const b = parse(right);
  if (!a || !b) return Number(left) - Number(right);
  if (a.negative !== b.negative) return a.negative ? -1 : 1;
  const sign = a.negative ? -1 : 1;
  if (a.integer.length !== b.integer.length) return (a.integer.length < b.integer.length ? -1 : 1) * sign;
  if (a.integer !== b.integer) return (a.integer < b.integer ? -1 : 1) * sign;
  const fractionLength = Math.max(a.fraction.length, b.fraction.length);
  const leftFraction = a.fraction.padEnd(fractionLength, "0");
  const rightFraction = b.fraction.padEnd(fractionLength, "0");
  return (leftFraction === rightFraction ? 0 : leftFraction < rightFraction ? -1 : 1) * sign;
}

export interface InventoryAnalysisResult {
  readonly runId: string;
  readonly code: typeof INVENTORY_INTELLIGENCE_CODE;
  readonly definitionVersion: number;
  readonly cutoffDate: string;
  readonly warnings: readonly string[];
  readonly publishedAt: string;
  readonly inventory?: InventoryAnalysisDetails | null;
}

export interface InventoryAnalysisEvidence {
  readonly evidenceType: string;
  readonly sourceReference: string;
  readonly dueDate?: string | null;
  readonly currency: string;
  readonly openAmount: string | number;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly sourceItemId?: string | null;
  readonly sourceType?: string | null;
  readonly quantity?: string | number | null;
  readonly unitCode?: string | null;
  readonly warehouseLabel?: string | null;
}

export interface InventoryAnalysisEvidencePage {
  readonly items: readonly InventoryAnalysisEvidence[];
  readonly nextCursor?: string | null;
}

export interface InventoryAnalysisRecommendation {
  readonly id: string;
  readonly ruleCode: string;
  readonly status: string;
  readonly priority: string;
  readonly version: number;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly subjectLabel?: string | null;
  readonly ownerFunction?: string | null;
  readonly suggestedAction?: string | null;
  readonly quantity?: string | number | null;
  readonly unitCode?: string | null;
  readonly amount?: string | number | null;
  readonly currency?: string | null;
  readonly evidenceReferences?: readonly string[] | null;
  readonly categoryId?: string | null;
  readonly categoryLabel?: string | null;
  readonly productVariantId?: string | null;
  readonly warehouseId?: string | null;
  readonly lotId?: string | null;
  readonly sourceType?: string | null;
  readonly sourceItemId?: string | null;
}

export type InventoryAnalysisRecommendationDecision = "Accepted" | "Rejected" | "Deferred";

export interface InventoryAnalysisFilters {
  readonly legalEntityId: string;
  readonly branchId: string | null;
  readonly warehouseId: string | null;
  readonly asOfDate: string;
  readonly fromDate: string;
  readonly toDate: string;
  readonly expiryHorizonDays: number;
  readonly includeFinancialValues: boolean;
}

export function inventoryAnalysisRequestSignature(request: InventoryAnalysisRunRequest): string {
  return JSON.stringify([
    request.legalEntityId,
    request.branchId,
    request.warehouseId,
    request.asOfDate,
    request.fromDate,
    request.toDate,
    request.expiryHorizonDays,
    request.includeFinancialValues
  ]);
}

/** Missing echoed request fields mean compatibility is unknown, never assumed. */
export function isExactInventoryAnalysisMatch(
  run: InventoryAnalysisRun,
  result: InventoryAnalysisResult,
  filters: InventoryAnalysisFilters
): boolean {
  const details = result.inventory;
  const echoedAsOfDate = run.asOfDate ?? details?.snapshotDate;
  const echoedExpiryHorizon = run.expiryHorizonDays ?? details?.expiryHorizonDays;
  const echoedFinancialVisibility = run.includeFinancialValues ?? details?.includeFinancialValues;
  return Boolean(
    run.code === INVENTORY_INTELLIGENCE_CODE &&
      run.legalEntityId === filters.legalEntityId &&
      run.branchId === filters.branchId &&
      run.warehouseId === filters.warehouseId &&
      run.fromDate === filters.fromDate &&
      run.toDate === filters.toDate &&
      echoedAsOfDate === filters.asOfDate &&
      echoedExpiryHorizon === filters.expiryHorizonDays &&
      echoedFinancialVisibility === filters.includeFinancialValues &&
      result.runId === run.id &&
      details?.snapshotDate === filters.asOfDate &&
      details.activityFrom === filters.fromDate &&
      details.activityTo === filters.toDate &&
      details.branchId === filters.branchId &&
      details.warehouseId === filters.warehouseId &&
      details.expiryHorizonDays === filters.expiryHorizonDays &&
      details.includeFinancialValues === filters.includeFinancialValues &&
      details.completeness !== "NotReady"
  );
}

function entityOptions(legalEntityId: string, extra: Partial<RequestOptions> = {}, signal?: AbortSignal): RequestOptions {
  return {
    ...extra,
    ...(signal ? { signal } : {}),
    headers: { ...(extra.headers ?? {}), "X-Legal-Entity-Id": legalEntityId }
  };
}

export function buildInventoryAnalysisHistoryQuery(legalEntityId: string, branchId?: string | null, cursor?: string | null): string {
  const query = new URLSearchParams({ legalEntityId, code: INVENTORY_INTELLIGENCE_CODE, pageSize: "20" });
  if (branchId) query.set("branchId", branchId);
  if (cursor) query.set("cursor", cursor);
  return query.toString();
}

export const inventoryIntelligenceApi = {
  startRun(request: InventoryAnalysisRunRequest, idempotencyKey = generateKey(), signal?: AbortSignal) {
    return httpClient<{ readonly runId: string; readonly existing: boolean; readonly status: string }>(
      "/api/v1/analysis/runs",
      entityOptions(request.legalEntityId, { method: "POST", body: JSON.stringify(request), idempotencyKey }, signal)
    );
  },
  runs(legalEntityId: string, branchId?: string | null, cursor?: string | null, signal?: AbortSignal) {
    const query = buildInventoryAnalysisHistoryQuery(legalEntityId, branchId, cursor);
    return httpClient<InventoryAnalysisRunPage>(`/api/v1/analysis/runs?${query}`, entityOptions(legalEntityId, {}, signal));
  },
  latestRun(request: {
    readonly legalEntityId: string;
    readonly branchId: string | null;
    readonly warehouseId: string | null;
    readonly includeFinancialValues: boolean;
    readonly expiryHorizonDays?: number;
    readonly fromDate?: string;
    readonly toDate?: string;
  }, signal?: AbortSignal) {
    const query = new URLSearchParams({
      legalEntityId: request.legalEntityId,
      includeFinancialValues: String(request.includeFinancialValues)
    });
    if (request.branchId) query.set("branchId", request.branchId);
    if (request.warehouseId) query.set("warehouseId", request.warehouseId);
    if (request.expiryHorizonDays !== undefined) query.set("expiryHorizonDays", String(request.expiryHorizonDays));
    if (request.fromDate) query.set("fromDate", request.fromDate);
    if (request.toDate) query.set("toDate", request.toDate);
    return httpClient<InventoryAnalysisRun | null>(`/api/v1/analysis/inventory-intelligence/latest?${query}`,
      entityOptions(request.legalEntityId, {}, signal));
  },
  status(runId: string, legalEntityId: string, signal?: AbortSignal) {
    return httpClient<InventoryAnalysisRun>(`/api/v1/analysis/runs/${encodeURIComponent(runId)}`, entityOptions(legalEntityId, {}, signal));
  },
  result(runId: string, legalEntityId: string, signal?: AbortSignal) {
    return httpClient<InventoryAnalysisResult>(`/api/v1/analysis/runs/${encodeURIComponent(runId)}/result`, entityOptions(legalEntityId, {}, signal));
  },
  recommendations(runId: string, legalEntityId: string, signal?: AbortSignal) {
    return httpClient<readonly InventoryAnalysisRecommendation[]>(`/api/v1/analysis/runs/${encodeURIComponent(runId)}/recommendations`, entityOptions(legalEntityId, {}, signal));
  },
  evidence(runId: string, legalEntityId: string, cursor?: string | null, signal?: AbortSignal) {
    const query = new URLSearchParams({ pageSize: "50" });
    if (cursor) query.set("cursor", cursor);
    return httpClient<InventoryAnalysisEvidencePage>(`/api/v1/analysis/runs/${encodeURIComponent(runId)}/evidence?${query}`, entityOptions(legalEntityId, {}, signal));
  },
  reviewRecommendation(recommendationId: string, legalEntityId: string, decision: InventoryAnalysisRecommendationDecision, expectedVersion: number, idempotencyKey = generateKey()) {
    return httpClient<void>(`/api/v1/analysis/recommendations/${encodeURIComponent(recommendationId)}/review`, entityOptions(legalEntityId, {
      method: "POST",
      body: JSON.stringify({ decision, expectedVersion }),
      idempotencyKey
    }));
  }
};

export const INVENTORY_METRIC_LABEL_KEYS: Readonly<Record<string, string>> = {
  "physical-stock": "metrics.physicalStock",
  "category.physical-stock": "metrics.physicalStock",
  "reserved-stock": "metrics.reservedStock",
  "category.reserved-stock": "metrics.reservedStock",
  "available-stock": "metrics.availableStock",
  "category.available-stock": "metrics.availableStock",
  "stock-status.qualityhold": "metrics.qualityHold",
  "stock-status.quarantine": "metrics.quarantine",
  "stock-status.damaged": "metrics.damaged",
  "stock-status.returnsinspection": "metrics.returnsInspection",
  "stock-status.blocked": "metrics.blocked",
  "stock-status.scrappending": "metrics.scrapPending",
  "stock-status.intransit": "metrics.inTransit",
  "expired-positive-stock": "metrics.expiredStock",
  "negative-stock-incidents": "metrics.negativeStockIncidents",
  "observed-issues": "metrics.observedIssues",
  "observed-issues-by-product": "metrics.observedIssues",
  "issue-movement-frequency": "metrics.issueMovementFrequency",
  "last-eligible-consumption": "metrics.lastEligibleConsumption",
  "adjustment-operation-count": "metrics.adjustmentOperationCount",
  "adjusted-quantity-by-product": "metrics.observedAdjustments",
  "observed-returns": "metrics.observedReturns",
  "observed-adjustments": "metrics.observedAdjustments",
    "days-coverage": "metrics.daysCoverage",
  "category.confirmed-demand": "metrics.confirmedDemand",
  "category.reserved-demand": "metrics.reservedDemand",
  "category.uncovered-demand": "metrics.uncoveredDemand",
  "category.unallocated-confirmed-demand": "metrics.unallocatedConfirmedDemand",
  "category.carrying-value": "metrics.carryingValue",
  "carrying-value": "metrics.carryingValue",
  "carrying-value-by-product": "metrics.carryingValueByProduct",
  "observed-value-share": "metrics.observedValueShare",
  "confirmed-demand": "metrics.confirmedDemand",
  "reserved-confirmed-demand": "metrics.reservedDemand",
  "uncovered-demand": "metrics.uncoveredDemand",
  "unallocated-confirmed-demand": "metrics.unallocatedConfirmedDemand",
  "open-purchase-order-supply": "metrics.openPurchaseOrderSupply"
};

export const INVENTORY_RULE_ROUTE: Readonly<Record<string, string>> = {
  "shortage.review": "/inventory/balances",
  "negative-stock.review": "/inventory/movements",
  "expiry.review": "/inventory/traceability",
  "restricted.stock.review": "/inventory/balances",
  "transfer.custody.review": "/inventory/transfers",
  "reservation.review": "/inventory?view=reservations",
    "nonmoving.capital.review": "/inventory/movements",
    "purchase.open-order.review": "/purchasing/orders",
    "purchase.need.review": "/purchasing/orders",
    "purchase.duplicate.review": "/purchasing/orders",
    "redistribution.review": "/inventory/transfers",
    "adjustment.pattern.review": "/inventory/adjustments"
};

export function canOpenInventoryRuleRoute(ruleCode: string, can: (permission: string) => boolean): boolean {
  switch (ruleCode) {
    case "negative-stock.review":
    case "nonmoving.capital.review":
      return can("inventory.history.read");
    case "expiry.review":
      return can("inventory.traceability.manage");
    case "transfer.custody.review":
      return ["inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive"].some(can);
    case "shortage.review":
    case "restricted.stock.review":
    case "reservation.review":
      return can("inventory.stock.read");
    case "adjustment.pattern.review":
      return ["inventory.adjustment.create", "inventory.adjustment.approve", "inventory.adjustment.post"].some(can);
    case "purchase.open-order.review":
    case "purchase.need.review":
    case "purchase.duplicate.review":
      return can("purchasing.po.read") || can("purchasing.po.create") || can("purchasing.po.edit");
    case "redistribution.review":
      return ["inventory.transfer.create", "inventory.transfer.ship", "inventory.transfer.receive"].some(can);
    default:
      return false;
  }
}
