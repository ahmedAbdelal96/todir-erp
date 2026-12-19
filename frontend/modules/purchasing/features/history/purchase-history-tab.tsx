import React from "react";
import { useTranslation } from "react-i18next";

export interface PurchaseHistoryTabProps {
  readonly legalEntityId: string;
}

export function PurchaseHistoryTab({ legalEntityId: _legalEntityId }: PurchaseHistoryTabProps): React.JSX.Element {
  const { t } = useTranslation("purchasing");

  return (
    <section
      aria-labelledby="purchasing-history-title"
      style={{
        display: "grid",
        gap: ".75rem",
        padding: "1.25rem",
        color: "var(--color-content-primary)",
        background: "var(--color-surface-card, #ffffff)",
        border: "1px solid var(--color-border, #cbd5e1)",
        borderRadius: "var(--radius-card, .5rem)"
      }}
    >
      <h2 id="purchasing-history-title" style={{ margin: 0, fontSize: "1.125rem", fontWeight: 700 }}>
        {t("history.title")}
      </h2>
      <p style={{ margin: 0, color: "var(--color-content-muted)" }}>
        {t("history.subtitle")}
      </p>
      <p role="status" style={{ margin: 0, color: "var(--color-content-muted)" }}>
        {t("history.unavailable")}
      </p>
    </section>
  );
}
