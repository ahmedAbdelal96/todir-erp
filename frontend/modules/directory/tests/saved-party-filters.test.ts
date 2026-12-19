import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { normalizePartyFilter, partyFilterStorageKey, readSavedPartyFilters, writeSavedPartyFilters } from "../saved-party-filters.ts";

describe("Directory saved filters", () => {
  it("persists only allowlisted criteria and name, and supports rename, apply data, reset/delete lifecycle", () => {
    const values = new Map<string, string>();
    const storage = { getItem: (key: string) => values.get(key) ?? null, setItem: (key: string, value: string) => { values.set(key, value); } } as Storage;
    const key = partyFilterStorageKey("user-a", "tenant-a")!;
    const criteria = normalizePartyFilter({ search: "North", partyType: "Organization", role: "Supplier", status: "Active", page: 9, records: [{ id: "private" }] });
    assert.deepEqual(criteria, { search: "North", partyType: "Organization", role: "Supplier", status: "Active" });
    writeSavedPartyFilters(storage, key, [{ id: "f1", name: "Suppliers", criteria: criteria! }]);
    let filters = readSavedPartyFilters(storage, key);
    assert.equal(filters[0]?.criteria.search, "North");
    assert.equal(JSON.stringify(values.get(key)).includes("private"), false);
    filters = filters.map((item) => ({ ...item, name: "Active suppliers" }));
    writeSavedPartyFilters(storage, key, filters);
    assert.equal(readSavedPartyFilters(storage, key)[0]?.name, "Active suppliers");
    writeSavedPartyFilters(storage, key, []);
    assert.deepEqual(readSavedPartyFilters(storage, key), []);
  });

  it("isolates persistence by authenticated user and tenant", () => {
    assert.notEqual(partyFilterStorageKey("user-a", "tenant-a"), partyFilterStorageKey("user-b", "tenant-a"));
    assert.notEqual(partyFilterStorageKey("user-a", "tenant-a"), partyFilterStorageKey("user-a", "tenant-b"));
    assert.equal(partyFilterStorageKey("", "tenant-a"), undefined);
  });

  it("rejects invalid, oversized, or malformed persisted criteria safely", () => {
    assert.equal(normalizePartyFilter({ search: "x", partyType: "Everything", role: "", status: "" }), undefined);
    assert.equal(normalizePartyFilter({ search: "x".repeat(201), partyType: "", role: "", status: "" }), undefined);
    const storage = { getItem: () => "not-json", setItem: () => undefined } as unknown as Storage;
    assert.deepEqual(readSavedPartyFilters(storage, "k"), []);
  });
});
