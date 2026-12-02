import type { CapabilitySet } from "../../../core/runtime/capabilities.ts";
import type { PermissionSet } from "../../../core/runtime/permissions.ts";
import {
  evaluateEffectivePermissionCondition,
  isModuleReadOnly as isEffectiveModuleReadOnly,
  type EffectiveAccess
} from "../../../core/runtime/effective-access.ts";
import { ApiError } from "../../../core/api/http-client.ts";
import type {
  AnalysisEvidence,
  AnalysisMetric,
  AnalysisRecommendation
} from "../services/collections-analysis-api.ts";

/** Returns today's date in YYYY-MM-DD using the user's local calendar, never UTC. */
export function getLocalIsoDate(date: Date = new Date()): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

/**
 * Computes the canonical pipe-separated evidence identity matching the backend's
 * `CollectionsAnalysisEvidenceIdentity.For(sourceType, sourceItemId)` (`sourceType|sourceItemId`).
 */
export function getStableEvidenceIdentity(evidence: AnalysisEvidence): string | null {
  if (evidence.sourceType && evidence.sourceItemId) {
    return `${evidence.sourceType}|${evidence.sourceItemId}`;
  }
  return null;
}

export interface EvidenceResolutionResult {
  readonly status: "resolved" | "incomplete";
  readonly items: readonly AnalysisEvidence[];
  readonly missingReferences: readonly string[];
  readonly isLegacyMatch: boolean;
}

/**
 * Resolves supporting evidence for a recommendation with fail-closed canonical matching:
 * - When `evidenceReferences` are present, matches strictly by `sourceType|sourceItemId`.
 *   Never falls back to party name or display reference.
 * - Legacy fallback by `sourceReference` is used ONLY when `evidenceReferences` are absent,
 *   the complete bounded population has been examined (`isCompletePopulation === true`),
 *   and the match is unambiguous (exactly 1 candidate).
 */
export function resolveEvidenceForRecommendation(
  recommendation: AnalysisRecommendation,
  evidenceList: readonly AnalysisEvidence[],
  isCompletePopulation = true
): EvidenceResolutionResult {
  const refs = recommendation.evidenceReferences;
  if (refs && refs.length > 0) {
    const byCanonicalId = new Map<string, AnalysisEvidence>();
    for (const ev of evidenceList) {
      const id = getStableEvidenceIdentity(ev);
      if (id) {
        byCanonicalId.set(id, ev);
      }
    }

    const matched: AnalysisEvidence[] = [];
    const missingReferences: string[] = [];
    for (const ref of refs) {
      const found = byCanonicalId.get(ref);
      if (found) {
        matched.push(found);
      } else {
        missingReferences.push(ref);
      }
    }

    return {
      status: missingReferences.length === 0 ? "resolved" : "incomplete",
      items: matched,
      missingReferences,
      isLegacyMatch: false
    };
  }

  // Legacy snapshot without explicit evidenceReferences: allow unambiguous match only
  // after the complete bounded evidence population has been examined.
  if (recommendation.sourceReference && isCompletePopulation) {
    const candidates = evidenceList.filter((ev) => {
      if (ev.sourceReference !== recommendation.sourceReference) return false;
      if (recommendation.partyId && ev.partyId) {
        return ev.partyId === recommendation.partyId;
      }
      return true;
    });
    if (candidates.length === 1) {
      return {
        status: "resolved",
        items: candidates,
        missingReferences: [],
        isLegacyMatch: true
      };
    }
  }

  return {
    status: "incomplete",
    items: [],
    missingReferences: [],
    isLegacyMatch: true
  };
}

export interface CustomerSummaryCount {
  readonly knownCount: number;
  readonly unidentifiedCount: number;
}

/**
 * Counts distinct affected customers strictly by authoritative `partyId`.
 * Display names (`partyLabel`) are never treated as stable customer identities.
 * Recommendations without a stable `partyId` are counted separately as unidentified.
 */
export function summarizeRecommendationCustomers(
  recommendations: readonly AnalysisRecommendation[]
): CustomerSummaryCount {
  const seenPartyIds = new Set<string>();
  let unidentifiedCount = 0;

  for (const item of recommendations) {
    const partyId = item.partyId?.trim();
    if (partyId) {
      seenPartyIds.add(partyId);
    } else {
      unidentifiedCount += 1;
    }
  }

  return {
    knownCount: seenPartyIds.size,
    unidentifiedCount
  };
}

/**
 * Merges cursor-keyed pages in order without duplicating rows when an earlier page refetches.
 */
export function mergeCursorPages<T>(
  pages: ReadonlyMap<string, readonly T[]>,
  cursorOrder: readonly string[]
): readonly T[] {
  const merged: T[] = [];
  for (const key of cursorOrder) {
    const pageItems = pages.get(key);
    if (pageItems) {
      merged.push(...pageItems);
    }
  }
  return merged;
}

export function isModuleReadOnly(
  capabilities: CapabilitySet | undefined,
  effectiveAccess?: EffectiveAccess
): boolean {
  if (effectiveAccess) {
    return (
      isEffectiveModuleReadOnly(effectiveAccess, "analysis") ||
      isEffectiveModuleReadOnly(effectiveAccess, "subledger")
    );
  }
  if (!capabilities) return false;
  return capabilities.isReadOnly("analysis") || capabilities.isReadOnly("subledger");
}

export interface AnalysisPermissionFlags {
  readonly canCreateRun: boolean;
  readonly canReadOwn: boolean;
  readonly canReadHistory: boolean;
  readonly canReadResult: boolean;
  readonly canReadEvidence: boolean;
  readonly canReadRecommendations: boolean;
  readonly canReview: boolean;
  readonly canCancel: boolean;
  readonly canReadSubledger: boolean;
  readonly fingerprint: string;
}

/**
 * Evaluates all Analysis permissions fail-closed (`?? false`) using the authoritative
 * `effectiveAccess` projection when present, or `PermissionSet` in isolated renders.
 */
export function resolveAnalysisPermissions(
  permissions: PermissionSet | undefined,
  effectiveAccess?: EffectiveAccess
): AnalysisPermissionFlags {
  const has = (code: string): boolean => {
    if (effectiveAccess) {
      return evaluateEffectivePermissionCondition(code, effectiveAccess, true);
    }
    return permissions?.hasPermission(code) ?? false;
  };
  const flags = {
    canCreateRun: has("analysis.run.create"),
    canReadOwn: has("analysis.run.read_own"),
    canReadHistory: has("analysis.history.read"),
    canReadResult: has("analysis.result.read"),
    canReadEvidence: has("analysis.evidence.read"),
    canReadRecommendations: has("analysis.recommendation.read"),
    canReview: has("analysis.recommendation.review"),
    canCancel: has("analysis.run.cancel"),
    canReadSubledger: has("subledger.read")
  };
  const fingerprint = [
    flags.canCreateRun,
    flags.canReadOwn,
    flags.canReadHistory,
    flags.canReadResult,
    flags.canReadEvidence,
    flags.canReadRecommendations,
    flags.canReview,
    flags.canCancel,
    flags.canReadSubledger
  ]
    .map((v) => (v ? "1" : "0"))
    .join("");
  return { ...flags, fingerprint };
}

export type AnalysisErrorKind =
  | "none"
  | "unauthorized"
  | "unavailable"
  | "conflict"
  | "idempotency_conflict"
  | "processing_paused"
  | "admission_capacity"
  | "cursor_invalid"
  | "dataset_limit_reached"
  | "module_unavailable"
  | "service_unavailable"
  | "network";

export function classifyAnalysisApiError(error: unknown): AnalysisErrorKind {
  if (!error) return "none";
  if (error instanceof ApiError) {
    const code = error.problemDetails?.code;
    if (code === "analysis.processing_paused") return "processing_paused";
    if (code === "analysis.admission_capacity") return "admission_capacity";
    if (code === "analysis.idempotency_conflict") return "idempotency_conflict";
    if (code === "analysis.cursor_invalid") return "cursor_invalid";
    if (code === "analysis.dataset_limit_reached") return "dataset_limit_reached";
    if (code === "analysis.module_unavailable" || code === "module.lifecycle_unavailable") {
      return "module_unavailable";
    }
    if (error.status === 401 || error.status === 403) return "unauthorized";
    if (error.status === 404) return "unavailable";
    if (error.status === 409) return "conflict";
    if (error.status === 503) return "service_unavailable";
  }
  return "network";
}

export function classifyApiError(
  error: unknown
): "unauthorized" | "unavailable" | "conflict" | "network" | "none" {
  const kind = classifyAnalysisApiError(error);
  if (kind === "none") return "none";
  if (kind === "unauthorized") return "unauthorized";
  if (kind === "unavailable") return "unavailable";
  if (kind === "conflict" || kind === "idempotency_conflict") return "conflict";
  return "network";
}

export type RunFailureReasonKey =
  | "dataset_limit_reached"
  | "source_unavailable"
  | "processing_paused"
  | "module_unavailable"
  | "generic";

export function classifyRunFailureCode(failureCode?: string | null): RunFailureReasonKey {
  switch (failureCode) {
    case "analysis.dataset_limit_reached":
      return "dataset_limit_reached";
    case "analysis.source_unavailable":
      return "source_unavailable";
    case "analysis.processing_paused":
      return "processing_paused";
    case "analysis.module_unavailable":
      return "module_unavailable";
    default:
      return "generic";
  }
}

export function deduplicateByStableKey<T>(
  items: readonly T[],
  getKey: (item: T, index: number) => string
): readonly T[] {
  const seen = new Set<string>();
  const result: T[] = [];
  for (let i = 0; i < items.length; i += 1) {
    const item = items[i]!;
    const key = getKey(item, i);
    if (seen.has(key)) continue;
    seen.add(key);
    result.push(item);
  }
  return result;
}

export function findMetric(
  metrics: readonly AnalysisMetric[],
  code: string
): AnalysisMetric | undefined {
  return metrics.find((m) => m.code === code);
}

export interface CurrencyMetricsGroup {
  readonly currency: string;
  readonly metrics: readonly AnalysisMetric[];
}

/**
 * Groups backend metrics by currency without omission or cross-currency aggregation.
 */
export function groupMetricsByCurrency(
  metrics: readonly AnalysisMetric[]
): readonly CurrencyMetricsGroup[] {
  const order: string[] = [];
  const byCurrency = new Map<string, AnalysisMetric[]>();
  for (const metric of metrics) {
    const currency = metric.currency || "—";
    let list = byCurrency.get(currency);
    if (!list) {
      list = [];
      byCurrency.set(currency, list);
      order.push(currency);
    }
    list.push(metric);
  }
  return order.map((currency) => ({
    currency,
    metrics: byCurrency.get(currency)!
  }));
}

export function buildRunRequestSignature(
  tenantId: string,
  legalEntityId: string,
  dueBefore: string,
  actorId = "anon",
  membershipId = "nomem"
): string {
  return `${actorId}|${membershipId}|${tenantId}|${legalEntityId}|${dueBefore}`;
}

export interface PendingRunSubmission {
  readonly signature: string;
  readonly idempotencyKey: string;
  readonly state: "submitting" | "uncertain";
  readonly submittedAt: number;
  readonly persisted?: boolean;
}

const PENDING_RUN_STORAGE_PREFIX = "todir.analysis.pendingRun:";
const inMemoryPendingRunStore = new Map<string, PendingRunSubmission>();

function getSafeSessionStorage(): Storage | null {
  try {
    if (typeof window !== "undefined" && window.sessionStorage) {
      return window.sessionStorage;
    }
  } catch {
    // Ignore storage access failures in restricted environments
  }
  return null;
}

export function readPendingRunSubmission(signature: string): PendingRunSubmission | null {
  if (!signature) return null;
  const storage = getSafeSessionStorage();
  if (!storage) {
    const mem = inMemoryPendingRunStore.get(signature);
    return mem ? { ...mem, persisted: false } : null;
  }
  try {
    const raw = storage.getItem(`${PENDING_RUN_STORAGE_PREFIX}${signature}`);
    if (!raw) {
      const mem = inMemoryPendingRunStore.get(signature);
      return mem ? { ...mem, persisted: false } : null;
    }
    const parsed = JSON.parse(raw) as Partial<PendingRunSubmission>;
    if (
      parsed.signature === signature &&
      typeof parsed.idempotencyKey === "string" &&
      parsed.idempotencyKey.length > 0 &&
      (parsed.state === "submitting" || parsed.state === "uncertain")
    ) {
      return {
        signature: parsed.signature,
        idempotencyKey: parsed.idempotencyKey,
        state: parsed.state,
        submittedAt: typeof parsed.submittedAt === "number" ? parsed.submittedAt : Date.now(),
        persisted: true
      };
    }
  } catch {
    // Fallback to in-memory store if storage read/parse fails
    const mem = inMemoryPendingRunStore.get(signature);
    return mem ? { ...mem, persisted: false } : null;
  }
  return null;
}

export function savePendingRunSubmission(entry: PendingRunSubmission): PendingRunSubmission {
  if (!entry.signature) return { ...entry, persisted: false };
  const storage = getSafeSessionStorage();
  let persisted = false;
  if (storage) {
    try {
      storage.setItem(`${PENDING_RUN_STORAGE_PREFIX}${entry.signature}`, JSON.stringify(entry));
      persisted = true;
    } catch {
      persisted = false;
    }
  }
  const stored: PendingRunSubmission = { ...entry, persisted };
  inMemoryPendingRunStore.set(entry.signature, stored);
  return stored;
}

export function clearPendingRunSubmission(signature: string): void {
  if (!signature) return;
  inMemoryPendingRunStore.delete(signature);
  const storage = getSafeSessionStorage();
  if (!storage) return;
  try {
    storage.removeItem(`${PENDING_RUN_STORAGE_PREFIX}${signature}`);
  } catch {
    // Ignore storage errors
  }
}
