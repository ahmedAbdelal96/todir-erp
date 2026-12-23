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
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneCustomers,
  useControlPlanePlans,
  useControlPlaneTrials,
  useControlPlaneTrialSettings,
  useEndTrialMutation,
  useExtendTrialMutation,
  useUpdateTrialSettingsMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  getControlPlaneErrorMessageKey,
  type ControlPlaneTrial
} from "../services/control-plane-api.ts";
import { ConvertTrialDialog } from "../components/admin-commercial-dialogs.tsx";

function getTermStatusIntent(status: string): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Active":
      return "success";
    case "Scheduled":
    case "Converted":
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

export function AdminTrialsPage(): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canConvert = hasPermission("control_plane.subscription.manage");
  const canReadCustomers = hasPermission("control_plane.customer.read");
  const canReadPlans = hasPermission("control_plane.plan.read");

  const [statusFilter, setStatusFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const trialsQuery = useControlPlaneTrials(
    operatorId,
    permissionFingerprint,
    { status: statusFilter || undefined, page, pageSize },
    true
  );
  const settingsQuery = useControlPlaneTrialSettings(operatorId, permissionFingerprint, true);
  const plansQuery = useControlPlanePlans(operatorId, permissionFingerprint, canReadPlans);
  const customersQuery = useControlPlaneCustomers(
    operatorId,
    permissionFingerprint,
    { page: 1, pageSize: 100 },
    canReadCustomers
  );

  const updateSettingsMutation = useUpdateTrialSettingsMutation(operatorId, permissionFingerprint);
  const extendTrialMutation = useExtendTrialMutation(operatorId, permissionFingerprint);
  const endTrialMutation = useEndTrialMutation(operatorId, permissionFingerprint);

  const [daysInput, setDaysInput] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  const [extendTarget, setExtendTarget] = useState<ControlPlaneTrial | null>(null);
  const [extendDate, setExtendDate] = useState("");
  const [extendReason, setExtendReason] = useState("");

  const [endTarget, setEndTarget] = useState<ControlPlaneTrial | null>(null);
  const [endReason, setEndReason] = useState("");

  const [convertTarget, setConvertTarget] = useState<ControlPlaneTrial | null>(null);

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

  const handleSaveSettings = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setFeedback(null);
    const parsed = Number(daysInput || settingsQuery.data?.defaultDurationDays || 0);
    if (!Number.isInteger(parsed) || parsed < 1 || parsed > 3650) {
      setActionError(t("controlPlane:errors.contractRequestInvalid"));
      return;
    }
    try {
      await updateSettingsMutation.mutateAsync({
        defaultDurationDays: parsed,
        expectedVersion: settingsQuery.data?.version ?? 0
      });
      setDaysInput("");
      setFeedback(t("controlPlane:trials.saveSettings"));
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleExtendSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!extendTarget) return;
    setActionError(null);
    try {
      await extendTrialMutation.mutateAsync({
        trialId: extendTarget.id,
        request: {
          expectedVersion: extendTarget.version,
          expiresAt: new Date(`${extendDate}T23:59:59.000Z`).toISOString(),
          reason: extendReason.trim()
        }
      });
      setExtendTarget(null);
      setExtendReason("");
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleEndSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!endTarget) return;
    setActionError(null);
    try {
      await endTrialMutation.mutateAsync({
        trialId: endTarget.id,
        request: {
          expectedVersion: endTarget.version,
          reason: endReason.trim()
        }
      });
      setEndTarget(null);
      setEndReason("");
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const trials = trialsQuery.data ?? [];
  const hasMore = trials.length === pageSize;

  return (
    <div data-testid="admin-trials-page">
      <ListPage
        title={t("controlPlane:trials.title")}
        subtitle={t("controlPlane:trials.subtitle")}
      >
        {actionError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {actionError}
          </Alert>
        ) : null}
        {feedback ? (
          <Alert variant="success" title={t("controlPlane:trials.settingsTitle")}>
            {feedback}
          </Alert>
        ) : null}

        <Surface title={t("controlPlane:trials.settingsTitle")}>
          <form
            onSubmit={(e) => void handleSaveSettings(e)}
            style={{ display: "flex", alignItems: "flex-end", gap: "0.75rem", flexWrap: "wrap" }}
          >
            <div style={{ minWidth: "240px", flex: "0 1 280px" }}>
              <TextField
                id="cp-trial-default-days"
                label={t("controlPlane:trials.defaultDaysLabel")}
                value={
                  daysInput !== ""
                    ? daysInput
                    : settingsQuery.data?.defaultDurationDays !== undefined
                      ? String(settingsQuery.data.defaultDurationDays)
                      : ""
                }
                onChange={setDaysInput}
                inputMode="numeric"
                placeholder="14"
                isRequired
              />
            </div>
            <Button
              type="submit"
              variant="secondary"
              isLoading={updateSettingsMutation.isPending}
              data-testid="save-trial-settings-btn"
            >
              {t("controlPlane:trials.saveSettings")}
            </Button>
            {settingsQuery.isSuccess && settingsQuery.data === null ? (
              <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                {t("controlPlane:trials.defaultDaysNotSet")}
              </span>
            ) : null}
          </form>
        </Surface>

        <Surface>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem", flexWrap: "wrap", marginBottom: "1rem" }}>
            <div style={{ minWidth: "200px" }}>
              <Select
                label={t("controlPlane:trials.columns.status")}
                selectedKey={statusFilter}
                onSelectionChange={(key) => {
                  setStatusFilter(String(key));
                  setPage(1);
                }}
                options={[
                  { id: "", label: t("controlPlane:trials.allStatuses") },
                  { id: "Scheduled", label: t("controlPlane:enums.termStatus.Scheduled") },
                  { id: "Active", label: t("controlPlane:enums.termStatus.Active") },
                  { id: "Expired", label: t("controlPlane:enums.termStatus.Expired") },
                  { id: "Converted", label: t("controlPlane:enums.termStatus.Converted") },
                  { id: "Ended", label: t("controlPlane:enums.termStatus.Ended") }
                ]}
              />
            </div>
          </div>

          {trialsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : trialsQuery.isError ? (
            <ErrorState
              title={t("controlPlane:trials.title")}
              message={t("controlPlane:trials.loadError")}
              onRetry={() => void trialsQuery.refetch()}
            />
          ) : trials.length === 0 ? (
            <EmptyState
              title={t("controlPlane:trials.emptyTitle")}
              description={t("controlPlane:trials.emptyDescription")}
            />
          ) : (
            <>
              <div style={{ overflowX: "auto" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("controlPlane:trials.columns.customer")}</TableHead>
                      <TableHead>{t("controlPlane:trials.columns.plan")}</TableHead>
                      <TableHead>{t("controlPlane:trials.columns.period")}</TableHead>
                      <TableHead>{t("controlPlane:trials.columns.status")}</TableHead>
                      <TableHead>{t("controlPlane:trials.columns.actions")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {trials.map((trial) => {
                      const planLabel = t("controlPlane:plans.planWithVersion", {
                        name: planNameMap.get(trial.planId) ?? t("controlPlane:nav.plans"),
                        version: trial.planVersion
                      });
                      const customerLabel = customerNameMap.get(trial.customerId) ?? t("controlPlane:nav.customerProfile");
                      const canMutateActive = trial.status === "Active" || trial.status === "Scheduled";
                      return (
                        <TableRow key={trial.id}>
                          <TableCell>
                            <Link
                              to={`/admin/customers/${trial.customerId}`}
                              style={{ color: "var(--color-brand-primary, #102a43)", fontWeight: 600 }}
                            >
                              {customerLabel}
                            </Link>
                          </TableCell>
                          <TableCell>{planLabel}</TableCell>
                          <TableCell>
                            <DateTimeDisplay value={trial.startsAt} /> — <DateTimeDisplay value={trial.expiresAt} />
                          </TableCell>
                          <TableCell>
                            <StatusBadge
                              label={t(`controlPlane:enums.termStatus.${trial.status}`, {
                                defaultValue: trial.status
                              })}
                              intent={getTermStatusIntent(trial.status)}
                            />
                          </TableCell>
                          <TableCell>
                            <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                              {canMutateActive ? (
                                <>
                                  <Button
                                    variant="secondary"
                                    size="compact"
                                    onClick={() => {
                                      setExtendTarget(trial);
                                      setExtendDate(trial.expiresAt.slice(0, 10));
                                      setExtendReason("");
                                    }}
                                  >
                                    {t("controlPlane:trials.actions.extend")}
                                  </Button>
                                  <Button
                                    variant="secondary"
                                    size="compact"
                                    onClick={() => {
                                      setEndTarget(trial);
                                      setEndReason("");
                                    }}
                                  >
                                    {t("controlPlane:trials.actions.end")}
                                  </Button>
                                </>
                              ) : null}
                              {trial.status === "Active" && canConvert ? (
                                <Button
                                  variant="primary"
                                  size="compact"
                                  onClick={() => setConvertTarget(trial)}
                                >
                                  {t("controlPlane:trials.actions.convert")}
                                </Button>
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

      <Dialog
        isOpen={Boolean(extendTarget)}
        onOpenChange={(o) => !o && setExtendTarget(null)}
        title={t("controlPlane:trials.extendModal.title")}
        size="small"
      >
        <form onSubmit={(e) => void handleExtendSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <TextField
            id="cp-trial-extend-date"
            label={t("controlPlane:trials.extendModal.newExpiresAt")}
            type="date"
            value={extendDate}
            onChange={setExtendDate}
            isRequired
          />
          <TextField
            id="cp-trial-extend-reason"
            label={t("controlPlane:trials.extendModal.reason")}
            value={extendReason}
            onChange={setExtendReason}
            isRequired
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setExtendTarget(null)}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="primary" isLoading={extendTrialMutation.isPending}>
              {t("controlPlane:trials.extendModal.submit")}
            </Button>
          </div>
        </form>
      </Dialog>

      <Dialog
        isOpen={Boolean(endTarget)}
        onOpenChange={(o) => !o && setEndTarget(null)}
        title={t("controlPlane:trials.endModal.title")}
        size="small"
      >
        <form onSubmit={(e) => void handleEndSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <TextField
            id="cp-trial-end-reason"
            label={t("controlPlane:trials.endModal.reason")}
            value={endReason}
            onChange={setEndReason}
            isRequired
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setEndTarget(null)}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="danger" isLoading={endTrialMutation.isPending}>
              {t("controlPlane:trials.endModal.submit")}
            </Button>
          </div>
        </form>
      </Dialog>

      <ConvertTrialDialog trial={convertTarget} onClose={() => setConvertTarget(null)} />
    </div>
  );
}
