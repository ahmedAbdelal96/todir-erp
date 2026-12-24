import React, { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  LoadingState,
  Select,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  TextField
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, MoneyDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useAmendInstallmentsMutation,
  useCreateInstallmentsMutation,
  useRecordReceiptMutation,
  useReverseReceiptMutation,
  useSubscriptionCollections
} from "../hooks/use-control-plane-queries.ts";
import {
  getControlPlaneErrorMessageKey,
  type CollectionInstallmentRequest,
  type CollectionReceipt,
  type CollectionReceiptAllocation,
  type ControlPlanePaymentMethod,
  type ControlPlaneSubscription
} from "../services/control-plane-api.ts";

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

export interface AdminCollectionDetailDialogProps {
  readonly subscription: ControlPlaneSubscription | null;
  readonly customerLabel?: string | undefined;
  readonly onClose: () => void;
}

export function AdminCollectionDetailDialog({
  subscription,
  customerLabel,
  onClose
}: AdminCollectionDetailDialogProps): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canManage = hasPermission("control_plane.collection.manage");
  const canCorrect = hasPermission("control_plane.collection.correct");

  const detailQuery = useSubscriptionCollections(
    operatorId,
    permissionFingerprint,
    subscription?.id,
    Boolean(subscription)
  );
  const createInstallmentsMutation = useCreateInstallmentsMutation(operatorId, permissionFingerprint);
  const amendInstallmentsMutation = useAmendInstallmentsMutation(operatorId, permissionFingerprint);
  const recordReceiptMutation = useRecordReceiptMutation(operatorId, permissionFingerprint);
  const reverseReceiptMutation = useReverseReceiptMutation(operatorId, permissionFingerprint);

  const [error, setError] = useState<string | null>(null);
  const [scheduleOpen, setScheduleOpen] = useState(false);
  const [scheduleRows, setScheduleRows] = useState<Array<{ dueAt: string; amount: string }>>([]);

  const [amendOpen, setAmendOpen] = useState(false);
  const [amendRows, setAmendRows] = useState<Array<{ id: string; dueAt: string; amount: string }>>([]);
  const [amendReason, setAmendReason] = useState("");

  const [receiptOpen, setReceiptOpen] = useState(false);
  const [receiptAmount, setReceiptAmount] = useState("");
  const [receiptDate, setReceiptDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [receiptMethod, setReceiptMethod] = useState<ControlPlanePaymentMethod>("BankTransfer");
  const [receiptReference, setReceiptReference] = useState("");
  const [receiptNote, setReceiptNote] = useState("");
  const [allocationsMap, setAllocationsMap] = useState<Record<string, string>>({});
  const receiptIdempotencyRef = useRef(`rcpt-${Date.now()}`);

  const [reverseTarget, setReverseTarget] = useState<CollectionReceipt | null>(null);
  const [reverseReason, setReverseReason] = useState("");

  useEffect(() => {
    setError(null);
    setScheduleOpen(false);
    setAmendOpen(false);
    setReceiptOpen(false);
    setReverseTarget(null);
  }, [subscription?.id]);

  const installments = detailQuery.data?.installments ?? [];
  const receipts = detailQuery.data?.receipts ?? [];

  const adjustableInstallments = useMemo(
    () => installments.filter((item) => item.paidAmount < item.amount),
    [installments]
  );

  const openCreateSchedule = () => {
    if (!subscription) return;
    const today = new Date().toISOString().slice(0, 10);
    setScheduleRows([{ dueAt: today, amount: String(subscription.agreedAmount) }]);
    setError(null);
    setScheduleOpen(true);
  };

  const openAmendSchedule = () => {
    setAmendRows(
      adjustableInstallments.map((item) => ({
        id: item.id,
        dueAt: item.dueAt.slice(0, 10),
        amount: String(item.amount - item.paidAmount)
      }))
    );
    setAmendReason("");
    setError(null);
    setAmendOpen(true);
  };

  const openRecordReceipt = () => {
    if (!subscription) return;
    const firstOpen = adjustableInstallments[0];
    setReceiptAmount(
      firstOpen ? String(firstOpen.amount - firstOpen.paidAmount) : String(detailQuery.data?.outstandingAmount ?? 0)
    );
    setReceiptDate(new Date().toISOString().slice(0, 10));
    setReceiptMethod("BankTransfer");
    setReceiptReference("");
    setReceiptNote("");
    const initAlloc: Record<string, string> = {};
    if (firstOpen) {
      initAlloc[firstOpen.id] = String(firstOpen.amount - firstOpen.paidAmount);
    }
    setAllocationsMap(initAlloc);
    receiptIdempotencyRef.current = `rcpt-${subscription.id.slice(0, 8)}-${Date.now()}`;
    setError(null);
    setReceiptOpen(true);
  };

  const handleCreateSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subscription) return;
    setError(null);
    const payload: CollectionInstallmentRequest[] = scheduleRows.map((row) => ({
      dueAt: new Date(`${row.dueAt}T12:00:00.000Z`).toISOString(),
      amount: Number(row.amount) || 0
    }));
    try {
      await createInstallmentsMutation.mutateAsync({
        subscriptionId: subscription.id,
        installments: payload
      });
      setScheduleOpen(false);
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleAmendSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subscription) return;
    setError(null);
    try {
      await amendInstallmentsMutation.mutateAsync({
        subscriptionId: subscription.id,
        request: {
          expectedVersion: detailQuery.data?.subscriptionVersion ?? subscription.version,
          installments: amendRows.map((row) => ({
            dueAt: new Date(`${row.dueAt}T12:00:00.000Z`).toISOString(),
            amount: Number(row.amount) || 0
          })),
          reason: amendReason.trim()
        }
      });
      setAmendOpen(false);
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleRecordReceipt = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subscription) return;
    setError(null);
    const allocations: CollectionReceiptAllocation[] = Object.entries(allocationsMap)
      .filter(([, val]) => Number(val) > 0)
      .map(([installmentId, val]) => ({
        installmentId,
        amount: Number(val)
      }));

    if (installments.length > 0 && Math.abs(allocations.reduce((total, item) => total + item.amount, 0) - Number(receiptAmount)) > 0.00000001) {
      setError(t("controlPlane:errors.receiptInvalid"));
      return;
    }
    try {
      await recordReceiptMutation.mutateAsync({
        subscriptionId: subscription.id,
        request: {
          amount: Number(receiptAmount) || 0,
          currencyCode: subscription.currencyCode,
          receivedAt: new Date(`${receiptDate}T12:00:00.000Z`).toISOString(),
          paymentMethod: receiptMethod,
          reference: receiptReference.trim() || null,
          note: receiptNote.trim() || null,
          allocations,
          idempotencyKey: receiptIdempotencyRef.current
        }
      });
      setReceiptOpen(false);
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleReverseReceipt = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subscription || !reverseTarget) return;
    setError(null);
    try {
      await reverseReceiptMutation.mutateAsync({
        subscriptionId: subscription.id,
        receiptId: reverseTarget.id,
        request: {
          expectedVersion: reverseTarget.version,
          reason: reverseReason.trim()
        }
      });
      setReverseTarget(null);
      setReverseReason("");
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <Dialog
      isOpen={Boolean(subscription)}
      onOpenChange={(o) => !o && onClose()}
      title={
        customerLabel
          ? `${t("controlPlane:collections.detail.title")} — ${customerLabel}`
          : t("controlPlane:collections.detail.title")
      }
      size="large"
    >
      {subscription ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }} data-testid="collection-detail-dialog">
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "0.75rem" }}>
            <div style={{ display: "flex", gap: "1rem", alignItems: "center", flexWrap: "wrap" }}>
              <span>
                {t("controlPlane:collections.columns.agreed")}:{" "}
                <strong>
                  <MoneyDisplay
                    value={{
                      amount: String(subscription.agreedAmount),
                      currency: subscription.currencyCode
                    }}
                    displayCurrencyCode
                  />
                </strong>
              </span>
              <StatusBadge
                label={t(`controlPlane:enums.termStatus.${subscription.status}`, {
                  defaultValue: subscription.status
                })}
                intent={subscription.status === "Active" ? "success" : "neutral"}
              />
            </div>

            {canManage ? (
              <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                {detailQuery.isSuccess && installments.length === 0 && subscription.agreedAmount > 0 && detailQuery.data.collectedAmount === 0 ? (
                  <Button
                    variant="secondary"
                    size="compact"
                    onClick={openCreateSchedule}
                    data-testid="open-create-schedule-btn"
                  >
                    {t("controlPlane:collections.detail.createScheduleBtn")}
                  </Button>
                ) : detailQuery.isSuccess && adjustableInstallments.length > 0 ? (
                  <Button
                    variant="secondary"
                    size="compact"
                    onClick={openAmendSchedule}
                    data-testid="open-amend-schedule-btn"
                  >
                    {t("controlPlane:collections.detail.amendScheduleBtn")}
                  </Button>
                ) : null}
                {detailQuery.isSuccess && (adjustableInstallments.length > 0 ||
                  (installments.length === 0 && detailQuery.data.outstandingAmount > 0)) ? (
                  <Button
                    variant="primary"
                    size="compact"
                    onClick={openRecordReceipt}
                    data-testid="open-record-receipt-btn"
                  >
                    {t("controlPlane:collections.detail.recordReceiptBtn")}
                  </Button>
                ) : null}
              </div>
            ) : null}
          </div>

          {error ? (
            <Alert variant="danger" title={t("common:states.error")}>
              {error}
            </Alert>
          ) : null}

          {detailQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : detailQuery.isError ? (
            <ErrorState
              title={t("controlPlane:collections.detail.title")}
              message={t("controlPlane:collections.loadError")}
              onRetry={() => void detailQuery.refetch()}
            />
          ) : (
            <>
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                <h4 style={{ margin: 0, fontSize: "0.9375rem" }}>
                  {t("controlPlane:collections.detail.installmentsTitle")}
                </h4>
                {installments.length === 0 ? (
                  <EmptyState
                    title={t("controlPlane:collections.detail.noInstallments")}
                    description={t("controlPlane:collections.subtitle")}
                  />
                ) : (
                  <div style={{ overflowX: "auto" }}>
                    <Table>
                      <TableHeader>
                        <TableRow>
                          <TableHead>{t("controlPlane:collections.detail.sequenceCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.dueAtCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.amountCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.paidCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.columns.status")}</TableHead>
                        </TableRow>
                      </TableHeader>
                      <TableBody>
                        {installments.map((inst) => (
                          <TableRow key={inst.id}>
                            <TableCell>{inst.sequence}</TableCell>
                            <TableCell><DateTimeDisplay value={inst.dueAt} /></TableCell>
                            <TableCell>
                              <MoneyDisplay
                                value={{ amount: String(inst.amount), currency: subscription.currencyCode }}
                                displayCurrencyCode
                              />
                            </TableCell>
                            <TableCell>
                              <MoneyDisplay
                                value={{ amount: String(inst.paidAmount), currency: subscription.currencyCode }}
                                displayCurrencyCode
                              />
                            </TableCell>
                            <TableCell>
                              <StatusBadge
                                label={t(`controlPlane:collections.status.${inst.status}`, {
                                  defaultValue: inst.status
                                })}
                                intent={getCollectionStatusIntent(inst.status)}
                              />
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </div>
                )}
              </div>

              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                <h4 style={{ margin: 0, fontSize: "0.9375rem" }}>
                  {t("controlPlane:collections.detail.receiptsTitle")}
                </h4>
                {receipts.length === 0 ? (
                  <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-muted)" }}>
                    {t("controlPlane:collections.detail.noReceipts")}
                  </p>
                ) : (
                  <div style={{ overflowX: "auto" }}>
                    <Table>
                      <TableHeader>
                        <TableRow>
                          <TableHead>{t("controlPlane:collections.detail.receivedAtCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.amountCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.methodCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.detail.referenceCol")}</TableHead>
                          <TableHead>{t("controlPlane:collections.columns.status")}</TableHead>
                          <TableHead>{t("controlPlane:collections.columns.actions")}</TableHead>
                        </TableRow>
                      </TableHeader>
                      <TableBody>
                        {receipts.map((rcpt) => (
                          <TableRow key={rcpt.id}>
                            <TableCell><DateTimeDisplay value={rcpt.receivedAt} /></TableCell>
                            <TableCell>
                              <MoneyDisplay
                                value={{ amount: String(rcpt.amount), currency: rcpt.currencyCode }}
                                displayCurrencyCode
                              />
                            </TableCell>
                            <TableCell>
                              {t(`controlPlane:collections.paymentMethod.${rcpt.paymentMethod}`, {
                                defaultValue: rcpt.paymentMethod
                              })}
                            </TableCell>
                            <TableCell><BidiText>{rcpt.reference || "—"}</BidiText></TableCell>
                            <TableCell>
                              <StatusBadge
                                label={t(`controlPlane:collections.receiptStatus.${rcpt.status}`, {
                                  defaultValue: rcpt.status
                                })}
                                intent={rcpt.status === "Received" ? "success" : "danger"}
                              />
                            </TableCell>
                            <TableCell>
                              {canCorrect && rcpt.status === "Received" ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  data-testid={`reverse-receipt-btn-${rcpt.id}`}
                                  onClick={() => {
                                    setReverseTarget(rcpt);
                                    setReverseReason("");
                                  }}
                                >
                                  {t("controlPlane:collections.detail.reverseReceiptBtn")}
                                </Button>
                              ) : null}
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </div>
                )}
              </div>
            </>
          )}

          {scheduleOpen ? (
            <form
              onSubmit={(e) => void handleCreateSchedule(e)}
              style={{
                display: "flex",
                flexDirection: "column",
                gap: "0.75rem",
                padding: "1rem",
                border: "1px solid var(--color-border-default, #cbd5e1)",
                borderRadius: "var(--radius-md, 0.5rem)",
                backgroundColor: "var(--color-surface-subtle, #f8fafc)"
              }}
            >
              <strong>{t("controlPlane:collections.detail.scheduleForm.title")}</strong>
              <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                {t("controlPlane:collections.detail.scheduleForm.sumHint", {
                  agreed: subscription.agreedAmount,
                  currency: subscription.currencyCode
                })}
              </span>
              {scheduleRows.map((row, idx) => (
                <div key={idx} style={{ display: "grid", gridTemplateColumns: "1fr 1fr auto", gap: "0.5rem", alignItems: "end" }}>
                  <TextField
                    id={`cp-sched-date-${idx}`}
                    label={t("controlPlane:collections.detail.dueAtCol")}
                    type="date"
                    value={row.dueAt}
                    onChange={(val) =>
                      setScheduleRows((prev) =>
                        prev.map((r, i) => (i === idx ? { ...r, dueAt: val } : r))
                      )
                    }
                    isRequired
                  />
                  <TextField
                    id={`cp-sched-amt-${idx}`}
                    label={t("controlPlane:collections.detail.amountCol")}
                    value={row.amount}
                    onChange={(val) =>
                      setScheduleRows((prev) =>
                        prev.map((r, i) => (i === idx ? { ...r, amount: val } : r))
                      )
                    }
                    inputMode="decimal"
                    isRequired
                  />
                  {scheduleRows.length > 1 ? (
                    <Button
                      type="button"
                      variant="secondary"
                      size="compact"
                      onClick={() =>
                        setScheduleRows((prev) => prev.filter((_, i) => i !== idx))
                      }
                    >
                      ×
                    </Button>
                  ) : <div />}
                </div>
              ))}
              <div style={{ display: "flex", justifyContent: "space-between", gap: "0.5rem", flexWrap: "wrap" }}>
                <Button
                  type="button"
                  variant="secondary"
                  size="compact"
                  data-testid="add-installment-row-btn"
                  onClick={() =>
                    setScheduleRows((prev) => {
                      const lastDateStr =
                        prev[prev.length - 1]?.dueAt ?? new Date().toISOString().slice(0, 10);
                      const nextDate = new Date(`${lastDateStr}T00:00:00.000Z`);
                      nextDate.setUTCDate(nextDate.getUTCDate() + 30);
                      return [
                        ...prev,
                        {
                          dueAt: nextDate.toISOString().slice(0, 10),
                          amount: "0"
                        }
                      ];
                    })
                  }
                >
                  {t("controlPlane:collections.detail.scheduleForm.addRow")}
                </Button>
                <div style={{ display: "flex", gap: "0.5rem" }}>
                  <Button type="button" variant="secondary" onClick={() => setScheduleOpen(false)}>
                    {t("common:actions.cancel")}
                  </Button>
                  <Button
                    type="submit"
                    variant="primary"
                    isLoading={createInstallmentsMutation.isPending}
                    data-testid="submit-installment-schedule-btn"
                  >
                    {t("controlPlane:collections.detail.scheduleForm.submit")}
                  </Button>
                </div>
              </div>
            </form>
          ) : null}

          {amendOpen ? (
            <form
              onSubmit={(e) => void handleAmendSchedule(e)}
              style={{
                display: "flex",
                flexDirection: "column",
                gap: "0.75rem",
                padding: "1rem",
                border: "1px solid var(--color-border-default, #cbd5e1)",
                borderRadius: "var(--radius-md, 0.5rem)",
                backgroundColor: "var(--color-surface-subtle, #f8fafc)"
              }}
            >
              <strong>{t("controlPlane:collections.detail.amendForm.title")}</strong>
              {amendRows.map((row, idx) => (
                <div key={row.id} style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.5rem" }}>
                  <TextField
                    id={`cp-amend-inst-date-${idx}`}
                    label={t("controlPlane:collections.detail.dueAtCol")}
                    type="date"
                    value={row.dueAt}
                    onChange={(val) =>
                      setAmendRows((prev) =>
                        prev.map((r, i) => (i === idx ? { ...r, dueAt: val } : r))
                      )
                    }
                    isRequired
                  />
                  <TextField
                    id={`cp-amend-inst-amt-${idx}`}
                    label={t("controlPlane:collections.detail.amountCol")}
                    value={row.amount}
                    onChange={(val) =>
                      setAmendRows((prev) =>
                        prev.map((r, i) => (i === idx ? { ...r, amount: val } : r))
                      )
                    }
                    inputMode="decimal"
                    isRequired
                  />
                </div>
              ))}
              <TextField
                id="cp-amend-inst-reason"
                label={t("controlPlane:collections.detail.amendForm.reason")}
                value={amendReason}
                onChange={setAmendReason}
                isRequired
              />
              <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
                <Button type="button" variant="secondary" onClick={() => setAmendOpen(false)}>
                  {t("common:actions.cancel")}
                </Button>
                <Button
                  type="submit"
                  variant="primary"
                  isLoading={amendInstallmentsMutation.isPending}
                  data-testid="submit-amend-schedule-btn"
                >
                  {t("controlPlane:collections.detail.amendForm.submit")}
                </Button>
              </div>
            </form>
          ) : null}

          {receiptOpen ? (
            <form
              onSubmit={(e) => void handleRecordReceipt(e)}
              style={{
                display: "flex",
                flexDirection: "column",
                gap: "0.75rem",
                padding: "1rem",
                border: "1px solid var(--color-border-default, #cbd5e1)",
                borderRadius: "var(--radius-md, 0.5rem)",
                backgroundColor: "var(--color-surface-subtle, #f8fafc)"
              }}
            >
              <strong>{t("controlPlane:collections.detail.receiptForm.title")}</strong>
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: "0.75rem" }}>
                <TextField
                  id="cp-rcpt-amount"
                  label={t("controlPlane:collections.detail.receiptForm.amount")}
                  value={receiptAmount}
                  onChange={(val) => {
                    setReceiptAmount(val);
                    if (adjustableInstallments.length === 1 && adjustableInstallments[0]) {
                      const only = adjustableInstallments[0];
                      const remaining = Math.max(0, only.amount - only.paidAmount);
                      const num = Number(val);
                      if (Number.isFinite(num) && num > 0) {
                        setAllocationsMap({ [only.id]: String(Math.min(num, remaining)) });
                      } else {
                        setAllocationsMap({});
                      }
                    }
                  }}
                  inputMode="decimal"
                  isRequired
                />
                <TextField
                  id="cp-rcpt-date"
                  label={t("controlPlane:collections.detail.receiptForm.receivedAt")}
                  type="date"
                  value={receiptDate}
                  onChange={setReceiptDate}
                  isRequired
                />
                <Select
                  label={t("controlPlane:collections.detail.receiptForm.method")}
                  selectedKey={receiptMethod}
                  onSelectionChange={(key) => setReceiptMethod(String(key) as ControlPlanePaymentMethod)}
                  options={[
                    { id: "Cash", label: t("controlPlane:collections.paymentMethod.Cash") },
                    { id: "BankTransfer", label: t("controlPlane:collections.paymentMethod.BankTransfer") },
                    { id: "Card", label: t("controlPlane:collections.paymentMethod.Card") },
                    { id: "Other", label: t("controlPlane:collections.paymentMethod.Other") }
                  ]}
                />
                <TextField
                  id="cp-rcpt-ref"
                  label={t("controlPlane:collections.detail.receiptForm.reference")}
                  value={receiptReference}
                  onChange={setReceiptReference}
                />
              </div>

              {adjustableInstallments.length > 0 ? (
                <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                  <span style={{ fontWeight: 600, fontSize: "0.8125rem" }}>
                    {t("controlPlane:collections.detail.receiptForm.allocationsTitle")}
                  </span>
                  {adjustableInstallments.map((inst) => (
                    <div key={inst.id} style={{ display: "flex", alignItems: "center", gap: "0.75rem", flexWrap: "wrap" }}>
                      <span style={{ fontSize: "0.8125rem", minWidth: "160px" }}>
                        #{inst.sequence} ({inst.amount - inst.paidAmount} {subscription.currencyCode})
                      </span>
                      <div style={{ width: "160px" }}>
                        <TextField
                          id={`cp-rcpt-alloc-${inst.id}`}
                          label={t("controlPlane:collections.detail.amountCol")}
                          value={allocationsMap[inst.id] ?? ""}
                          onChange={(val) =>
                            setAllocationsMap((prev) => ({ ...prev, [inst.id]: val }))
                          }
                          inputMode="decimal"
                        />
                      </div>
                    </div>
                  ))}
                </div>
              ) : null}

              <TextField
                id="cp-rcpt-note"
                label={t("controlPlane:collections.detail.receiptForm.note")}
                value={receiptNote}
                onChange={setReceiptNote}
              />

              <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
                <Button type="button" variant="secondary" onClick={() => setReceiptOpen(false)}>
                  {t("common:actions.cancel")}
                </Button>
                <Button
                  type="submit"
                  variant="primary"
                  isLoading={recordReceiptMutation.isPending}
                  data-testid="submit-record-receipt-btn"
                >
                  {t("controlPlane:collections.detail.receiptForm.submit")}
                </Button>
              </div>
            </form>
          ) : null}

          {reverseTarget ? (
            <form
              onSubmit={(e) => void handleReverseReceipt(e)}
              style={{
                display: "flex",
                flexDirection: "column",
                gap: "0.75rem",
                padding: "1rem",
                border: "1px solid var(--color-status-danger-border, #fecaca)",
                borderRadius: "var(--radius-md, 0.5rem)",
                backgroundColor: "var(--color-status-danger-subtle, #fef2f2)"
              }}
            >
              <strong>{t("controlPlane:collections.detail.reverseForm.title")}</strong>
              <span style={{ fontSize: "0.8125rem" }}>
                {t("controlPlane:collections.detail.reverseForm.warning")}
              </span>
              <TextField
                id="cp-reverse-reason"
                label={t("controlPlane:collections.detail.reverseForm.reason")}
                value={reverseReason}
                onChange={setReverseReason}
                isRequired
              />
              <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
                <Button type="button" variant="secondary" onClick={() => setReverseTarget(null)}>
                  {t("common:actions.cancel")}
                </Button>
                <Button
                  type="submit"
                  variant="danger"
                  isLoading={reverseReceiptMutation.isPending}
                  data-testid="submit-reverse-receipt-btn"
                >
                  {t("controlPlane:collections.detail.reverseForm.submit")}
                </Button>
              </div>
            </form>
          ) : null}
        </div>
      ) : null}
    </Dialog>
  );
}
