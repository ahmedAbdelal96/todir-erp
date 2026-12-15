import React from "react";
import { NavLink, useOutletContext } from "react-router-dom";
import { useTranslation } from "react-i18next";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { CONSTRUCTION_DESTINATIONS, isDestinationPermitted } from "../../../app/router/destination-registry.ts";
import { hasAllPermissionsInAccess, hasAnyPermissionInAccess } from "../../../core/runtime/effective-access.ts";
import { useOptionalLegalEntityContext } from "../../../core/runtime/runtime-provider.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import styles from "../construction.module.css";

export function useConstructionScope() {
  const outlet = useOutletContext<WorkspaceOutletContext | undefined>();
  const entity = useOptionalLegalEntityContext();
  const access = outlet?.effectiveAccess;
  const entityId = outlet?.legalEntityId ?? entity?.legalEntityId ?? "";
  const scopeKey = [access?.tenantId, access?.membershipId, entityId, access?.branchId, access?.version].join("|");
  return {
    entityId, scopeKey, access,
    entityName: outlet?.legalEntityName ?? entity?.name,
    currency: entity?.baseCurrencyCode ?? "",
    timeZone: outlet?.legalEntityTimeZone,
    can: (...permissions: string[]) => hasAnyPermissionInAccess(access, ...permissions),
    canAll: (...permissions: string[]) => hasAllPermissionsInAccess(access, ...permissions)
  };
}

export function useConstructionText() {
  const { t } = useTranslation("construction");
  return (key: string) => t(key as never);
}

export function ConstructionFrame({ title, children, actions }: { title: string; children: React.ReactNode; actions?: React.ReactNode }) {
  const { access, entityName } = useConstructionScope();
  const { t } = useTranslation("navigation");
  const text = useConstructionText();
  return (
    <main className={styles.page}>
      <header className={styles.header}>
        <div>
          <h1 className={styles.heading}>{title}</h1>
          {entityName && <p className={styles.subheading}>{entityName}</p>}
        </div>
        {actions}
      </header>
      <nav className={styles.nav} aria-label={text("title")}>
        {CONSTRUCTION_DESTINATIONS.filter(destination => isDestinationPermitted(destination, access)).map(destination => (
          <NavLink key={destination.id} to={destination.path} end>{t(destination.labelKey as never)}</NavLink>
        ))}
      </nav>
      {children}
    </main>
  );
}

export function ConstructionState({ state }: { state: string }) {
  const text = useConstructionText();
  const known = ["Draft", "Issued", "Awarded", "Active", "Recorded", "Certified", "Disputed", "Corrected", "Completed", "Terminated", "Closed", "Cancelled", "Validated", "Applied", "Pending", "Linked", "NeedsResolution"];
  return <span className={styles.state}>{known.includes(state) ? text("states." + state) : text("messages.noValue")}</span>;
}

export function QueryState({ loading, error, retry }: { loading: boolean; error: boolean; retry: () => void }) {
  const text = useConstructionText();
  if (loading) return <div role="status" className={styles.empty}>{text("messages.loading")}</div>;
  if (error) return <div role="alert" className={styles.empty}><p>{text("messages.loadError")}</p><Button variant="secondary" onPress={retry}>{text("actions.retry")}</Button></div>;
  return null;
}
