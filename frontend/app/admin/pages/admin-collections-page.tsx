import React, { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  LoadingState,
  Pagination,
  SearchField,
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
  useControlPlaneAssignees,
  useControlPlaneCollections,
  useControlPlaneReminderPolicy,
  useUpdateReminderPolicyMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  controlPlaneApi,
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlaneCollectionSummary,
  type ControlPlaneSubscription
} from "../services/control-plane-api.ts";
import { AdminCollectionDetailDialog } from "../components/admin-collection-detail-dialog.tsx";
import { AdminMfaStepUpDialog } from "../components/admin-mfa-step-up-dialog.tsx";

function getCollectionStatusIntent(status: string): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Paid":
      return "success";
    case "PartiallyPaid":
      return "info";
    case "Due":
      return "warning";
    case "Overdue":
      return "danger";
    default:
      return "neutral";
  }
}

export function AdminCollectionsPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();
  const [searchParams, setSearchParams] = useSearchParams();

  const canManage = hasPermission("control_plane.collection.manage");
  const canReadAssignees = canManage || hasPermission("control_plane.operator.manage");

  const [statusFilter, setStatusFilter] = useState("");
  const [dueBeforeFilter, setDueBeforeFilter] = useState("");
  const [currencyFilter, setCurrencyFilter] = useState("");
  const [assigneeSearch, setAssigneeSearch] = useState("");
  const [assigneePage, setAssigneePage] = useState(1);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const collectionsQuery = useControlPlaneCollections(
    operatorId,
    permissionFingerprint,
    {
      status: statusFilter || undefined,
      dueBefore: dueBeforeFilter ? new Date(`${dueBeforeFilter}T23:59:59.000Z`).toISOString() : undefined,
      currencyCode: currencyFilter.trim() ? currencyFilter.trim().toUpperCase() : undefined,
      page,
      pageSize
    },
    true
  );

  const [selectedDetail, setSelectedDetail] = useState<{
    readonly subscription: ControlPlaneSubscription;
    readonly customerLabel?: string | undefined;
  } | null>(null);
  const [detailLoadError, setDetailLoadError] = useState<string | null>(null);

  const [policyOpen, setPolicyOpen] = useState(false);
  const policyQuery = useControlPlaneReminderPolicy(
    operatorId,
    permissionFingerprint,
    canManage && policyOpen
  );
  const operatorsQuery = useControlPlaneAssignees(
    operatorId,
    permissionFingerprint,
    canReadAssignees && policyOpen,
    assigneeSearch,
    assigneePage
  );
  const updatePolicyMutation = useUpdateReminderPolicyMutation(operatorId, permissionFingerprint);

  const [daysText, setDaysText] = useState("7, 3, 0");
  const [selectedRecipients, setSelectedRecipients] = useState<readonly string[]>([]);
  const [policyReason, setPolicyReason] = useState("");
  const [policyError, setPolicyError] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  useEffect(() => {
    const subIdParam = searchParams.get("subscriptionId");
    if (!subIdParam || selectedDetail) return;
    let active = true;
    const controller = new AbortController();
    controlPlaneApi
      .getSubscription(subIdParam, controller.signal)
      .then((foundSub) => {
        if (active) {
          setSelectedDetail({
            subscription: foundSub,
            customerLabel: foundSub.customerName ?? undefined
          });
        }
      })
      .catch((err) => {
        if (active && !(err instanceof DOMException && err.name === "AbortError")) {
          setDetailLoadError(t(getControlPlaneErrorMessageKey(err)));
        }
      });
    return () => {
      active = false;
      controller.abort();
    };
  }, [searchParams, selectedDetail, t]);

  useEffect(() => {
    if (!policyQuery.data) return;
    setDaysText(policyQuery.data.reminderDaysBeforeDue.join(", "));
    setSelectedRecipients(policyQuery.data.recipientOperatorIds);
  }, [policyQuery.data]);

  const openDetailFromRow = async (row: ControlPlaneCollectionSummary) => {
    setDetailLoadError(null);
    try {
      const sub = await controlPlaneApi.getSubscription(row.subscriptionId);
      setSelectedDetail({ subscription: sub, customerLabel: row.customerName });
    } catch (err) {
      setDetailLoadError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const submitPolicy = async () => {
    setPolicyError(null);
    const days = daysText
      .split(",")
      .map((s) => Number(s.trim()))
      .filter((n) => Number.isInteger(n) && n >= 0 && n <= 365);

    try {
      await updatePolicyMutation.mutateAsync({
        expectedVersion: policyQuery.data?.version ?? 0,
        reminderDaysBeforeDue: Array.from(new Set(days)),
        recipientOperatorIds: selectedRecipients,
        reason: policyReason.trim()
      });
      setPolicyOpen(false);
      setPolicyReason("");
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => submitPolicy);
        return;
      }
      setPolicyError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const items = collectionsQuery.data ?? [];
  const hasMore = items.length === pageSize;

  return (
    <div data-testid="admin-collections-page">
      <ListPage
        title={t("controlPlane:collections.title")}
        subtitle={t("controlPlane:collections.subtitle")}
        primaryAction={
          canManage
            ? {
                label: t("controlPlane:collections.reminderPolicyBtn"),
                onClick: () => {
                  setPolicyError(null);
                  setPolicyOpen(true);
                },
                variant: "secondary"
              }
            : undefined
        }
      >
        {detailLoadError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {detailLoadError}
          </Alert>
        ) : null}
        <Surface>
          <div style={{ display: "flex", gap: "0.75rem", flexWrap: "wrap", alignItems: "flex-end", marginBottom: "1rem" }}>
            <div style={{ minWidth: "180px" }}>
              <Select
                label={t("controlPlane:collections.columns.status")}
                selectedKey={statusFilter}
                onSelectionChange={(key) => {
                  setStatusFilter(String(key));
                  setPage(1);
                }}
                options={[
                  { id: "", label: t("controlPlane:collections.allStatuses") },
                  { id: "Due", label: t("controlPlane:collections.status.Due") },
                  { id: "PartiallyPaid", label: t("controlPlane:collections.status.PartiallyPaid") },
                  { id: "Overdue", label: t("controlPlane:collections.status.Overdue") },
                  { id: "Paid", label: t("controlPlane:collections.status.Paid") }
                ]}
              />
            </div>
            <div style={{ minWidth: "180px" }}>
              <TextField
                id="cp-col-due-before"
                label={t("controlPlane:collections.dueBeforeLabel")}
                type="date"
                value={dueBeforeFilter}
                onChange={(val) => {
                  setDueBeforeFilter(val);
                  setPage(1);
                }}
              />
            </div>
            <div style={{ minWidth: "140px" }}>
              <TextField
                id="cp-col-currency"
                label={t("controlPlane:collections.currencyFilterLabel")}
                value={currencyFilter}
                onChange={(val) => {
                  setCurrencyFilter(val.toUpperCase());
                  setPage(1);
                }}
              />
            </div>
          </div>

          {collectionsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : collectionsQuery.isError ? (
            <ErrorState
              title={t("controlPlane:collections.title")}
              message={t("controlPlane:collections.loadError")}
              onRetry={() => void collectionsQuery.refetch()}
            />
          ) : items.length === 0 ? (
            <EmptyState
              title={t("controlPlane:collections.emptyTitle")}
              description={t("controlPlane:collections.emptyDescription")}
            />
          ) : (
            <>
              <div style={{ overflowX: "auto" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("controlPlane:collections.columns.customer")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.plan")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.agreed")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.collected")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.outstanding")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.dueAt")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.status")}</TableHead>
                      <TableHead>{t("controlPlane:collections.columns.actions")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {items.map((row) => (
                      <TableRow key={row.subscriptionId}>
                        <TableCell>
                          <Link
                            to={`/admin/customers/${row.customerId}`}
                            style={{ color: "var(--color-brand-primary, #102a43)", fontWeight: 600 }}
                          >
                            {row.customerName}
                          </Link>
                        </TableCell>
                        <TableCell>{row.planName}</TableCell>
                        <TableCell>
                          <MoneyDisplay
                            value={{ amount: String(row.agreedAmount), currency: row.currencyCode }}
                            displayCurrencyCode
                          />
                        </TableCell>
                        <TableCell>
                          <MoneyDisplay
                            value={{ amount: String(row.collectedAmount), currency: row.currencyCode }}
                            displayCurrencyCode
                          />
                        </TableCell>
                        <TableCell>
                          <MoneyDisplay
                            value={{ amount: String(row.outstandingAmount), currency: row.currencyCode }}
                            displayCurrencyCode
                          />
                        </TableCell>
                        <TableCell>
                          {row.dueAt ? <DateTimeDisplay value={row.dueAt} /> : "—"}
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:collections.status.${row.status}`, {
                              defaultValue: row.status
                            })}
                            intent={getCollectionStatusIntent(row.status)}
                          />
                        </TableCell>
                        <TableCell>
                          <Button
                            variant="secondary"
                            size="compact"
                            data-testid={`open-collection-detail-btn-${row.subscriptionId}`}
                            onClick={() => void openDetailFromRow(row)}
                          >
                            {t("controlPlane:shell.openRelated")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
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

      <AdminCollectionDetailDialog
        subscription={selectedDetail?.subscription ?? null}
        customerLabel={selectedDetail?.customerLabel}
        onClose={() => {
          setSelectedDetail(null);
          if (searchParams.has("subscriptionId")) {
            searchParams.delete("subscriptionId");
            setSearchParams(searchParams, { replace: true });
          }
        }}
      />

      <Dialog
        isOpen={policyOpen}
        onOpenChange={setPolicyOpen}
        title={t("controlPlane:collections.reminderPolicy.title")}
        size="medium"
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void submitPolicy();
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
            {t("controlPlane:collections.reminderPolicy.description")}
          </p>

          {policyError ? <Alert variant="danger" title={t("common:states.error")}>{policyError}</Alert> : null}

          <TextField
            id="cp-rem-days"
            label={t("controlPlane:collections.reminderPolicy.daysLabel")}
            value={daysText}
            onChange={setDaysText}
            isRequired
          />

          {canReadAssignees ? (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.4rem" }}>
              <span style={{ fontWeight: 600, fontSize: "0.875rem" }}>
                {t("controlPlane:collections.reminderPolicy.recipientsLabel")}
              </span>
              <SearchField
                placeholder={t("controlPlane:operators.searchPlaceholder")}
                ariaLabel={t("controlPlane:operators.searchPlaceholder")}
                onSearch={(value) => { setAssigneeSearch(value); setAssigneePage(1); }}
                isPending={operatorsQuery.isFetching}
              />
              <div style={{ display: "flex", flexDirection: "column", gap: "0.35rem", maxHeight: "160px", overflowY: "auto" }}>
                {(operatorsQuery.data?.items ?? []).map((op) => {
                  const checked = selectedRecipients.includes(op.identityId);
                  return (
                    <label key={op.identityId} style={{ display: "flex", alignItems: "center", gap: "0.5rem", fontSize: "0.8125rem" }}>
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={(e) =>
                          setSelectedRecipients((prev) =>
                            e.target.checked
                              ? [...prev, op.identityId]
                              : prev.filter((id) => id !== op.identityId)
                          )
                        }
                      />
                      <span>{op.name}</span>
                    </label>
                  );
                })}
              </div>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <Button type="button" variant="secondary" size="compact" disabled={assigneePage <= 1} onClick={() => setAssigneePage((current) => current - 1)}>{t("common:pagination.previous")}</Button>
                <span>{t("common:pagination.page", { page: assigneePage })}</span>
                <Button type="button" variant="secondary" size="compact" disabled={assigneePage * 25 >= (operatorsQuery.data?.totalCount ?? 0)} onClick={() => setAssigneePage((current) => current + 1)}>{t("common:pagination.next")}</Button>
              </div>
            </div>
          ) : null}

          <TextField
            id="cp-rem-reason"
            label={t("controlPlane:collections.reminderPolicy.reasonLabel")}
            value={policyReason}
            onChange={setPolicyReason}
            isRequired
          />

          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setPolicyOpen(false)}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="primary" isLoading={updatePolicyMutation.isPending}>
              {t("controlPlane:collections.reminderPolicy.submit")}
            </Button>
          </div>
        </form>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPending)}
        onClose={() => setMfaPending(null)}
        onVerified={async () => {
          const fn = mfaPending;
          setMfaPending(null);
          if (fn) await fn();
        }}
      />
    </div>
  );
}
