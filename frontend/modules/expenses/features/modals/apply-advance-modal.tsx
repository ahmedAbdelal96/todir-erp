import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { Select } from "../../../../components/primitives/select.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { AccountPicker, usePaymentAccounts } from "../../../payments/public.ts";
import {
  useApplyAdvanceMutation,
  useReturnAdvanceMutation,
  useRequestAdvanceWriteOffMutation,
  useExpensesListQuery
} from "../../hooks/use-expenses-queries.ts";
import type { BusinessAdvanceDto } from "../../types.ts";

export interface ApplyAdvanceModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly advance: BusinessAdvanceDto | null;
}

export function ApplyAdvanceModal({
  isOpen,
  onClose,
  legalEntityId,
  advance
}: ApplyAdvanceModalProps): React.JSX.Element {
  const { t } = useTranslation("expenses");
  const applyMutation = useApplyAdvanceMutation(legalEntityId);
  const eligibleExpensesQuery = useExpensesListQuery(legalEntityId, {
    ...(advance?.employeeId ? { employeeId: advance.employeeId } : {}),
    page: 1,
    pageSize: 100
  }, Boolean(isOpen && advance?.employeeId));
  const eligibleExpenses = (eligibleExpensesQuery.data?.items ?? []).filter(expense =>
    expense.employeeId === advance?.employeeId && ["Submitted", "Approved", "Finalized"].includes(expense.expenseState)
  );

  const [expenseId, setExpenseId] = useState("");
  const [amount, setAmount] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!advance) return;
    setError(null);

    const parsedAmount = parseFloat(amount);
    if (!expenseId.trim()) {
      setError(t("modals.applyAdvance.expenseLabel"));
      return;
    }
    if (isNaN(parsedAmount) || parsedAmount <= 0) {
      setError(t("modals.applyAdvance.amountLabel"));
      return;
    }

    try {
      await applyMutation.mutateAsync({
        id: advance.id,
        request: {
          expenseId: expenseId.trim(),
          amount: parsedAmount
        }
      });
      onClose();
      setExpenseId("");
      setAmount("");
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : t("common.errorTitle");
      setError(message);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open: boolean) => {
        if (!open) onClose();
      }}
      title={t("modals.applyAdvance.title")}
      description={t("modals.applyAdvance.description")}
      footer={
        <>
          <Button variant="secondary" onPress={onClose} isDisabled={applyMutation.isPending}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" form="apply-advance-form" isDisabled={applyMutation.isPending}>
            {applyMutation.isPending ? t("common.loading") : t("modals.applyAdvance.submitButton")}
          </Button>
        </>
      }
    >
      <form id="apply-advance-form" onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error && (
          <div
            role="alert"
            style={{
              padding: "0.75rem",
              backgroundColor: "var(--color-surface-danger, #fef2f2)",
              color: "var(--color-status-danger, #dc2626)",
              borderRadius: "var(--radius-md, 0.5rem)",
              fontSize: "0.875rem"
            }}
          >
            {error}
          </div>
        )}

        <Select
          label={t("modals.applyAdvance.expenseLabel")}
          placeholder={t("modals.applyAdvance.expensePlaceholder")}
          selectedKey={expenseId || null}
          onSelectionChange={(key) => setExpenseId(key ? String(key) : "")}
          options={eligibleExpenses.map(expense => ({
            id: expense.id,
            label: `${expense.merchantName} · ${expense.expenseDate}`
          }))}
          isDisabled={eligibleExpensesQuery.isPending || eligibleExpensesQuery.isError}
          isRequired
        />
        {eligibleExpensesQuery.isPending && <p role="status">{t("common.loading")}</p>}
        {eligibleExpensesQuery.isError && <div role="alert" style={{ color: "var(--color-status-danger, #dc2626)" }}>
          {t("common.errorTitle")} <Button variant="secondary" type="button" onPress={() => void eligibleExpensesQuery.refetch()}>{t("common.retry")}</Button>
        </div>}
        {eligibleExpensesQuery.isSuccess && eligibleExpenses.length === 0 && <p role="status">{t("modals.applyAdvance.noEligibleExpenses")}</p>}

        <TextField
          label={t("modals.applyAdvance.amountLabel")}
          type="number"
          value={amount}
          onChange={setAmount}
          isRequired
        />
      </form>
    </Dialog>
  );
}

export interface ReturnAdvanceModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly advance: BusinessAdvanceDto | null;
}

export function ReturnAdvanceModal({
  isOpen,
  onClose,
  legalEntityId,
  advance
}: ReturnAdvanceModalProps): React.JSX.Element {
  const { t } = useTranslation("expenses");
  const returnMutation = useReturnAdvanceMutation(legalEntityId);

  const [amount, setAmount] = useState("");
  const [paymentAccountId, setPaymentAccountId] = useState("");
  const [paymentDate, setPaymentDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [postingDate, setPostingDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [error, setError] = useState<string | null>(null);
  const accountsQuery = usePaymentAccounts(legalEntityId, undefined, isOpen);

  React.useEffect(() => {
    if (advance) {
      setAmount(String(advance.issuedAmount - advance.appliedAmount - advance.returnedAmount - advance.writtenOffAmount));
      setPaymentAccountId("");
      setPaymentDate(new Date().toISOString().slice(0, 10));
      setPostingDate(new Date().toISOString().slice(0, 10));
    }
  }, [advance?.id, advance?.version]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!advance) return;
    setError(null);

    const parsedAmount = parseFloat(amount);
    if (isNaN(parsedAmount) || parsedAmount <= 0) {
      setError(t("modals.returnAdvance.amountLabel"));
      return;
    }
    if (!paymentAccountId) {
      setError(t("modals.returnAdvance.accountLabel"));
      return;
    }

    try {
      await returnMutation.mutateAsync({
        id: advance.id,
        request: {
          paymentAccountId,
          method: "BankTransfer",
          amount: parsedAmount,
          paymentDate,
          postingDate,
          version: advance.version,
          idempotencyKey: `expenses-advance-return:${advance.id}:v${advance.version}`
        }
      });
      onClose();
      setAmount("");
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : t("common.errorTitle");
      setError(message);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open: boolean) => {
        if (!open) onClose();
      }}
      title={t("modals.returnAdvance.title")}
      description={t("modals.returnAdvance.description")}
      footer={
        <>
          <Button variant="secondary" onPress={onClose} isDisabled={returnMutation.isPending}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" form="return-advance-form" isDisabled={returnMutation.isPending || !paymentAccountId}>
            {returnMutation.isPending ? t("common.loading") : t("modals.returnAdvance.submitButton")}
          </Button>
        </>
      }
    >
      <form id="return-advance-form" onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error && (
          <div
            role="alert"
            style={{
              padding: "0.75rem",
              backgroundColor: "var(--color-surface-danger, #fef2f2)",
              color: "var(--color-status-danger, #dc2626)",
              borderRadius: "var(--radius-md, 0.5rem)",
              fontSize: "0.875rem"
            }}
          >
            {error}
          </div>
        )}

        <TextField
          label={t("modals.returnAdvance.amountLabel")}
          type="number"
          value={amount}
          onChange={setAmount}
          isRequired
        />
        <AccountPicker
          accounts={accountsQuery.data ?? []}
          selectedId={paymentAccountId}
          onSelect={(account) => setPaymentAccountId(account?.id ?? "")}
          label={t("modals.returnAdvance.accountLabel")}
          filterType="Bank"
          filterCurrency={advance?.currencyCode}
          isRequired
          disabled={accountsQuery.isLoading || returnMutation.isPending}
        />
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "1rem" }}>
          <TextField label={t("modals.returnAdvance.paymentDateLabel")} type="date" value={paymentDate} onChange={setPaymentDate} isRequired />
          <TextField label={t("modals.returnAdvance.postingDateLabel")} type="date" value={postingDate} onChange={setPostingDate} isRequired />
        </div>
      </form>
    </Dialog>
  );
}

export interface WriteOffAdvanceModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly advance: BusinessAdvanceDto | null;
}

export function WriteOffAdvanceModal({
  isOpen,
  onClose,
  legalEntityId,
  advance
}: WriteOffAdvanceModalProps): React.JSX.Element {
  const { t } = useTranslation("expenses");
  const writeOffMutation = useRequestAdvanceWriteOffMutation(legalEntityId);

  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!advance) return;
    setError(null);

    const parsedAmount = parseFloat(amount);
    if (isNaN(parsedAmount) || parsedAmount <= 0) {
      setError(t("modals.writeOffAdvance.amountLabel"));
      return;
    }
    if (!reason.trim()) {
      setError(t("modals.writeOffAdvance.reasonLabel"));
      return;
    }

    try {
      await writeOffMutation.mutateAsync({
        id: advance.id,
        request: {
          amount: parsedAmount,
          reason: reason.trim(),
          version: advance.version
        }
      });
      onClose();
      setAmount("");
      setReason("");
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : t("common.errorTitle");
      setError(message);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open: boolean) => {
        if (!open) onClose();
      }}
      title={t("modals.writeOffAdvance.title")}
      description={t("modals.writeOffAdvance.description")}
      footer={
        <>
          <Button variant="secondary" onPress={onClose} isDisabled={writeOffMutation.isPending}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" form="write-off-advance-form" isDisabled={writeOffMutation.isPending}>
            {writeOffMutation.isPending ? t("common.loading") : t("modals.writeOffAdvance.submitButton")}
          </Button>
        </>
      }
    >
      <form id="write-off-advance-form" onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error && (
          <div
            role="alert"
            style={{
              padding: "0.75rem",
              backgroundColor: "var(--color-surface-danger, #fef2f2)",
              color: "var(--color-status-danger, #dc2626)",
              borderRadius: "var(--radius-md, 0.5rem)",
              fontSize: "0.875rem"
            }}
          >
            {error}
          </div>
        )}

        <TextField
          label={t("modals.writeOffAdvance.amountLabel")}
          type="number"
          value={amount}
          onChange={setAmount}
          isRequired
        />

        <TextField
          label={t("modals.writeOffAdvance.reasonLabel")}
          value={reason}
          onChange={setReason}
          isRequired
        />
      </form>
    </Dialog>
  );
}
