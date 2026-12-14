import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useInventoryMutations, useInventoryScope, useLocations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { CreateTransferDocumentRequest, TransferDocumentLineRequest, Warehouse } from "../../types.ts";

interface LineDraft extends TransferDocumentLineRequest {
  readonly key: string;
}

interface LineEditorProps {
  readonly legalEntityId: string;
  readonly line: LineDraft;
  readonly lineNumber: number;
  readonly onChange: (line: LineDraft) => void;
  readonly onRemove?: () => void;
}

function LineEditor({ legalEntityId, line, lineNumber, onChange, onRemove }: LineEditorProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const { data: productUoms = [] } = useProductUoms(line.productVariantId, { legalEntityId });
  const activeUoms = productUoms.filter(uom => uom.status === "Active");

  useEffect(() => {
    if (!line.productVariantId) return;
    const base = activeUoms.find(uom => uom.isBase)?.uomId ?? activeUoms[0]?.uomId;
    if (base && !activeUoms.some(uom => uom.uomId === line.enteredUomId)) {
      onChange({ ...line, enteredUomId: base });
    }
  }, [activeUoms, line, onChange]);

  return (
    <div style={{ display: "grid", gridTemplateColumns: "minmax(16rem, 2fr) 8rem 10rem auto", gap: "0.75rem", alignItems: "end", padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", backgroundColor: "var(--color-surface-subtle, #f8fafc)" }}>
      <InventoryProductPicker
        label={`${t("transfers.line")} ${lineNumber}`}
        value={line.productVariantId}
        onChange={(productVariantId) => onChange({ ...line, productVariantId, enteredUomId: "" })}
        isRequired
      />
      <div>
        <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>{t("operations.quantity")}</label>
        <input
          aria-label={`${t("operations.quantity")} ${lineNumber}`}
          type="number"
          min="0.000001"
          step="any"
          required
          value={line.enteredQuantity || ""}
          onChange={(event) => onChange({ ...line, enteredQuantity: Number(event.target.value) })}
          style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
        />
      </div>
      <div>
        <label style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>{t("operations.uom")}</label>
        <select
          aria-label={`${t("operations.uom")} ${lineNumber}`}
          required
          value={line.enteredUomId}
          onChange={(event) => onChange({ ...line, enteredUomId: event.target.value })}
          style={{ width: "100%", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)", border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)" }}
        >
          <option value="">{t("common.select")}</option>
          {activeUoms.map(uom => <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>)}
        </select>
      </div>
      {onRemove && <Button variant="destructive" onPress={onRemove}>{t("operations.removeLine")}</Button>}
    </div>
  );
}

export interface MultiLineTransferModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
}

export function MultiLineTransferModal({ isOpen, onClose, legalEntityId, warehouses }: MultiLineTransferModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;
  const [sourceWarehouseId, setSourceWarehouseId] = useState("");
  const [sourceLocationId, setSourceLocationId] = useState("");
  const [destinationWarehouseId, setDestinationWarehouseId] = useState("");
  const [destinationLocationId, setDestinationLocationId] = useState("");
  const [operationalDate, setOperationalDate] = useState(today);
  const [postingDate, setPostingDate] = useState(today);
  const [lines, setLines] = useState<LineDraft[]>([]);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const idempotencyKey = useRef(`trf-doc-${crypto.randomUUID()}`);
  const { createTransferDocument, shipTransferDocument } = useInventoryMutations(legalEntityId);

  useEffect(() => {
    if (!isOpen) return;
    idempotencyKey.current = `trf-doc-${crypto.randomUUID()}`;
    setSourceWarehouseId("");
    setSourceLocationId("");
    setDestinationWarehouseId("");
    setDestinationLocationId("");
    setOperationalDate(today);
    setPostingDate(today);
    setLines([
      { key: crypto.randomUUID(), productVariantId: "", enteredUomId: "", enteredQuantity: 0 },
      { key: crypto.randomUUID(), productVariantId: "", enteredUomId: "", enteredQuantity: 0 }
    ]);
    setErrorMessage(null);
  }, [isOpen, today]);

  const sourceWarehouse = warehouses.find(warehouse => warehouse.id === sourceWarehouseId);
  const destinationWarehouse = warehouses.find(warehouse => warehouse.id === destinationWarehouseId);
  const { data: sourceLocations = [] } = useLocations(legalEntityId, sourceWarehouse?.locationMode === "WarehouseOnly" ? undefined : sourceWarehouseId);
  const { data: destinationLocations = [] } = useLocations(legalEntityId, destinationWarehouse?.locationMode === "WarehouseOnly" ? undefined : destinationWarehouseId);

  const updateLine = (line: LineDraft) => setLines(current => current.map(item => item.key === line.key ? line : item));
  const addLine = () => setLines(current => current.length >= 100
    ? current
    : [...current, { key: crypto.randomUUID(), productVariantId: "", enteredUomId: "", enteredQuantity: 0 }]);
  const removeLine = (key: string) => setLines(current => current.length <= 2
    ? current
    : current.filter(line => line.key !== key));

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setErrorMessage(null);
    if (!sourceWarehouseId || !destinationWarehouseId || sourceWarehouseId === destinationWarehouseId && sourceLocationId === destinationLocationId) {
      setErrorMessage(t("errors.transferLocationsRequired"));
      return;
    }
    if (postingDate < operationalDate || lines.length < 2 || lines.some(line => !line.productVariantId || !line.enteredUomId || line.enteredQuantity <= 0)) {
      setErrorMessage(t("transfers.multiLineInvalid"));
      return;
    }

    try {
      const request: CreateTransferDocumentRequest = {
        sourceWarehouseId,
        sourceLocationId: sourceLocationId || null,
        destinationWarehouseId,
        destinationLocationId: destinationLocationId || null,
        mode: "InTransit",
        idempotencyKey: idempotencyKey.current,
        operationalDate,
        postingDate,
        lines: lines.map(({ key: _key, ...line }) => line)
      };
      const document = await createTransferDocument.mutateAsync(request);
      await shipTransferDocument.mutateAsync(document.id);
      onClose();
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => !open && onClose()} title={t("transfers.newMultiLineTransfer")} size="large">
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorMessage && <div role="alert" style={{ padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c" }}>{errorMessage}</div>}
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <label>{t("transfers.sourceWarehouse")}
            <select aria-label={t("transfers.sourceWarehouse")} required value={sourceWarehouseId} onChange={(event) => { setSourceWarehouseId(event.target.value); setSourceLocationId(""); }} style={{ width: "100%" }}>
              <option value="">{t("common.select")}</option>
              {warehouses.map(warehouse => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
          <label>{t("transfers.destWarehouse")}
            <select aria-label={t("transfers.destWarehouse")} required value={destinationWarehouseId} onChange={(event) => { setDestinationWarehouseId(event.target.value); setDestinationLocationId(""); }} style={{ width: "100%" }}>
              <option value="">{t("common.select")}</option>
              {warehouses.map(warehouse => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
          {sourceLocations.length > 0 && <label>{t("transfers.sourceLocation")}
            <select aria-label={t("transfers.sourceLocation")} value={sourceLocationId} onChange={(event) => setSourceLocationId(event.target.value)} style={{ width: "100%" }}>
              <option value="">{t("common.select")}</option>
              {sourceLocations.map(location => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
            </select>
          </label>}
          {destinationLocations.length > 0 && <label>{t("transfers.destLocation")}
            <select aria-label={t("transfers.destLocation")} value={destinationLocationId} onChange={(event) => setDestinationLocationId(event.target.value)} style={{ width: "100%" }}>
              <option value="">{t("common.select")}</option>
              {destinationLocations.map(location => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
            </select>
          </label>}
        </div>
        <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
          {lines.map((line, index) => <LineEditor
            key={line.key}
            legalEntityId={legalEntityId}
            line={line}
            lineNumber={index + 1}
            onChange={updateLine}
            {...(lines.length > 2 ? { onRemove: () => removeLine(line.key) } : {})}
          />)}
        </div>
        <div style={{ display: "flex", justifyContent: "flex-start" }}>
          <Button variant="secondary" onPress={addLine} isDisabled={lines.length >= 100}>{t("operations.addLine")}</Button>
        </div>
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <LocalDateField label={t("operations.operationalDate")} value={operationalDate} onChange={(value) => setOperationalDate(value ?? today)} />
          <LocalDateField label={t("operations.postingDate")} value={postingDate} onChange={(value) => setPostingDate(value ?? today)} />
        </div>
        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
          <Button variant="secondary" onPress={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" type="submit" isLoading={createTransferDocument.isPending || shipTransferDocument.isPending}>{t("transfers.createMultiLine")}</Button>
        </div>
      </form>
    </Dialog>
  );
}
