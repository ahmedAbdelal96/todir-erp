import { describe, it } from "node:test";
import assert from "node:assert/strict";
import {
  INVENTORY_INTELLIGENCE_CODE,
  INVENTORY_METRIC_LABEL_KEYS,
  INVENTORY_RULE_ROUTE,
  canOpenInventoryRuleRoute,
  buildInventoryAnalysisHistoryQuery,
  inventoryAnalysisRequestSignature,
  isExactInventoryAnalysisMatch,
  inventoryProjectionIdentity,
  inventoryProductDisplayName,
  inventoryExpiryRecommendationRisk,
  inventoryDaysUntilExpiryAtSnapshot,
  compareInventoryDecimal,
  type InventoryAnalysisProjections,
  type InventoryAnalysisRun,
  type InventoryAnalysisRunRequest,
  type InventoryAnalysisResult
} from "../services/inventory-intelligence-api.ts";

const request: InventoryAnalysisRunRequest = {
  legalEntityId: "entity-a",
  branchId: "branch-a",
  asOfDate: "2026-12-14",
  fromDate: "2026-11-15",
  toDate: "2026-12-14",
  code: INVENTORY_INTELLIGENCE_CODE,
  warehouseId: "warehouse-a",
  expiryHorizonDays: 30,
  pageSize: 100,
  includeFinancialValues: false
};

const run: InventoryAnalysisRun = {
  id: "run-1", code: INVENTORY_INTELLIGENCE_CODE, status: "Completed", legalEntityId: "entity-a",
  requestedAt: "2026-12-14T10:00:00Z", branchId: "branch-a", warehouseId: "warehouse-a",
  asOfDate: "2026-12-14", fromDate: "2026-11-15", toDate: "2026-12-14", expiryHorizonDays: 30, includeFinancialValues: false, warnings: []
};

const result: InventoryAnalysisResult = {
  runId: "run-1", code: INVENTORY_INTELLIGENCE_CODE, definitionVersion: 1,
  cutoffDate: "2026-12-14", publishedAt: "2026-12-14T10:01:00Z", warnings: [],
  inventory: {
    completeness: "Complete", snapshotDate: "2026-12-14", activityFrom: "2026-11-15", activityTo: "2026-12-14",
    branchId: "branch-a", warehouseId: "warehouse-a", expiryHorizonDays: 30, includeFinancialValues: false,
    sourceReadAtUtc: "2026-12-14T10:00:00Z", isolationLevel: "RepeatableRead", readOnly: true,
    populationBoundaryProven: true, watermarkAvailable: true, suppressedMetrics: [], metrics: [], unavailableSources: [], policyVersion: "inventory-review-policy-v1"
  }
};

describe("Inventory Intelligence frontend contract", () => {
  it("requires exact echoed scope, dates, snapshot, and expiry horizon before reusing a saved result", () => {
    const filters = {
      legalEntityId: request.legalEntityId, branchId: request.branchId, warehouseId: request.warehouseId,
      asOfDate: request.asOfDate, fromDate: request.fromDate, toDate: request.toDate,
      expiryHorizonDays: request.expiryHorizonDays, includeFinancialValues: request.includeFinancialValues
    };
    assert.equal(isExactInventoryAnalysisMatch(run, result, filters), true);
    assert.equal(isExactInventoryAnalysisMatch(run, result, { ...filters, expiryHorizonDays: 60 }), false);
    assert.equal(isExactInventoryAnalysisMatch(run, result, { ...filters, legalEntityId: "entity-b" }), false);
    const { expiryHorizonDays: _unknownHorizon, ...withoutHorizon } = result.inventory!;
    assert.equal(isExactInventoryAnalysisMatch(run, { ...result, inventory: withoutHorizon }, filters), false);
  });

  it("changes request identity when data scope or financial visibility changes", () => {
    const signature = inventoryAnalysisRequestSignature(request);
    assert.notEqual(signature, inventoryAnalysisRequestSignature({ ...request, warehouseId: null }));
    assert.notEqual(signature, inventoryAnalysisRequestSignature({ ...request, includeFinancialValues: true }));
    assert.notEqual(signature, inventoryAnalysisRequestSignature({ ...request, expiryHorizonDays: 45 }));
  });

  it("scopes saved history to the active authorized branch when one is selected", () => {
    const scoped = new URLSearchParams(buildInventoryAnalysisHistoryQuery("entity-a", "branch-a", "cursor-1"));
    const entityWide = new URLSearchParams(buildInventoryAnalysisHistoryQuery("entity-a", null));
    assert.equal(scoped.get("branchId"), "branch-a");
    assert.equal(scoped.get("cursor"), "cursor-1");
    assert.equal(entityWide.has("branchId"), false);
  });

  it("maps metric codes to business labels and recommendations only to existing inventory routes", () => {
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["stock-status.intransit"], "metrics.inTransit");
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["category.available-stock"], "metrics.availableStock");
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["category.carrying-value"], "metrics.carryingValue");
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["carrying-value"], "metrics.carryingValue");
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["carrying-value-by-product"], "metrics.carryingValueByProduct");
    assert.equal(INVENTORY_METRIC_LABEL_KEYS["observed-value-share"], "metrics.observedValueShare");
    assert.equal(INVENTORY_RULE_ROUTE["expiry.review"], "/inventory/traceability");
    assert.equal(INVENTORY_RULE_ROUTE["transfer.custody.review"], "/inventory/transfers");
    assert.equal(INVENTORY_RULE_ROUTE["purchase.need.review"], "/purchasing/orders");
    assert.equal(INVENTORY_RULE_ROUTE["purchase.duplicate.review"], "/purchasing/orders");
    assert.equal(canOpenInventoryRuleRoute("purchase.need.review", permission => permission === "purchasing.po.read"), true);
    assert.equal(canOpenInventoryRuleRoute("purchase.duplicate.review", () => false), false);
  });

  it("keeps projection row identity stable across duplicate labels and distinct scopes or lots", () => {
    const first = inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-1", "KG");
    assert.equal(first, inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-1", "KG"));
    assert.notEqual(first, inventoryProjectionIdentity("product-2", "Warehouse", "warehouse-1", "KG"));
    assert.notEqual(first, inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-2", "KG"));
    assert.notEqual(first, inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-1", "EA"));
    assert.notEqual(inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-1", "KG", "lot-a"), inventoryProjectionIdentity("product-1", "Warehouse", "warehouse-1", "KG", "lot-b"));
  });

  it("uses available Catalog names for the current locale and preserves the saved label as fallback", () => {
    const product = { variantId: "variant-1", displayName: "Display name", nameAr: "اسم الصنف", nameEn: "Product name" };
    assert.equal(inventoryProductDisplayName(product, "Saved label", "ar-EG"), "اسم الصنف");
    assert.equal(inventoryProductDisplayName(product, "Saved label", "en-US"), "Product name");
    assert.equal(inventoryProductDisplayName({ displayName: "Display name" }, "Saved label", "ar"), "Display name");
    assert.equal(inventoryProductDisplayName(undefined, "Saved label", "en"), "Saved label");
  });

  it("labels expiry recommendations only from the matching persisted lot risk", () => {
    const lotRisks: InventoryAnalysisProjections["lotRisks"] = [
      { productVariantId: "product-a", productLabel: "Product A", categoryId: null, categoryLabel: null, warehouseId: "warehouse-a", warehouseLabel: "Warehouse A", lotId: "lot-expired", lotNumber: "EXP-1", expiresOn: "2026-12-01", quantity: "4", unitCode: "EA", risk: "Expired" },
      { productVariantId: "product-a", productLabel: "Product A", categoryId: null, categoryLabel: null, warehouseId: "warehouse-a", warehouseLabel: "Warehouse A", lotId: "lot-near", lotNumber: "NEAR-1", expiresOn: "2026-12-31", quantity: "2", unitCode: "EA", risk: "NearExpiry" }
    ];
    assert.equal(inventoryExpiryRecommendationRisk({ lotId: "lot-expired", productVariantId: "product-a" }, lotRisks), "Expired");
    assert.equal(inventoryExpiryRecommendationRisk({ lotId: "lot-near", productVariantId: "product-a" }, lotRisks), "NearExpiry");
    assert.equal(inventoryExpiryRecommendationRisk({ lotId: "lot-expired", productVariantId: "product-b" }, lotRisks), null);
    assert.equal(inventoryExpiryRecommendationRisk({ lotId: null, productVariantId: null }, lotRisks), null);
  });

  it("derives expiry day labels from the saved snapshot date, including invalid dates", () => {
    assert.equal(inventoryDaysUntilExpiryAtSnapshot("2026-12-20", "2026-12-15"), 5);
    assert.equal(inventoryDaysUntilExpiryAtSnapshot("2026-12-14", "2026-12-15"), -1);
    assert.equal(inventoryDaysUntilExpiryAtSnapshot("2026-12-15", "2026-12-15"), 0);
    assert.equal(inventoryDaysUntilExpiryAtSnapshot("not-a-date", "2026-12-15"), null);
  });

  it("ranks saved financial values exactly within their currency group", () => {
    assert.equal(compareInventoryDecimal("100000000000000000.01", "100000000000000000.1"), -1);
    assert.equal(compareInventoryDecimal("-2.50", "-10"), 1);
    assert.equal(compareInventoryDecimal("1.2300", "1.23"), 0);
  });
});
