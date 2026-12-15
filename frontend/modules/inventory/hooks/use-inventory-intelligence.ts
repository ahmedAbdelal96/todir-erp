import { useEffect, useRef } from "react";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  inventoryIntelligenceApi,
  type InventoryAnalysisRunRequest
} from "../services/inventory-intelligence-api.ts";

export const inventoryIntelligenceKeys = {
  all: ["inventory", "intelligence"] as const,
  runs: (tenant: string, entity: string, actor: string, branch: string, permissions: string) =>
    ["inventory", "intelligence", "runs", tenant, entity, actor, branch, permissions] as const,
  status: (run: string, tenant: string, entity: string, actor: string, branch: string, permissions: string) =>
    ["inventory", "intelligence", "status", tenant, entity, actor, branch, permissions, run] as const,
  result: (run: string, tenant: string, entity: string, actor: string, branch: string, permissions: string) =>
    ["inventory", "intelligence", "result", tenant, entity, actor, branch, permissions, run] as const,
  recommendations: (run: string, tenant: string, entity: string, actor: string, branch: string, permissions: string) =>
    ["inventory", "intelligence", "recommendations", tenant, entity, actor, branch, permissions, run] as const,
  evidence: (run: string, tenant: string, entity: string, actor: string, branch: string, permissions: string) =>
    ["inventory", "intelligence", "evidence", tenant, entity, actor, branch, permissions, run] as const
};

function retryRead(failureCount: number, error: unknown): boolean {
  if (error instanceof ApiError && [400, 401, 403, 404].includes(error.status)) return false;
  return failureCount < 2;
}

type AnalysisScope = Readonly<{
  tenantId: string;
  legalEntityId: string;
  actorId: string;
  branchId: string;
  permissionFingerprint: string;
}>;

export function useInventoryAnalysisHistory(scope: AnalysisScope, enabled: boolean) {
  return useInfiniteQuery({
    queryKey: inventoryIntelligenceKeys.runs(scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => inventoryIntelligenceApi.runs(scope.legalEntityId, scope.branchId === "all" ? null : scope.branchId, pageParam, signal),
    getNextPageParam: (page) => page.nextCursor ?? undefined,
    select: (data) => ({
      ...data,
      pages: data.pages.map((page) => ({
        ...page,
        items: page.items.filter((run) => run.code === "inventory-intelligence")
      }))
    }),
    enabled: Boolean(enabled && scope.tenantId && scope.legalEntityId && scope.actorId),
    staleTime: 10_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    refetchInterval: (query) => query.state.data?.pages.some((page) => page.items.some((run) => run.status === "Queued" || run.status === "Running")) ? 2_500 : false,
    retry: retryRead
  });
}

export function useInventoryAnalysisStatus(runId: string | null, scope: AnalysisScope, enabled: boolean) {
  const client = useQueryClient();
  const lastTerminalRef = useRef<string | null>(null);
  const query = useQuery({
    queryKey: inventoryIntelligenceKeys.status(runId ?? "", scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint),
    queryFn: ({ signal }) => inventoryIntelligenceApi.status(runId!, scope.legalEntityId, signal),
    enabled: Boolean(runId && enabled && scope.tenantId && scope.legalEntityId),
    retry: retryRead,
    refetchInterval: (current) => ["Completed", "Failed", "Cancelled"].includes(current.state.data?.status ?? "") ? false : 2_500
  });

  const status = query.data?.status;
  useEffect(() => {
    if (!runId || !status || !["Completed", "Failed", "Cancelled"].includes(status)) return;
    const key = `${scope.tenantId}|${scope.legalEntityId}|${scope.actorId}|${runId}|${status}`;
    if (lastTerminalRef.current === key) return;
    lastTerminalRef.current = key;
    void client.invalidateQueries({
      queryKey: inventoryIntelligenceKeys.runs(scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint)
    });
  }, [client, runId, scope, status]);
  return query;
}

export function useInventoryAnalysisResult(runId: string | null, scope: AnalysisScope, completed: boolean, permitted: boolean) {
  return useQuery({
    queryKey: inventoryIntelligenceKeys.result(runId ?? "", scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint),
    queryFn: ({ signal }) => inventoryIntelligenceApi.result(runId!, scope.legalEntityId, signal),
    enabled: Boolean(runId && completed && permitted && scope.tenantId && scope.legalEntityId),
    staleTime: 30_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: retryRead
  });
}

export function useInventoryAnalysisRecommendations(runId: string | null, scope: AnalysisScope, completed: boolean, permitted: boolean) {
  return useQuery({
    queryKey: inventoryIntelligenceKeys.recommendations(runId ?? "", scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint),
    queryFn: ({ signal }) => inventoryIntelligenceApi.recommendations(runId!, scope.legalEntityId, signal),
    enabled: Boolean(runId && completed && permitted && scope.tenantId && scope.legalEntityId),
    staleTime: 15_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: retryRead
  });
}

export function useInventoryAnalysisEvidence(runId: string | null, scope: AnalysisScope, enabled: boolean) {
  return useInfiniteQuery({
    queryKey: inventoryIntelligenceKeys.evidence(runId ?? "", scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => inventoryIntelligenceApi.evidence(runId!, scope.legalEntityId, pageParam, signal),
    getNextPageParam: (page) => page.nextCursor ?? undefined,
    enabled: Boolean(runId && enabled && scope.tenantId && scope.legalEntityId),
    staleTime: 30_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: retryRead
  });
}

export function useStartInventoryAnalysis(scope: AnalysisScope) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ request, idempotencyKey }: { request: InventoryAnalysisRunRequest; idempotencyKey: string }) =>
      inventoryIntelligenceApi.startRun(request, idempotencyKey),
    onSuccess: () => client.invalidateQueries({
      queryKey: inventoryIntelligenceKeys.runs(scope.tenantId, scope.legalEntityId, scope.actorId, scope.branchId, scope.permissionFingerprint)
    })
  });
}
