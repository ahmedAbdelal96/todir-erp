import { useEffect, useRef } from "react";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  collectionsAnalysisApi,
  type AnalysisEvidence,
  type AnalysisRecommendation,
  type AnalysisRequest,
  type RecommendationDecision
} from "../services/collections-analysis-api.ts";
import {
  deduplicateByStableKey,
  getStableEvidenceIdentity,
  resolveEvidenceForRecommendation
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

/**
 * Bounded retrieval for a specific recommendation's linked evidence.
 * Resolves from already-loaded pages first; if any referenced canonical ID is missing
 * and more pages exist (or evidence pages haven't finished loading), scans bounded pages
 * (max 500 rows = 5 pages x 100) with AbortSignal.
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

      const hasExplicitRefs = Boolean(recommendation.evidenceReferences && recommendation.evidenceReferences.length > 0);
      const isAlreadyComplete = loadedEvidence.length > 0 && nextCursor === null;

      if (hasExplicitRefs || isAlreadyComplete) {
        const firstPass = resolveEvidenceForRecommendation(
          recommendation,
          loadedEvidence,
          isAlreadyComplete
        );
        if (firstPass.status === "resolved" || isAlreadyComplete) {
          return firstPass;
        }
      }

      // Bounded scan up to 500 evidence rows (5 pages x 100) with stable deduplication.
      // Legacy recommendations without explicit references must examine the full bounded population
      // before accepting a single display-reference match as unambiguous.
      const collected: AnalysisEvidence[] = [...loadedEvidence];
      let cursor: string | undefined = loadedEvidence.length > 0 ? (nextCursor ?? undefined) : undefined;
      let exhausted: boolean = isAlreadyComplete;
      for (let pageIndex = 0; pageIndex < 5; pageIndex += 1) {
        if (signal.aborted) break;
        const page = await collectionsAnalysisApi.evidence(runId, legalEntityId, cursor, 100, signal);
        collected.push(...page.items);
        if (!page.nextCursor) {
          exhausted = true;
        }
        const deduped = deduplicateByStableKey(
          collected,
          (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
        );
        if (hasExplicitRefs) {
          const attempt = resolveEvidenceForRecommendation(recommendation, deduped, exhausted);
          if (attempt.status === "resolved") {
            return attempt;
          }
        }
        if (!page.nextCursor) break;
        cursor = page.nextCursor;
      }

      const finalDeduped = deduplicateByStableKey(
        collected,
        (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
      );
      return resolveEvidenceForRecommendation(recommendation, finalDeduped, exhausted);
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
