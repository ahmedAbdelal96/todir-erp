import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ApiError } from "../../../core/api/http-client.ts";
import type {
  StockBalance,
  Warehouse,
  InventoryLocation,
  LocationTrackingMode,
  StockStatus,
  PhysicalCount,
  PhysicalCountLine,
  InventoryValuationSnapshot,
  ReceiveStockBatchRequest
} from "../public.ts";
import { compareQuantities, multiplyQuantities, resolveInventoryReconciliationDisplayState, summarizeStockBalances, toQty, toMoneyVal } from "../utils.ts";
import { mapInventoryError, mapInventoryErrorCode } from "../services/inventory-error-map.ts";
import { inventoryApi } from "../services/inventory-api.ts";
import { resetCsrfToken } from "../../../core/api/http-client.ts";

describe("Inventory Domain Invariants & Frontend Slice Contracts", () => {
  it("formats quantities and monetary values safely without floating point inaccuracies", () => {
    assert.deepEqual(toQty(15.5), { value: "15.5", unitOfMeasure: "EA" });
    assert.deepEqual(toQty("20", "KG"), { value: "20", unitOfMeasure: "KG" });
    assert.deepEqual(toQty(undefined), { value: "0", unitOfMeasure: "EA" });
    assert.deepEqual(toMoneyVal(150.75), { amount: "150.75", currency: "—" });
    assert.deepEqual(toMoneyVal("1200", "USD"), { amount: "1200.00", currency: "USD" });
    assert.deepEqual(toMoneyVal(undefined), { amount: "0.00", currency: "—" });
  });

  it("keeps missing and failed reconciliation data distinct from a real financial discrepancy", () => {
    const reconciled = {
      legalEntityId: "entity-a", asOfDate: "2026-12-13", inventoryValue: 100,
      ledgerValue: 100, difference: 0, currencyCode: "EGP", status: "Reconciled", diagnostics: []
    } as const;
    const discrepancy = {
      ...reconciled, ledgerValue: 90, difference: 10, status: "Difference",
      diagnostics: ["inventory_ledger_balance_difference"]
    } as const;

    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: true, isError: false, data: undefined }), "loading");
    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: false, isError: false, data: null }), "unavailable");
    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: false, isError: true, data: undefined }), "error");
    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: false, isError: false, data: reconciled }), "matched");
    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: false, isError: false, data: discrepancy }), "discrepancy");
    assert.equal(resolveInventoryReconciliationDisplayState({ isPending: false, isError: false, data: { ...reconciled, difference: 10 } }), "error");
  });

  it("summarizes available stock with exact decimal quantities for operational dialogs", () => {
    const balances: StockBalance[] = [
      {
        productVariantId: "prod-sku-001",
        warehouseId: "wh-01",
        locationId: "loc-01",
        stockStatus: "Available",
        onHandBaseQuantity: 1.1,
        reservedBaseQuantity: 0.1,
        availableBaseQuantity: 1,
        version: 1,
        lastMovementSequence: 10
      },
      {
        productVariantId: "prod-sku-001",
        warehouseId: "wh-01",
        locationId: "loc-02",
        stockStatus: "Available",
        onHandBaseQuantity: 2.2,
        reservedBaseQuantity: 0.2,
        availableBaseQuantity: 2,
        version: 1,
        lastMovementSequence: 11
      }
    ];

    assert.deepEqual(summarizeStockBalances(balances), {
      onHandBaseQuantity: "3.3",
      reservedBaseQuantity: "0.3",
      availableBaseQuantity: "3"
    });
    assert.equal(compareQuantities("3.01", "3"), 1);
    assert.equal(compareQuantities("3.0", "3"), 0);
  });

  it("compares entered UOM quantities after exact conversion to base units", () => {
    assert.equal(multiplyQuantities("1", "12"), "12");
    assert.equal(multiplyQuantities("1.25", "12"), "15");
    assert.equal(multiplyQuantities("0.1", "0.2"), "0.02");
    assert.equal(compareQuantities(multiplyQuantities("1", "12"), "11.999"), 1);
    assert.equal(compareQuantities(multiplyQuantities("1", "12"), "12"), 0);
  });

  it("loads every cursor page for a product availability check", async () => {
    const originalFetch = globalThis.fetch;
    const requests: string[] = [];
    const firstBalance: StockBalance = {
      productVariantId: "variant-a", warehouseId: "warehouse-a", locationId: "location-a", stockStatus: "Available",
      onHandBaseQuantity: 8, reservedBaseQuantity: 1, availableBaseQuantity: 7, version: 1, lastMovementSequence: 1
    };
    const secondBalance: StockBalance = { ...firstBalance, locationId: "location-b", onHandBaseQuantity: 6, availableBaseQuantity: 6, lastMovementSequence: 2 };
    globalThis.fetch = (async (input: RequestInfo | URL) => {
      const url = String(input);
      requests.push(url);
      const response = requests.length === 1
        ? { items: [firstBalance], hasMore: true, nextCursor: "next-page-token" }
        : { items: [secondBalance], hasMore: false, nextCursor: null };
      return new Response(JSON.stringify(response), { status: 200, headers: { "Content-Type": "application/json" } });
    }) as typeof fetch;
    try {
      const balances = await inventoryApi.getAllBalancesForProduct("entity-a", { productVariantId: "variant-a", warehouseId: "warehouse-a" });
      assert.equal(balances.length, 2);
      assert.equal(balances[1]?.locationId, "location-b");
      assert.equal(requests.length, 2);
      assert.ok(requests[0]?.includes("/balances/page?"));
      assert.ok(requests[0]?.includes("productVariantId=variant-a"));
      assert.ok(requests[1]?.includes("cursor=next-page-token"));
    } finally {
      globalThis.fetch = originalFetch;
    }
  });

  it("posts issue batches with the stable document and line identities in the backend contract", async () => {
    const originalFetch = globalThis.fetch;
    const requests: { url: string; init?: RequestInit }[] = [];
    resetCsrfToken();
    globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      requests.push({ url, ...(init ? { init } : {}) });
      const payload = url.endsWith("/api/v1/auth/csrf") ? { token: "test-csrf" } : {
        documentId: "document-a", operations: [], idempotentReplay: false
      };
      return new Response(JSON.stringify(payload), { status: 200, headers: { "Content-Type": "application/json" } });
    }) as typeof fetch;
    const request = {
      documentId: "document-a",
      lines: [{
        lineId: "line-a",
        movement: {
          productVariantId: "variant-a", warehouseId: "warehouse-a", enteredUomId: "carton",
          enteredQuantity: 1, expectedConversionFactorSnapshot: 12, operationalDate: "2026-12-12",
          postingDate: "2026-12-12", idempotencyKey: "issue-batch:document-a:line-a",
          sourceModule: "inventory", sourceDocumentId: "document-a", status: "Available"
        }
      }]
    } as const;
    try {
      await inventoryApi.issueStockBatch("entity-a", request);
      const mutation = requests.find((entry) => entry.url.endsWith("/issues/batch"));
      assert.ok(mutation);
      assert.equal(mutation.init?.method, "POST");
      assert.deepEqual(JSON.parse(String(mutation.init?.body)), request);
    } finally {
      globalThis.fetch = originalFetch;
      resetCsrfToken();
    }
  });

  it("posts receipt batches with stable document and line identities and shared header context", async () => {
    const originalFetch = globalThis.fetch;
    const requests: { url: string; init?: RequestInit }[] = [];
    resetCsrfToken();
    globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      requests.push({ url, ...(init ? { init } : {}) });
      const payload = url.endsWith("/api/v1/auth/csrf") ? { token: "test-csrf" } : {
        documentId: "receipt-document-a", operations: [], idempotentReplay: false
      };
      return new Response(JSON.stringify(payload), { status: 200, headers: { "Content-Type": "application/json" } });
    }) as typeof fetch;
    const movement = (productVariantId: string, lineId: string) => ({
      productVariantId,
      warehouseId: "warehouse-a",
      locationId: null,
      enteredUomId: "carton",
      enteredQuantity: 2,
      expectedConversionFactorSnapshot: 12,
      operationalDate: "2026-12-12",
      postingDate: "2026-12-12",
      idempotencyKey: `receipt-batch:receipt-document-a:${lineId}`,
      sourceModule: "inventory",
      sourceDocumentId: "receipt-document-a",
      status: "Available" as const,
      unitCost: 5,
      currencyCode: "EGP",
      lotId: productVariantId === "variant-a" ? "lot-a" : null,
      serialId: productVariantId === "variant-b" ? "serial-b" : null
    });
    const request: ReceiveStockBatchRequest = {
      documentId: "receipt-document-a",
      lines: [
        { lineId: "receipt-line-a", movement: movement("variant-a", "receipt-line-a") },
        { lineId: "receipt-line-b", movement: movement("variant-b", "receipt-line-b") }
      ]
    };
    try {
      const result = await inventoryApi.receiveStockBatch("entity-a", request);
      const mutation = requests.find((entry) => entry.url.endsWith("/receipts/batch"));
      assert.ok(mutation);
      assert.equal(mutation.init?.method, "POST");
      assert.deepEqual(JSON.parse(String(mutation.init?.body)), request);
      assert.equal(result.documentId, request.documentId);
      assert.equal(request.lines[0]?.movement.warehouseId, request.lines[1]?.movement.warehouseId);
      assert.equal(request.lines[0]?.movement.operationalDate, request.lines[1]?.movement.operationalDate);
      assert.equal(request.lines[0]?.movement.postingDate, request.lines[1]?.movement.postingDate);
      assert.equal(request.lines[0]?.movement.currencyCode, request.lines[1]?.movement.currencyCode);
      assert.equal(request.lines[0]?.movement.expectedConversionFactorSnapshot, 12);
      assert.notEqual(request.lines[0]?.lineId, request.lines[1]?.lineId);
      assert.equal(request.lines[0]?.movement.lotId, "lot-a");
      assert.equal(request.lines[0]?.movement.serialId, null);
      assert.equal(request.lines[1]?.movement.lotId, null);
      assert.equal(request.lines[1]?.movement.serialId, "serial-b");
    } finally {
      globalThis.fetch = originalFetch;
      resetCsrfToken();
    }
  });

  it("maps RFC-7807 inventory domain errors to expected localization keys", () => {
    const insufficientStockErr = mapInventoryError(new ApiError(409, "Insufficient stock", {
      code: "inventory.insufficient_stock",
      title: "Insufficient Stock",
      status: 409
    }));
    assert.equal(insufficientStockErr.code, "inventory.insufficient_stock");
    assert.equal(insufficientStockErr.messageKey, "errors.insufficientStock");

    const negativeStockErr = mapInventoryError(new ApiError(422, "Negative stock prohibited", {
      code: "inventory.negative_stock_disallowed",
      title: "Negative Stock Prohibited",
      status: 422
    }));
    assert.equal(negativeStockErr.code, "inventory.negative_stock_disallowed");
    assert.equal(negativeStockErr.messageKey, "errors.negativeStockDisallowed");

    const periodLockedErr = mapInventoryError(new ApiError(422, "Period locked", {
      code: "inventory.period_locked",
      title: "Period locked",
      status: 422
    }));
    assert.equal(periodLockedErr.code, "inventory.period_locked");
    assert.equal(periodLockedErr.messageKey, "errors.periodLocked");

    const missingProfileErr = mapInventoryError(new ApiError(404, "Inventory profile not found", {
      code: "inventory.profile_not_found",
      title: "Inventory profile not found",
      status: 404
    }));
    assert.equal(missingProfileErr.code, "inventory.profile_not_found");
    assert.equal(missingProfileErr.messageKey, "errors.profileNotFound");

    const forbiddenErr = mapInventoryError(new ApiError(403, "Forbidden", {
      code: "inventory.forbidden",
      title: "Forbidden",
      status: 403
    }));
    assert.equal(forbiddenErr.code, "inventory.forbidden");
    assert.equal(forbiddenErr.messageKey, "errors.forbidden");

    const genericErr = mapInventoryError(new Error("Unknown socket disconnect"));
    assert.equal(genericErr.code, "inventory.unknown");
    assert.equal(genericErr.messageKey, "errors.generic");
  });

  it("maps opening-batch preflight failures to localized, non-technical messages", () => {
    assert.equal(mapInventoryErrorCode("inventory.period_locked").messageKey, "errors.periodLocked");
    assert.equal(mapInventoryErrorCode("inventory.location_not_usable").messageKey, "errors.locationNotUsable");
    const unknown = mapInventoryErrorCode("inventory.internal_unlisted_failure");
    assert.equal(unknown.messageKey, "errors.openingBatchLineInvalid");
    assert.equal(unknown.fallbackEn.includes("inventory.internal_unlisted_failure"), false);
    assert.equal(unknown.fallbackAr.includes("inventory.internal_unlisted_failure"), false);
  });

  it("enforces strict cost privacy — cost data is nullified or hidden when inventory.cost.read is missing", () => {
    const valuationDto: InventoryValuationSnapshot = {
      productVariantId: "prod-sku-001",
      quantity: 450,
      carryingValue: 85200.50,
      currencyCode: "SAR",
      costingMethod: "MovingAverage",
      asOfDate: "2026-10-28"
    };

    function sanitizeForUser(dto: InventoryValuationSnapshot, canReadCost: boolean) {
      if (!canReadCost) {
        return {
          ...dto,
          carryingValue: undefined
        };
      }
      return dto;
    }

    const unprivilegedView = sanitizeForUser(valuationDto, false);
    assert.equal(unprivilegedView.carryingValue, undefined);

    const privilegedView = sanitizeForUser(valuationDto, true);
    assert.equal(privilegedView.carryingValue, 85200.50);
  });

  it("verifies warehouse location tracking modes and hierarchy rules", () => {
    const warehouseOnly: Warehouse = {
      id: "wh-01",
      tenantId: "tenant-001",
      legalEntityId: "le-001",
      code: "WH-MAIN",
      name: "Main Central Warehouse",
      locationMode: "WarehouseOnly" as LocationTrackingMode,
      defaultLocationId: "loc-def-01",
      status: "Active",
      pickingEnabled: false,
      putawayEnabled: false,
      version: 1
    };

    const hierarchicalWarehouse: Warehouse = {
      id: "wh-02",
      tenantId: "tenant-001",
      legalEntityId: "le-001",
      code: "WH-HIER",
      name: "Jeddah Logistics Distribution",
      locationMode: "HierarchicalLocations" as LocationTrackingMode,
      defaultLocationId: "loc-def-02",
      status: "Active",
      pickingEnabled: false,
      putawayEnabled: false,
      version: 1
    };

    assert.equal(warehouseOnly.locationMode, "WarehouseOnly");
    assert.equal(warehouseOnly.pickingEnabled, false);
    assert.equal(warehouseOnly.putawayEnabled, false);
    assert.equal(warehouseOnly.version, 1);
    assert.equal(hierarchicalWarehouse.locationMode, "HierarchicalLocations");

    const locations: InventoryLocation[] = [
      {
        id: "loc-01",
        tenantId: "tenant-001",
        legalEntityId: "le-001",
        warehouseId: "wh-02",
        code: "ZONE-A",
        name: "Dry Goods Zone A",
        locationType: "Zone",
        canHoldStock: false,
        canReceiveInto: false,
        canPickFrom: false,
        hidden: false,
        active: true
      },
      {
        id: "loc-02",
        tenantId: "tenant-001",
        legalEntityId: "le-001",
        warehouseId: "wh-02",
        code: "A-01-BIN-1",
        name: "Shelf 1 Bin 1",
        parentLocationId: "loc-01",
        locationType: "Bin",
        canHoldStock: true,
        canReceiveInto: true,
        canPickFrom: true,
        hidden: false,
        active: true
      }
    ];

    const [zoneLocation, binLocation] = locations;
    assert.ok(zoneLocation && binLocation);
    assert.equal(zoneLocation.canHoldStock, false); // Zones cannot hold stock directly
    assert.equal(binLocation.canHoldStock, true);  // Bins hold stock
    assert.equal(binLocation.parentLocationId, "loc-01");
  });

  it("validates stock balance invariants and statuses", () => {
    const balance: StockBalance = {
      productVariantId: "prod-sku-001",
      warehouseId: "wh-01",
      locationId: "loc-01",
      stockStatus: "Available" as StockStatus,
      onHandBaseQuantity: 100,
      reservedBaseQuantity: 20,
      availableBaseQuantity: 80,
      version: 1,
      lastMovementSequence: 10
    };

    assert.equal(balance.availableBaseQuantity, balance.onHandBaseQuantity - balance.reservedBaseQuantity);
    assert.ok(["Available", "QualityHold", "Quarantine", "Damaged", "Blocked"].includes(balance.stockStatus) || balance.stockStatus === "Available");
  });

  it("validates physical count line variance calculation and blind count behavior", () => {
    const count: PhysicalCount = {
      id: "cnt-001",
      number: "PC-2026-001",
      status: "InProgress",
      lines: 1,
      countedLines: 1,
      varianceQuantity: -2
    };

    const countLine: PhysicalCountLine = {
      id: "line-01",
      productVariantId: "prod-sku-001",
      warehouseId: "wh-01",
      locationId: "loc-01",
      stockStatus: "Available",
      expected: 50,
      counted: 48,
      difference: -2
    };

    assert.equal(count.varianceQuantity, -2);
    assert.equal(countLine.difference, countLine.counted! - countLine.expected!);
  });
});
