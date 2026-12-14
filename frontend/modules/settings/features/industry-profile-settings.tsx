import React, { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useOutletContext } from "react-router-dom";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { Alert } from "../../../components/primitives/alert.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Spinner } from "../../../components/primitives/spinner.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { httpClient, generateKey } from "../../../core/api/http-client.ts";
import { useOptionalLegalEntityContext, useOptionalPermissions } from "../../../core/runtime/runtime-provider.tsx";
import { projectsApi } from "../../projects/services/projects-api.ts";
import type { ProjectListItem } from "../../projects/types.ts";

interface IndustryProfileDefinition { id: string; version: string; nameKey: string; descriptionKey: string; requiredModuleId: string; isComposite: boolean }
interface IndustryProfilePreview { profileId: string; profileVersion: string; fingerprint: string; canConfirm: boolean; moduleStates: { moduleId: string; status: string; version: number; scopeType: string }[]; blockers: string[] }
interface IndustryProfileSelection { profileId: string; profileVersion: string; state: string; version: number }
interface ApplyRequest { profileId: string; previewFingerprint: string; idempotencyKey: string; configuration: Record<string, string>; mode?: "Apply" | "Upgrade" | "RemoveSelection" }

export function IndustryProfileSettings(): React.JSX.Element {
  const { t } = useTranslation("settings");
  const entity = useOptionalLegalEntityContext();
  const outlet = useOutletContext<WorkspaceOutletContext | undefined>();
  const runtimePermissions = useOptionalPermissions();
  const permissions = outlet?.permissions ?? runtimePermissions;
  const queryClient = useQueryClient();
  const [selectedProfile, setSelectedProfile] = useState<string>();
  const [dialogOpen, setDialogOpen] = useState(false);
  const [removeDialogOpen, setRemoveDialogOpen] = useState(false);
  const [projectId, setProjectId] = useState<string | null>(null);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [saveError, setSaveError] = useState(false);
  const [saving, setSaving] = useState(false);
  const canRead = Boolean(permissions?.hasPermission("platform.settings.read"));
  const canManage = Boolean(permissions?.hasPermission("platform.settings.manage"));
  const legalEntityId = entity?.legalEntityId ?? outlet?.legalEntityId ?? "";
  const definitions = useQuery({
    queryKey: ["industry-profiles", legalEntityId, "available"],
    queryFn: () => httpClient<IndustryProfileDefinition[]>(`/api/v1/platform/industry-profiles/legal-entities/${legalEntityId}/available`, { legalEntityId }),
    enabled: canRead && Boolean(legalEntityId)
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
  const projects = useQuery({
    queryKey: ["projects", legalEntityId, "industry-setup"],
    queryFn: () => projectsApi.listProjects(legalEntityId, { page: 1, pageSize: 100, state: "Active" }),
    enabled: Boolean(legalEntityId && selectedProfile === "construction" && dialogOpen)
  });

  useEffect(() => {
    const onlyProfileId = definitions.data?.length === 1 ? definitions.data[0]?.id : undefined;
    if (onlyProfileId) setSelectedProfile(onlyProfileId);
    else if (selectedProfile && !definitions.data?.some((item) => item.id === selectedProfile)) setSelectedProfile(undefined);
  }, [definitions.data, selectedProfile]);

  if (!legalEntityId) return <Alert variant="info" title={t("scope.title")}>{t("scope.unavailable")}</Alert>;
  if (!canRead) return <Alert variant="warning" title={t("industry.title")}>{t("industry.noAccess")}</Alert>;
  if (definitions.isLoading || selections.isLoading) return <div style={{ display: "grid", placeItems: "center", minHeight: "10rem" }}><Spinner size="medium" /></div>;
  if (definitions.isError || selections.isError || !definitions.data || !selections.data) return <Alert variant="danger" title={t("industry.title")}>{t("industry.loadError")}</Alert>;

  const selectedDefinition = definitions.data.find((item) => item.id === selectedProfile);
  const ownerCreatePermission = selectedProfile === "construction" ? "construction.site.create" : "realestate.development.create";
  const ownerReadPermission = selectedProfile === "construction" ? "construction.site.read" : "realestate.development.read";
  const canConfigure = Boolean(canManage && permissions?.hasPermission(ownerCreatePermission));
  const canRemove = Boolean(canManage && permissions?.hasPermission(ownerReadPermission));
  const canSubmit = Boolean(canConfigure && preview.data?.canConfirm && name.trim().length >= 2 && code.trim() && (selectedProfile !== "construction" || projectId) && !saving);
  const hasSelection = Boolean(selectedProfile && selections.data.some((item) => item.profileId === selectedProfile));
  const handleApply = async (event: React.FormEvent<HTMLFormElement>): Promise<void> => {
    event.preventDefault();
    if (!selectedDefinition || !preview.data || !canSubmit) return;
    setSaving(true);
    setSaveError(false);
    const idempotencyKey = generateKey();
    const configuration = selectedProfile === "construction"
      ? { projectId: projectId ?? "", siteCode: code.trim(), displayName: name.trim() }
      : { developmentCode: code.trim(), displayName: name.trim() };
    try {
      await httpClient(`/api/v1/platform/industry-profiles/legal-entities/${legalEntityId}/confirm`, {
        method: "POST", legalEntityId, idempotencyKey,
        body: JSON.stringify({ profileId: selectedDefinition.id, previewFingerprint: preview.data.fingerprint, idempotencyKey, configuration } satisfies ApplyRequest)
      });
      setDialogOpen(false);
      setCode(""); setName(""); setProjectId(null);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["industry-profiles", legalEntityId] }),
        queryClient.invalidateQueries({ queryKey: ["construction", legalEntityId] }),
        queryClient.invalidateQueries({ queryKey: ["real-estate-development", legalEntityId] })
      ]);
    } catch {
      setSaveError(true);
    } finally {
      setSaving(false);
    }
  };
  const handleRemove = async (): Promise<void> => {
    if (!selectedDefinition || !preview.data?.canConfirm || !hasSelection || !canRemove || saving) return;
    setSaving(true);
    setSaveError(false);
    const idempotencyKey = generateKey();
    try {
      await httpClient(`/api/v1/platform/industry-profiles/legal-entities/${legalEntityId}/confirm`, {
        method: "POST", legalEntityId, idempotencyKey,
        body: JSON.stringify({ profileId: selectedDefinition.id, previewFingerprint: preview.data.fingerprint, idempotencyKey, configuration: {}, mode: "RemoveSelection" } satisfies ApplyRequest)
      });
      setRemoveDialogOpen(false);
      await queryClient.invalidateQueries({ queryKey: ["industry-profiles", legalEntityId] });
    } catch {
      setSaveError(true);
    } finally {
      setSaving(false);
    }
  };

  return <section aria-label={t("industry.title")} style={{ display: "grid", gap: "1rem" }}>
    <header>
      <h2 style={{ margin: 0, fontSize: "1.25rem", color: "var(--color-content-primary)" }}>{t("industry.title")}</h2>
      <p style={{ margin: "0.35rem 0 0", color: "var(--color-content-muted)" }}>{t("industry.subtitle")}</p>
    </header>
    <Alert variant="info" title={t("industry.existingSelection")}>
      {definitions.data.map((profile) => `${profileActivityName(profile.id)}: ${selectionStatus(profile.id)}`).join("، ")}
    </Alert>
    <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(16rem, 1fr))", gap: "1rem" }}>
      {definitions.data.length > 1 && definitions.data.map((item) => <article key={item.id} style={cardStyle}>
        <h3 style={{ margin: 0, color: "var(--color-content-primary)" }}>{t(profileCopy[item.id as keyof typeof profileCopy].name)}</h3>
        <p style={{ margin: 0, color: "var(--color-content-secondary)" }}>{t(profileCopy[item.id as keyof typeof profileCopy].description)}</p>
        <Button variant="secondary" onPress={() => { setSelectedProfile(item.id); }}>{t("industry.preview")}</Button>
      </article>)}
    </div>
    {preview.isLoading && <div style={{ display: "grid", placeItems: "center", minHeight: "6rem" }}><Spinner size="small" /></div>}
    {preview.data && <div aria-live="polite" style={{ ...cardStyle, gap: ".75rem" }}>
      <h3 style={{ margin: 0 }}>{t(profileActivityLabel[preview.data.profileId as keyof typeof profileActivityLabel])}</h3>
      <Alert variant={preview.data.canConfirm ? "success" : "warning"} title={preview.data.canConfirm ? t("industry.previewAllowed") : t("industry.previewBlocked")}>
        {preview.data.blockers.map((code) => <div key={code}>{t(`industry.blockers.${code}`, { defaultValue: t("industry.blockers.unknown") })}</div>)}
      </Alert>
      {preview.data.moduleStates.some((state) => state.status !== "Active") && <div><strong>{t("industry.restrictedCapabilities")}: </strong>{preview.data.moduleStates.filter((state) => state.status !== "Active").map((state) => `${capabilityLabel(state.moduleId)} (${t(`industry.lifecycle.${state.status}`, { defaultValue: t("industry.lifecycle.unknown") })})`).join("، ")}</div>}
      <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("industry.previewNoChanges")}</p>
      {preview.data.canConfirm && canConfigure && !hasSelection && <Button onPress={() => { setDialogOpen(true); setSaveError(false); }}>{t("industry.configure")}</Button>}
      {preview.data.canConfirm && canRemove && hasSelection && <Button variant="secondary" onPress={() => { setRemoveDialogOpen(true); setSaveError(false); }}>{t("industry.removeSelection")}</Button>}
    </div>}
    {preview.isError && <Alert variant="danger" title={t("industry.title")}>{t("industry.previewError")}</Alert>}
    {selectedDefinition && preview.data && <Dialog isOpen={dialogOpen} onOpenChange={setDialogOpen} title={t(profileActivityLabel[selectedDefinition.id as keyof typeof profileActivityLabel])} description={t("industry.confirmDescription")} size="medium">
      <form onSubmit={(event) => void handleApply(event)} style={{ display: "grid", gap: "1rem" }}>
        {saveError && <Alert variant="danger">{t("industry.saveError")}</Alert>}
        {selectedDefinition.id === "construction" && <Select label={t("industry.project")} selectedKey={projectId} onSelectionChange={(key) => setProjectId(key === null ? null : String(key))} isDisabled={saving || projects.isLoading} options={(projects.data?.items ?? []).map((project: ProjectListItem) => ({ id: project.id, label: `${project.projectNumber} — ${project.name}` }))} />}
        {selectedDefinition.id === "construction" && projects.isError && <Alert variant="danger">{t("industry.projectsLoadError")}</Alert>}
        {selectedDefinition.id === "construction" && projects.data?.items.length === 0 && <Alert variant="info">{t("industry.noProjects")}</Alert>}
        <TextField label={t("industry.code")} inputDir="ltr" value={code} onChange={setCode} isRequired isDisabled={saving} maxLength={40} />
        <TextField label={t("industry.name")} value={name} onChange={setName} isRequired isDisabled={saving} maxLength={160} />
        <div style={{ display: "flex", justifyContent: "flex-end", gap: ".75rem" }}>
          <Button variant="secondary" type="button" onPress={() => setDialogOpen(false)}>{t("industry.cancel")}</Button>
          <Button type="submit" isDisabled={!canSubmit} isLoading={saving}>{t("industry.confirm")}</Button>
        </div>
      </form>
    </Dialog>}
    {selectedDefinition && <Dialog isOpen={removeDialogOpen} onOpenChange={setRemoveDialogOpen} title={t("industry.removeTitle")} description={t("industry.removeDescription")} size="small">
      <div style={{ display: "grid", gap: "1rem" }}>
        {saveError && <Alert variant="danger">{t("industry.saveError")}</Alert>}
        <div style={{ display: "flex", justifyContent: "flex-end", gap: ".75rem" }}>
          <Button variant="secondary" onPress={() => setRemoveDialogOpen(false)}>{t("industry.cancel")}</Button>
          <Button variant="danger" isDisabled={saving} isLoading={saving} onPress={() => void handleRemove()}>{t("industry.removeConfirm")}</Button>
        </div>
      </div>
    </Dialog>}
  </section>;

  function capabilityLabel(id: string): string { return t(`industry.capabilities.${id}`, { defaultValue: t("industry.otherCapability") }); }
  function profileActivityName(id: string): string { return id === "construction" ? t("industry.activities.construction") : t("industry.activities.real-estate-development"); }
  function selectionStatus(id: string): string {
    const state = selections.data?.find((item) => item.profileId === id)?.state;
    if (state === "Ready") return t("industry.setupState.ready");
    if (state === "Applying" || state === "AwaitingOwnerGoLive") return t("industry.setupState.inProgress");
    if (state === "NeedsAttention") return t("industry.setupState.needsAttention");
    if (state === "Selected") return t("industry.setupState.selected");
    return t("industry.setupState.notConfigured");
  }
}

const cardStyle: React.CSSProperties = { display: "grid", gap: ".65rem", padding: "1rem", background: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-lg)", boxShadow: "0 1px 2px rgba(15,23,42,.06), 0 8px 20px rgba(15,23,42,.04)" };
const profileCopy = { construction: { name: "industry.construction.name", description: "industry.construction.description" }, "real-estate-development": { name: "industry.realEstate.name", description: "industry.realEstate.description" } } as const;
const profileActivityLabel = { construction: "industry.activities.construction", "real-estate-development": "industry.activities.real-estate-development" } as const;
