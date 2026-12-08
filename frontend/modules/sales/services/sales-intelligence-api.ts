import { generateKey, httpClient, type RequestOptions } from "../../../core/api/http-client.ts";

export interface AnalysisDefinition {
  readonly code: string;
  readonly version: number;
  readonly displayNameAr: string;
  readonly displayNameEn: string;
  readonly status: string;
}

export type SalesDateBasis = "DocumentDate";

export interface SalesAnalysisRunRequest {
  readonly legalEntityId: string;
  readonly branchId?: string | null;
  readonly code: "sales-intelligence";
  readonly fromDate: string;
  readonly toDate: string;
  readonly dateBasis: SalesDateBasis;
  readonly pageSize?: number | null;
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

export interface AnalysisMetric {
  readonly code: string;
  readonly labelAr: string;
  readonly currency: string;
  readonly amount: string | number;
  readonly count: number;
}

export interface SalesAnalysisCurrencySummary {
  readonly currency: string;
  readonly currentNetSales: string | number;
  readonly previousNetSales: string | number;
  readonly returns: string | number;
  readonly changeAmount: string | number;
  readonly changePercent?: string | number | null;
  readonly currentGrossSales: string | number;
  readonly previousGrossSales: string | number;
  readonly currentDocumentCount: number;
  readonly previousDocumentCount: number;
  readonly currentDiscounts: string | number;
  readonly previousDiscounts: string | number;
  readonly currentReturnRate?: string | number | null;
  readonly previousReturnRate?: string | number | null;
  readonly previousReturns: string | number;
  readonly dataQuality: string;
}

export interface SalesAnalysisChannel {
  readonly channel: string;
  readonly currency: string;
  readonly netSales: string | number;
  readonly saleCount: number;
  readonly returns: string | number;
  readonly discountAmount: string | number;
  readonly previousNetSales: string | number;
  readonly changeAmount: string | number;
  readonly changePercent?: string | number | null;
  readonly dataQuality: string;
}

export interface SalesAnalysisDimension {
  readonly dimension: "channel" | "customer" | "product" | "branch" | string;
  readonly identity: string;
  readonly currency: string;
  readonly currentAmount: string | number;
  readonly previousAmount: string | number;
  readonly changeAmount: string | number;
  readonly currentCount: number;
  readonly previousCount: number;
  readonly dataQuality: string;
  readonly currentShare?: string | number | null;
  readonly previousShare?: string | number | null;
}

export interface SalesAnalysisCoverage {
  readonly source: string;
  readonly period: string;
  readonly includedDocuments: number;
  readonly includedLines: number;
  readonly status: "Complete" | "PartialWithWarnings" | "NotReady" | string;
  readonly warnings: readonly string[];
  readonly populationBoundaryProven: boolean;
  readonly watermarkAvailable: boolean;
  readonly populationDocumentCount?: number | null;
  readonly populationLineCount?: number | null;
  readonly populationNetAmounts?: Readonly<Record<string, string | number>> | null;
  readonly exclusions?: readonly string[] | null;
}

export interface SalesAnalysisDiagnostic {
  readonly code: string;
  readonly currency: string;
  readonly value?: string | number | null;
  readonly dataQuality: string;
  readonly suppressionReason?: string | null;
}

export interface SalesAnalysisPerformanceMetric {
  readonly code: string;
  readonly currency: string;
  readonly currentValue?: string | number | null;
  readonly previousValue?: string | number | null;
  readonly changeAmount?: string | number | null;
  readonly changePercent?: string | number | null;
  readonly currentDocumentCount: number;
  readonly previousDocumentCount: number;
  readonly dataQuality: string;
}

export interface SalesAnalysisDetails {
  readonly currencySummaries: readonly SalesAnalysisCurrencySummary[];
  readonly channels: readonly SalesAnalysisChannel[];
  readonly dimensions: readonly SalesAnalysisDimension[];
  readonly suppressedMetrics: readonly string[];
  readonly coverage: readonly SalesAnalysisCoverage[];
  readonly completeness: "Complete" | "PartialWithWarnings" | "NotReady" | string;
  readonly branchScope?: string | null;
  readonly dateBasis: string;
  readonly currentFrom: string;
  readonly currentToExclusive: string;
  readonly comparisonFrom: string;
  readonly comparisonToExclusive: string;
  readonly diagnostics?: readonly SalesAnalysisDiagnostic[] | null;
  readonly performance?: readonly SalesAnalysisPerformanceMetric[] | null;
  readonly recommendationPolicyVersion: string;
  readonly recommendationPolicyFingerprint?: string | null;
}

export interface AnalysisSourceMetadata {
  readonly sourceId: string;
  readonly sessionId: string;
  readonly startedAtUtc: string;
  readonly knownAtUtc: string;
  readonly expiresAtUtc: string;
  readonly isolationLevel: string;
  readonly readOnly: boolean;
  readonly durableChangeMarker?: string | null;
  readonly populationBoundaryProven: boolean;
  readonly watermarkAvailable: boolean;
  readonly populationDocumentCount?: number | null;
  readonly populationLineCount?: number | null;
  readonly populationNetAmounts?: Readonly<Record<string, string | number>> | null;
  readonly exclusions?: readonly string[] | null;
  readonly boundedPopulationFingerprint?: string | null;
}

export interface SalesAnalysisResult {
  readonly runId: string;
  readonly code: string;
  readonly definitionVersion: number;
  readonly cutoffDate: string;
  readonly metrics: readonly AnalysisMetric[];
  readonly warnings: readonly string[];
  readonly sourceWatermark: string;
  readonly publishedAt: string;
  readonly sales?: SalesAnalysisDetails | null;
  readonly sourceMetadata?: readonly AnalysisSourceMetadata[] | null;
}

export interface AnalysisEvidence {
  readonly evidenceType: string;
  readonly sourceReference: string;
  readonly dueDate?: string | null;
  readonly currency: string;
  readonly openAmount: string | number;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly partyId?: string | null;
  readonly partyLabel?: string | null;
  readonly sourceItemId?: string | null;
  readonly sourceType?: string | null;
  readonly polarity?: "Debit" | "Credit" | string | null;
  readonly sourceVersion?: number;
  readonly transactionAmount?: string | number | null;
  readonly transactionCurrency?: string | null;
  readonly analysisPeriod?: "Current" | "Comparison" | string | null;
}

export interface AnalysisEvidencePage {
  readonly items: readonly AnalysisEvidence[];
  readonly nextCursor?: string | null;
}

export type RecommendationDecision = "Accepted" | "Rejected" | "Deferred";

export interface AnalysisRecommendation {
  readonly id: string;
  readonly ruleCode: string;
  readonly priority: "High" | "Medium" | "Low" | string;
  readonly partyLabel?: string | null;
  readonly partyId?: string | null;
  readonly sourceReference?: string | null;
  readonly currency: string;
  readonly amount: string | number;
  readonly ruleVersion?: number;
  readonly confidence?: string;
  readonly dataQuality?: string;
  readonly explanation: string;
  readonly explanationEn?: string | null;
  readonly evidenceReferences: readonly string[];
  readonly status: "Open" | RecommendationDecision;
  readonly version?: number;
  readonly reviewedBy?: string | null;
  readonly reviewedAt?: string | null;
  readonly policyVersion?: string;
  readonly policyFingerprint?: string | null;
}

export interface ReviewRecommendationRequest {
  readonly decision: RecommendationDecision;
  readonly expectedVersion: number;
  readonly note?: string | null;
}

function entityOptions(
  legalEntityId: string,
  extra: Partial<RequestOptions> = {},
  signal?: AbortSignal
): RequestOptions {
  return {
    ...extra,
    ...(signal ? { signal } : {}),
    headers: {
      ...(extra.headers ?? {}),
      "X-Legal-Entity-Id": legalEntityId
    }
  };
}

export const salesIntelligenceApi = {
  definitions(signal?: AbortSignal): Promise<readonly AnalysisDefinition[]> {
    return httpClient<readonly AnalysisDefinition[]>(
      "/api/v1/analysis/definitions",
      signal ? { signal } : {}
    );
  },

  startRun(
    request: SalesAnalysisRunRequest,
    idempotencyKey?: string,
    options?: Pick<RequestOptions, "signal">
  ): Promise<{ readonly runId: string; readonly existing: boolean; readonly status: string }> {
    return httpClient<{ readonly runId: string; readonly existing: boolean; readonly status: string }>(
      "/api/v1/analysis/runs",
      entityOptions(
        request.legalEntityId,
        {
          method: "POST",
          body: JSON.stringify(request),
          idempotencyKey: idempotencyKey ?? generateKey()
        },
        options?.signal ?? undefined
      )
    );
  },

  runs(legalEntityId: string, cursor?: string | null, signal?: AbortSignal): Promise<AnalysisRunPage> {
    const query = new URLSearchParams({ legalEntityId, code: "sales-intelligence", pageSize: "20" });
    if (cursor) query.set("cursor", cursor);
    return httpClient<AnalysisRunPage>(
      `/api/v1/analysis/runs?${query.toString()}`,
      entityOptions(legalEntityId, {}, signal)
    );
  },

  status(runId: string, legalEntityId: string, signal?: AbortSignal): Promise<AnalysisRun> {
    return httpClient<AnalysisRun>(
      `/api/v1/analysis/runs/${encodeURIComponent(runId)}`,
      entityOptions(legalEntityId, {}, signal)
    );
  },

  cancel(runId: string, legalEntityId: string, idempotencyKey?: string): Promise<{ readonly runId: string; readonly status: string }> {
    return httpClient<{ readonly runId: string; readonly status: string }>(
      `/api/v1/analysis/runs/${encodeURIComponent(runId)}/cancel`,
      entityOptions(legalEntityId, {
        method: "POST",
        idempotencyKey: idempotencyKey ?? generateKey()
      })
    );
  },

  result(runId: string, legalEntityId: string, signal?: AbortSignal): Promise<SalesAnalysisResult> {
    return httpClient<SalesAnalysisResult>(
      `/api/v1/analysis/runs/${encodeURIComponent(runId)}/result`,
      entityOptions(legalEntityId, {}, signal)
    );
  },

  evidence(
    runId: string,
    legalEntityId: string,
    cursor?: string | null,
    pageSize = 50,
    signal?: AbortSignal
  ): Promise<AnalysisEvidencePage> {
    const query = new URLSearchParams({ pageSize: String(pageSize) });
    if (cursor) query.set("cursor", cursor);
    return httpClient<AnalysisEvidencePage>(
      `/api/v1/analysis/runs/${encodeURIComponent(runId)}/evidence?${query.toString()}`,
      entityOptions(legalEntityId, {}, signal)
    );
  },

  recommendations(
    runId: string,
    legalEntityId: string,
    signal?: AbortSignal
  ): Promise<readonly AnalysisRecommendation[]> {
    return httpClient<readonly AnalysisRecommendation[]>(
      `/api/v1/analysis/runs/${encodeURIComponent(runId)}/recommendations`,
      entityOptions(legalEntityId, {}, signal)
    );
  },

  reviewRecommendation(
    recommendationId: string,
    legalEntityId: string,
    request: ReviewRecommendationRequest,
    idempotencyKey?: string
  ): Promise<void> {
    return httpClient<void>(
      `/api/v1/analysis/recommendations/${encodeURIComponent(recommendationId)}/review`,
      entityOptions(legalEntityId, {
        method: "POST",
        body: JSON.stringify({
          decision: request.decision,
          expectedVersion: request.expectedVersion,
          note: request.note?.trim() || undefined
        }),
        idempotencyKey: idempotencyKey ?? generateKey()
      })
    );
  }
};
