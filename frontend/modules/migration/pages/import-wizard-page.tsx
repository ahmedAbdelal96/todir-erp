import React from "react";
import { useNavigate, useOutletContext } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { Alert, Button, EmptyState } from "../../../components/primitives/index.ts";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { getAvailableOwnerHandoffs } from "../owner-handoffs.ts";

export interface ImportWizardPageProps {
  readonly onFinish?: (() => void) | undefined;
}

export function ImportWizardPage({ onFinish }: ImportWizardPageProps): React.JSX.Element {
  const { t } = useTranslation(["migration", "common"]);
  const navigate = useNavigate();
  const access = useOutletContext<WorkspaceOutletContext | undefined>()?.effectiveAccess;
  const visibleDestinations = getAvailableOwnerHandoffs(access);

  return (
    <div data-testid="owner-imports-opening-hub">
      <ListPage
        title={t("migration:hub.title")}
        subtitle={t("migration:hub.subtitle")}
        primaryAction={
          onFinish && visibleDestinations.some(destination => destination.key === "directory")
            ? {
                label: t("migration:wizard.backToDirectory"),
                onClick: onFinish,
                variant: "secondary"
              }
            : undefined
        }
      >
        <Alert variant="info" title={t("migration:hub.noticeTitle")}>
          {t("migration:hub.noticeBody")}
        </Alert>

        {visibleDestinations.length === 0 ? (
          <Surface>
            <EmptyState
              title={t("migration:hub.emptyTitle")}
              description={t("migration:hub.emptyDescription")}
            />
          </Surface>
        ) : (
          <div
            style={{
              display: "grid",
              gridTemplateColumns: "repeat(auto-fit, minmax(260px, 1fr))",
              gap: "1rem"
            }}
          >
            {visibleDestinations.map((dest) => (
              <Surface key={dest.key} title={t(`migration:hub.areas.${dest.key}.title`)}>
                <div style={{ display: "flex", flexDirection: "column", gap: "0.9rem", height: "100%", justifyContent: "space-between" }}>
                  <p style={{ margin: 0, color: "var(--color-content-secondary)", fontSize: "0.9rem", lineHeight: 1.5 }}>
                    {t(`migration:hub.areas.${dest.key}.description`)}
                  </p>
                  <div>
                    <Button
                      variant="primary"
                      size="compact"
                      data-testid={`hub-open-${dest.key}`}
                      onClick={() => navigate(dest.path)}
                    >
                      {t("migration:hub.openWorkspace")}
                    </Button>
                  </div>
                </div>
              </Surface>
            ))}
          </div>
        )}
      </ListPage>
    </div>
  );
}
