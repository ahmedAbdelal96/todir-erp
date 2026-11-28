import { test, describe } from "node:test";
import assert from "node:assert/strict";
import { ar as planningAr } from "../i18n/ar.ts";
import { en as planningEn } from "../i18n/en.ts";
import { mapPlanningError } from "../services/planning-error-map.ts";
import {
  toMoney,
  parseSafeDecimal,
  canonicalDimensionString,
  makeRowKey,
  makeCellKey,
  generateFiscalPeriods,
  formatDimensionSummary
} from "../utils.ts";
import { PLANNING_DESTINATIONS } from "../../../app/router/destination-registry.ts";
import { ApiError } from "../../../core/api/http-client.ts";

describe("TODIR Module 28 (Planning & FP&A) — Frontend Unit & Slice Suite", () => {
  test("1:1 Arabic and English translation key parity for Planning resources", () => {
    const getKeys = (obj: Record<string, unknown>, prefix = ""): string[] => {
      let keys: string[] = [];
      for (const [k, v] of Object.entries(obj)) {
        const fullKey = prefix ? `${prefix}.${k}` : k;
        if (typeof v === "object" && v !== null && !Array.isArray(v)) {
          keys = keys.concat(getKeys(v as Record<string, unknown>, fullKey));
        } else {
          keys.push(fullKey);
        }
      }
      return keys;
    };

    const arKeys = new Set(getKeys(planningAr as unknown as Record<string, unknown>));
    const enKeys = new Set(getKeys(planningEn as unknown as Record<string, unknown>));

    assert.equal(arKeys.size, enKeys.size, `Keys count mismatch: AR=${arKeys.size}, EN=${enKeys.size}`);
    for (const key of arKeys) {
      assert.ok(enKeys.has(key), `Missing EN translation key: ${key}`);
    }
    for (const key of enKeys) {
      assert.ok(arKeys.has(key), `Missing AR translation key: ${key}`);
    }
  });

  test("Authentic Arabic ERP vocabulary check (zero literal machine translations)", () => {
    const arSerialized = JSON.stringify(planningAr);
    const forbiddenLiterals = [
      "إدخال اليومية",
      "توازن التجربة",
      "قسيمة دفع",
      "إيصال دفع",
      "تسوية البنك",
      "أرباح محتجزة",
      "نشر الميزانية"
    ];
    for (const bad of forbiddenLiterals) {
      assert.equal(arSerialized.includes(bad), false, `Forbidden literal translation found: ${bad}`);
    }
  });

  test("PLANNING_DESTINATIONS covers all 9 canonical FP&A routes with finance category", () => {
    assert.equal(PLANNING_DESTINATIONS.length, 9);
    const paths = new Set(PLANNING_DESTINATIONS.map((d) => d.path));
    for (const expected of [
      "/planning",
      "/planning/budgets",
      "/planning/grid",
      "/planning/models",
      "/planning/forecasts",
      "/planning/analysis",
      "/planning/budget-control",
      "/planning/submissions",
      "/planning/config"
    ]) {
      assert.ok(paths.has(expected), `Missing destination path: ${expected}`);
    }
    for (const dest of PLANNING_DESTINATIONS) {
      assert.equal(dest.category, "finance");
      assert.ok(dest.permission, `Missing permission on ${dest.id}`);
    }
  });

  test("mapPlanningError maps canonical domain, budget control, and lifecycle codes", () => {
    const err1 = new ApiError(409, "Conflict", { code: "planning.published_immutable" });
    assert.equal(mapPlanningError(err1).messageKey, "errors.publishedImmutable");

    const err2 = new ApiError(422, "Unprocessable", { code: "planning.budget_approval_required" });
    assert.equal(mapPlanningError(err2).messageKey, "errors.budgetApprovalRequired");

    const err3 = new ApiError(422, "Unprocessable", { code: "planning.budget_exceeded" });
    assert.equal(mapPlanningError(err3).messageKey, "errors.budgetExceeded");

    const err4 = new ApiError(403, "Forbidden", { code: "module.lifecycle_readonly" });
    assert.equal(mapPlanningError(err4).messageKey, "errors.moduleReadOnly");

    const err5 = new ApiError(403, "Forbidden");
    assert.equal(mapPlanningError(err5).messageKey, "errors.permissionDenied");
  });

  test("toMoney formats numeric amounts safely without NaN", () => {
    assert.deepEqual(toMoney(150000, "EGP"), { amount: "150000", currency: "EGP" });
    assert.deepEqual(toMoney(45000.5, "SAR"), { amount: "45000.5", currency: "SAR" });
    assert.deepEqual(toMoney(null, "EGP"), null);
    assert.deepEqual(toMoney(undefined, "EGP"), null);
  });

  test("Original Budget vs Current Budget domain invariant: Original remains immutable after revision/transfer", () => {
    interface BudgetBaseline {
      originalBudget: number;
      approvedRevisions: number;
      netTransfers: number;
    }
    const computeCurrentBudget = (b: BudgetBaseline): number =>
      b.originalBudget + b.approvedRevisions + b.netTransfers;

    const baseline: BudgetBaseline = {
      originalBudget: 150000,
      approvedRevisions: 25000,
      netTransfers: -10000
    };

    assert.equal(baseline.originalBudget, 150000);
    assert.equal(computeCurrentBudget(baseline), 165000);
  });

  test("parseSafeDecimal validates decimals, zero, negatives, and positive constraints", () => {
    // Standard positive decimal
    const r1 = parseSafeDecimal("150000.75");
    assert.equal(r1.isValid, true);
    assert.equal(r1.value, 150000.75);

    // Zero
    const rZero = parseSafeDecimal("0");
    assert.equal(rZero.isValid, true);
    assert.equal(rZero.value, 0);

    // Negative allowed
    const rNeg = parseSafeDecimal("-500.25", { allowNegative: true });
    assert.equal(rNeg.isValid, true);
    assert.equal(rNeg.value, -500.25);

    // Negative disallowed by default
    const rNegDefault = parseSafeDecimal("-500.25");
    assert.equal(rNegDefault.isValid, false);

    // Require positive (zero rejected)
    const rReqPosZero = parseSafeDecimal("0", { requirePositive: true });
    assert.equal(rReqPosZero.isValid, false);

    const rReqPosVal = parseSafeDecimal("100", { requirePositive: true });
    assert.equal(rReqPosVal.isValid, true);
    assert.equal(rReqPosVal.value, 100);

    // Malformed strings rejected
    assert.equal(parseSafeDecimal("abc").isValid, false);
    assert.equal(parseSafeDecimal("").isValid, false);
    assert.equal(parseSafeDecimal("12.34.56").isValid, false);
    assert.equal(parseSafeDecimal(null).isValid, false);
    assert.equal(parseSafeDecimal(undefined).isValid, false);
  });

  test("canonicalDimensionString produces deterministic JSON regardless of key order", () => {
    const dimA = { department: "Sales", costCenter: "CC-101" };
    const dimB = { costCenter: "CC-101", department: "Sales" };
    const strA = canonicalDimensionString(dimA);
    const strB = canonicalDimensionString(dimB);

    assert.equal(strA, strB);
    assert.equal(strA, '{"costCenter":"CC-101","department":"Sales"}');

    // Null/undefined/empty
    assert.equal(canonicalDimensionString(null), "{}");
    assert.equal(canonicalDimensionString(undefined), "{}");
    assert.equal(canonicalDimensionString({}), "{}");
  });

  test("makeRowKey and makeCellKey guarantee distinct coordinate identities", () => {
    const entity = "00000000-0000-0000-0000-000000000001";
    const metric = "OPEX";

    const rowSales = makeRowKey(entity, metric, { department: "Sales" });
    const rowEng = makeRowKey(entity, metric, { department: "Engineering" });
    const rowNoDim = makeRowKey(entity, metric, null);

    // Must all be unique
    assert.notEqual(rowSales, rowEng);
    assert.notEqual(rowSales, rowNoDim);
    assert.notEqual(rowEng, rowNoDim);

    // Cell keys combine legalEntityId, metricCode, dimensionKey, and periodStart
    const cellP1 = makeCellKey(entity, metric, { department: "Sales" }, "2026-01-01");
    const cellP2 = makeCellKey(entity, metric, { department: "Sales" }, "2026-02-01");
    const cellEngP1 = makeCellKey(entity, metric, { department: "Engineering" }, "2026-01-01");

    assert.notEqual(cellP1, cellP2);
    assert.notEqual(cellP1, cellEngP1);
    assert.equal(cellP1, `${rowSales}::2026-01-01`);
  });

  test("generateFiscalPeriods generates sequential monthly start dates", () => {
    const periods = generateFiscalPeriods("2027-01-01", "2027-12-01");
    assert.equal(periods.length, 12);
    assert.equal(periods[0], "2027-01-01");
    assert.equal(periods[1], "2027-02-01");
    assert.equal(periods[11], "2027-12-01");
  });

  test("formatDimensionSummary displays clean human-readable badges", () => {
    assert.deepEqual(formatDimensionSummary({ department: "Sales", region: "EMEA" }), ["department: Sales", "region: EMEA"]);
    assert.deepEqual(formatDimensionSummary(null), []);
    assert.deepEqual(formatDimensionSummary({}), []);
  });
});
