import React, { useMemo } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { Alert, Button, ErrorState, LoadingState } from "../../../components/primitives/index.ts";
import { DataGrid, type DataGridColumn } from "../../../components/grid/index.ts";
import { MoneyDisplay } from "../../../components/fields/index.ts";
import { useSubledgerScope } from "../hooks/subledger-queries.ts";
import { useCollectionsAnalysisRecommendations, useCollectionsAnalysisResult, useCollectionsAnalysisRuns, useCollectionsAnalysisStatus, useReviewCollectionsRecommendation, useStartCollectionsAnalysis } from "../hooks/collections-analysis-queries.ts";
import type { AnalysisPartySummary, AnalysisRecommendation, AnalysisRun } from "../services/collections-analysis-api.ts";

const money = (amount: string | number, currency: string) => <MoneyDisplay value={{ amount: String(amount), currency }} displayCurrencyCode />;

export function CollectionsAnalysisPage(): React.JSX.Element {
  const { t } = useTranslation("subledger"); const { legalEntityId } = useSubledgerScope(); const [params, setParams] = useSearchParams();
  const selectedRunId = params.get("runId") ?? undefined; const dueBefore = params.get("dueBefore") ?? new Date().toISOString().slice(0, 10);
  const runs = useCollectionsAnalysisRuns(legalEntityId); const status = useCollectionsAnalysisStatus(selectedRunId); const result = useCollectionsAnalysisResult(status.data?.status === "Completed" ? selectedRunId : undefined); const recommendations = useCollectionsAnalysisRecommendations(selectedRunId);
  const start = useStartCollectionsAnalysis(legalEntityId); const review = useReviewCollectionsRecommendation(selectedRunId);
  const run = () => { if (!legalEntityId) return; start.mutate({ dueBefore, pageSize: 200 }, { onSuccess: (created) => setParams(current => { current.set("runId", created.runId); return current; }) }); };
  const partyColumns = useMemo<readonly DataGridColumn<AnalysisPartySummary>[]>(() => [
    { id: "label", header: t("collectionsAnalysis.customer"), width: 170 },
    { id: "openAmount", header: t("collectionsAnalysis.openBalance"), cellRenderer: ({ row }) => money(row.openAmount, row.currency), align: "end" },
    { id: "overdueAmount", header: t("collectionsAnalysis.overdueBalance"), cellRenderer: ({ row }) => money(row.overdueAmount, row.currency), align: "end" },
    { id: "openItemCount", header: t("collectionsAnalysis.openItems"), align: "end" },
    { id: "partialItemCount", header: t("collectionsAnalysis.partialItems"), align: "end" }
  ], [t]);
  const runColumns = useMemo<readonly DataGridColumn<AnalysisRun>[]>(() => [
    { id: "requestedAt", header: t("collectionsAnalysis.requestedAt"), width: 210 },
    { id: "status", header: t("collectionsAnalysis.status"), width: 140, cellRenderer: ({ value }) => <span>{String(value) === "Queued" ? t("collectionsAnalysis.statuses.Queued") : String(value) === "Running" ? t("collectionsAnalysis.statuses.Running") : String(value) === "Completed" ? t("collectionsAnalysis.statuses.Completed") : String(value) === "Failed" ? t("collectionsAnalysis.statuses.Failed") : t("collectionsAnalysis.statuses.Cancelled")}</span> },
    { id: "id", header: t("collectionsAnalysis.openResult"), cellRenderer: ({ row }) => <Button size="compact" variant="secondary" onPress={() => setParams(current => { current.set("runId", row.id); return current; })}>{t("collectionsAnalysis.view")}</Button> }
  ], [setParams, t]);
  if (!legalEntityId) return <Alert variant="warning" title={t("collectionsAnalysis.noScopeTitle")}>{t("collectionsAnalysis.noScopeDescription")}</Alert>;
  return <ListPage title={t("collectionsAnalysis.title")} subtitle={t("collectionsAnalysis.subtitle")} primaryAction={{ label: t("collectionsAnalysis.start"), onPress: run, isLoading: start.isPending }}>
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
      {result.data.warnings.length > 0 && <Alert variant="warning" title={t("collectionsAnalysis.warningsTitle")}>{result.data.warnings.map((warning) => <div key={warning}>{t(`collectionsAnalysis.warnings.${warning}`, warning)}</div>)}</Alert>}
      <Surface title={t("collectionsAnalysis.metricsTitle")} description={t("collectionsAnalysis.sourceWatermark", { value: result.data.sourceWatermark })}><div style={{ display: "flex", gap: "1rem", flexWrap: "wrap" }}>{result.data.metrics.map((metric) => <div key={`${metric.code}-${metric.currency}`} style={{ minWidth: "13rem", padding: "1rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "#fff" }}><div style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{metric.labelAr}</div><div style={{ marginTop: "0.5rem", fontWeight: 700 }}>{money(metric.amount, metric.currency)}</div></div>)}</div></Surface>
      <Surface title={t("collectionsAnalysis.partiesTitle")}><DataGrid columns={partyColumns} staticRows={result.data.partySummaries} emptyMessage={t("collectionsAnalysis.noRows")} /></Surface>
      <Surface title={t("collectionsAnalysis.recommendationsTitle")} description={t("collectionsAnalysis.advisoryNotice")}>
        {recommendations.isLoading ? <LoadingState /> : recommendations.data?.length ? <div style={{ display: "grid", gap: "0.75rem" }}>{recommendations.data.map((item: AnalysisRecommendation) => <div key={item.id} style={{ display: "flex", flexWrap: "wrap", alignItems: "center", gap: "0.75rem", padding: "0.875rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)" }}><div style={{ flex: 1, minWidth: "16rem" }}><strong>{item.partyLabel ?? t("collectionsAnalysis.scopeLabel")}</strong><div>{item.explanation}</div></div><Button size="compact" variant="secondary" isDisabled={item.status !== "Open" || review.isPending} onPress={() => review.mutate({ id: item.id, decision: "Accepted", expectedVersion: item.version })}>{t("collectionsAnalysis.accept")}</Button><Button size="compact" variant="ghost" isDisabled={item.status !== "Open" || review.isPending} onPress={() => review.mutate({ id: item.id, decision: "Deferred", expectedVersion: item.version })}>{t("collectionsAnalysis.defer")}</Button></div>)}</div> : <Alert variant="success" title={t("collectionsAnalysis.noRecommendationTitle")}>{t("collectionsAnalysis.noRecommendation")}</Alert>}
      </Surface>
    </>}
    <Surface title={t("collectionsAnalysis.historyTitle")} description={t("collectionsAnalysis.historyDescription")}><DataGrid columns={runColumns} staticRows={runs.data?.items ?? []} loading={runs.isLoading} emptyMessage={t("collectionsAnalysis.noHistory")} /></Surface>
  </ListPage>;
}
