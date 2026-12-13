import React from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import type { SerialView } from "./traceability-tab.tsx";
import { TraceabilityMovementHistory } from "./movement-history.tsx";

export interface SerialDetailModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly serial: SerialView;
}

export function SerialDetailModal({
  isOpen,
  onClose,
  legalEntityId,
  serial
}: SerialDetailModalProps): React.JSX.Element {
  const { t } = useTranslation("inventory");


  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("traceability.serialDetailTitle")}
      size="medium"
    >
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-muted)" }}>
          {t("traceability.serialDetailSubtitle")}
        </p>

        {/* Master Serial Overview Card */}
        <div
          style={{
            padding: "1rem",
            backgroundColor: "var(--color-surface-subtle, #f8fafc)",
            border: "1px solid var(--color-border-default)",
            borderRadius: "var(--radius-md)",
            display: "grid",
            gridTemplateColumns: "1fr 1fr",
            gap: "0.75rem",
            fontSize: "0.875rem"
          }}
        >
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.serialNumber")}
            </span>
            <strong style={{ color: "var(--color-brand-primary)", fontSize: "1rem", fontFamily: "monospace" }}>
              {serial.serialNumber}
            </strong>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.currentStatus")}
            </span>
            <strong>{t(`traceability.lifecycleStages.${serial.lifecycleStage}` as any, { defaultValue: t("common.notAvailable") })}</strong>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.product")}
            </span>
            <InventoryProductDisplay productVariantId={serial.productVariantId} displayName={serial.productDisplayName} sku={serial.productSku} />
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("stock.warehouse")}
            </span>
            <strong>{serial.warehouseName}</strong>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("stock.location")}
            </span>
            <strong>{serial.locationName}</strong>
          </div>
        </div>

        {/* Persisted movement and source history from the Inventory owner API. */}
        <TraceabilityMovementHistory legalEntityId={legalEntityId} identity={{ serialId: serial.id }} />

        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "0.5rem" }}>
          <Button variant="primary" onPress={onClose} type="button">
            {t("common.close")}
          </Button>
        </div>
      </div>
    </Dialog>
  );
}
