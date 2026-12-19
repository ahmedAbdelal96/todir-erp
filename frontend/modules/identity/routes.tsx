import { lazy } from "react";
import { useNavigate, useParams } from "react-router-dom";
import type { ModuleRouteRegistration } from "@app/router/route-contract.ts";
import type { UserAccountSummary } from "./types.ts";
import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";

const UserListPage = lazy(() => import("./pages/user-list-page.tsx").then(module => ({ default: module.UserListPage })));
const UserRecordPage = lazy(() => import("./pages/user-record-page.tsx").then(module => ({ default: module.UserRecordPage })));
const LoginDomainSettingsPage = lazy(() => import("./pages/login-domain-settings-page.tsx").then(module => ({ default: module.LoginDomainSettingsPage })));
const RolePermissionsPage = lazy(() => import("./pages/role-permissions-page.tsx").then(module => ({ default: module.RolePermissionsPage })));

function UserListRoute(): React.JSX.Element {
  const navigate = useNavigate();
  return <UserListPage onSelectUser={(user: UserAccountSummary) => navigate(`/users/${encodeURIComponent(user.id)}`)} />;
}

function UserRecordRoute(): React.JSX.Element {
  const navigate = useNavigate();
  const { userId = "" } = useParams();
  return <UserRecordPage userId={userId} onBack={() => navigate("/users")} />;
}

export const identityRoutes: ModuleRouteRegistration = {
  navigation: {
    id: "users",
    moduleIds: ["users", "iam"],
    path: "/users",
    navigationKey: "users",
    permission: "platform.identity.read",
    icon: "users",
    destinations: [{ id: "identity.role-management", category: "admin", moduleId: "users", path: "/identity/roles", labelKey: "roleManagement", fallbackLabel: "Role management", icon: "settings", permission: "platform.role.manage", order: 20, mode: "mutation" }]
  },
  routes: [
    { path: "users", element: <UserListRoute /> },
    { path: "users/:userId", element: <UserRecordRoute /> },
    { path: "domain-settings", element: <LoginDomainSettingsPage /> },
    { path: "identity/roles", element: <PermissionGuard permission="platform.role.manage" mode="mutation"><RolePermissionsPage /></PermissionGuard> }
  ]
};
