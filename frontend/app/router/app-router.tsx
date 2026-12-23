import React from "react";
import { createBrowserRouter, isRouteErrorResponse, Link, Outlet, useRouteError, type RouteObject } from "react-router-dom";
import { AppShell } from "../shell/app-shell.tsx";
import { PreviewPage } from "../preview-page.tsx";
import { WorkspaceHomePage } from "../workspace-home-page.tsx";
import { accountingRoutes } from "@modules/accounting/public.ts";
import { catalogRoutes } from "@modules/catalog/public.ts";
import { directoryRoutes } from "@modules/directory/public.ts";
import { finbaseRoutes } from "@modules/finbase/public.ts";
import { pricingRoutes } from "@modules/pricing/public.ts";
import { subledgerRoutes } from "@modules/subledger/public.ts";
import { taxRoutes } from "@modules/tax/public.ts";
import { inventoryRoutes } from "@modules/inventory/public.ts";
import { salesRoutes } from "@modules/sales/public.ts";
import { purchasingRoutes } from "@modules/purchasing/public.ts";
import { hrRoutes } from "@modules/hr/public.ts";
import { payrollRoutes } from "@modules/payroll/public.ts";
import { crmRoutes } from "@modules/crm/public.ts";
import { posRoutes } from "@modules/pos/public.ts";
import { identityRoutes } from "@modules/identity/public.ts";
import { invoicingRoutes } from "@modules/invoicing/public.ts";
import { migrationRoutes } from "@modules/migration/public.ts";
import { paymentsRoutes } from "@modules/payments/public.ts";
import { expensesRoutes } from "@modules/expenses/public.ts";
import { fixedAssetsRoutes } from "@modules/fixed-assets/public.ts";
import { projectsRoutes } from "@modules/projects/public.ts";
import { serviceRoutes } from "@modules/service/public.ts";
import { bankingRoutes } from "@modules/banking/public.ts";
import { settingsRoutes } from "@modules/settings/public.ts";
import { manufacturingRoutes } from "@modules/manufacturing/public.ts";
import { qualityRoutes } from "@modules/quality/public.ts";
import { planningRoutes } from "@modules/planning/public.ts";
import { supportRoutes } from "@modules/support/public.ts";
import { useTranslation } from "react-i18next";

import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";
import { NotificationCenterPage } from "../notifications/notification-center-page.tsx";
import { ModuleRootRoute } from "./module-root-route.tsx";
import type { ModuleRouteRegistration } from "./route-contract.ts";
import { buildAdminRoutes } from "../admin/routes.tsx";

const OperationalWorkPage = React.lazy(() => import("../work/operational-work-page.tsx").then(module => ({ default: module.OperationalWorkPage })));

function OperationalWorkRoute(): React.JSX.Element {
  const { t } = useTranslation("common");
  return <React.Suspense fallback={<main role="status" style={{ padding: "1rem", color: "var(--color-content-muted)" }}>{t("states.loading")}</main>}><OperationalWorkPage /></React.Suspense>;
}

function protectModuleRoutes(registration: ModuleRouteRegistration): RouteObject[] {
  const moduleIds = registration.navigation.moduleIds && registration.navigation.moduleIds.length > 0
    ? registration.navigation.moduleIds
    : [registration.navigation.id];
  const permission = registration.navigation.permissions ?? registration.navigation.permission;

  const wrapRoute = (route: RouteObject): RouteObject => {
    // If route element is already guarded by a specific PermissionGuard or ModuleRootRoute, preserve it
    const isAlreadyGuarded = React.isValidElement(route.element) && (
      route.element.type === PermissionGuard || route.element.type === ModuleRootRoute
    );

    const wrapped: RouteObject = {
      ...route,
      element: route.element ? (
        isAlreadyGuarded ? route.element : (
          <PermissionGuard permission={permission} moduleIds={moduleIds}>
            {route.element}
          </PermissionGuard>
        )
      ) : route.element
    };
    if (route.children) {
      wrapped.children = route.children.map(wrapRoute);
    }
    return wrapped;
  };

  return registration.routes.map(wrapRoute);
}

function NotFoundRoute(): React.JSX.Element {
  const { t } = useTranslation("navigation");
  return (
    <div style={{ padding: "3rem", textAlign: "center" }}>
      <h1>{t("notFound.title")}</h1>
      <p>{t("notFound.description")}</p>
      <Link to="/">{t("notFound.backHome")}</Link>
    </div>
  );
}

function RouteErrorView(): React.JSX.Element {
  const error = useRouteError();
  const { t } = useTranslation("navigation");
  const status = isRouteErrorResponse(error) ? error.status : undefined;
  const title = status === 404 ? t("notFound.title") : t("routeError.title");
  const message = status === 404 ? t("notFound.description") : t("routeError.description");

  return (
    <main style={{ minHeight: "100vh", display: "grid", placeItems: "center", padding: "2rem", background: "var(--color-surface-page)" }}>
      <section role="alert" style={{ maxWidth: "34rem", textAlign: "center", padding: "2rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-lg)", background: "var(--color-surface-card)" }}>
        <h1 style={{ margin: "0 0 0.75rem", color: "var(--color-status-danger)" }}>{title}</h1>
        <p style={{ margin: "0 0 1.5rem", color: "var(--color-content-muted)" }}>{message}</p>
        <div style={{ display: "flex", justifyContent: "center", gap: "0.75rem", flexWrap: "wrap" }}>
          <button type="button" onClick={() => window.location.reload()} style={{ padding: "0.5rem 1rem", borderRadius: "var(--radius-sm)", border: "1px solid var(--color-border-default)", cursor: "pointer" }}>{t("routeError.retry")}</button>
          <Link to="/" style={{ padding: "0.5rem 1rem", borderRadius: "var(--radius-sm)", background: "var(--color-brand-primary)", color: "white", textDecoration: "none" }}>{t("routeError.backHome")}</Link>
        </div>
      </section>
    </main>
  );
}

const workspaceRoutes: RouteObject = {
  path: "/",
  element: <AppShell />,
  errorElement: <RouteErrorView />,
  children: [
    { index: true, element: <WorkspaceHomePage /> },
    { path: "my-work", element: <PermissionGuard permission={{ anyOf: ["purchasing.request.read", "support.case.read"] }} moduleId="home" mode="read"><OperationalWorkRoute /></PermissionGuard> },
    { path: "notifications", element: <NotificationCenterPage /> },
    ...protectModuleRoutes(identityRoutes),
    ...protectModuleRoutes(directoryRoutes),
    ...protectModuleRoutes(catalogRoutes),
    ...protectModuleRoutes(invoicingRoutes),
    ...protectModuleRoutes(paymentsRoutes),
    ...protectModuleRoutes(accountingRoutes),
    ...protectModuleRoutes(migrationRoutes),
    ...protectModuleRoutes(finbaseRoutes),
    ...protectModuleRoutes(pricingRoutes),
    ...protectModuleRoutes(subledgerRoutes),
    ...protectModuleRoutes(taxRoutes),
    ...protectModuleRoutes(inventoryRoutes),
    ...protectModuleRoutes(manufacturingRoutes),
    ...protectModuleRoutes(qualityRoutes),
    ...protectModuleRoutes(planningRoutes),
    ...protectModuleRoutes(supportRoutes),
    ...protectModuleRoutes(salesRoutes),
    ...protectModuleRoutes(purchasingRoutes),
    ...protectModuleRoutes(hrRoutes),
    ...protectModuleRoutes(payrollRoutes),
    ...protectModuleRoutes(crmRoutes),
    ...protectModuleRoutes(posRoutes),
    ...protectModuleRoutes(expensesRoutes),
    ...protectModuleRoutes(fixedAssetsRoutes),
    ...protectModuleRoutes(projectsRoutes),
    ...protectModuleRoutes(serviceRoutes),
    ...protectModuleRoutes(bankingRoutes),
    ...protectModuleRoutes(settingsRoutes),
    { path: "preview", element: <PreviewPage /> },
    { path: "*", element: <NotFoundRoute /> }
  ]
};

const publicRoutes: RouteObject[] = [
  ...(paymentsRoutes.publicRoutes ?? []).map((route) => ({
    ...route,
    errorElement: <RouteErrorView />
  })),
  ...(supportRoutes.publicRoutes ?? []).map((route) => ({
    ...route,
    errorElement: <RouteErrorView />
  }))
];

export const appRouter = createBrowserRouter([
  buildAdminRoutes(<RouteErrorView />),
  workspaceRoutes,
  ...publicRoutes
]);

export function RouterOutlet(): React.JSX.Element {
  return <Outlet />;
}
