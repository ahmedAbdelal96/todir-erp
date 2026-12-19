import { lazy } from "react";
import { useNavigate, useParams } from "react-router-dom";
import type { ModuleRouteRegistration } from "@app/router/route-contract.ts";
import { catalogApi } from "./services/catalog-api.ts";

const ProductListPage = lazy(() => import("./pages/product-list-page.tsx").then(module => ({ default: module.ProductListPage })));
const ProductRecordPage = lazy(() => import("./pages/product-record-page.tsx").then(module => ({ default: module.ProductRecordPage })));

function CatalogListRoute(): React.JSX.Element {
  const navigate = useNavigate();
  return <ProductListPage onSelectProduct={(product) => navigate(`/catalog/${encodeURIComponent(product.id)}`)} />;
}

function CatalogRecordRoute(): React.JSX.Element {
  const navigate = useNavigate();
  const { productId = "" } = useParams();
  return <ProductRecordPage productId={productId} onBack={() => navigate("/catalog")} />;
}

export const catalogRoutes: ModuleRouteRegistration = {
  navigation: {
    id: "catalog",
    moduleIds: ["catalog"],
    path: "/catalog",
    navigationKey: "catalog",
    permission: "catalog.product.read",
    recordSearch: {
      permissions: ["catalog.product.read"],
      search: async (query, context) => {
        const page = await catalogApi.list({ search: query, page: 1, pageSize: 5 }, context.legalEntityId);
        return page.items.map((product) => ({
          id: product.id,
          title: product.displayName,
          type: "product",
          subtitle: product.sku ?? undefined,
          path: `/catalog/${encodeURIComponent(product.id)}`,
          keywords: [product.nameAr ?? "", product.nameEn ?? "", product.sku ?? ""]
        }));
      }
    },
    icon: "catalog"
  },
  routes: [
    { path: "catalog", element: <CatalogListRoute /> },
    { path: "catalog/:productId", element: <CatalogRecordRoute /> }
  ]
};
