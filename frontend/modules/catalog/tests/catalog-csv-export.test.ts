import assert from "node:assert/strict";
import test from "node:test";
import { buildSelectedProductsCsv } from "../csv-export.ts";
import type { ProductSummary } from "../types.ts";

function product(displayName: string, sku = "SKU-1"): ProductSummary {
  return {
    id: "internal-id",
    defaultVariantId: "internal-variant-id",
    displayName,
    nature: "Goods",
    sku,
    baseUomCode: "EA",
    status: "Active",
    updatedAt: "2026-01-01T00:00:00Z",
    version: 1
  };
}

test("selected Catalog CSV quotes delimiters and neutralizes spreadsheet formulas", () => {
  const csv = buildSelectedProductsCsv([
    product('Widget, "premium"', "=HYPERLINK(\"https://example.invalid\")"),
    product("  +SUM(1,1)"),
    product("\t@cmd"),
    product("-10")
  ]);

  assert.equal(csv.split(/\r?\n/).filter(Boolean).length, 5);
  assert.match(csv, /"Widget, ""premium""","'=HYPERLINK\(""https:\/\/example\.invalid""\)"/);
  assert.match(csv, /"'  \+SUM\(1,1\)"/);
  assert.match(csv, /"'\t@cmd"/);
  assert.match(csv, /"'-10"/);
});

test("empty selected Catalog export remains header-only", () => {
  assert.equal(buildSelectedProductsCsv([]), "Name,SKU,Nature,Category,Brand,Unit,Status\n");
});
