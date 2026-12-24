import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  ConfirmDialog,
  Dialog,
  EmptyState,
  ErrorState,
  FilterBar,
  LoadingState,
  Pagination,
  SearchField,
  Select,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  TextField
} from "../../../components/primitives/index.ts";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import { DateTimeDisplay, MoneyDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneModuleCatalog,
  useControlPlanePlans,
  useControlPlanePlanVersion,
  usePublishPlanMutation,
  useSavePlanMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  controlPlaneApi,
  getControlPlaneErrorMessageKey,
  type ControlPlaneGrant,
  type ControlPlanePeriodUnit,
  type ControlPlanePlan,
  type ControlPlanePlanVisibility,
  type ModuleRegistryItem
} from "../services/control-plane-api.ts";

interface PlanFormState {
  readonly code: string;
  readonly name: string;
  readonly nameAr: string;
  readonly descriptionEn: string;
  readonly descriptionAr: string;
  readonly visibility: ControlPlanePlanVisibility;
  readonly displayOrder: string;
  readonly active: boolean;
  readonly price: string;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit;
  readonly periodCount: string;
  readonly selectedModules: readonly string[];
  readonly featuresText: string;
  readonly usersLimit: string;
}

const DEFAULT_FORM: PlanFormState = {
  code: "",
  name: "",
  nameAr: "",
  descriptionEn: "",
  descriptionAr: "",
  visibility: "Public",
  displayOrder: "10",
  active: true,
  price: "1500",
  currencyCode: "EGP",
  periodUnit: "Month",
  periodCount: "1",
  selectedModules: [],
  featuresText: "",
  usersLimit: "10"
};

function resolveRequiredModules(
  moduleId: string,
  catalogMap: ReadonlyMap<string, ModuleRegistryItem>,
  visited = new Set<string>()
): readonly string[] {
  if (visited.has(moduleId)) return [];
  visited.add(moduleId);
  const item = catalogMap.get(moduleId);
  if (!item) return [moduleId];
  const deps: string[] = [];
  for (const dep of item.dependencies.hard) {
    const depItem = catalogMap.get(dep);
    if (depItem && depItem.purchasable && depItem.scope === "tenant") {
      deps.push(...resolveRequiredModules(dep, catalogMap, visited));
    }
  }
  deps.push(moduleId);
  return Array.from(new Set(deps));
}

export function AdminPlansPage(): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canManage = hasPermission("control_plane.plan.manage");
  const canPublish = hasPermission("control_plane.plan.publish");

  const [searchInput, setSearchInput] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [visibilityFilter, setVisibilityFilter] = useState("");
  const [activeFilter, setActiveFilter] = useState("");
  const [publishedFilter, setPublishedFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const plansQuery = useControlPlanePlans(
    operatorId,
    permissionFingerprint,
    {
      search: appliedSearch || undefined,
      visibility: visibilityFilter || undefined,
      active: activeFilter === "" ? undefined : activeFilter === "active",
      publishedOnly: publishedFilter === "published" ? true : undefined,
      page,
      pageSize
    },
    true
  );
  const moduleCatalogQuery = useControlPlaneModuleCatalog(operatorId, permissionFingerprint, canManage);
  const savePlanMutation = useSavePlanMutation(operatorId, permissionFingerprint);
  const publishPlanMutation = usePublishPlanMutation(operatorId, permissionFingerprint);

  const [editorOpen, setEditorOpen] = useState(false);
  const [editingPlan, setEditingPlan] = useState<ControlPlanePlan | null>(null);
  const [form, setForm] = useState<PlanFormState>(DEFAULT_FORM);
  const [formError, setFormError] = useState<string | null>(null);
  const [feedbackBanner, setFeedbackBanner] = useState<string | null>(null);

  const [publishTarget, setPublishTarget] = useState<ControlPlanePlan | null>(null);
  const [versionViewer, setVersionViewer] = useState<{ readonly plan: ControlPlanePlan; readonly version: number } | null>(null);

  const purchasableModules = useMemo(() => {
    return (moduleCatalogQuery.data ?? []).filter(
      (item) => item.purchasable && item.scope === "tenant"
    );
  }, [moduleCatalogQuery.data]);

  const catalogMap = useMemo(() => {
    const map = new Map<string, ModuleRegistryItem>();
    for (const item of purchasableModules) {
      map.set(item.id, item);
    }
    return map;
  }, [purchasableModules]);

  const plans = plansQuery.data ?? [];

  const versionQuery = useControlPlanePlanVersion(
    operatorId,
    permissionFingerprint,
    versionViewer?.plan.id,
    versionViewer?.version,
    Boolean(versionViewer)
  );

  const openCreateModal = () => {
    setEditingPlan(null);
    setForm({
      ...DEFAULT_FORM,
      selectedModules: purchasableModules[0]
        ? resolveRequiredModules(purchasableModules[0].id, catalogMap)
        : []
    });
    setFormError(null);
    setEditorOpen(true);
  };

  const openEditModal = async (plan: ControlPlanePlan) => {
    setEditingPlan(plan);
    setFormError(null);
    let grants: readonly ControlPlaneGrant[] = plan.grants ?? [];
    if (grants.length === 0) {
      try {
        const detailedPlan = await controlPlaneApi.getPlan(plan.id);
        grants = detailedPlan.grants ?? [];
      } catch {
        grants = [];
      }
    }
    if (grants.length === 0 && plan.publishedVersion && plan.publishedVersion >= 1) {
      try {
        const versionDetail = await controlPlaneApi.getPlanVersion(plan.id, plan.publishedVersion);
        grants = versionDetail.grants;
      } catch {
        grants = [];
      }
    }
    const modules = grants.filter((g) => g.type === "Module").map((g) => g.key);
    const features = grants.filter((g) => g.type === "Feature").map((g) => g.key);
    const usersGrant = grants.find((g) => g.type === "Limit" && g.key === "users");
    setForm({
      code: plan.code,
      name: plan.name,
      nameAr: plan.nameAr ?? "",
      descriptionEn: plan.descriptionEn ?? "",
      descriptionAr: plan.descriptionAr ?? "",
      visibility: (plan.visibility === "Private" ? "Private" : "Public"),
      displayOrder: String(plan.displayOrder ?? 0),
      active: plan.active,
      price: String(plan.price ?? 0),
      currencyCode: plan.currencyCode ?? "EGP",
      periodUnit:
        plan.periodUnit === "Day" || plan.periodUnit === "Year" ? plan.periodUnit : "Month",
      periodCount: String(plan.periodCount ?? 1),
      selectedModules: modules,
      featuresText: features.join(", "),
      usersLimit: usersGrant?.limit !== null && usersGrant?.limit !== undefined ? String(usersGrant.limit) : ""
    });
    setEditorOpen(true);
  };

  const toggleModule = (moduleId: string, checked: boolean) => {
    if (checked) {
      const required = resolveRequiredModules(moduleId, catalogMap);
      setForm((prev) => ({
        ...prev,
        selectedModules: Array.from(new Set([...prev.selectedModules, ...required]))
      }));
    } else {
      setForm((prev) => ({
        ...prev,
        selectedModules: prev.selectedModules.filter((id) => id !== moduleId)
      }));
    }
  };

  const handleSavePlan = async (event: React.FormEvent) => {
    event.preventDefault();
    setFormError(null);
    const grants: ControlPlaneGrant[] = [];
    for (const moduleId of form.selectedModules) {
      grants.push({ type: "Module", key: moduleId, limit: null });
    }
    const features = form.featuresText
      .split(",")
      .map((s) => s.trim())
      .filter((s) => s.length > 0);
    for (const feature of Array.from(new Set(features))) {
      grants.push({ type: "Feature", key: feature, limit: null });
    }
    if (form.usersLimit.trim() !== "") {
      const limitVal = Number(form.usersLimit);
      if (!Number.isInteger(limitVal) || limitVal < 0) {
        setFormError(t("controlPlane:errors.limitNotSupported"));
        return;
      }
      grants.push({ type: "Limit", key: "users", limit: limitVal });
    }

    if (grants.length === 0) {
      setFormError(t("controlPlane:plans.form.requiredModuleError"));
      return;
    }

    try {
      await savePlanMutation.mutateAsync({
        planId: editingPlan?.id,
        request: {
          code: form.code.trim(),
          name: form.name.trim(),
          nameAr: form.nameAr.trim() || null,
          descriptionEn: form.descriptionEn.trim() || null,
          descriptionAr: form.descriptionAr.trim() || null,
          visibility: form.visibility,
          displayOrder: Math.max(0, Number(form.displayOrder) || 0),
          active: form.active,
          price: Number(form.price) || 0,
          currencyCode: form.currencyCode.trim().toUpperCase(),
          periodUnit: form.periodUnit,
          periodCount: Math.max(1, Number(form.periodCount) || 1),
          grants,
          expectedVersion: editingPlan ? editingPlan.version : 0
        }
      });

      setEditorOpen(false);
      setFeedbackBanner(t("controlPlane:plans.savedDraftNotice"));
    } catch (err) {
      setFormError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handlePublishConfirm = async () => {
    if (!publishTarget) return;
    try {
      await publishPlanMutation.mutateAsync({
        planId: publishTarget.id,
        expectedVersion: publishTarget.version
      });
      setPublishTarget(null);
      setFeedbackBanner(t("controlPlane:plans.publishedNotice"));
    } catch (err) {
      setFormError(t(getControlPlaneErrorMessageKey(err)));
      setPublishTarget(null);
    }
  };

  return (
    <div data-testid="admin-plans-page">
      <ListPage
        title={t("controlPlane:plans.title")}
        subtitle={t("controlPlane:plans.subtitle")}
        primaryAction={
          canManage
            ? {
                label: t("controlPlane:plans.newPlan"),
                onClick: openCreateModal,
                variant: "primary"
              }
            : undefined
        }
      >
        {feedbackBanner ? (
          <Alert variant="success" title={t("controlPlane:plans.title")}>
            {feedbackBanner}
          </Alert>
        ) : null}

        {formError && !editorOpen ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {formError}
          </Alert>
        ) : null}

        <FilterBar
          activeFilterCount={
            (appliedSearch ? 1 : 0) +
            (visibilityFilter ? 1 : 0) +
            (activeFilter ? 1 : 0) +
            (publishedFilter ? 1 : 0)
          }
          onApplyFilters={() => {
            setAppliedSearch(searchInput.trim());
            setPage(1);
          }}
          onResetFilters={() => {
            setSearchInput("");
            setAppliedSearch("");
            setVisibilityFilter("");
            setActiveFilter("");
            setPublishedFilter("");
            setPage(1);
          }}
          isPending={plansQuery.isFetching}
          searchInput={
            <SearchField
              value={searchInput}
              onChange={(val) => setSearchInput(val)}
              onSearch={(val) => {
                setAppliedSearch(val.trim());
                setPage(1);
              }}
              placeholder={t("controlPlane:plans.searchPlaceholder")}
              ariaLabel={t("controlPlane:plans.searchPlaceholder")}
            />
          }
        >
          <Select
            label={t("controlPlane:plans.columns.visibility")}
            value={visibilityFilter}
            onChange={(val) => {
              setVisibilityFilter(String(val ?? ""));
              setPage(1);
            }}
            options={[
              { id: "", label: t("controlPlane:plans.filters.all") },
              { id: "Public", label: t("controlPlane:plans.visibility.Public") },
              { id: "Private", label: t("controlPlane:plans.visibility.Private") }
            ]}
          />
          <Select
            label={t("controlPlane:plans.filters.availability")}
            value={activeFilter}
            onChange={(val) => {
              setActiveFilter(String(val ?? ""));
              setPage(1);
            }}
            options={[
              { id: "", label: t("controlPlane:plans.filters.all") },
              { id: "active", label: t("controlPlane:plans.filters.activeOnly") },
              { id: "inactive", label: t("controlPlane:plans.filters.inactiveOnly") }
            ]}
          />
          <Select
            label={t("controlPlane:plans.columns.publishedVersion")}
            value={publishedFilter}
            onChange={(val) => {
              setPublishedFilter(String(val ?? ""));
              setPage(1);
            }}
            options={[
              { id: "", label: t("controlPlane:plans.filters.all") },
              { id: "published", label: t("controlPlane:plans.filters.publishedOnly") }
            ]}
          />
        </FilterBar>

        <Surface>
          {plansQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : plansQuery.isError ? (
            <ErrorState
              title={t("controlPlane:plans.title")}
              message={t("controlPlane:plans.loadError")}
              onRetry={() => void plansQuery.refetch()}
            />
          ) : plans.length === 0 ? (
            <EmptyState
              title={t("controlPlane:plans.emptyTitle")}
              description={t("controlPlane:plans.emptyDescription")}
            />
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:plans.columns.code")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.name")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.visibility")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.price")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.period")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.publishedVersion")}</TableHead>
                    <TableHead>{t("controlPlane:plans.columns.actions")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {plans.map((plan) => {
                    const displayName =
                      i18n.language === "ar" ? plan.nameAr || plan.name : plan.name;
                    return (
                      <TableRow key={plan.id}>
                        <TableCell>
                          <BidiText>{plan.code}</BidiText>
                        </TableCell>
                        <TableCell>
                          <div style={{ display: "flex", flexDirection: "column", gap: "0.2rem" }}>
                            <span style={{ fontWeight: 600 }}>{displayName}</span>
                            <div style={{ display: "flex", gap: "0.35rem", flexWrap: "wrap" }}>
                              {!plan.active ? (
                                <StatusBadge label={t("controlPlane:plans.inactiveBadge")} intent="neutral" />
                              ) : null}
                              {!plan.publishedVersion ? (
                                <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                                  {t("controlPlane:plans.unpublishedDraftNotice")}
                                </span>
                              ) : null}
                            </div>
                          </div>
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:plans.visibility.${plan.visibility}`, {
                              defaultValue: plan.visibility
                            })}
                            intent={plan.visibility === "Public" ? "success" : "neutral"}
                          />
                        </TableCell>
                        <TableCell>
                          {plan.price !== null && plan.price !== undefined && plan.currencyCode ? (
                            <MoneyDisplay
                              value={{
                                amount: String(plan.price),
                                currency: plan.currencyCode
                              }}
                              displayCurrencyCode
                            />
                          ) : (
                            "—"
                          )}
                        </TableCell>
                        <TableCell>
                          {plan.periodCount && plan.periodUnit
                            ? `${plan.periodCount} ${t(`controlPlane:plans.periodUnit.${plan.periodUnit}`, { defaultValue: plan.periodUnit })}`
                            : "—"}
                        </TableCell>
                        <TableCell>
                          {plan.publishedVersion ? (
                            <StatusBadge
                              label={t("controlPlane:plans.versionBadge", { version: plan.publishedVersion })}
                              intent="info"
                            />
                          ) : (
                            <StatusBadge label={t("controlPlane:plans.draftBadge")} intent="warning" />
                          )}
                        </TableCell>
                        <TableCell>
                          <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                            {plan.publishedVersion ? (
                              <Button
                                variant="secondary"
                                size="compact"
                                onClick={() =>
                                  setVersionViewer({ plan, version: plan.publishedVersion! })
                                }
                              >
                                {t("controlPlane:plans.viewVersion")}
                              </Button>
                            ) : null}
                            {canManage ? (
                              <Button
                                variant="secondary"
                                size="compact"
                                onClick={() => void openEditModal(plan)}
                              >
                                {t("controlPlane:plans.editPlan")}
                              </Button>
                            ) : null}
                            {canPublish ? (
                              <Button
                                variant="primary"
                                size="compact"
                                data-testid={`publish-plan-btn-${plan.code}`}
                                onClick={() => setPublishTarget(plan)}
                              >
                                {t("controlPlane:plans.publishPlan")}
                              </Button>
                            ) : null}
                          </div>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
              <div style={{ marginTop: "1rem" }}>
                <Pagination
                  page={page}
                  pageSize={pageSize}
                  totalItems={(page - 1) * pageSize + plans.length + (plans.length === pageSize ? 1 : 0)}
                  onPageChange={setPage}
                  onPageSizeChange={(nextSize) => {
                    setPageSize(nextSize);
                    setPage(1);
                  }}
                />
              </div>
            </div>
          )}
        </Surface>
      </ListPage>

      <Dialog
        isOpen={editorOpen}
        onOpenChange={setEditorOpen}
        title={editingPlan ? t("controlPlane:plans.editPlan") : t("controlPlane:plans.newPlan")}
        size="large"
      >
        <form onSubmit={(e) => void handleSavePlan(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          {formError ? (
            <Alert variant="danger" title={t("common:states.error")}>
              {formError}
            </Alert>
          ) : null}

          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.75rem" }}>
            <TextField
              id="cp-plan-code"
              label={t("controlPlane:plans.form.code")}
              value={form.code}
              onChange={(val) => setForm((p) => ({ ...p, code: val }))}
              isRequired
            />
            <Select
              label={t("controlPlane:plans.form.visibility")}
              selectedKey={form.visibility}
              onSelectionChange={(key) =>
                setForm((p) => ({
                  ...p,
                  visibility: key === "Private" ? "Private" : "Public"
                }))
              }
              options={[
                { id: "Public", label: t("controlPlane:plans.visibility.Public") },
                { id: "Private", label: t("controlPlane:plans.visibility.Private") }
              ]}
            />
            <TextField
              id="cp-plan-name-en"
              label={t("controlPlane:plans.form.nameEn")}
              value={form.name}
              onChange={(val) => setForm((p) => ({ ...p, name: val }))}
              isRequired
            />
            <TextField
              id="cp-plan-name-ar"
              label={t("controlPlane:plans.form.nameAr")}
              value={form.nameAr}
              onChange={(val) => setForm((p) => ({ ...p, nameAr: val }))}
            />
            <TextField
              id="cp-plan-desc-en"
              label={t("controlPlane:plans.form.descriptionEn")}
              value={form.descriptionEn}
              onChange={(val) => setForm((p) => ({ ...p, descriptionEn: val }))}
            />
            <TextField
              id="cp-plan-desc-ar"
              label={t("controlPlane:plans.form.descriptionAr")}
              value={form.descriptionAr}
              onChange={(val) => setForm((p) => ({ ...p, descriptionAr: val }))}
            />
            <TextField
              id="cp-plan-price"
              label={t("controlPlane:plans.form.price")}
              value={form.price}
              onChange={(val) => setForm((p) => ({ ...p, price: val }))}
              inputMode="decimal"
              isRequired
            />
            <TextField
              id="cp-plan-currency"
              label={t("controlPlane:plans.form.currencyCode")}
              value={form.currencyCode}
              onChange={(val) => setForm((p) => ({ ...p, currencyCode: val.toUpperCase() }))}
              isRequired
            />
            <Select
              label={t("controlPlane:plans.form.periodUnit")}
              selectedKey={form.periodUnit}
              onSelectionChange={(key) =>
                setForm((p) => ({
                  ...p,
                  periodUnit: key === "Day" || key === "Year" ? key : "Month"
                }))
              }
              options={[
                { id: "Day", label: t("controlPlane:plans.periodUnit.Day") },
                { id: "Month", label: t("controlPlane:plans.periodUnit.Month") },
                { id: "Year", label: t("controlPlane:plans.periodUnit.Year") }
              ]}
            />
            <TextField
              id="cp-plan-period-count"
              label={t("controlPlane:plans.form.periodCount")}
              value={form.periodCount}
              onChange={(val) => setForm((p) => ({ ...p, periodCount: val }))}
              inputMode="numeric"
              isRequired
            />
            <TextField
              id="cp-plan-order"
              label={t("controlPlane:plans.form.displayOrder")}
              value={form.displayOrder}
              onChange={(val) => setForm((p) => ({ ...p, displayOrder: val }))}
              inputMode="numeric"
            />
            <TextField
              id="cp-plan-users-limit"
              label={t("controlPlane:plans.form.usersLimitLabel")}
              value={form.usersLimit}
              onChange={(val) => setForm((p) => ({ ...p, usersLimit: val }))}
              inputMode="numeric"
            />
          </div>

          <TextField
            id="cp-plan-features"
            label={t("controlPlane:plans.form.featuresLabel")}
            value={form.featuresText}
            onChange={(val) => setForm((p) => ({ ...p, featuresText: val }))}
          />

          <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
            <span style={{ fontWeight: 600, fontSize: "0.875rem" }}>
              {t("controlPlane:plans.form.modulesLabel")}
            </span>
            <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
              {t("controlPlane:plans.form.modulesHint")}
            </span>
            {moduleCatalogQuery.isLoading ? (
              <LoadingState message={t("common:states.loading")} />
            ) : (
              <div
                style={{
                  display: "grid",
                  gridTemplateColumns: "repeat(auto-fill, minmax(180px, 1fr))",
                  gap: "0.5rem",
                  padding: "0.75rem",
                  border: "1px solid var(--color-border-default, #cbd5e1)",
                  borderRadius: "var(--radius-md, 0.5rem)",
                  backgroundColor: "var(--color-surface-subtle, #f8fafc)"
                }}
              >
                {purchasableModules.map((mod) => {
                  const checked = form.selectedModules.includes(mod.id);
                  return (
                    <label
                      key={mod.id}
                      style={{
                        display: "flex",
                        alignItems: "center",
                        gap: "0.5rem",
                        fontSize: "0.8125rem",
                        cursor: "pointer"
                      }}
                    >
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={(e) => toggleModule(mod.id, e.target.checked)}
                      />
                      <BidiText>{mod.id}</BidiText>
                    </label>
                  );
                })}
              </div>
            )}
          </div>

          <label style={{ display: "flex", alignItems: "center", gap: "0.5rem", fontSize: "0.875rem" }}>
            <input
              type="checkbox"
              checked={form.active}
              onChange={(e) => setForm((p) => ({ ...p, active: e.target.checked }))}
            />
            {t("controlPlane:plans.form.active")}
          </label>

          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setEditorOpen(false)}>
              {t("common:actions.cancel")}
            </Button>
            <Button
              type="submit"
              variant="primary"
              isLoading={savePlanMutation.isPending}
              data-testid="submit-plan-btn"
            >
              {editingPlan
                ? t("controlPlane:plans.form.submitSave")
                : t("controlPlane:plans.form.submitCreate")}
            </Button>
          </div>
        </form>
      </Dialog>

      <ConfirmDialog
        isOpen={Boolean(publishTarget)}
        onOpenChange={(open) => {
          if (!open) setPublishTarget(null);
        }}
        title={t("controlPlane:plans.publishConfirm.title")}
        description={t("controlPlane:plans.publishConfirm.body")}
        confirmLabel={t("controlPlane:plans.publishConfirm.confirm")}
        isPending={publishPlanMutation.isPending}
        onConfirm={() => void handlePublishConfirm()}
      />

      <Dialog
        isOpen={Boolean(versionViewer)}
        onOpenChange={(open) => {
          if (!open) setVersionViewer(null);
        }}
        title={t("controlPlane:plans.versionModal.title", {
          version: versionViewer?.version ?? 1
        })}
        size="medium"
      >
        {versionViewer ? (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            {versionViewer.plan.publishedVersion && versionViewer.plan.publishedVersion > 1 ? (
              <Select
                label={t("controlPlane:plans.columns.publishedVersion")}
                selectedKey={String(versionViewer.version)}
                onSelectionChange={(key) =>
                  setVersionViewer((prev) =>
                    prev ? { ...prev, version: Number(key) || prev.version } : null
                  )
                }
                options={Array.from(
                  { length: versionViewer.plan.publishedVersion },
                  (_, idx) => ({
                    id: String(idx + 1),
                    label: t("controlPlane:plans.versionBadge", { version: idx + 1 })
                  })
                )}
              />
            ) : null}

            <Alert variant="info" title={t("controlPlane:plans.versionModal.title", { version: versionViewer.version })}>
              {t("controlPlane:plans.versionModal.immutableNote")}
            </Alert>

            {versionQuery.isLoading ? (
              <LoadingState message={t("common:states.loading")} />
            ) : versionQuery.isError || !versionQuery.data ? (
              <ErrorState
                title={t("controlPlane:plans.viewVersion")}
                message={t("controlPlane:plans.loadError")}
                onRetry={() => void versionQuery.refetch()}
              />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: "0.5rem" }}>
                  <strong>{i18n.language === "ar" ? versionQuery.data.nameAr || versionQuery.data.name : versionQuery.data.name}</strong>
                  <MoneyDisplay
                    value={{
                      amount: String(versionQuery.data.price),
                      currency: versionQuery.data.currencyCode
                    }}
                    displayCurrencyCode
                  />
                </div>
                <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:plans.versionModal.createdAt")}:{" "}
                  <DateTimeDisplay value={versionQuery.data.createdAt} />
                </div>
                <div style={{ fontWeight: 600, fontSize: "0.875rem" }}>
                  {t("controlPlane:plans.versionModal.grantsTitle")}
                </div>
                <div style={{ display: "flex", flexWrap: "wrap", gap: "0.4rem" }}>
                  {versionQuery.data.grants.map((grant) => {
                    const typeText = t(`controlPlane:plans.versionModal.grantType.${grant.type}`, {
                      defaultValue: grant.type
                    });
                    const limitText =
                      grant.limit !== null && grant.limit !== undefined ? ` (${grant.limit})` : "";
                    return (
                      <StatusBadge
                        key={`${grant.type}:${grant.key}`}
                        label={`${typeText}: ${grant.key}${limitText}`}
                        intent="info"
                      />
                    );
                  })}
                </div>
              </div>
            )}
          </div>
        ) : null}
      </Dialog>
    </div>
  );
}
