import React from "react";
import { useTranslation } from "react-i18next";
import { PurchasingSupplierDisplay } from "../../components/purchasing-supplier-display.tsx";
import { PurchasingStatusBadge } from "../../components/purchasing-status-badge.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../../components/primitives/table.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import type { PurchaseOrderListItem } from "../../types.ts";

export interface ReturnsTabProps {
  readonly orders: PurchaseOrderListItem[];
  readonly isLoading: boolean;
  readonly onOpenNewReturn: (order: PurchaseOrderListItem) => void;
}

export function ReturnsTab({ orders, isLoading, onOpenNewReturn }: ReturnsTabProps): React.JSX.Element {
  const { t } = useTranslation("purchasing");
  const eligibleOrders = orders.filter((order) => ["Approved", "Open", "PartiallyCompleted"].includes(order.state));

  return (
    <section style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}>
      <header>
        <h2 style={{ margin: 0, fontSize: "1.125rem", fontWeight: 700, color: "var(--color-content-primary)" }}>{t("returns.title")}</h2>
        <p style={{ margin: "0.25rem 0 0", fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>{t("returns.subtitle")}</p>
      </header>
      <div style={{ overflowX: "auto", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)" }}>
        <Table aria-label={t("returns.eligibleOrders")}>
          <TableHeader><TableRow>
            <TableHead>{t("orders.number")}</TableHead>
            <TableHead>{t("orders.supplier")}</TableHead>
            <TableHead>{t("returns.status")}</TableHead>
            <TableHead>{t("returns.action")}</TableHead>
          </TableRow></TableHeader>
          <TableBody>
            {isLoading ? <TableRow><TableCell colSpan={4}>{t("common.loading", "Loading...")}</TableCell></TableRow>
              : eligibleOrders.length === 0 ? <TableRow><TableCell colSpan={4}>{t("returns.noEligibleOrders")}</TableCell></TableRow>
                : eligibleOrders.map((order) => <TableRow key={order.id}>
                  <TableCell>{order.poNumber ?? order.orderDate}</TableCell>
                  <TableCell><PurchasingSupplierDisplay supplierPartyId={order.supplierPartyId} /></TableCell>
                  <TableCell><PurchasingStatusBadge state={order.state} kind="commercial" /></TableCell>
                  <TableCell><Button variant="secondary" onPress={() => onOpenNewReturn(order)}>{t("returns.createForOrder")}</Button></TableCell>
                </TableRow>)}
          </TableBody>
        </Table>
      </div>
    </section>
  );
}
