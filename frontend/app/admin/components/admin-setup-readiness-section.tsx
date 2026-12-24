import React from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import { useTenantSetupReadiness } from "../hooks/use-control-plane-queries.ts";

export interface AdminSetupReadinessSectionProps {
  readonly tenantId?: string | undefined;
}

function getReadinessStatusIntent(
  status: string
): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "RequiredComplete":
    case "Active":
      return "success";
    case "RequiredIncomplete":
    case "AwaitingGoLive":
    case "Provisioning":
      return "warning";
    case "Unavailable":
    case "Failed":
    case "Disabled":
      return "danger";
    case "Optional":
    case "NotApplicable":
      return "neutral";
    default:
      return "info";
  }
}

const OWNER_HANDOFF_PATHS: Readonly<Record<string, string>> = {
  company: "/organization",
  identity: "/identity",
  numbering: "/organization",
  ledger: "/accounting",
  finbase: "/accounting",
  directory: "/directory",
  catalog: "/catalog",
  inventory: "/inventory",
  banking: "/banking"
};

export function AdminSetupReadinessSection({
  tenantId
}: AdminSetupReadinessSectionProps): React.JSX.Element | null {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canRead = hasPermission("control_plane.provisioning.read");
  const readinessQuery = useTenantSetupReadiness(
    operatorId,
    permissionFingerprint,
    tenantId,
    Boolean(tenantId && canRead)
  );

  if (!tenantId || !canRead) {
    return null;
  }

  return (
    <Surface>
      <div
        data-testid="setup-readiness-section"
        style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
      >
        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: "0.75rem"
          }}
        >
          <div>
            <h2 style={{ margin: 0, fontSize: "1.1rem" }}>
              {t("controlPlane:setupReadiness.title")}
            </h2>
            <p style={{ margin: "0.2rem 0 0", color: "var(--color-content-muted)", fontSize: "0.85rem" }}>
              {t("controlPlane:setupReadiness.subtitle")}
            </p>
          </div>
          <Button
            variant="secondary"
            size="compact"
            onClick={() => void readinessQuery.refetch()}
          >
            {t("common:actions.refresh")}
          </Button>
        </div>

        {readinessQuery.isLoading ? (
          <LoadingState message={t("common:states.loading")} />
        ) : readinessQuery.isError ? (
          <ErrorState
            title={t("controlPlane:setupReadiness.title")}
            message={t("controlPlane:setupReadiness.loadError")}
            onRetry={() => void readinessQuery.refetch()}
          />
        ) : !readinessQuery.data ? (
          <EmptyState
            title={t("controlPlane:setupReadiness.emptyTitle")}
            description={t("controlPlane:setupReadiness.emptyDescription")}
          />
        ) : (
          <>
            <Alert variant="info" title={t("controlPlane:setupReadiness.ownerBoundaryTitle")}>
              {t("controlPlane:setupReadiness.ownerBoundaryBody")}
            </Alert>

            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                gap: "0.75rem"
              }}
            >
              {(
                [
                  ["company", readinessQuery.data.setupReadiness.company],
                  ["identityMembership", readinessQuery.data.setupReadiness.identityMembership],
                  ["identity", readinessQuery.data.setupReadiness.identity],
                  ["numbering", readinessQuery.data.setupReadiness.numbering],
                  ["platformSettings", readinessQuery.data.setupReadiness.platformSettings]
                ] as const
              ).map(([key, fact]) => (
                <div
                  key={key}
                  style={{
                    padding: "0.75rem",
                    border: "1px solid var(--color-border-default)",
                    borderRadius: "6px",
                    display: "flex",
                    flexDirection: "column",
                    gap: "0.35rem"
                  }}
                >
                  <div style={{ fontWeight: 600, fontSize: "0.9rem" }}>
                    {t(`controlPlane:setupReadiness.platformFacts.${key}`, { defaultValue: key })}
                  </div>
                  <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                    <StatusBadge
                      label={t(`controlPlane:setupReadiness.status.${fact.status}`, {
                        defaultValue: fact.status
                      })}
                      intent={getReadinessStatusIntent(fact.status)}
                    />
                    <StatusBadge
                      label={t(`controlPlane:setupReadiness.applicability.${fact.applicability}`, {
                        defaultValue: fact.applicability
                      })}
                      intent="neutral"
                    />
                  </div>
                  {fact.missing && fact.missing.length > 0 ? (
                    <div style={{ fontSize: "0.78rem", color: "var(--color-status-warning)" }}>
                      {fact.missing
                        .map((code) =>
                          t(`controlPlane:setupReadiness.missingCodes.${code}`, { defaultValue: code })
                        )
                        .join("، ")}
                    </div>
                  ) : null}
                </div>
              ))}
            </div>

            {readinessQuery.data.setupReadiness.byLegalEntity.map((entityGroup, idx) => (
              <div key={entityGroup.legalEntityId} style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                <h3 style={{ margin: 0, fontSize: "0.95rem" }}>
                  {t("controlPlane:setupReadiness.entityHeading", {
                    index: idx + 1,
                    company: readinessQuery.data.tenant.displayName
                  })}
                </h3>
                <div style={{ overflowX: "auto" }}>
                  <div style={{ minWidth: "580px" }}>
                    <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("controlPlane:setupReadiness.columns.owner")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.columns.applicability")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.columns.status")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.columns.configuredCount")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.columns.missing")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.columns.handoff")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {entityGroup.owners.map((row) => {
                        const handoffPath = OWNER_HANDOFF_PATHS[row.owner];
                        return (
                          <TableRow key={`${entityGroup.legalEntityId}-${row.owner}`}>
                            <TableCell>
                              <span style={{ fontWeight: 600 }}>
                                {t(`controlPlane:setupReadiness.owners.${row.owner}`, {
                                  defaultValue: row.owner
                                })}
                              </span>
                            </TableCell>
                            <TableCell>
                              {t(`controlPlane:setupReadiness.applicability.${row.applicability}`, {
                                defaultValue: row.applicability
                              })}
                            </TableCell>
                            <TableCell>
                              <StatusBadge
                                label={t(`controlPlane:setupReadiness.status.${row.status}`, {
                                  defaultValue: row.status
                                })}
                                intent={getReadinessStatusIntent(row.status)}
                              />
                            </TableCell>
                            <TableCell>
                              {row.configuredRecordCount !== null && row.configuredRecordCount !== undefined
                                ? row.configuredRecordCount
                                : "—"}
                            </TableCell>
                            <TableCell>
                              {row.missing && row.missing.length > 0
                                ? row.missing
                                    .map((code) =>
                                      t(`controlPlane:setupReadiness.missingCodes.${code}`, {
                                        defaultValue: code
                                      })
                                    )
                                    .join("، ")
                                : "—"}
                            </TableCell>
                            <TableCell>
                              {handoffPath ? (
                                <BidiText>{handoffPath}</BidiText>
                              ) : (
                                "—"
                              )}
                            </TableCell>
                          </TableRow>
                        );
                      })}
                    </TableBody>
                  </Table>
                  </div>
                </div>
              </div>
            ))}

            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
              <h3 style={{ margin: 0, fontSize: "0.95rem" }}>
                {t("controlPlane:setupReadiness.entitlementsHeading")}
              </h3>
              {readinessQuery.data.entitlement ? (
                <div
                  style={{
                    padding: "0.75rem",
                    border: "1px solid var(--color-border-default)",
                    borderRadius: "6px",
                    display: "flex",
                    flexWrap: "wrap",
                    gap: "0.75rem",
                    alignItems: "center"
                  }}
                >
                  <StatusBadge
                    label={
                      readinessQuery.data.entitlement.isValid
                        ? t("controlPlane:setupReadiness.entitlementValid")
                        : t("controlPlane:setupReadiness.entitlementInvalid")
                    }
                    intent={readinessQuery.data.entitlement.isValid ? "success" : "danger"}
                  />
                  <span style={{ fontSize: "0.85rem" }}>
                    {t("controlPlane:setupReadiness.snapshotVersion", {
                      version: readinessQuery.data.entitlement.snapshotVersion
                    })}
                  </span>
                  <span style={{ fontSize: "0.85rem" }}>
                    {t("controlPlane:setupReadiness.validUntil")}{" "}
                    <DateTimeDisplay value={readinessQuery.data.entitlement.validUntil} />
                  </span>
                  <span style={{ fontSize: "0.85rem" }}>
                    {t("controlPlane:setupReadiness.grantedModules")}:{" "}
                    <BidiText>{readinessQuery.data.entitlement.modules.join(", ") || "—"}</BidiText>
                  </span>
                </div>
              ) : (
                <span style={{ fontSize: "0.85rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:setupReadiness.noEntitlement")}
                </span>
              )}

              {readinessQuery.data.moduleInstances.length > 0 ? (
                <div style={{ overflowX: "auto" }}>
                  <div style={{ minWidth: "580px" }}>
                    <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("controlPlane:setupReadiness.moduleColumns.module")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.moduleColumns.scope")}</TableHead>
                        <TableHead>{t("controlPlane:setupReadiness.moduleColumns.status")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {readinessQuery.data.moduleInstances.map((inst) => (
                        <TableRow key={inst.id}>
                          <TableCell>
                            <BidiText>{inst.moduleId}</BidiText>
                          </TableCell>
                          <TableCell>{inst.scopeType}</TableCell>
                          <TableCell>
                            <StatusBadge
                              label={t(`controlPlane:setupReadiness.status.${inst.status}`, {
                                defaultValue: inst.status
                              })}
                              intent={getReadinessStatusIntent(inst.status)}
                            />
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                  </div>
                </div>
              ) : null}
            </div>
          </>
        )}
      </div>
    </Surface>
  );
}
