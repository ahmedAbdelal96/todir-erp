import React, { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { Alert, Button, ErrorState, LoadingState } from "../../../components/primitives/index.ts";
import { DataGrid, type DataGridColumn } from "../../../components/grid/index.ts";
import { MoneyDisplay } from "../../../components/fields/index.ts";
import { DateTimeDisplay } from "../../../components/fields/date-time-display.tsx";
import { useOptionalPermissions } from "../../../core/runtime/runtime-provider.tsx";
import { useSubledgerScope } from "../hooks/subledger-queries.ts";
import { useCollectionsAnalysisEvidence, useCollectionsAnalysisRecommendations, useCollectionsAnalysisResult, useCollectionsAnalysisRuns, useCollectionsAnalysisStatus, useReviewCollectionsRecommendation, useStartCollectionsAnalysis } from "../hooks/collections-analysis-queries.ts";
import type { AnalysisEvidence, AnalysisPartySummary, AnalysisRecommendation, AnalysisRun } from "../services/collections-analysis-api.ts";

const money = (amount: string | number | null | undefined, currency: string) => <MoneyDisplay value={amount == null ? null : { amount: String(amount), currency }} displayCurrencyCode />;

export function CollectionsAnalysisPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("subledger"); const { legalEntityId } = useSubledgerScope(); const permissions = useOptionalPermissions(); const [params, setParams] = useSearchParams();
  const selectedRunId = params.get("runId") ?? undefined; const dueBefore = params.get("dueBefore") ?? new Date().toISOString().slice(0, 10);
  const [historyCursor, setHistoryCursor] = useState<string | undefined>(); const [historyItems, setHistoryItems] = useState<AnalysisRun[]>([]); const [evidenceCursor, setEvidenceCursor] = useState<string | undefined>(); const [evidenceItems, setEvidenceItems] = useState<AnalysisEvidence[]>([]); const lastStableLegalEntityId = useRef<string | undefined>(undefined);
  const runs = useCollectionsAnalysisRuns(legalEntityId, historyCursor); const status = useCollectionsAnalysisStatus(selectedRunId, legalEntityId); const completedRunId = status.data?.status === "Completed" ? selectedRunId : undefined; const result = useCollectionsAnalysisResult(completedRunId, legalEntityId); const evidence = useCollectionsAnalysisEvidence(completedRunId, legalEntityId, evidenceCursor); const recommendations = useCollectionsAnalysisRecommendations(selectedRunId, legalEntityId);
  useEffect(() => { if (!legalEntityId) return; if (lastStableLegalEntityId.current && lastStableLegalEntityId.current !== legalEntityId) { setHistoryCursor(undefined); setHistoryItems([]); setParams(current => { current.delete("runId"); return current; }); } lastStableLegalEntityId.current = legalEntityId; }, [legalEntityId, setParams]);
  useEffect(() => { if (runs.data) setHistoryItems((current) => historyCursor ? [...current, ...runs.data.items] : [...runs.data.items]); }, [historyCursor, runs.data]);
  useEffect(() => { setEvidenceCursor(undefined); setEvidenceItems([]); }, [selectedRunId]);
  useEffect(() => { if (evidence.data) setEvidenceItems((current) => evidenceCursor ? [...current, ...evidence.data.items] : [...evidence.data.items]); }, [evidence.data, evidenceCursor]);
  const start = useStartCollectionsAnalysis(legalEntityId); const review = useReviewCollectionsRecommendation(selectedRunId);
  const run = () => { if (!legalEntityId) return; start.mutate({ dueBefore, pageSize: 200 }, { onSuccess: (created) => setParams(current => { current.set("runId", created.runId); return current; }) }); };
  const partyColumns = useMemo<readonly DataGridColumn<AnalysisPartySummary>[]>(() => {
    if ((result.data?.definitionVersion ?? 2) >= 3) return [
      { id: "label", header: t("collectionsAnalysis.customer"), width: 170 },
      { id: "grossOpenDebitAmount", header: t("collectionsAnalysis.grossOpenDebit"), cellRenderer: ({ row }) => money(row.grossOpenDebitAmount, row.currency), align: "end" },
      { id: "grossDueDebitAmount", header: t("collectionsAnalysis.grossDueDebit"), cellRenderer: ({ row }) => money(row.grossDueDebitAmount, row.currency), align: "end" },
      { id: "grossOverdueDebitAmount", header: t("collectionsAnalysis.grossOverdueDebit"), cellRenderer: ({ row }) => money(row.grossOverdueDebitAmount, row.currency), align: "end" },
      { id: "openCreditAmount", header: t("collectionsAnalysis.openCredit"), cellRenderer: ({ row }) => money(row.openCreditAmount, row.currency), align: "end" },
      { id: "signedNetOpenAmount", header: t("collectionsAnalysis.signedNetOpen"), cellRenderer: ({ row }) => money(row.signedNetOpenAmount, row.currency), align: "end" },
      { id: "openItemCount", header: t("collectionsAnalysis.openItems"), align: "end" },
      { id: "partialItemCount", header: t("collectionsAnalysis.partialItems"), align: "end" }
    ];
    return [
      { id: "label", header: t("collectionsAnalysis.customer"), width: 170 },
      { id: "openAmount", header: t("collectionsAnalysis.openBalance"), cellRenderer: ({ row }) => money(row.openAmount, row.currency), align: "end" },
      { id: "overdueAmount", header: t("collectionsAnalysis.overdueBalance"), cellRenderer: ({ row }) => money(row.overdueAmount, row.currency), align: "end" },
      { id: "openItemCount", header: t("collectionsAnalysis.openItems"), align: "end" },
      { id: "partialItemCount", header: t("collectionsAnalysis.partialItems"), align: "end" }
    ];
  }, [result.data?.definitionVersion, t]);
  const runColumns = useMemo<readonly DataGridColumn<AnalysisRun>[]>(() => [
    { id: "requestedAt", header: t("collectionsAnalysis.requestedAt"), width: 210, cellRenderer: ({ value }) => <DateTimeDisplay value={String(value)} type="datetime" /> },
    { id: "status", header: t("collectionsAnalysis.status"), width: 140, cellRenderer: ({ value }) => <span>{String(value) === "Queued" ? t("collectionsAnalysis.statuses.Queued") : String(value) === "Running" ? t("collectionsAnalysis.statuses.Running") : String(value) === "Completed" ? t("collectionsAnalysis.statuses.Completed") : String(value) === "Failed" ? t("collectionsAnalysis.statuses.Failed") : t("collectionsAnalysis.statuses.Cancelled")}</span> },
    { id: "id", header: t("collectionsAnalysis.openResult"), cellRenderer: ({ row }) => <Button size="compact" variant="secondary" onPress={() => setParams(current => { current.set("runId", row.id); return current; })}>{t("collectionsAnalysis.view")}</Button> }
  ], [setParams, t]);
  const evidenceColumns = useMemo<readonly DataGridColumn<AnalysisEvidence>[]>(() => [
    { id: "partyLabel", header: t("collectionsAnalysis.customer"), width: 170, cellRenderer: ({ row }) => row.partyLabel ?? t("collectionsAnalysis.unnamedCustomer") },
    { id: "evidenceType", header: t("collectionsAnalysis.evidenceType"), width: 160, cellRenderer: ({ value }) => t(`collectionsAnalysis.evidenceTypes.${String(value)}`, { defaultValue: t("collectionsAnalysis.unknownEvidence") }) },
    { id: "sourceReference", header: t("collectionsAnalysis.sourceReference"), width: 190 },
    { id: "dueDate", header: t("collectionsAnalysis.dueDate"), width: 130 },
    { id: "openAmount", header: t("collectionsAnalysis.openBalance"), cellRenderer: ({ row }) => money(row.openAmount, row.currency), align: "end" },
    { id: "explanation", header: t("collectionsAnalysis.explanation"), cellRenderer: ({ row }) => i18n.language.startsWith("ar") ? row.explanation : row.explanationEn ?? row.explanation }
  ], [i18n.language, t]);
  if (!legalEntityId) return <Alert variant="warning" title={t("collectionsAnalysis.noScopeTitle")}>{t("collectionsAnalysis.noScopeDescription")}</Alert>;
  const canStart = permissions?.hasPermission("analysis.run.create") ?? true;
  const canReview = permissions?.hasPermission("analysis.recommendation.review") ?? true;
  return <ListPage title={t("collectionsAnalysis.title")} subtitle={t("collectionsAnalysis.subtitle")} primaryAction={canStart ? { label: t("collectionsAnalysis.start"), onPress: run, isLoading: start.isPending } : undefined}>
    <Surface title={t("collectionsAnalysis.scopeTitle")} description={t("collectionsAnalysis.scopeDescription")}>
      <div style={{ display: "flex", flexWrap: "wrap", alignItems: "end", gap: "1rem" }}>
        <label style={{ display: "grid", gap: "0.35rem", color: "var(--color-content-primary)", fontWeight: 600 }}>{t("collectionsAnalysis.dueBefore")}<input aria-label={t("collectionsAnalysis.dueBefore")} type="date" value={dueBefore} onChange={(event) => setParams(current => { current.set("dueBefore", event.target.value); return current; })} style={{ minHeight: "2.5rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", paddingInline: "0.75rem" }} /></label>
        <span style={{ color: "var(--color-content-muted)", maxWidth: "36rem", fontSize: "0.875rem" }}>{t("collectionsAnalysis.currentDataNotice")}</span>
      </div>
    </Surface>
    {start.isError && <Alert variant="danger" title={t("collectionsAnalysis.runErrorTitle")}>{t("collectionsAnalysis.runError")}</Alert>}
    {selectedRunId && status.isLoading && <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingResult")} />}
    {selectedRunId && status.data && (status.data.status === "Queued" || status.data.status === "Running") && <Alert variant="info" title={t("collectionsAnalysis.inProgressTitle")}>{t("collectionsAnalysis.inProgress")}</Alert>}
    {selectedRunId && status.data?.status === "Failed" && <ErrorState title={t("collectionsAnalysis.failedTitle")} message={t("collectionsAnalysis.failedDescription")} onRetry={() => void status.refetch()} />}
    {result.isError && <ErrorState title={t("collectionsAnalysis.resultErrorTitle")} onRetry={() => void result.refetch()} />}
    {result.data && <>
      {result.data.warnings.length > 0 && <Alert variant="warning" title={t("collectionsAnalysis.warningsTitle")}>{result.data.warnings.map((warning) => <div key={warning}>{t(`collectionsAnalysis.warnings.${warning}`, { defaultValue: t("collectionsAnalysis.unknownWarning") })}</div>)}</Alert>}
      <Surface title={t("collectionsAnalysis.metricsTitle")}><small style={{ display: "flex", gap: "0.35rem", alignItems: "center", marginBottom: "1rem", color: "var(--color-content-muted)" }}><span>{t("collectionsAnalysis.publishedAt")}</span><DateTimeDisplay value={result.data.publishedAt} type="datetime" /></small><small style={{ display: "block", marginBottom: "1rem", color: "var(--color-content-muted)" }}>{t("collectionsAnalysis.signedPositionNotice")}</small><div style={{ display: "flex", gap: "1rem", flexWrap: "wrap" }}>{result.data.metrics.map((metric) => <div key={`${metric.code}-${metric.currency}`} style={{ minWidth: "13rem", padding: "1rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "#fff" }}><div style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t(`collectionsAnalysis.metricLabels.${metric.code}`, { defaultValue: metric.labelAr })}</div><div style={{ marginTop: "0.5rem", fontWeight: 700 }}>{money(metric.amount, metric.currency)}</div></div>)}</div></Surface>
      <Surface title={t("collectionsAnalysis.partiesTitle")}><DataGrid columns={partyColumns} staticRows={result.data.partySummaries} emptyMessage={t("collectionsAnalysis.noRows")} /></Surface>
      <Surface title={t("collectionsAnalysis.evidenceTitle")} description={t("collectionsAnalysis.evidenceDescription")}><DataGrid columns={evidenceColumns} staticRows={evidenceItems} loading={evidence.isLoading} emptyMessage={t("collectionsAnalysis.noEvidence")} />{evidence.data?.nextCursor && <div style={{ display: "flex", justifyContent: "center", marginTop: "1rem" }}><Button variant="secondary" isDisabled={evidence.isFetching} onPress={() => setEvidenceCursor(evidence.data?.nextCursor ?? undefined)}>{t("collectionsAnalysis.loadMoreEvidence")}</Button></div>}</Surface>
      <Surface title={t("collectionsAnalysis.recommendationsTitle")} description={t("collectionsAnalysis.advisoryNotice")}>
        {recommendations.isLoading ? <LoadingState /> : recommendations.data?.length ? <div style={{ display: "grid", gap: "0.75rem" }}>{recommendations.data.map((item: AnalysisRecommendation) => <div key={item.id} style={{ display: "flex", flexWrap: "wrap", alignItems: "center", gap: "0.75rem", padding: "0.875rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)" }}><div style={{ flex: 1, minWidth: "16rem" }}><strong>{item.partyLabel ?? t("collectionsAnalysis.scopeLabel")}</strong>{item.amount && item.currency && <div style={{ fontWeight: 700 }}>{money(item.amount, item.currency)}</div>}<div>{i18n.language.startsWith("ar") ? item.explanation : item.explanationEn ?? item.explanation}</div><small style={{ color: "var(--color-content-muted)" }}>{t("collectionsAnalysis.advisoryMetadata", { priority: t(`collectionsAnalysis.priorities.${item.priority}`), confidence: item.confidence ?? t("collectionsAnalysis.notAvailable"), status: t(`collectionsAnalysis.recommendationStatuses.${item.status}`) })}</small></div>{canReview && <><Button size="compact" variant="secondary" isDisabled={item.status !== "Open" || review.isPending} onPress={() => review.mutate({ id: item.id, decision: "Accepted", expectedVersion: item.version })}>{t("collectionsAnalysis.accept")}</Button><Button size="compact" variant="ghost" isDisabled={item.status !== "Open" || review.isPending} onPress={() => review.mutate({ id: item.id, decision: "Deferred", expectedVersion: item.version })}>{t("collectionsAnalysis.defer")}</Button><Button size="compact" variant="danger" isDisabled={item.status !== "Open" || review.isPending} onPress={() => review.mutate({ id: item.id, decision: "Rejected", expectedVersion: item.version })}>{t("collectionsAnalysis.reject")}</Button></>}</div>)}</div> : <Alert variant="success" title={t("collectionsAnalysis.noRecommendationTitle")}>{t("collectionsAnalysis.noRecommendation")}</Alert>}
      </Surface>
    </>}
    <Surface title={t("collectionsAnalysis.historyTitle")} description={t("collectionsAnalysis.historyDescription")}><DataGrid columns={runColumns} staticRows={historyItems} loading={runs.isLoading && historyItems.length === 0} emptyMessage={t("collectionsAnalysis.noHistory")} />{runs.data?.nextCursor && <div style={{ display: "flex", justifyContent: "center", marginTop: "1rem" }}><Button variant="secondary" isDisabled={runs.isFetching} onPress={() => setHistoryCursor(runs.data?.nextCursor ?? undefined)}>{t("collectionsAnalysis.loadMoreHistory")}</Button></div>}</Surface>
  </ListPage>;
}
