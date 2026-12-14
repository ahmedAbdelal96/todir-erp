import React, { useMemo, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { InventoryDataTable } from "../../components/inventory-data-table.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { MoneyDisplay } from "../../../../components/fields/money-display.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { EmptyState } from "../../../../components/primitives/empty-state.tsx";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import { InventoryProductPicker } from "../../components/inventory-product-picker.tsx";
import { useValuation, useReconciliation, useInventoryValueCorrections, useInventoryMutations, useInventoryScope } from "../../hooks/use-inventory-queries.ts";
import { resolveInventoryReconciliationDisplayState, toQty, toMoneyVal } from "../../utils.ts";
import type { Warehouse } from "../../types.ts";
import { Button } from "../../../../components/primitives/button.tsx";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Select } from "../../../../components/primitives/select.tsx";
import { catalogApi } from "../../../catalog/public.ts";

export interface ValuationTabProps {
  readonly legalEntityId: string;
  readonly canReadCost: boolean;
  readonly canCreateValueCorrection?: boolean;
  readonly canApproveValueCorrection?: boolean;
  readonly warehouses: readonly Warehouse[];
}

export function ValuationTab({
  legalEntityId,
  canReadCost,
  canCreateValueCorrection = false,
  canApproveValueCorrection = false,
  warehouses
}: ValuationTabProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;

  const [asOfDate, setAsOfDate] = useState<string>(today);
  const [productVariantId, setProductVariantId] = useState<string>("");
  const [isCorrectionOpen, setCorrectionOpen] = useState(false);
  const [correctionAmount, setCorrectionAmount] = useState("");
  const [correctionReason, setCorrectionReason] = useState("approved_cost_evidence");
  const correctionIdempotencyKey = useRef<string>(crypto.randomUUID());
  const { data: corrections = [], isError: correctionsError } = useInventoryValueCorrections(
    legalEntityId,
    canCreateValueCorrection || canApproveValueCorrection
  );
  const correctionVariantIds = [...new Set(corrections.map((correction) => correction.productVariantId))].sort();
  const { data: correctionProducts = [] } = useQuery({
    queryKey: ["inventory", "value-correction-products", legalEntityId, correctionVariantIds],
    queryFn: () => catalogApi.resolveBatch(correctionVariantIds, legalEntityId),
    enabled: correctionVariantIds.length > 0,
    staleTime: 5 * 60_000
  });
  const correctionProductByVariant = useMemo(
    () => new Map(correctionProducts.map((product) => [product.variantId, product])),
    [correctionProducts]
  );
  const selectedProduct = correctionProductByVariant.get(productVariantId);
  const mutations = useInventoryMutations(legalEntityId);

  // Cost queries are ONLY enabled if canReadCost is TRUE!
  const { data: valuation } = useValuation(
    legalEntityId,
    productVariantId,
    asOfDate,
    canReadCost
  );

  const {
    data: reconciliation,
    isPending: reconciliationLoading,
    isError: reconciliationError,
    isFetching: reconciliationFetching,
    refetch: retryReconciliation
  } = useReconciliation(
    legalEntityId,
    asOfDate,
    canReadCost
  );

  // If user lacks permission: Strict privacy notice!
  if (!canReadCost) {
    return (
      <div
        role="alert"
        style={{
          padding: "2rem",
          textAlign: "center",
          backgroundColor: "var(--color-surface-card)",
          border: "1px solid var(--color-border-default)",
          borderRadius: "var(--radius-md)",
          boxShadow: "0 1px 3px rgba(0, 0, 0, 0.05)"
        }}
      >
        <span style={{ fontSize: "2rem", display: "block", marginBottom: "0.5rem" }}>🔒</span>
        <h3 style={{ margin: "0 0 0.5rem", color: "var(--color-brand-primary)" }}>
          {t("valuation.title")}
        </h3>
        <p style={{ margin: 0, color: "var(--color-content-muted)", fontSize: "0.9375rem" }}>
          {t("valuation.costRestrictedNotice")}
        </p>
      </div>
    );
  }

  const reconciliationState = resolveInventoryReconciliationDisplayState({
    isPending: reconciliationLoading,
    isError: reconciliationError,
    data: reconciliation
  });
  const hasReconciliationResult = reconciliationState === "matched" || reconciliationState === "discrepancy";
  const hasDiscrepancy = reconciliationState === "discrepancy";
  const reconciliationLabel = t(`valuation.reconciliationCard.status${reconciliationState[0]?.toUpperCase()}${reconciliationState.slice(1)}` as any);
  const createCorrection = async () => {
    if (!valuation || !productVariantId || !correctionAmount || Number(correctionAmount) === 0) return;
    await mutations.createValueCorrection.mutateAsync({
      productVariantId,
      signedValueDelta: Number(correctionAmount),
      currencyCode: valuation.currencyCode,
      postingDate: asOfDate,
      idempotencyKey: correctionIdempotencyKey.current,
      reasonCode: correctionReason
    });
    correctionIdempotencyKey.current = crypto.randomUUID();
    setCorrectionOpen(false);
    setCorrectionAmount("");
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.5rem" }}>
      {/* Top Filter and Date Bar */}
      <div
        style={{
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: "1rem",
          padding: "1rem",
          backgroundColor: "var(--color-surface-card)",
          border: "1px solid var(--color-border-default)",
          borderRadius: "var(--radius-md)"
        }}
      >
        <div>
          <h3 style={{ margin: "0 0 0.25rem", fontSize: "1.125rem", color: "var(--color-brand-primary)" }}>
            {t("valuation.title")}
          </h3>
          <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
            {t("valuation.subtitle")}
          </span>
        </div>

        <div style={{ display: "flex", gap: "0.75rem", alignItems: "center", flexWrap: "wrap" }}>
          <div style={{ minWidth: "260px" }}>
            <InventoryProductPicker
              value={productVariantId}
              onChange={setProductVariantId}
            />
          </div>
          <div style={{ width: "160px", alignSelf: "flex-end" }}>
            <LocalDateField
              value={asOfDate}
              onChange={(val) => setAsOfDate(val ?? today)}
            />
          </div>
        </div>
      </div>

      {/* Inventory-to-GL Reconciliation Card */}
      <div
        style={{
          padding: "1.25rem",
          backgroundColor: "var(--color-surface-card)",
          border: `1px solid ${hasDiscrepancy ? "#fca5a5" : "var(--color-border-default)"}`,
          borderTop: `3px solid ${hasDiscrepancy ? "var(--color-status-danger)" : reconciliationState === "matched" ? "var(--color-status-success)" : "var(--color-border-default)"}`,
          borderRadius: "var(--radius-md)",
          boxShadow: "0 1px 3px rgba(0, 0, 0, 0.05)"
        }}
        aria-busy={reconciliationFetching}
      >
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: "1rem", flexWrap: "wrap", gap: "0.5rem" }}>
          <h4 style={{ margin: 0, fontSize: "1rem", color: "var(--color-brand-primary)" }}>
            {t("valuation.reconciliationCard.title")}
          </h4>
          <span
            role="status"
            style={{
              padding: "0.25rem 0.625rem",
              borderRadius: "var(--radius-sm)",
              fontSize: "0.75rem",
              fontWeight: 600,
              backgroundColor: hasDiscrepancy ? "#fee2e2" : reconciliationState === "matched" ? "#dcfce7" : "var(--color-surface-subtle)",
              color: hasDiscrepancy ? "#b91c1c" : reconciliationState === "matched" ? "#15803d" : "var(--color-content-muted)"
            }}
          >
            {reconciliationLabel}
          </span>
          {reconciliationState === "error" && (
            <Button variant="secondary" size="compact" onPress={() => void retryReconciliation()} isDisabled={reconciliationFetching}>
              {t("valuation.reconciliationCard.retry")}
            </Button>
          )}
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "1rem", marginBottom: "1rem" }}>
          <div style={{ padding: "0.75rem", backgroundColor: "var(--color-surface-subtle)", borderRadius: "var(--radius-sm)" }}>
            <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", display: "block" }}>
              {t("valuation.reconciliationCard.inventoryValue")}
            </span>
            <span style={{ fontSize: "1.25rem", fontWeight: 700, color: "var(--color-brand-primary)" }}>
              {hasReconciliationResult && reconciliation ? (
                <MoneyDisplay value={toMoneyVal(reconciliation.inventoryValue, reconciliation.currencyCode)} />
              ) : "—"}
            </span>
          </div>

          <div style={{ padding: "0.75rem", backgroundColor: "var(--color-surface-subtle)", borderRadius: "var(--radius-sm)" }}>
            <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", display: "block" }}>
              {t("valuation.reconciliationCard.ledgerValue")}
            </span>
            <span style={{ fontSize: "1.25rem", fontWeight: 700, color: "var(--color-brand-primary)" }}>
              {hasReconciliationResult && reconciliation ? (
                <MoneyDisplay value={toMoneyVal(reconciliation.ledgerValue, reconciliation.currencyCode)} />
              ) : "—"}
            </span>
          </div>

          <div style={{ padding: "0.75rem", backgroundColor: "var(--color-surface-subtle)", borderRadius: "var(--radius-sm)" }}>
            <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", display: "block" }}>
              {t("valuation.reconciliationCard.difference")}
            </span>
            <span style={{ fontSize: "1.25rem", fontWeight: 700, color: hasDiscrepancy ? "var(--color-status-danger)" : reconciliationState === "matched" ? "var(--color-status-success)" : "var(--color-content-muted)" }}>
              {hasReconciliationResult && reconciliation ? (
                <MoneyDisplay value={toMoneyVal(reconciliation.difference, reconciliation.currencyCode)} />
              ) : "—"}
            </span>
          </div>
        </div>

        {/* Diagnostics list if discrepancy */}
        {hasDiscrepancy && reconciliation?.diagnostics && reconciliation.diagnostics.length > 0 && (
          <div style={{ padding: "0.75rem", backgroundColor: "#fffbeb", border: "1px solid #fde68a", borderRadius: "var(--radius-sm)", fontSize: "0.8125rem", color: "#92400e" }}>
            <div style={{ fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("valuation.reconciliationCard.diagnosticsTitle")}:
            </div>
            <ul style={{ margin: 0, paddingInlineStart: "1.25rem" }}>
              {reconciliation.diagnostics.map((diag, idx) => (
                <li key={idx}>{diag}</li>
              ))}
            </ul>
          </div>
        )}
      </div>

      {/* Product Valuation Snapshot Card */}
      <div
        style={{
          padding: "1.25rem",
          backgroundColor: "var(--color-surface-card)",
          border: "1px solid var(--color-border-default)",
          borderRadius: "var(--radius-md)",
          boxShadow: "0 1px 3px rgba(0, 0, 0, 0.05)"
        }}
      >
        <h4 style={{ margin: "0 0 1rem", fontSize: "1rem", color: "var(--color-brand-primary)" }}>
          {t("valuation.title")} — <InventoryProductDisplay productVariantId={productVariantId} displayName={selectedProduct?.displayName} sku={selectedProduct?.sku} inline />
        </h4>

        {!valuation ? (
          <EmptyState title={t("valuation.title")} description={t("common.empty")} />
        ) : (
          <InventoryDataTable minWidth="750px" ariaLabel={t("valuation.title")}>
            <thead>
              <tr style={{ backgroundColor: "var(--color-surface-subtle, #f8fafc)", borderBottom: "1px solid var(--color-border-default)" }}>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("stock.product")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("valuation.costMethod")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("valuation.quantityValuated")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("valuation.carryingValue")}</th>
                <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("valuation.asOfDate")}</th>
              </tr>
            </thead>
            <tbody>
              <tr style={{ borderBottom: "1px solid var(--color-border-subtle, #e2e8f0)" }}>
                <td style={{ padding: "0.75rem 1rem", fontWeight: 600 }}>
                  <InventoryProductDisplay productVariantId={valuation.productVariantId} displayName={selectedProduct?.displayName} sku={selectedProduct?.sku} />
                </td>
                <td style={{ padding: "0.75rem 1rem" }}>
                  {t(`valuation.methods.${valuation.costingMethod}` as any, { defaultValue: valuation.costingMethod })}
                </td>
                <td style={{ padding: "0.75rem 1rem", textAlign: "end", fontWeight: 700 }}>
                  <QuantityDisplay value={toQty(valuation.quantity)} />
                </td>
                <td style={{ padding: "0.75rem 1rem", textAlign: "end", fontWeight: 700, color: "var(--color-brand-primary)" }}>
                  <MoneyDisplay value={toMoneyVal(valuation.carryingValue, valuation.currencyCode)} />
                </td>
                <td style={{ padding: "0.75rem 1rem" }}>{valuation.asOfDate}</td>
              </tr>
            </tbody>
          </InventoryDataTable>
        )}
      </div>

      <section style={{ padding: "1.25rem", backgroundColor: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", boxShadow: "0 1px 3px rgba(0,0,0,0.05)" }}>
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "1rem", flexWrap: "wrap", marginBottom: "1rem" }}>
          <div>
            <h4 style={{ margin: 0, color: "var(--color-brand-primary)" }}>{t("valuation.corrections.title")}</h4>
            <p style={{ margin: "0.25rem 0 0", color: "var(--color-content-muted)" }}>{t("valuation.corrections.description")}</p>
          </div>
          {canCreateValueCorrection && (
            <Button onPress={() => setCorrectionOpen(true)} isDisabled={!productVariantId || !valuation}>
              {t("valuation.corrections.create")}
            </Button>
          )}
        </div>
        {correctionsError ? (
          <div role="alert">{t("valuation.corrections.loadError")}</div>
        ) : corrections.length === 0 ? (
          <EmptyState title={t("valuation.corrections.title")} description={t("valuation.corrections.empty")} />
        ) : (
          <InventoryDataTable minWidth="720px" ariaLabel={t("valuation.corrections.title")}>
            <thead><tr>
              <th style={{ padding: "0.75rem", textAlign: "start" }}>{t("valuation.corrections.date")}</th>
              <th style={{ padding: "0.75rem", textAlign: "start" }}>{t("stock.product")}</th>
              <th style={{ padding: "0.75rem", textAlign: "end" }}>{t("valuation.corrections.amount")}</th>
              <th style={{ padding: "0.75rem", textAlign: "start" }}>{t("valuation.corrections.reason")}</th>
              <th style={{ padding: "0.75rem", textAlign: "start" }}>{t("valuation.corrections.status")}</th>
              <th style={{ padding: "0.75rem", textAlign: "start" }}>{t("valuation.corrections.action")}</th>
            </tr></thead>
            <tbody>{corrections.map((correction) => (
              <tr key={correction.id}>
                <td style={{ padding: "0.75rem" }}>{correction.postingDate}</td>
                <td style={{ padding: "0.75rem" }}><InventoryProductDisplay productVariantId={correction.productVariantId} displayName={correctionProductByVariant.get(correction.productVariantId)?.displayName} sku={correctionProductByVariant.get(correction.productVariantId)?.sku} /></td>
                <td style={{ padding: "0.75rem", textAlign: "end" }}><MoneyDisplay value={toMoneyVal(correction.requestedSignedValueDelta, correction.currencyCode)} /></td>
                <td style={{ padding: "0.75rem" }}>{t(`valuation.corrections.reasons.${correction.reasonCode}`, { defaultValue: t("valuation.corrections.reasons.other") })}</td>
                <td style={{ padding: "0.75rem" }}>{t(`valuation.corrections.statuses.${correction.status}`, { defaultValue: t("valuation.corrections.statuses.unknown") })}</td>
                <td style={{ padding: "0.75rem" }}>
                  {canApproveValueCorrection && correction.status === "PendingApproval" && (
                    <Button size="small" onPress={() => void mutations.approveValueCorrection.mutateAsync(correction.id)} isLoading={mutations.approveValueCorrection.isPending}>
                      {t("valuation.corrections.approvePost")}
                    </Button>
                  )}
                </td>
              </tr>
            ))}</tbody>
          </InventoryDataTable>
        )}
      </section>

      <Dialog isOpen={isCorrectionOpen} onOpenChange={setCorrectionOpen} title={t("valuation.corrections.createTitle")}>
        <div style={{ display: "grid", gap: "1rem", paddingBlock: "1rem" }}>
          <TextField label={t("valuation.corrections.amount" )} type="number" step="0.000001" value={correctionAmount} onChange={setCorrectionAmount} isRequired />
          <Select
            label={t("valuation.corrections.reason")}
            selectedKey={correctionReason}
            onSelectionChange={(key) => setCorrectionReason(String(key))}
            options={[
              { id: "approved_cost_evidence", label: t("valuation.corrections.reasons.approved_cost_evidence") },
              { id: "supplier_invoice_correction", label: t("valuation.corrections.reasons.supplier_invoice_correction") },
              { id: "other_approved", label: t("valuation.corrections.reasons.other_approved") }
            ]}
            isRequired
          />
          <div style={{ color: "var(--color-content-muted)" }}>{t("valuation.corrections.valueOnlyNotice")}</div>
          {mutations.createValueCorrection.isError && <div role="alert">{t("valuation.corrections.saveError")}</div>}
          <div style={{ display: "flex", gap: "0.5rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" onPress={() => setCorrectionOpen(false)}>{t("common.cancel")}</Button>
            <Button onPress={() => void createCorrection()} isLoading={mutations.createValueCorrection.isPending} isDisabled={!correctionAmount || Number(correctionAmount) === 0}>
              {t("valuation.corrections.submit")}
            </Button>
          </div>
        </div>
      </Dialog>
    </div>
  );
}
