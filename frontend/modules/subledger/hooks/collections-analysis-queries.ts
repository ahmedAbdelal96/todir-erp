import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { collectionsAnalysisApi, type AnalysisRequest } from "../services/collections-analysis-api.ts";

const keys = { all: ["subledger", "collections-analysis"] as const, runs: (id: string) => ["subledger", "collections-analysis", "runs", id] as const, status: (id: string) => ["subledger", "collections-analysis", "status", id] as const, result: (id: string) => ["subledger", "collections-analysis", "result", id] as const, recommendations: (id: string) => ["subledger", "collections-analysis", "recommendations", id] as const };

export function useCollectionsAnalysisRuns(legalEntityId: string, cursor?: string) {
  return useQuery({ queryKey: [...keys.runs(legalEntityId), cursor ?? "first"], queryFn: () => collectionsAnalysisApi.runs(legalEntityId, cursor), enabled: Boolean(legalEntityId), staleTime: 15_000 });
}
export function useCollectionsAnalysisStatus(runId: string | undefined) {
  return useQuery({ queryKey: keys.status(runId ?? ""), queryFn: () => collectionsAnalysisApi.status(runId ?? ""), enabled: Boolean(runId), refetchInterval: (query) => query.state.data?.status === "Queued" || query.state.data?.status === "Running" ? 2000 : false });
}
export function useCollectionsAnalysisResult(runId: string | undefined) {
  return useQuery({ queryKey: keys.result(runId ?? ""), queryFn: () => collectionsAnalysisApi.result(runId ?? ""), enabled: Boolean(runId) });
}
export function useCollectionsAnalysisEvidence(runId: string | undefined, cursor?: string) {
  return useQuery({ queryKey: [...keys.result(runId ?? ""), "evidence", cursor ?? "first"], queryFn: () => collectionsAnalysisApi.evidence(runId ?? "", cursor), enabled: Boolean(runId), staleTime: 15_000 });
}
export function useCollectionsAnalysisRecommendations(runId: string | undefined) {
  return useQuery({ queryKey: keys.recommendations(runId ?? ""), queryFn: () => collectionsAnalysisApi.recommendations(runId ?? ""), enabled: Boolean(runId) });
}
export function useStartCollectionsAnalysis(legalEntityId: string) {
  const client = useQueryClient();
  return useMutation({ mutationFn: (request: Omit<AnalysisRequest, "legalEntityId">) => collectionsAnalysisApi.run({ ...request, legalEntityId }), onSuccess: () => client.invalidateQueries({ queryKey: keys.runs(legalEntityId) }) });
}
export function useReviewCollectionsRecommendation(runId: string | undefined) {
  const client = useQueryClient();
  return useMutation({ mutationFn: (input: { id: string; decision: "Accepted" | "Rejected" | "Deferred"; expectedVersion: number; note?: string }) => collectionsAnalysisApi.review(input.id, input.decision, input.expectedVersion, input.note), onSuccess: () => { if (runId) { void client.invalidateQueries({ queryKey: keys.recommendations(runId) }); } } });
}
