import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useInventoryMutations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import type { Warehouse } from "../../types.ts";

interface ReservationRecoverySnapshot {
  readonly legalEntityId: string;
  readonly sourceDocumentId: string;
  readonly sourceLineId: string;
  readonly idempotencyKey: string;
  readonly productVariantId: string;
  readonly warehouseId: string;
  readonly quantity: string;
  readonly submitted: true;
}

function reservationRecoveryKey(legalEntityId: string): string {
  return `erp.draft.inventory.reservation:${legalEntityId}`;
}

function readReservationRecovery(legalEntityId: string): ReservationRecoverySnapshot | null {
  try {
    const raw = sessionStorage.getItem(reservationRecoveryKey(legalEntityId));
    if (!raw) return null;
    const value = JSON.parse(raw) as Partial<ReservationRecoverySnapshot>;
    if (value.legalEntityId !== legalEntityId || typeof value.sourceDocumentId !== "string"
      || typeof value.sourceLineId !== "string" || typeof value.idempotencyKey !== "string"
      || typeof value.productVariantId !== "string" || typeof value.warehouseId !== "string"
      || typeof value.quantity !== "string" || value.submitted !== true) return null;
    return value as ReservationRecoverySnapshot;
  } catch { return null; }
}

function saveReservationRecovery(snapshot: ReservationRecoverySnapshot): void {
  try { sessionStorage.setItem(reservationRecoveryKey(snapshot.legalEntityId), JSON.stringify(snapshot)); }
  catch { /* Keep the current form usable if browser storage is unavailable. */ }
}

function clearReservationRecovery(legalEntityId: string): void {
  try { sessionStorage.removeItem(reservationRecoveryKey(legalEntityId)); }
  catch { /* The persisted reservation remains authoritative. */ }
}

export interface ReserveModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly initialProductVariantId?: string;
  readonly onReservationCreated?: (res: { id: string; requested: number; reserved: number }) => void;
}

export function ReserveModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  initialProductVariantId,
  onReservationCreated
}: ReserveModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const [recovery, setRecovery] = useState(() => readReservationRecovery(legalEntityId));
  const [productId, setProductId] = useState(() => recovery?.productVariantId ?? initialProductVariantId ?? "");
  const [warehouseId, setWarehouseId] = useState(() => recovery?.warehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [quantity, setQuantity] = useState(() => recovery?.quantity ?? "");
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const pendingRequest = useRef<ReservationRecoverySnapshot | null>(recovery);
  useEffect(() => {
    if (!isOpen) return;
    const saved = readReservationRecovery(legalEntityId);
    setRecovery(saved);
    pendingRequest.current = saved;
    setProductId(saved?.productVariantId ?? initialProductVariantId ?? "");
    setWarehouseId(saved?.warehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
    setQuantity(saved?.quantity ?? "");
  }, [isOpen, legalEntityId, initialProductVariantId, warehouses]);

  const { reserveStock } = useInventoryMutations(legalEntityId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    const numQty = parseFloat(quantity);
    if (!productId || !warehouseId) {
      setErrorMessage(t("errors.productRequired", { defaultValue: "اختر الصنف والمخزن أولاً." }));
      return;
    }
    if (isNaN(numQty) || numQty <= 0) {
      setErrorMessage(t("errors.quantityInvalid"));
      return;
    }

    try {
      const pending = pendingRequest.current ?? {
        legalEntityId,
        sourceDocumentId: crypto.randomUUID(),
        sourceLineId: crypto.randomUUID(),
        idempotencyKey: `res-${crypto.randomUUID()}`,
        productVariantId: productId,
        warehouseId,
        quantity,
        submitted: true as const
      };
      pendingRequest.current = pending;
      setRecovery(pending);
      saveReservationRecovery(pending);
      const result = await reserveStock.mutateAsync({
        productVariantId: pending.productVariantId,
        warehouseId: pending.warehouseId,
        quantity: Number(pending.quantity),
        sourceModule: "inventory",
        sourceDocumentId: pending.sourceDocumentId,
        sourceLineId: pending.sourceLineId,
        idempotencyKey: pending.idempotencyKey
      });

      clearReservationRecovery(legalEntityId);
      pendingRequest.current = null;
      setRecovery(null);

      if (onReservationCreated) {
        onReservationCreated({
          id: result.reservationId,
          requested: result.requestedQuantity,
          reserved: result.reservedQuantity
        });
      }
      onClose();
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("reservations.newReservation")}
      size="medium"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {recovery && (
          <div role="status" style={{ padding: "0.75rem", backgroundColor: "#eff6ff", border: "1px solid #93c5fd", borderRadius: "var(--radius-sm)" }}>
            {t("reservations.recoveryAvailable")}
          </div>
        )}
        {errorMessage && (
          <div role="alert" style={{ padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>
            {errorMessage}
          </div>
        )}

        <InventoryProductPicker
          label={t("operations.product")}
          value={productId}
          onChange={setProductId}
          isRequired
          disabled={Boolean(recovery) || reserveStock.isPending}
        />

        <div>
          <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
            {t("operations.warehouse")}
          </label>
          <select
            value={warehouseId}
            onChange={(e) => setWarehouseId(e.target.value)}
            disabled={Boolean(recovery) || reserveStock.isPending}
            style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
          >
            {warehouses.map(w => (
              <option key={w.id} value={w.id}>{w.code} - {w.name}</option>
            ))}
          </select>
        </div>

        <TextField
          label={t("reservations.requested")}
          value={quantity}
          onChange={setQuantity}
          isRequired
          isDisabled={Boolean(recovery) || reserveStock.isPending}
        />

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", marginTop: "0.5rem" }}>
          <Button variant="secondary" onPress={onClose}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" isLoading={reserveStock.isPending}>
            {reserveStock.isPending
              ? t("common.saving")
              : recovery ? t("reservations.recoverReservation") : t("reservations.newReservation")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
