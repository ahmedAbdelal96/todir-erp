import { generateKey, httpClient, type RequestOptions } from "../../../core/api/http-client.ts";

export interface AnalysisDefinition {
  readonly code: string;
  readonly version: number;
  readonly displayNameAr: string;
  readonly displayNameEn: string;
  readonly status: string;
}

export interface AnalysisRun {
  readonly id: string;
  readonly code: string;
  readonly status: "Queued" | "Running" | "Completed" | "Failed" | "Cancelled";
  readonly legalEntityId: string;
  readonly requestedAt: string;
  readonly completedAt?: string | null;
  readonly warnings: readonly string[];
  readonly failureCode?: string | null;
  readonly branchId?: string | null;
  readonly fromDate?: string | null;
  readonly toDate?: string | null;
  readonly dueBefore?: string | null;
  readonly dateBasis?: string | null;
}

export interface AnalysisRunPage {
  readonly items: readonly AnalysisRun[];
  readonly nextCursor?: string | null;
}

export interface AnalysisEvidence {
  readonly evidenceType: string;
  readonly sourceReference: string;
  readonly dueDate?: string | null;
  readonly currency: string;
  readonly openAmount: string;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly partyId?: string | null;
  readonly partyLabel?: string | null;
  readonly sourceItemId?: string | null;
  readonly sourceType?: string | null;
  readonly polarity?: "Debit" | "Credit" | null;
  readonly sourceVersion?: number;
  readonly transactionAmount?: string | null;
  readonly transactionCurrency?: string | null;
}

export interface AnalysisEvidencePage {
  readonly items: readonly AnalysisEvidence[];
  readonly nextCursor?: string | null;
}

export interface AnalysisRequest {
  readonly legalEntityId: string;
  readonly branchId?: string | null;
  readonly partyIds?: readonly string[] | null;
  readonly asOfDate?: string | null;
  readonly dueBefore?: string | null;
  readonly pageSize?: number | null;
}

export interface AnalysisMetric {
  readonly code: string;
  readonly labelAr: string;
  readonly currency: string;
  readonly amount: string;
  readonly count: number;
}

export interface AnalysisPartySummary {
  readonly label: string;
  readonly currency: string;
  readonly openAmount: string;
  readonly overdueAmount: string;
  readonly openItemCount: number;
  readonly partialItemCount: number;
  readonly partyId?: string | null;
  readonly dataQuality?: "Complete" | "Sampled" | "Legacy" | string;
  readonly grossOpenDebitAmount?: string | null;
  readonly grossDueDebitAmount?: string | null;
  readonly grossOverdueDebitAmount?: string | null;
  readonly openCreditAmount?: string | null;
  readonly signedNetOpenAmount?: string | null;
  readonly signedNetDueAmount?: string | null;
}

export interface AnalysisResult {
  readonly runId: string;
  readonly code: string;
  readonly definitionVersion: number;
  readonly cutoffDate: string;
  readonly metrics: readonly AnalysisMetric[];
  readonly partySummaries: readonly AnalysisPartySummary[];
  readonly warnings: readonly string[];
  readonly sourceWatermark: string;
  readonly publishedAt: string;
}

export interface AnalysisRecommendation {
  readonly id: string;
  readonly ruleCode: string;
  readonly status: "Open" | "Accepted" | "Rejected" | "Deferred";
  readonly priority: "High" | "Medium" | "Low";
  readonly partyLabel?: string | null;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly version: number;
  readonly partyId?: string | null;
  readonly sourceReference?: string | null;
  readonly currency?: string | null;
  readonly amount?: string | null;
  readonly ruleVersion?: number;
  readonly confidence?: string;
  readonly dataQuality?: string;
  readonly evidenceReferences?: readonly string[] | null;
}

export type RecommendationDecision = "Accepted" | "Rejected" | "Deferred";

const base = "/api/v1/analysis";
const options = (
  legalEntityId: string,
  extra: RequestOptions = {},
  signal?: AbortSignal
): RequestOptions => ({
  legalEntityId,
  ...(signal ? { signal } : {}),
  ...extra
});

export const collectionsAnalysisApi = {
  definitions: (signal?: AbortSignal) =>
    httpClient<readonly AnalysisDefinition[]>(`${base}/definitions`, signal ? { signal } : {}),
  runs: (legalEntityId: string, cursor?: string, signal?: AbortSignal) => {
    const query = new URLSearchParams({ legalEntityId, pageSize: "10" });
    if (cursor) query.set("cursor", cursor);
    return httpClient<AnalysisRunPage>(`${base}/runs?${query.toString()}`, options(legalEntityId, {}, signal));
  },
  run: (
    request: AnalysisRequest,
    idempotencyKey?: string
  ): Promise<{ runId: string; existing: boolean; status: string }> =>
    httpClient(`${base}/runs`, {
      ...options(request.legalEntityId),
      method: "POST",
      body: JSON.stringify(request),
      idempotencyKey: idempotencyKey ?? generateKey()
    }),
  status: (runId: string, legalEntityId: string, signal?: AbortSignal) =>
    httpClient<AnalysisRun>(`${base}/runs/${encodeURIComponent(runId)}`, options(legalEntityId, {}, signal)),
  cancel: (runId: string, legalEntityId: string): Promise<{ runId: string; status: string }> =>
    httpClient(`${base}/runs/${encodeURIComponent(runId)}/cancel`, {
      ...options(legalEntityId),
      method: "POST"
    }),
  result: (runId: string, legalEntityId: string, signal?: AbortSignal) =>
    httpClient<AnalysisResult>(`${base}/runs/${encodeURIComponent(runId)}/result`, options(legalEntityId, {}, signal)),
  evidence: (runId: string, legalEntityId: string, cursor?: string, pageSize = 50, signal?: AbortSignal) => {
    const query = new URLSearchParams({ pageSize: String(pageSize) });
    if (cursor) query.set("cursor", cursor);
    return httpClient<AnalysisEvidencePage>(
      `${base}/runs/${encodeURIComponent(runId)}/evidence?${query.toString()}`,
      options(legalEntityId, {}, signal)
    );
  },
  recommendations: (runId: string, legalEntityId: string, signal?: AbortSignal) =>
    httpClient<readonly AnalysisRecommendation[]>(
      `${base}/runs/${encodeURIComponent(runId)}/recommendations`,
      options(legalEntityId, {}, signal)
    ),
  review: (
    id: string,
    decision: RecommendationDecision,
    expectedVersion: number,
    note?: string,
    legalEntityId?: string
  ) =>
    httpClient(`${base}/recommendations/${encodeURIComponent(id)}/review`, {
      ...(legalEntityId ? options(legalEntityId) : {}),
      method: "POST",
      body: JSON.stringify({ decision, expectedVersion, note: note?.trim() || undefined }),
      idempotencyKey: generateKey()
    })
};
