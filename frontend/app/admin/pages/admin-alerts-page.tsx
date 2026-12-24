import React, { useState } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import {
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  Pagination,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneAlerts,
  useMarkAlertReadMutation
} from "../hooks/use-control-plane-queries.ts";

function resolveAlertTargetPath(
  type: string,
  subjectId: string,
  hasPermission: (perm: string) => boolean
): string | null {
  if ((type === "NewInquiry" || type === "CustomerFollowUpDue") && hasPermission("control_plane.customer.read")) {
    return `/admin/customers/${subjectId}`;
  }
  if (type === "CollectionReminder" && hasPermission("control_plane.collection.read")) {
    return `/admin/collections?subscriptionId=${subjectId}`;
  }
  if ((type === "TrialExpiring" || type === "TrialExpired") && hasPermission("control_plane.trial.manage")) {
    return "/admin/trials";
  }
  if (
    (type === "SubscriptionExpiring" || type === "SubscriptionExpired") &&
    hasPermission("control_plane.subscription.read")
  ) {
    return "/admin/subscriptions";
  }
  return null;
}

export function AdminAlertsPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const alertsQuery = useControlPlaneAlerts(operatorId, permissionFingerprint, page, pageSize, true);
  const markReadMutation = useMarkAlertReadMutation(operatorId, permissionFingerprint);

  const items = alertsQuery.data?.items ?? [];
  const unreadCount = alertsQuery.data?.unreadCount ?? 0;

  return (
    <div data-testid="admin-alerts-page">
      <ListPage
        title={t("controlPlane:alertsPage.title")}
        subtitle={t("controlPlane:alertsPage.subtitle", { count: unreadCount })}
        primaryAction={{
          label: t("common:actions.refresh"),
          onClick: () => void alertsQuery.refetch(),
          variant: "secondary"
        }}
      >
        <Surface>
          {alertsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : alertsQuery.isError ? (
            <ErrorState
              title={t("controlPlane:alertsPage.title")}
              message={t("controlPlane:alertsPage.loadError")}
              onRetry={() => void alertsQuery.refetch()}
            />
          ) : items.length === 0 ? (
            <EmptyState
              title={t("controlPlane:alertsPage.emptyTitle")}
              description={t("controlPlane:alertsPage.emptyDescription")}
            />
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:alertsPage.columns.message")}</TableHead>
                    <TableHead>{t("controlPlane:alertsPage.columns.status")}</TableHead>
                    <TableHead>{t("controlPlane:alertsPage.columns.createdAt")}</TableHead>
                    <TableHead>{t("controlPlane:alertsPage.columns.actions")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map((alert) => {
                    const targetPath = resolveAlertTargetPath(
                      alert.type,
                      alert.subjectId,
                      hasPermission
                    );
                    const isRead = Boolean(alert.readAt);
                    return (
                      <TableRow key={alert.id}>
                        <TableCell>
                          <span style={{ fontWeight: isRead ? 400 : 600 }}>
                            {t(`controlPlane:enums.alertMessage.${alert.messageKey}`, {
                              defaultValue: t("controlPlane:enums.alertMessage.control_plane.alert.action_required")
                            })}
                          </span>
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={
                              isRead
                                ? t("controlPlane:alertsPage.statusRead")
                                : t("controlPlane:alertsPage.statusUnread")
                            }
                            intent={isRead ? "neutral" : "warning"}
                          />
                        </TableCell>
                        <TableCell>
                          <DateTimeDisplay value={alert.createdAt} />
                        </TableCell>
                        <TableCell>
                          <div style={{ display: "flex", gap: "0.45rem", flexWrap: "wrap" }}>
                            {targetPath ? (
                              <Link
                                to={targetPath}
                                style={{
                                  color: "var(--color-brand-primary, #102a43)",
                                  fontWeight: 600,
                                  fontSize: "0.85rem",
                                  alignSelf: "center"
                                }}
                              >
                                {t("controlPlane:alertsPage.openRecord")}
                              </Link>
                            ) : null}
                            {!isRead ? (
                              <Button
                                variant="secondary"
                                size="compact"
                                data-testid={`mark-alert-read-${alert.id}`}
                                disabled={markReadMutation.isPending}
                                onClick={() => void markReadMutation.mutateAsync(alert.id)}
                              >
                                {t("controlPlane:alertsPage.markRead")}
                              </Button>
                            ) : null}
                          </div>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
              <div style={{ marginTop: "1rem" }}>
                <Pagination
                  page={page}
                  pageSize={pageSize}
                  totalItems={(page - 1) * pageSize + items.length + (items.length === pageSize ? 1 : 0)}
                  onPageChange={setPage}
                  onPageSizeChange={(nextSize) => {
                    setPageSize(nextSize);
                    setPage(1);
                  }}
                />
              </div>
            </div>
          )}
        </Surface>
      </ListPage>
    </div>
  );
}
