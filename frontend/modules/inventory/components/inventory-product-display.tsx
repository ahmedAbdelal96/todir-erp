import React from "react";

export interface ResolvedProduct {
  readonly id: string;
  readonly nameAr: string;
  readonly nameEn: string;
  readonly sku: string;
  readonly uom: string;
  readonly barcode?: string | undefined;
}

export function resolveInventoryProduct(variantId?: string | null, isAr = true): { name: string; sku: string; uom: string; barcode?: string | undefined } {
  if (!variantId) {
    return { name: "—", sku: "—", uom: "EA" };
  }

  return {
    name: isAr ? "بيانات الصنف غير متاحة" : "Product data unavailable",
    sku: "—",
    uom: "EA"
  };
}

export interface InventoryProductDisplayProps {
  readonly productVariantId?: string | null;
  readonly displayName?: string | null | undefined;
  readonly sku?: string | null | undefined;
  readonly showSkuOnly?: boolean;
  readonly inline?: boolean;
}

export function InventoryProductDisplay({
  productVariantId,
  displayName,
  sku,
  showSkuOnly = false,
  inline = false
}: InventoryProductDisplayProps): React.JSX.Element {
  const isAr = document.documentElement.lang !== "en" && document.documentElement.dir !== "ltr";
  const resolved = resolveInventoryProduct(productVariantId, isAr);
  const safeSku = sku?.trim() && !looksLikeInternalIdentifier(sku.trim()) ? sku.trim() : resolved.sku;
  const product = {
    ...resolved,
    name: displayName?.trim() || resolved.name,
    sku: safeSku
  };

  if (showSkuOnly) {
    return (
      <span style={{ fontFamily: "monospace", fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
        {product.sku}
      </span>
    );
  }

  if (inline) {
    return (
      <span style={{ fontSize: "0.875rem" }}>
        <strong>{product.name}</strong>
        {" "}
        <span style={{ fontFamily: "monospace", fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
          ({product.sku})
        </span>
      </span>
    );
  }

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "0.125rem" }}>
      <span style={{ fontWeight: 600, color: "var(--color-content-primary, #0f172a)", fontSize: "0.875rem" }}>
        {product.name}
      </span>
      <span style={{ fontFamily: "monospace", fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
        {product.sku}
      </span>
    </div>
  );
}

function looksLikeInternalIdentifier(value: string): boolean {
  return /^[0-9a-f]{8}-[0-9a-f-]{27,}$/i.test(value) || /^[0-9a-f]{32}$/i.test(value);
}
