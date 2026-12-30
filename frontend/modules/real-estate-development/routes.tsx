import React from "react";
import type { ModuleRouteRegistration } from "../../app/router/route-contract.ts";
import { REAL_ESTATE_DEVELOPMENT_DESTINATIONS } from "../../app/router/destination-registry.ts";
import { ModuleRootRoute } from "../../app/router/module-root-route.tsx";
import { PermissionGuard } from "../../core/runtime/permission-guard.tsx";
import { lazyNamed } from "../../app/router/lazy-route-component.ts";

const AvailablePropertiesPage = lazyNamed(() => import("./pages/available-properties-page.tsx"), "AvailablePropertiesPage");
const DevelopmentsPage = lazyNamed(() => import("./pages/developments-page.tsx"), "DevelopmentsPage");
const DevelopmentWorkspacePage = lazyNamed(() => import("./pages/development-workspace-page.tsx"), "DevelopmentWorkspacePage");
const PricingPlansPage = lazyNamed(() => import("./pages/pricing-plans-page.tsx"), "PricingPlansPage");
const OffersPage = lazyNamed(() => import("./pages/offers-page.tsx"), "OffersPage");
const OfferDocumentPage = lazyNamed(() => import("./pages/offer-document-page.tsx"), "OfferDocumentPage");
const InquiriesPage = lazyNamed(() => import("./pages/inquiries-page.tsx"), "InquiriesPage");
const ReservationsPage = lazyNamed(() => import("./pages/reservations-page.tsx"), "ReservationsPage");
const ContractsPage = lazyNamed(() => import("./pages/contracts-page.tsx"), "ContractsPage");
const ContractDocumentPage = lazyNamed(() => import("./pages/contract-document-page.tsx"), "ContractDocumentPage");
const ContractDetailPage = lazyNamed(() => import("./pages/contract-detail-page.tsx"), "ContractDetailPage");
const CollectionsPage = lazyNamed(() => import("./pages/collections-page.tsx"), "CollectionsPage");
const ContractStatementPage = lazyNamed(() => import("./pages/contract-statement-page.tsx"), "ContractStatementPage");
const ContractCollectPage = lazyNamed(() => import("./pages/contract-collect-page.tsx"), "ContractCollectPage");
const InstrumentsPage = lazyNamed(() => import("./pages/instruments-page.tsx"), "InstrumentsPage");
const ContractReschedulePage = lazyNamed(() => import("./pages/contract-reschedule-page.tsx"), "ContractReschedulePage");
const ContractSettlementPage = lazyNamed(() => import("./pages/contract-settlement-page.tsx"), "ContractSettlementPage");
const ContractCancellationPage = lazyNamed(() => import("./pages/contract-cancellation-page.tsx"), "ContractCancellationPage");
const ContractAssignmentPage = lazyNamed(() => import("./pages/contract-assignment-page.tsx"), "ContractAssignmentPage");
const ContractSwapPage = lazyNamed(() => import("./pages/contract-swap-page.tsx"), "ContractSwapPage");

const navigation = {
  id: "real-estate-development",
  moduleIds: ["real-estate-development"],
  path: "/real-estate-development",
  navigationKey: "realEstateDevelopment",
  permissions: {
    anyOf: [
      "realestate.property.read",
      "realestate.development.read",
      "realestate.development.create",
      "realestate.development.manage",
      "realestate.property.manage",
      "realestate.property.release",
      "realestate.authority.verify",
      "realestate.pricing.read",
      "realestate.pricing.manage",
      "realestate.offer.manage",
      "realestate.inquiry.manage",
      "realestate.reservation.manage",
      "realestate.contract.read",
      "realestate.contract.manage"
    ]
  },
  destinations: REAL_ESTATE_DEVELOPMENT_DESTINATIONS,
  icon: "real-estate-development"
} as const;

function guard(
  element: React.ReactNode,
  permission: string | { readonly anyOf?: readonly string[]; readonly allOf?: readonly string[] },
  mode: "read" | "mutation"
) {
  return (
    <PermissionGuard moduleId="real-estate-development" permission={permission} mode={mode}>
      {element}
    </PermissionGuard>
  );
}

export const realEstateDevelopmentRoutes: ModuleRouteRegistration = {
  navigation,
  routes: [
    {
      path: "real-estate-development",
      element: (
        <ModuleRootRoute
          module={navigation}
          overviewPermission={{ anyOf: ["realestate.property.read", "realestate.development.read"] }}
          defaultElement={<AvailablePropertiesPage />}
        />
      )
    },
    {
      path: "real-estate-development/developments",
      element: guard(<DevelopmentsPage />, { anyOf: ["realestate.development.read", "realestate.development.create", "realestate.development.manage"] }, "read")
    },
    {
      path: "real-estate-development/developments/:id",
      element: guard(<DevelopmentWorkspacePage />, { anyOf: ["realestate.development.read", "realestate.property.read", "realestate.property.manage"] }, "read")
    },
    {
      path: "real-estate-development/pricing",
      element: guard(<PricingPlansPage />, { anyOf: ["realestate.pricing.read", "realestate.pricing.manage"] }, "read")
    },
    {
      path: "real-estate-development/offers",
      element: guard(<OffersPage />, { anyOf: ["realestate.offer.manage", "realestate.pricing.read"] }, "read")
    },
    {
      path: "real-estate-development/offers/new",
      element: guard(<OfferDocumentPage />, "realestate.offer.manage", "mutation")
    },
    {
      path: "real-estate-development/offers/:id",
      element: guard(<OfferDocumentPage />, { anyOf: ["realestate.offer.manage", "realestate.pricing.read"] }, "read")
    },
    {
      path: "real-estate-development/inquiries",
      element: guard(<InquiriesPage />, "realestate.inquiry.manage", "read")
    },
    {
      path: "real-estate-development/reservations",
      element: guard(<ReservationsPage />, "realestate.reservation.manage", "read")
    },
    {
      path: "real-estate-development/contracts",
      element: guard(<ContractsPage />, { anyOf: ["realestate.contract.read", "realestate.contract.manage"] }, "read")
    },
    {
      path: "real-estate-development/contracts/new",
      element: guard(<ContractDocumentPage />, "realestate.contract.manage", "mutation")
    },
    {
      path: "real-estate-development/contracts/:id",
      element: guard(<ContractDetailPage />, { anyOf: ["realestate.contract.read", "realestate.contract.manage"] }, "read")
    },
    {
      path: "real-estate-development/collections",
      element: guard(<CollectionsPage />, { allOf: ["realestate.contract.read", "subledger.statement.read", "subledger.read", "payments.read", "invoicing.customer_invoice.read"] }, "read")
    },
    {
      path: "real-estate-development/instruments",
      element: guard(<InstrumentsPage />, { allOf: ["realestate.contract.read", "payments.read"] }, "read")
    },
    {
      path: "real-estate-development/contracts/:id/statement",
      element: guard(<ContractStatementPage />, { allOf: ["realestate.contract.read", "subledger.statement.read", "subledger.read", "payments.read", "invoicing.customer_invoice.read"] }, "read")
    },
    {
      path: "real-estate-development/contracts/:id/collect",
      element: guard(<ContractCollectPage />, { allOf: ["realestate.contract.manage", "subledger.application.create", "subledger.read", "payments.read", "invoicing.customer_invoice.read"] }, "mutation")
    },
    {
      path: "real-estate-development/contracts/:id/reschedule",
      element: guard(<ContractReschedulePage />, { allOf: ["realestate.contract.manage", "subledger.statement.read"] }, "mutation")
    },
    {
      path: "real-estate-development/contracts/:id/settlement",
      element: guard(<ContractSettlementPage />, { allOf: ["realestate.contract.manage", "subledger.statement.read"] }, "mutation")
    },
    {
      path: "real-estate-development/contracts/:id/cancellation",
      element: guard(<ContractCancellationPage />, { allOf: ["realestate.contract.manage", "subledger.statement.read"] }, "mutation")
    },
    {
      path: "real-estate-development/contracts/:id/assignment",
      element: guard(<ContractAssignmentPage />, { allOf: ["realestate.contract.manage", "subledger.statement.read"] }, "mutation")
    },
    {
      path: "real-estate-development/contracts/:id/swap",
      element: guard(<ContractSwapPage />, { allOf: ["realestate.contract.manage", "subledger.statement.read"] }, "mutation")
    }
  ]
};
