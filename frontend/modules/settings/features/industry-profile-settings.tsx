import React, { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useOutletContext } from "react-router-dom";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { Alert } from "../../../components/primitives/alert.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Spinner } from "../../../components/primitives/spinner.tsx";
import { httpClient } from "../../../core/api/http-client.ts";
import { useOptionalLegalEntityContext, useOptionalPermissions } from "../../../core/runtime/runtime-provider.tsx";

interface IndustryProfileDefinition { id: string; version: string; nameKey: string; descriptionKey: string; requiredModuleId: string; isComposite: boolean }
interface IndustryProfilePreview { profileId: string; profileVersion: string; fingerprint: string; canConfirm: boolean; selectedActivities: string[]; availableModules: string[]; activeModules: string[]; moduleStates: { moduleId: string; status: string; version: number; scopeType: string }[]; missingEntitlements: string[]; blockers: string[] }
interface IndustryProfileSelection { profileId: string; profileVersion: string; state: string; version: number }

export function IndustryProfileSettings(): React.JSX.Element {
  const { t } = useTranslation("settings");
  const entity = useOptionalLegalEntityContext();
  const outlet = useOutletContext<WorkspaceOutletContext | undefined>();
  const runtimePermissions = useOptionalPermissions();
  const permissions = outlet?.permissions ?? runtimePermissions;
  const [selectedProfile, setSelectedProfile] = useState<string>();
  const canRead = Boolean(permissions?.hasPermission("platform.settings.read"));
  const legalEntityId = entity?.legalEntityId ?? outlet?.legalEntityId ?? "";
  const definitions = useQuery({
    queryKey: ["industry-profiles", "definitions"],
    queryFn: () => httpClient<IndustryProfileDefinition[]>("/api/v1/platform/industry-profiles"),
    enabled: canRead
  });
  const selections = useQuery({
    queryKey: ["industry-profiles", legalEntityId, "selections"],
    queryFn: () => httpClient<IndustryProfileSelection[]>(`/api/v1/platform/industry-profiles/legal-entities/${legalEntityId}`, { legalEntityId }),
    enabled: canRead && Boolean(legalEntityId)
  });
  const preview = useQuery({
    queryKey: ["industry-profiles", legalEntityId, "preview", selectedProfile],
    queryFn: () => httpClient<IndustryProfilePreview>(`/api/v1/platform/industry-profiles/legal-entities/${legalEntityId}/preview/${selectedProfile}`, { legalEntityId }),
    enabled: canRead && Boolean(legalEntityId && selectedProfile)
  });

  if (!legalEntityId) return <Alert variant="info" title={t("scope.title")}>{t("scope.unavailable")}</Alert>;
  if (!canRead) return <Alert variant="warning" title={t("industry.title")}>{t("industry.noAccess")}</Alert>;
  if (definitions.isLoading || selections.isLoading) return <div style={{ display: "grid", placeItems: "center", minHeight: "10rem" }}><Spinner size="medium" /></div>;
  if (definitions.isError || selections.isError || !definitions.data || !selections.data) return <Alert variant="danger" title={t("industry.title")}>{t("industry.loadError")}</Alert>;

  return <section aria-label={t("industry.title")} style={{ display: "grid", gap: "1rem" }}>
    <header>
      <h2 style={{ margin: 0, fontSize: "1.25rem", color: "var(--color-content-primary)" }}>{t("industry.title")}</h2>
      <p style={{ margin: "0.35rem 0 0", color: "var(--color-content-muted)" }}>{t("industry.subtitle")}</p>
    </header>
    <Alert variant="info" title={t("industry.existingSelection")}>{selections.data.length ? selections.data.map((item) => t(`industry.activities.${item.profileId}`, { defaultValue: item.profileId })).join("، ") : t("industry.generalBaseline")}</Alert>
    <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(16rem, 1fr))", gap: "1rem" }}>
      {definitions.data.filter((item) => item.id !== "general-erp").map((item) => <article key={item.id} style={{ display: "grid", gap: ".65rem", padding: "1rem", background: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-lg)", boxShadow: "0 1px 2px rgba(15,23,42,.06), 0 8px 20px rgba(15,23,42,.04)" }}>
        <h3 style={{ margin: 0, color: "var(--color-content-primary)" }}>{t(profileCopy[item.id as keyof typeof profileCopy].name)}</h3>
        <p style={{ margin: 0, color: "var(--color-content-secondary)" }}>{t(profileCopy[item.id as keyof typeof profileCopy].description)}</p>
        <Button variant="secondary" onPress={() => { setSelectedProfile(item.id); }}>{t("industry.preview")}</Button>
      </article>)}
    </div>
    {preview.isLoading && <div style={{ display: "grid", placeItems: "center", minHeight: "6rem" }}><Spinner size="small" /></div>}
    {preview.data && <div aria-live="polite" style={{ display: "grid", gap: ".75rem", padding: "1rem", background: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-lg)", boxShadow: "0 1px 2px rgba(15,23,42,.06), 0 8px 20px rgba(15,23,42,.04)" }}>
      <h3 style={{ margin: 0 }}>{t(profileActivityLabel[preview.data.profileId as keyof typeof profileActivityLabel])}</h3>
      <Alert variant={preview.data.canConfirm ? "success" : "warning"} title={preview.data.canConfirm ? t("industry.previewAllowed") : t("industry.previewBlocked")}>
        {preview.data.blockers.map((code) => <div key={code}>{t(`industry.blockers.${code}`, { defaultValue: t("industry.blockers.unknown") })}</div>)}
      </Alert>
      <div><strong>{t("industry.activeCapabilities")}: </strong>{preview.data.activeModules.map(capabilityLabel).join("، ") || t("industry.none")}</div>
      {preview.data.moduleStates.some((state) => state.status !== "Active") && <div><strong>{t("industry.restrictedCapabilities")}: </strong>{preview.data.moduleStates.filter((state) => state.status !== "Active").map((state) => `${capabilityLabel(state.moduleId)} (${t(`industry.lifecycle.${state.status}`, { defaultValue: t("industry.lifecycle.unknown") })})`).join("، ")}</div>}
      {preview.data.missingEntitlements.length > 0 && <div><strong>{t("industry.missingEntitlements")}: </strong>{preview.data.missingEntitlements.map(capabilityLabel).join("، ")}</div>}
      <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("industry.previewNoChanges")}</p>
    </div>}
    {preview.isError && <Alert variant="danger" title={t("industry.title")}>{t("industry.previewError")}</Alert>}
  </section>;

  function capabilityLabel(id: string): string {
    return t(`industry.capabilities.${id}`, { defaultValue: t("industry.otherCapability") });
  }
}

const profileCopy = {
  construction: { name: "industry.construction.name", description: "industry.construction.description" },
  "real-estate-development": { name: "industry.realEstate.name", description: "industry.realEstate.description" },
  mixed: { name: "industry.mixed.name", description: "industry.mixed.description" }
} as const;

const profileActivityLabel = {
  construction: "industry.activities.construction",
  "real-estate-development": "industry.activities.real-estate-development",
  mixed: "industry.activities.mixed"
} as const;
