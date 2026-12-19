import React, { useEffect, useState } from "react";
import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useNavigate, useOutletContext } from "react-router-dom";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../../components/primitives/table.tsx";
import { MoneyDisplay } from "../../../../components/fields/money-display.tsx";
import { LocalDateDisplay } from "../../../../components/fields/local-date-display.tsx";
import { PurchasingStatusBadge } from "../../components/purchasing-status-badge.tsx";
import { PurchasingSupplierDisplay } from "../../components/purchasing-supplier-display.tsx";
import { PurchasingProductDisplay } from "../../components/purchasing-product-display.tsx";
import { catalogApi } from "../../../catalog/public.ts";
import { formatPoNumber, toMoneyVal, generateIdempotencyKey, isReceiptEligibleLine } from "../../utils.ts";
import { mapPurchasingError } from "../../services/purchasing-error-map.ts";
import {
  useApprovePurchaseOrderMutation,
  useIssuePurchaseOrderMutation,
  useRejectPurchaseOrderMutation,
  useCancelRemainingPurchaseOrderMutation,
  useCreateSupplierInvoiceMutation,
  useApproveAndBillMutation
} from "../../hooks/use-purchasing-queries.ts";
import { AmendPurchaseOrderModal } from "./amend-purchase-order-modal.tsx";
import { CancelRemainingModal } from "./cancel-remaining-modal.tsx";
import { CloseShortModal } from "./close-short-modal.tsx";
import { BusinessDocumentPrintDialog } from "../../../../components/printing/business-document-print-dialog.tsx";
import { multiplyDecimalStrings } from "../../../../components/formatting/decimal-parser.ts";
import { usePartyRecord } from "../../../directory/public.ts";
import type { PurchaseOrderView } from "../../types.ts";
import type { WorkspaceOutletContext } from "../../../../app/router/route-contract.ts";

const DEFAULT_UOM = "EA";

export interface PurchaseOrderDetailModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly order: PurchaseOrderView | null;
  readonly isLoading?: boolean | undefined;
  readonly onUpdated?: () => void;
  readonly hasPriceReadPermission?: boolean | undefined;
  readonly hasPriceOverridePermission?: boolean | undefined;
  readonly isInventoryCapabilityActive?: boolean | undefined;
  readonly isMatchingCapabilityActive?: boolean | undefined;
  readonly isReturnsCapabilityActive?: boolean | undefined;
  readonly onOpenReceive?: (order: PurchaseOrderView) => void;
  readonly onOpenReceiveAndBill?: (order: PurchaseOrderView) => void;
  readonly onOpenMatch?: (order: PurchaseOrderView) => void;
  readonly onOpenReturn?: (order: PurchaseOrderView) => void;
  readonly createdInvoiceRef?: string | null | undefined;
}

export function PurchaseOrderDetailModal({
  isOpen,
  onClose,
  order,
  isLoading = false,
  onUpdated,
  hasPriceReadPermission = true,
  hasPriceOverridePermission = true,
  isInventoryCapabilityActive = true,
  isMatchingCapabilityActive = true,
  isReturnsCapabilityActive = true,
  onOpenReceive,
  onOpenReceiveAndBill,
  onOpenMatch,
  onOpenReturn,
  createdInvoiceRef
}: PurchaseOrderDetailModalProps): React.JSX.Element {
  const { t, i18n } = useTranslation("purchasing");
  const navigate = useNavigate();
  const workspace = useOutletContext<WorkspaceOutletContext>();
  const { tenantId, legalEntityName } = workspace;
  const partyQuery = usePartyRecord(order?.supplierPartyId ?? "", { tenantId, entityId: order?.legalEntityId });
  const variantIds = useMemo(
    () => [...new Set((order?.lines ?? []).flatMap((line) => line.productVariantId ? [line.productVariantId] : []))].sort(),
    [order?.lines]
  );
  const { data: catalogIdentities = [] } = useQuery({
    queryKey: ["purchasing", "catalog-identities", order?.legalEntityId, variantIds],
    queryFn: () => catalogApi.resolveBatch(variantIds, order?.legalEntityId),
    enabled: Boolean(order?.legalEntityId && variantIds.length > 0),
    staleTime: 5 * 60_000,
    retry: false
  });
  const catalogIdentityByVariant = useMemo(
    () => new Map(catalogIdentities.map((identity) => [identity.variantId, identity])),
    [catalogIdentities]
  );
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [printOpen, setPrintOpen] = useState(false);

  // Sub-modal states
  const [isAmendOpen, setIsAmendOpen] = useState(false);
  const [isCancelRemainingOpen, setIsCancelRemainingOpen] = useState(false);
  const [isCloseShortOpen, setIsCloseShortOpen] = useState(false);
  const linkedSupplierInvoiceId = workspace.permissions?.hasPermission("purchasing.invoice.view_link")
    ? createdInvoiceRef ?? order?.linkedSupplierInvoiceIds?.[0] ?? null
    : null;
  const [localInvoiceId, setLocalInvoiceId] = useState<string | null>(linkedSupplierInvoiceId);
  useEffect(() => setLocalInvoiceId(linkedSupplierInvoiceId), [linkedSupplierInvoiceId]);
  const [localApproved, setLocalApproved] = useState(false);

  const approveMutation = useApprovePurchaseOrderMutation(order?.legalEntityId ?? "", order?.id ?? "");
  const issueMutation = useIssuePurchaseOrderMutation(order?.legalEntityId ?? "", order?.id ?? "");
  const rejectMutation = useRejectPurchaseOrderMutation(order?.legalEntityId ?? "", order?.id ?? "");
  const createInvoiceMutation = useCreateSupplierInvoiceMutation(order?.legalEntityId ?? "", order?.id ?? "");
  const approveAndBillMutation = useApproveAndBillMutation(order?.legalEntityId ?? "", order?.id ?? "");

  if (isLoading) {
    return (
      <Dialog isOpen={isOpen} onClose={onClose} title={t("orders.detailTitle")}>
        <div style={{ padding: "3rem", textAlign: "center", color: "var(--color-content-muted)" }}>
          {t("common.loading", "جارٍ التحميل...")}
        </div>
      </Dialog>
    );
  }

  if (!order) return <></>;

  const poNumber = formatPoNumber(order.documentNumber, t("orders.unnumbered"));
  const isDraft = !localApproved && (order.state === "Draft" || order.state === "PendingApproval");
  const isAwaitingApproval = order.state === "PendingApproval" && order.approvalState === "Pending";
  const isIssuableDraft = order.state === "Draft" && order.approvalState === "NotRequired";
  const canApprove = workspace.permissions?.hasPermission("purchasing.po.approve") ?? false;
  const canIssue = workspace.permissions?.hasPermission("purchasing.po.create") ?? false;
  const isApproved = localApproved || order.state === "Approved" || order.state === "Open" || order.state === "PartiallyCompleted";
  const isFullyInvoiced = order.invoicingState === "Invoiced";
  const isFullyReceived = order.receiptState === "Received";
  const hasPhysicalLines = order.lines.some(isReceiptEligibleLine);

  const handleApprove = async () => {
    try {
      await approveMutation.mutateAsync({
        version: order.version,
        idempotencyKey: generateIdempotencyKey("approve"),
        reason: "Manager approval"
      });
      setLocalApproved(true);
      if (onUpdated) onUpdated();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const handleIssue = async () => {
    try {
      await issueMutation.mutateAsync({
        version: order.version,
        idempotencyKey: generateIdempotencyKey("issue"),
        reason: "Issued by authorized purchasing user"
      });
      onUpdated?.();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const handleReject = async () => {
    try {
      await rejectMutation.mutateAsync({
        version: order.version,
        idempotencyKey: generateIdempotencyKey("reject"),
        reason: "Purchase order rejected"
      });
      if (onUpdated) onUpdated();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const handleCreateSupplierInvoice = async () => {
    try {
      const invoiceId = await createInvoiceMutation.mutateAsync({
        version: order.version,
        idempotencyKey: generateIdempotencyKey("inv"),
        documentDate: order.orderDate,
        postingDate: order.orderDate,
        taxDate: order.orderDate,
        supplierInvoiceNumber: null
      });
      setLocalInvoiceId(invoiceId);
      if (onUpdated) onUpdated();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const handleApproveAndBill = async () => {
    try {
      const idempotencyKey = generateIdempotencyKey("app-bill");
      const invoiceId = await approveAndBillMutation.mutateAsync({
        approval: {
          version: order.version,
          idempotencyKey,
          reason: "Approve and bill immediate purchase"
        },
        invoice: {
          version: order.version,
          idempotencyKey,
          documentDate: order.orderDate,
          postingDate: order.orderDate,
          taxDate: order.orderDate,
          supplierInvoiceNumber: null
        }
      });
      setLocalInvoiceId(invoiceId);
      if (onUpdated) onUpdated();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => { if (!open) onClose(); }} title={`${t("orders.detailTitle")} — ${poNumber}`} size="wide">
      <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem", maxWidth: "100%", width: "100%" }}>
        {errorMessage && (
          <div
            role="alert"
            style={{
              padding: "0.75rem 1rem",
              borderRadius: "var(--radius-md)",
              backgroundColor: "var(--color-status-danger-light, #fef2f2)",
              color: "var(--color-status-danger, #dc2626)",
              border: "1px solid #fecaca",
              fontSize: "0.875rem"
            }}
          >
            {errorMessage}
          </div>
        )}

        {/* 360-Degree Header Card */}
        <div
          style={{
            backgroundColor: "var(--color-surface-subtle, #f8fafc)",
            border: "1px solid var(--color-border-default, #cbd5e1)",
            borderRadius: "var(--radius-lg, 0.75rem)",
            padding: "1.25rem 1.5rem",
            display: "flex",
            flexDirection: "column",
            gap: "1rem"
          }}
        >
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", flexWrap: "wrap", gap: "1rem" }}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.25rem" }}>
              <span style={{ fontSize: "1.25rem", fontWeight: 700, color: "var(--color-brand-primary)" }}>
                {poNumber}
              </span>
              <PurchasingSupplierDisplay supplierPartyId={order.supplierPartyId} showCode showTaxNumber showPhone />
            </div>

            <div style={{ display: "flex", flexDirection: "column", alignItems: "flex-end", gap: "0.25rem" }}>
              <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                {t("orders.orderDate")}: <LocalDateDisplay value={order.orderDate} />
              </span>
              {hasPriceReadPermission && (
                <div style={{ display: "flex", alignItems: "baseline", gap: "0.5rem" }}>
                  <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                    {t("orders.commercialCommitment")}:
                  </span>
                  <span style={{ fontSize: "1.25rem", fontWeight: 700, color: "var(--color-content-primary)" }}>
                    <MoneyDisplay value={toMoneyVal(order.netTotal, order.currencyCode)} />
                  </span>
                </div>
              )}
            </div>
          </div>

          {/* Independent Domain States */}
          <div style={{ display: "flex", flexWrap: "wrap", gap: "0.75rem", alignItems: "center", borderTop: "1px solid var(--color-border-default)", paddingTop: "0.75rem" }}>
            <div style={{ display: "flex", alignItems: "center", gap: "0.375rem" }}>
              <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-content-muted)" }}>
                {t("orders.commercialState")}:
              </span>
              <PurchasingStatusBadge state={localApproved ? "Approved" : order.state} kind="commercial" />
            </div>

            <div style={{ display: "flex", alignItems: "center", gap: "0.375rem" }}>
              <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-content-muted)" }}>
                {t("orders.approvalState")}:
              </span>
              <PurchasingStatusBadge state={order.approvalState} kind="approval" />
            </div>

            <div style={{ display: "flex", alignItems: "center", gap: "0.375rem" }}>
              <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-content-muted)" }}>
                {t("orders.receiptState")}:
              </span>
              <PurchasingStatusBadge state={order.receiptState} kind="receipt" />
            </div>

            <div style={{ display: "flex", alignItems: "center", gap: "0.375rem" }}>
              <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-content-muted)" }}>
                {t("orders.invoicingState")}:
              </span>
              <PurchasingStatusBadge state={order.invoicingState} kind="invoicing" />
            </div>

            {isMatchingCapabilityActive && order.matchingState && (
              <div style={{ display: "flex", alignItems: "center", gap: "0.375rem" }}>
                <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-content-muted)" }}>
                  {t("orders.matchingState")}:
                </span>
                <PurchasingStatusBadge state={order.matchingState} kind="matching" />
              </div>
            )}
          </div>
        </div>

        {/* Action Toolbar */}
        <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem", alignItems: "center" }}>
          {hasPriceReadPermission && <Button variant="secondary" onPress={() => setPrintOpen(true)} type="button">{t("orders.printOrder", { defaultValue: "Print purchase order" })}</Button>}
          {isIssuableDraft && canIssue && (
            <Button variant="primary" onPress={handleIssue} type="button" disabled={issueMutation.isPending}>
              {t("orders.issue")}
            </Button>
          )}
          {isAwaitingApproval && canApprove && (
            <>
              <Button variant="primary" onPress={handleApprove} type="button" disabled={approveMutation.isPending}>
                {t("orders.approve")}
              </Button>
              <Button variant="primary" onPress={handleApproveAndBill} type="button">
                {t("orders.approveAndBill")}
              </Button>
              <Button variant="secondary" onPress={handleReject} type="button">
                {t("orders.reject")}
              </Button>
            </>
          )}

          {isApproved && (
            <>
              <Button variant="secondary" onPress={() => setIsAmendOpen(true)} type="button">
                {t("orders.amend")}
              </Button>

              {!isFullyInvoiced && (
                <Button variant="primary" onPress={handleCreateSupplierInvoice} type="button">
                  {t("orders.createSupplierInvoice")}
                </Button>
              )}

              {isInventoryCapabilityActive && hasPhysicalLines && !isFullyReceived && onOpenReceive && (
                <Button variant="secondary" onPress={() => onOpenReceive(order)} type="button">
                  {t("orders.receiveStock")}
                </Button>
              )}

              {isInventoryCapabilityActive && hasPhysicalLines && !isFullyReceived && !isFullyInvoiced && onOpenReceiveAndBill && (
                <Button variant="primary" onPress={() => onOpenReceiveAndBill(order)} type="button">
                  {t("orders.receiveAndBill")}
                </Button>
              )}

              {isMatchingCapabilityActive && onOpenMatch && (
                <Button variant="secondary" onPress={() => onOpenMatch(order)} type="button">
                  {t("orders.matchInvoice")}
                </Button>
              )}

              {isReturnsCapabilityActive && onOpenReturn && (
                <Button variant="secondary" onPress={() => onOpenReturn(order)} type="button">
                  {t("orders.createReturn")}
                </Button>
              )}

              {!isFullyReceived && (
                <>
                  <Button variant="secondary" onPress={() => setIsCancelRemainingOpen(true)} type="button">
                    {t("orders.cancelRemaining")}
                  </Button>
                  <Button variant="secondary" onPress={() => setIsCloseShortOpen(true)} type="button">
                    {t("orders.closeShort")}
                  </Button>
                </>
              )}
            </>
          )}
        </div>

        {localInvoiceId && (
          <div
            data-testid="linked-supplier-invoice"
            style={{
              display: "flex",
              alignItems: "center",
              justifyContent: "space-between",
              padding: "0.875rem 1.25rem",
              backgroundColor: "var(--color-brand-primary-light, #eff6ff)",
              border: "1px solid var(--color-brand-primary, #1d4ed8)",
              borderRadius: "var(--radius-md)",
              flexWrap: "wrap",
              gap: "0.75rem"
            }}
          >
            <div style={{ display: "flex", flexDirection: "column", gap: "0.125rem" }}>
              <span style={{ fontSize: "0.75rem", fontWeight: 600, color: "var(--color-brand-primary)" }}>
                {t("orders.linkedSupplierInvoice")}
              </span>
              <span style={{ fontSize: "0.9375rem", fontWeight: 700, color: "var(--color-content-primary)", fontFamily: "monospace" }}>
                {order.linkedSupplierInvoiceIds?.includes(localInvoiceId) ? t("orders.linkedInvoiceExistingNote") : t("orders.linkedInvoiceCreatedNote")}
              </span>
            </div>
            <Button variant="primary" onPress={() => navigate(`/invoicing/supplier-invoices/${encodeURIComponent(localInvoiceId)}`)} type="button">
              {t("orders.viewSupplierInvoice")}
            </Button>
          </div>
        )}

        {/* Lines Table */}
        <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
          <h3 style={{ margin: 0, fontSize: "1rem", fontWeight: 700, color: "var(--color-content-primary)" }}>
            {t("orders.lines")}
          </h3>

          <div style={{ overflowX: "auto", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)" }}>
            <Table aria-label={t("orders.lines")} style={{ minWidth: "1100px" }}>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("orders.sequence")}</TableHead>
                  <TableHead>{t("orders.lineDescription")}</TableHead>
                  <TableHead>{t("orders.orderedQuantity")}</TableHead>
                  <TableHead>{t("orders.receivedQuantity")}</TableHead>
                  <TableHead>{t("orders.invoicedQuantity")}</TableHead>
                  <TableHead>{t("orders.remainingQuantity")}</TableHead>
                  {hasPriceReadPermission && <TableHead>{t("orders.buyPrice")}</TableHead>}
                  {hasPriceReadPermission && <TableHead>{t("orders.lineTotal")}</TableHead>}
                </TableRow>
              </TableHeader>
              <TableBody>
                {order.lines.map((line, idx) => {
                  const lineUom = line.unitCode || DEFAULT_UOM;
                  const invoicedQty = line.invoicedQuantity;
                  const remaining = Math.max(0, line.orderedQuantity - line.receivedQuantity - line.cancelledQuantity - line.closedShortQuantity);
                  return (
                    <TableRow key={line.id}>
                      <TableCell>{idx + 1}</TableCell>
                      <TableCell style={{ minWidth: 0, overflowWrap: "anywhere", wordBreak: "break-word" }}>
                        <PurchasingProductDisplay
                          variantId={line.productVariantId}
                          description={line.description}
                          authoritativeSku={catalogIdentityByVariant.get(line.productVariantId ?? "")?.sku ?? null}
                          authoritativeUom={lineUom}
                        />
                      </TableCell>
                      <TableCell style={{ width: "280px", minWidth: "280px" }}>
                        <strong>{line.orderedQuantity}</strong> {lineUom}
                      </TableCell>
                      <TableCell>
                        <span style={{ color: line.receivedQuantity > 0 ? "var(--color-status-success)" : "var(--color-content-muted)" }}>
                          {line.receivedQuantity}
                        </span>
                      </TableCell>
                      <TableCell>
                        <span style={{ color: invoicedQty > 0 ? "var(--color-brand-primary)" : "var(--color-content-muted)" }}>
                          {invoicedQty}
                        </span>
                      </TableCell>
                      <TableCell>{remaining}</TableCell>
                      {hasPriceReadPermission && (
                        <TableCell>
                          <MoneyDisplay value={toMoneyVal(line.unitPrice, order.currencyCode)} />
                        </TableCell>
                      )}
                      {hasPriceReadPermission && (
                        <TableCell>
                          <strong>
                            <MoneyDisplay value={toMoneyVal(line.orderedQuantity * line.unitPrice, order.currencyCode)} />
                          </strong>
                        </TableCell>
                      )}
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </div>
        </div>

        {/* Linked Goods Receipts History */}
        {order.lines.some((l) => l.receivedQuantity > 0) && (
          <div
            style={{
              display: "flex",
              flexDirection: "column",
              gap: "0.5rem",
              backgroundColor: "var(--color-surface-subtle, #f8fafc)",
              border: "1px solid var(--color-border-default)",
              borderRadius: "var(--radius-md)",
              padding: "1rem"
            }}
          >
            <span style={{ fontSize: "0.875rem", fontWeight: 700, color: "var(--color-content-primary)" }}>
              {t("orders.receiptHistory")}
            </span>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.375rem", fontSize: "0.8125rem" }}>
              <div style={{ display: "flex", justifyContent: "space-between", padding: "0.375rem 0.5rem", backgroundColor: "var(--color-surface-card)", borderRadius: "0.25rem" }}>
                <span>{t("orders.receivedQuantity")}: <strong>{order.lines.reduce((s, l) => s + l.receivedQuantity, 0)}</strong></span>
              </div>
            </div>
          </div>
        )}

        {/* Landed Cost Context Seam (Read-Only) */}
        {order.lines.some((l) => l.receivedQuantity > 0) && (
          <div
            style={{
              display: "flex",
              flexDirection: "column",
              gap: "0.5rem",
              backgroundColor: "var(--color-surface-subtle, #f8fafc)",
              border: "1px solid var(--color-border-default)",
              borderRadius: "var(--radius-md)",
              padding: "1rem"
            }}
          >
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
              <span style={{ fontSize: "0.875rem", fontWeight: 700, color: "var(--color-content-primary)" }}>
                {t("orders.landedCostContext")}
              </span>
              <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                {t("orders.landedCostReadOnlySeam")}
              </span>
            </div>
            <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
              {t("orders.landedCostExplanation")}
            </div>
          </div>
        )}

        {/* Footer Actions */}
        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", borderTop: "1px solid var(--color-border-default)", paddingTop: "1rem" }}>
          <Button variant="secondary" onPress={onClose} type="button">
            {t("common.close")}
          </Button>
        </div>
      </div>

      {/* Sub-modals */}
      <AmendPurchaseOrderModal
        isOpen={isAmendOpen}
        onClose={() => setIsAmendOpen(false)}
        order={order}
        onAmended={() => {
          setIsAmendOpen(false);
          if (onUpdated) onUpdated();
        }}
      />

      <CancelRemainingModal
        isOpen={isCancelRemainingOpen}
        onClose={() => setIsCancelRemainingOpen(false)}
        order={order}
        onCancelled={() => {
          setIsCancelRemainingOpen(false);
          if (onUpdated) onUpdated();
        }}
      />

      <CloseShortModal
        isOpen={isCloseShortOpen}
        onClose={() => setIsCloseShortOpen(false)}
        order={order}
        onClosedShort={() => {
          setIsCloseShortOpen(false);
          if (onUpdated) onUpdated();
        }}
      />
      {hasPriceReadPermission && <BusinessDocumentPrintDialog
        isOpen={printOpen}
        onClose={() => setPrintOpen(false)}
        title={t("orders.detailTitle")}
        documentNumber={order.documentNumber}
        date={order.orderDate}
        status={t(`status.${order.state}`, { defaultValue: order.state })}
        issuerName={legalEntityName}
        partyLabel={t("orders.supplier")}
        partyName={partyQuery.data?.displayName ?? "—"}
        currencyCode={order.currencyCode}
        lines={order.lines.map((line) => ({ id: line.id, description: line.description, quantity: line.orderedQuantity, unitCode: line.unitCode || DEFAULT_UOM, unitPrice: String(line.unitPrice), amount: multiplyDecimalStrings(String(line.orderedQuantity), String(line.unitPrice)) }))}
        totals={[{ label: t("orders.commercialCommitment"), amount: String(order.netTotal) }]}
        language={i18n.resolvedLanguage?.startsWith("ar") ? "ar" : "en"}
      />}
    </Dialog>
  );
}
