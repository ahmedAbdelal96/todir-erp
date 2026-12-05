import { ApiError } from "../../../core/api/http-client.ts";
import type {
  AnalysisEvidence,
  AnalysisRecommendation,
  SalesAnalysisCoverage,
  SalesAnalysisDetails,
  SalesAnalysisDimension,
  SalesDateBasis
} from "../services/sales-intelligence-api.ts";

export interface SalesAnalysisPermissions {
  readonly canReadCatalog: boolean;
  readonly canCreateRun: boolean;
  readonly canCancelRun: boolean;
  readonly canReadHistory: boolean;
  readonly canReadResult: boolean;
  readonly canReadEvidence: boolean;
  readonly canReadRecommendations: boolean;
  readonly canReviewRecommendations: boolean;
}

export type SalesBranchScopeMode = "all" | "activeBranch";

export interface SalesBranchScopeResolution {
  readonly authorizedBranches: ReadonlyArray<{ readonly id: string; readonly legalEntityId: string; readonly code: string; readonly name: string }>;
  readonly hasMeaningfulChoice: boolean;
  readonly effectiveBranchId: string | null;
  readonly initialMode: SalesBranchScopeMode;
}

export function resolveSalesBranchScope(
  branches: ReadonlyArray<{ readonly id: string; readonly legalEntityId: string; readonly code: string; readonly name: string }>,
  legalEntityId: string,
  activeBranchId: string | null | undefined,
  mode: SalesBranchScopeMode = "activeBranch"
): SalesBranchScopeResolution {
  const authorizedBranches = branches.filter((branch) => branch.legalEntityId === legalEntityId);
  const hasMeaningfulChoice = authorizedBranches.length > 1;
  const effectiveBranchId = hasMeaningfulChoice
    ? mode === "activeBranch" ? activeBranchId ?? null : null
    : authorizedBranches[0]?.id ?? activeBranchId ?? null;
  return {
    authorizedBranches,
    hasMeaningfulChoice,
    effectiveBranchId,
    initialMode: activeBranchId && hasMeaningfulChoice ? "activeBranch" : "all"
  };
}

export function resolveSalesAnalysisPermissions(
  hasPermission: (code: string) => boolean,
  isReadOnlyMode: boolean
): SalesAnalysisPermissions {
  const canReadCatalog = hasPermission("analysis.catalog.read");
  const canCreateRun = !isReadOnlyMode && hasPermission("analysis.sales-intelligence.run.create");
  const canCancelRun = !isReadOnlyMode && hasPermission("analysis.sales-intelligence.run.cancel");
  const canReadHistory = hasPermission("analysis.sales-intelligence.history.read");
  const canReadResult = hasPermission("analysis.sales-intelligence.result.read");
  const canReadEvidence = hasPermission("analysis.sales-intelligence.evidence.read");
  const canReadRecommendations = hasPermission("analysis.sales-intelligence.recommendation.read");
  const canReviewRecommendations = !isReadOnlyMode && hasPermission("analysis.sales-intelligence.recommendation.review");

  return {
    canReadCatalog,
    canCreateRun,
    canCancelRun,
    canReadHistory,
    canReadResult,
    canReadEvidence,
    canReadRecommendations,
    canReviewRecommendations
  };
}

export type SalesAnalysisErrorCategory =
  | "forbidden"
  | "notFound"
  | "validation"
  | "partyFilterUnsupported"
  | "invalidDateBasis"
  | "invalidPeriod"
  | "processingPaused"
  | "admissionCapacity"
  | "cursorInvalid"
  | "uncertainSubmission"
  | "conflict"
  | "network"
  | "server";

export interface ClassifiedSalesError {
  readonly category: SalesAnalysisErrorCategory;
  readonly code?: string | undefined;
  readonly canRecoverSubmission: boolean;
  readonly isPermanentValidation: boolean;
}

export function classifySalesAnalysisError(error: unknown): ClassifiedSalesError {
  if (error instanceof ApiError) {
    const code = error.problemDetails?.code ?? undefined;
    if (error.status === 401 || error.status === 403) {
      return { category: "forbidden", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (error.status === 404) {
      return { category: "notFound", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (code === "analysis.processing_paused") {
      return { category: "processingPaused", code, canRecoverSubmission: false, isPermanentValidation: false };
    }
    if (code === "analysis.admission_capacity" || error.status === 429) {
      return { category: "admissionCapacity", code, canRecoverSubmission: false, isPermanentValidation: false };
    }
    if (code === "analysis.cursor_invalid") {
      return { category: "cursorInvalid", code, canRecoverSubmission: false, isPermanentValidation: false };
    }
    if (code === "analysis.sales_party_filter_unsupported") {
      return { category: "partyFilterUnsupported", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (code === "analysis.sales_invalid_date_basis") {
      return { category: "invalidDateBasis", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (code === "analysis.sales_invalid_period") {
      return { category: "invalidPeriod", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (error.status === 400 || error.status === 422) {
      return { category: "validation", code, canRecoverSubmission: false, isPermanentValidation: true };
    }
    if (error.status === 409) {
      return { category: "conflict", code, canRecoverSubmission: false, isPermanentValidation: false };
    }
    if (error.status >= 500 || error.status === 0) {
      return { category: "uncertainSubmission", code, canRecoverSubmission: true, isPermanentValidation: false };
    }
  }
  if (error instanceof TypeError) {
    return { category: "network", canRecoverSubmission: true, isPermanentValidation: false };
  }
  return { category: "server", canRecoverSubmission: false, isPermanentValidation: false };
}

export type SalesRunFailureKind =
  | "processingPaused"
  | "admissionCapacity"
  | "datasetLimit"
  | "sourceUnavailable"
  | "duplicateIdentityConflict"
  | "cancelled"
  | "generic";

export function classifySalesRunFailureCode(failureCode?: string | null): SalesRunFailureKind {
  switch (failureCode) {
    case "analysis.processing_paused":
      return "processingPaused";
    case "analysis.admission_capacity":
      return "admissionCapacity";
    case "analysis.dataset_limit_exceeded":
    case "analysis.sales_dataset_limit_exceeded":
    case "analysis.sales_population_limit":
    case "analysis.dataset_limit_reached":
      return "datasetLimit";
    case "analysis.source_unavailable":
    case "analysis.sales_source_unavailable":
      return "sourceUnavailable";
    case "analysis.sales_duplicate_identity_conflict":
      return "duplicateIdentityConflict";
    case "analysis.cancelled":
      return "cancelled";
    default:
      return "generic";
  }
}

export interface PendingSalesRunSubmission {
  readonly signature: string;
  readonly idempotencyKey: string;
  readonly createdAt: string;
  readonly legalEntityId: string;
  readonly branchId?: string | null;
  readonly fromDate: string;
  readonly toDate: string;
  readonly dateBasis: SalesDateBasis;
  readonly persistedToSession: boolean;
}

const STORAGE_PREFIX = "todir:sales-intelligence:pending-run:";
const memoryFallbackStore = new Map<string, PendingSalesRunSubmission>();

function storageKey(tenantId: string, legalEntityId: string, actorId: string): string {
  return `${STORAGE_PREFIX}${tenantId}:${legalEntityId}:${actorId}`;
}

export function buildSalesRunRequestSignature(params: {
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly branchId?: string | null | undefined;
  readonly fromDate: string;
  readonly toDate: string;
  readonly dateBasis: SalesDateBasis;
}): string {
  return JSON.stringify([
    params.tenantId,
    params.legalEntityId,
    params.branchId ?? "",
    params.fromDate,
    params.toDate,
    params.dateBasis
  ]);
}

export function savePendingSalesSubmission(
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  submission: Omit<PendingSalesRunSubmission, "persistedToSession">
): PendingSalesRunSubmission {
  const key = storageKey(tenantId, legalEntityId, actorId);
  try {
    if (typeof window !== "undefined" && window.sessionStorage) {
      const persisted: PendingSalesRunSubmission = { ...submission, persistedToSession: true };
      window.sessionStorage.setItem(key, JSON.stringify(persisted));
      memoryFallbackStore.set(key, persisted);
      return persisted;
    }
  } catch {
    // Session storage unavailable or blocked
  }
  const memoryOnly: PendingSalesRunSubmission = { ...submission, persistedToSession: false };
  memoryFallbackStore.set(key, memoryOnly);
  return memoryOnly;
}

export function readPendingSalesSubmission(
  tenantId: string,
  legalEntityId: string,
  actorId: string
): PendingSalesRunSubmission | null {
  const key = storageKey(tenantId, legalEntityId, actorId);
  try {
    if (typeof window !== "undefined" && window.sessionStorage) {
      const raw = window.sessionStorage.getItem(key);
      if (raw) {
        const parsed = JSON.parse(raw) as PendingSalesRunSubmission;
        if (parsed && parsed.idempotencyKey && parsed.signature) {
          return { ...parsed, persistedToSession: true };
        }
      }
    }
  } catch {
    // Fallback to memory store
  }
  return memoryFallbackStore.get(key) ?? null;
}

export function clearPendingSalesSubmission(
  tenantId: string,
  legalEntityId: string,
  actorId: string
): void {
  const key = storageKey(tenantId, legalEntityId, actorId);
  memoryFallbackStore.delete(key);
  try {
    if (typeof window !== "undefined" && window.sessionStorage) {
      window.sessionStorage.removeItem(key);
    }
  } catch {
    // Ignore
  }
}

export function getStableEvidenceIdentity(item: AnalysisEvidence): string {
  if (item.sourceType && item.sourceItemId) {
    return `${item.sourceType}|${item.sourceItemId}`;
  }
  if (item.sourceItemId) {
    return `${item.evidenceType}|${item.sourceItemId}`;
  }
  return `${item.evidenceType}|${item.sourceReference}|${item.analysisPeriod ?? ""}`;
}

export function deduplicateByStableKey<T>(
  items: readonly T[],
  keyFn: (item: T) => string
): T[] {
  const seen = new Set<string>();
  const result: T[] = [];
  for (const item of items) {
    const key = keyFn(item);
    if (!seen.has(key)) {
      seen.add(key);
      result.push(item);
    }
  }
  return result;
}

export interface EvidenceResolutionResult {
  readonly resolved: readonly AnalysisEvidence[];
  readonly unresolvedRefs: readonly string[];
}

export function resolveEvidenceForRecommendation(
  recommendation: AnalysisRecommendation,
  evidenceItems: readonly AnalysisEvidence[]
): EvidenceResolutionResult {
  const byReference = new Map<string, AnalysisEvidence>();
  const byIdentity = new Map<string, AnalysisEvidence>();

  for (const ev of evidenceItems) {
    if (ev.sourceReference) {
      byReference.set(ev.sourceReference, ev);
    }
    byIdentity.set(getStableEvidenceIdentity(ev), ev);
  }

  const resolved: AnalysisEvidence[] = [];
  const unresolvedRefs: string[] = [];

  for (const ref of recommendation.evidenceReferences) {
    const match = byReference.get(ref) ?? byIdentity.get(ref);
    if (match) {
      resolved.push(match);
    } else {
      unresolvedRefs.push(ref);
    }
  }

  return {
    resolved: deduplicateByStableKey(resolved, getStableEvidenceIdentity),
    unresolvedRefs
  };
}

export function isUuidLike(value: string): boolean {
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value.trim());
}

export function resolveDimensionLabel(
  dimension: Pick<SalesAnalysisDimension, "dimension" | "identity">,
  locale: "ar" | "en",
  options: {
    readonly channelLabel?: (channel: string) => string;
    readonly unattributedCustomerLabel: string;
    readonly unattributedProductLabel: string;
    readonly branchlessLabel: string;
    readonly historicalCustomerPrefix: string;
    readonly historicalProductPrefix: string;
    readonly historicalBranchPrefix: string;
  }
): string {
  void locale;
  const id = dimension.identity;
  if (dimension.dimension === "channel") {
    return options.channelLabel ? options.channelLabel(id) : id;
  }
  if (dimension.dimension === "customer") {
    if (id === "unattributed-customer") {
      return options.unattributedCustomerLabel;
    }
    return options.historicalCustomerPrefix;
  }
  if (dimension.dimension === "product") {
    if (id === "unattributed-product") {
      return options.unattributedProductLabel;
    }
    return options.historicalProductPrefix;
  }
  if (dimension.dimension === "branch") {
    if (id === "branchless") {
      return options.branchlessLabel;
    }
    return options.historicalBranchPrefix;
  }
  return isUuidLike(id) ? id.slice(0, 8).toUpperCase() : id;
}

export type RecommendationsAvailabilityState =
  | "disabled"
  | "suppressed"
  | "empty"
  | "populated";

export function classifyRecommendationsState(
  details: SalesAnalysisDetails | null | undefined,
  warnings: readonly string[],
  recommendationCount: number
): RecommendationsAvailabilityState {
  if (recommendationCount > 0) {
    return "populated";
  }
  if (
    details?.recommendationPolicyVersion === "disabled" ||
    warnings.includes("analysis.sales_recommendations_suppressed_policy_disabled")
  ) {
    return "disabled";
  }
  if (
    warnings.includes("analysis.sales_recommendations_suppressed_incomplete_sources") ||
    warnings.includes("analysis.sales_recommendations_suppressed_policy_missing")
  ) {
    return "suppressed";
  }
  return "empty";
}

export type OverallReliabilityStatus = "Complete" | "PartialWithWarnings" | "NotReady";

export function classifySourceReliability(
  coverage: readonly SalesAnalysisCoverage[] | undefined,
  warnings: readonly string[]
): OverallReliabilityStatus {
  if (!coverage || coverage.length === 0) {
    return "NotReady";
  }
  if (coverage.some((c) => c.status === "NotReady")) {
    return "NotReady";
  }
  if (
    coverage.some((c) => c.status !== "Complete" || !c.populationBoundaryProven) ||
    warnings.some((w) => w.includes("reconciliation_failed") || w.includes("required_source_missing"))
  ) {
    return "PartialWithWarnings";
  }
  return "Complete";
}

export interface PeriodComparisonPreview {
  readonly comparisonFrom: string;
  readonly comparisonTo: string;
  readonly dayCount: number;
}

export function computePreviousPeriodPreview(
  fromDate: string,
  toDate: string
): PeriodComparisonPreview | null {
  if (!fromDate || !toDate) return null;
  const fromMs = Date.parse(`${fromDate}T00:00:00Z`);
  const toMs = Date.parse(`${toDate}T00:00:00Z`);
  if (!Number.isFinite(fromMs) || !Number.isFinite(toMs) || toMs < fromMs) {
    return null;
  }
  const dayMs = 86_400_000;
  const dayCount = Math.round((toMs - fromMs) / dayMs) + 1;
  const compToMs = fromMs - dayMs;
  const compFromMs = compToMs - (dayCount - 1) * dayMs;
  return {
    comparisonFrom: new Date(compFromMs).toISOString().slice(0, 10),
    comparisonTo: new Date(compToMs).toISOString().slice(0, 10),
    dayCount
  };
}
