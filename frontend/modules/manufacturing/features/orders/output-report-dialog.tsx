import React, { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { Select, SelectItem } from "../../../../components/primitives/select.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { useProductUoms, type ProductUom } from "../../../catalog/public.ts";
import { generateKey } from "../../../../core/api/http-client.ts";
import { useOutputDestinations, useOutputLocations, useReportOutputMutation } from "../../hooks/use-manufacturing.ts";
import type { ProductionOrder } from "../../types.ts";

const NO_UOMS: readonly ProductUom[] = [];

export interface OutputReportDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly order: ProductionOrder;
  readonly legalEntityId: string;
  readonly operationId?: string | undefined;
}

export function OutputReportDialog({
  isOpen,
  onClose,
  order,
  legalEntityId,
  operationId
}: OutputReportDialogProps): React.JSX.Element {
  const { t } = useTranslation("manufacturing");
  const outputMutation = useReportOutputMutation();
  const { data: loadedUoms, isLoading: isLoadingUoms, isError: isUomError, refetch: refetchUoms } = useProductUoms(
    order.productVariantId,
    { legalEntityId }
  );
  const productUoms = loadedUoms ?? NO_UOMS;
  const orderEffectiveAt = Date.parse(`${order.needDate.slice(0, 10)}T00:00:00.000Z`);
  const validUoms = productUoms.filter((unit) => unit.status === "Active"
    && Date.parse(unit.effectiveFrom) <= orderEffectiveAt
    && (!unit.effectiveTo || Date.parse(unit.effectiveTo) > orderEffectiveAt));
  const { data: loadedWarehouses, isLoading: isLoadingWarehouses, isError: isWarehouseError, refetch: refetchWarehouses } = useOutputDestinations(order.id, isOpen);
  const activeWarehouses = useMemo(() => loadedWarehouses ?? [], [loadedWarehouses]);

  const [quantity, setQuantity] = useState("");
  const [uomId, setUomId] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const [locationId, setLocationId] = useState("");
  const [errorCode, setErrorCode] = useState<string | null>(null);
  const idempotency = useRef({ key: generateKey(), payload: "" });

  const selectedUom = validUoms.find((unit) => unit.uomId === uomId);
  const selectedWarehouse = activeWarehouses.find((warehouse) => warehouse.id === warehouseId);
  const requiresLocation = Boolean(selectedWarehouse && selectedWarehouse.locationMode !== "WarehouseOnly");
  const { data: loadedLocations, isLoading: isLoadingLocations, isError: isLocationError, refetch: refetchLocations } = useOutputLocations(
    order.id,
    requiresLocation ? warehouseId : undefined
  );
  const locations = loadedLocations ?? [];
  const receivingLocations = locations.filter((location) => location.canReceiveInto);

  useEffect(() => {
    if (!isOpen) return;
    setQuantity("");
    setUomId("");
    setWarehouseId(activeWarehouses.length === 1 ? activeWarehouses[0]?.id ?? "" : "");
    setLocationId("");
    setErrorCode(null);
    idempotency.current = { key: generateKey(), payload: "" };
  }, [isOpen, order.id]);

  useEffect(() => {
    if (isOpen && !warehouseId && activeWarehouses.length === 1) {
      setWarehouseId(activeWarehouses[0]?.id ?? "");
    }
  }, [activeWarehouses, isOpen, warehouseId]);

  useEffect(() => {
    if (uomId && validUoms.some((unit) => unit.uomId === uomId)) return;
    const preferred = validUoms.find((unit) => unit.uomCode === order.uomCode)
      ?? validUoms.find((unit) => unit.isBase);
    setUomId(preferred?.uomId ?? "");
  }, [order.uomCode, uomId, validUoms]);

  useEffect(() => {
    if (!selectedWarehouse) {
      setLocationId("");
      return;
    }
    if (!requiresLocation) {
      setLocationId("");
      return;
    }
    if (receivingLocations.some((location) => location.id === locationId)) return;
    const preferred = receivingLocations.find((location) => location.id === selectedWarehouse.defaultLocationId)
      ?? (receivingLocations.length === 1 ? receivingLocations[0] : undefined);
    setLocationId(preferred?.id ?? "");
  }, [locationId, receivingLocations, requiresLocation, selectedWarehouse]);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    setErrorCode(null);
    const enteredQuantity = Number(quantity);
    if (!Number.isFinite(enteredQuantity) || enteredQuantity <= 0 || !selectedUom || !selectedWarehouse
      || (requiresLocation && !receivingLocations.some((location) => location.id === locationId))) {
      setErrorCode("manufacturing.output_context_required");
      return;
    }

    const request = {
      quantity: enteredQuantity,
      uomCode: selectedUom.uomCode,
      outputType: "Good" as const,
      operationId,
      warehouseId: selectedWarehouse.id,
      locationId: requiresLocation ? locationId : undefined,
      enteredUomId: selectedUom.uomId,
      conversionFactorSnapshot: selectedUom.factorToBase,
      productVariantId: order.productVariantId
    };
    const payloadIdentity = JSON.stringify(request);
    if (idempotency.current.payload !== payloadIdentity) {
      idempotency.current = { key: generateKey(), payload: payloadIdentity };
    }

    outputMutation.mutate(
      { orderId: order.id, request: { ...request, idempotencyKey: idempotency.current.key } },
      {
        onSuccess: onClose,
        onError: (error) => {
          const problem = error && typeof error === "object" && "problemDetails" in error
            ? (error as { problemDetails?: { code?: string } }).problemDetails
            : undefined;
          setErrorCode(problem?.code?.replace(/^manufacturing\./, "") ?? "generalFailure");
        }
      }
    );
  };

  const busy = isLoadingUoms || isLoadingWarehouses || (requiresLocation && isLoadingLocations);
  const loadFailed = isUomError || isWarehouseError || (requiresLocation && isLocationError);
  const canSubmit = !busy && !loadFailed && Boolean(quantity && selectedUom && selectedWarehouse)
    && (!requiresLocation || Boolean(locationId));
  const retryContext = () => {
    void Promise.allSettled([
      isUomError ? refetchUoms() : Promise.resolve(),
      isWarehouseError ? refetchWarehouses() : Promise.resolve(),
      requiresLocation && isLocationError ? refetchLocations() : Promise.resolve()
    ]);
  };

  return (
    <Dialog isOpen={isOpen} onClose={onClose} title={t("shopFloor.recordOutput")} description={t("shopFloor.outputInventoryContext")} size="medium">
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorCode ? (
          <div role="alert" style={{ padding: "0.75rem", background: "#fef2f2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>
            {t(`errors.${errorCode}`, { defaultValue: t("errors.generalFailure") })}
          </div>
        ) : null}
        {loadFailed ? (
          <div role="alert" style={{ padding: "0.75rem", background: "#fef2f2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>
            {t("errors.outputContextUnavailable")}
            <div style={{ marginTop: "0.5rem" }}><Button type="button" variant="secondary" onPress={retryContext}>{t("common.retry")}</Button></div>
          </div>
        ) : null}

        <TextField label={t("common.quantity")} type="number" value={quantity} onChange={setQuantity} min="0.0001" step="any" required />

        <Select label={t("common.unit")} placeholder={t("shopFloor.selectUnit")} selectedKey={uomId || null} onSelectionChange={(key) => setUomId(String(key ?? ""))} isRequired isDisabled={busy || loadFailed}>
          {validUoms.map((unit) => <SelectItem key={unit.uomId} id={unit.uomId} textValue={unit.uomCode}>{unit.uomCode}{unit.isBase ? ` (${t("shopFloor.baseUnit")})` : ""}</SelectItem>)}
        </Select>

        <Select label={t("shopFloor.warehouse")} placeholder={t("shopFloor.selectWarehouse")} selectedKey={warehouseId || null} onSelectionChange={(key) => { setWarehouseId(String(key ?? "")); setLocationId(""); }} isRequired isDisabled={busy || loadFailed}>
        {activeWarehouses.map((warehouse) => <SelectItem key={warehouse.id} id={warehouse.id} textValue={`${warehouse.name} ${warehouse.code}`}>{warehouse.name} ({warehouse.code})</SelectItem>)}
        </Select>

        {requiresLocation ? (
          <Select label={t("shopFloor.location")} placeholder={t("shopFloor.selectLocation")} selectedKey={locationId || null} onSelectionChange={(key) => setLocationId(String(key ?? ""))} isRequired isDisabled={busy || loadFailed}>
            {receivingLocations.map((location) => <SelectItem key={location.id} id={location.id} textValue={`${location.name} ${location.code}`}>{location.name} ({location.code})</SelectItem>)}
          </Select>
        ) : null}

        <p style={{ margin: 0, color: "var(--color-text-secondary)", fontSize: "0.8125rem" }}>{t("shopFloor.outputCostFromActuals")}</p>
        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem", marginTop: "1rem" }}>
          <Button type="button" variant="outline" onPress={onClose}>{t("common.cancel")}</Button>
          <Button type="submit" variant="primary" isDisabled={outputMutation.isPending || !canSubmit}>
            {outputMutation.isPending ? t("common.loading") : t("shopFloor.recordOutput")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
