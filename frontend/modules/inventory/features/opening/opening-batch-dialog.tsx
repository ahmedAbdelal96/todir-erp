import React, { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../../../../components/primitives/button.tsx";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useProductUoms } from "../../../catalog/public.ts";
import { useInventoryMutations, useInventoryLots, useInventoryScope, useInventorySerials, useLocations } from "../../hooks/use-inventory-queries.ts";
import { inventoryApi } from "../../services/inventory-api.ts";
import { mapInventoryError, mapInventoryErrorCode } from "../../services/inventory-error-map.ts";
import { getLocalDateInputValue } from "../../../../components/formatting/date-formatter.ts";
import type {
  ConfirmStockMovementRequest,
  CreateOpeningStockBatchRequest,
  OpeningStockBatchView,
  OpeningStockBatchValidationView,
  Warehouse
} from "../../types.ts";

interface OpeningLineDraft {
  readonly key: string;
  readonly productVariantId: string;
  readonly locationId: string;
  readonly uomId: string;
  readonly quantity: string;
  readonly lotId: string;
  readonly serialId: string;
  readonly unitCost: string;
  readonly currencyCode: string;
  readonly legacyReference?: string;
}

interface OpeningBatchRecoverySnapshot {
  readonly legalEntityId: string;
  readonly batchId?: string | null;
  readonly batchKey: string;
  readonly warehouseId: string;
  readonly operationalDate: string;
  readonly postingDate: string;
  readonly lines: readonly OpeningLineDraft[];
}

function isOpeningBatchRecoverySnapshot(value: unknown, legalEntityId: string): value is OpeningBatchRecoverySnapshot {
  if (typeof value !== "object" || value === null) return false;
  const candidate = value as Partial<OpeningBatchRecoverySnapshot>;
  const isDate = (date: unknown): date is string => {
    if (typeof date !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return false;
    const parsed = new Date(`${date}T00:00:00Z`);
    return !Number.isNaN(parsed.valueOf()) && parsed.toISOString().slice(0, 10) === date;
  };
  if (candidate.legalEntityId !== legalEntityId || typeof candidate.batchKey !== "string"
      || candidate.batchKey.length < 1 || candidate.batchKey.length > 200
      || (candidate.batchId !== undefined && candidate.batchId !== null && typeof candidate.batchId !== "string")
      || typeof candidate.warehouseId !== "string" || !isDate(candidate.operationalDate) || !isDate(candidate.postingDate)
      || !Array.isArray(candidate.lines) || candidate.lines.length < 1 || candidate.lines.length > 500) return false;
  const identities = new Set<string>();
  return candidate.lines.every((line): line is OpeningLineDraft => {
    if (typeof line !== "object" || line === null
        || typeof line.key !== "string" || line.key.length < 1 || line.key.length > 120
        || typeof line.productVariantId !== "string" || typeof line.locationId !== "string"
        || typeof line.uomId !== "string" || typeof line.quantity !== "string"
        || typeof line.lotId !== "string" || typeof line.serialId !== "string"
        || typeof line.unitCost !== "string" || typeof line.currencyCode !== "string"
        || (line.legacyReference !== undefined && typeof line.legacyReference !== "string")
        || identities.has(line.key)) return false;
    identities.add(line.key);
    return true;
  });
}

function recoveryStorageKey(legalEntityId: string): string {
  return `erp.draft.inventory.openingBatch:${legalEntityId}`;
}

function readRecoverySnapshot(legalEntityId: string): string | null {
  try {
    const key = recoveryStorageKey(legalEntityId);
    const current = sessionStorage.getItem(key);
    if (current !== null) return current;
    const legacyKey = `inventory.openingBatch.recovery:${legalEntityId}`;
    const legacy = sessionStorage.getItem(legacyKey);
    if (legacy !== null) {
      sessionStorage.setItem(key, legacy);
      sessionStorage.removeItem(legacyKey);
    }
    return legacy;
  } catch { return null; }
}

function saveRecoverySnapshot(snapshot: OpeningBatchRecoverySnapshot): void {
  try { sessionStorage.setItem(recoveryStorageKey(snapshot.legalEntityId), JSON.stringify(snapshot)); } catch { /* Keep the current in-memory workflow usable when browser storage is unavailable. */ }
}

function clearRecoverySnapshot(legalEntityId: string): void {
  try { sessionStorage.removeItem(recoveryStorageKey(legalEntityId)); } catch { /* The server remains authoritative if browser storage is unavailable. */ }
}

interface OpeningLineEditorProps {
  readonly legalEntityId: string;
  readonly warehouse: Warehouse | undefined;
  readonly line: OpeningLineDraft;
  readonly lineNumber: number;
  readonly canManageValuation: boolean;
  readonly isDisabled?: boolean;
  readonly isLegacyReferenceImmutable?: boolean;
  readonly onChange: (line: OpeningLineDraft) => void;
  readonly onRemove?: (() => void) | undefined;
  readonly validation?: { readonly isValid: boolean; readonly errorCode: string | null } | undefined;
}

function OpeningLineEditor({ legalEntityId, warehouse, line, lineNumber, canManageValuation, isDisabled = false, isLegacyReferenceImmutable = false, onChange, onRemove, validation }: OpeningLineEditorProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const { data: productUoms = [] } = useProductUoms(line.productVariantId, { legalEntityId });
  const { data: locations = [] } = useLocations(legalEntityId, warehouse?.locationMode === "WarehouseOnly" ? undefined : warehouse?.id);
  const { data: lots = [] } = useInventoryLots(legalEntityId);
  const { data: serials = [] } = useInventorySerials(legalEntityId);
  const activeUoms = productUoms.filter(uom => uom.status === "Active");
  const productLots = lots.filter(lot => lot.productVariantId === line.productVariantId && lot.status === "Active");
  const productSerials = serials.filter(serial => serial.productVariantId === line.productVariantId && serial.status === "Available");
  const receivingLocations = locations.filter(location => location.active && location.canReceiveInto);
  const hasLocations = warehouse !== undefined && warehouse.locationMode !== "WarehouseOnly";

  useEffect(() => {
    if (!line.productVariantId || activeUoms.length === 0) return;
    const base = activeUoms.find(uom => uom.isBase)?.uomId ?? activeUoms[0]?.uomId;
    if (base && !activeUoms.some(uom => uom.uomId === line.uomId)) onChange({ ...line, uomId: base });
  }, [activeUoms, line, onChange]);

  useEffect(() => {
    if (!hasLocations || line.locationId || receivingLocations.length === 0) return;
    const defaultLocation = receivingLocations.find(location => location.id === warehouse?.defaultLocationId);
    const suggested = defaultLocation ?? (receivingLocations.length === 1 ? receivingLocations[0] : undefined);
    if (suggested) onChange({ ...line, locationId: suggested.id });
  }, [hasLocations, line, onChange, receivingLocations, warehouse?.defaultLocationId]);

  const showLot = productLots.length > 0;
  const showSerial = productSerials.length > 0;

  return (
    <section aria-label={t("opening.batchLine", { number: lineNumber })} style={{ display: "grid", gap: "0.75rem", padding: "1rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", backgroundColor: "var(--color-surface-card)" }}>
      <header style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: "0.75rem" }}>
        <strong>{t("opening.batchLine", { number: lineNumber })}</strong>
        <div style={{ display: "flex", alignItems: "center", gap: "0.75rem" }}>
          {validation && <span role="status" style={{ color: validation.isValid ? "var(--color-status-success)" : "var(--color-status-danger)" }}>{t(validation.isValid ? "opening.batchLineValid" : "opening.batchLineInvalidState")}</span>}
          {onRemove && <Button variant="ghost" size="small" onPress={onRemove}>{t("opening.removeBatchLine")}</Button>}
        </div>
      </header>
      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(10rem, 1fr))", gap: "0.75rem", alignItems: "end" }}>
        <InventoryProductPicker label={t("opening.product")} value={line.productVariantId} onChange={productVariantId => onChange({ ...line, productVariantId, uomId: "", lotId: "", serialId: "" })} isRequired disabled={isDisabled} />
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.quantity")}
          <input aria-label={t("opening.batchQuantity", { number: lineNumber })} type="number" min="0.000001" step="any" required disabled={isDisabled} value={line.quantity} onChange={event => onChange({ ...line, quantity: event.target.value })} />
        </label>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.uom")}
          <select aria-label={t("opening.batchUom", { number: lineNumber })} required disabled={isDisabled} value={line.uomId} onChange={event => onChange({ ...line, uomId: event.target.value })}>
            <option value="">{t("common.select")}</option>
            {activeUoms.map(uom => <option key={uom.uomId} value={uom.uomId}>{uom.uomCode}{uom.isBase ? ` (${t("operations.baseUom")})` : ""}</option>)}
          </select>
        </label>
      </div>
      {(hasLocations || showLot || showSerial) && <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(12rem, 1fr))", gap: "0.75rem" }}>
        {hasLocations && <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.location")}
          <select aria-label={t("opening.batchLocation", { number: lineNumber })} disabled={isDisabled} value={line.locationId} onChange={event => onChange({ ...line, locationId: event.target.value })}>
            <option value="">{t("common.select")}</option>
            {receivingLocations.map(location => <option key={location.id} value={location.id}>{location.code} · {location.name}</option>)}
          </select>
        </label>}
        {showLot && <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.lot")}
          <select aria-label={t("opening.batchLot", { number: lineNumber })} disabled={isDisabled} value={line.lotId} onChange={event => onChange({ ...line, lotId: event.target.value })}>
            <option value="">{t("common.select")}</option>
            {productLots.map(lot => <option key={lot.id} value={lot.id}>{lot.lotNumber}</option>)}
          </select>
        </label>}
        {showSerial && <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.serial")}
          <select aria-label={t("opening.batchSerial", { number: lineNumber })} disabled={isDisabled} value={line.serialId} onChange={event => onChange({ ...line, serialId: event.target.value })}>
            <option value="">{t("common.select")}</option>
            {productSerials.map(serial => <option key={serial.id} value={serial.id}>{serial.serialNumber}</option>)}
          </select>
        </label>}
      </div>}
      {canManageValuation && <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(12rem, 1fr))", gap: "0.75rem" }}>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.unitCost")}
          <input type="number" min="0" step="any" disabled={isDisabled} value={line.unitCost} onChange={event => onChange({ ...line, unitCost: event.target.value })} />
        </label>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("operations.currency")}
          <input value={line.currencyCode} disabled={isDisabled} onChange={event => onChange({ ...line, currencyCode: event.target.value.toUpperCase() })} maxLength={3} />
        </label>
      </div>}
      <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.legacyReference")}
        <input value={line.legacyReference ?? ""} disabled={isDisabled || isLegacyReferenceImmutable} maxLength={200} onChange={event => onChange({ ...line, legacyReference: event.target.value })} />
        {isLegacyReferenceImmutable && <span>{t("opening.legacyReferenceImmutable")}</span>}
      </label>
      {validation && !validation.isValid && <p role="alert" style={{ margin: 0 }}>{t(mapInventoryErrorCode(validation.errorCode).messageKey as never, { defaultValue: mapInventoryErrorCode(validation.errorCode).fallbackAr })}</p>}
    </section>
  );
}

export interface OpeningBatchDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canManageValuation: boolean;
  readonly canPost: boolean;
}

function newLine(currencyCode = ""): OpeningLineDraft {
  return { key: crypto.randomUUID(), productVariantId: "", locationId: "", uomId: "", quantity: "", lotId: "", serialId: "", unitCost: "", currencyCode, legacyReference: "" };
}

export function OpeningBatchDialog({ isOpen, onClose, legalEntityId, warehouses, canManageValuation, canPost }: OpeningBatchDialogProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const { baseCurrencyCode = "" } = useInventoryScope({ legalEntityId });
  const today = getLocalDateInputValue();
  const [warehouseId, setWarehouseId] = useState(warehouses.length === 1 ? warehouses[0]?.id ?? "" : "");
  const [operationalDate, setOperationalDate] = useState(today);
  const [postingDate, setPostingDate] = useState(today);
  const [lines, setLines] = useState<OpeningLineDraft[]>([newLine(baseCurrencyCode)]);
  const [batch, setBatch] = useState<OpeningStockBatchView | null>(null);
  const [validation, setValidation] = useState<OpeningStockBatchValidationView | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [isRecovering, setIsRecovering] = useState(false);
  const [recoveryFailed, setRecoveryFailed] = useState(false);
  const [recoveryAttempt, setRecoveryAttempt] = useState(0);
  const batchKey = useRef(`opening-batch-${crypto.randomUUID()}`);
  const recoveryAttemptedForEntity = useRef<string | null>(null);
  const { createOpeningStockBatch, correctOpeningStockBatchLine, validateOpeningStockBatch, postOpeningStockBatch } = useInventoryMutations(legalEntityId);
  const isMutating = createOpeningStockBatch.isPending || correctOpeningStockBatchLine.isPending
    || validateOpeningStockBatch.isPending || postOpeningStockBatch.isPending;
  const selectedWarehouse = warehouses.find(warehouse => warehouse.id === warehouseId);
  const canEdit = batch === null || (batch.status !== "Posted" && batch.lines.some(line => line.status !== "Posted"));
  const validationByIdentity = useMemo(() => new Map((validation?.lines ?? []).map(result => [result.externalLineIdentity, result])), [validation]);
  const batchLineByIdentity = useMemo(() => new Map((batch?.lines ?? []).map(result => [result.externalLineIdentity, result])), [batch]);

  useEffect(() => {
    if (!isOpen || !legalEntityId || recoveryAttemptedForEntity.current === legalEntityId) return;
    recoveryAttemptedForEntity.current = legalEntityId;
    let active = true;
    try {
      const raw = readRecoverySnapshot(legalEntityId);
      if (!raw) { setIsRecovering(false); return; }
      const parsed: unknown = JSON.parse(raw);
      if (!isOpeningBatchRecoverySnapshot(parsed, legalEntityId)) {
        clearRecoverySnapshot(legalEntityId);
        setIsRecovering(false);
        return;
      }
      const snapshot = parsed;
      setIsRecovering(true);
      setRecoveryFailed(false);
      const recoverByKey = () => inventoryApi.getOpeningStockBatchByIdempotencyKey(legalEntityId, snapshot.batchKey);
      const recoverBatch = snapshot.batchId
        ? inventoryApi.getOpeningStockBatch(legalEntityId, snapshot.batchId).catch(cause => {
          if (mapInventoryError(cause).code === "inventory.opening_batch_not_found") return recoverByKey();
          throw cause;
        })
        : recoverByKey();
      void recoverBatch.then(async recovered => {
        if (!active) return;
        const serverIdentities = new Set(recovered.lines.map(line => line.externalLineIdentity));
        if (serverIdentities.size !== snapshot.lines.length || snapshot.lines.some(line => !serverIdentities.has(line.key))) {
          clearRecoverySnapshot(legalEntityId);
          setIsRecovering(false);
          setRecoveryFailed(true);
          setError(t("errors.openingBatchIntegrityFailed"));
          return;
        }
        const preflight = await inventoryApi.validateOpeningStockBatch(legalEntityId, recovered.id);
        if (!active) return;
        batchKey.current = snapshot.batchKey;
        setWarehouseId(snapshot.warehouseId);
        setOperationalDate(snapshot.operationalDate);
        setPostingDate(snapshot.postingDate);
        setLines([...snapshot.lines]);
        setBatch(recovered);
        setValidation(preflight);
        setIsRecovering(false);
      }).catch(cause => {
        if (!active) return;
        recoveryAttemptedForEntity.current = null;
        const mapped = mapInventoryError(cause);
        const missing = mapped.code === "inventory.opening_batch_not_found";
        if (missing) {
          let snapshot: OpeningBatchRecoverySnapshot | null = null;
          try {
            const rawSnapshot = readRecoverySnapshot(legalEntityId);
            snapshot = rawSnapshot ? JSON.parse(rawSnapshot) as OpeningBatchRecoverySnapshot : null;
          } catch {
            clearRecoverySnapshot(legalEntityId);
          }
          if (isOpeningBatchRecoverySnapshot(snapshot, legalEntityId)) {
            batchKey.current = snapshot.batchKey;
            setWarehouseId(snapshot.warehouseId);
            setOperationalDate(snapshot.operationalDate);
            setPostingDate(snapshot.postingDate);
            setLines([...snapshot.lines]);
            setBatch(null);
            setValidation(null);
            setError(t("opening.batchDraftRestored"));
          } else {
            clearRecoverySnapshot(legalEntityId);
            setError(t(mapped.messageKey as never, { defaultValue: mapped.fallbackAr }));
          }
        } else {
          setRecoveryFailed(true);
          setError(t(mapped.messageKey as never, { defaultValue: mapped.fallbackAr }));
        }
        setIsRecovering(false);
      });
    } catch {
      clearRecoverySnapshot(legalEntityId);
    }
    return () => { active = false; };
  }, [isOpen, legalEntityId, recoveryAttempt, t]);

  useEffect(() => {
    if (!batch) {
      const hasDraftData = warehouseId !== "" || lines.some(line => line.productVariantId !== "" || line.quantity !== ""
        || line.locationId !== "" || line.lotId !== "" || line.serialId !== "" || line.unitCost !== "");
      if (hasDraftData) {
        saveRecoverySnapshot({ legalEntityId, batchKey: batchKey.current, warehouseId, operationalDate, postingDate, lines });
      }
      return;
    }
    if (batch.status === "Posted" || batch.postedLines === batch.totalLines) {
      clearRecoverySnapshot(legalEntityId);
      return;
    }
    const snapshot: OpeningBatchRecoverySnapshot = {
      legalEntityId,
      batchId: batch.id,
      batchKey: batchKey.current,
      warehouseId,
      operationalDate,
      postingDate,
      lines
    };
    saveRecoverySnapshot(snapshot);
  }, [batch, legalEntityId, lines, operationalDate, postingDate, warehouseId]);

  useEffect(() => {
    if (isOpen) return;
    setError(null);
  }, [isOpen]);

  const updateLine = (updated: OpeningLineDraft) => setLines(current => current.map(line => line.key === updated.key ? updated : line));

  const makeMovement = (line: OpeningLineDraft): ConfirmStockMovementRequest => ({
    productVariantId: line.productVariantId,
    warehouseId,
    locationId: line.locationId || null,
    enteredUomId: line.uomId,
    enteredQuantity: Number(line.quantity),
    operationalDate,
    postingDate,
    idempotencyKey: `opening-line-${line.key}`,
    sourceModule: "inventory",
    unitCost: canManageValuation && line.unitCost ? Number(line.unitCost) : null,
    currencyCode: canManageValuation && line.unitCost ? line.currencyCode : null,
    lotId: line.lotId || null,
    serialId: line.serialId || null
  });

  const runValidation = async (current: OpeningStockBatchView) => {
    const snapshot: OpeningBatchRecoverySnapshot = {
      legalEntityId,
      batchId: current.id,
      batchKey: batchKey.current,
      warehouseId,
      operationalDate,
      postingDate,
      lines
    };
    saveRecoverySnapshot(snapshot);
    setBatch(current);
    const result = await validateOpeningStockBatch.mutateAsync(current.id);
    setBatch(current);
    setValidation(result);
    return result;
  };

  const createOrCorrect = async () => {
    if (isRecovering || recoveryFailed) return;
    if (!warehouseId || lines.length < 1 || lines.length > 500 || postingDate < operationalDate || lines.some(line =>
      !line.productVariantId || !line.uomId || !Number.isFinite(Number(line.quantity)) || Number(line.quantity) <= 0
      || (line.serialId && Number(line.quantity) !== 1) || (line.serialId && line.lotId)
      || (line.unitCost !== "" && (!Number.isFinite(Number(line.unitCost)) || Number(line.unitCost) < 0 || line.currencyCode.length !== 3)))) {
      setError(t("opening.batchFormInvalid"));
      return;
    }
    setError(null);
    try {
      let current = batch;
      if (!current) {
        saveRecoverySnapshot({ legalEntityId, batchKey: batchKey.current, warehouseId, operationalDate, postingDate, lines });
        const request: CreateOpeningStockBatchRequest = {
          idempotencyKey: batchKey.current,
          lines: lines.map(line => ({ externalLineIdentity: line.key, movement: makeMovement(line), legacyReference: line.legacyReference?.trim() || null }))
        };
        current = await createOpeningStockBatch.mutateAsync(request);
      } else {
        for (const line of lines) {
          const result = validationByIdentity.get(line.key);
          const persisted = batchLineByIdentity.get(line.key);
          if (result && !result.isValid && persisted && persisted.status !== "Posted") {
            current = await correctOpeningStockBatchLine.mutateAsync({
              batchId: current.id,
              lineId: persisted.id,
              request: { expectedRequestHash: persisted.requestHash, movement: makeMovement(line) }
            });
          }
        }
      }
      await runValidation(current);
    } catch (cause) {
      const mapped = mapInventoryError(cause);
      setError(t(mapped.messageKey as never, { defaultValue: mapped.fallbackAr }));
    }
  };

  const post = async () => {
    if (isRecovering || recoveryFailed || !batch || !validation || validation.invalidLines > 0) return;
    setError(null);
    try {
      const result = await postOpeningStockBatch.mutateAsync(batch.id);
      setBatch(result);
    } catch (cause) {
      const mapped = mapInventoryError(cause);
      setError(t(mapped.messageKey as never, { defaultValue: mapped.fallbackAr }));
    }
  };

  const startNewBatch = () => {
    clearRecoverySnapshot(legalEntityId);
    recoveryAttemptedForEntity.current = legalEntityId;
    setBatch(null);
    setValidation(null);
    setLines([newLine(baseCurrencyCode)]);
    setWarehouseId(warehouses.length === 1 ? warehouses[0]?.id ?? "" : "");
    setOperationalDate(today);
    setPostingDate(today);
    setError(null);
    setRecoveryFailed(false);
    batchKey.current = `opening-batch-${crypto.randomUUID()}`;
  };

  const retryRecovery = () => {
    setError(null);
    setRecoveryAttempt(value => value + 1);
  };

  return <Dialog isOpen={isOpen} onOpenChange={open => !open && onClose()} title={t("opening.createBatch")} size="large">
    <div style={{ display: "grid", gap: "1rem", maxHeight: "70vh", overflowY: "auto", padding: "0.25rem" }}>
      {error && <div role="alert" style={{ padding: "0.75rem", border: "1px solid var(--color-status-danger)", borderRadius: "var(--radius-sm)", color: "var(--color-status-danger)" }}>{error}</div>}
      {batch && <div role="status" style={{ padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-sm)" }}>
        {t("opening.batchProgress", { posted: batch.postedLines, total: batch.totalLines })}
      </div>}
      {isRecovering && <div role="status" aria-live="polite">{t("opening.recoveringBatch")}</div>}
      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(12rem, 1fr))", gap: "0.75rem" }}>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.warehouse")}
          <select required disabled={!canEdit || isRecovering || recoveryFailed || isMutating} value={warehouseId} onChange={event => setWarehouseId(event.target.value)}>
            <option value="">{t("common.select")}</option>
            {warehouses.filter(warehouse => warehouse.status === "Active").map(warehouse => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} · {warehouse.name}</option>)}
          </select>
        </label>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("operations.operationalDate")}
          <input type="date" required disabled={!canEdit || isRecovering || recoveryFailed || isMutating} value={operationalDate} onChange={event => setOperationalDate(event.target.value)} />
        </label>
        <label style={{ display: "grid", gap: "0.25rem" }}>{t("opening.postingDate")}
          <input type="date" required disabled={!canEdit || isRecovering || recoveryFailed || isMutating} value={postingDate} onChange={event => setPostingDate(event.target.value)} />
        </label>
      </div>
      {lines.map((line, index) => <OpeningLineEditor key={line.key} legalEntityId={legalEntityId} warehouse={selectedWarehouse} line={line} lineNumber={index + 1} canManageValuation={canManageValuation} isDisabled={isRecovering || recoveryFailed || isMutating || !canEdit} isLegacyReferenceImmutable={batch !== null} onChange={updateLine} onRemove={!batch && lines.length > 1 && !isRecovering && !recoveryFailed && !isMutating ? () => setLines(current => current.filter(item => item.key !== line.key)) : undefined} validation={validationByIdentity.get(line.key)} />)}
      {!batch && lines.length < 500 && <Button variant="secondary" isDisabled={isRecovering || recoveryFailed || isMutating} onPress={() => setLines(current => [...current, newLine(baseCurrencyCode)])}>{t("opening.addBatchLine")}</Button>}
      <div style={{ display: "flex", justifyContent: "flex-end", flexWrap: "wrap", gap: "0.75rem" }}>
        <Button variant="secondary" onPress={onClose}>{t("common.close")}</Button>
        {recoveryFailed && <Button variant="secondary" onPress={retryRecovery}>{t("opening.retryBatchRecovery")}</Button>}
        {!batch?.status || batch.status !== "Posted" ? <>
          <Button variant="secondary" isDisabled={isRecovering || recoveryFailed} onPress={createOrCorrect} isLoading={createOpeningStockBatch.isPending || correctOpeningStockBatchLine.isPending || validateOpeningStockBatch.isPending}>
            {batch ? t("opening.recheckBatch") : t("opening.validateBatch")}
          </Button>
          {canPost && <Button variant="primary" onPress={post} isDisabled={isRecovering || recoveryFailed || isMutating || !batch || !validation || validation.invalidLines > 0 || batch.postedLines === batch.totalLines} isLoading={postOpeningStockBatch.isPending}>{t("opening.postBatch")}</Button>}
        </> : <Button variant="primary" onPress={startNewBatch}>{t("opening.createAnotherBatch")}</Button>}
      </div>
    </div>
  </Dialog>;
}
