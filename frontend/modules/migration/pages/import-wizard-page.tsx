import React from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { Alert, Button, EmptyState } from "../../../components/primitives/index.ts";
import { useOptionalPermissions } from "../../../core/runtime/index.ts";

export interface ImportWizardPageProps {
  readonly onFinish?: (() => void) | undefined;
}

interface OwnerHubDestination {
  readonly key: "directory" | "catalog" | "inventory" | "accounting" | "banking" | "organization";
  readonly path: string;
  readonly permission: string;
}

const OWNER_DESTINATIONS: readonly OwnerHubDestination[] = [
  { key: "organization", path: "/organization", permission: "platform.organization.read" },
  { key: "directory", path: "/directory", permission: "directory.party.read" },
  { key: "catalog", path: "/catalog", permission: "catalog.product.read" },
  { key: "inventory", path: "/inventory", permission: "inventory.stock.read" },
  { key: "accounting", path: "/accounting", permission: "accounting.journal.read" },
  { key: "banking", path: "/banking", permission: "banking.account.read" }
];

export function ImportWizardPage({ onFinish }: ImportWizardPageProps): React.JSX.Element {
  const { t } = useTranslation(["migration", "common"]);
  const navigate = useNavigate();
  const permissions = useOptionalPermissions();

  const visibleDestinations = OWNER_DESTINATIONS.filter((dest) =>
    permissions ? permissions.hasPermission(dest.permission) : true
  );

  return (
    <div data-testid="owner-imports-opening-hub">
      <ListPage
        title={t("migration:hub.title")}
        subtitle={t("migration:hub.subtitle")}
        primaryAction={
          onFinish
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
