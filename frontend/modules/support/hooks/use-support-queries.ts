import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { supportApi } from "../services/support-api.ts";
import type {
  ChangeSupportStatusRequest,
  CreateSupportCaseRequest,
  SupportCaseStatus,
  SupportChannel,
  TriageSupportCaseRequest
} from "../types.ts";

export const SUPPORT_QUERY_KEYS = {
  all: ["support"] as const,
  cases: (status?: SupportCaseStatus, page = 1, pageSize = 25, search = "", perspective = "all", agentId?: string) =>
    [...SUPPORT_QUERY_KEYS.all, "cases", status ?? "ALL", page, pageSize, search, perspective, agentId ?? ""] as const,
  caseDetail: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId] as const,
  caseHistory: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "history"] as const,
  caseRelations: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "relations"] as const,
  caseReferences: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "references"] as const,
  casePhones: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "phones"] as const,
  caseHandoffs: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "handoffs"] as const,
  caseEscalations: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "escalations"] as const,
  caseSla: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "sla"] as const,
  caseCsat: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "case", caseId, "csat"] as const,
  queues: () => [...SUPPORT_QUERY_KEYS.all, "queues"] as const,
  queueWork: (queueId: string) => [...SUPPORT_QUERY_KEYS.all, "queue-work", queueId] as const,
  presence: () => [...SUPPORT_QUERY_KEYS.all, "presence"] as const,
  routingRules: () => [...SUPPORT_QUERY_KEYS.all, "routing-rules"] as const,
  slaAtRisk: () => [...SUPPORT_QUERY_KEYS.all, "sla-at-risk"] as const,
  slaPolicies: () => [...SUPPORT_QUERY_KEYS.all, "sla-policies"] as const,
  escalations: () => [...SUPPORT_QUERY_KEYS.all, "escalations"] as const,
  categories: () => [...SUPPORT_QUERY_KEYS.all, "categories"] as const,
  knowledgeSearch: (query: string, locale?: string) =>
    [...SUPPORT_QUERY_KEYS.all, "knowledge-search", query, locale ?? ""] as const,
  knowledgeArticles: () => [...SUPPORT_QUERY_KEYS.all, "knowledge-articles"] as const,
  knowledgeVersions: (articleId: string) =>
    [...SUPPORT_QUERY_KEYS.all, "knowledge-versions", articleId] as const,
  templates: (locale?: string) => [...SUPPORT_QUERY_KEYS.all, "templates", locale ?? ""] as const,
  knownIssues: () => [...SUPPORT_QUERY_KEYS.all, "known-issues"] as const,
  reportsSummary: (params?: Record<string, unknown>) =>
    [...SUPPORT_QUERY_KEYS.all, "reports-summary", params ?? {}] as const,
  reportDrill: (metricCode: string, params?: Record<string, unknown>) =>
    [...SUPPORT_QUERY_KEYS.all, "report-drill", metricCode, params ?? {}] as const,
  externalIdentities: () => [...SUPPORT_QUERY_KEYS.all, "external-identities"] as const,
  portalScopes: () => [...SUPPORT_QUERY_KEYS.all, "portal-scopes"] as const,
  portalCases: (page = 1, pageSize = 25) =>
    [...SUPPORT_QUERY_KEYS.all, "portal-cases", page, pageSize] as const,
  portalCase: (caseId: string) => [...SUPPORT_QUERY_KEYS.all, "portal-case", caseId] as const,
  portalKnowledge: (query: string, locale?: string) =>
    [...SUPPORT_QUERY_KEYS.all, "portal-knowledge", query, locale ?? ""] as const
};

export function useSupportCases(status?: SupportCaseStatus, page = 1, pageSize = 25, enabled = true, search = "", perspective = "all", agentId?: string) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.cases(status, page, pageSize, search, perspective, agentId),
    queryFn: () => supportApi.listCases(status, page, pageSize, undefined, search, perspective, agentId),
    enabled
  });
}

export function useSupportCase(caseId: string, enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId),
    queryFn: () => supportApi.getCase(caseId),
    enabled: enabled && Boolean(caseId)
  });
}

export function useSupportCaseSubData(caseId: string, enabled = true) {
  const isReady = enabled && Boolean(caseId);
  const history = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseHistory(caseId),
    queryFn: () => supportApi.listHistory(caseId),
    enabled: isReady
  });
  const relations = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseRelations(caseId),
    queryFn: () => supportApi.listRelations(caseId),
    enabled: isReady
  });
  const references = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseReferences(caseId),
    queryFn: () => supportApi.listReferences(caseId),
    enabled: isReady
  });
  const phones = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.casePhones(caseId),
    queryFn: () => supportApi.listPhoneInteractions(caseId),
    enabled: isReady
  });
  const handoffs = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseHandoffs(caseId),
    queryFn: () => supportApi.listHandoffs(caseId),
    enabled: isReady
  });
  const escalations = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseEscalations(caseId),
    queryFn: () => supportApi.listCaseEscalations(caseId),
    enabled: isReady
  });
  const sla = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseSla(caseId),
    queryFn: () => supportApi.getCaseSla(caseId),
    enabled: isReady,
    retry: false
  });
  const csat = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.caseCsat(caseId),
    queryFn: () => supportApi.getCaseCsat(caseId),
    enabled: isReady
  });
  return { history, relations, references, phones, handoffs, escalations, sla, csat };
}

export function useCreateSupportCase() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (payload: CreateSupportCaseRequest) => supportApi.createCase(payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useReplyToSupportCase(caseId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (text: string) => supportApi.replyToCase(caseId, text),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseSla(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useAddInternalNote(caseId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (text: string) => supportApi.addInternalNote(caseId, text),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId) });
    }
  });
}

export function useChangeCaseStatus(caseId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (payload: ChangeSupportStatusRequest) => supportApi.changeStatus(caseId, payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseHistory(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseSla(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useTriageCase(caseId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (payload: TriageSupportCaseRequest) => supportApi.triageCase(caseId, payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useClaimSupportCase() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (caseId: string) => supportApi.claimCase(caseId),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useAssignSupportCase(caseId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (payload: { agentId: string | null; reason?: string }) =>
      supportApi.assignCase(caseId, payload.agentId, payload.reason),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.caseDetail(caseId) });
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
}

export function useSupportCategories(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.categories(),
    queryFn: () => supportApi.listCategories(),
    enabled
  });
}

export function useSupportQueues(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.queues(),
    queryFn: () => supportApi.listQueues(),
    enabled
  });
}

export function useSupportQueueWork(queueId: string, enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.queueWork(queueId),
    queryFn: () => supportApi.getQueueWork(queueId),
    enabled: enabled && Boolean(queueId)
  });
}

export function useMySupportPresence(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.presence(),
    queryFn: () => supportApi.getMyPresence(),
    enabled
  });
}

export function useSlaAtRisk(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.slaAtRisk(),
    queryFn: () => supportApi.listSlaAtRisk(),
    enabled
  });
}

export function useSupportEscalations(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.escalations(),
    queryFn: () => supportApi.listAllEscalations(),
    enabled
  });
}

export function useKnownIssues(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.knownIssues(),
    queryFn: () => supportApi.listKnownIssues(),
    enabled
  });
}

export function useKnowledgeArticles(enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.knowledgeArticles(),
    queryFn: () => supportApi.listKnowledgeArticles(),
    enabled
  });
}

export function useReplyTemplates(locale?: string, enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.templates(locale),
    queryFn: () => supportApi.listReplyTemplates(locale),
    enabled
  });
}

export function useSupportReportSummary(
  params?: { from?: string; to?: string; queueId?: string; status?: SupportCaseStatus },
  enabled = true
) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.reportsSummary(params),
    queryFn: () => supportApi.getReportSummary(params),
    enabled
  });
}

export function useSupportMergeSplit(caseId: string) {
  const qc = useQueryClient();
  const merge = useMutation({
    mutationFn: (payload: { targetCaseId: string; reason: string }) =>
      supportApi.mergeCase(caseId, payload.targetCaseId, payload.reason),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
  const split = useMutation({
    mutationFn: (payload: {
      subject: string;
      description: string;
      channel: SupportChannel;
      reason: string;
    }) => supportApi.splitCase(caseId, payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: SUPPORT_QUERY_KEYS.all });
    }
  });
  return { merge, split };
}

export function usePortalCases(page = 1, pageSize = 25, enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.portalCases(page, pageSize),
    queryFn: () => supportApi.portalListCases(page, pageSize),
    enabled
  });
}

export function usePortalCase(caseId: string, enabled = true) {
  return useQuery({
    queryKey: SUPPORT_QUERY_KEYS.portalCase(caseId),
    queryFn: () => supportApi.portalGetCase(caseId),
    enabled: enabled && Boolean(caseId)
  });
}
