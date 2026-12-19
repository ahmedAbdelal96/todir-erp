import React from "react";
import type { ModuleRouteRegistration, OperationalRecordSearchContext, PermissionCondition } from "../../app/router/route-contract.ts";
import { lazyNamed } from "../../app/router/lazy-route-component.ts";
import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";
import { ModuleRootRoute } from "../../app/router/module-root-route.tsx";
import { SALES_DESTINATIONS } from "../../app/router/destination-registry.ts";
import { salesApi } from "./services/sales-api.ts";
const SalesOverviewPage = lazyNamed(() => import("./pages/sales-overview-page.tsx"), "SalesOverviewPage");
const SalesQuotationsPage = lazyNamed(() => import("./pages/sales-quotations-page.tsx"), "SalesQuotationsPage");
const SalesOrdersPage = lazyNamed(() => import("./pages/sales-orders-page.tsx"), "SalesOrdersPage");
const SalesReturnsPage = lazyNamed(() => import("./pages/sales-returns-page.tsx"), "SalesReturnsPage");
const SalesHistoryPage = lazyNamed(() => import("./pages/sales-history-page.tsx"), "SalesHistoryPage");
const SalesSettingsPage = lazyNamed(() => import("./pages/sales-settings-page.tsx"), "SalesSettingsPage");
const SalesIntelligencePage = lazyNamed(() => import("./pages/sales-intelligence-page.tsx"), "SalesIntelligencePage");

const salesModulePermissions: PermissionCondition = {
  anyOf: [
    "sales.quotation.read",
    "sales.quotation.create",
    "sales.quotation.edit",
    "sales.quotation.open",
    "sales.quotation.accept",
    "sales.quotation.decline",
    "sales.quotation.revise",
    "sales.quotation.cancel",
    "sales.quotation.convert_invoice",
    "sales.quotation.convert_order",
    "sales.order.read",
    "sales.order.create",
    "sales.order.edit",
    "sales.order.confirm",
    "sales.order.amend",
    "sales.order.cancel",
    "sales.order.fulfill",
    "sales.order.invoice",
    "sales.return.create",
    "sales.return.approve",
    "sales.return.execute",
    "sales.customer_profile.manage",
    "sales.channel.manage",
    "sales.team.manage",
    "sales.history.read",
    "sales.audit.read"
  ]
};

const salesNavigation = {
  id: "sales" as const,
  moduleIds: ["sales"] as const,
  path: "/sales",
  navigationKey: "sales" as const,
  category: "sales" as const,
  destinations: SALES_DESTINATIONS,
  recordSearch: {
    permissions: ["sales.order.read"],
    search: async (query: string, context: OperationalRecordSearchContext) => {
      if (!context.legalEntityId) return [];
      const page = await salesApi.listOrders(context.legalEntityId, { search: query, page: 1, pageSize: 5 });
      const search = new URLSearchParams({ search: query });
      return page.items.map((order) => ({
        id: order.id,
        title: order.number,
        type: "salesOrder" as const,
        path: `/sales/orders?${search.toString()}&open=${encodeURIComponent(order.id)}`
      }));
    }
  },
  permissions: salesModulePermissions,
  icon: "sales"
};

export const salesRoutes: ModuleRouteRegistration = {
  navigation: salesNavigation,
  routes: [
    {
      path: "sales",
      element: (
        <ModuleRootRoute
          module={salesNavigation}
          overviewPermission={SALES_DESTINATIONS[0]?.permission}
          defaultElement={<SalesOverviewPage />}
        />
      )
    },
    {
      path: "sales/quotations",
      element: (
        <PermissionGuard permission={SALES_DESTINATIONS[1]?.permission} moduleId="sales" mode="mixed">
          <SalesQuotationsPage />
        </PermissionGuard>
      )
    },
    {
      path: "sales/orders",
      element: (
        <PermissionGuard permission={SALES_DESTINATIONS[2]?.permission} moduleId="sales" mode="mixed">
          <SalesOrdersPage />
        </PermissionGuard>
      )
    },
    {
      path: "sales/returns",
      element: (
        <PermissionGuard permission={SALES_DESTINATIONS[3]?.permission} moduleId="sales" mode="mixed">
          <SalesReturnsPage />
        </PermissionGuard>
      )
    },
    {
      path: "sales/history",
      element: (
        <PermissionGuard permission={SALES_DESTINATIONS[4]?.permission} moduleId="sales" mode="read">
          <SalesHistoryPage />
        </PermissionGuard>
      )
    },
    {
      path: "sales/settings",
      element: (
        <PermissionGuard permission={SALES_DESTINATIONS[5]?.permission} moduleId="sales" mode="mutation">
          <SalesSettingsPage />
        </PermissionGuard>
      )
    },
    {
      path: "sales/analysis/intelligence",
      element: (
        <PermissionGuard permission={{ anyOf: ["analysis.sales-intelligence.run.create", "analysis.sales-intelligence.history.read", "analysis.sales-intelligence.result.read", "analysis.sales-intelligence.recommendation.read"] }} moduleId="sales" mode="mixed">
          <SalesIntelligencePage />
        </PermissionGuard>
      )
    }
  ]
};
