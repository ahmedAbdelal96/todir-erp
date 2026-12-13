import React from "react";
import { useTranslation } from "react-i18next";
import { LocalDateDisplay } from "../../../../components/fields/local-date-display.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { useTraceabilityMovementHistory } from "../../hooks/use-inventory-queries.ts";
import { toQty } from "../../utils.ts";

interface MovementHistoryProps {
  readonly legalEntityId: string;
  readonly identity: { readonly lotId: string } | { readonly serialId: string };
}

export function TraceabilityMovementHistory({ legalEntityId, identity }: MovementHistoryProps): React.JSX.Element {
  const { t } = useTranslation("inventory");
  const history = useTraceabilityMovementHistory(legalEntityId, identity);
  const items = history.data?.pages.flatMap((page) => page.items) ?? [];

  if (history.isPending && items.length === 0) {
    return <p role="status">{t("traceability.historyLoading")}</p>;
  }

  if (history.isError && items.length === 0) {
    return (
      <div role="alert">
        <p>{t("traceability.historyLoadFailed")}</p>
        <Button variant="secondary" onPress={() => void history.refetch()} disabled={history.isFetching}>
          {t("traceability.retryHistory")}
        </Button>
      </div>
    );
  }

  if (items.length === 0) {
    return <p>{t("traceability.noMovementHistory")}</p>;
  }

  return (
    <div>
      <h4 style={{ margin: "0 0 0.5rem", fontSize: "0.875rem", color: "var(--color-content-primary)" }}>
        {t("traceability.movementHistoryTitle")}
      </h4>
      <div style={{ overflowX: "auto", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-sm)" }}>
      <table aria-label={t("traceability.movementHistoryTitle")} style={{ width: "100%", fontSize: "0.8125rem", borderCollapse: "collapse" }}>
        <thead>
          <tr style={{ backgroundColor: "var(--color-surface-subtle)", borderBottom: "1px solid var(--color-border-default)" }}>
            <th style={{ padding: "0.5rem 0.75rem", textAlign: "start" }}>{t("history.date")}</th>
            <th style={{ padding: "0.5rem 0.75rem", textAlign: "start" }}>{t("history.operationType")}</th>
            <th style={{ padding: "0.5rem 0.75rem", textAlign: "end" }}>{t("history.quantity")}</th>
            <th style={{ padding: "0.5rem 0.75rem", textAlign: "start" }}>{t("history.source")}</th>
          </tr>
        </thead>
        <tbody>
          {items.map((movement) => (
            <tr key={movement.id} style={{ borderBottom: "1px solid var(--color-border-subtle)" }}>
              <td style={{ padding: "0.5rem 0.75rem" }}><LocalDateDisplay value={movement.operationalDate} /></td>
              <td style={{ padding: "0.5rem 0.75rem" }}>
                {t(`movementTypes.${movement.movementType}` as any, { defaultValue: t("common.notAvailable") })}
              </td>
              <td style={{ padding: "0.5rem 0.75rem", textAlign: "end", fontWeight: 600 }}>
                <bdi dir="ltr"><QuantityDisplay value={toQty(movement.signedBaseQuantity)} hideUnit /></bdi>
              </td>
              <td style={{ padding: "0.5rem 0.75rem" }}>
                {movement.legacyReference
                  ? <bdi dir="auto">{movement.legacyReference}</bdi>
                  : t(`sourceModules.${movement.sourceModule}` as any, { defaultValue: t("common.notAvailable") })}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      </div>
      {history.isError && (
        <div role="alert" style={{ marginTop: "0.5rem" }}>
          <span>{t("traceability.historyLoadFailed")}</span>{" "}
          <Button variant="secondary" onPress={() => void history.fetchNextPage()} disabled={history.isFetchingNextPage}>
            {t("traceability.retryHistory")}
          </Button>
        </div>
      )}
      {history.hasNextPage && (
        <Button variant="secondary" onPress={() => void history.fetchNextPage()} disabled={history.isFetchingNextPage}>
          {history.isFetchingNextPage ? t("traceability.historyLoadingMore") : t("traceability.loadMoreHistory")}
        </Button>
      )}
    </div>
  );
}
