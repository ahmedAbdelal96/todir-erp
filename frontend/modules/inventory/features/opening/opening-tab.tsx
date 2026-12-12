import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { InventoryDataTable } from "../../components/inventory-data-table.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { EmptyState } from "../../../../components/primitives/empty-state.tsx";
import { LoadingState } from "../../../../components/primitives/loading-state.tsx";
import { LocalDateDisplay } from "../../../../components/fields/local-date-display.tsx";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import { PostOpeningModal } from "./post-opening-modal.tsx";
import { OpeningBatchDialog } from "./opening-batch-dialog.tsx";
import { useMovementHistory } from "../../hooks/use-inventory-queries.ts";
import { toQty } from "../../utils.ts";
import type { Warehouse } from "../../types.ts";

export interface OpeningRecordView {
  readonly id: string;
  readonly productVariantId: string;
  readonly warehouseName: string;
  readonly quantity: number;
  readonly legacyRef: string;
  readonly operationalDate: string;
}

export interface OpeningTabProps {
  readonly legalEntityId: string;
  readonly warehouses: readonly Warehouse[];
  readonly canManageValuation: boolean;
  readonly canPostOpening: boolean;
  readonly canManageOpening: boolean;
}

export function OpeningTab({ legalEntityId, warehouses, canManageValuation, canPostOpening, canManageOpening }: OpeningTabProps): React.JSX.Element {
  const { t } = useTranslation("inventory");

  const [isPostModalOpen, setIsPostModalOpen] = useState(false);
  const [isBatchDialogOpen, setIsBatchDialogOpen] = useState(false);
  const [cursor, setCursor] = useState<{ effectiveAt: string; sequence: number; id: string } | null>(null);
  const [openingRecords, setOpeningRecords] = useState<OpeningRecordView[]>([]);

  const historyQuery = useMovementHistory(legalEntityId, {
    movementType: "Opening",
    ...(cursor ? { beforeEffectiveAt: cursor.effectiveAt, beforeSequence: cursor.sequence, beforeId: cursor.id } : {}),
    limit: 200
  });
  useEffect(() => {
    if (!historyQuery.data) return;
    const next = historyQuery.data.items.map(item => ({
      // One operation may contain multiple movement rows; key the rendered row by its immutable movement identity.
      id: item.id,
      productVariantId: item.productVariantId,
      warehouseName: warehouses.find(warehouse => warehouse.id === item.warehouseId)?.name ?? item.warehouseId,
      quantity: item.signedBaseQuantity,
      legacyRef: item.legacyReference ?? "—",
      operationalDate: item.operationalDate
    }));
    setOpeningRecords(current => {
      const known = new Set(current.map(item => item.id));
      return [...current, ...next.filter(item => !known.has(item.id))];
    });
  }, [historyQuery.data, warehouses]);

  const loadMore = () => {
    const last = historyQuery.data?.items.at(-1);
    if (!last || !historyQuery.data?.hasMore) return;
    setCursor({ effectiveAt: last.effectiveAt, sequence: last.sequence, id: last.id });
  };

  const resetHistory = () => {
    setOpeningRecords([]);
    setCursor(null);
  };

  const handleOpeningPosted = (_op: { id: string; productVariantId: string; warehouseName: string; quantity: number; legacyRef: string }) => resetHistory();

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}>
      {/* Notice Banner */}
      <div
        style={{
          padding: "1rem",
          backgroundColor: "#eff6ff",
          border: "1px solid #bfdbfe",
          borderRadius: "var(--radius-md)",
          display: "flex",
          alignItems: "center",
          gap: "0.75rem"
        }}
      >
        <span style={{ fontSize: "0.875rem", color: "#1e3a8a", lineHeight: 1.5 }}>
          {t("opening.notice")}
        </span>
      </div>

      {/* Header and Action */}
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
            {t("opening.title")}
          </h3>
          <span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
            {t("opening.subtitle")}
          </span>
        </div>
        <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
          {canPostOpening && <Button variant="secondary" onPress={() => setIsPostModalOpen(true)}>
            + {t("opening.postOpening")}
          </Button>}
          {canManageOpening && <Button variant="primary" onPress={() => setIsBatchDialogOpen(true)}>
            + {t("opening.createBatch")}
          </Button>}
        </div>
      </div>

      {/* Table */}
      {historyQuery.isLoading ? <LoadingState variant="skeleton" skeletonRows={5} /> : historyQuery.isError && openingRecords.length === 0 ? (
        <div role="alert" style={{ display: "grid", gap: "0.75rem", justifyItems: "start" }}>
          <span>{t("opening.historyLoadError")}</span>
          <Button variant="secondary" onPress={() => void historyQuery.refetch()} isLoading={historyQuery.isFetching}>{t("common.retry")}</Button>
        </div>
      ) : openingRecords.length === 0 ? (
        <EmptyState title={t("opening.title")} description={t("common.empty")} />
      ) : (
        <InventoryDataTable minWidth="850px" ariaLabel={t("opening.title")}>
          <thead>
            <tr style={{ backgroundColor: "var(--color-surface-subtle, #f8fafc)", borderBottom: "1px solid var(--color-border-default)" }}>
              <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("history.date")}</th>
              <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("opening.product")}</th>
              <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("opening.warehouse")}</th>
              <th style={{ padding: "0.75rem 1rem", textAlign: "end" }}>{t("opening.quantity")}</th>
              <th style={{ padding: "0.75rem 1rem", textAlign: "start" }}>{t("opening.legacyReference")}</th>
            </tr>
          </thead>
          <tbody>
            {openingRecords.map((op) => (
              <tr key={op.id} style={{ borderBottom: "1px solid var(--color-border-subtle, #e2e8f0)" }}>
                <td style={{ padding: "0.75rem 1rem" }}>
                  <LocalDateDisplay value={op.operationalDate} />
                </td>
                <td style={{ padding: "0.75rem 1rem" }}>
                  <InventoryProductDisplay productVariantId={op.productVariantId} />
                </td>
                <td style={{ padding: "0.75rem 1rem" }}>{op.warehouseName}</td>
                <td style={{ padding: "0.75rem 1rem", textAlign: "end", fontWeight: 700, color: "var(--color-status-success)" }}>
                  <QuantityDisplay value={toQty(op.quantity)} />
                </td>
                <td style={{ padding: "0.75rem 1rem", color: "var(--color-content-muted)" }}>
                  {op.legacyRef}
                </td>
              </tr>
            ))}
          </tbody>
        </InventoryDataTable>
      )}

      {historyQuery.data?.hasMore && <div style={{ display: "flex", justifyContent: "center" }}>
        <Button variant="secondary" isDisabled={historyQuery.isFetching} isLoading={historyQuery.isFetching} onPress={loadMore}>{t("opening.loadMoreHistory")}</Button>
      </div>}
      {historyQuery.isError && openingRecords.length > 0 && <div role="alert" style={{ display: "flex", alignItems: "center", gap: "0.75rem", color: "var(--color-status-danger)" }}>
        <span>{t("opening.historyLoadError")}</span>
        <Button variant="secondary" onPress={() => void historyQuery.refetch()} isLoading={historyQuery.isFetching}>{t("common.retry")}</Button>
      </div>}

      {/* Modal */}
      {canPostOpening && (
        <PostOpeningModal
          key={legalEntityId}
          isOpen={isPostModalOpen}
          onClose={() => setIsPostModalOpen(false)}
          legalEntityId={legalEntityId}
          warehouses={warehouses}
          canManageValuation={canManageValuation}
          onOpeningPosted={handleOpeningPosted}
        />
      )}
      <OpeningBatchDialog
        key={legalEntityId}
        isOpen={isBatchDialogOpen && canManageOpening}
        onClose={() => { setIsBatchDialogOpen(false); resetHistory(); }}
        legalEntityId={legalEntityId}
        warehouses={warehouses}
        canManageValuation={canManageValuation}
        canPost={canPostOpening}
      />
    </div>
  );
}
