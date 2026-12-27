import React, { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { generateKey } from "../../../core/api/http-client.ts";
import { useWarehouses } from "../../inventory/hooks/use-inventory-queries.ts";
import { usePurchaseOrderDetail, usePurchaseOrders } from "../../purchasing/hooks/use-purchasing-queries.ts";
import { invoiceApi } from "../../invoicing/services/invoice-api.ts";
import { usePaymentAccounts } from "../../payments/hooks/payment-queries.ts";
import { useExpenseCategoriesQuery } from "../../expenses/hooks/use-expenses-queries.ts";
import { constructionApi } from "../services/construction-api.ts";
import { ConstructionFrame, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { ReferenceLabel } from "../components/reference-label.tsx";
import type { ConstructionSite } from "../types.ts";
import type { PaymentMethod } from "../../payments/types.ts";
import styles from "../construction.module.css";

const methods: PaymentMethod[] = ["Cash", "BankTransfer", "Cheque", "Card", "Wallet", "Other"];

export function ConstructionCashPurchaseWorkspace() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const cache = useQueryClient();
  const [kind, setKind] = useState<"Goods" | "ServiceExpense">("Goods");
  const [purchaseOrderId, setPurchaseOrderId] = useState("");
  const [receiptQuantities, setReceiptQuantities] = useState<Record<string, string>>({});
  const [warehouseId, setWarehouseId] = useState("");
  const [invoiceNumber, setInvoiceNumber] = useState("");
  const [existingInvoiceId, setExistingInvoiceId] = useState("");
  const [paymentAccountId, setPaymentAccountId] = useState("");
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>("BankTransfer");
  const [paymentAmount, setPaymentAmount] = useState("");
  const [merchant, setMerchant] = useState("");
  const [expenseDate, setExpenseDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [serviceAmount, setServiceAmount] = useState("");
  const [currency, setCurrency] = useState("");
  const [paymentSource, setPaymentSource] = useState<"CompanyPaid" | "PettyCash">("PettyCash");
  const [categoryVersionId, setCategoryVersionId] = useState("");
  const [purpose, setPurpose] = useState("");
  const [result, setResult] = useState<CashPurchaseResult | null>(null);
  const key = useRef("");
  const siteQuery = useQuery({ queryKey: ["construction", scopeKey, "site", id], queryFn: () => constructionApi.detail(entityId, "sites", id) });
  const site = siteQuery.data as ConstructionSite | undefined;
  const orders = usePurchaseOrders(entityId, { page: 1, pageSize: 100 });
  const order = usePurchaseOrderDetail(entityId, purchaseOrderId);
  const warehouses = useWarehouses(entityId);
  const accounts = usePaymentAccounts(entityId, undefined, kind === "Goods");
  const categories = useExpenseCategoriesQuery(entityId, kind === "ServiceExpense");
  const invoices = useQuery({
    queryKey: ["construction", scopeKey, "cash-purchase-invoices", order.data?.supplierPartyId],
    queryFn: () => invoiceApi.listSupplierInvoices({ legalEntityId: entityId, partyId: order.data?.supplierPartyId, lifecycle: "Finalized", page: 1, pageSize: 100 }),
    enabled: Boolean(entityId && order.data?.supplierPartyId)
  });
  useEffect(() => {
    if (order.data?.currencyCode) setCurrency(order.data.currencyCode);
    if (order.data?.lines) setReceiptQuantities(Object.fromEntries(order.data.lines.filter(line => line.productVariantId && line.unitOfMeasureId)
      .map(line => [line.id, String(Math.max(0, line.orderedQuantity - line.receivedQuantity))])));
  }, [order.data]);
  const mutation = useMutation({
    mutationFn: () => {
      if (!site?.projectId || !key.current) key.current = generateKey();
      const common = { projectId: site!.projectId, expenseDate, amount: Number(kind === "Goods" ? paymentAmount : serviceAmount), currencyCode: currency.trim().toUpperCase(), businessPurpose: purpose.trim(), idempotencyKey: key.current };
      if (kind === "ServiceExpense") return constructionApi.createCashPurchase(entityId, id, { ...common, purchaseKind: kind,
        categoryVersionId, merchantName: merchant.trim(), paymentSource });
      if (!order.data) throw new Error("construction.purchase_order_required");
      const receiptLines = order.data.lines.filter(line => line.productVariantId && line.unitOfMeasureId && Number(receiptQuantities[line.id]) > 0)
        .map(line => ({ purchaseOrderLineId: line.id, quantity: Number(receiptQuantities[line.id]), warehouseId, locationId: selectedWarehouse?.defaultLocationId ?? null }));
      if (!receiptLines.length || !warehouseId || !invoiceNumber.trim() || !paymentAccountId || !paymentAmount) throw new Error("construction.cash_purchase_required");
      return constructionApi.createCashPurchase(entityId, id, { ...common, purchaseKind: kind, categoryVersionId: null,
        merchantName: "Supplier goods purchase", paymentSource: "SupplierPayment", purchaseOrderId,
        supplierInvoiceNumber: invoiceNumber.trim(), ...(existingInvoiceId ? { supplierInvoiceId: existingInvoiceId } : {}),
        receiptLines, paymentAccountId, paymentMethod, paymentDate: expenseDate });
    },
    onSuccess: async value => {
      setResult(value);
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey, "site-expense-links", id] });
      await cache.invalidateQueries({ queryKey: ["purchasing"] });
      await cache.invalidateQueries({ queryKey: ["payments"] });
    }
  });
  const selectedOrder = order.data;
  const availableOrders = (orders.data?.items ?? []).filter(item => ["Approved", "Sent", "Open", "PartiallyCompleted"].includes(item.state));
  const activeWarehouses = (warehouses.data ?? []).filter(item => item.status === "Active");
  const selectedWarehouse = activeWarehouses.find(item => item.id === warehouseId);
  const activeAccounts = (accounts.data ?? []).filter(item => item.status === "Active");
  const ready = kind === "ServiceExpense"
    ? Boolean(site?.projectId && merchant.trim() && categoryVersionId && purpose.trim() && Number(serviceAmount) > 0 && currency.trim().length === 3)
    : Boolean(site?.projectId && selectedOrder && selectedOrder.projectId === site.projectId && warehouseId && invoiceNumber.trim() && paymentAccountId && Number(paymentAmount) > 0);

  if (siteQuery.isPending) return <ConstructionFrame title={text("actions.recordCashPurchase")}><QueryState loading error={false} retry={() => void siteQuery.refetch()} /></ConstructionFrame>;
  if (siteQuery.isError || !site) return <ConstructionFrame title={text("actions.recordCashPurchase")}><QueryState loading={false} error retry={() => void siteQuery.refetch()} /></ConstructionFrame>;
  return <ConstructionFrame title={text("actions.recordCashPurchase")} actions={<Button variant="secondary" onPress={() => navigate(`/construction/sites/${encodeURIComponent(id)}`)}>{text("actions.cancel")}</Button>}>
    <Surface>
      <div className={styles.stack}>
        <p>{text("messages.cashPurchaseSiteBound")}</p>
        <div><strong>{text("fields.site")}</strong> <bdi>{site.siteCode}</bdi> · {site.displayName}</div>
        <fieldset disabled={Boolean(result) || mutation.isPending || mutation.isError} className={styles.stack}>
        <Select label={text("fields.purchaseKind")} selectedKey={kind} onSelectionChange={value => { setKind(String(value) as typeof kind); setResult(null); key.current = ""; }}
          options={[{ id: "Goods", label: text("choices.Goods") }, { id: "ServiceExpense", label: text("choices.ServicePurchase") }]} />
        {kind === "ServiceExpense" ? <>
          <TextField label={text("fields.merchant")} value={merchant} onChange={setMerchant} isRequired />
          <TextField label={text("fields.occurredOn")} type="date" value={expenseDate} onChange={setExpenseDate} isRequired />
          <TextField label={text("fields.amount")} type="number" min="0" step="0.01" value={serviceAmount} onChange={setServiceAmount} isRequired />
          <TextField label={text("fields.currencyCode")} value={currency} onChange={setCurrency} isRequired />
          <Select label={text("fields.category")} selectedKey={categoryVersionId || null} onSelectionChange={value => setCategoryVersionId(value == null ? "" : String(value))}
            options={(categories.data ?? []).filter(item => item.status === "Active" && item.publishedVersionId && !item.requiresReceipt).map(item => ({ id: item.publishedVersionId!, label: item.name }))} isRequired />
          <Select label={text("fields.paymentSource")} selectedKey={paymentSource} onSelectionChange={value => setPaymentSource(String(value) as typeof paymentSource)}
            options={[{ id: "PettyCash", label: text("choices.PettyCash") }, { id: "CompanyPaid", label: text("choices.CompanyPaid") }]} />
          <TextArea label={text("fields.businessPurpose")} value={purpose} onChange={setPurpose} isRequired />
        </> : <>
          <Select label={text("fields.purchaseOrder")} selectedKey={purchaseOrderId || null} onSelectionChange={value => {
            setPurchaseOrderId(value == null ? "" : String(value)); setExistingInvoiceId(""); setResult(null); key.current = "";
          }} options={availableOrders.map(item => ({ id: item.id, label: `${item.orderDate} · ${item.lines?.[0]?.description ?? text("choices.PurchaseOrder")} · ${item.netTotal} ${item.currencyCode}` }))} isRequired />
          {selectedOrder ? <div className={styles.stack}>
            <p>{text("fields.supplier")}: <ReferenceLabel kind="parties" id={selectedOrder.supplierPartyId} /></p>
            {order.isError ? <p role="alert">{text("messages.loadError")}</p> : null}
            {selectedOrder.lines.filter(line => line.productVariantId && line.unitOfMeasureId).map(line => <TextField key={line.id}
              label={`${line.description} · ${text("fields.quantity")} (${Math.max(0, line.orderedQuantity - line.receivedQuantity)} ${line.unitCode ?? ""})`}
              type="number" min="0" max={Math.max(0, line.orderedQuantity - line.receivedQuantity)} step="any"
              value={receiptQuantities[line.id] ?? "0"} onChange={value => setReceiptQuantities(current => ({ ...current, [line.id]: value }))} />)}
            <Select label={text("fields.receivingWarehouse")} selectedKey={warehouseId || null} onSelectionChange={value => setWarehouseId(value == null ? "" : String(value))}
              options={activeWarehouses.map(item => ({ id: item.id, label: item.name }))} isRequired />
            <TextField label={text("fields.supplierInvoiceNumber")} value={invoiceNumber} onChange={setInvoiceNumber} isRequired />
            <Select label={text("fields.existingSupplierInvoice")} selectedKey={existingInvoiceId || null} onSelectionChange={value => setExistingInvoiceId(value == null ? "" : String(value))}
              options={[{ id: "", label: text("choices.createSupplierInvoice") }, ...(invoices.data?.items ?? []).filter(item => item.currencyCode === selectedOrder.currencyCode).map(item => ({ id: item.id, label: `${item.documentNumber ?? item.documentDate} · ${item.total ?? ""} ${item.currencyCode}` }))]} />
            <TextField label={text("fields.paymentAmount")} type="number" min="0" step="0.01" value={paymentAmount} onChange={setPaymentAmount} isRequired />
            <Select label={text("fields.paymentAccount")} selectedKey={paymentAccountId || null} onSelectionChange={value => setPaymentAccountId(value == null ? "" : String(value))}
              options={activeAccounts.map(item => ({ id: item.id, label: `${item.name} · ${item.currencyCode ?? text("messages.noValue")}` }))} isRequired />
            <Select label={text("fields.paymentMethod")} selectedKey={paymentMethod} onSelectionChange={value => setPaymentMethod(String(value) as PaymentMethod)}
              options={methods.map(method => ({ id: method, label: text(`choices.paymentMethod${method}`) }))} />
            <TextField label={text("fields.paymentDate")} type="date" value={expenseDate} onChange={setExpenseDate} isRequired />
          </div> : null}
        </>}
        </fieldset>
        {result ? <section aria-live="polite" className={styles.stack}>
          <h2>{text("fields.purchaseOutcome")}</h2>
          <p><strong>{text("fields.state")}:</strong> {text(`cashPurchaseStates.${result.state}`)}</p>
          {result.expenseId ? <p>{text("fields.expenseState")}: {result.expenseState}</p> : null}
          {result.purchaseOrderId ? <p>{text("fields.purchaseOrder")} · {selectedOrder?.orderDate} · {selectedOrder?.lines[0]?.description ?? text("messages.noValue")}</p> : null}
          {result.receiptIds?.length ? <p>{text("fields.receiptState")} · {result.receiptIds.length}</p> : null}
          {result.supplierInvoiceId ? <p>{text("fields.supplierInvoiceState")}: {result.invoiceState}</p> : null}
          {result.paymentId ? <p>{text("fields.paymentState")}: {text(`paymentApplicationStates.${result.paymentApplicationState ?? "Pending"}`)} ({result.paymentState})</p> : null}
          {result.attentionCode ? <p role="status">{text("messages.cashPurchaseNeedsAttention")}</p> : null}
        </section> : null}
        {mutation.isError ? <p role="alert">{text("messages.cashPurchaseFailed")}</p> : null}
        {orders.isError && kind === "Goods" ? <p role="alert">{text("messages.loadError")}</p> : null}
        {kind === "Goods" && warehouses.isError ? <p role="alert">{text("messages.loadError")}</p> : null}
        {kind === "Goods" && accounts.isError ? <p role="alert">{text("messages.loadError")}</p> : null}
        <div className={styles.actions}>
          <Button variant="primary" isDisabled={!ready || mutation.isPending || orders.isPending || (kind === "Goods" && (warehouses.isPending || accounts.isPending))}
            onPress={() => mutation.mutate()}>{mutation.isPending ? text("messages.saving") : text(result ? "actions.retry" : "actions.recordCashPurchase")}</Button>
          <Link to={`/construction/sites/${encodeURIComponent(id)}`}>{text("actions.back")}</Link>
        </div>
      </div>
    </Surface>
  </ConstructionFrame>;
}

interface CashPurchaseResult {
  idempotencyKey: string; state: string; expenseId: string | null; expenseState: string | null;
  siteExpenseLinkId: string | null; amount: number; currencyCode: string; attentionCode: string | null;
  purchaseOrderId?: string | null; receiptIds?: string[] | null; supplierInvoiceId?: string | null;
  invoiceState?: string | null; paymentId?: string | null; paymentState?: string | null; paymentApplicationState?: string | null;
}
