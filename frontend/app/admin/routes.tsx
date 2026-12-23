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
      }
    ]
  };
}
