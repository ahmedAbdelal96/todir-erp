import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { ar } from "../i18n/ar.ts";
import { en } from "../i18n/en.ts";
import { realEstateKeys } from "../hooks/real-estate-keys.ts";
import { REAL_ESTATE_DEVELOPMENT_DESTINATIONS } from "../../../app/router/destination-registry.ts";
import { getOwningModuleForPermission } from "../../../core/runtime/effective-access.ts";

test("real estate module permissions map to real-estate-development module id", () => {
  assert.equal(getOwningModuleForPermission("realestate.development.read"), "real-estate-development");
  assert.equal(getOwningModuleForPermission("realestate.contract.manage"), "real-estate-development");
});

test("real estate query keys are scoped by legalEntityId", () => {
  const keyA = realEstateKeys.availability("entity-a", { page: 1 });
  const keyB = realEstateKeys.availability("entity-b", { page: 1 });
  assert.notDeepEqual(keyA, keyB);
  assert.equal(keyA[0], "real-estate-development");
  assert.equal(keyA[1], "entity-a");
});

test("real estate routes cover all R01-R06 journeys", () => {
  const routesSource = readFileSync(new URL("../routes.tsx", import.meta.url), "utf8");
  assert.equal(REAL_ESTATE_DEVELOPMENT_DESTINATIONS.length, 9);
  for (const expected of [
    "real-estate-development",
    "real-estate-development/developments",
    "real-estate-development/developments/:id",
    "real-estate-development/pricing",
    "real-estate-development/offers",
    "real-estate-development/offers/new",
    "real-estate-development/offers/:id",
    "real-estate-development/inquiries",
    "real-estate-development/reservations",
    "real-estate-development/contracts",
    "real-estate-development/contracts/new",
    "real-estate-development/contracts/:id",
    "real-estate-development/collections",
    "real-estate-development/instruments",
    "real-estate-development/contracts/:id/statement",
    "real-estate-development/contracts/:id/collect",
    "real-estate-development/contracts/:id/reschedule",
    "real-estate-development/contracts/:id/settlement",
    "real-estate-development/contracts/:id/cancellation",
    "real-estate-development/contracts/:id/assignment",
    "real-estate-development/contracts/:id/swap"
  ]) {
    assert.ok(routesSource.includes(`"${expected}"`), `Missing route: ${expected}`);
  }
});

test("Arabic and English localization keys match for all enums and errors", () => {
  assert.deepEqual(Object.keys(ar.tasks).sort(), Object.keys(en.tasks).sort());
  assert.deepEqual(Object.keys(ar.enums.availabilityStatus).sort(), Object.keys(en.enums.availabilityStatus).sort());
  assert.deepEqual(Object.keys(ar.enums.legalEffectState).sort(), Object.keys(en.enums.legalEffectState).sort());
  assert.deepEqual(Object.keys(ar.errors.realestate).sort(), Object.keys(en.errors.realestate).sort());
  assert.equal(ar.enums.legalEffectState.PendingReview, "قيد المراجعة القانونية");
  assert.equal(ar.enums.financeEffectState.NotRequested, "غير مطلوب مالياً");
});
