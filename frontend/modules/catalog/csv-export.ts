import type { ProductSummary } from "./types.ts";

const headers = ["Name", "SKU", "Nature", "Category", "Brand", "Unit", "Status"] as const;

function csvCell(value: string): string {
  const safe = /^[\u0000-\u0020\u00a0]*[=+\-@]/u.test(value) ? `'${value}` : value;
  return `"${safe.replaceAll('"', '""')}"`;
}

export function buildSelectedProductsCsv(products: readonly ProductSummary[]): string {
  const rows = products.map((product) => [
    product.displayName,
    product.sku ?? "",
    product.nature,
    product.categoryName ?? "",
    product.brandName ?? "",
    product.baseUomCode ?? "",
    product.status
  ].map(csvCell).join(","));
  return `${headers.join(",")}\n${rows.join("\n")}${rows.length ? "\n" : ""}`;
}
