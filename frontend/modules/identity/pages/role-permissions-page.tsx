import { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useOutletContext } from "react-router-dom";
import type { TFunction } from "i18next";
import { SettingsPage } from "../../../components/pages/settings-page.tsx";
import { FormSection } from "../../../components/forms/form-section.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { Checkbox, CheckboxGroup } from "../../../components/primitives/checkbox.tsx";
import { Select, SelectItem } from "../../../components/primitives/select.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { verifyMfaStepUp } from "../../../core/api/auth-service.ts";
import { usePermissionCatalog, useReplaceRolePermissions, useRolesList } from "../hooks/identity-queries.ts";
import { ApiError } from "../../../core/api/http-client.ts";
import type { RoleSummary } from "../types.ts";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";

export function RolePermissionsPage(): React.JSX.Element {
  const { t } = useTranslation("identity");
  const { tenantId } = useOutletContext<WorkspaceOutletContext>();
  const context = useMemo(() => ({ tenantId }), [tenantId]);
  const rolesQuery = useRolesList(context);
  const catalogQuery = usePermissionCatalog(context);
  const mutation = useReplaceRolePermissions(context);
  const roles = rolesQuery.data ?? [];
  const catalog = catalogQuery.data ?? [];
  const [roleId, setRoleId] = useState("");
  const [selected, setSelected] = useState<string[]>([]);
  const [errorKey, setErrorKey] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [mfaOpen, setMfaOpen] = useState(false);
  const [mfaCode, setMfaCode] = useState("");
  const role = roles.find((item) => item.id === roleId);
  const roleProtected = Boolean(role && (role.isSystemTemplate || role.code === "admin" || role.code === "administrator"));

  useEffect(() => {
    if (!roleId && roles.length) setRoleId(roles[0]?.id ?? "");
  }, [roleId, roles]);
  useEffect(() => {
    if (role) setSelected([...role.permissions]);
  }, [role?.id, role?.version]);

  const grouped = useMemo(() => catalog.reduce<Record<string, Record<string, string[]>>>((groups, item) => {
    const resource = permissionResource(item.code);
    ((groups[item.module] ??= {})[resource] ??= []).push(item.code);
    return groups;
  }, {}), [catalog]);
  const changed = Boolean(role && [...selected].sort().join("\n") !== [...role.permissions].sort().join("\n"));

  const save = async () => {
    if (!role || roleProtected || !tenantId || !changed) return;
    setErrorKey(null);
    setSaved(false);
    try {
      await mutation.mutateAsync({ roleId: role.id, expectedVersion: role.version, permissionCodes: selected });
      setSaved(true);
    } catch (error) {
      const code = error instanceof ApiError ? error.problemDetails?.code : undefined;
      setErrorKey(code === "platform.role_stale" ? "roleAdmin.stale" : null);
      if (code === "auth.mfa_step_up_required") setMfaOpen(true);
      else if (code !== "platform.role_stale") setErrorKey("roleAdmin.saveFailed");
      if (code === "platform.role_stale") await rolesQuery.refetch();
    }
  };

  if (rolesQuery.isLoading || catalogQuery.isLoading) return <SettingsPage title={t("roleAdmin.title")}><LoadingState message={t("roleAdmin.loading")} /></SettingsPage>;
  if (rolesQuery.error || catalogQuery.error) return <SettingsPage title={t("roleAdmin.title")}><ErrorState title={t("roleAdmin.loadFailed")} onRetry={() => { void rolesQuery.refetch(); void catalogQuery.refetch(); }} /></SettingsPage>;

  return (
    <SettingsPage title={t("roleAdmin.title")} subtitle={t("roleAdmin.subtitle")}>
      {errorKey && <Alert variant="danger">{t(errorKey, { defaultValue: t("roleAdmin.saveFailed") })}</Alert>}
      {saved && <Alert variant="success">{t("roleAdmin.saved")}</Alert>}
      <FormSection title={t("roleAdmin.chooseRole")} description={t("roleAdmin.scopeNotice")}>
        <Select label={t("roleAdmin.roleLabel")} selectedKey={roleId} onSelectionChange={(key) => { setRoleId(String(key)); setSaved(false); setErrorKey(null); }}>
          {roles.map((item: RoleSummary) => <SelectItem key={item.id} id={item.id} textValue={item.name}>{item.name}</SelectItem>)}
        </Select>
      </FormSection>
      {role && (
        <FormSection title={role.name} description={roleProtected ? t("roleAdmin.protected") : t("roleAdmin.permissionHelp")}>
          <CheckboxGroup
            aria-label={t("roleAdmin.permissions")}
            value={selected}
            isDisabled={roleProtected}
            onChange={(keys) => { setSelected([...keys].map(String)); setSaved(false); }}
          >
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit,minmax(min(100%,340px),1fr))", gap: "1rem" }}>
              {Object.entries(grouped).sort(([a], [b]) => a.localeCompare(b)).map(([module, resources]) => (
                <section key={module} aria-label={t("roleAdmin.modulePermissions", { module: moduleLabel(module, t) })} style={{ minWidth: 0, padding: "1rem", background: "#ffffff", border: "1px solid #cbd5e1", borderRadius: "0.5rem", boxShadow: "0 1px 2px rgba(16,42,67,.08), 0 4px 12px rgba(16,42,67,.06)" }}>
                  <h2 style={{ margin: "0 0 .75rem", fontSize: "1rem" }}>{moduleLabel(module, t)}</h2>
                  <div style={{ display: "grid", gap: "1rem" }}>
                    {Object.entries(resources).sort(([a], [b]) => a.localeCompare(b)).map(([resource, codes]) => (
                      <section key={resource} data-testid={`role-resource-${module}-${resource.replaceAll(".", "-")}`} aria-label={t("roleAdminResources.group", { resource: resourceLabel(resource, t) })} style={{ display: "grid", gap: ".65rem", paddingBlockStart: ".75rem", borderTop: "1px solid #e2e8f0" }}>
                        <h3 style={{ margin: 0, fontSize: ".9rem", color: "#334e68" }}>{resourceLabel(resource, t)}</h3>
                        {codes.sort((a, b) => a.localeCompare(b)).map((code) => <Checkbox key={code} value={code} aria-label={permissionLabel(code, t)} label={permissionLabel(code, t)} />)}
                      </section>
                    ))}
                  </div>
                </section>
              ))}
            </div>
          </CheckboxGroup>
          {roleProtected && <Alert variant="info">{t("roleAdmin.systemTemplateNotice")}</Alert>}
          <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "1rem" }}>
            <Button onPress={() => void save()} isDisabled={!changed || roleProtected || mutation.isPending} isLoading={mutation.isPending}>{t("roleAdmin.save")}</Button>
          </div>
        </FormSection>
      )}
      <Dialog isOpen={mfaOpen} onOpenChange={setMfaOpen} title={t("roleAdmin.mfaTitle")} description={t("roleAdmin.mfaDescription")}>
        <div style={{ display: "grid", gap: "1rem" }}>
          <TextField label={t("roleAdmin.mfaCode")} value={mfaCode} onChange={setMfaCode} inputDir="ltr" maxLength={6} autoComplete="one-time-code" />
          <div style={{ display: "flex", justifyContent: "flex-end" }}>
            <Button isDisabled={!/^\d{6}$/.test(mfaCode) || mutation.isPending} isLoading={mutation.isPending} onPress={() => void (async () => {
              try { await verifyMfaStepUp(mfaCode); setMfaOpen(false); setMfaCode(""); setErrorKey(null); await save(); }
              catch { setErrorKey("roleAdmin.mfaFailed"); }
            })()}>{t("roleAdmin.verifyAndSave")}</Button>
          </div>
        </div>
      </Dialog>
    </SettingsPage>
  );
}

function moduleLabel(module: string, t: TFunction<"identity">): string {
  return t(`roleAdminResources.modules.${module}` as never, { defaultValue: t("roleAdmin.otherModule") });
}

function permissionResource(code: string): string {
  const parts = code.split(".");
  return parts.length > 2 ? parts.slice(1, -1).join(".") : "general";
}

function resourceLabel(resource: string, t: TFunction<"identity">): string {
  return resource.split(/[._-]/).filter(Boolean).map((part) =>
    t(`roleAdminResources.terms.${part}` as never, { defaultValue: part.replace(/[._-]/g, " ").replace(/([a-z])([A-Z])/g, "$1 $2").replace(/^./, (first) => first.toUpperCase()) })
  ).join(" / ");
}

function permissionLabel(code: string, t: TFunction<"identity">): string {
  const action = code.split(".").at(-1)?.toLowerCase() ?? "other";
  return t(`roleAdmin.actions.${action}` as never, { defaultValue: t("roleAdmin.actions.other") });
}
