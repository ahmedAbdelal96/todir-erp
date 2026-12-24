export type AdminNavIconKey =
  | "dashboard"
  | "inquiries"
  | "customers"
  | "plans"
  | "trials"
  | "subscriptions"
  | "collections"
  | "operators"
  | "operations";

export interface AdminNavDestination {
  readonly id: string;
  readonly path: string;
  readonly labelKey: string;
  readonly permission: string;
  readonly icon: AdminNavIconKey;
}

/**
 * Authoritative FE-1..FE-5 seller operator destinations.
 * Only implemented workspaces are registered.
 */
export const ADMIN_DESTINATIONS: readonly AdminNavDestination[] = [
  {
    id: "admin-dashboard",
    path: "/admin",
    labelKey: "controlPlane:nav.dashboard",
    permission: "control_plane.dashboard.read",
    icon: "dashboard"
  },
  {
    id: "admin-inquiries",
    path: "/admin/inquiries",
    labelKey: "controlPlane:nav.inquiries",
    permission: "control_plane.inquiry.read",
    icon: "inquiries"
  },
  {
    id: "admin-customers",
    path: "/admin/customers",
    labelKey: "controlPlane:nav.customers",
    permission: "control_plane.customer.read",
    icon: "customers"
  },
  {
    id: "admin-plans",
    path: "/admin/plans",
    labelKey: "controlPlane:nav.plans",
    permission: "control_plane.plan.read",
    icon: "plans"
  },
  {
    id: "admin-trials",
    path: "/admin/trials",
    labelKey: "controlPlane:nav.trials",
    permission: "control_plane.trial.manage",
    icon: "trials"
  },
  {
    id: "admin-subscriptions",
    path: "/admin/subscriptions",
    labelKey: "controlPlane:nav.subscriptions",
    permission: "control_plane.subscription.read",
    icon: "subscriptions"
  },
  {
    id: "admin-collections",
    path: "/admin/collections",
    labelKey: "controlPlane:nav.collections",
    permission: "control_plane.collection.read",
    icon: "collections"
  },
  {
    id: "admin-operators",
    path: "/admin/operators",
    labelKey: "controlPlane:nav.operators",
    permission: "control_plane.operator.manage",
    icon: "operators"
  },
  {
    id: "admin-operations",
    path: "/admin/operations",
    labelKey: "controlPlane:nav.operations",
    permission: "control_plane.operations.read",
    icon: "operations"
  }
];

export function hasAdminPermission(
  permissions: readonly string[],
  requiredPermission: string
): boolean {
  return permissions.includes(requiredPermission);
}

export function getPermittedAdminDestinations(
  permissions: readonly string[]
): readonly AdminNavDestination[] {
  return ADMIN_DESTINATIONS.filter((dest) => hasAdminPermission(permissions, dest.permission));
}

export function resolveAdminLandingPath(permissions: readonly string[]): string | null {
  const permitted = getPermittedAdminDestinations(permissions);
  return permitted[0]?.path ?? null;
}

export function getAdminPermissionFingerprint(permissions: readonly string[]): string {
  return [...permissions].sort().join("|") || "none";
}
