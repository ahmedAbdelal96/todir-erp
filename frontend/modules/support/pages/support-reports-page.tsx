import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/table.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { useSupportReportSummary } from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import { buildSupportHelp, caseStatusIntent, formatReportMetric, formatReportPeriod, formatShortDateTime, translateChannel, translateReportDefinition, translateReportMetric, translateStatus } from "../utils.ts";
import type { SupportReportDrillThroughView } from "../types.ts";

export function SupportReportsPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();

  const defaults = useMemo(() => {
    const toDate = new Date();
    const fromDate = new Date(toDate);
    fromDate.setDate(fromDate.getDate() - 30);
    return { from: fromDate.toISOString().slice(0, 10), to: toDate.toISOString().slice(0, 10) };
  }, []);
  const [from, setFrom] = useState(defaults.from);
  const [to, setTo] = useState(defaults.to);
  const reportParams = { from: `${from}T00:00:00.000Z`, to: `${to}T23:59:59.999Z` };
  const summaryQuery = useSupportReportSummary(reportParams);
  const [drill, setDrill] = useState<SupportReportDrillThroughView | null>(null);
  const [drillLoading, setDrillLoading] = useState(false);

  const handleDrill = async (metricCode: string) => {
    setDrillLoading(true);
    try {
      const res = await supportApi.getReportDrillThrough(metricCode, { ...reportParams, page: 1, pageSize: 25 });
      setDrill(res);
    } finally {
      setDrillLoading(false);
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-reports-page">
      <PageHeader
        title={t("tabs.reports")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "reports")}
        secondaryActions={
          <Button variant="secondary" onPress={() => void summaryQuery.refetch()}>
            {t("actions.refresh")}
          </Button>
        }
      />

      <Surface title={t("tabs.reports")}>
        <div style={{ display: "flex", flexWrap: "wrap", gap: "0.75rem", alignItems: "end", marginBottom: "1rem" }}>
          <label style={{ display: "flex", flexDirection: "column", gap: "0.35rem", fontWeight: 700 }}>{t("labels.dateFrom")}<input type="date" value={from} onChange={(event) => setFrom(event.target.value)} /></label>
          <label style={{ display: "flex", flexDirection: "column", gap: "0.35rem", fontWeight: 700 }}>{t("labels.dateTo")}<input type="date" value={to} onChange={(event) => setTo(event.target.value)} /></label>
        </div>
        {summaryQuery.data && (
          <div style={{ marginBottom: "1rem", padding: "0.75rem 1rem", background: "#f8fafc", border: "1px solid #cbd5e1", borderRadius: "8px" }}>
            <strong>{t("reports.scope")}:</strong> <BidiText>{formatReportPeriod(summaryQuery.data.from, summaryQuery.data.to, i18n.language)}</BidiText>
            <span style={{ marginInlineStart: "1rem", color: "#486581" }}>{t("reports.freshness")}</span>
          </div>
        )}
        {summaryQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : summaryQuery.isError || !summaryQuery.data ? (
          <ErrorState title={t("labels.errorGeneric")} onRetry={() => void summaryQuery.refetch()} />
        ) : (
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(240px, 1fr))", gap: "0.75rem" }}>
            {summaryQuery.data.metrics.map((m) => (
              <div
                key={m.code}
                data-testid={`support-report-metric-${m.code}`}
                onClick={() => void handleDrill(m.code)}
                style={{
                  padding: "0.85rem 1rem",
                  border: "1px solid var(--color-border-default, #cbd5e1)",
                  borderRadius: "var(--radius-md, 8px)",
                  cursor: "pointer",
                  backgroundColor: "#ffffff"
                }}
              >
                <div style={{ fontSize: "0.75rem", fontWeight: 700, color: "var(--color-text-muted, #64748b)" }}>
                  {translateReportMetric(t, m.code)}
                </div>
                <div style={{ fontSize: "1.35rem", fontWeight: 800, color: "#102a43", margin: "0.25rem 0" }}>
                  <BidiText>{formatReportMetric(t, m.value, m.unit, m.count)}</BidiText>
                </div>
                <div style={{ fontSize: "0.75rem", color: "var(--color-text-secondary, #334155)" }}>
                  <span>{t("reports.metricDefinition")}: {translateReportDefinition(t, m.code)}</span>
                </div>
              </div>
            ))}
          </div>
        )}
      </Surface>

      {drillLoading && <LoadingState message={t("labels.loading")} />}

      {drill && (
        <Surface title={translateReportMetric(t, drill.metricCode)}>
          {drill.items.length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <Table aria-label={drill.metricCode}>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("labels.caseNumber")}</TableHead>
                  <TableHead>{t("labels.subject")}</TableHead>
                  <TableHead>{t("labels.channel")}</TableHead>
                  <TableHead>{t("labels.status")}</TableHead>
                  <TableHead>{t("tabs.sla")}</TableHead>
                  <TableHead>{t("labels.createdAt")}</TableHead>
                  <TableHead>{t("actions.openCase")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {drill.items.map((item) => (
                  <TableRow key={item.id}>
                    <TableCell><BidiText>{item.number}</BidiText></TableCell>
                    <TableCell>{item.subject}</TableCell>
                    <TableCell>{translateChannel(t, item.channel)}</TableCell>
                    <TableCell>
                      <StatusBadge size="small" intent={caseStatusIntent(item.status)} label={translateStatus(t, item.status)} />
                    </TableCell>
                    <TableCell><BidiText>{item.slaStatus}</BidiText></TableCell>
                    <TableCell><BidiText>{formatShortDateTime(item.createdAt, i18n.language)}</BidiText></TableCell>
                    <TableCell>
                      <Button size="small" variant="primary" onPress={() => navigate(`/support/cases/${item.id}`)}>
                        {t("actions.openCase")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </Surface>
      )}
    </div>
  );
}
