import React from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  EmptyState,
  ErrorState,
  LoadingState
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import { useControlPlaneExpiryJobStatus } from "../hooks/use-control-plane-queries.ts";

function getJobStatusIntent(
  status: string
): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Succeeded":
    case "Completed":
    case "Idle":
      return "success";
    case "Running":
      return "info";
    case "Failed":
      return "danger";
    default:
      return "neutral";
  }
}

export function AdminOperationsPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const jobQuery = useControlPlaneExpiryJobStatus(operatorId, permissionFingerprint, true);

  return (
    <div data-testid="admin-operations-page">
      <ListPage
        title={t("controlPlane:operationsPage.title")}
        subtitle={t("controlPlane:operationsPage.subtitle")}
        primaryAction={{
          label: t("common:actions.refresh"),
          onClick: () => void jobQuery.refetch(),
          variant: "secondary"
        }}
      >
        <Surface>
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <h2 style={{ margin: 0, fontSize: "1.05rem" }}>
              {t("controlPlane:operationsPage.expiryJobTitle")}
            </h2>

            {jobQuery.isLoading ? (
              <LoadingState message={t("common:states.loading")} />
            ) : jobQuery.isError ? (
              <ErrorState
                title={t("controlPlane:operationsPage.expiryJobTitle")}
                message={t("controlPlane:operationsPage.loadError")}
                onRetry={() => void jobQuery.refetch()}
              />
            ) : !jobQuery.data ? (
              <EmptyState
                title={t("controlPlane:operationsPage.emptyTitle")}
                description={t("controlPlane:operationsPage.emptyDescription")}
              />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                <div
                  style={{
                    display: "grid",
                    gridTemplateColumns: "repeat(auto-fit, minmax(210px, 1fr))",
                    gap: "0.75rem"
                  }}
                >
                  <div style={{ padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "6px" }}>
                    <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                      {t("controlPlane:operationsPage.fields.status")}
                    </div>
                    <div style={{ marginTop: "0.3rem" }}>
                      <StatusBadge
                        label={t(`controlPlane:operationsPage.status.${jobQuery.data.status}`, {
                          defaultValue: jobQuery.data.status
                        })}
                        intent={getJobStatusIntent(jobQuery.data.status)}
                      />
                    </div>
                  </div>

                  <div style={{ padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "6px" }}>
                    <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                      {t("controlPlane:operationsPage.fields.lastStartedAt")}
                    </div>
                    <div style={{ marginTop: "0.3rem", fontWeight: 600 }}>
                      {jobQuery.data.lastStartedAt ? (
                        <DateTimeDisplay value={jobQuery.data.lastStartedAt} />
                      ) : (
                        "—"
                      )}
                    </div>
                  </div>

                  <div style={{ padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "6px" }}>
                    <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                      {t("controlPlane:operationsPage.fields.lastSucceededAt")}
                    </div>
                    <div style={{ marginTop: "0.3rem", fontWeight: 600 }}>
                      {jobQuery.data.lastSucceededAt ? (
                        <DateTimeDisplay value={jobQuery.data.lastSucceededAt} />
                      ) : (
                        "—"
                      )}
                    </div>
                  </div>

                  <div style={{ padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "6px" }}>
                    <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                      {t("controlPlane:operationsPage.fields.consecutiveFailures")}
                    </div>
                    <div style={{ marginTop: "0.3rem", fontWeight: 600 }}>
                      {jobQuery.data.consecutiveFailures}
                    </div>
                  </div>
                </div>

                {jobQuery.data.lastFailureCode ? (
                  <Alert variant="warning" title={t("controlPlane:operationsPage.fields.lastFailure")}>
                    <BidiText>{jobQuery.data.lastFailureCode}</BidiText>
                  </Alert>
                ) : null}
              </div>
            )}

            <div style={{ display: "flex", gap: "1rem", flexWrap: "wrap", paddingTop: "0.5rem" }}>
              <Link to="/admin/alerts" style={{ fontWeight: 600, color: "var(--color-brand-primary, #102a43)" }}>
                {t("controlPlane:operationsPage.openAlertsLink")}
              </Link>
              {hasPermission("control_plane.collection.read") ? (
                <Link to="/admin/collections" style={{ fontWeight: 600, color: "var(--color-brand-primary, #102a43)" }}>
                  {t("controlPlane:operationsPage.openCollectionsPolicyLink")}
                </Link>
              ) : null}
            </div>
          </div>
        </Surface>
      </ListPage>
    </div>
  );
}
