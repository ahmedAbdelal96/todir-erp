import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ar } from "../i18n/ar.ts";
import { en } from "../i18n/en.ts";
import { caseStatusIntent, handoffStateIntent, priorityIntent, severityIntent } from "../utils.ts";
import { SUPPORT_DESTINATIONS } from "../../../app/router/destination-registry.ts";

function flattenKeys(obj: Record<string, unknown>, prefix = ""): string[] {
  const keys: string[] = [];
  for (const [k, v] of Object.entries(obj)) {
    const full = prefix ? `${prefix}.${k}` : k;
    if (v && typeof v === "object" && !Array.isArray(v)) {
      keys.push(...flattenKeys(v as Record<string, unknown>, full));
    } else {
      keys.push(full);
    }
  }
  return keys.sort();
}

describe("Support module slice", () => {
  it("keeps 100% key parity between Arabic and English resources", () => {
    const arKeys = flattenKeys(ar as unknown as Record<string, unknown>);
    const enKeys = flattenKeys(en as unknown as Record<string, unknown>);
    assert.deepEqual(arKeys, enKeys);
  });

  it("maps canonical case statuses, priorities, severities, and handoffs to semantic intents", () => {
    assert.equal(caseStatusIntent("New"), "info");
    assert.equal(caseStatusIntent("Open"), "warning");
    assert.equal(caseStatusIntent("Resolved"), "success");
    assert.equal(caseStatusIntent("Closed"), "neutral");
    assert.equal(priorityIntent("Urgent"), "danger");
    assert.equal(severityIntent("Critical"), "danger");
    assert.equal(handoffStateIntent("Completed"), "success");
    assert.equal(handoffStateIntent("Rejected"), "danger");
  });

  it("registers all 7 Support destinations under sales category", () => {
    assert.equal(SUPPORT_DESTINATIONS.length, 7);
    assert.ok(SUPPORT_DESTINATIONS.every((d) => d.category === "sales" && d.moduleId === "support"));
  });
});
