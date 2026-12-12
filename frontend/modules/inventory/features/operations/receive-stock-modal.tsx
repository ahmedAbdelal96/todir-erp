import React, { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useInventoryMutations, useLocations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { multiplyQuantities } from "../../utils.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { InventoryLocation, Warehouse } from "../../types.ts";
import { InventoryProfileSetupModal } from "./inventory-profile-setup-modal.tsx";

interface ReceiptLineDraft {
  readonly id: string;
  readonly productVariantId: string;
  readonly locationId: string;
  readonly quantity: string;
  readonly uomId: string;
  readonly conversionFactor: number;
  readonly unitCost: string;
}

function newReceiptLine(productVariantId = ""): ReceiptLineDraft {
  return {
    id: crypto.randomUUID(),
    productVariantId,
    locationId: "",
    quantity: "",
    uomId: "",
    conversionFactor: 1,
    unitCost: ""
  };
}

interface ReceiptLineEditorProps {
  readonly line: ReceiptLineDraft;
  readonly lineNumber: number;
  readonly legalEntityId: string;
  readonly operationalDate: string;
  readonly locations: readonly InventoryLocation[];
  readonly hasLocations: boolean;
  readonly canManageValuation: boolean;
  readonly canManageProfile: boolean;
  readonly showProfileSetup: boolean;
  readonly disabled: boolean;
  readonly error?: string | undefined;
  readonly onChange: (line: ReceiptLineDraft) => void;
  readonly onRemove?: (() => void) | undefined;
  readonly onConfigureProduct: (productVariantId: string) => void;
}

function ReceiptLineEditor({
  line,
  lineNumber,
  legalEntityId,
  operationalDate,
  locations,
  hasLocations,
  canManageValuation,
  canManageProfile,
  showProfileSetup,
  disabled,
  error,
  onChange,
  onRemove,
  onConfigureProduct
}: ReceiptLineEditorProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const { data: productUoms = [] } = useProductUoms(line.productVariantId, { legalEntityId });
  const effectiveUoms = useMemo(() => productUoms.filter((uom) =>
    uom.status === "Active"
    && uom.effectiveFrom <= operationalDate
    && (!uom.effectiveTo || operationalDate <= uom.effectiveTo)
  ), [productUoms, operationalDate]);
  const selectedUom = effectiveUoms.find((uom) => uom.uomId === line.uomId);

  useEffect(() => {
    if (!line.productVariantId || effectiveUoms.length === 0) return;
    if (selectedUom) return;
    const baseUom = effectiveUoms.find((uom) => uom.isBase) ?? effectiveUoms[0];
    if (baseUom) onChange({ ...line, uomId: baseUom.uomId, conversionFactor: baseUom.factorToBase });
  }, [effectiveUoms, line, onChange, selectedUom]);

  const update = (changes: Partial<ReceiptLineDraft>) => onChange({ ...line, ...changes });
  const baseQuantity = selectedUom && line.quantity
    ? multiplyQuantities(line.quantity, selectedUom.factorToBase)
    : "0";

  return (
    <section aria-label={t("operations.lineLabel", { number: lineNumber })} style={{ display: "grid", gap: "0.75rem", padding: "1rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)" }}>
      <header style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem" }}>
        <h3 style={{ margin: 0, fontSize: "0.95rem", color: "var(--color-content-primary)" }}>{t("operations.lineLabel", { number: lineNumber })}</h3>
        {onRemove && <Button type="button" variant="secondary" size="compact" isDisabled={disabled} onPress={onRemove}>{t("operations.removeLine")}</Button>}
      </header>

      <InventoryProductPicker
        label={t("operations.product")}
        value={line.productVariantId}
        disabled={disabled}
        isRequired
        onChange={(productVariantId) => update({
          productVariantId,
          locationId: "",
          quantity: "",
          uomId: "",
          conversionFactor: 1,
          unitCost: ""
        })}
      />

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: "0.75rem" }}>
        <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
          {t("operations.uom")}
          <select value={line.uomId} onChange={(event) => {
            const nextUom = effectiveUoms.find((uom) => uom.uomId === event.target.value);
            update({ uomId: event.target.value, conversionFactor: nextUom?.factorToBase ?? 1 });
          }} disabled={disabled || !line.productVariantId} required aria-label={t("operations.uom")} style={selectStyle}>
            <option value="">{t("common.select")}</option>
            {effectiveUoms.map((uom) => <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>)}
          </select>
        </label>
        <TextField
          label={t("operations.quantity")}
          type="number"
          min="0"
          step="any"
          value={line.quantity}
          onChange={(quantity) => update({ quantity })}
          isRequired
          isDisabled={disabled || !line.productVariantId || !line.uomId}
        />
        {canManageValuation && <TextField
          label={t("operations.unitCost")}
          type="number"
          min="0"
          step="any"
          value={line.unitCost}
          onChange={(unitCost) => update({ unitCost })}
          isDisabled={disabled}
        />}
      </div>

      {hasLocations && <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
        {t("operations.location")}
        <select value={line.locationId} onChange={(event) => update({ locationId: event.target.value })} disabled={disabled} aria-label={t("operations.location")} style={selectStyle}>
          <option value="">{t("operations.allLocations")}</option>
          {locations.filter((location) => location.active && location.canReceiveInto).map((location) => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
        </select>
      </label>}

      {line.uomId && selectedUom && <small style={{ color: "var(--color-content-muted)" }}>{t("operations.baseQuantityLabel")} <bdi dir="ltr">{baseQuantity}</bdi></small>}
      {error && <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)", fontSize: "0.8125rem" }}>{error}</p>}
      {canManageProfile && showProfileSetup && line.productVariantId && <Button type="button" variant="secondary" size="compact" isDisabled={disabled} onPress={() => onConfigureProduct(line.productVariantId)}>{t("operations.configureProductForInventory")}</Button>}
    </section>
  );
}

const selectStyle: React.CSSProperties = {
  width: "100%",
  minHeight: "2.5rem",
  padding: "0.5rem 0.75rem",
  borderRadius: "var(--radius-md, 0.5rem)",
  border: "1px solid var(--color-border-default)",
  backgroundColor: "var(--color-surface-card)",
  color: "var(--color-content-primary)"
};

export interface ReceiveStockModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canManageValuation?: boolean;
  readonly canManageProfile?: boolean;
  readonly initialProductVariantId?: string;
  readonly initialWarehouseId?: string;
}

export function ReceiveStockModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  canManageValuation = false,
  canManageProfile = false,
  initialProductVariantId,
  initialWarehouseId
}: ReceiveStockModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = new Date().toISOString().slice(0, 10);
  const [documentId, setDocumentId] = useState(() => crypto.randomUUID());
  const [lines, setLines] = useState<ReceiptLineDraft[]>(() => [newReceiptLine(initialProductVariantId)]);
  const [warehouseId, setWarehouseId] = useState(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [opDate, setOpDate] = useState(today);
  const [postDate, setPostDate] = useState(today);
  const [currency, setCurrency] = useState("");
  const [lineErrors, setLineErrors] = useState<Readonly<Record<string, string>>>({});
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [isCommitted, setIsCommitted] = useState(false);
  const [profileSetupProductId, setProfileSetupProductId] = useState<string | null>(null);
  const [configureAllProductProfiles, setConfigureAllProductProfiles] = useState(false);
  const { receiveStockBatch } = useInventoryMutations(legalEntityId);
  const isPending = receiveStockBatch.isPending;
  const selectedWarehouse = warehouses.find((warehouse) => warehouse.id === warehouseId);
  const hasLocations = Boolean(selectedWarehouse && selectedWarehouse.locationMode !== "WarehouseOnly");
  const { data: locations = [] } = useLocations(legalEntityId, hasLocations ? warehouseId : undefined);

  const updateLine = useCallback((id: string, updated: ReceiptLineDraft) => {
    setLines((current) => current.map((line) => line.id === id ? updated : line));
    setLineErrors((current) => {
      if (!(id in current)) return current;
      const next = { ...current };
      delete next[id];
      return next;
    });
  }, []);

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setErrorMessage(null);
    setLineErrors({});
    setProfileSetupProductId(null);

    const nextErrors: Record<string, string> = {};
    for (const line of lines) {
      if (!line.productVariantId || !line.uomId) nextErrors[line.id] = t("operations.batchLineRequired");
      else if (!line.quantity.trim() || !Number.isFinite(Number(line.quantity)) || Number(line.quantity) <= 0) nextErrors[line.id] = t("operations.batchLineQuantityInvalid");
      else if (canManageValuation && line.unitCost.trim() && (!Number.isFinite(Number(line.unitCost)) || Number(line.unitCost) < 0)) nextErrors[line.id] = t("operations.batchLineCostInvalid");
    }

    if (Object.keys(nextErrors).length > 0) {
      setLineErrors(nextErrors);
      setErrorMessage(t("operations.batchRequiredFields"));
      return;
    }
    if (!warehouseId || !opDate || !postDate || postDate < opDate) {
      setErrorMessage(t("operations.batchHeaderInvalid"));
      return;
    }

    const hasAnyCost = canManageValuation && lines.some((line) => line.unitCost.trim() !== "");
    if (hasAnyCost && !currency.trim()) {
      setErrorMessage(t("operations.batchCurrencyRequired"));
      return;
    }

    try {
      const result = await receiveStockBatch.mutateAsync({
        documentId,
        lines: lines.map((line) => ({
          lineId: line.id,
          movement: {
            productVariantId: line.productVariantId,
            warehouseId,
            locationId: hasLocations && line.locationId ? line.locationId : null,
            enteredUomId: line.uomId,
            enteredQuantity: Number(line.quantity),
            expectedConversionFactorSnapshot: line.conversionFactor,
            operationalDate: opDate,
            postingDate: postDate,
            idempotencyKey: `receipt-batch:${documentId}:${line.id}`,
            sourceModule: "inventory",
            sourceDocumentId: documentId,
            status: "Available",
            unitCost: canManageValuation && line.unitCost.trim() ? Number(line.unitCost) : null,
            currencyCode: canManageValuation && line.unitCost.trim() ? currency.trim().toUpperCase() : null
          }
        }))
      });

      setDocumentId(crypto.randomUUID());
      setLines([newReceiptLine(initialProductVariantId)]);
      setWarehouseId(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
      setOpDate(new Date().toISOString().slice(0, 10));
      setPostDate(new Date().toISOString().slice(0, 10));
      setCurrency("");
      setLineErrors({});
      setSuccessMessage(t(result.idempotentReplay ? "operations.batchReceiptReplay" : "operations.batchReceiptSuccess", { count: result.operations.length }));
      setIsCommitted(true);
    } catch (error) {
      const mapped = mapInventoryError(error);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
      if (mapped.code === "inventory.profile_not_found" && canManageProfile) {
        setConfigureAllProductProfiles(lines.length > 1);
        setProfileSetupProductId(lines.length === 1 ? lines[0]?.productVariantId ?? null : "*");
      }
    }
  };

  if (!isOpen) return null;
  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => !open && onClose()} title={t("operations.receiveTitle")} size="large">
      {successMessage && <div role="status" style={{ display: "grid", gap: "0.75rem", padding: "0.75rem", border: "1px solid var(--color-status-success)", borderRadius: "var(--radius-sm)", color: "var(--color-status-success)" }}>
        <span>{successMessage}</span>
        <Button type="button" variant="secondary" onPress={() => { setIsCommitted(false); setSuccessMessage(null); setConfigureAllProductProfiles(false); receiveStockBatch.reset(); }}>{t("operations.createAnotherReceipt")}</Button>
      </div>}

      {errorMessage && <div role="alert" style={{ marginBlockEnd: "0.75rem", padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>{errorMessage}</div>}

      {!isCommitted && <form onSubmit={handleSubmit} style={{ display: "grid", gap: "1rem" }}>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "0.75rem" }}>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.warehouse")}
            <select value={warehouseId} onChange={(event) => {
              setWarehouseId(event.target.value);
              setLines((current) => current.map((line) => ({ ...line, locationId: "" })));
            }} disabled={isPending} required aria-label={t("operations.warehouse")} style={selectStyle}>
              <option value="">{t("common.select")}</option>
              {warehouses.filter((warehouse) => warehouse.status === "Active").map((warehouse) => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
          <LocalDateField label={t("operations.operationalDate")} value={opDate} onChange={(value) => setOpDate(value ?? "")} isDisabled={isPending} />
          <LocalDateField label={t("operations.postingDate")} value={postDate} onChange={(value) => setPostDate(value ?? "")} isDisabled={isPending} />
          {canManageValuation && <TextField label={t("operations.currency")} value={currency} onChange={setCurrency} isDisabled={isPending} />}
        </div>

        {lines.map((line, index) => <ReceiptLineEditor
          key={line.id}
          line={line}
          lineNumber={index + 1}
          legalEntityId={legalEntityId}
          operationalDate={opDate}
          locations={locations}
          hasLocations={hasLocations}
          canManageValuation={canManageValuation}
          canManageProfile={canManageProfile}
          showProfileSetup={profileSetupProductId === "*" || profileSetupProductId === line.productVariantId}
          disabled={isPending}
          error={lineErrors[line.id]}
          onChange={(updated) => updateLine(line.id, updated)}
          {...(lines.length > 1 ? { onRemove: () => {
            setLines((current) => current.filter((candidate) => candidate.id !== line.id));
            setLineErrors((current) => { const next = { ...current }; delete next[line.id]; return next; });
          } } : {})}
          onConfigureProduct={setProfileSetupProductId}
        />)}

        <div style={{ display: "flex", justifyContent: "space-between", gap: "0.75rem", flexWrap: "wrap" }}>
          <Button type="button" variant="secondary" isDisabled={isPending} onPress={() => setLines((current) => [...current, newReceiptLine()])}>{t("operations.addLine")}</Button>
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", flexWrap: "wrap" }}>
            <Button type="button" variant="secondary" isDisabled={isPending} onPress={onClose}>{t("common.cancel")}</Button>
            <Button type="submit" variant="primary" isLoading={isPending}>{isPending ? t("common.saving") : t("operations.confirmReceive")}</Button>
          </div>
        </div>
      </form>}

      {profileSetupProductId && profileSetupProductId !== "*" && <InventoryProfileSetupModal
        isOpen
        onClose={() => setProfileSetupProductId(configureAllProductProfiles ? "*" : null)}
        onSaved={() => {
          setProfileSetupProductId(configureAllProductProfiles ? "*" : null);
          setErrorMessage(null);
          setSuccessMessage(t("operations.profileConfiguredNotice"));
        }}
        legalEntityId={legalEntityId}
        productVariantId={profileSetupProductId}
        warehouses={warehouses}
        initialWarehouseId={warehouseId}
      />}
      {profileSetupProductId === "*" && <div style={{ display: "grid", gap: "0.5rem", marginBlockStart: "0.75rem" }}>
        <p style={{ margin: 0 }}>{t("operations.configureEachProductForInventory")}</p>
        {lines.filter((line) => line.productVariantId).map((line) => <Button key={line.id} type="button" variant="secondary" size="compact" onPress={() => setProfileSetupProductId(line.productVariantId)}>{t("operations.configureProductLine", { number: lines.indexOf(line) + 1 })}</Button>)}
      </div>}
    </Dialog>
  );
}
