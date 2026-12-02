import { useEffect, useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  collectionsAnalysisApi,
  type AnalysisRequest,
  type RecommendationDecision
} from "../services/collections-analysis-api.ts";

export const collectionsAnalysisKeys = {
  all: ["subledger", "collections-analysis"] as const,
  definitions: () => ["subledger", "collections-analysis", "definitions"] as const,
  runs: (legalEntityId: string) => ["subledger", "collections-analysis", "runs", legalEntityId] as const,
  status: (runId: string, legalEntityId: string) =>
    ["subledger", "collections-analysis", "status", legalEntityId, runId] as const,
  result: (runId: string, legalEntityId: string) =>
    ["subledger", "collections-analysis", "result", legalEntityId, runId] as const,
  evidence: (runId: string, legalEntityId: string) =>
    ["subledger", "collections-analysis", "evidence", legalEntityId, runId] as const,
  recommendations: (runId: string, legalEntityId: string) =>
    ["subledger", "collections-analysis", "recommendations", legalEntityId, runId] as const
};

function shouldRetryAnalysisRead(failureCount: number, error: unknown): boolean {
  if (error instanceof ApiError && (error.status === 401 || error.status === 403 || error.status === 404)) {
    return false;
  }
  return failureCount < 2;
}

export function useCollectionsAnalysisDefinitions(enabled = true) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.definitions(),
    queryFn: () => collectionsAnalysisApi.definitions(),
    enabled,
    staleTime: 60_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisRuns(legalEntityId: string, cursor?: string, enabled = true) {
  return useQuery({
    queryKey: [...collectionsAnalysisKeys.runs(legalEntityId), cursor ?? "first"],
    queryFn: () => collectionsAnalysisApi.runs(legalEntityId, cursor),
    enabled: Boolean(legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisStatus(
  runId: string | undefined,
  legalEntityId: string,
  enabled = true
) {
  const client = useQueryClient();
  const lastTerminalNotifiedRef = useRef<string | undefined>(undefined);

  const query = useQuery({
    queryKey: collectionsAnalysisKeys.status(runId ?? "", legalEntityId),
    queryFn: () => collectionsAnalysisApi.status(runId ?? "", legalEntityId),
    enabled: Boolean(runId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead,
    refetchInterval: (q) => {
      const status = q.state.data?.status;
      return status === "Queued" || status === "Running" ? 2000 : false;
    }
  });

  const currentStatus = query.data?.status;
  const currentRunId = query.data?.id;
  useEffect(() => {
    if (!legalEntityId || !currentRunId || !currentStatus) return;
    if (currentStatus === "Completed" || currentStatus === "Failed" || currentStatus === "Cancelled") {
      const marker = `${legalEntityId}:${currentRunId}:${currentStatus}`;
      if (lastTerminalNotifiedRef.current !== marker) {
        lastTerminalNotifiedRef.current = marker;
        void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.runs(legalEntityId) });
      }
    }
  }, [client, currentRunId, currentStatus, legalEntityId]);

  return query;
}

export function useCollectionsAnalysisResult(
  runId: string | undefined,
  legalEntityId: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.result(runId ?? "", legalEntityId),
    queryFn: () => collectionsAnalysisApi.result(runId ?? "", legalEntityId),
    enabled: Boolean(runId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisEvidence(
  runId: string | undefined,
  legalEntityId: string,
  cursor: string | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: [...collectionsAnalysisKeys.evidence(runId ?? "", legalEntityId), cursor ?? "first"],
    queryFn: () => collectionsAnalysisApi.evidence(runId ?? "", legalEntityId, cursor),
    enabled: Boolean(runId && legalEntityId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAnalysisRead
  });
}

export function useCollectionsAnalysisRecommendations(
  runId: string | undefined,
  legalEntityId: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: collectionsAnalysisKeys.recommendations(runId ?? "", legalEntityId),
    queryFn: () => collectionsAnalysisApi.recommendations(runId ?? "", legalEntityId),
    enabled: Boolean(runId && legalEntityId && enabled),
    retry: shouldRetryAnalysisRead
  });
}

export function useStartCollectionsAnalysis(legalEntityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: { request: Omit<AnalysisRequest, "legalEntityId">; idempotencyKey?: string }) =>
      collectionsAnalysisApi.run({ ...input.request, legalEntityId }, input.idempotencyKey),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.runs(legalEntityId) });
    }
  });
}

export function useCancelCollectionsAnalysis(legalEntityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (runId: string) => collectionsAnalysisApi.cancel(runId, legalEntityId),
    onSuccess: (_data, runId) => {
      void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.status(runId, legalEntityId) });
      void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.runs(legalEntityId) });
    }
  });
}

export function useReviewCollectionsRecommendation(runId: string | undefined, legalEntityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (input: {
      id: string;
      decision: RecommendationDecision;
      expectedVersion: number;
      note?: string | undefined;
    }) => collectionsAnalysisApi.review(input.id, input.decision, input.expectedVersion, input.note, legalEntityId),
    onSuccess: () => {
      if (runId && legalEntityId) {
        void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.recommendations(runId, legalEntityId) });
      }
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 409 && runId && legalEntityId) {
        void client.invalidateQueries({ queryKey: collectionsAnalysisKeys.recommendations(runId, legalEntityId) });
      }
    }
  });
}
