export interface PartyFilterCriteria {
  readonly search: string;
  readonly partyType: "" | "Organization" | "Person";
  readonly role: "" | "Customer" | "Supplier";
  readonly status: "" | "Active" | "Archived";
}

export interface SavedPartyFilter {
  readonly id: string;
  readonly name: string;
  readonly criteria: PartyFilterCriteria;
}

const allowed = {
  partyType: new Set(["", "Organization", "Person"]),
  role: new Set(["", "Customer", "Supplier"]),
  status: new Set(["", "Active", "Archived"])
};

export function normalizePartyFilter(value: unknown): PartyFilterCriteria | undefined {
  if (!value || typeof value !== "object") return undefined;
  const item = value as Record<string, unknown>;
  if (typeof item.search !== "string" || item.search.length > 200 ||
      typeof item.partyType !== "string" || !allowed.partyType.has(item.partyType) ||
      typeof item.role !== "string" || !allowed.role.has(item.role) ||
      typeof item.status !== "string" || !allowed.status.has(item.status)) return undefined;
  return { search: item.search, partyType: item.partyType as PartyFilterCriteria["partyType"], role: item.role as PartyFilterCriteria["role"], status: item.status as PartyFilterCriteria["status"] };
}

export function readSavedPartyFilters(storage: Storage, key: string): SavedPartyFilter[] {
  try {
    const parsed: unknown = JSON.parse(storage.getItem(key) ?? "[]");
    if (!Array.isArray(parsed)) return [];
    return parsed.flatMap((item): SavedPartyFilter[] => {
      if (!item || typeof item !== "object") return [];
      const record = item as Record<string, unknown>;
      const criteria = normalizePartyFilter(record.criteria);
      if (!criteria || typeof record.id !== "string" || typeof record.name !== "string" || !record.name.trim() || record.name.length > 80) return [];
      return [{ id: record.id, name: record.name, criteria }];
    }).slice(0, 30);
  } catch { return []; }
}

export function writeSavedPartyFilters(storage: Storage, key: string, filters: readonly SavedPartyFilter[]): void {
  try { storage.setItem(key, JSON.stringify(filters.slice(0, 30))); } catch { /* Storage can be unavailable in restricted browser contexts. */ }
}

export function partyFilterStorageKey(userId: string, tenantId: string): string | undefined {
  if (!userId.trim() || !tenantId.trim()) return undefined;
  return `directory-party-filters:v1:${encodeURIComponent(tenantId)}:${encodeURIComponent(userId)}`;
}
