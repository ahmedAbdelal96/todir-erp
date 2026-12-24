import React from "react";
import type { RouteObject } from "react-router-dom";
import { lazyNamed } from "../router/lazy-route-component.ts";
import { AdminPermissionGuard, AdminShell } from "./shell/admin-shell.tsx";

const AdminDashboardPage = lazyNamed(
  () => import("./pages/admin-dashboard-page.tsx"),
  "AdminDashboardPage"
);
const AdminInquiriesPage = lazyNamed(
  () => import("./pages/admin-inquiries-page.tsx"),
  "AdminInquiriesPage"
);
const AdminCustomersPage = lazyNamed(
  () => import("./pages/admin-customers-page.tsx"),
  "AdminCustomersPage"
);
const AdminCustomerProfilePage = lazyNamed(
  () => import("./pages/admin-customer-profile-page.tsx"),
  "AdminCustomerProfilePage"
);
const AdminPlansPage = lazyNamed(
  () => import("./pages/admin-plans-page.tsx"),
  "AdminPlansPage"
);
const AdminTrialsPage = lazyNamed(
  () => import("./pages/admin-trials-page.tsx"),
  "AdminTrialsPage"
);
const AdminSubscriptionsPage = lazyNamed(
  () => import("./pages/admin-subscriptions-page.tsx"),
  "AdminSubscriptionsPage"
);
const AdminCollectionsPage = lazyNamed(
  () => import("./pages/admin-collections-page.tsx"),
  "AdminCollectionsPage"
);
const AdminOperatorsPage = lazyNamed(
  () => import("./pages/admin-operators-page.tsx"),
  "AdminOperatorsPage"
);
const AdminOperationsPage = lazyNamed(
  () => import("./pages/admin-operations-page.tsx"),
  "AdminOperationsPage"
);
const AdminAlertsPage = lazyNamed(
  () => import("./pages/admin-alerts-page.tsx"),
  "AdminAlertsPage"
);

export function buildAdminRoutes(errorElement: React.ReactNode): RouteObject {
  return {
    path: "/admin",
    element: <AdminShell />,
    errorElement,
    children: [
      {
        index: true,
        element: (
          <AdminPermissionGuard permission="control_plane.dashboard.read">
            <AdminDashboardPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "inquiries",
        element: (
          <AdminPermissionGuard permission="control_plane.inquiry.read">
            <AdminInquiriesPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "customers",
        element: (
          <AdminPermissionGuard permission="control_plane.customer.read">
            <AdminCustomersPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "customers/:customerId",
        element: (
          <AdminPermissionGuard permission="control_plane.customer.read">
            <AdminCustomerProfilePage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "plans",
        element: (
          <AdminPermissionGuard permission="control_plane.plan.read">
            <AdminPlansPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "trials",
        element: (
          <AdminPermissionGuard permission="control_plane.trial.manage">
            <AdminTrialsPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "subscriptions",
        element: (
          <AdminPermissionGuard permission="control_plane.subscription.read">
            <AdminSubscriptionsPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "collections",
        element: (
          <AdminPermissionGuard permission="control_plane.collection.read">
            <AdminCollectionsPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "operators",
        element: (
          <AdminPermissionGuard permission="control_plane.operator.manage">
            <AdminOperatorsPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "operations",
        element: (
          <AdminPermissionGuard permission="control_plane.operations.read">
            <AdminOperationsPage />
          </AdminPermissionGuard>
        )
      },
      {
        path: "alerts",
        element: <AdminAlertsPage />
      }
    ]
  };
}
