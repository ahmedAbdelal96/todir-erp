import React, { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { ApiError } from "../../../../core/api/http-client.ts";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { Alert } from "../../../../components/primitives/alert.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { InventoryAvailabilityPanel } from "../../components/inventory-availability-panel.tsx";
import { useCompleteProductBalances, useInventoryLots, useInventoryMutations, useInventoryScope, useInventorySerials, useLocations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { compareQuantities, multiplyQuantities, summarizeStockBalances } from "../../utils.ts";
import { useProductUoms } from "../../../catalog/public.ts";
import type { IssueStockBatchRequest, Warehouse } from "../../types.ts";

interface IssueLineDraft {
  readonly id: string;
  readonly productVariantId: string;
  readonly uomId: string;
  readonly conversionFactor: number;
  readonly quantity: string;
  readonly locationId: string;
  readonly lotId: string;
  readonly serialId: string;
}

interface IssueRecoverySnapshot {
  readonly legalEntityId: string;
  readonly documentId: string;
  readonly lines: readonly IssueLineDraft[];
  readonly warehouseId: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly purposeCode: "InternalConsumption" | "DepartmentUse" | "Samples" | "AuthorizedManual";
  readonly allowNegativeOverride: boolean;
  readonly submitted: boolean;
}

function issueRecoveryKey(legalEntityId: string): string { return `erp.draft.inventory.issueBatch:${legalEntityId}`; }
function readIssueRecovery(legalEntityId: string): IssueRecoverySnapshot | null {
  try {
    const raw = sessionStorage.getItem(issueRecoveryKey(legalEntityId));
    if (!raw) return null;
    const value = JSON.parse(raw) as Partial<IssueRecoverySnapshot>;
    if (value.legalEntityId !== legalEntityId || typeof value.documentId !== "string"
        || !Array.isArray(value.lines) || value.lines.length < 1 || value.lines.length > 500
        || typeof value.warehouseId !== "string" || typeof value.operationalDate !== "string"
        || typeof value.postingDate !== "string" || typeof value.allowNegativeOverride !== "boolean"
        || typeof value.submitted !== "boolean") return null;
    return { ...value, purposeCode: value.purposeCode ?? "AuthorizedManual" } as IssueRecoverySnapshot;
  } catch { return null; }
}
function saveIssueRecovery(snapshot: IssueRecoverySnapshot): void {
  try { sessionStorage.setItem(issueRecoveryKey(snapshot.legalEntityId), JSON.stringify(snapshot)); } catch { /* Keep the active issue usable if browser storage is unavailable. */ }
}
function clearIssueRecovery(legalEntityId: string): void {
  try { sessionStorage.removeItem(issueRecoveryKey(legalEntityId)); } catch { /* The committed server record remains authoritative. */ }
}

function newLine(): IssueLineDraft {
  return { id: crypto.randomUUID(), productVariantId: "", uomId: "", conversionFactor: 1, quantity: "", locationId: "", lotId: "", serialId: "" };
}

interface IssueLineEditorProps {
  readonly line: IssueLineDraft;
  readonly lineNumber: number;
  readonly legalEntityId: string;
  readonly warehouseId: string;
  readonly operationalDate: string;
  readonly warehouse?: Warehouse | undefined;
  readonly canReadStock: boolean;
  readonly canReadTraceability: boolean;
  readonly onChange: (line: IssueLineDraft) => void;
  readonly onRemove?: () => void;
  readonly canRemove: boolean;
  readonly onInsufficientChange: (lineId: string, insufficient: boolean) => void;
  readonly validationMessage?: string | undefined;
  readonly disabled?: boolean;
}

function IssueLineEditor({ line, lineNumber, legalEntityId, warehouseId, operationalDate, warehouse, canReadStock, canReadTraceability, onChange, onRemove, canRemove, onInsufficientChange, validationMessage, disabled = false }: IssueLineEditorProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const { data: uoms = [] } = useProductUoms(line.productVariantId, { legalEntityId });
  const effectiveUoms = uoms.filter((uom) => uom.status === "Active" && uom.effectiveFrom <= operationalDate && (!uom.effectiveTo || operationalDate <= uom.effectiveTo));
  const selectedUom = effectiveUoms.find((uom) => uom.uomId === line.uomId);
  const { data: locations = [] } = useLocations(legalEntityId, warehouse?.locationMode === "WarehouseOnly" ? undefined : warehouseId || undefined);
  const { data: lots = [] } = useInventoryLots(legalEntityId, canReadTraceability);
  const { data: serials = [] } = useInventorySerials(legalEntityId, canReadTraceability);
  const availabilityQuery = useCompleteProductBalances(legalEntityId, line.productVariantId || undefined, warehouseId || undefined, canReadStock);
  const balances = (availabilityQuery.data ?? []).filter((balance) =>
    balance.stockStatus === "Available"
    && (!line.locationId || balance.locationId === line.locationId)
    && (!line.lotId || balance.lotId === line.lotId)
    && (!line.serialId || balance.serialId === line.serialId)
  );
  const availability = summarizeStockBalances(balances);
  const baseQuantity = selectedUom && line.quantity ? multiplyQuantities(line.quantity, selectedUom.factorToBase) : "0";
  const insufficient = Boolean(line.quantity && line.productVariantId && selectedUom)
    && canReadStock && compareQuantities(baseQuantity, availability.availableBaseQuantity) > 0;
  useEffect(() => onInsufficientChange(line.id, insufficient), [line.id, insufficient, onInsufficientChange]);
  useEffect(() => {
    if (disabled || !line.productVariantId || effectiveUoms.length === 0) return;
    const nextUom = selectedUom ?? effectiveUoms.find((uom) => uom.isBase) ?? effectiveUoms[0];
    if (nextUom && (line.uomId !== nextUom.uomId || line.conversionFactor !== nextUom.factorToBase))
      onChange({ ...line, uomId: nextUom.uomId, conversionFactor: nextUom.factorToBase });
  }, [disabled, effectiveUoms, line, onChange, selectedUom]);

  const update = (changes: Partial<IssueLineDraft>) => onChange({ ...line, ...changes });
  const setUom = (uomId: string) => {
    const uom = effectiveUoms.find((candidate) => candidate.uomId === uomId);
    update({ uomId, conversionFactor: uom?.factorToBase ?? 1, ...(uom ? {} : { quantity: "" }) });
  };

  return (
    <section aria-label={t("operations.lineLabel", { number: lineNumber })} style={{ display: "grid", gap: "0.75rem", padding: "1rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)" }}>
      <header style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem" }}>
        <h3 style={{ margin: 0, fontSize: "0.95rem", color: "var(--color-content-primary)" }}>{t("operations.lineLabel", { number: lineNumber })}</h3>
        {canRemove && <Button type="button" variant="secondary" size="compact" isDisabled={disabled} onPress={onRemove}>{t("operations.removeLine")}</Button>}
      </header>
      <InventoryProductPicker
        label={t("operations.product")}
        value={line.productVariantId}
        disabled={disabled}
        onChange={(productVariantId) => update({ productVariantId, uomId: "", conversionFactor: 1, quantity: "", locationId: "", lotId: "", serialId: "" })}
        isRequired
      />
      <div style={{ display: "grid", gridTemplateColumns: "minmax(0, 1fr) minmax(0, 1fr)", gap: "0.75rem" }}>
        <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
          {t("operations.uom")}
          <select value={line.uomId} onChange={(event) => setUom(event.target.value)} disabled={disabled || !line.productVariantId} required aria-label={t("operations.uom")} style={selectStyle}>
            <option value="">{t("common.select")}</option>
            {effectiveUoms.map((uom) => <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>)}
          </select>
        </label>
        <TextField label={t("operations.quantity")} value={line.quantity} onChange={(quantity) => update({ quantity })} isRequired isDisabled={disabled || !line.productVariantId || !line.uomId} />
      </div>
      {validationMessage && <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)", fontSize: "0.8125rem" }}>{validationMessage}</p>}
      {warehouse?.locationMode !== "WarehouseOnly" && (
        <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
          {t("operations.location")}
          <select value={line.locationId} onChange={(event) => update({ locationId: event.target.value, serialId: "" })} disabled={disabled || !warehouseId} aria-label={t("operations.location")} style={selectStyle}>
            <option value="">{t("operations.allLocations")}</option>
            {locations.filter((location) => location.active && location.canPickFrom).map((location) => <option key={location.id} value={location.id}>{location.code} - {location.name}</option>)}
          </select>
        </label>
      )}
      {canReadStock && <InventoryAvailabilityPanel
        title={t("operations.availableBeforeIssue")}
        summary={availability}
        hasSelection={Boolean(line.productVariantId && warehouseId)}
        isLoading={availabilityQuery.isLoading}
        isInsufficient={insufficient}
      />}
      {availabilityQuery.isError && <div role="alert" style={{ display: "flex", gap: "0.5rem", alignItems: "center", flexWrap: "wrap" }}>
        <span>{t("errors.stockDataLoadFailedDescription")}</span>
        <Button type="button" variant="secondary" size="compact" onPress={() => void availabilityQuery.refetch()}>{t("common.retry")}</Button>
      </div>}
      {canReadTraceability && <details>
        <summary style={{ cursor: "pointer", color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>{t("operations.traceabilityDetails")}</summary>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: "0.75rem", paddingBlockStart: "0.75rem" }}>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.lotNumber")}
            <select value={line.lotId} onChange={(event) => update({ lotId: event.target.value, serialId: "" })} disabled={disabled} aria-label={t("operations.lotNumber")} style={selectStyle}>
              <option value="">{t("common.select")}</option>
              {lots.filter((lot) => lot.productVariantId === line.productVariantId && lot.status === "Active").map((lot) => <option key={lot.id} value={lot.id}>{lot.lotNumber}</option>)}
            </select>
          </label>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.serialNumber")}
            <select value={line.serialId} onChange={(event) => {
              const serial = serials.find((candidate) => candidate.id === event.target.value);
              update({ serialId: event.target.value, lotId: "", ...(serial?.currentLocationId ? { locationId: serial.currentLocationId } : {}) });
            }} disabled={disabled} aria-label={t("operations.serialNumber")} style={selectStyle}>
              <option value="">{t("common.select")}</option>
              {serials.filter((serial) => serial.productVariantId === line.productVariantId && serial.status === "OnHand" && serial.currentWarehouseId === warehouseId && (!line.locationId || serial.currentLocationId === line.locationId)).map((serial) => <option key={serial.id} value={serial.id}>{serial.serialNumber}</option>)}
            </select>
          </label>
        </div>
      </details>}
      {line.uomId && selectedUom && <small style={{ color: "var(--color-content-muted)" }}>{t("operations.baseQuantityLabel")} <bdi dir="ltr">{baseQuantity}</bdi></small>}
    </section>
  );
}

const selectStyle: React.CSSProperties = {
  width: "100%", minHeight: "2.5rem", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)",
  border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)", color: "var(--color-content-primary)"
};

export interface IssueStockModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canOverrideNegative?: boolean;
  readonly canReadStock?: boolean;
  readonly canReadTraceability?: boolean;
  readonly initialProductVariantId?: string;
  readonly initialWarehouseId?: string;
  readonly initialProjectId?: string;
}

export function IssueStockModal({ isOpen, onClose, legalEntityId, warehouses, canOverrideNegative = false, canReadStock = true, canReadTraceability = true, initialProductVariantId, initialWarehouseId, initialProjectId }: IssueStockModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;
  const [initialRecovery] = useState(() => readIssueRecovery(legalEntityId));
  const [documentId, setDocumentId] = useState(() => initialRecovery?.documentId ?? crypto.randomUUID());
  const [lines, setLines] = useState<IssueLineDraft[]>(() => initialRecovery?.lines.map(line => ({ ...line })) ?? [{ ...newLine(), productVariantId: initialProductVariantId ?? "" }]);
  const [warehouseId, setWarehouseId] = useState(() => initialRecovery?.warehouseId ?? initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
  const [opDate, setOpDate] = useState(() => initialRecovery?.operationalDate ?? today);
  const [postDate, setPostDate] = useState(() => initialRecovery?.postingDate ?? today);
  const [purposeCode, setPurposeCode] = useState<IssueStockBatchRequest["purposeCode"]>(() => initialRecovery?.purposeCode ?? "InternalConsumption");
  const [allowNegativeOverride, setAllowNegativeOverride] = useState(() => initialRecovery?.allowNegativeOverride ?? false);
  const [recoverySubmitted, setRecoverySubmitted] = useState(() => initialRecovery?.submitted ?? false);
  const [insufficientLineIds, setInsufficientLineIds] = useState<ReadonlySet<string>>(() => new Set());
  const [lineErrors, setLineErrors] = useState<Readonly<Record<string, string>>>({});
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successInfo, setSuccessInfo] = useState<string | null>(null);
  const [isCommitted, setIsCommitted] = useState(false);
  const { issueStockBatch } = useInventoryMutations(legalEntityId);
  const selectedWarehouse = warehouses.find((warehouse) => warehouse.id === warehouseId);
  const hasInvalidDates = !opDate || !postDate;
  const isPending = issueStockBatch.isPending;

  useEffect(() => {
    if (isCommitted) return;
    saveIssueRecovery({ legalEntityId, documentId, lines, warehouseId, operationalDate: opDate, postingDate: postDate, purposeCode: purposeCode ?? "InternalConsumption", allowNegativeOverride, submitted: recoverySubmitted });
  }, [legalEntityId, documentId, lines, warehouseId, opDate, postDate, purposeCode, allowNegativeOverride, recoverySubmitted, isCommitted]);

  const normalizedLines = useMemo(() => lines.map((line) => ({
    line,
    quantity: line.quantity.trim(),
    uomId: line.uomId.trim()
  })), [lines]);

  const updateLine = useCallback((id: string, updated: IssueLineDraft) => {
    setLines((current) => current.map((line) => line.id === id ? updated : line));
    setLineErrors((current) => { if (!(id in current)) return current; const next = { ...current }; delete next[id]; return next; });
  }, []);
  const updateInsufficient = useCallback((lineId: string, insufficient: boolean) => {
    setInsufficientLineIds((current) => {
      const alreadyInsufficient = current.has(lineId);
      if (alreadyInsufficient === insufficient) return current;
      const next = new Set(current);
      if (insufficient) next.add(lineId); else next.delete(lineId);
      return next;
    });
  }, []);

  const closeDialog = () => {
    if (isCommitted) {
      setDocumentId(crypto.randomUUID());
      setLines([{ ...newLine(), productVariantId: initialProductVariantId ?? "" }]);
      setWarehouseId(initialWarehouseId ?? (warehouses.length === 1 ? warehouses[0]?.id ?? "" : ""));
      setOpDate(today);
      setPostDate(today);
      setPurposeCode("InternalConsumption");
      setAllowNegativeOverride(false);
      setInsufficientLineIds(new Set());
      setLineErrors({});
      setErrorMessage(null);
      setSuccessInfo(null);
      setIsCommitted(false);
      issueStockBatch.reset();
    }
    onClose();
  };

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setErrorMessage(null);
    setLineErrors({});
    setSuccessInfo(null);
    const nextLineErrors: Record<string, string> = {};
    for (const line of lines) {
      if (!line.productVariantId || !line.uomId) nextLineErrors[line.id] = t("operations.batchLineRequired");
      else if (!line.quantity || !Number.isFinite(Number(line.quantity)) || Number(line.quantity) <= 0) nextLineErrors[line.id] = t("operations.batchLineQuantityInvalid");
    }
    setLineErrors(nextLineErrors);
    if (!warehouseId || !opDate || !postDate || Object.keys(nextLineErrors).length > 0) {
      setErrorMessage(t("operations.batchRequiredFields"));
      return;
    }
    const serialIds = lines.map((line) => line.serialId).filter(Boolean);
    if (new Set(serialIds).size !== serialIds.length) {
      setErrorMessage(t("operations.duplicateSerialLine"));
      return;
    }
    if (!recoverySubmitted && !allowNegativeOverride && lines.some((line) => insufficientLineIds.has(line.id))) {
      setErrorMessage(t("operations.insufficientWarning"));
      return;
    }

    const request: IssueStockBatchRequest = {
        documentId,
        purposeCode: purposeCode ?? "InternalConsumption",
        lines: normalizedLines.map(({ line, quantity }) => ({
          lineId: line.id,
          movement: {
            productVariantId: line.productVariantId,
            warehouseId,
            locationId: line.locationId || null,
            enteredUomId: line.uomId,
            enteredQuantity: Number(quantity),
            expectedConversionFactorSnapshot: line.conversionFactor,
            operationalDate: opDate,
            postingDate: postDate,
            idempotencyKey: `issue-batch:${documentId}:${line.id}`,
            sourceModule: "inventory",
            sourceDocumentId: documentId,
            ...(initialProjectId ? { projectId: initialProjectId } : {}),
            status: "Available",
            lotId: line.lotId || null,
            serialId: line.serialId || null
          }
        }))
      };
    saveIssueRecovery({ legalEntityId, documentId, lines, warehouseId, operationalDate: opDate, postingDate: postDate, purposeCode: purposeCode ?? "InternalConsumption", allowNegativeOverride, submitted: true });
    setRecoverySubmitted(true);
    try {
      const result = await issueStockBatch.mutateAsync(request);
      clearIssueRecovery(legalEntityId);
      setRecoverySubmitted(false);
      setSuccessInfo(t("operations.batchIssueSuccess", { count: result.operations.length }));
      setIsCommitted(true);
    } catch (error) {
      const mapped = mapInventoryError(error);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
      if (error instanceof ApiError && error.status >= 400 && error.status < 500 && error.status !== 408 && error.status !== 429
          && !["inventory.idempotency_conflict", "inventory.batch_replay_incomplete"].includes(mapped.code)) {
        setRecoverySubmitted(false);
      }
    }
  };

  if (!isOpen) return null;
  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => !open && closeDialog()} title={t("operations.issueTitle")} size="large">
      <form onSubmit={handleSubmit} style={{ display: "grid", gap: "1rem" }}>
        {initialProjectId ? <p role="status" style={{ margin: 0 }}>{t("operations.projectContextNotice")}</p> : null}
        {errorMessage && <Alert variant="danger" title={t("errors.stockDataLoadFailed")}>{errorMessage}</Alert>}
        {recoverySubmitted && !isCommitted && <p role="status">{t("operations.issueRecoveryPending")}</p>}
        {successInfo && <div role="status" style={{ padding: "0.75rem", border: "1px solid var(--color-status-success)", borderRadius: "var(--radius-sm)", color: "var(--color-status-success)" }}>
          {successInfo}
        </div>}
        {!isCommitted && <>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.75rem" }}>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.warehouse")}
            <select value={warehouseId} onChange={(event) => {
              setWarehouseId(event.target.value);
              setLines((current) => current.map((line) => ({ ...line, locationId: "", lotId: "", serialId: "" })));
            }} disabled={recoverySubmitted} required aria-label={t("operations.warehouse")} style={selectStyle}>
              <option value="">{t("common.select")}</option>
              {warehouses.filter((warehouse) => warehouse.status === "Active").map((warehouse) => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
          <LocalDateField label={t("operations.operationalDate")} value={opDate} onChange={(value) => setOpDate(value ?? "")} isDisabled={recoverySubmitted} />
          <LocalDateField label={t("operations.postingDate")} value={postDate} onChange={(value) => setPostDate(value ?? "")} isDisabled={recoverySubmitted} />
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("operations.issuePurpose")}
            <select value={purposeCode ?? "InternalConsumption"} onChange={(event) => setPurposeCode(event.target.value as IssueStockBatchRequest["purposeCode"])} disabled={recoverySubmitted} required aria-label={t("operations.issuePurpose")} style={selectStyle}>
              <option value="InternalConsumption">{t("operations.issuePurposes.internalConsumption")}</option>
              <option value="DepartmentUse">{t("operations.issuePurposes.departmentUse")}</option>
              <option value="Samples">{t("operations.issuePurposes.samples")}</option>
              <option value="AuthorizedManual">{t("operations.issuePurposes.authorizedManual")}</option>
            </select>
          </label>
        </div>
        {lines.map((line, index) => <IssueLineEditor
          key={line.id}
          line={line}
          lineNumber={index + 1}
          legalEntityId={legalEntityId}
          warehouseId={warehouseId}
          operationalDate={opDate}
          warehouse={selectedWarehouse}
          canReadStock={canReadStock}
          canReadTraceability={canReadTraceability}
          onChange={(updated) => updateLine(line.id, updated)}
          canRemove={lines.length > 1}
          onInsufficientChange={updateInsufficient}
          validationMessage={lineErrors[line.id]}
          disabled={recoverySubmitted}
          onRemove={() => setLines((current) => current.filter((candidate) => candidate.id !== line.id))}
        />)}
        <div style={{ display: "flex", flexWrap: "wrap", justifyContent: "space-between", gap: "0.75rem" }}>
          <Button type="button" variant="secondary" isDisabled={isPending || recoverySubmitted || lines.length >= 500} onPress={() => setLines((current) => [...current, newLine()])}>{t("operations.addLine")}</Button>
          {canOverrideNegative && <label style={{ display: "flex", alignItems: "center", gap: "0.5rem", fontSize: "0.8125rem" }}>
            <input type="checkbox" checked={allowNegativeOverride} disabled={recoverySubmitted} onChange={(event) => setAllowNegativeOverride(event.target.checked)} />
            {t("operations.negativeOverrideCheckbox")}
          </label>}
        </div>
        </>}
        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
          <Button type="button" variant="secondary" onPress={closeDialog} isDisabled={isPending}>{isCommitted ? t("common.close") : t("common.cancel")}</Button>
          {!isCommitted && <Button type="submit" variant="primary" isLoading={isPending} isDisabled={isPending || hasInvalidDates}>
            {recoverySubmitted ? t("operations.retryIssue") : t("operations.confirmIssue")}
          </Button>}
        </div>
      </form>
    </Dialog>
  );
}
