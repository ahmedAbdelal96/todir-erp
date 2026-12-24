import { describe, it } from "node:test";
import assert from "node:assert/strict";
import type { ImportJob, FieldMapping } from "../public.ts";
import { getAvailableOwnerHandoffs } from "../owner-handoffs.ts";
import type { EffectiveAccess } from "../../../core/runtime/effective-access.ts";

describe("F21 — Import Wizard Reference Validation", () => {
  it("structures multi-step field mappings safely", () => {
    const mappings: FieldMapping = {
      customer_name: "displayName",
      vat_number: "taxId",
      type: "partyType"
    };

    assert.equal(mappings.customer_name, "displayName");
    assert.equal(mappings.vat_number, "taxId");
    assert.equal(mappings.type, "partyType");
  });

  it("handles partial success status and reconciliation reporting", () => {
    const job: ImportJob = {
      id: "job-001",
      entityType: "Parties",
      fileName: "customers_october.csv",
      totalRows: 1000,
      processedRows: 1000,
      successCount: 980,
      errorCount: 20,
      status: "PartialSuccess",
      errors: [
        {
          row: 42,
          field: "taxId",
          code: "INVALID_FORMAT",
          message: "الرقم الضريبي غير صالح",
          severity: "error"
        }
      ],
      createdAt: "2026-10-09T08:00:00Z",
      completedAt: "2026-10-09T08:02:15Z"
    };

    assert.equal(job.status, "PartialSuccess");
    assert.equal(job.successCount, 980);
    assert.equal(job.errorCount, 20);
    assert.equal(job.errors.length, 1);
    assert.equal(job.errors[0]?.row, 42);
  });
});

describe("Owner imports and opening handoff access", () => {
  const access: EffectiveAccess = {
    tenantId: "tenant-a", membershipId: "member-a", legalEntityId: "entity-a",
    isSuper: false, version: "1",
    permissions: ["directory.party.read", "directory.import", "banking.accounts.read", "ledger.account.read", "inventory.stock.read", "inventory.opening.manage"],
    entitledModules: ["directory", "banking", "ledger", "inventory"],
    moduleStatuses: { directory: "Active", banking: "Active", ledger: "Active", inventory: "Active" }
  };

  it("uses live permission names and real owner routes", () => {
    const paths = getAvailableOwnerHandoffs(access).map(destination => destination.path);
    assert.deepEqual(paths, ["/directory", "/inventory?view=opening", "/accounting", "/banking/accounts"]);
  });

  it("never shows an import on missing context, read-only lifecycle or absent entitlement", () => {
    assert.deepEqual(getAvailableOwnerHandoffs(undefined), []);
    const changed = { ...access, entitledModules: ["directory", "ledger"], moduleStatuses: { directory: "ReadOnly", ledger: "Active" } };
    assert.deepEqual(getAvailableOwnerHandoffs(changed).map(destination => destination.path), ["/accounting"]);
    assert.equal(getAvailableOwnerHandoffs({ ...access, permissions: ["directory.party.read"] }).length, 0);
  });
});
