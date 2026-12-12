import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { ProductPicker, type ProductPickerSelection } from "../../../catalog/public.ts";
import { Alert } from "../../../../components/primitives/alert.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { EmptyState } from "../../../../components/primitives/empty-state.tsx";
import { Pagination } from "../../../../components/primitives/pagination.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { InventoryStatusBadge } from "../../components/inventory-status-badge.tsx";
import { InventoryDataTable } from "../../components/inventory-data-table.tsx";
import { useStockBalanceSummary, useStockBalancesPage } from "../../hooks/use-inventory-queries.ts";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import { ProductStockCardModal } from "./product-stock-card-modal.tsx";
import { toQty } from "../../utils.ts";
import type { StockBalance, Warehouse } from "../../types.ts";

export interface StockTabProps {
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canReadStock: boolean;
  readonly canConfirmReceipt: boolean;
  readonly canConfirmIssue: boolean;
  readonly canCreateTransfer: boolean;
  readonly onOpenReceive: () => void;
  readonly onOpenIssue: () => void;
  readonly onOpenTransfer: () => void;
}

const selectStyle: React.CSSProperties = {
  width: "100%", minHeight: "2.5rem", padding: "0.5rem 0.75rem", borderRadius: "var(--radius-md, 0.5rem)",
  border: "1px solid var(--color-border-default)", backgroundColor: "var(--color-surface-card)", color: "var(--color-content-primary)"
};

export function StockTab({ legalEntityId, warehouses, canReadStock, canConfirmReceipt, canConfirmIssue, canCreateTransfer, onOpenReceive, onOpenIssue, onOpenTransfer }: StockTabProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const [product, setProduct] = useState<ProductPickerSelection | null>(null);
  const [warehouseId, setWarehouseId] = useState("");
  const [cursorStack, setCursorStack] = useState<(string | undefined)[]>([undefined]);
  const [activeStockCardVariantId, setActiveStockCardVariantId] = useState<string | null>(null);
  const cursor = cursorStack[cursorStack.length - 1];
  const pageQuery = useStockBalancesPage(legalEntityId, {
    ...(product ? { productVariantId: product.variantId } : {}),
    ...(warehouseId ? { warehouseId } : {}),
    ...(cursor ? { cursor } : {})
  }, Boolean(product));
  const summaryQuery = useStockBalanceSummary(legalEntityId, warehouseId || undefined);
  const balances = pageQuery.data?.items ?? [];
  const warehouseName = (id: string) => warehouses.find((warehouse) => warehouse.id === id)?.name ?? "—";

  useEffect(() => setCursorStack([undefined]), [product?.variantId, warehouseId]);

  const goNext = () => {
    const next = pageQuery.data?.nextCursor;
    if (pageQuery.data?.hasMore && next) setCursorStack((current) => [...current, next]);
  };
  const goPrevious = () => setCursorStack((current) => current.length > 1 ? current.slice(0, -1) : current);
  const retry = () => { void pageQuery.refetch(); void summaryQuery.refetch(); };

  if (!canReadStock) {
    return <Alert variant="warning" title={t("stock.permissionRequired")}>{t("stock.permissionRequiredDescription")}</Alert>;
  }

  const rowBalances = balances as readonly StockBalance[];
  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1rem", minWidth: 0 }}>
      <section aria-label={t("stock.searchAndActions")} style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-end", flexWrap: "wrap", gap: "1rem", padding: "1rem", background: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", boxShadow: "var(--shadow-card, 0 1px 2px rgb(16 42 67 / 8%), 0 4px 12px rgb(16 42 67 / 6%))" }}>
        <div style={{ display: "grid", gridTemplateColumns: "minmax(240px, 2fr) minmax(180px, 1fr)", gap: "0.75rem", flex: "1 1 440px", alignItems: "end" }}>
          <div style={{ display: "flex", gap: "0.5rem", alignItems: "flex-end", minWidth: 0 }}>
            <ProductPicker
              label={t("stock.searchProduct")}
              value={product?.variantId}
              onChange={setProduct}
              placeholder={t("stock.searchPlaceholder")}
            />
            {product && <Button variant="secondary" onPress={() => setProduct(null)} aria-label={t("stock.clearProductSearch")}>{t("stock.clearSearch")}</Button>}
          </div>
          <label style={{ display: "grid", gap: "0.3rem", fontSize: "0.8125rem", fontWeight: 600 }}>
            {t("stock.filterWarehouse")}
            <select value={warehouseId} onChange={(event) => setWarehouseId(event.target.value)} aria-label={t("stock.filterWarehouse")} style={selectStyle}>
              <option value="">{t("stock.allWarehouses")}</option>
              {warehouses.map((warehouse) => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} - {warehouse.name}</option>)}
            </select>
          </label>
        </div>
        <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
          {canConfirmReceipt && <Button variant="primary" onPress={onOpenReceive}>+ {t("quickActions.receive")}</Button>}
          {canConfirmIssue && <Button variant="secondary" onPress={onOpenIssue}>{t("quickActions.issue")}</Button>}
          {canCreateTransfer && <Button variant="secondary" onPress={onOpenTransfer}>{t("quickActions.transfer")}</Button>}
        </div>
      </section>

      {summaryQuery.isError && <Alert variant="danger" title={t("stock.summaryUnavailable")}>
        <div style={{ display: "flex", alignItems: "center", gap: "0.75rem", flexWrap: "wrap" }}>
          <span>{t("stock.summaryUnavailableDescription")}</span>
          <Button variant="secondary" onPress={() => void summaryQuery.refetch()}>{t("common.retry")}</Button>
        </div>
      </Alert>}
      {summaryQuery.data && <div aria-live="polite" style={{ display: "flex", gap: "0.75rem", flexWrap: "wrap", color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>
        <span>{t("stock.positionCount", { count: summaryQuery.data.positionCount })}</span>
        <span>{t("stock.variantCount", { count: summaryQuery.data.variantCount })}</span>
      </div>}

      {pageQuery.isError ? (
        <Alert variant="danger" title={t("errors.stockDataLoadFailed")}>
          <div style={{ display: "flex", alignItems: "center", gap: "0.75rem", flexWrap: "wrap" }}>
            <span>{t("errors.stockDataLoadFailedDescription")}</span>
            <Button variant="secondary" onPress={retry}>{t("common.retry")}</Button>
          </div>
        </Alert>
      ) : !product ? (
        <EmptyState title={t("stock.searchToViewTitle")} description={t("stock.searchToViewDescription")} />
      ) : pageQuery.isLoading ? (
        <div role="status" aria-live="polite" aria-busy="true" style={{ minHeight: "12rem", display: "grid", placeItems: "center", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)", color: "var(--color-content-secondary)" }}>{t("stock.loadingBalances")}</div>
      ) : balances.length === 0 ? (
        <EmptyState title={t("stock.title")} description={t("stock.noBalances")} />
      ) : (
        <>
          {product && <div style={{ color: "var(--color-content-secondary)", fontSize: "0.875rem" }}>
            {t("stock.selectedProduct")}: <InventoryProductDisplay productVariantId={product.variantId} displayName={product.displayName} sku={product.sku} />
          </div>}
          <InventoryDataTable minWidth="920px" ariaLabel={t("stock.title")}>
            <thead>
              <tr style={{ backgroundColor: "var(--color-surface-subtle, #f8fafc)", borderBottom: "1px solid var(--color-border-default)" }}>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("stock.product")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("stock.warehouse")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("stock.status")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("stock.onHand")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("stock.reserved")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("stock.available")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "center" }}>{t("stock.actions")}</th>
              </tr>
            </thead>
            <tbody>
              {rowBalances.map((balance) => (
                <tr key={`${balance.productVariantId}-${balance.warehouseId}-${balance.locationId}-${balance.stockStatus}-${balance.lotId ?? ""}-${balance.serialId ?? ""}`} style={{ borderBottom: "1px solid var(--color-border-subtle, #e2e8f0)" }}>
                  <td style={{ padding: "0.75rem 1rem", fontWeight: 600 }}>
                    <InventoryProductDisplay productVariantId={balance.productVariantId} displayName={balance.productDisplayName ?? (balance.productVariantId === product?.variantId ? product.displayName : null)} sku={balance.productSku ?? (balance.productVariantId === product?.variantId ? product.sku : null)} />
                  </td>
                  <td style={{ padding: "0.75rem 1rem" }}>{warehouseName(balance.warehouseId)}</td>
                  <td style={{ padding: "0.75rem 1rem" }}><InventoryStatusBadge status={balance.stockStatus} /></td>
                  <td style={{ padding: "0.75rem 1rem", textAlign: "end", fontWeight: 700 }}><QuantityDisplay value={toQty(balance.onHandBaseQuantity)} /></td>
                  <td style={{ padding: "0.75rem 1rem", textAlign: "end", color: "var(--color-status-warning)" }}><QuantityDisplay value={toQty(balance.reservedBaseQuantity)} /></td>
                  <td style={{ padding: "0.75rem 1rem", textAlign: "end", fontWeight: 700, color: "var(--color-status-success)" }}><QuantityDisplay value={toQty(balance.availableBaseQuantity)} /></td>
                  <td style={{ padding: "0.75rem 1rem", textAlign: "center" }}><Button variant="secondary" onPress={() => setActiveStockCardVariantId(balance.productVariantId)}>{t("stock.viewCard")}</Button></td>
                </tr>
              ))}
            </tbody>
          </InventoryDataTable>
          <Pagination
            page={cursorStack.length}
            totalPages={pageQuery.data?.hasMore ? cursorStack.length + 1 : cursorStack.length}
            onPageChange={(page) => page < cursorStack.length ? setCursorStack((current) => current.slice(0, page)) : page === cursorStack.length + 1 ? goNext() : undefined}
            pageSize={100}
            {...(!product && summaryQuery.data ? { totalItems: summaryQuery.data.positionCount } : {})}
            isDisabled={pageQuery.isFetching}
          />
        </>
      )}

      {activeStockCardVariantId && <ProductStockCardModal
        isOpen
        onClose={() => setActiveStockCardVariantId(null)}
        legalEntityId={legalEntityId}
        productVariantId={activeStockCardVariantId}
        balances={rowBalances}
        warehouses={warehouses}
        {...(canConfirmReceipt ? { onReceiveClick: onOpenReceive } : {})}
        {...(canConfirmIssue ? { onIssueClick: onOpenIssue } : {})}
        {...(canCreateTransfer ? { onTransferClick: onOpenTransfer } : {})}
      />}
    </div>
  );
}
