import type { CapabilitySet } from "../../../core/runtime/capabilities.ts";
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
 * Computes the stable evidence identity matching the backend's
 * `CollectionsAnalysisEvidenceIdentity.For(sourceType, sourceItemId)` format.
 */
export function getStableEvidenceIdentity(evidence: AnalysisEvidence): string {
  if (evidence.sourceType && evidence.sourceItemId) {
    return `${evidence.sourceType}:${evidence.sourceItemId}`;
  }
  if (evidence.sourceItemId) {
    return evidence.sourceItemId;
  }
  return `ref:${evidence.sourceReference}`;
}

/**
 * Matches supporting evidence for a recommendation using stable evidence IDs first,
 * falling back to sourceReference only when stable references are absent.
 */
export function findEvidenceForRecommendation(
  recommendation: AnalysisRecommendation,
  evidenceList: readonly AnalysisEvidence[]
): readonly AnalysisEvidence[] {
  const refs = recommendation.evidenceReferences;
  if (refs && refs.length > 0) {
    const refSet = new Set(refs);
    const matched = evidenceList.filter((item) => {
      const stableId = getStableEvidenceIdentity(item);
      return refSet.has(stableId) || (item.sourceItemId ? refSet.has(item.sourceItemId) : false);
    });
    if (matched.length > 0) return matched;
  }

  if (recommendation.partyId) {
    return evidenceList.filter(
      (item) =>
        item.partyId === recommendation.partyId &&
        (!recommendation.sourceReference || item.sourceReference === recommendation.sourceReference)
    );
  }

  return [];
}

/** Counts distinct affected customers across recommendations without equating rows to customers. */
export function countDistinctRecommendationCustomers(
  recommendations: readonly AnalysisRecommendation[]
): number {
  const seen = new Set<string>();
  for (const item of recommendations) {
    if (item.partyId) {
      seen.add(`id:${item.partyId}`);
    } else if (item.partyLabel) {
      seen.add(`label:${item.partyLabel}`);
    }
  }
  return seen.size;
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

export function isModuleReadOnly(capabilities: CapabilitySet | undefined): boolean {
  if (!capabilities) return false;
  return capabilities.isReadOnly("analysis") || capabilities.isReadOnly("subledger");
}

export function classifyApiError(error: unknown): "unauthorized" | "unavailable" | "conflict" | "network" | "none" {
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
