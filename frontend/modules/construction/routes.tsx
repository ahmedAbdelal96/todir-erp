import React from "react";
import type { ModuleRouteRegistration } from "../../app/router/route-contract.ts";
import { CONSTRUCTION_DESTINATIONS } from "../../app/router/destination-registry.ts";
import { ModuleRootRoute } from "../../app/router/module-root-route.tsx";
import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";
import { lazyNamed } from "../../app/router/lazy-route-component.ts";
import { constructionCollections, type ConstructionCollection } from "./types.ts";

const RegisterPage = lazyNamed(() => import("./pages/register-page.tsx"), "ConstructionRegisterPage");
const DocumentPage = lazyNamed(() => import("./pages/document-page.tsx"), "ConstructionDocumentPage");
const EditorPage = lazyNamed(() => import("./pages/editor-page.tsx"), "ConstructionEditorPage");
const StatementsPage = lazyNamed(() => import("./pages/statements-page.tsx"), "ConstructionStatementsPage");
const PortfolioPage = lazyNamed(() => import("./pages/portfolio-page.tsx"), "ConstructionPortfolioPage");
const CashPurchaseWorkspace = lazyNamed(() => import("./pages/cash-purchase-workspace.tsx"), "ConstructionCashPurchaseWorkspace");

const navigation = {
  id: "construction", moduleIds: ["construction"], path: "/construction", navigationKey: "construction",
  permissions: { anyOf: ["construction.site.read", "construction.site.create", "construction.commercial.read", "construction.commercial.manage", "construction.execution.read", "construction.execution.manage", "construction.certificate.read", "construction.certificate.manage", "construction.funding.read", "construction.funding.manage", "construction.opening.read", "construction.opening.manage", "construction.statement.read"] },
  destinations: CONSTRUCTION_DESTINATIONS, icon: "construction"
} as const;

export const collectionPermissions: Record<ConstructionCollection, { read: string | { anyOf: readonly string[] }; manage: string }> = {
  sites: { read: { anyOf: ["construction.site.read", "construction.site.create"] }, manage: "construction.site.create" },
  estimates: { read: { anyOf: ["construction.commercial.read", "construction.commercial.manage"] }, manage: "construction.commercial.manage" },
  contracts: { read: { anyOf: ["construction.commercial.read", "construction.commercial.manage"] }, manage: "construction.commercial.manage" },
  "work-packages": { read: { anyOf: ["construction.execution.read", "construction.execution.manage"] }, manage: "construction.execution.manage" },
  activities: { read: { anyOf: ["construction.execution.read", "construction.execution.manage"] }, manage: "construction.execution.manage" },
  certificates: { read: { anyOf: ["construction.certificate.read", "construction.certificate.manage"] }, manage: "construction.certificate.manage" },
  funding: { read: { anyOf: ["construction.funding.read", "construction.funding.manage"] }, manage: "construction.funding.manage" },
  "opening-batches": { read: { anyOf: ["construction.opening.read", "construction.opening.manage"] }, manage: "construction.opening.manage" }
};

export function writePermission(collection: ConstructionCollection) {
  const permission = collectionPermissions[collection].manage;
  return ["estimates", "contracts", "funding", "opening-batches"].includes(collection)
    ? { allOf: [permission, "construction.finance.manage"] } : permission;
}

function guard(element: React.ReactNode, permission: ReturnType<typeof writePermission> | (typeof collectionPermissions)[ConstructionCollection]["read"], mode: "read" | "mutation") {
  return <PermissionGuard moduleId="construction" permission={permission} mode={mode}>{element}</PermissionGuard>;
}

export const constructionRoutes: ModuleRouteRegistration = {
  navigation,
  routes: [
    { path: "construction", element: <ModuleRootRoute module={navigation} overviewPermission={collectionPermissions.sites.read} defaultElement={<RegisterPage collection="sites" />} /> },
    { path: "construction/statements", element: guard(<StatementsPage />, { allOf: ["construction.statement.read", "projects.read"] }, "read") },
    { path: "construction/portfolio", element: guard(<PortfolioPage />, { allOf: ["construction.statement.read", "projects.read"] }, "read") },
    { path: "construction/sites/:id/cash-purchase", element: guard(<CashPurchaseWorkspace />, "construction.finance.manage", "mutation") },
    ...constructionCollections.flatMap(collection => {
      const permissions = collectionPermissions[collection];
      const path = "construction/" + collection;
      return [
        ...(collection === "sites" ? [] : [{ path, element: guard(<RegisterPage collection={collection} />, permissions.read, "read") }]),
        { path: path + "/new", element: guard(<EditorPage collection={collection} />, writePermission(collection), "mutation") },
        { path: path + "/:id/edit", element: guard(<EditorPage collection={collection} />, writePermission(collection), "mutation") },
        { path: path + "/:id", element: guard(<DocumentPage collection={collection} />, permissions.read, "read") }
      ];
    })
  ]
};
