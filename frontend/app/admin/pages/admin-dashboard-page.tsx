import React from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router-dom";
import { DashboardPage, Surface, type KpiCardProps } from "../../../components/pages/index.ts";
import {
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, MoneyDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneAlerts,
  useControlPlaneDashboard,
  useMarkAlertReadMutation
} from "../hooks/use-control-plane-queries.ts";

export function AdminDashboardPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canReadDashboard = hasPermission("control_plane.dashboard.read");
  const canReadInquiries = hasPermission("control_plane.inquiry.read");
  const canReadCustomers = hasPermission("control_plane.customer.read");

  const dashboardQuery = useControlPlaneDashboard(operatorId, permissionFingerprint, canReadDashboard);
  const alertsQuery = useControlPlaneAlerts(operatorId, permissionFingerprint, 1, 10, true);
  const markReadMutation = useMarkAlertReadMutation(operatorId, permissionFingerprint);

  if (dashboardQuery.isLoading) {
    return <LoadingState message={t("common:states.loading")} />;
  }

  if (dashboardQuery.isError || !dashboardQuery.data) {
    return (
      <ErrorState
        title={t("dashboard.loadError")}
        message={t("errors.generic")}
        onRetry={() => void dashboardQuery.refetch()}
      />
    );
  }

  const snapshot = dashboardQuery.data;
  const kpis: readonly KpiCardProps[] = [
    { title: t("dashboard.kpis.openProspects"), value: snapshot.openProspects },
    { title: t("dashboard.kpis.newInquiries30Days"), value: snapshot.newInquiries30Days },
    { title: t("dashboard.kpis.activeTrials"), value: snapshot.activeTrials },
    { title: t("dashboard.kpis.activeSubscriptions"), value: snapshot.activeSubscriptions },
    { title: t("dashboard.kpis.blockedTenants"), value: snapshot.blockedTenants },
    { title: t("dashboard.kpis.provisioningNeedsAttention"), value: snapshot.provisioningNeedsAttention }
  ];

  const alerts = alertsQuery.data?.items ?? [];

  return (
    <div data-testid="admin-dashboard-page">
      <DashboardPage
        title={t("dashboard.title")}
        subtitle={t("dashboard.subtitle")}
        kpis={kpis}
      >
        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: "0.75rem"
          }}
        >
          <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
            {t("dashboard.asOfLabel")}: <DateTimeDisplay value={snapshot.asOf} />
          </div>

          <div style={{ display: "flex", gap: "0.75rem", flexWrap: "wrap" }}>
            {canReadInquiries ? (
              <Link to="/admin/inquiries" style={{ textDecoration: "none" }}>
                <Button variant="secondary" size="compact">
                  {t("dashboard.goToInquiries")}
                </Button>
              </Link>
            ) : null}
            {canReadCustomers ? (
              <Link to="/admin/customers" style={{ textDecoration: "none" }}>
                <Button variant="primary" size="compact">
                  {t("dashboard.goToCustomers")}
                </Button>
              </Link>
            ) : null}
          </div>
        </div>

        <Surface
          title={t("dashboard.overdueTitle")}
          description={t("dashboard.overdueSubtitle")}
        >
          {snapshot.overdueByCurrency.length === 0 ? (
            <EmptyState
              title={t("dashboard.noOverdue")}
              description={t("dashboard.overdueSubtitle")}
            />
          ) : (
            <>
              <div className="ui-responsive-financial-desktop" style={{ overflowX: "auto" }}>
                <div style={{ minWidth: "480px" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("dashboard.currencyColumn")}</TableHead>
                      <TableHead>{t("dashboard.overdueAmountColumn")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {snapshot.overdueByCurrency.map((item) => (
                      <TableRow key={item.currencyCode}>
                        <TableCell>{item.currencyCode}</TableCell>
                        <TableCell>
                          <MoneyDisplay
                            value={{
                              amount: String(item.outstandingAmount),
                              currency: item.currencyCode
                            }}
                            displayCurrencyCode
                          />
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
                </div>
              </div>
              <div className="ui-responsive-financial-mobile">
                {snapshot.overdueByCurrency.map((item) => (
                  <div
                    key={item.currencyCode}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      gap: "0.75rem",
                      padding: "0.75rem",
                      border: "1px solid var(--color-border-subtle, #e2e8f0)",
                      borderRadius: "var(--radius-md, 0.5rem)",
                      backgroundColor: "var(--color-surface-subtle, #f8fafc)"
                    }}
                  >
                    <span style={{ fontWeight: 700, fontSize: "0.875rem" }}>{item.currencyCode}</span>
                    <MoneyDisplay
                      value={{
                        amount: String(item.outstandingAmount),
                        currency: item.currencyCode
                      }}
                      displayCurrencyCode
                    />
                  </div>
                ))}
              </div>
            </>
          )}
        </Surface>

        <Surface
          title={t("dashboard.alertsSectionTitle")}
          description={t("dashboard.alertsSectionSubtitle")}
          headerActions={
            alertsQuery.data ? (
              <StatusBadge
                label={t("shell.unreadCount", { count: alertsQuery.data.unreadCount })}
                intent={alertsQuery.data.unreadCount > 0 ? "warning" : "neutral"}
              />
            ) : undefined
          }
        >
          {alertsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : alertsQuery.isError ? (
            <ErrorState
              title={t("shell.alertsTitle")}
              message={t("errors.generic")}
              onRetry={() => void alertsQuery.refetch()}
            />
          ) : alerts.length === 0 ? (
            <EmptyState
              title={t("shell.alertsEmpty")}
              description={t("dashboard.alertsSectionSubtitle")}
            />
          ) : (
            <>
              <div className="ui-responsive-financial-desktop" style={{ overflowX: "auto" }}>
                <div style={{ minWidth: "840px" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead style={{ minWidth: "240px" }}>{t("shell.alertsTitle")}</TableHead>
                      <TableHead style={{ minWidth: "140px", whiteSpace: "nowrap" }}>{t("inquiries.columns.createdAt")}</TableHead>
                      <TableHead style={{ minWidth: "180px" }}>{t("inquiries.columns.actions")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {alerts.map((alert) => (
                      <TableRow key={alert.id}>
                        <TableCell>
                          <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                            <StatusBadge
                              label={t(`enums.alertMessage.${alert.messageKey}`, {
                                defaultValue: t("enums.alertMessage.control_plane.alert.action_required")
                              })}
                              intent={alert.readAt ? "neutral" : "info"}
                            />
                          </div>
                        </TableCell>
                        <TableCell>
                          <DateTimeDisplay value={alert.createdAt} />
                        </TableCell>
                        <TableCell>
                          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                            {!alert.readAt ? (
                              <Button
                                variant="secondary"
                                size="compact"
                                isLoading={markReadMutation.isPending}
                                onClick={() => void markReadMutation.mutateAsync(alert.id)}
                              >
                                {t("shell.markAlertRead")}
                              </Button>
                            ) : null}
                            {alert.type === "NewInquiry" && canReadInquiries ? (
                              <Link to="/admin/inquiries" style={{ textDecoration: "none" }}>
                                <Button variant="secondary" size="compact">
                                  {t("shell.openRelated")}
                                </Button>
                              </Link>
                            ) : null}
                          </div>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
                </div>
              </div>
              <div className="ui-responsive-financial-mobile">
                {alerts.map((alert) => (
                  <div
                    key={alert.id}
                    style={{
                      display: "flex",
                      flexDirection: "column",
                      gap: "0.5rem",
                      padding: "0.75rem",
                      border: "1px solid var(--color-border-subtle, #e2e8f0)",
                      borderRadius: "var(--radius-md, 0.5rem)",
                      backgroundColor: "var(--color-surface-subtle, #f8fafc)"
                    }}
                  >
                    <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: "0.5rem", flexWrap: "wrap" }}>
                      <StatusBadge
                        label={t(`enums.alertMessage.${alert.messageKey}`, {
                          defaultValue: t("enums.alertMessage.control_plane.alert.action_required")
                        })}
                        intent={alert.readAt ? "neutral" : "info"}
                      />
                      <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                        <DateTimeDisplay value={alert.createdAt} />
                      </span>
                    </div>
                    <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                      {!alert.readAt ? (
                        <Button
                          variant="secondary"
                          size="compact"
                          isLoading={markReadMutation.isPending}
                          onClick={() => void markReadMutation.mutateAsync(alert.id)}
                        >
                          {t("shell.markAlertRead")}
                        </Button>
                      ) : null}
                      {alert.type === "NewInquiry" && canReadInquiries ? (
                        <Link to="/admin/inquiries" style={{ textDecoration: "none" }}>
                          <Button variant="secondary" size="compact">
                            {t("shell.openRelated")}
                          </Button>
                        </Link>
                      ) : null}
                    </div>
                  </div>
                ))}
              </div>
            </>
          )}
        </Surface>
      </DashboardPage>
    </div>
  );
}
