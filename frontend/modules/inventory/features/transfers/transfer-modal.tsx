import React, { useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { InventoryAvailabilityPanel } from "../../components/inventory-availability-panel.tsx";
import { useInventoryMutations, useInventoryScope, useLocations, useStockBalances } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { compareQuantities, summarizeStockBalances } from "../../utils.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { TransferMode, Warehouse } from "../../types.ts";

export interface TransferModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly initialProductVariantId?: string;
}

export function TransferModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  initialProductVariantId
}: TransferModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;
  const controlId = useId();

  const [productId, setProductId] = useState(initialProductVariantId ?? "");
  const [sourceWarehouseId, setSourceWarehouseId] = useState("");
  const [sourceLocationId, setSourceLocationId] = useState("");
  const [destWarehouseId, setDestWarehouseId] = useState("");
  const [destLocationId, setDestLocationId] = useState("");
  const [mode, setMode] = useState<TransferMode>("Instant");
  const [quantity, setQuantity] = useState("");
  const [uomId, setUomId] = useState("");
  const [opDate, setOpDate] = useState(today);
  const [postDate, setPostDate] = useState(today);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const idempotencyKey = useRef(`trf-${crypto.randomUUID()}`);
  const manualDocumentId = useRef(crypto.randomUUID());

  useEffect(() => {
    if (!isOpen) return;
    idempotencyKey.current = `trf-${crypto.randomUUID()}`;
    manualDocumentId.current = crypto.randomUUID();
    setProductId(initialProductVariantId ?? "");
    setSourceWarehouseId("");
    setSourceLocationId("");
    setDestWarehouseId("");
    setDestLocationId("");
    setMode("Instant");
    setQuantity("");
    setUomId("");
    setOpDate(today);
    setPostDate(today);
    setErrorMessage(null);
  }, [isOpen, initialProductVariantId]);

  const sourceWh = warehouses.find(w => w.id === sourceWarehouseId);
  const hasSourceLocs = sourceWh && sourceWh.locationMode !== "WarehouseOnly";
  const { data: sourceLocs = [] } = useLocations(legalEntityId, hasSourceLocs ? sourceWarehouseId : undefined);

  const destWh = warehouses.find(w => w.id === destWarehouseId);
  const hasDestLocs = destWh && destWh.locationMode !== "WarehouseOnly";
  const { data: destLocs = [] } = useLocations(legalEntityId, hasDestLocs ? destWarehouseId : undefined);
  const { data: productUoms = [] } = useProductUoms(productId, { legalEntityId });
  const activeProductUoms = productUoms.filter(uom => uom.status === "Active");
  useEffect(() => {
    setUomId(activeProductUoms.find(uom => uom.isBase)?.uomId ?? "");
  }, [productUoms]);

  const sourceBalanceParams = productId && sourceWarehouseId
    ? { productVariantId: productId, warehouseId: sourceWarehouseId }
    : undefined;
  const { data: sourceBalances = [], isLoading: isSourceBalanceLoading } = useStockBalances(
    legalEntityId,
    sourceBalanceParams,
    Boolean(sourceBalanceParams)
  );
  const sourceAvailabilityBalances = sourceBalances.filter(b =>
    (!hasSourceLocs || !sourceLocationId || b.locationId === sourceLocationId) && b.stockStatus === "Available"
  );
  const sourceAvailability = summarizeStockBalances(sourceAvailabilityBalances);
  const isTransferQuantityInsufficient = Boolean(productId) && !isSourceBalanceLoading && compareQuantities(quantity, sourceAvailability.availableBaseQuantity) > 0;

  const { createTransfer, shipTransfer } = useInventoryMutations(legalEntityId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    const numQty = parseFloat(quantity);
    if (!productId || !sourceWarehouseId || !destWarehouseId || !uomId) {
      setErrorMessage(t("errors.productRequired"));
      return;
    }
    if (sourceWarehouseId === destWarehouseId && (!sourceLocationId || !destLocationId || sourceLocationId === destLocationId)) {
      setErrorMessage(t("errors.transferLocationsRequired"));
      return;
    }
    if (isNaN(numQty) || numQty <= 0) {
      setErrorMessage(t("errors.quantityInvalid"));
      return;
    }
    if (postDate < opDate) {
      setErrorMessage(t("errors.postingBeforeOperationInvalid"));
      return;
    }

    try {
      const created = await createTransfer.mutateAsync({
        productVariantId: productId,
        sourceWarehouseId,
        sourceLocationId: hasSourceLocs && sourceLocationId ? sourceLocationId : null,
        destinationWarehouseId: destWarehouseId,
        destinationLocationId: hasDestLocs && destLocationId ? destLocationId : null,
        enteredUomId: uomId,
        enteredQuantity: numQty,
        mode,
        idempotencyKey: idempotencyKey.current,
        operationalDate: opDate,
        postingDate: postDate,
        sourceDocumentId: manualDocumentId.current
      });
      // Instant transfers are one physical confirmation. The backend keeps the
      // draft creation and stock mutation separate, so complete the second
      // owner operation here while preserving the same stable intent on retry.
      if (mode === "Instant") {
        await shipTransfer.mutateAsync(created.transferId);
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
      title={t("transfers.newTransfer")}
      size="medium"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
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
        />

        <div>
          <label htmlFor={`transfer-mode-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
            {t("transfers.mode")}
          </label>
          <select
            id={`transfer-mode-${controlId}`}
            value={mode}
            onChange={(e) => setMode(e.target.value as TransferMode)}
            style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
          >
            <option value="Instant">{t("transfers.modes.Instant")}</option>
            <option value="InTransit">{t("transfers.modes.InTransit")}</option>
          </select>
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <div>
            <label htmlFor={`transfer-source-warehouse-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("transfers.sourceWarehouse")}
            </label>
            <select
              id={`transfer-source-warehouse-${controlId}`}
              value={sourceWarehouseId}
              onChange={(e) => { setSourceWarehouseId(e.target.value); setSourceLocationId(""); }}
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              <option value="">{t("common.select")}</option>
              {warehouses.map(w => (
                <option key={w.id} value={w.id}>{w.code} - {w.name}</option>
              ))}
            </select>
          </div>
          <div>
            <label htmlFor={`transfer-destination-warehouse-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("transfers.destWarehouse")}
            </label>
            <select
              id={`transfer-destination-warehouse-${controlId}`}
              value={destWarehouseId}
              onChange={(e) => { setDestWarehouseId(e.target.value); setDestLocationId(""); }}
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              <option value="">{t("common.select")}</option>
              {warehouses.map(w => (
                <option key={w.id} value={w.id}>{w.code} - {w.name}</option>
              ))}
            </select>
          </div>
        </div>

        {(hasSourceLocs || hasDestLocs) && (
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
            {hasSourceLocs && (
              <div>
                <label htmlFor={`transfer-source-location-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("transfers.sourceLocation")}
                </label>
                <select
                  id={`transfer-source-location-${controlId}`}
                  value={sourceLocationId}
                  onChange={(e) => setSourceLocationId(e.target.value)}
                  style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
                >
                  <option value="">{t("common.select")}</option>
                  {sourceLocs.map(location => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
                </select>
              </div>
            )}
            {hasDestLocs && (
              <div>
                <label htmlFor={`transfer-destination-location-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("transfers.destLocation")}
                </label>
                <select
                  id={`transfer-destination-location-${controlId}`}
                  value={destLocationId}
                  onChange={(e) => setDestLocationId(e.target.value)}
                  style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
                >
                  <option value="">{t("common.select")}</option>
                  {destLocs.map(location => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
                </select>
              </div>
            )}
          </div>
        )}

        <InventoryAvailabilityPanel
          title={t("transfers.sourceAvailabilityTitle")}
          summary={sourceAvailability}
          hasSelection={Boolean(productId && sourceWarehouseId)}
          isLoading={isSourceBalanceLoading}
          isInsufficient={isTransferQuantityInsufficient}
        />

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField
            label={t("operations.quantity")}
            value={quantity}
            onChange={setQuantity}
            isRequired
          />
          <div>
            <label htmlFor={`transfer-uom-${controlId}`} style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("operations.uom")}
            </label>
            <select
              id={`transfer-uom-${controlId}`}
              value={uomId}
              onChange={(e) => setUomId(e.target.value)}
              required
              style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
            >
              <option value="">{t("common.select")}</option>
              {activeProductUoms.map(uom => <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>)}
            </select>
          </div>
          <LocalDateField
            label={t("operations.operationalDate")}
            value={opDate}
            onChange={(val) => setOpDate(val ?? today)}
          />
          <LocalDateField
            label={t("operations.postingDate")}
            value={postDate}
            onChange={(val) => setPostDate(val ?? today)}
          />
        </div>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", marginTop: "0.5rem" }}>
          <Button variant="secondary" onPress={onClose}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" isLoading={createTransfer.isPending || shipTransfer.isPending}>
            {createTransfer.isPending || shipTransfer.isPending ? t("common.saving") : t("transfers.newTransfer")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
