import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { PurchasingProductDisplay } from "../../components/purchasing-product-display.tsx";
import { PurchasingStatusBadge } from "../../components/purchasing-status-badge.tsx";
import { useCreateSupplierReturnMutation, useApproveSupplierReturnMutation, useExecuteSupplierReturnMutation } from "../../hooks/use-purchasing-queries.ts";
import { mapPurchasingError } from "../../services/purchasing-error-map.ts";
import { useWarehouses } from "../../../inventory/public.ts";
import type { PurchaseOrderView } from "../../types.ts";
import { generateIdempotencyKey } from "../../utils.ts";

const DEFAULT_UOM = "EA";

export interface NewSupplierReturnModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly order: PurchaseOrderView;
  readonly onCreated?: (() => void) | undefined;
  readonly canApprove?: boolean;
  readonly canExecute?: boolean;
}

export function NewSupplierReturnModal({
  isOpen,
  onClose,
  order,
  onCreated,
  canApprove = false,
  canExecute = false
}: NewSupplierReturnModalProps): React.JSX.Element {
  const { t } = useTranslation("purchasing");
  const resolution = "PhysicalReturn" as const;
  const [reason, setReason] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [returnId, setReturnId] = useState<string | null>(null);
  const [returnState, setReturnState] = useState<"Draft" | "Approved" | "Executed">("Draft");
  const [returnVersion, setReturnVersion] = useState(1);
  const { data: warehouses = [] } = useWarehouses(order.legalEntityId);

  const [returnQuantities, setReturnQuantities] = useState<Record<string, number>>(() => {
    const init: Record<string, number> = {};
    for (const line of order.lines) {
      const eligible = Math.max(0, line.receivedQuantity);
      init[line.id] = eligible > 0 ? 1 : 0;
    }
    return init;
  });

  const createReturnMutation = useCreateSupplierReturnMutation(order.legalEntityId, order.id);
  const approveReturnMutation = useApproveSupplierReturnMutation(order.legalEntityId);
  const executeReturnMutation = useExecuteSupplierReturnMutation(order.legalEntityId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    if (!reason.trim()) {
      setErrorMessage(t("errors.returnReasonRequired"));
      return;
    }

    const returnableLines = order.lines.filter((line) => line.receivedQuantity > 0 && line.productVariantId && line.unitOfMeasureId && line.isInventoryTracked !== false);
    if (!warehouses.some((warehouse) => warehouse.id === warehouseId && warehouse.status === "Active")) {
      setErrorMessage(t("errors.returnWarehouseRequired"));
      return;
    }
    const linesToReturn = returnableLines
      .filter((line) => (returnQuantities[line.id] ?? 0) > 0)
      .map((l) => ({
        purchaseOrderLineId: l.id,
        quantity: returnQuantities[l.id] ?? 0,
        productVariantId: l.productVariantId ?? null,
        unitOfMeasureId: l.unitOfMeasureId ?? null,
        warehouseId
      }));

    if (linesToReturn.length === 0) {
      setErrorMessage(t("errors.returnLinesRequired"));
      return;
    }
    if (linesToReturn.some((line) => line.quantity > (returnableLines.find((candidate) => candidate.id === line.purchaseOrderLineId)?.receivedQuantity ?? 0))) {
      setErrorMessage(t("errors.returnQuantityExceeded"));
      return;
    }

    try {
      const createdId = await createReturnMutation.mutateAsync({
        version: order.version,
        resolution,
        reason: reason.trim(),
        lines: linesToReturn,
        originalInvoiceId: null,
        idempotencyKey: generateIdempotencyKey("supplier-return")
      });

      setReturnId(createdId);
      setReturnVersion(1);
      setReturnState("Draft");

      if (onCreated) onCreated();
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const approveReturn = async () => {
    if (!returnId || returnState !== "Draft" || !canApprove) return;
    try {
      const version = await approveReturnMutation.mutateAsync({ id: returnId, request: {
        version: returnVersion,
        idempotencyKey: generateIdempotencyKey("supplier-return-approve"),
        reason: reason.trim()
      } });
      setReturnVersion(version);
      setReturnState("Approved");
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  const executeReturn = async () => {
    if (!returnId || returnState !== "Approved" || !canExecute) return;
    try {
      const result = await executeReturnMutation.mutateAsync(returnId);
      setReturnVersion(result.version);
      setReturnState("Executed");
    } catch (err) {
      const mapped = mapPurchasingError(err);
      setErrorMessage(t(mapped.messageKey, { defaultValue: mapped.code }));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => { if (!open) onClose(); }} title={t("returns.newReturnTitle")}>
      <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem", maxWidth: "44rem" }}>
        {errorMessage && (
          <div role="alert" style={{ color: "var(--color-status-danger)", fontSize: "0.875rem" }}>
            {errorMessage}
          </div>
        )}

        {returnId ? (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div
              style={{
                backgroundColor: "var(--color-brand-primary-light, #eff6ff)",
                border: "1px solid var(--color-status-success, #16a34a)",
                borderRadius: "var(--radius-md)",
                padding: "1.25rem",
                display: "flex",
                flexDirection: "column",
                gap: "0.75rem"
              }}
            >
              <h4 style={{ margin: 0, fontSize: "1.125rem", fontWeight: 700, color: "var(--color-status-success)" }}>
                ✓ {t(returnState === "Executed" ? "returns.executedSuccessTitle" : "returns.createdSuccessTitle")}
              </h4>
              <p style={{ margin: 0, fontSize: "0.875rem" }}>
                {t(returnState === "Executed" ? "returns.executedSuccessDesc" : "returns.createdSuccessDesc")}
              </p>
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem", fontSize: "0.875rem", marginTop: "0.5rem" }}>
                <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                  <span>{t("returns.status")}:</span>
                  <PurchasingStatusBadge state={returnState} kind="return" />
                </div>
              </div>
            </div>

            {returnState === "Draft" && canApprove && <Button variant="primary" onPress={() => void approveReturn()} isDisabled={approveReturnMutation.isPending}>
              {t("returns.approveRequest")}
            </Button>}
            {returnState === "Approved" && canExecute && <Button variant="primary" onPress={() => void executeReturn()} isDisabled={executeReturnMutation.isPending}>
              {t("returns.executeReturn")}
            </Button>}

            <div style={{ display: "flex", justifyContent: "flex-end" }}>
              <Button variant="primary" onPress={onClose} type="button">
                {t("common.close")}
              </Button>
            </div>
          </div>
        ) : (
          <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}>
            <div style={{ display: "grid", gridTemplateColumns: "1fr", gap: "1rem" }}>

              <div>
                <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("returns.reason")} *
                </label>
                <input
                  type="text"
                  required
                  value={reason}
                  onChange={(e) => setReason(e.target.value)}
                  placeholder={t("returns.reasonPlaceholder")}
                  style={{
                    width: "100%",
                    padding: "0.5rem",
                    borderRadius: "var(--radius-sm)",
                    border: "1px solid var(--color-border-default)",
                    backgroundColor: "var(--color-surface-card)"
                  }}
                />
              </div>
            </div>
            {/* Lines */}
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <span style={{ fontSize: "0.875rem", fontWeight: 700 }}>{t("returns.itemsToReturn")}:</span>
              {order.lines.filter((line) => line.receivedQuantity > 0 && line.productVariantId && line.unitOfMeasureId && line.isInventoryTracked !== false).map((line) => {
                const lineUom = line.unitCode || DEFAULT_UOM;
                const eligible = Math.max(0, line.receivedQuantity);
                return (
                  <div
                    key={line.id}
                    style={{
                      border: "1px solid var(--color-border-default)",
                      borderRadius: "var(--radius-md)",
                      padding: "0.75rem",
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center"
                    }}
                  >
                    <div>
                      <PurchasingProductDisplay variantId={line.productVariantId} description={line.description} />
                      <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                        {t("returns.receivedEligible")}: <strong>{eligible}</strong> {lineUom}
                      </div>
                    </div>

                    <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                      <label style={{ fontSize: "0.8125rem", fontWeight: 600 }}>{t("returns.returnQuantity")}:</label>
                      <input
                        type="number"
                        min="0"
                        max={eligible || 100}
                        value={returnQuantities[line.id] ?? 0}
                        onChange={(e) => {
                          const val = parseFloat(e.target.value) || 0;
                          setReturnQuantities((prev) => ({ ...prev, [line.id]: val }));
                        }}
                        style={{
                          width: "6rem",
                          padding: "0.375rem",
                          borderRadius: "var(--radius-sm)",
                          border: "1px solid var(--color-border-default)",
                          backgroundColor: "var(--color-surface-card)"
                        }}
                      />
                    </div>
                  </div>
                );
              })}
            </div>

            {resolution === "PhysicalReturn" && <label style={{ display: "grid", gap: "0.25rem", fontSize: "0.8125rem", fontWeight: 600 }}>
              {t("returns.returnWarehouse")} *
              <select aria-label={t("returns.returnWarehouse")} value={warehouseId} onChange={(event) => setWarehouseId(event.target.value)} required>
                <option value="">{t("common.select")}</option>
                {warehouses.filter((warehouse) => warehouse.status === "Active").map((warehouse) =>
                  <option key={warehouse.id} value={warehouse.id}>{warehouse.code} · {warehouse.name}</option>)}
              </select>
            </label>}

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", borderTop: "1px solid var(--color-border-default)", paddingTop: "1rem" }}>
              <Button variant="secondary" onPress={onClose} type="button">
                {t("common.cancel")}
              </Button>
              <Button variant="primary" type="submit">
                {t("returns.confirmReturn")}
              </Button>
            </div>
          </form>
        )}
      </div>
    </Dialog>
  );
}
