import React from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { LocalDateDisplay } from "../../../../components/fields/local-date-display.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import { toQty } from "../../utils.ts";
import type { LotView } from "./traceability-tab.tsx";
import { TraceabilityMovementHistory } from "./movement-history.tsx";

export interface LotDetailModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly lot: LotView;
}

export function LotDetailModal({
  isOpen,
  onClose,
  legalEntityId,
  lot
}: LotDetailModalProps): React.JSX.Element {
  const { t } = useTranslation("inventory");

  let badgeBg = "#dcfce7";
  let badgeColor = "#15803d";
  let labelKey = "traceability.expiryIndicators.active";
  if (lot.status === "ExpiringSoon") {
    badgeBg = "#fef3c7";
    badgeColor = "#b45309";
    labelKey = "traceability.expiryIndicators.expiringSoon";
  } else if (lot.status === "Expired") {
    badgeBg = "#fee2e2";
    badgeColor = "#b91c1c";
    labelKey = "traceability.expiryIndicators.expired";
  }

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("traceability.lotDetailTitle")}
      size="medium"
    >
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-muted)" }}>
          {t("traceability.lotDetailSubtitle")}
        </p>

        {/* Master Lot Overview Card */}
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
              {t("traceability.lotNumber")}
            </span>
            <strong style={{ color: "var(--color-brand-primary)", fontSize: "1rem" }}>
              {lot.lotNumber}
            </strong>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.currentStatus")}
            </span>
            <span
              style={{
                display: "inline-block",
                padding: "0.25rem 0.625rem",
                borderRadius: "var(--radius-full, 9999px)",
                fontSize: "0.75rem",
                fontWeight: 600,
                backgroundColor: badgeBg,
                color: badgeColor
              }}
            >
              {t(labelKey as any)}
            </span>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.product")}
            </span>
            <InventoryProductDisplay productVariantId={lot.productVariantId} displayName={lot.productDisplayName} sku={lot.productSku} />
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.supplierRef")}
            </span>
            <strong>{lot.supplierReference ?? "—"}</strong>
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.manufacturedDate")}
            </span>
            {lot.manufacturedOn ? <LocalDateDisplay value={lot.manufacturedOn} /> : "—"}
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("traceability.expiryDate")}
            </span>
            {lot.expiresOn ? <LocalDateDisplay value={lot.expiresOn} /> : "—"}
          </div>
          <div>
            <span style={{ color: "var(--color-content-muted)", display: "block", fontSize: "0.75rem" }}>
              {t("stock.onHand")}
            </span>
            <strong style={{ fontSize: "1rem", color: "var(--color-brand-primary)" }}>
              <QuantityDisplay value={toQty(lot.quantity)} />
            </strong>
          </div>
        </div>

        <TraceabilityMovementHistory legalEntityId={legalEntityId} identity={{ lotId: lot.id }} />

        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "0.5rem" }}>
          <Button variant="primary" onPress={onClose} type="button">
            {t("common.close")}
          </Button>
        </div>
      </div>
    </Dialog>
  );
}
