import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { StatCard } from "../../../components/pages/property-grid.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import {
  useKnownIssues,
  useSlaAtRisk,
  useSupportCases,
  useSupportQueues,
  useSupportReportSummary
} from "../hooks/use-support-queries.ts";
import { CreateSupportCaseDialog } from "../features/create-support-case-dialog.tsx";
import {
  buildSupportHelp,
  caseStatusIntent,
  formatShortDateTime,
  priorityIntent,
  translateChannel,
  translateKnownIssueStatus,
  translatePriority,
  translateStatus
} from "../utils.ts";

export function SupportOverviewPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();
  const { canCreate, canRead, canReadAnalytics, canReadReports } = useSupportAccess();
  const [isCreateOpen, setIsCreateOpen] = useState(false);

  const casesQuery = useSupportCases(undefined, 1, 10, canRead);
  const queuesQuery = useSupportQueues(canRead);
  const atRiskQuery = useSlaAtRisk(canReadAnalytics);
  const knownIssuesQuery = useKnownIssues(canRead);
  const reportsQuery = useSupportReportSummary(undefined, canReadReports);

  const cases = casesQuery.data?.items ?? [];
  const queues = queuesQuery.data ?? [];
  const atRisk = atRiskQuery.data ?? [];
  const knownIssues = knownIssuesQuery.data ?? [];

  const openCount =
    reportsQuery.data?.metrics.find((m) => m.code === "openBacklog")?.value ??
    cases.filter((c) => c.status === "New" || c.status === "Open").length;
  const csatAvg = reportsQuery.data?.metrics.find((m) => m.code === "csatAverage")?.value;

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-overview-page">
      <PageHeader
        title={t("tabs.overview")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "overview")}
        primaryAction={
          canCreate
            ? {
                label: t("actions.newCase"),
                onClick: () => setIsCreateOpen(true)
              }
            : undefined
        }
        secondaryActions={
          <Button variant="secondary" onPress={() => navigate("/support/inbox")}>
            {t("tabs.inbox")}
          </Button>
        }
      />

      <div
        style={{
          display: "grid",
          gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
          gap: "1rem"
        }}
      >
        <StatCard
          label={t("overview.kpiOpenBacklog")}
          value={<BidiText>{String(openCount)}</BidiText>}
          intent="info"
        />
        <StatCard
          label={t("overview.kpiAtRisk")}
          value={<BidiText>{String(atRisk.length)}</BidiText>}
          intent={atRisk.length > 0 ? "danger" : "success"}
        />
        <StatCard
          label={t("overview.kpiCsat")}
          value={<BidiText>{csatAvg !== undefined && csatAvg > 0 ? `${csatAvg.toFixed(1)} / 5` : "—"}</BidiText>}
          intent="success"
        />
      </div>

      <div
        style={{
          display: "grid",
          gridTemplateColumns: "repeat(auto-fit, minmax(320px, 1fr))",
          gap: "1.25rem"
        }}
      >
        <Surface
          title={t("tabs.inbox")}
          headerActions={
            <Button variant="ghost" size="small" onPress={() => navigate("/support/inbox")}>
              {t("perspectives.all")}
            </Button>
          }
        >
          {casesQuery.isLoading ? (
            <LoadingState message={t("labels.loading")} />
          ) : casesQuery.isError ? (
            <ErrorState title={t("labels.errorGeneric")} onRetry={() => void casesQuery.refetch()} />
          ) : cases.length === 0 ? (
            <EmptyState
              title={t("labels.noData")}
              action={
                canCreate ? (
                  <Button variant="primary" onPress={() => setIsCreateOpen(true)}>
                    {t("actions.newCase")}
                  </Button>
                ) : undefined
              }
            />
          ) : (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              {cases.slice(0, 5).map((item) => (
                <div
                  key={item.id}
                  onClick={() => navigate(`/support/cases/${item.id}`)}
                  style={{
                    display: "flex",
                    justifyContent: "space-between",
                    alignItems: "center",
                    gap: "0.75rem",
                    padding: "0.75rem",
                    border: "1px solid var(--color-border-subtle, #e2e8f0)",
                    borderRadius: "var(--radius-md, 8px)",
                    cursor: "pointer"
                  }}
                >
                  <div style={{ minWidth: 0 }}>
                    <div style={{ fontWeight: 700, color: "var(--color-text-primary, #0f172a)" }}>
                      <BidiText>{item.number}</BidiText> — {item.subject}
                    </div>
                    <div style={{ fontSize: "0.8125rem", color: "var(--color-text-muted, #64748b)" }}>
                      {translateChannel(t, item.channel)} ·{" "}
                      <BidiText>{formatShortDateTime(item.updatedAt, i18n.language)}</BidiText>
                    </div>
                  </div>
                  <div style={{ display: "flex", gap: "0.4rem", flexShrink: 0 }}>
                    <StatusBadge
                      intent={priorityIntent(item.priority)}
                      label={translatePriority(t, item.priority)}
                      size="small"
                    />
                    <StatusBadge
                      intent={caseStatusIntent(item.status)}
                      label={translateStatus(t, item.status)}
                      size="small"
                    />
                  </div>
                </div>
              ))}
            </div>
          )}
        </Surface>

        <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}>
          <Surface
            title={t("overview.overloadedQueues")}
            headerActions={
              <Button variant="ghost" size="small" onPress={() => navigate("/support/queues")}>
                {t("tabs.queues")}
              </Button>
            }
          >
            {queues.length === 0 ? (
              <EmptyState title={t("labels.noData")} />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                {queues.map((q) => (
                  <div
                    key={q.id}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      padding: "0.5rem 0.75rem",
                      border: "1px solid var(--color-border-subtle, #e2e8f0)",
                      borderRadius: "var(--radius-md, 8px)"
                    }}
                  >
                    <span style={{ fontWeight: 600 }}>{q.name}</span>
                    <StatusBadge
                      intent={q.openWorkCount > 5 ? "warning" : "info"}
                      label={
                        <span>
                          <BidiText>{String(q.openWorkCount)}</BidiText> {t("overview.openCasesCount")}
                        </span>
                      }
                    />
                  </div>
                ))}
              </div>
            )}
          </Surface>

          <Surface
            title={t("overview.recurringIssues")}
            headerActions={
              <Button variant="ghost" size="small" onPress={() => navigate("/support/knowledge")}>
                {t("tabs.knowledge")}
              </Button>
            }
          >
            {knownIssues.length === 0 ? (
              <EmptyState title={t("labels.noData")} />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                {knownIssues.slice(0, 4).map((ki) => (
                  <div
                    key={ki.id}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      gap: "0.5rem",
                      padding: "0.5rem 0.75rem",
                      border: "1px solid var(--color-border-subtle, #e2e8f0)",
                      borderRadius: "var(--radius-md, 8px)"
                    }}
                  >
                    <div>
                      <div style={{ fontWeight: 600 }}>
                        <BidiText>{ki.code}</BidiText> — {ki.title}
                      </div>
                      {ki.workaround && (
                        <div style={{ fontSize: "0.8125rem", color: "var(--color-text-muted, #64748b)" }}>
                          {ki.workaround}
                        </div>
                      )}
                    </div>
                    <StatusBadge
                      intent={ki.status === "Resolved" ? "success" : "warning"}
                      label={translateKnownIssueStatus(t, ki.status)}
                      size="small"
                    />
                  </div>
                ))}
              </div>
            )}
          </Surface>
        </div>
      </div>

      <CreateSupportCaseDialog
        isOpen={isCreateOpen}
        onClose={() => setIsCreateOpen(false)}
        onCreated={(id) => navigate(`/support/cases/${id}`)}
      />
    </div>
  );
}
