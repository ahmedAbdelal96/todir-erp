import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useInventoryMutations, useInventoryScope, useLocations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import type { StockStatus, Warehouse } from "../../types.ts";
import { useProductUoms } from "../../../catalog/public.ts";

export interface ChangeStatusModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly initialProductVariantId?: string;
  readonly initialWarehouseId?: string;
}

export function ChangeStatusModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  initialProductVariantId,
  initialWarehouseId
}: ChangeStatusModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;

  const [productId, setProductId] = useState(initialProductVariantId ?? "");
  const [warehouseId, setWarehouseId] = useState(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [locationId, setLocationId] = useState<string>("");
  const [quantity, setQuantity] = useState<string>("");
  const [uomId, setUomId] = useState<string>("");
  const [fromStatus, setFromStatus] = useState<StockStatus>("Available");
  const [toStatus, setToStatus] = useState<StockStatus>("QualityHold");
  const [opDate, setOpDate] = useState<string>(today);
  const [postDate, setPostDate] = useState<string>(today);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successInfo, setSuccessInfo] = useState<string | null>(null);
  const idempotencyKey = useRef(`stat-${crypto.randomUUID()}`);

  const selectedWarehouse = warehouses.find(w => w.id === warehouseId);
  const hasLocations = selectedWarehouse && selectedWarehouse.locationMode !== "WarehouseOnly";
  const { data: locations = [] } = useLocations(legalEntityId, hasLocations ? warehouseId : undefined);
  const { data: productUoms = [] } = useProductUoms(productId, { legalEntityId });
  useEffect(() => setUomId(productUoms.find(uom => uom.isBase && uom.status === "Active")?.uomId ?? ""), [productUoms]);
  useEffect(() => {
    if (!isOpen) return;
    idempotencyKey.current = `stat-${crypto.randomUUID()}`;
    setWarehouseId(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
    setQuantity("");
  }, [isOpen, initialWarehouseId, warehouses]);

  const { changeStockStatus } = useInventoryMutations(legalEntityId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);
    setSuccessInfo(null);

    const numQty = parseFloat(quantity);
    if (!productId || !warehouseId || !uomId) {
      setErrorMessage(t("errors.productRequired", { defaultValue: "اختر الصنف والمخزن ووحدة القياس." }));
      return;
    }
    if (isNaN(numQty) || numQty <= 0) {
      setErrorMessage(t("errors.quantityInvalid"));
      return;
    }

    try {
      const result = await changeStockStatus.mutateAsync({
        productVariantId: productId,
        warehouseId,
        locationId: hasLocations && locationId ? locationId : null,
        enteredUomId: uomId,
        enteredQuantity: numQty,
        fromStatus,
        toStatus,
        operationalDate: opDate,
        postingDate: postDate,
        idempotencyKey: idempotencyKey.current
      });

      setSuccessInfo(`${t("operations.operationSuccess")} ${result.operationNumber}`);
      setTimeout(() => {
        onClose();
      }, 1200);
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const statusOptions: StockStatus[] = [
    "Available",
    "QualityHold",
    "Quarantine",
    "Damaged",
    "ReturnsInspection",
    "Blocked",
    "ScrapPending"
  ];

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("operations.statusChangeTitle")}
      size="medium"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorMessage && (
          <div role="alert" style={{ padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>
            {errorMessage}
          </div>
        )}
        {successInfo && (
          <div role="status" style={{ padding: "0.75rem", backgroundColor: "#dcfce7", border: "1px solid #22c55e", borderRadius: "var(--radius-sm)", color: "#15803d", fontSize: "0.875rem" }}>
            {successInfo}
          </div>
        )}

        <InventoryProductPicker
          label={t("operations.product")}
          value={productId}
          onChange={setProductId}
          isRequired
        />

        <div>
          <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
            {t("operations.warehouse")}
          </label>
          <select
            value={warehouseId}
            onChange={(e) => setWarehouseId(e.target.value)}
            style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
          >
            <option value="">{t("common.select")}</option>
            {warehouses.map(w => (
              <option key={w.id} value={w.id}>
                {w.code} - {w.name}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
            {t("operations.uom")}
          </label>
          <select
            value={uomId}
            onChange={(e) => setUomId(e.target.value)}
            aria-label={t("operations.uom")}
            style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
          >
            <option value="">{t("common.select")}</option>
            {productUoms.filter((uom) => uom.status === "Active").map((uom) => (
              <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>
            ))}
          </select>
        </div>

        {hasLocations && locations.length > 0 && (
          <div>
            <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("operations.location")}
            </label>
            <select
              value={locationId}
              onChange={(e) => setLocationId(e.target.value)}
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              <option value="">{t("common.filter")}</option>
              {locations.map(loc => (
                <option key={loc.id} value={loc.id}>
                  {loc.code} - {loc.name}
                </option>
              ))}
            </select>
          </div>
        )}

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <div>
            <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("operations.fromStatus")}
            </label>
            <select
              value={fromStatus}
              onChange={(e) => setFromStatus(e.target.value as StockStatus)}
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              {statusOptions.map(st => (
                <option key={st} value={st}>
                  {t(`stockStatuses.${st}` as any, { defaultValue: st })}
                </option>
              ))}
            </select>
          </div>
          <div>
            <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("operations.toStatus")}
            </label>
            <select
              value={toStatus}
              onChange={(e) => setToStatus(e.target.value as StockStatus)}
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              {statusOptions.map(st => (
                <option key={st} value={st}>
                  {t(`stockStatuses.${st}` as any, { defaultValue: st })}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField
            label={t("operations.quantity")}
            value={quantity}
            onChange={setQuantity}
            isRequired
          />
          <LocalDateField
            label={t("operations.operationalDate")}
            value={opDate}
            onChange={(val) => setOpDate(val ?? today)}
          />
        </div>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", marginTop: "0.5rem" }}>
          <Button variant="secondary" onPress={onClose}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" isLoading={changeStockStatus.isPending}>
            {changeStockStatus.isPending ? t("common.saving") : t("operations.confirmChangeStatus")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
