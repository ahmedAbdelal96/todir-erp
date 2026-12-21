import React, { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { ApiError } from "../../../../core/api/http-client.ts";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useInventoryMutations, useInventoryProfile, useInventoryScope, useLocations, useReceiptTraceabilityOptions } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { multiplyQuantities } from "../../utils.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { InventoryLocation, ReceiveStockBatchRequest, Warehouse } from "../../types.ts";
import { InventoryProfileSetupModal } from "./inventory-profile-setup-modal.tsx";

interface ReceiptLineDraft {
  readonly id: string;
  readonly productVariantId: string;
  readonly locationId: string;
  readonly quantity: string;
  readonly uomId: string;
  readonly conversionFactor: number;
  readonly unitCost: string;
  readonly lotId: string;
  readonly serialId: string;
}

interface ReceiptRecoverySnapshot {
  readonly legalEntityId: string;
  readonly documentId: string;
  readonly lines: readonly ReceiptLineDraft[];
  readonly warehouseId: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly currency: string;
  readonly submitted: boolean;
}

function receiptRecoveryKey(legalEntityId: string): string { return `erp.draft.inventory.receiptBatch:${legalEntityId}`; }
function readReceiptRecovery(legalEntityId: string): ReceiptRecoverySnapshot | null {
  try {
    const raw = sessionStorage.getItem(receiptRecoveryKey(legalEntityId));
    if (!raw) return null;
    const value = JSON.parse(raw) as Partial<ReceiptRecoverySnapshot>;
    if (value.legalEntityId !== legalEntityId || typeof value.documentId !== "string"
        || !Array.isArray(value.lines) || value.lines.length < 1 || value.lines.length > 500
        || typeof value.warehouseId !== "string" || typeof value.operationalDate !== "string"
        || typeof value.postingDate !== "string" || typeof value.currency !== "string"
        || typeof value.submitted !== "boolean") return null;
    return value as ReceiptRecoverySnapshot;
  } catch { return null; }
}
function saveReceiptRecovery(snapshot: ReceiptRecoverySnapshot): void {
  try { sessionStorage.setItem(receiptRecoveryKey(snapshot.legalEntityId), JSON.stringify(snapshot)); } catch { /* Keep the active receipt usable if browser storage is unavailable. */ }
}
function clearReceiptRecovery(legalEntityId: string): void {
  try { sessionStorage.removeItem(receiptRecoveryKey(legalEntityId)); } catch { /* The committed server record remains authoritative. */ }
}

function newReceiptLine(productVariantId = ""): ReceiptLineDraft {
  return {
    id: crypto.randomUUID(),
    productVariantId,
    locationId: "",
    quantity: "",
    uomId: "",
    conversionFactor: 1,
    unitCost: "",
    lotId: "",
    serialId: ""
  };
}

interface ReceiptLineEditorProps {
  readonly line: ReceiptLineDraft;
  readonly lineNumber: number;
  readonly legalEntityId: string;
  readonly warehouseId: string;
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
  warehouseId,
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
  const { data: profile } = useInventoryProfile(legalEntityId, line.productVariantId, warehouseId);
  const { data: traceabilityOptions } = useReceiptTraceabilityOptions(legalEntityId, line.productVariantId, warehouseId, profile?.tracking === "Lot" || profile?.tracking === "Serial");
  const effectiveUoms = useMemo(() => productUoms.filter((uom) =>
    uom.status === "Active"
    && uom.effectiveFrom <= operationalDate
    && (!uom.effectiveTo || operationalDate <= uom.effectiveTo)
  ), [productUoms, operationalDate]);
  const selectedUom = effectiveUoms.find((uom) => uom.uomId === line.uomId);

  useEffect(() => {
    if (disabled || !line.productVariantId || effectiveUoms.length === 0) return;
    if (selectedUom) return;
    const baseUom = effectiveUoms.find((uom) => uom.isBase) ?? effectiveUoms[0];
    if (baseUom) onChange({ ...line, uomId: baseUom.uomId, conversionFactor: baseUom.factorToBase });
  }, [disabled, effectiveUoms, line, onChange, selectedUom]);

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
          unitCost: "",
          lotId: "",
          serialId: ""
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
          max={profile?.tracking === "Serial" ? "1" : undefined}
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

      {profile?.tracking === "Lot" && <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
        {t("operations.lotNumber")}
        <select value={line.lotId} onChange={(event) => update({ lotId: event.target.value, serialId: "" })} disabled={disabled} required aria-label={t("operations.lotNumber")} style={selectStyle}>
          <option value="">{t("common.select")}</option>
          {(traceabilityOptions?.lots ?? []).map((lot) => <option key={lot.id} value={lot.id}>{lot.reference}</option>)}
        </select>
      </label>}
      {profile?.tracking === "Serial" && <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
        {t("operations.serialNumber")}
        <select value={line.serialId} onChange={(event) => update({ serialId: event.target.value, lotId: "" })} disabled={disabled} required aria-label={t("operations.serialNumber")} style={selectStyle}>
          <option value="">{t("common.select")}</option>
          {(traceabilityOptions?.serials ?? []).map((serial) => <option key={serial.id} value={serial.id}>{serial.reference}</option>)}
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
  readonly initialProjectId?: string;
}

export function ReceiveStockModal({
  isOpen,
  onClose,
  legalEntityId,
  warehouses,
  canManageValuation = false,
  canManageProfile = false,
  initialProductVariantId,
  initialWarehouseId,
  initialProjectId
}: ReceiveStockModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;
  const [initialRecovery] = useState(() => readReceiptRecovery(legalEntityId));
  const [documentId, setDocumentId] = useState(() => initialRecovery?.documentId ?? crypto.randomUUID());
  const [lines, setLines] = useState<ReceiptLineDraft[]>(() => initialRecovery?.lines.map(line => ({ ...line })) ?? [newReceiptLine(initialProductVariantId)]);
  const [warehouseId, setWarehouseId] = useState(() => initialRecovery?.warehouseId ?? initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [opDate, setOpDate] = useState(() => initialRecovery?.operationalDate ?? today);
  const [postDate, setPostDate] = useState(() => initialRecovery?.postingDate ?? today);
  const [currency, setCurrency] = useState(() => initialRecovery?.currency ?? "");
  const [recoverySubmitted, setRecoverySubmitted] = useState(() => initialRecovery?.submitted ?? false);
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

  useEffect(() => {
    if (isCommitted) return;
    saveReceiptRecovery({ legalEntityId, documentId, lines, warehouseId, operationalDate: opDate, postingDate: postDate, currency, submitted: recoverySubmitted });
  }, [legalEntityId, documentId, lines, warehouseId, opDate, postDate, currency, recoverySubmitted, isCommitted]);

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

    const request: ReceiveStockBatchRequest = {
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
            ...(initialProjectId ? { projectId: initialProjectId } : {}),
            status: "Available",
            unitCost: canManageValuation && line.unitCost.trim() ? Number(line.unitCost) : null,
            currencyCode: canManageValuation && line.unitCost.trim() ? currency.trim().toUpperCase() : null,
            lotId: line.lotId || null,
            serialId: line.serialId || null
          }
        }))
      };

    const submittedSnapshot: ReceiptRecoverySnapshot = { legalEntityId, documentId, lines, warehouseId, operationalDate: opDate, postingDate: postDate, currency, submitted: true };
    saveReceiptRecovery(submittedSnapshot);
    setRecoverySubmitted(true);
    try {
      const result = await receiveStockBatch.mutateAsync(request);

      clearReceiptRecovery(legalEntityId);
      setRecoverySubmitted(false);
      setDocumentId(crypto.randomUUID());
      setLines([newReceiptLine(initialProductVariantId)]);
      setWarehouseId(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
      setOpDate(today);
      setPostDate(today);
      setCurrency("");
      setLineErrors({});
      setSuccessMessage(t(result.idempotentReplay ? "operations.batchReceiptReplay" : "operations.batchReceiptSuccess", { count: result.operations.length }));
      setIsCommitted(true);
    } catch (error) {
      const mapped = mapInventoryError(error);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
      if (error instanceof ApiError && error.status >= 400 && error.status < 500 && error.status !== 408 && error.status !== 429
          && !["inventory.idempotency_conflict", "inventory.batch_replay_incomplete"].includes(mapped.code)) {
        setRecoverySubmitted(false);
      }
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

      {recoverySubmitted && !isCommitted && <p role="status">{t("operations.receiptRecoveryPending")}</p>}

      {!isCommitted && <form onSubmit={handleSubmit} style={{ display: "grid", gap: "1rem" }}>
        {initialProjectId ? <p role="status" style={{ margin: 0 }}>{t("operations.projectContextNotice")}</p> : null}
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "0.75rem" }}>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.warehouse")}
            <select value={warehouseId} onChange={(event) => {
              setWarehouseId(event.target.value);
              setLines((current) => current.map((line) => ({ ...line, locationId: "" })));
            }} disabled={isPending || recoverySubmitted} required aria-label={t("operations.warehouse")} style={selectStyle}>
              <option value="">{t("common.select")}</option>
              {warehouses.filter((warehouse) => warehouse.status === "Active").map((warehouse) => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
          <LocalDateField label={t("operations.operationalDate")} value={opDate} onChange={(value) => setOpDate(value ?? "")} isDisabled={isPending || recoverySubmitted} />
          <LocalDateField label={t("operations.postingDate")} value={postDate} onChange={(value) => setPostDate(value ?? "")} isDisabled={isPending || recoverySubmitted} />
          {canManageValuation && <TextField label={t("operations.currency")} value={currency} onChange={setCurrency} isDisabled={isPending || recoverySubmitted} />}
        </div>

        {lines.map((line, index) => <ReceiptLineEditor
          key={line.id}
          line={line}
          lineNumber={index + 1}
          legalEntityId={legalEntityId}
          warehouseId={warehouseId}
          operationalDate={opDate}
          locations={locations}
          hasLocations={hasLocations}
          canManageValuation={canManageValuation}
          canManageProfile={canManageProfile}
          showProfileSetup={profileSetupProductId === "*" || profileSetupProductId === line.productVariantId}
          disabled={isPending || recoverySubmitted}
          error={lineErrors[line.id]}
          onChange={(updated) => updateLine(line.id, updated)}
          {...(lines.length > 1 ? { onRemove: () => {
            setLines((current) => current.filter((candidate) => candidate.id !== line.id));
            setLineErrors((current) => { const next = { ...current }; delete next[line.id]; return next; });
          } } : {})}
          onConfigureProduct={setProfileSetupProductId}
        />)}

        <div style={{ display: "flex", justifyContent: "space-between", gap: "0.75rem", flexWrap: "wrap" }}>
          <Button type="button" variant="secondary" isDisabled={isPending || recoverySubmitted} onPress={() => setLines((current) => [...current, newReceiptLine()])}>{t("operations.addLine")}</Button>
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", flexWrap: "wrap" }}>
            <Button type="button" variant="secondary" isDisabled={isPending} onPress={onClose}>{t("common.cancel")}</Button>
            <Button type="submit" variant="primary" isLoading={isPending}>{isPending ? t("common.saving") : recoverySubmitted ? t("operations.retryReceipt") : t("operations.confirmReceive")}</Button>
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
