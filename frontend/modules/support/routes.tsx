import React from "react";
import type { ModuleRouteRegistration, PermissionCondition } from "../../app/router/route-contract.ts";
import { lazyNamed } from "../../app/router/lazy-route-component.ts";
import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";
import { ModuleRootRoute } from "../../app/router/module-root-route.tsx";
import { SUPPORT_DESTINATIONS } from "../../app/router/destination-registry.ts";

const SupportOverviewPage = lazyNamed(() => import("./pages/support-overview-page.tsx"), "SupportOverviewPage");
const SupportInboxPage = lazyNamed(() => import("./pages/support-inbox-page.tsx"), "SupportInboxPage");
const SupportCaseWorkspacePage = lazyNamed(
  () => import("./pages/support-case-workspace-page.tsx"),
  "SupportCaseWorkspacePage"
);
const SupportQueuesPage = lazyNamed(() => import("./pages/support-queues-page.tsx"), "SupportQueuesPage");
const SupportSlaPage = lazyNamed(() => import("./pages/support-sla-page.tsx"), "SupportSlaPage");
const SupportKnowledgePage = lazyNamed(() => import("./pages/support-knowledge-page.tsx"), "SupportKnowledgePage");
const SupportReportsPage = lazyNamed(() => import("./pages/support-reports-page.tsx"), "SupportReportsPage");
const SupportAdminPage = lazyNamed(() => import("./pages/support-admin-page.tsx"), "SupportAdminPage");
const SupportPortalPage = lazyNamed(() => import("./pages/support-portal-page.tsx"), "SupportPortalPage");

const supportModulePermissions: PermissionCondition = {
  anyOf: [
    "support.case.read",
    "support.case.create",
    "support.case.edit",
    "support.case.assign",
    "support.case.reply",
    "support.case.internal_note",
    "support.case.resolve",
    "support.case.close",
    "support.settings.manage",
    "support.analytics.read",
    "support.reports.read",
    "support.import",
    "support.sla.monitor",
    "support.sla.override",
    "support.privacy.manage"
  ]
};

const supportNavigation = {
  id: "support" as const,
  moduleIds: ["support"] as const,
  path: "/support",
  navigationKey: "support" as const,
  category: "sales" as const,
  destinations: SUPPORT_DESTINATIONS,
  permissions: supportModulePermissions,
  icon: "service"
};

export const supportRoutes: ModuleRouteRegistration = {
  navigation: supportNavigation,
  routes: [
    {
      path: "support",
      element: (
        <ModuleRootRoute
          module={supportNavigation}
          overviewPermission={{
            anyOf: [
              "support.case.read",
              "support.case.create",
              "support.analytics.read",
              "support.reports.read",
              "support.settings.manage"
            ]
          }}
          defaultElement={<SupportOverviewPage />}
        />
      )
    },
    {
      path: "support/inbox",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.case.read", "support.case.create", "support.case.reply"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportInboxPage />
        </PermissionGuard>
      )
    },
    {
      path: "support/cases/:caseId",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.case.read"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportCaseWorkspacePage />
        </PermissionGuard>
      )
    },
    {
      path: "support/queues",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.case.read", "support.case.assign"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportQueuesPage />
        </PermissionGuard>
      )
    },
    {
      path: "support/sla",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.analytics.read", "support.sla.monitor", "support.sla.override"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportSlaPage />
        </PermissionGuard>
      )
    },
    {
      path: "support/knowledge",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.case.read", "support.settings.manage"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportKnowledgePage />
        </PermissionGuard>
      )
    },
    {
      path: "support/reports",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.reports.read"] }}
          moduleId="support"
          mode="read"
        >
          <SupportReportsPage />
        </PermissionGuard>
      )
    },
    {
      path: "support/admin",
      element: (
        <PermissionGuard
          permission={{ anyOf: ["support.settings.manage", "support.privacy.manage", "support.import"] }}
          moduleId="support"
          mode="mixed"
        >
          <SupportAdminPage />
        </PermissionGuard>
      )
    }
  ],
  publicRoutes: [
    {
      path: "support/portal",
      element: <SupportPortalPage />
    }
  ]
};
