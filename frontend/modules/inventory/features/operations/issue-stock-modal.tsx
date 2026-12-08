import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { InventoryAvailabilityPanel } from "../../components/inventory-availability-panel.tsx";
import { useInventoryMutations, useLocations, useStockBalances } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { compareQuantities, summarizeStockBalances } from "../../utils.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { Warehouse } from "../../types.ts";

export interface IssueStockModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canOverrideNegative?: boolean;
  readonly initialProductVariantId?: string;
  readonly initialWarehouseId?: string;
}

export function IssueStockModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  canOverrideNegative = false,
  initialProductVariantId,
  initialWarehouseId
}: IssueStockModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = new Date().toISOString().slice(0, 10);

  const [productId, setProductId] = useState(initialProductVariantId ?? "");
  const [warehouseId, setWarehouseId] = useState(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [locationId, setLocationId] = useState<string>("");
  const [quantity, setQuantity] = useState<string>("");
  const [uomId, setUomId] = useState<string>("");
  const [opDate, setOpDate] = useState<string>(today);
  const [postDate, setPostDate] = useState<string>(today);
  const [allowNegativeOverride, setAllowNegativeOverride] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successInfo, setSuccessInfo] = useState<string | null>(null);
  const idempotencyKey = useRef(`iss-${crypto.randomUUID()}`);
  const manualDocumentId = useRef(crypto.randomUUID());
  useEffect(() => {
    if (!isOpen) return;
    idempotencyKey.current = `iss-${crypto.randomUUID()}`;
    manualDocumentId.current = crypto.randomUUID();
    setWarehouseId(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
    setQuantity("");
  }, [isOpen, initialWarehouseId, warehouses]);
  const { data: productUoms = [] } = useProductUoms(productId, { legalEntityId });
  useEffect(() => {
    setUomId(productUoms.find(uom => uom.isBase && uom.status === "Active")?.uomId ?? "");
  }, [productUoms]);

  const selectedWarehouse = warehouses.find(w => w.id === warehouseId);
  const hasLocations = selectedWarehouse && selectedWarehouse.locationMode !== "WarehouseOnly";
  const { data: locations = [] } = useLocations(legalEntityId, hasLocations ? warehouseId : undefined);

  // Balances to show available
  const { data: balances = [], isLoading: isBalanceLoading } = useStockBalances(legalEntityId, {
    ...(productId ? { productVariantId: productId } : {}),
    ...(warehouseId ? { warehouseId } : {})
  }, Boolean(productId && warehouseId));
  const availabilityBalances = balances.filter(b =>
    (!hasLocations || !locationId || b.locationId === locationId) && b.stockStatus === "Available"
  );
  const availabilitySummary = summarizeStockBalances(availabilityBalances);
  const currentAvailable = availabilitySummary.availableBaseQuantity;
  const isInsufficient = Boolean(productId) && !isBalanceLoading && compareQuantities(quantity, currentAvailable) > 0;

  const { issueStock } = useInventoryMutations(legalEntityId);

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

    if (isInsufficient && !allowNegativeOverride) {
      setErrorMessage(t("operations.insufficientWarning"));
      return;
    }

    try {
      const result = await issueStock.mutateAsync({
        productVariantId: productId,
        warehouseId,
        locationId: hasLocations && locationId ? locationId : null,
        enteredUomId: uomId,
        enteredQuantity: numQty,
        operationalDate: opDate,
        postingDate: postDate,
        idempotencyKey: idempotencyKey.current,
        sourceModule: "inventory",
        sourceDocumentId: manualDocumentId.current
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

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("operations.issueTitle")}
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

        <InventoryAvailabilityPanel
          title={t("operations.availableBeforeIssue")}
          summary={availabilitySummary}
          hasSelection={Boolean(productId && warehouseId)}
          isLoading={isBalanceLoading}
          isInsufficient={isInsufficient}
        />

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

        {canOverrideNegative && (
          <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
            <input
              type="checkbox"
              id="issue-negative-override"
              checked={allowNegativeOverride}
              onChange={(e) => setAllowNegativeOverride(e.target.checked)}
            />
            <label htmlFor="issue-negative-override" style={{ fontSize: "0.8125rem", color: "var(--color-status-warning, #d97706)", fontWeight: 500 }}>
              {t("operations.negativeOverrideCheckbox")}
            </label>
          </div>
        )}

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", marginTop: "0.5rem" }}>
          <Button variant="secondary" onPress={onClose}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" isLoading={issueStock.isPending}>
            {issueStock.isPending ? t("common.saving") : t("operations.confirmIssue")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
