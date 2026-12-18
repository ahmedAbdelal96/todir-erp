import { httpClient } from "../../../core/api/http-client.ts";
import type {
  AiToolResult,
  CaseReferenceView,
  ChangeSupportStatusRequest,
  CreateSupportCaseRequest,
  CsatView,
  EscalationView,
  ExternalIdentityView,
  HandoffView,
  KnowledgeArticleAdminView,
  KnowledgeArticleView,
  KnowledgeVersionView,
  KnownIssueView,
  LookupInvoiceSummary,
  LookupInstalledBaseSummary,
  LookupPaymentRefundEligibility,
  LookupPaymentSummary,
  LookupProductSummary,
  LookupQualityIssueSummary,
  LookupSalesOrderDetail,
  LookupSalesOrderReturnEligibility,
  LookupSalesOrderSummary,
  LookupServiceRequestSummary,
  PhoneInteractionView,
  PortalAccessScopeView,
  PortalAttachmentView,
  PortalCaseDetails,
  PortalCaseExport,
  PortalCaseSummary,
  PortalCsatView,
  PortalMessageView,
  PortalSessionContextView,
  ReplyTemplateView,
  SupportCaseDetails,
  SupportCaseListView,
  SupportCaseRelationView,
  SupportCaseSlaView,
  SupportCaseStatus,
  SupportCaseSummary,
  SupportCategoryView,
  SupportChannel,
  SupportLegacyImportBatchView,
  SupportLegacyImportReconciliationView,
  SupportMessageView,
  SupportPresenceView,
  SupportReportDrillThroughView,
  SupportReportSummaryView,
  SupportRoutingDecisionView,
  SupportRoutingRuleView,
  SupportSlaMonitorView,
  SupportSlaPolicyView,
  SupportSlaRiskView,
  SupportStateHistoryView,
  SupportQueueView,
  SupportWorkPage,
  SupportWorkQueueView,
  TriageSupportCaseRequest
} from "../types.ts";

function buildQuery(params: Record<string, string | number | boolean | undefined | null>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== "") {
      sp.set(k, String(v));
    }
  }
  const qs = sp.toString();
  return qs ? `?${qs}` : "";
}

function getJson<T>(url: string): Promise<T> {
  return httpClient<T>(url);
}

function postJson<T>(url: string, body?: unknown, idempotencyKey?: string): Promise<T> {
  return httpClient<T>(url, {
    method: "POST",
    ...(body !== undefined ? { body: JSON.stringify(body) } : {}),
    ...(idempotencyKey ? { idempotencyKey } : {})
  });
}

export const supportApi = {
  listMyWork: (legalEntityId: string, cursor?: string | null) =>
    getJson<SupportWorkPage>(`/api/v1/support/work/mine${buildQuery({ legalEntityId, pageSize: 25, cursor })}`),
  listMyWorkQueues: (legalEntityId: string) =>
    getJson<SupportWorkQueueView[]>(`/api/v1/support/queues/mine${buildQuery({ legalEntityId })}`),
  listQueueWork: (queueId: string, legalEntityId: string, cursor?: string | null) =>
    getJson<SupportWorkPage>(`/api/v1/support/queues/${encodeURIComponent(queueId)}/work/read${buildQuery({ legalEntityId, pageSize: 25, cursor })}`),
  // Cases
  listCases: (status?: SupportCaseStatus, page = 1, pageSize = 25, customerPartyId?: string, search?: string, perspective?: string, agentId?: string) =>
    getJson<SupportCaseListView>(
      `/api/v1/support/cases${buildQuery({ status, page, pageSize, customerPartyId, search, perspective, agentId })}`
    ),
  getCase: (caseId: string) =>
    getJson<SupportCaseDetails>(`/api/v1/support/cases/${caseId}`),
  createCase: (payload: CreateSupportCaseRequest, idempotencyKey = crypto.randomUUID()) =>
    postJson<SupportCaseDetails>("/api/v1/support/cases", payload, idempotencyKey),
  replyToCase: (caseId: string, text: string, idempotencyKey = crypto.randomUUID()) =>
    postJson<SupportMessageView>(`/api/v1/support/cases/${caseId}/reply`, { text }, idempotencyKey),
  addInternalNote: (caseId: string, text: string, idempotencyKey = crypto.randomUUID()) =>
    postJson<SupportMessageView>(
      `/api/v1/support/cases/${caseId}/internal-notes`,
      { text },
      idempotencyKey
    ),
  changeStatus: (caseId: string, payload: ChangeSupportStatusRequest) =>
    postJson<SupportCaseSummary>(`/api/v1/support/cases/${caseId}/status`, payload),
  triageCase: (caseId: string, payload: TriageSupportCaseRequest) =>
    postJson<SupportCaseSummary>(`/api/v1/support/cases/${caseId}/triage`, payload),
  assignCase: (caseId: string, agentId: string | null, reason?: string) =>
    postJson<SupportCaseSummary>(`/api/v1/support/cases/${caseId}/assignment`, {
      agentId,
      reason: reason ?? null
    }),
  claimCase: (caseId: string) =>
    postJson<SupportCaseSummary>(`/api/v1/support/cases/${caseId}/claim`, {}),
  mergeCase: (caseId: string, targetCaseId: string, reason: string) =>
    postJson<SupportCaseRelationView>(`/api/v1/support/cases/${caseId}/merge`, {
      targetCaseId,
      reason
    }),
  splitCase: (
    caseId: string,
    payload: { subject: string; description: string; channel: SupportChannel; reason: string }
  ) => postJson<SupportCaseRelationView>(`/api/v1/support/cases/${caseId}/split`, payload),

  // Case Sub-collections
  listHistory: (caseId: string) =>
    getJson<SupportStateHistoryView[]>(`/api/v1/support/cases/${caseId}/history`),
  listRelations: (caseId: string) =>
    getJson<SupportCaseRelationView[]>(`/api/v1/support/cases/${caseId}/relations`),
  listReferences: (caseId: string) =>
    getJson<CaseReferenceView[]>(`/api/v1/support/cases/${caseId}/references`),
  addReference: (
    caseId: string,
    payload: { sourceModule: string; sourceType: string; sourceId: string; referenceLabel?: string }
  ) => postJson<CaseReferenceView>(`/api/v1/support/cases/${caseId}/references`, payload),
  listPhoneInteractions: (caseId: string) =>
    getJson<PhoneInteractionView[]>(`/api/v1/support/cases/${caseId}/phone-interactions`),
  addPhoneInteraction: (
    caseId: string,
    payload: {
      direction: string;
      phoneNumber: string;
      startedAt: string;
      durationSeconds?: number | null;
      outcome?: string | null;
      recordingReference?: string | null;
      notes?: string | null;
    }
  ) =>
    postJson<PhoneInteractionView>(
      `/api/v1/support/cases/${caseId}/phone-interactions`,
      payload
    ),
  listHandoffs: (caseId: string) =>
    getJson<HandoffView[]>(`/api/v1/support/cases/${caseId}/handoffs`),
  createHandoff: (
    caseId: string,
    payload: {
      targetCapability: string;
      requestType: string;
      contextJson?: string | null;
      idempotencyKey?: string;
    }
  ) =>
    postJson<HandoffView>(`/api/v1/support/cases/${caseId}/handoffs`, {
      ...payload,
      idempotencyKey: payload.idempotencyKey ?? crypto.randomUUID()
    }),
  executeHandoff: (handoffId: string) =>
    postJson<HandoffView>(`/api/v1/support/handoffs/${handoffId}/execute`, {}),
  updateHandoffStatus: (handoffId: string, state: string) =>
    postJson<HandoffView>(`/api/v1/support/handoffs/${handoffId}/status`, { state }),
  getCaseCsat: (caseId: string) =>
    getJson<CsatView | null>(`/api/v1/support/cases/${caseId}/csat`),
  submitCaseCsat: (caseId: string, score: number, comment: string | null, channel = "Manual") =>
    postJson<CsatView>(`/api/v1/support/cases/${caseId}/csat`, { score, comment, channel }),

  // Queues, Routing, Presence
  listQueues: () => getJson<SupportQueueView[]>("/api/v1/support/queues"),
  getQueueWork: (queueId: string) =>
    getJson<SupportCaseSummary[]>(`/api/v1/support/queues/${queueId}/work`),
  assignNextFromQueue: (queueId: string) =>
    postJson<SupportCaseSummary>(`/api/v1/support/queues/${queueId}/assign-next`, {}),
  getMyPresence: () => getJson<SupportPresenceView | null>("/api/v1/support/agents/me/presence"),
  setMyPresence: (presence: string, capacityOverride?: number | null) =>
    postJson<SupportPresenceView>("/api/v1/support/agents/me/presence", {
      presence,
      capacityOverride: capacityOverride ?? null
    }),
  previewRouting: (caseId: string, queueId?: string | null) =>
    postJson<SupportRoutingDecisionView>("/api/v1/support/routing/preview", {
      caseId,
      queueId: queueId ?? null
    }),
  commitRouting: (caseId: string) =>
    postJson<SupportRoutingDecisionView>(`/api/v1/support/cases/${caseId}/route`, {}),
  listRoutingRules: () => getJson<SupportRoutingRuleView[]>("/api/v1/support/routing/rules"),

  // SLA & Escalations
  getCaseSla: (caseId: string) =>
    getJson<SupportCaseSlaView>(`/api/v1/support/cases/${caseId}/sla`),
  ensureCaseSla: (caseId: string) =>
    postJson<SupportCaseSlaView>(`/api/v1/support/cases/${caseId}/sla/ensure`, {}),
  overrideCaseSla: (
    caseId: string,
    payload: {
      firstResponseDueAt?: string | null;
      nextResponseDueAt?: string | null;
      resolutionDueAt?: string | null;
      reason: string;
    }
  ) => postJson<SupportCaseSlaView>(`/api/v1/support/cases/${caseId}/sla/override`, payload),
  listSlaAtRisk: () => getJson<SupportSlaRiskView[]>("/api/v1/support/sla/at-risk"),
  monitorSla: () => postJson<SupportSlaMonitorView>("/api/v1/support/sla/monitor", {}),
  listSlaPolicies: () => getJson<SupportSlaPolicyView[]>("/api/v1/support/sla/policies"),
  listCaseEscalations: (caseId: string) =>
    getJson<EscalationView[]>(`/api/v1/support/cases/${caseId}/escalations`),
  listAllEscalations: () => getJson<EscalationView[]>("/api/v1/support/escalations"),
  createEscalation: (
    caseId: string,
    payload: { escalationType: string; reason: string; trigger: string; ownerAgentId?: string | null }
  ) => postJson<EscalationView>(`/api/v1/support/cases/${caseId}/escalations`, payload),
  updateEscalationStatus: (escalationId: string, status: string, ownerAgentId?: string | null) =>
    postJson<EscalationView>(`/api/v1/support/escalations/${escalationId}/status`, {
      status,
      ownerAgentId: ownerAgentId ?? null
    }),

  // Categories, Knowledge, Templates, Known Issues
  listCategories: () => getJson<SupportCategoryView[]>("/api/v1/support/categories"),
  searchKnowledge: (query: string, locale?: string, publicOnly = false) =>
    getJson<KnowledgeArticleView[]>(
      `/api/v1/support/knowledge/search${buildQuery({ query, locale, publicOnly })}`
    ),
  listKnowledgeArticles: () =>
    getJson<KnowledgeArticleAdminView[]>("/api/v1/support/knowledge/articles"),
  listKnowledgeVersions: (articleId: string) =>
    getJson<KnowledgeVersionView[]>(
      `/api/v1/support/knowledge/articles/${articleId}/versions`
    ),
  createKnowledgeArticle: (payload: {
    slug: string;
    title: string;
    locale: string;
    body: string;
    categoryId?: string | null;
  }) => postJson<KnowledgeArticleAdminView>("/api/v1/support/knowledge/articles", payload),
  createKnowledgeVersion: (articleId: string, title: string, body: string) =>
    postJson<KnowledgeVersionView>(
      `/api/v1/support/knowledge/articles/${articleId}/versions`,
      { title, body }
    ),
  reviewKnowledgeVersion: (versionId: string) =>
    postJson<KnowledgeVersionView>(`/api/v1/support/knowledge/versions/${versionId}/review`, {}),
  publishKnowledgeVersion: (versionId: string) =>
    postJson<KnowledgeVersionView>(`/api/v1/support/knowledge/versions/${versionId}/publish`, {}),
  retireKnowledgeVersion: (versionId: string) =>
    postJson<KnowledgeVersionView>(`/api/v1/support/knowledge/versions/${versionId}/retire`, {}),
  listReplyTemplates: (locale?: string) =>
    getJson<ReplyTemplateView[]>(
      `/api/v1/support/knowledge/templates${buildQuery({ locale })}`
    ),
  createReplyTemplate: (payload: { code: string; locale: string; name: string; body: string }) =>
    postJson<ReplyTemplateView>("/api/v1/support/knowledge/templates", payload),
  listKnownIssues: () => getJson<KnownIssueView[]>("/api/v1/support/known-issues"),
  createKnownIssue: (payload: {
    code: string;
    title: string;
    description: string;
    workaround?: string | null;
    knowledgeArticleId?: string | null;
  }) => postJson<KnownIssueView>("/api/v1/support/known-issues", payload),
  updateKnownIssue: (
    issueId: string,
    payload: { status: string; workaround?: string | null; reason?: string | null }
  ) => postJson<KnownIssueView>(`/api/v1/support/known-issues/${issueId}/status`, payload),

  // AI Assistance
  runAiTool<T>(
    caseId: string,
    tool:
      | "summarize"
      | "classify"
      | "draft-reply"
      | "translate"
      | "duplicates"
      | "known-issues"
      | "handoff-summary",
    payload?: { targetLanguage?: string; targetCapability?: string; draftInput?: string }
  ) {
    return postJson<AiToolResult<T>>(`/api/v1/support/cases/${caseId}/ai/${tool}`, payload ?? {});
  },

  // Reports & Analytics
  getReportSummary: (params?: {
    from?: string;
    to?: string;
    queueId?: string;
    categoryCode?: string;
    status?: SupportCaseStatus;
  }) =>
    getJson<SupportReportSummaryView>(
      `/api/v1/support/reports/summary${buildQuery(params ?? {})}`
    ),
  getReportDrillThrough: (
    metricCode: string,
    params?: {
      from?: string;
      to?: string;
      queueId?: string;
      categoryCode?: string;
      status?: SupportCaseStatus;
      page?: number;
      pageSize?: number;
    }
  ) =>
    getJson<SupportReportDrillThroughView>(
      `/api/v1/support/reports/${encodeURIComponent(metricCode)}/cases${buildQuery(params ?? {})}`
    ),

  // External Identities, Portal Scopes, Privacy & Legacy Import
  listExternalIdentities: () =>
    getJson<ExternalIdentityView[]>("/api/v1/support/external-identities"),
  resolveExternalIdentity: (payload: {
    channel: string;
    address: string;
    displayName?: string | null;
    providerIdentityReference?: string | null;
  }) => postJson<ExternalIdentityView>("/api/v1/support/external-identities/resolve", payload),
  linkExternalIdentity: (
    identityId: string,
    payload: { contactId?: string | null; partyId?: string | null; reason: string }
  ) => postJson<ExternalIdentityView>(`/api/v1/support/external-identities/${identityId}/link`, payload),
  listPortalAccessScopes: () =>
    getJson<PortalAccessScopeView[]>("/api/v1/support/portal/access-scopes"),
  grantPortalAccessScope: (payload: {
    externalIdentityId: string;
    partyId: string;
    role: string;
    siteId?: string | null;
    reason: string;
  }) => postJson<PortalAccessScopeView>("/api/v1/support/portal/access-scopes", payload),
  exportPrivacyCase: (caseId: string) =>
    getJson<PortalCaseExport>(`/api/v1/support/cases/${caseId}/privacy/export`),
  setLegalHold: (caseId: string, enabled: boolean, reason: string) =>
    postJson<{ caseId: string; enabled: boolean }>(
      `/api/v1/support/cases/${caseId}/privacy/legal-hold`,
      { enabled, reason }
    ),
  redactCase: (caseId: string, reason: string) =>
    postJson<{ caseId: string; redacted: boolean }>(
      `/api/v1/support/cases/${caseId}/privacy/redact`,
      { reason }
    ),
  previewLegacyImport: (payload: unknown) =>
    postJson<SupportLegacyImportBatchView>("/api/v1/support/imports/legacy/preview", payload),
  validateLegacyImport: (batchId: string) =>
    postJson<SupportLegacyImportBatchView>(`/api/v1/support/imports/legacy/${batchId}/validate`, {}),
  commitLegacyImport: (batchId: string) =>
    postJson<SupportLegacyImportBatchView>(`/api/v1/support/imports/legacy/${batchId}/commit`, {}),
  replayLegacyImport: (batchId: string) =>
    postJson<SupportLegacyImportBatchView>(`/api/v1/support/imports/legacy/${batchId}/replay`, {}),
  reconcileLegacyImport: (batchId: string) =>
    getJson<SupportLegacyImportReconciliationView>(
      `/api/v1/support/imports/legacy/${batchId}/reconciliation`
    ),

  // Customer Portal
  portalGetContext: () =>
    getJson<PortalSessionContextView>("/api/v1/support/portal/context"),
  portalListCases: (page = 1, pageSize = 25) =>
    getJson<PortalCaseSummary[]>(`/api/v1/support/portal/cases${buildQuery({ page, pageSize })}`),
  portalGetCase: (caseId: string) =>
    getJson<PortalCaseDetails>(`/api/v1/support/portal/cases/${caseId}`),
  portalCreateCase: (
    payload: { legalEntityId: string; customerPartyId?: string | null; siteId?: string | null; subject: string; description: string },
    idempotencyKey = crypto.randomUUID()
  ) => postJson<PortalCaseDetails>("/api/v1/support/portal/cases", payload, idempotencyKey),
  portalReplyCase: (caseId: string, text: string, idempotencyKey = crypto.randomUUID()) =>
    postJson<PortalMessageView>(`/api/v1/support/portal/cases/${caseId}/reply`, { text }, idempotencyKey),
  portalAttachFile: (caseId: string, fileId: string) =>
    postJson<PortalAttachmentView>(`/api/v1/support/portal/cases/${caseId}/attachments`, { fileId }),
  portalCreateAttachmentUploadIntent: (
    caseId: string,
    payload: { fileName: string; contentType: string; sizeBytes: number }
  ) =>
    postJson<{
      fileRef: string;
      url: string;
      fields: Record<string, string>;
      contentType: string;
      sizeBytes: number;
      expiresAt: string;
    }>(`/api/v1/support/portal/cases/${caseId}/attachments/upload-intents`, payload),
  portalCompleteAttachmentUpload: (caseId: string, fileRef: string) =>
    postJson<{ ready: boolean; rejected: boolean; reasonCode?: string | null }>(
      `/api/v1/support/portal/cases/${caseId}/attachments/uploads/${fileRef}/complete`,
      {}
    ),
  portalGetAttachment: (caseId: string, fileId: string) =>
    getJson<PortalAttachmentView>(`/api/v1/support/portal/cases/${caseId}/attachments/${fileId}`),
  portalUploadAttachment: async (caseId: string, file: File) => {
    const contentType = file.type || "application/octet-stream";
    const intent = await postJson<{
      fileRef: string;
      url: string;
      fields: Record<string, string>;
    }>(`/api/v1/support/portal/cases/${caseId}/attachments/upload-intents`, {
      fileName: file.name,
      contentType,
      sizeBytes: file.size
    });
    const form = new FormData();
    for (const [key, value] of Object.entries(intent.fields)) {
      form.append(key, value);
    }
    form.append("file", file);
    const uploadRes = await fetch(intent.url, { method: "POST", body: form });
    if (!uploadRes.ok) {
      throw { code: "platform.files_storage_unavailable" };
    }
    const completion = await postJson<{ ready: boolean; rejected: boolean; reasonCode?: string | null }>(
      `/api/v1/support/portal/cases/${caseId}/attachments/uploads/${intent.fileRef}/complete`,
      {}
    );
    if (completion.rejected || !completion.ready) {
      throw { code: completion.reasonCode ?? "files.content_validation_failed" };
    }
    return intent.fileRef;
  },
  portalSubmitCsat: (caseId: string, score: number, comment: string | null) =>
    postJson<PortalCsatView>(`/api/v1/support/portal/cases/${caseId}/csat`, { score, comment }),
  portalSearchKnowledge: (query: string, locale?: string) =>
    getJson<KnowledgeArticleView[]>(
      `/api/v1/support/portal/knowledge/search${buildQuery({ query, locale })}`
    ),

  // Authorized cross-module business lookups (read-only)
  lookupSalesOrders: async (legalEntityId: string, search?: string): Promise<readonly LookupSalesOrderSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupSalesOrderSummary[] } | readonly LookupSalesOrderSummary[]>(
      `/api/v1/sales/legal-entities/${legalEntityId}/orders${buildQuery({ search, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupSalesOrderSummary[] }).items ?? []);
  },
  lookupSalesOrderDetail: (legalEntityId: string, orderId: string) =>
    getJson<LookupSalesOrderDetail>(`/api/v1/sales/legal-entities/${legalEntityId}/orders/${orderId}`),
  lookupSalesOrderReturnEligibility: (legalEntityId: string, orderId: string) =>
    getJson<LookupSalesOrderReturnEligibility>(`/api/v1/sales/legal-entities/${legalEntityId}/orders/${orderId}/return-eligibility`),
  lookupCustomerPayments: async (legalEntityId: string, search?: string): Promise<readonly LookupPaymentSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupPaymentSummary[] } | readonly LookupPaymentSummary[]>(
      `/api/v1/payments/legal-entities/${legalEntityId}${buildQuery({ direction: "Incoming", search, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupPaymentSummary[] }).items ?? []);
  },
  lookupPaymentRefundEligibility: (legalEntityId: string, paymentId: string) =>
    getJson<LookupPaymentRefundEligibility>(`/api/v1/payments/legal-entities/${legalEntityId}/${paymentId}/refund-eligibility`),
  lookupCustomerInvoices: async (legalEntityId: string, partyId: string): Promise<readonly LookupInvoiceSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupInvoiceSummary[] } | readonly LookupInvoiceSummary[]>(
      `/api/v1/invoicing/invoices${buildQuery({ legalEntityId, partyId, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupInvoiceSummary[] }).items ?? []);
  },
  lookupProducts: async (search?: string): Promise<readonly LookupProductSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupProductSummary[] } | readonly LookupProductSummary[]>(
      `/api/v1/catalog/products${buildQuery({ search, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupProductSummary[] }).items ?? []);
  },
  lookupServiceRequests: async (legalEntityId: string, search?: string): Promise<readonly LookupServiceRequestSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupServiceRequestSummary[] } | readonly LookupServiceRequestSummary[]>(
      `/api/v1/service/requests${buildQuery({ legalEntityId, search, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupServiceRequestSummary[] }).items ?? []);
  },
  lookupInstalledBase: async (legalEntityId: string, customerPartyId: string): Promise<readonly LookupInstalledBaseSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupInstalledBaseSummary[] } | readonly LookupInstalledBaseSummary[]>(
      `/api/v1/service/installed-base${buildQuery({ legalEntityId, customerPartyId, page: 1, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupInstalledBaseSummary[] }).items ?? []);
  },
  lookupQualityIssues: async (legalEntityId: string): Promise<readonly LookupQualityIssueSummary[]> => {
    const res = await getJson<{ readonly items?: readonly LookupQualityIssueSummary[] } | readonly LookupQualityIssueSummary[]>(
      `/api/v1/quality/issues${buildQuery({ legalEntityId, pageSize: 25 })}`
    );
    return Array.isArray(res) ? res : ((res as { readonly items?: readonly LookupQualityIssueSummary[] }).items ?? []);
  }
};
