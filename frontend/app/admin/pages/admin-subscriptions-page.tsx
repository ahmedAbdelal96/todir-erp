import React, { useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  LoadingState,
  Pagination,
  Select,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  TextField
} from "../../../components/primitives/index.ts";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { DateTimeDisplay, MoneyDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneCustomers,
  useControlPlanePlans,
  useControlPlaneSubscriptions,
  useTransitionSubscriptionMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  getControlPlaneErrorMessageKey,
  type ControlPlaneSubscription
} from "../services/control-plane-api.ts";
import {
  AmendSubscriptionDialog,
  RenewSubscriptionDialog
} from "../components/admin-commercial-dialogs.tsx";

function getSubStatusIntent(status: string): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Active":
      return "success";
    case "Scheduled":
      return "info";
    case "Suspended":
      return "warning";
    case "Expired":
    case "Ended":
      return "danger";
    default:
      return "neutral";
  }
}

export function AdminSubscriptionsPage(): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canManage = hasPermission("control_plane.subscription.manage");
  const canReadCollections = hasPermission("control_plane.collection.read");
  const canReadCustomers = hasPermission("control_plane.customer.read");
  const canReadPlans = hasPermission("control_plane.plan.read");

  const [statusFilter, setStatusFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const subscriptionsQuery = useControlPlaneSubscriptions(
    operatorId,
    permissionFingerprint,
    { status: statusFilter || undefined, page, pageSize },
    true
  );
  const plansQuery = useControlPlanePlans(operatorId, permissionFingerprint, canReadPlans);
  const customersQuery = useControlPlaneCustomers(
    operatorId,
    permissionFingerprint,
    { page: 1, pageSize: 100 },
    canReadCustomers
  );

  const transitionMutation = useTransitionSubscriptionMutation(operatorId, permissionFingerprint);

  const [actionError, setActionError] = useState<string | null>(null);
  const [renewTarget, setRenewTarget] = useState<ControlPlaneSubscription | null>(null);
  const [amendTarget, setAmendTarget] = useState<ControlPlaneSubscription | null>(null);
  const [transitionTarget, setTransitionTarget] = useState<{
    readonly subscription: ControlPlaneSubscription;
    readonly action: "suspend" | "reinstate" | "end";
  } | null>(null);
  const [transitionReason, setTransitionReason] = useState("");

  const planNameMap = useMemo(() => {
    const map = new Map<string, string>();
    for (const plan of plansQuery.data ?? []) {
      map.set(plan.id, i18n.language === "ar" ? plan.nameAr || plan.name : plan.name);
    }
    return map;
  }, [i18n.language, plansQuery.data]);

  const customerNameMap = useMemo(() => {
    const map = new Map<string, string>();
    for (const c of customersQuery.data?.items ?? []) {
      map.set(c.id, c.companyName ? `${c.contactName} — ${c.companyName}` : c.contactName);
    }
    return map;
  }, [customersQuery.data]);

  const handleTransitionSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!transitionTarget) return;
    setActionError(null);
    try {
      await transitionMutation.mutateAsync({
        subscriptionId: transitionTarget.subscription.id,
        action: transitionTarget.action,
        request: {
          expectedVersion: transitionTarget.subscription.version,
          reason: transitionReason.trim()
        }
      });
      setTransitionTarget(null);
      setTransitionReason("");
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const subscriptions = subscriptionsQuery.data ?? [];
  const hasMore = subscriptions.length === pageSize;

  return (
    <div data-testid="admin-subscriptions-page">
      <ListPage
        title={t("controlPlane:subscriptions.title")}
        subtitle={t("controlPlane:subscriptions.subtitle")}
      >
        {actionError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {actionError}
          </Alert>
        ) : null}

        <Surface>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem", flexWrap: "wrap", marginBottom: "1rem" }}>
            <div style={{ minWidth: "200px" }}>
              <Select
                label={t("controlPlane:subscriptions.columns.status")}
                selectedKey={statusFilter}
                onSelectionChange={(key) => {
                  setStatusFilter(String(key));
                  setPage(1);
                }}
                options={[
                  { id: "", label: t("controlPlane:subscriptions.allStatuses") },
                  { id: "Scheduled", label: t("controlPlane:enums.termStatus.Scheduled") },
                  { id: "Active", label: t("controlPlane:enums.termStatus.Active") },
                  { id: "Suspended", label: t("controlPlane:enums.termStatus.Suspended") },
                  { id: "Expired", label: t("controlPlane:enums.termStatus.Expired") },
                  { id: "Ended", label: t("controlPlane:enums.termStatus.Ended") }
                ]}
              />
            </div>
          </div>

          {subscriptionsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : subscriptionsQuery.isError ? (
            <ErrorState
              title={t("controlPlane:subscriptions.title")}
              message={t("controlPlane:subscriptions.loadError")}
              onRetry={() => void subscriptionsQuery.refetch()}
            />
          ) : subscriptions.length === 0 ? (
            <EmptyState
              title={t("controlPlane:subscriptions.emptyTitle")}
              description={t("controlPlane:subscriptions.emptyDescription")}
            />
          ) : (
            <>
              <div style={{ overflowX: "auto" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("controlPlane:subscriptions.columns.customer")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.plan")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.period")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.amount")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.nextRenewal")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.status")}</TableHead>
                      <TableHead>{t("controlPlane:subscriptions.columns.actions")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {subscriptions.map((sub) => {
                      const planLabel = t("controlPlane:plans.planWithVersion", {
                        name: planNameMap.get(sub.planId) ?? t("controlPlane:nav.plans"),
                        version: sub.planVersion
                      });
                      const customerLabel = customerNameMap.get(sub.customerId) ?? t("controlPlane:nav.customerProfile");
                      return (
                        <TableRow key={sub.id}>
                          <TableCell>
                            <Link
                              to={`/admin/customers/${sub.customerId}`}
                              style={{ color: "var(--color-brand-primary, #102a43)", fontWeight: 600 }}
                            >
                              {customerLabel}
                            </Link>
                          </TableCell>
                          <TableCell>{planLabel}</TableCell>
                          <TableCell>
                            <DateTimeDisplay value={sub.startsAt} /> — <DateTimeDisplay value={sub.validUntil} />
                          </TableCell>
                          <TableCell>
                            <MoneyDisplay
                              value={{
                                amount: String(sub.agreedAmount),
                                currency: sub.currencyCode
                              }}
                              displayCurrencyCode
                            />
                          </TableCell>
                          <TableCell>
                            {sub.nextRenewalStartsAt && sub.nextRenewalValidUntil ? (
                              <>
                                <DateTimeDisplay value={sub.nextRenewalStartsAt} /> —{" "}
                                <DateTimeDisplay value={sub.nextRenewalValidUntil} />
                              </>
                            ) : (
                              "—"
                            )}
                          </TableCell>
                          <TableCell>
                            <StatusBadge
                              label={t(`controlPlane:enums.termStatus.${sub.status}`, {
                                defaultValue: sub.status
                              })}
                              intent={getSubStatusIntent(sub.status)}
                            />
                          </TableCell>
                          <TableCell>
                            <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                              {canManage && (sub.status === "Active" || sub.status === "Expired") ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  onClick={() => setRenewTarget(sub)}
                                >
                                  {t("controlPlane:subscriptions.actions.renew")}
                                </Button>
                              ) : null}
                              {canManage && (sub.status === "Active" || sub.status === "Scheduled") ? (
                                <>
                                  <Button
                                    variant="secondary"
                                    size="compact"
                                    onClick={() => setAmendTarget(sub)}
                                  >
                                    {t("controlPlane:subscriptions.actions.amend")}
                                  </Button>
                                  <Button
                                    variant="secondary"
                                    size="compact"
                                    onClick={() => {
                                      setTransitionTarget({ subscription: sub, action: "suspend" });
                                      setTransitionReason("");
                                    }}
                                  >
                                    {t("controlPlane:subscriptions.actions.suspend")}
                                  </Button>
                                </>
                              ) : null}
                              {canManage && sub.status === "Suspended" ? (
                                <Button
                                  variant="primary"
                                  size="compact"
                                  onClick={() => {
                                    setTransitionTarget({ subscription: sub, action: "reinstate" });
                                    setTransitionReason("");
                                  }}
                                >
                                  {t("controlPlane:subscriptions.actions.reinstate")}
                                </Button>
                              ) : null}
                              {canManage && (sub.status === "Active" || sub.status === "Scheduled" || sub.status === "Suspended") ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  onClick={() => {
                                    setTransitionTarget({ subscription: sub, action: "end" });
                                    setTransitionReason("");
                                  }}
                                >
                                  {t("controlPlane:subscriptions.actions.end")}
                                </Button>
                              ) : null}
                              {canReadCollections ? (
                                <Link
                                  to={`/admin/collections?subscriptionId=${sub.id}`}
                                  style={{ textDecoration: "none" }}
                                >
                                  <Button variant="secondary" size="compact">
                                    {t("controlPlane:subscriptions.actions.collections")}
                                  </Button>
                                </Link>
                              ) : null}
                            </div>
                          </TableCell>
                        </TableRow>
                      );
                    })}
                  </TableBody>
                </Table>
              </div>

              <div style={{ marginTop: "1rem" }}>
                <Pagination
                  page={page}
                  pageSize={pageSize}
                  totalPages={hasMore ? page + 1 : page}
                  onPageChange={setPage}
                  onPageSizeChange={(next) => {
                    setPageSize(next);
                    setPage(1);
                  }}
                />
              </div>
            </>
          )}
        </Surface>
      </ListPage>

      <RenewSubscriptionDialog subscription={renewTarget} onClose={() => setRenewTarget(null)} />
      <AmendSubscriptionDialog subscription={amendTarget} onClose={() => setAmendTarget(null)} />

      <Dialog
        isOpen={Boolean(transitionTarget)}
        onOpenChange={(o) => !o && setTransitionTarget(null)}
        title={
          transitionTarget?.action === "suspend"
            ? t("controlPlane:subscriptions.transitionModal.suspendTitle")
            : transitionTarget?.action === "reinstate"
              ? t("controlPlane:subscriptions.transitionModal.reinstateTitle")
              : t("controlPlane:subscriptions.transitionModal.endTitle")
        }
        size="small"
      >
        <form onSubmit={(e) => void handleTransitionSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <TextField
            id="cp-sub-transition-reason"
            label={t("controlPlane:subscriptions.transitionModal.reason")}
            value={transitionReason}
            onChange={setTransitionReason}
            isRequired
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setTransitionTarget(null)}>
              {t("common:actions.cancel")}
            </Button>
            <Button
              type="submit"
              variant={transitionTarget?.action === "end" ? "danger" : "primary"}
              isLoading={transitionMutation.isPending}
            >
              {t("controlPlane:subscriptions.transitionModal.submit")}
            </Button>
          </div>
        </form>
      </Dialog>
    </div>
  );
}
