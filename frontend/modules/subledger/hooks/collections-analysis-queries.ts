import { useEffect, useRef } from "react";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  collectionsAnalysisApi,
  type AnalysisEvidence,
  type AnalysisEvidencePage,
  type AnalysisRecommendation,
  type AnalysisRequest,
  type RecommendationDecision
} from "../services/collections-analysis-api.ts";
import {
  deduplicateByStableKey,
  getStableEvidenceIdentity,
  resolveEvidenceForRecommendation,
  type EvidenceResolutionResult
} from "../components/collections-analysis-helpers.ts";

export const collectionsAnalysisKeys = {
  all: ["subledger", "collections-analysis"] as const,
  definitions: (tenantId: string, permKey: string) =>
    ["subledger", "collections-analysis", "definitions", tenantId, permKey] as const,
  runs: (tenantId: string, legalEntityId: string, permKey: string) =>
    ["subledger", "collections-analysis", "runs", tenantId, legalEntityId, permKey] as const,
  status: (runId: string, tenantId: string, legalEntityId: string, permKey: string) =>
    ["subledger", "collections-analysis", "status", tenantId, legalEntityId, permKey, runId] as const,
  result: (runId: string, tenantId: string, legalEntityId: string, permKey: string) =>
    ["subledger", "collections-analysis", "result", tenantId, legalEntityId, permKey, runId] as const,
  evidence: (runId: string, tenantId: string, legalEntityId: string, permKey: string) =>
    ["subledger", "collections-analysis", "evidence", tenantId, legalEntityId, permKey, runId] as const,
  linkedEvidence: (
    runId: string,
    tenantId: string,
    legalEntityId: string,
    permKey: string,
    recommendationId: string
  ) =>
    [
      "subledger",
      "collections-analysis",
      "linked-evidence",
      tenantId,
      legalEntityId,
      permKey,
      runId,
      recommendationId
    ] as const,
  recommendations: (runId: string, tenantId: string, legalEntityId: string, permKey: string) =>
    ["subledger", "collections-analysis", "recommendations", tenantId, legalEntityId, permKey, runId] as const
};

function shouldRetryAnalysisRead(failureCount: number, error: unknown): boolean {
  if (
    error instanceof ApiError &&
    (error.status === 400 || error.status === 401 || error.status === 403 || error.status === 404)
  ) {
    return false;
  }
  return failureCount < 2;
}

export function useCollectionsAnalysisRuns(
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  enabled = true
) {
  return useInfiniteQuery({
    queryKey: collectionsAnalysisKeys.runs(tenantId, legalEntityId, permKey),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => collectionsAnalysisApi.runs(legalEntityId, pageParam, signal),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    enabled: Boolean(tenantId && legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisStatus(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  enabled = true
) {
  const client = useQueryClient();
  const lastTerminalNotifiedRef = useRef<string | undefined>(undefined);

  const query = useQuery({
    queryKey: collectionsAnalysisKeys.status(runId ?? "", tenantId, legalEntityId, permKey),
    queryFn: ({ signal }) => collectionsAnalysisApi.status(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead,
    refetchInterval: (q) => {
      const status = q.state.data?.status;
      return status === "Queued" || status === "Running" ? 2000 : false;
    }
  });

  const currentStatus = query.data?.status;
  const currentRunId = query.data?.id;
  useEffect(() => {
    if (!tenantId || !legalEntityId || !currentRunId || !currentStatus) return;
    if (currentStatus === "Completed" || currentStatus === "Failed" || currentStatus === "Cancelled") {
      const marker = `${tenantId}:${legalEntityId}:${currentRunId}:${currentStatus}`;
      if (lastTerminalNotifiedRef.current !== marker) {
        lastTerminalNotifiedRef.current = marker;
        void client.invalidateQueries({
          queryKey: collectionsAnalysisKeys.runs(tenantId, legalEntityId, permKey)
        });
      }
    }
  }, [client, currentRunId, currentStatus, legalEntityId, permKey, tenantId]);

  return query;
}

export function useCollectionsAnalysisResult(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.result(runId ?? "", tenantId, legalEntityId, permKey),
    queryFn: ({ signal }) => collectionsAnalysisApi.result(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisEvidence(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  enabled: boolean
) {
  return useInfiniteQuery({
    queryKey: collectionsAnalysisKeys.evidence(runId ?? "", tenantId, legalEntityId, permKey),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) =>
      collectionsAnalysisApi.evidence(runId ?? "", legalEntityId, pageParam, 50, signal),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export const MAX_BOUNDED_EVIDENCE_ROWS = 500;

export async function fetchBoundedLinkedEvidence(input: {
  recommendation: AnalysisRecommendation;
  loadedEvidence: readonly AnalysisEvidence[];
  nextCursor: string | null | undefined;
  fetchPage: (cursor: string | undefined, pageSize: number, signal?: AbortSignal) => Promise<AnalysisEvidencePage>;
  signal?: AbortSignal;
}): Promise<EvidenceResolutionResult> {
  const { recommendation, loadedEvidence, nextCursor, fetchPage, signal } = input;
  const hasExplicitRefs = Boolean(recommendation.evidenceReferences && recommendation.evidenceReferences.length > 0);
  const initialDeduped = deduplicateByStableKey(
    loadedEvidence,
    (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
  );
  const isAlreadyComplete = loadedEvidence.length > 0 && nextCursor === null;

  if (hasExplicitRefs || isAlreadyComplete) {
    const firstPass = resolveEvidenceForRecommendation(
      recommendation,
      initialDeduped,
      isAlreadyComplete
    );
    if (firstPass.status === "resolved" || isAlreadyComplete) {
      return firstPass;
    }
  }

  // Bounded scan up to MAX_BOUNDED_EVIDENCE_ROWS (500 total including loadedEvidence).
  // Detect repeated cursors and preserve AbortSignal.
  // Legacy recommendations without explicit references fail closed unless the full bounded population was exhausted.
  const collected: AnalysisEvidence[] = [...initialDeduped];
  const seenCursors = new Set<string>();
  let cursor: string | undefined = loadedEvidence.length > 0 ? (nextCursor ?? undefined) : undefined;
  let exhausted: boolean = isAlreadyComplete;

  while (collected.length < MAX_BOUNDED_EVIDENCE_ROWS) {
    if (signal?.aborted) break;
    if (cursor) {
      if (seenCursors.has(cursor)) {
        exhausted = false;
        break;
      }
      seenCursors.add(cursor);
    }

    const remainingBudget = MAX_BOUNDED_EVIDENCE_ROWS - collected.length;
    const pageSize = Math.min(100, remainingBudget);
    const page = await fetchPage(cursor, pageSize, signal);
    collected.push(...page.items);

    const deduped = deduplicateByStableKey(
      collected,
      (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
    );

    if (!page.nextCursor) {
      exhausted = !signal?.aborted;
      return resolveEvidenceForRecommendation(recommendation, deduped, exhausted);
    }

    if (seenCursors.has(page.nextCursor)) {
      exhausted = false;
      return resolveEvidenceForRecommendation(recommendation, deduped, false);
    }

    if (hasExplicitRefs) {
      const attempt = resolveEvidenceForRecommendation(recommendation, deduped, false);
      if (attempt.status === "resolved") {
        return attempt;
      }
    }

    if (deduped.length >= MAX_BOUNDED_EVIDENCE_ROWS) {
      // Reached 500-row cap while nextCursor is still present: population not completely examined
      return resolveEvidenceForRecommendation(recommendation, deduped, false);
    }

    cursor = page.nextCursor;
  }

  const finalDeduped = deduplicateByStableKey(
    collected,
    (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
  );
  return resolveEvidenceForRecommendation(recommendation, finalDeduped, exhausted);
}

/**
 * Bounded retrieval for a specific recommendation's linked evidence.
 * Resolves from already-loaded pages first; if any referenced canonical ID is missing
 * and more pages exist (or evidence pages haven't finished loading), scans bounded pages
 * up to 500 total rows with repeated-cursor protection and AbortSignal.
 */
export function useLinkedRecommendationEvidence(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  recommendation: AnalysisRecommendation | null,
  loadedEvidence: readonly AnalysisEvidence[],
  nextCursor: string | null | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.linkedEvidence(
      runId ?? "",
      tenantId,
      legalEntityId,
      permKey,
      recommendation?.id ?? ""
    ),
    enabled: Boolean(runId && tenantId && legalEntityId && recommendation && enabled),
    retry: shouldRetryAnalysisRead,
    staleTime: 30_000,
    queryFn: async ({ signal }) => {
      if (!recommendation || !runId) {
        return {
          status: "incomplete" as const,
          items: [] as readonly AnalysisEvidence[],
          missingReferences: [] as readonly string[],
          isLegacyMatch: false
        };
      }

      return fetchBoundedLinkedEvidence({
        recommendation,
        loadedEvidence,
        nextCursor,
        fetchPage: (cursor, pageSize, pageSignal) =>
          collectionsAnalysisApi.evidence(runId, legalEntityId, cursor, pageSize, pageSignal),
        signal
      });
    }
  });
}

export function useCollectionsAnalysisRecommendations(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.recommendations(runId ?? "", tenantId, legalEntityId, permKey),
    queryFn: ({ signal }) => collectionsAnalysisApi.recommendations(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead
  });
}

export function useStartCollectionsAnalysis(tenantId: string, legalEntityId: string, permKey: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: { request: Omit<AnalysisRequest, "legalEntityId">; idempotencyKey?: string }) =>
      collectionsAnalysisApi.run({ ...input.request, legalEntityId }, input.idempotencyKey),
    onSuccess: () => {
      void client.invalidateQueries({
        queryKey: collectionsAnalysisKeys.runs(tenantId, legalEntityId, permKey)
      });
    }
  });
}

export function useCancelCollectionsAnalysis(tenantId: string, legalEntityId: string, permKey: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (runId: string) => collectionsAnalysisApi.cancel(runId, legalEntityId),
    onSuccess: (_data, runId) => {
      void client.invalidateQueries({
        queryKey: collectionsAnalysisKeys.status(runId, tenantId, legalEntityId, permKey)
      });
      void client.invalidateQueries({
        queryKey: collectionsAnalysisKeys.runs(tenantId, legalEntityId, permKey)
      });
    }
  });
}

export function useReviewCollectionsRecommendation(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  permKey: string
) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: {
      id: string;
      decision: RecommendationDecision;
      expectedVersion: number;
      note?: string | undefined;
    }) => collectionsAnalysisApi.review(input.id, input.decision, input.expectedVersion, input.note, legalEntityId),
    onSuccess: () => {
      if (runId && tenantId && legalEntityId) {
        void client.invalidateQueries({
          queryKey: collectionsAnalysisKeys.recommendations(runId, tenantId, legalEntityId, permKey)
        });
      }
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 409 && runId && tenantId && legalEntityId) {
        void client.invalidateQueries({
          queryKey: collectionsAnalysisKeys.recommendations(runId, tenantId, legalEntityId, permKey)
        });
      }
    }
  });
}
