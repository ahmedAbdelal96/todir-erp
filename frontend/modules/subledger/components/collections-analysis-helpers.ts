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
 * - Legacy fallback by `sourceReference` is used ONLY when `evidenceReferences` are absent
 *   and the match is unambiguous.
 */
export function resolveEvidenceForRecommendation(
  recommendation: AnalysisRecommendation,
  evidenceList: readonly AnalysisEvidence[]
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
  if (recommendation.sourceReference) {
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
 * Counts distinct affected customers without collapsing unidentified customers into one
 * or equating recommendation count with customer count.
 */
export function summarizeRecommendationCustomers(
  recommendations: readonly AnalysisRecommendation[]
): CustomerSummaryCount {
  const seen = new Set<string>();
  let unidentifiedCount = 0;

  for (const item of recommendations) {
    if (item.partyId) {
      seen.add(`id:${item.partyId}`);
    } else if (item.partyLabel && item.partyLabel.trim().length > 0) {
      seen.add(`label:${item.partyLabel.trim()}`);
    } else {
      unidentifiedCount += 1;
    }
  }

  return {
    knownCount: seen.size,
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

export function classifyApiError(
  error: unknown
): "unauthorized" | "unavailable" | "conflict" | "network" | "none" {
  if (!error) return "none";
  if (error instanceof ApiError) {
    if (error.status === 401 || error.status === 403) return "unauthorized";
    if (error.status === 404) return "unavailable";
    if (error.status === 409) return "conflict";
  }
  return "network";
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
  dueBefore: string
): string {
  return `${tenantId}|${legalEntityId}|${dueBefore}`;
}
