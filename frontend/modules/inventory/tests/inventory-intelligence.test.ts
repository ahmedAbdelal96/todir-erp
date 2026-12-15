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
});
