import { isPermissionEffective, type EffectiveAccess } from "../../core/runtime/effective-access.ts";

interface OwnerHubDestination {
  readonly key: "directory" | "catalog" | "inventory" | "warehouses" | "accounting" | "banking" | "finance";
  readonly path: string;
  readonly required: readonly string[];
  readonly mutationAny?: readonly string[];
}

// These are actual owner routes, not seller links or a second migration engine.
// Both permission and live module entitlement/lifecycle are checked.
const OWNER_DESTINATIONS: readonly OwnerHubDestination[] = [
  { key: "finance", path: "/finbase", required: ["finbase.currency.read"] },
  { key: "directory", path: "/directory", required: ["directory.party.read"], mutationAny: ["directory.import"] },
  { key: "catalog", path: "/catalog", required: ["catalog.product.read"], mutationAny: ["catalog.import"] },
  { key: "warehouses", path: "/inventory/warehouses", required: [], mutationAny: ["inventory.warehouse.manage", "inventory.location.manage"] },
  { key: "inventory", path: "/inventory?view=opening", required: ["inventory.stock.read"], mutationAny: ["inventory.opening.manage", "inventory.opening.post"] },
  { key: "accounting", path: "/accounting", required: ["ledger.account.read"] },
  { key: "banking", path: "/banking/accounts", required: ["banking.accounts.read"] }
];

export function getAvailableOwnerHandoffs(access: EffectiveAccess | null | undefined): readonly OwnerHubDestination[] {
  return OWNER_DESTINATIONS.filter((destination) => Boolean(access) &&
    destination.required.every((permission) => isPermissionEffective(access, permission)) &&
    (!destination.mutationAny || destination.mutationAny.some((permission) => isPermissionEffective(access, permission, false))));
}
