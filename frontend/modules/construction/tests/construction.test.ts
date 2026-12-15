import { test } from "node:test";
import assert from "node:assert/strict";
import { availableActions } from "../lifecycle.ts";
import { importHeaders, isNonnegativeDecimal } from "../boq-import.ts";
import { ar } from "../i18n/ar.ts";
import { en } from "../i18n/en.ts";

test("Construction actions preserve finalized records", () => {
  assert.deepEqual(availableActions("certificates", "Certified"), ["handoff", "correct"]);
  assert.deepEqual(availableActions("certificates", "Cancelled"), []);
  assert.deepEqual(availableActions("opening-batches", "Applied"), []);
  assert.deepEqual(availableActions("contracts", "Closed"), []);
  assert.deepEqual(availableActions("contracts", "Terminated"), ["close"]);
  assert.ok(availableActions("contracts", "Active").includes("terminate"));
  assert.deepEqual(availableActions("estimates", "Awarded"), ["link-project"]);
  assert.deepEqual(availableActions("activities", "Recorded"), ["correct"]);
});

test("Import headers support spreadsheet paste and quoted CSV", () => {
  assert.deepEqual(importHeaders("\uFEFFDescription\tQuantity\nConcrete\t2"), ["Description", "Quantity"]);
  assert.deepEqual(importHeaders('"Item, description",Quantity\n'), ["Item, description", "Quantity"]);
  assert.deepEqual(importHeaders('Description,Description\n'), []);
  assert.deepEqual(importHeaders('"Unclosed,Quantity'), []);
  assert.equal(isNonnegativeDecimal("123.00000001"), true);
  assert.equal(isNonnegativeDecimal("-1"), false);
  assert.equal(isNonnegativeDecimal("1e3"), false);
});

test("Construction Arabic and English resources have matching keys", () => {
  function keys(value: object, prefix = ""): string[] {
    return Object.entries(value).flatMap(([key, item]) => {
      const path = prefix ? prefix + "." + key : key;
      return typeof item === "object" && item !== null ? keys(item, path) : [path];
    }).sort();
  }
  assert.deepEqual(keys(ar), keys(en));
});
