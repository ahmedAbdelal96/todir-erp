import { useRef, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { generateKey } from "../../../core/api/http-client.ts";
import { useExpenseCategoriesQuery } from "../../expenses/hooks/use-expenses-queries.ts";
import { constructionApi } from "../services/construction-api.ts";
import { useConstructionText } from "./workspace.tsx";
import styles from "../construction.module.css";

export function CashPurchaseDialog({ open, onClose, entityId, siteId, projectId, scopeKey }: {
  open: boolean; onClose: () => void; entityId: string; siteId: string; projectId: string; scopeKey: string;
}) {
  const text = useConstructionText();
  const cache = useQueryClient();
  const categories = useExpenseCategoriesQuery(entityId, open);
  const [merchant, setMerchant] = useState("");
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [amount, setAmount] = useState("");
  const [currency, setCurrency] = useState("");
  const [paymentSource, setPaymentSource] = useState<"CompanyPaid" | "PettyCash">("PettyCash");
  const [categoryVersionId, setCategoryVersionId] = useState("");
  const [purpose, setPurpose] = useState("");
  const key = useRef("");
  const mutation = useMutation({
    mutationFn: () => {
      const category = (categories.data ?? []).find(item => item.publishedVersionId === categoryVersionId && item.status === "Active");
      if (!category || !merchant.trim() || !date || !currency.trim() || !purpose.trim() || !Number.isFinite(Number(amount)) || Number(amount) <= 0) {
        throw new Error("construction.cash_purchase_invalid");
      }
      if (!key.current) key.current = generateKey();
      return constructionApi.createCashPurchase(entityId, siteId, {
        purchaseKind: "ServiceExpense", projectId, categoryVersionId, merchantName: merchant.trim(), expenseDate: date,
        amount: Number(amount), currencyCode: currency.trim().toUpperCase(), paymentSource, businessPurpose: purpose.trim(), idempotencyKey: key.current
      });
    },
    onSuccess: async result => {
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey, "site-expense-links", siteId] });
      if (result.state === "OwnerCreated") resetAndClose();
    }
  });
  const resetAndClose = () => {
    key.current = ""; setMerchant(""); setDate(new Date().toISOString().slice(0, 10)); setAmount(""); setCurrency("");
    setPaymentSource("PettyCash"); setCategoryVersionId(""); setPurpose(""); mutation.reset(); onClose();
  };
  const categoryOptions = (categories.data ?? []).filter(item => item.status === "Active" && item.publishedVersionId)
    .map(item => ({ id: item.publishedVersionId!, label: item.name }));
  const valid = Boolean(merchant.trim() && date && currency.trim().length === 3 && purpose.trim() && categoryVersionId && Number(amount) > 0);
  return <Dialog isOpen={open} onClose={resetAndClose} title={text("actions.recordCashPurchase")} description={text("messages.cashPurchaseServiceOnly")} size="medium"
    footer={<><Button variant="secondary" onPress={resetAndClose} isDisabled={mutation.isPending}>{text("actions.cancel")}</Button>
      <Button variant="primary" onPress={() => mutation.mutate()} isDisabled={!valid || categories.isPending || mutation.isPending}>{text("actions.recordCashPurchase")}</Button></>}>
    <div className={styles.stack}>
      <TextField label={text("fields.merchant")} value={merchant} onChange={setMerchant} isRequired />
      <TextField label={text("fields.occurredOn")} type="date" value={date} onChange={setDate} isRequired />
      <TextField label={text("fields.amount")} type="number" min="0" step="any" value={amount} onChange={setAmount} isRequired />
      <TextField label={text("fields.currencyCode")} value={currency} onChange={setCurrency} isRequired />
      <Select label={text("fields.category")} selectedKey={categoryVersionId || null} onSelectionChange={value => setCategoryVersionId(value == null ? "" : String(value))} options={categoryOptions} isRequired />
      <Select label={text("fields.paymentSource")} selectedKey={paymentSource} onSelectionChange={value => setPaymentSource(value === "CompanyPaid" ? "CompanyPaid" : "PettyCash")}
        options={[{ id: "PettyCash", label: text("choices.PettyCash") }, { id: "CompanyPaid", label: text("choices.CompanyPaid") }]} />
      <TextArea label={text("fields.businessPurpose")} value={purpose} onChange={setPurpose} isRequired />
      {categories.isError && <p role="alert">{text("messages.loadError")}</p>}
      {mutation.isError && <p role="alert">{text("messages.cashPurchaseFailed")}</p>}
      {mutation.data?.state === "NeedsAttention" && <p role="status">{text("messages.cashPurchaseNeedsAttention")}</p>}
    </div>
  </Dialog>;
}
