export type AdminNavIconKey = "dashboard" | "inquiries" | "customers";

export interface AdminNavDestination {
  readonly id: string;
  readonly path: string;
  readonly labelKey: string;
  readonly permission: string;
  readonly icon: AdminNavIconKey;
}

/**
 * Authoritative FE-1 + FE-2 seller operator destinations.
 * Only implemented workspaces are registered; no placeholders for FE-3..FE-5.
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
