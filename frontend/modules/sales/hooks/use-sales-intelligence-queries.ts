import { useEffect, useRef } from "react";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  salesIntelligenceApi,
  type AnalysisEvidence,
  type AnalysisEvidencePage,
  type AnalysisRecommendation,
  type RecommendationDecision,
  type SalesAnalysisRunRequest
} from "../services/sales-intelligence-api.ts";
import {
  deduplicateByStableKey,
  getStableEvidenceIdentity,
  resolveEvidenceForRecommendation,
  type EvidenceResolutionResult
} from "../components/sales-intelligence-helpers.ts";

export const salesIntelligenceKeys = {
  all: ["sales", "intelligence"] as const,
  definitions: (tenantId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "definitions", tenantId, actorId, permKey] as const,
  runs: (tenantId: string, legalEntityId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "runs", tenantId, legalEntityId, actorId, permKey] as const,
  status: (runId: string, tenantId: string, legalEntityId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "status", tenantId, legalEntityId, actorId, permKey, runId] as const,
  result: (runId: string, tenantId: string, legalEntityId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "result", tenantId, legalEntityId, actorId, permKey, runId] as const,
  evidence: (runId: string, tenantId: string, legalEntityId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "evidence", tenantId, legalEntityId, actorId, permKey, runId] as const,
  linkedEvidence: (
    runId: string,
    tenantId: string,
    legalEntityId: string,
    actorId: string,
    permKey: string,
    recommendationId: string
  ) =>
    [
      "sales",
      "intelligence",
      "linked-evidence",
      tenantId,
      legalEntityId,
      actorId,
      permKey,
      runId,
      recommendationId
    ] as const,
  recommendations: (runId: string, tenantId: string, legalEntityId: string, actorId: string, permKey: string) =>
    ["sales", "intelligence", "recommendations", tenantId, legalEntityId, actorId, permKey, runId] as const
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

export function useSalesAnalysisDefinitions(
  tenantId: string,
  actorId: string,
  permKey: string,
  enabled = true
) {
  return useQuery({
    queryKey: salesIntelligenceKeys.definitions(tenantId, actorId, permKey),
    queryFn: ({ signal }) => salesIntelligenceApi.definitions(signal),
    enabled: Boolean(tenantId && enabled),
    staleTime: 60_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useSalesAnalysisRuns(
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  enabled = true
) {
  return useInfiniteQuery({
    queryKey: salesIntelligenceKeys.runs(tenantId, legalEntityId, actorId, permKey),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => salesIntelligenceApi.runs(legalEntityId, pageParam, signal),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    select: (data) => ({
      ...data,
      pages: data.pages.map((page) => ({
        ...page,
        items: page.items.filter((run) => run.code === "sales-intelligence")
      }))
    }),
    enabled: Boolean(tenantId && legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useSalesAnalysisStatus(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  enabled = true
) {
  const client = useQueryClient();
  const lastTerminalNotifiedRef = useRef<string | undefined>(undefined);

  const query = useQuery({
    queryKey: salesIntelligenceKeys.status(runId ?? "", tenantId, legalEntityId, actorId, permKey),
    queryFn: ({ signal }) => salesIntelligenceApi.status(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead,
    refetchInterval: (q) => {
      const status = q.state.data?.status;
      if (status === "Completed" || status === "Failed" || status === "Cancelled") {
        return false;
      }
      return 2_500;
    }
  });

  const status = query.data?.status;
  useEffect(() => {
    if (!runId || !status) return;
    if (status === "Completed" || status === "Failed" || status === "Cancelled") {
      const marker = `${tenantId}|${legalEntityId}|${actorId}|${runId}|${status}`;
      if (lastTerminalNotifiedRef.current === marker) return;
      lastTerminalNotifiedRef.current = marker;
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.runs(tenantId, legalEntityId, actorId, permKey)
      });
      if (status === "Completed") {
        void client.invalidateQueries({
          queryKey: salesIntelligenceKeys.result(runId, tenantId, legalEntityId, actorId, permKey)
        });
        void client.invalidateQueries({
          queryKey: salesIntelligenceKeys.evidence(runId, tenantId, legalEntityId, actorId, permKey)
        });
        void client.invalidateQueries({
          queryKey: salesIntelligenceKeys.recommendations(runId, tenantId, legalEntityId, actorId, permKey)
        });
      }
    }
  }, [actorId, client, legalEntityId, permKey, runId, status, tenantId]);

  return query;
}

export function useSalesAnalysisResult(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  enabled = true
) {
  return useQuery({
    queryKey: salesIntelligenceKeys.result(runId ?? "", tenantId, legalEntityId, actorId, permKey),
    queryFn: ({ signal }) => salesIntelligenceApi.result(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useSalesAnalysisEvidence(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  enabled = true,
  pageSize = 50
) {
  return useInfiniteQuery({
    queryKey: salesIntelligenceKeys.evidence(runId ?? "", tenantId, legalEntityId, actorId, permKey),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) =>
      salesIntelligenceApi.evidence(runId ?? "", legalEntityId, pageParam, pageSize, signal),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useSalesAnalysisRecommendations(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  enabled = true
) {
  return useQuery({
    queryKey: salesIntelligenceKeys.recommendations(runId ?? "", tenantId, legalEntityId, actorId, permKey),
    queryFn: ({ signal }) =>
      salesIntelligenceApi.recommendations(runId ?? "", legalEntityId, signal),
    enabled: Boolean(runId && tenantId && legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useResolvedRecommendationEvidence(
  recommendation: AnalysisRecommendation | null,
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string,
  loadedEvidence: readonly AnalysisEvidence[],
  hasMoreEvidence: boolean,
  canReadEvidence: boolean
) {
  const client = useQueryClient();

  return useQuery<EvidenceResolutionResult>({
    queryKey: salesIntelligenceKeys.linkedEvidence(
      runId ?? "",
      tenantId,
      legalEntityId,
      actorId,
      permKey,
      recommendation?.id ?? ""
    ),
    enabled: Boolean(recommendation && runId && tenantId && legalEntityId && canReadEvidence),
    staleTime: 30_000,
    retry: shouldRetryAnalysisRead,
    queryFn: async ({ signal }) => {
      if (!recommendation || !runId) {
        return { resolved: [], unresolvedRefs: [] };
      }

      const initial = resolveEvidenceForRecommendation(recommendation, loadedEvidence);
      if (initial.unresolvedRefs.length === 0 || !hasMoreEvidence) {
        return initial;
      }

      const collected: AnalysisEvidence[] = [...loadedEvidence];
      const existingData = client.getQueryData<{
        pages: AnalysisEvidencePage[];
      }>(salesIntelligenceKeys.evidence(runId, tenantId, legalEntityId, actorId, permKey));

      let nextCursor = existingData?.pages.at(-1)?.nextCursor ?? undefined;
      let pagesFetched = 0;
      const maxAdditionalPages = 15;

      while (nextCursor && pagesFetched < maxAdditionalPages) {
        if (signal.aborted) break;
        const page = await salesIntelligenceApi.evidence(runId, legalEntityId, nextCursor, 50, signal);
        collected.push(...page.items);
        pagesFetched += 1;
        const attempt = resolveEvidenceForRecommendation(
          recommendation,
          deduplicateByStableKey(collected, getStableEvidenceIdentity)
        );
        if (attempt.unresolvedRefs.length === 0 || !page.nextCursor) {
          return attempt;
        }
        nextCursor = page.nextCursor;
      }

      return resolveEvidenceForRecommendation(
        recommendation,
        deduplicateByStableKey(collected, getStableEvidenceIdentity)
      );
    }
  });
}

export function useStartSalesAnalysis(
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string
) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({
      request,
      idempotencyKey
    }: {
      request: SalesAnalysisRunRequest;
      idempotencyKey: string;
    }) => salesIntelligenceApi.startRun(request, idempotencyKey),
    onSuccess: (res) => {
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.status(res.runId, tenantId, legalEntityId, actorId, permKey)
      });
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.runs(tenantId, legalEntityId, actorId, permKey)
      });
    }
  });
}

export function useCancelSalesAnalysis(
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string
) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ runId, idempotencyKey }: { runId: string; idempotencyKey?: string }) =>
      salesIntelligenceApi.cancel(runId, legalEntityId, idempotencyKey),
    onSuccess: (res) => {
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.status(res.runId, tenantId, legalEntityId, actorId, permKey)
      });
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.runs(tenantId, legalEntityId, actorId, permKey)
      });
    }
  });
}

export function useReviewSalesRecommendation(
  runId: string | undefined,
  tenantId: string,
  legalEntityId: string,
  actorId: string,
  permKey: string
) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({
      recommendationId,
      decision,
      expectedVersion,
      note,
      idempotencyKey
    }: {
      recommendationId: string;
      decision: RecommendationDecision;
      expectedVersion: number;
      note?: string;
      idempotencyKey?: string;
    }) => {
      if (!runId) {
        return Promise.reject(new Error("Missing runId"));
      }
      return salesIntelligenceApi.reviewRecommendation(
        recommendationId,
        legalEntityId,
        { decision, expectedVersion, note: note?.trim() ? note.trim() : null },
        idempotencyKey
      );
    },
    onSuccess: () => {
      if (!runId) return;
      void client.invalidateQueries({
        queryKey: salesIntelligenceKeys.recommendations(runId, tenantId, legalEntityId, actorId, permKey)
      });
    }
  });
}
