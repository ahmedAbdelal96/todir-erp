import React from "react";
import { resolvePurchasingProduct } from "./purchasing-product-resolver.ts";

export interface PurchasingProductDisplayProps {
  readonly variantId?: string | null | undefined;
  readonly description?: string | undefined;
  readonly showSku?: boolean | undefined;
  readonly showUom?: boolean | undefined;
  readonly authoritativeSku?: string | null | undefined;
  readonly authoritativeUom?: string | null | undefined;
}

export function PurchasingProductDisplay({
  variantId,
  description,
  showSku = true,
  showUom = true,
  authoritativeSku,
  authoritativeUom
}: PurchasingProductDisplayProps): React.JSX.Element {
  const isAr = document.documentElement.lang !== "en" && document.documentElement.dir !== "ltr";
  const product = resolvePurchasingProduct(variantId, isAr);
  const displayName = description || product.name;
  const sku = authoritativeSku === undefined ? product.sku : authoritativeSku;
  const uom = authoritativeUom === undefined ? product.uom : authoritativeUom;

  return (
    <div style={{ display: "inline-flex", minWidth: 0, maxWidth: "100%", flexDirection: "column", gap: "0.125rem", overflowWrap: "anywhere", wordBreak: "break-word" }}>
      <span style={{ fontWeight: 600, color: "var(--color-content-primary, #0f172a)", fontSize: "0.875rem" }}>
        {displayName}
      </span>
      {(showSku || showUom) && (
        <div style={{ display: "flex", minWidth: 0, maxWidth: "100%", flexWrap: "wrap", gap: "0.5rem", alignItems: "center", fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
          {showSku && sku && (
            <span style={{ minWidth: 0, maxWidth: "100%", whiteSpace: "normal", overflowWrap: "anywhere", wordBreak: "break-all", fontFamily: "monospace", backgroundColor: "var(--color-surface-subtle, #f1f5f9)", padding: "0.125rem 0.375rem", borderRadius: "0.25rem" }}>
              <bdi dir="ltr">{sku}</bdi>
            </span>
          )}
          {showUom && uom && (
            <span style={{ whiteSpace: "nowrap" }}>· <bdi dir="ltr">{uom}</bdi></span>
          )}
        </div>
      )}
    </div>
  );
}
