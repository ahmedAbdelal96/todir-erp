import React, { useEffect, useMemo, useRef, useState } from "react";
import { Link, useOutletContext, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { Alert } from "../../../components/primitives/alert.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { Select, type SelectOption } from "../../../components/primitives/select.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { DateTimeDisplay } from "../../../components/fields/date-time-display.tsx";
import { LocalDateDisplay } from "../../../components/fields/local-date-display.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { QuantityDisplay } from "../../../components/fields/quantity-display.tsx";
import { getLocalDateInputValue } from "../../../components/formatting/date-formatter.ts";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { useOptionalCapabilities, useOptionalLegalEntityContext, useOptionalPermissions, useOptionalTenantContext, useOptionalUserContext } from "../../../core/runtime/runtime-provider.tsx";
import { inventoryApi } from "../services/inventory-api.ts";
import { ar } from "../i18n/ar.ts";
import {
  INVENTORY_METRIC_LABEL_KEYS,
  INVENTORY_RULE_ROUTE,
  INVENTORY_INTELLIGENCE_CODE,
  canOpenInventoryRuleRoute,
  inventoryIntelligenceApi,
  inventoryAnalysisRequestSignature,
  isExactInventoryAnalysisMatch,
  type InventoryAnalysisFilters,
  type InventoryAnalysisRecommendation,
  type InventoryAnalysisRun,
  type InventoryAnalysisRunRequest,
} from "../services/inventory-intelligence-api.ts";
import {
  inventoryIntelligenceKeys,
  useInventoryAnalysisEvidence,
  useInventoryAnalysisHistory,
  useLatestInventoryAnalysisRun,
  useInventoryAnalysisRecommendations,
  useInventoryAnalysisResult,
  useInventoryAnalysisStatus,
  useStartInventoryAnalysis
} from "../hooks/use-inventory-intelligence.ts";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, generateKey } from "../../../core/api/http-client.ts";

const ANALYSIS_PERMISSIONS = [
  "analysis.inventory-intelligence.history.read",
  "analysis.inventory-intelligence.run.create",
  "analysis.inventory-intelligence.result.read",
  "analysis.inventory-intelligence.recommendation.read",
  "analysis.inventory-intelligence.evidence.read",
  "analysis.inventory-intelligence.recommendation.review",
  "analysis.inventory-intelligence.value.read"
] as const;

function today(timeZone?: string): string {
  return getLocalDateInputValue(new Date(), timeZone);
}

function defaultFromDate(timeZone?: string): string {
  const [year, month, day] = today(timeZone).split("-").map(Number);
  const date = new Date(Date.UTC(year!, month! - 1, day! - 29));
  return date.toISOString().slice(0, 10);
}

function currentFilters(params: URLSearchParams, entityId: string, branchId: string | null, includeFinancialValues: boolean, timeZone?: string): InventoryAnalysisFilters {
  const businessToday = today(timeZone);
  return {
    legalEntityId: entityId,
    branchId,
    warehouseId: params.get("warehouseId") || null,
    asOfDate: businessToday,
    fromDate: params.get("from") || defaultFromDate(timeZone),
    toDate: params.get("to") || businessToday,
    expiryHorizonDays: Number(params.get("expiryDays") || 30),
    includeFinancialValues
  };
}

function updateParams(setParams: (next: URLSearchParams, options?: { replace?: boolean }) => void, patch: Record<string, string | null>) {
  const next = new URLSearchParams(window.location.search);
  for (const [key, value] of Object.entries(patch)) {
    if (value) next.set(key, value);
    else next.delete(key);
  }
  setParams(next, { replace: true });
}

function isPotentialMatch(run: InventoryAnalysisRun, filters: InventoryAnalysisFilters): boolean {
  return run.code === INVENTORY_INTELLIGENCE_CODE &&
    run.legalEntityId === filters.legalEntityId &&
    run.status === "Completed" &&
    run.branchId === filters.branchId &&
    (run.warehouseId ?? null) === filters.warehouseId &&
    run.fromDate === filters.fromDate &&
    run.toDate === filters.toDate;
}

function requestFor(filters: InventoryAnalysisFilters, includeFinancialValues: boolean): InventoryAnalysisRunRequest {
  return {
    legalEntityId: filters.legalEntityId,
    branchId: filters.branchId,
    asOfDate: filters.asOfDate,
    fromDate: filters.fromDate,
    toDate: filters.toDate,
    code: INVENTORY_INTELLIGENCE_CODE,
    warehouseId: filters.warehouseId,
    expiryHorizonDays: filters.expiryHorizonDays,
    pageSize: 100,
    includeFinancialValues
  };
}

function metricValue(metric: { code: string; amount: string | number; unitCode: string; currencyCode?: string | null; observedOn?: string | null }, canReadValue: boolean, locale: string, coverageDaysLabel: string): React.ReactNode {
  if (metric.code === "last-eligible-consumption") return metric.observedOn ? <LocalDateDisplay value={metric.observedOn} /> : "—";
  if (metric.code === "carrying-value" || metric.code === "carrying-value-by-product") {
    if (!canReadValue) return "—";
    if (!metric.currencyCode) return "—";
    return <MoneyDisplay value={{ amount: String(metric.amount), currency: metric.currencyCode }} />;
  }
  if (metric.code === "observed-value-share") return <>{new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(Number(metric.amount))}%</>;
  if (metric.code === "days-coverage") return <>{new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(Number(metric.amount))} {coverageDaysLabel}</>;
  return <QuantityDisplay value={{ value: String(metric.amount), unitOfMeasure: metric.unitCode }} />;
}

function recommendationDestination(ruleCode: string): string | undefined {
  return INVENTORY_RULE_ROUTE[ruleCode];
}

function sourceTranslationKey(source: string): string {
  const labels: Readonly<Record<string, string>> = {
    "purchasing.open-supply": "intelligence.sources.purchasing",
    "purchasing.open-order-line": "intelligence.sources.purchasing",
    "purchasing.scope-not-allocatable": "intelligence.sources.purchasingScope",
    "manufacturing.material-demand": "intelligence.sources.manufacturing",
    "quality.disposition-detail": "intelligence.sources.quality",
    "sales.confirmed-demand": "intelligence.sources.sales",
    "Purchasing open supply": "intelligence.sources.purchasing",
    "Manufacturing material demand": "intelligence.sources.manufacturing",
    "Quality disposition detail": "intelligence.sources.quality",
    "Sales confirmed demand": "intelligence.sources.sales"
  };
  return labels[source] ?? "intelligence.sources.other";
}

type InventoryWarningKey = `intelligence.warnings.${keyof typeof ar.intelligence.warnings & string}`;
type InventoryWarningMessage = { readonly key: InventoryWarningKey; readonly count?: number };

function inventoryWarningKey(warning: string): InventoryWarningMessage | null {
  const [code, rawCount] = warning.split(":", 2);
  const keys: Readonly<Record<string, InventoryWarningKey>> = {
    "analysis.inventory_current_stock_is_not_historical": "intelligence.warnings.currentSnapshot",
    "analysis.inventory_demand_warehouse_allocation_unproven": "intelligence.warnings.demandAllocationUnproven",
    "analysis.inventory_recommendations_bounded": "intelligence.warnings.recommendationsBounded",
    "analysis.sales_demand_undated_present": "intelligence.warnings.undatedDemand",
    "analysis.sales_demand_uom_snapshot_unavailable": "intelligence.warnings.salesUomUnproven",
    "analysis.manufacturing_demand_uom_snapshot_unavailable": "intelligence.warnings.manufacturingUomUnproven",
    "analysis.sales_demand_source_unavailable": "intelligence.warnings.salesUnavailable",
    "analysis.sales_demand_source_incomplete": "intelligence.warnings.salesIncomplete",
    "analysis.manufacturing_material_demand_source_unavailable": "intelligence.warnings.manufacturingUnavailable",
    "analysis.manufacturing_material_demand_source_incomplete": "intelligence.warnings.manufacturingIncomplete",
    "analysis.inventory_adjustment_history_unavailable": "intelligence.warnings.adjustmentHistoryUnavailable"
  };
  const key = keys[code ?? ""];
  if (!key) return null;
  const count = rawCount && /^\d+$/.test(rawCount) ? Number(rawCount) : undefined;
  return { key, ...(count === undefined ? {} : { count }) };
}

export function InventoryIntelligencePage(): React.JSX.Element {
  const { t, i18n } = useTranslation("inventory");
  const [params, setParams] = useSearchParams();
  const [productSearch, setProductSearch] = useState("");
  const [categoryFilter, setCategoryFilter] = useState("all");
  const outlet = useOutletContext<WorkspaceOutletContext | undefined>();
  const tenantContext = useOptionalTenantContext();
  const entityContext = useOptionalLegalEntityContext();
  const userContext = useOptionalUserContext();
  const runtimePermissions = useOptionalPermissions();
  const permissions = outlet?.permissions ?? runtimePermissions;
  const capabilities = useOptionalCapabilities();
  const legalEntityId = outlet?.legalEntityId ?? entityContext?.legalEntityId ?? "";
  const tenantId = outlet?.tenantId ?? tenantContext?.tenantId ?? "";
  const actorId = outlet?.userId ?? userContext?.userId ?? "";
  const branchId = !outlet?.branchId
    ? null
    : outlet.branches
      ? outlet.branches.some((branch) => branch.id === outlet.branchId && branch.legalEntityId === legalEntityId) ? outlet.branchId : null
      : outlet.branchId;
  const can = (permission: string) => permissions?.hasPermission(permission) ?? false;
  const allowed = Object.fromEntries(ANALYSIS_PERMISSIONS.map((permission) => [permission, can(permission)])) as Record<(typeof ANALYSIS_PERMISSIONS)[number], boolean>;
  const canReadValue = allowed["analysis.inventory-intelligence.value.read"]
    && can("inventory.cost.read") && can("inventory.valuation.read");
  const permissionFingerprint = [...ANALYSIS_PERMISSIONS, "inventory.stock.read", "inventory.cost.read", "inventory.valuation.read",
    "sales.order.read", "manufacturing.production.read", "manufacturing.material.read", "purchasing.po.read"]
    .filter((permission) => can(permission)).join("|") || "none";
  const scope = useMemo(() => ({ tenantId, legalEntityId, actorId, branchId: branchId ?? "all", permissionFingerprint }), [tenantId, legalEntityId, actorId, branchId, permissionFingerprint]);
  const legalEntityTimeZone = outlet?.legalEntityTimeZone ?? outlet?.legalEntities?.find(entity => entity.id === legalEntityId)?.timeZone;
  const filters = useMemo(() => currentFilters(params, legalEntityId, branchId, canReadValue, legalEntityTimeZone),
    [params, legalEntityId, branchId, canReadValue, legalEntityTimeZone]);
  const runIdFromUrl = params.get("runId");
  const mutation = useStartInventoryAnalysis(scope);
  const isReadOnly = capabilities?.getState("analysis") === "ReadOnly" || capabilities?.getState("inventory") === "ReadOnly";
  const canRun = allowed["analysis.inventory-intelligence.run.create"] && !isReadOnly;
  const history = useInventoryAnalysisHistory(scope, allowed["analysis.inventory-intelligence.history.read"]);
  const historyRuns = useMemo(() => history.data?.pages.flatMap((page) => page.items) ?? [], [history.data]);
  const latestRun = useLatestInventoryAnalysisRun(scope, filters, params.has("from") || params.has("to"), params.has("expiryDays"),
    allowed["analysis.inventory-intelligence.history.read"] && allowed["analysis.inventory-intelligence.result.read"]);
  const candidateRun = latestRun.data ?? historyRuns.find((run) => isPotentialMatch(run, filters));
  const selectedHistoryRun = historyRuns.find((run) => run.id === runIdFromUrl);
  const canReadRunResources = allowed["analysis.inventory-intelligence.result.read"] || allowed["analysis.inventory-intelligence.recommendation.read"] || allowed["analysis.inventory-intelligence.evidence.read"];
  const selectedStatus = useInventoryAnalysisStatus(runIdFromUrl, scope, Boolean(runIdFromUrl && canReadRunResources));
  const candidateResult = useInventoryAnalysisResult(
    candidateRun?.id ?? null,
    scope,
    candidateRun?.status === "Completed",
    allowed["analysis.inventory-intelligence.result.read"]
  );
  const candidateIsExact = Boolean(candidateRun && candidateResult.data && (latestRun.data?.id === candidateRun.id
    ? candidateResult.data.runId === candidateRun.id && candidateResult.data.inventory?.branchId === filters.branchId &&
      candidateResult.data.inventory?.warehouseId === filters.warehouseId
    : isExactInventoryAnalysisMatch(candidateRun, candidateResult.data, filters)));
  const [preservedBeforeRefresh, setPreservedBeforeRefresh] = useState<string | null>(null);
  const [preservedSignature, setPreservedSignature] = useState<string | null>(null);
  const selectedStatusValue = selectedStatus.data?.status ?? selectedHistoryRun?.status ?? mutation.data?.status;
  const preservedRunId = useMemo(() => {
    if (selectedStatusValue === "Completed") return runIdFromUrl;
    if (preservedBeforeRefresh && preservedSignature === inventoryAnalysisRequestSignature(requestFor(filters, canReadValue))) return preservedBeforeRefresh;
    return candidateIsExact ? candidateRun?.id ?? null : null;
  }, [canReadValue, candidateIsExact, candidateRun?.id, filters, preservedBeforeRefresh, preservedSignature, runIdFromUrl, selectedStatusValue]);
  const displayRunId = selectedStatusValue === "Completed" ? runIdFromUrl : preservedRunId;
  const displayCompleted = displayRunId === runIdFromUrl ? selectedStatusValue === "Completed" : Boolean(displayRunId);
  const resultQuery = useInventoryAnalysisResult(displayRunId, scope, displayCompleted, allowed["analysis.inventory-intelligence.result.read"]);
  const recommendations = useInventoryAnalysisRecommendations(
    displayRunId,
    scope,
    displayCompleted,
    allowed["analysis.inventory-intelligence.recommendation.read"]
  );
  const [selectedRecommendation, setSelectedRecommendation] = useState<InventoryAnalysisRecommendation | null>(null);
  const evidence = useInventoryAnalysisEvidence(
    displayRunId,
    scope,
    Boolean(selectedRecommendation && allowed["analysis.inventory-intelligence.evidence.read"] && displayCompleted)
  );
  const queryClient = useQueryClient();
  const reviewMutation = useMutation({
    mutationFn: ({ recommendationId, decision, expectedVersion }: { recommendationId: string; decision: "Accepted" | "Deferred" | "Rejected"; expectedVersion: number }) =>
      inventoryIntelligenceApi.reviewRecommendation(recommendationId, legalEntityId, decision, expectedVersion, generateKey()),
    onSuccess: () => queryClient.invalidateQueries({
      queryKey: inventoryIntelligenceKeys.recommendations(displayRunId ?? "", tenantId, legalEntityId, actorId, branchId ?? "all", permissionFingerprint)
    }),
    onError: (error) => {
      if (error instanceof ApiError && [401, 403].includes(error.status)) {
        void queryClient.removeQueries({ predicate: (query) => query.queryKey[0] === "inventory" && query.queryKey[1] === "intelligence" });
        setSelectedRecommendation(null);
      }
    }
  });
  const runError = mutation.error;
  const pendingSubmissionKey = useRef<{ readonly signature: string; readonly key: string } | null>(null);
  const warehousesQuery = useQuery({
    queryKey: ["inventory", "intelligence", "authorized-warehouses", tenantId, legalEntityId, actorId, permissionFingerprint],
    queryFn: () => inventoryApi.listWarehouses(legalEntityId),
    enabled: Boolean(tenantId && legalEntityId && can("inventory.stock.read")),
    staleTime: 30_000,
    retry: false
  });
  const warehouses = warehousesQuery.data ?? [];

  const previousScope = useRef<{ tenantId: string; actorId: string; legalEntityId: string; branchId: string; permissionFingerprint: string } | null>(null);
  useEffect(() => {
    const currentScope = { tenantId, actorId, legalEntityId, branchId: branchId ?? "all", permissionFingerprint };
    const previous = previousScope.current;
    if (previous && Object.keys(currentScope).some((key) => currentScope[key as keyof typeof currentScope] !== previous[key as keyof typeof previous])) {
      void queryClient.removeQueries({
        predicate: (query) => {
          const key = query.queryKey;
          if (key[0] !== "inventory" || key[1] !== "intelligence") return false;
          if (key[2] === "authorized-warehouses") {
            return key[3] === previous.tenantId && key[4] === previous.legalEntityId && key[5] === previous.actorId && key[6] === previous.permissionFingerprint;
          }
          return key[3] === previous.tenantId && key[4] === previous.legalEntityId && key[5] === previous.actorId &&
            key[6] === previous.branchId && key[7] === previous.permissionFingerprint;
        }
      });
      setSelectedRecommendation(null);
      setPreservedBeforeRefresh(null);
      setPreservedSignature(null);
    }
    previousScope.current = currentScope;
  }, [actorId, branchId, legalEntityId, permissionFingerprint, queryClient, tenantId]);

  const changeFilters = (patch: Record<string, string | null>) => {
    mutation.reset();
    pendingSubmissionKey.current = null;
    setPreservedBeforeRefresh(null);
    setPreservedSignature(null);
    setSelectedRecommendation(null);
    updateParams(setParams, { ...patch, runId: null });
  };

  const requestSignature = inventoryAnalysisRequestSignature(requestFor(filters, canReadValue));
  const warehouseSelectionAuthorized = !filters.warehouseId || (can("inventory.stock.read") && warehouses.some((warehouse) => warehouse.id === filters.warehouseId));
  const activeRunStatus = selectedStatusValue;
  const activeRun = activeRunStatus === "Queued" || activeRunStatus === "Running";
  const canSubmit = Boolean(legalEntityId && canRun && filters.fromDate && filters.toDate && filters.asOfDate && Number.isInteger(filters.expiryHorizonDays) && filters.expiryHorizonDays >= 0 && filters.fromDate <= filters.toDate && warehouseSelectionAuthorized && !mutation.isPending && !activeRun);

  const startAnalysis = async () => {
    if (!canSubmit) return;
    setSelectedRecommendation(null);
    setPreservedBeforeRefresh(displayRunId);
    setPreservedSignature(requestSignature);
    const request = requestFor(filters, canReadValue);
    try {
      const currentKey = pendingSubmissionKey.current?.signature === requestSignature
        ? pendingSubmissionKey.current.key
        : generateKey();
      pendingSubmissionKey.current = { signature: requestSignature, key: currentKey };
      const response = await mutation.mutateAsync({ request, idempotencyKey: currentKey });
      pendingSubmissionKey.current = null;
      updateParams(setParams, { runId: response.runId });
      void queryClient.invalidateQueries({ queryKey: inventoryIntelligenceKeys.runs(tenantId, legalEntityId, actorId, branchId ?? "all", permissionFingerprint) });
    } catch {
      // The last completed result remains visible; the error is announced below.
    }
  };

  const failedRun = selectedStatusValue === "Failed" || selectedStatusValue === "Cancelled";
  const shownResult = resultQuery.data;
  const details = shownResult?.inventory;
  const displayedBranchId = details ? details.branchId : branchId;
  const recommendationsList = recommendations.data ?? [];
  const metrics = (details?.metrics ?? []).filter((metric) => metric.code !== "carrying-value" || canReadValue);
  const isArabic = i18n.language.startsWith("ar");
  const normalizedProductSearch = productSearch.trim().toLocaleLowerCase(i18n.language);
  const categoryOptions = [...new Map([...metrics, ...recommendationsList]
    .filter((item) => item.categoryId && item.categoryLabel)
    .map((item) => [item.categoryId!, item.categoryLabel!] as const))]
    .map(([id, label]) => ({ id, label } satisfies SelectOption))
    .sort((left, right) => left.label.localeCompare(right.label, i18n.language));
  const visibleMetrics = metrics.filter((metric) =>
    (categoryFilter === "all" || metric.categoryId === categoryFilter) &&
    (!normalizedProductSearch || metric.subjectLabel?.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch)));
  const visibleRecommendations = recommendationsList.filter((recommendation) =>
    (categoryFilter === "all" || recommendation.categoryId === categoryFilter) &&
    (!normalizedProductSearch || recommendation.subjectLabel?.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch)));

  if (!allowed["analysis.inventory-intelligence.history.read"] && !allowed["analysis.inventory-intelligence.run.create"] && !allowed["analysis.inventory-intelligence.result.read"] && !allowed["analysis.inventory-intelligence.recommendation.read"] && !allowed["analysis.inventory-intelligence.evidence.read"] && !allowed["analysis.inventory-intelligence.recommendation.review"]) {
    return <main style={{ padding: "1.25rem" }}><Alert variant="danger" title={t("intelligence.accessDeniedTitle")}>{t("intelligence.accessDeniedDescription")}</Alert></main>;
  }
  if (!legalEntityId || !tenantId || !actorId) {
    return <main style={{ padding: "1.25rem" }}><Alert variant="warning" title={t("intelligence.contextUnavailableTitle")}>{t("intelligence.contextUnavailableDescription")}</Alert></main>;
  }

  const selectedMetrics = new Set(["available-stock", "reserved-stock", "expired-positive-stock"]);
  const headlineMetrics = categoryFilter === "all"
    ? metrics.filter((metric) => selectedMetrics.has(metric.code)).slice(0, 3)
    : metrics.filter((metric) => metric.categoryId === categoryFilter && ["category.available-stock", "category.reserved-stock", "category.physical-stock"].includes(metric.code));
  const evidenceItems = evidence.data?.pages.flatMap((page) => page.items) ?? [];
  const linkedEvidence = selectedRecommendation?.evidenceReferences?.flatMap((reference) => {
    const parts = reference.split("|");
    if (parts.length < 2) return [];
    return evidenceItems.filter((item) => item.sourceType === parts[0] && item.sourceItemId === parts[1]);
  }) ?? [];

  return (
    <main style={{ display: "grid", gap: "1rem", padding: "1rem", minWidth: 0 }} data-testid="inventory-intelligence-page">
      <header style={{ display: "grid", gap: "0.25rem" }}>
        <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.5rem" }}>{t("intelligence.title")}</h1>
        <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("intelligence.subtitle")}</p>
        <p style={{ margin: 0, color: "var(--color-content-secondary)", fontSize: "0.875rem" }}>{t("intelligence.entityScope")}: <bdi>{outlet?.legalEntityName ?? t("intelligence.currentCompany")}</bdi>{displayedBranchId && outlet?.branches?.find((item) => item.id === displayedBranchId) ? ` · ${t("intelligence.branchScope")}: ${outlet.branches.find((item) => item.id === displayedBranchId)?.name}` : ` · ${t("intelligence.allAuthorizedBranches")}`}</p>
      </header>

      <Surface title={t("intelligence.filtersTitle")} description={t("intelligence.filtersDescription")}>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 12rem), 1fr))", gap: "0.75rem", alignItems: "end" }}>
          <div style={{ display: "grid", gap: "0.25rem", alignContent: "end", minHeight: "var(--density-field-height, 2.5rem)" }}>
            <span style={{ color: "var(--color-content-secondary)", fontSize: "0.875rem", fontWeight: 500 }}>{t("intelligence.asOfDate")}</span>
            <strong><LocalDateDisplay value={filters.asOfDate} /></strong>
          </div>
          <TextField label={t("intelligence.activityFrom")} type="date" value={filters.fromDate} onChange={(value) => changeFilters({ from: value })} />
          <TextField label={t("intelligence.activityTo")} type="date" value={filters.toDate} onChange={(value) => changeFilters({ to: value })} />
          <TextField label={t("intelligence.expiryHorizon")} type="number" min="0" step="1" value={String(filters.expiryHorizonDays)} onChange={(value) => changeFilters({ expiryDays: value })} />
          {can("inventory.stock.read") && <Select
            label={t("intelligence.warehouse")}
            selectedKey={filters.warehouseId ?? "all"}
            onSelectionChange={(key) => changeFilters({ warehouseId: key === "all" ? null : String(key) })}
            options={[{ id: "all", label: t("intelligence.allWarehouses") }, ...warehouses.map((warehouse) => ({ id: warehouse.id, label: warehouse.name } satisfies SelectOption))]}
            isDisabled={warehousesQuery.isError}
          />}
          {displayRunId
            ? <span title={t("intelligence.refreshTooltip")} style={{ display: "inline-flex" }}>
                <Button variant="secondary" size="compact" aria-label={t("intelligence.refresh")}
                  onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">↻</Button>
              </span>
            : <Button onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">
                {t("intelligence.run")}
              </Button>}
        </div>
        {filters.fromDate > filters.toDate && <Alert variant="danger">{t("intelligence.invalidPeriod")}</Alert>}
        <p style={{ marginBlock: "0.75rem 0", color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>
          {t("intelligence.periodMeaning")}: <LocalDateDisplay value={filters.fromDate} /> — <LocalDateDisplay value={filters.toDate} />
          <br />{t("intelligence.savedResultSeparation")}
        </p>
      </Surface>

      {selectedStatus.isLoading && runIdFromUrl && <LoadingState message={t("intelligence.loadingRun")} />}
      {selectedStatus.isError && runIdFromUrl && <ErrorState title={t("intelligence.loadErrorTitle")} message={t("intelligence.loadErrorDescription")} onRetry={() => void selectedStatus.refetch()} />}
      {failedRun && <Alert variant={selectedStatusValue === "Failed" ? "danger" : "warning"} title={t(selectedStatusValue === "Failed" ? "intelligence.failedTitle" : "intelligence.cancelledTitle")}>
        {selectedStatusValue === "Failed" ? t("intelligence.failedDescription") : t("intelligence.cancelledDescription")}
      </Alert>}
      {runError && <Alert variant="danger" title={t("intelligence.refreshFailedTitle")}>{t("intelligence.refreshFailedDescription")}</Alert>}
      {mutation.isPending && <div role="status" aria-live="polite"><Alert variant="info" title={t("intelligence.runningTitle")}>{t("intelligence.runningDescription")}</Alert></div>}

      {resultQuery.isLoading && displayRunId && !shownResult && <LoadingState message={t("intelligence.loadingResult")} />}
      {resultQuery.isError && displayRunId && !shownResult && <ErrorState title={t("intelligence.resultUnavailableTitle")} message={t("intelligence.resultUnavailableDescription")} onRetry={() => void resultQuery.refetch()} />}

      {shownResult && details && allowed["analysis.inventory-intelligence.result.read"] ? <>
        {shownResult.warnings.map(inventoryWarningKey).filter((warning): warning is InventoryWarningMessage => warning !== null).length > 0 &&
          <Alert variant="info" title={t("intelligence.warnings.title")}>
            <ul style={{ marginBlock: 0, paddingInlineStart: "1.25rem" }}>
              {shownResult.warnings.map(inventoryWarningKey).filter((warning): warning is InventoryWarningMessage => warning !== null)
                .map((warning, index) => <li key={`${warning.key}|${index}`}>{warning.count === undefined
                  ? t(warning.key)
                  : t(warning.key, { count: warning.count })}</li>)}
            </ul>
          </Alert>}
        {details.completeness !== "Complete" && <Alert variant="warning" title={t("intelligence.partialTitle")}>
          {t("intelligence.partialDescription", { count: details.unavailableSources.length })}
          {details.unavailableSources.length > 0 && <ul>{details.unavailableSources.map((source) => <li key={source}>{t(sourceTranslationKey(source), { defaultValue: t("intelligence.sources.other") })}</li>)}</ul>}
        </Alert>}
        {details.suppressedMetrics.length > 0 && <Alert variant="info" title={t("intelligence.suppressedTitle")}>
          {t("intelligence.suppressedDescription", { count: details.suppressedMetrics.length })}
          <ul>{details.suppressedMetrics.map((metric) => <li key={metric}>{t(`intelligence.suppressedMetrics.${metric}`, { defaultValue: t("intelligence.unknownSuppressedMetric") })}</li>)}</ul>
        </Alert>}
        <Surface title={t("intelligence.resultTitle")} description={t("intelligence.snapshotScopeDescription")}>
          <p style={{ marginBlockStart: 0, color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>
            {t("intelligence.snapshotDate")}: <LocalDateDisplay value={details.snapshotDate} /> · {t("intelligence.activityRange")}: <LocalDateDisplay value={details.activityFrom} /> — <LocalDateDisplay value={details.activityTo} />
            <br />{t("intelligence.sourceReadAt")}: <DateTimeDisplay value={details.sourceReadAtUtc} type="datetime" /> · {t("intelligence.publishedAt")}: <DateTimeDisplay value={shownResult.publishedAt} type="datetime" />
          </p>
          <div style={{ maxWidth: "32rem", marginBlockEnd: "0.75rem" }}>
            <TextField label={t("intelligence.filterResultByProduct")} value={productSearch} onChange={setProductSearch} />
          </div>
          {categoryOptions.length > 0 && <div style={{ maxWidth: "32rem", marginBlockEnd: "0.75rem" }}>
            <Select label={t("intelligence.filterResultByCategory")} selectedKey={categoryFilter}
              onSelectionChange={(key) => setCategoryFilter(String(key))}
              options={[{ id: "all", label: t("intelligence.allCategories") }, ...categoryOptions]} />
          </div>}
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 13rem), 1fr))", gap: "0.75rem" }}>
            {headlineMetrics.map((metric) => <article key={`${metric.code}|${metric.unitCode}|${metric.currencyCode ?? ""}`} style={{ background: "var(--color-surface-card, #fff)", border: "1px solid var(--color-border-default, #cbd5e1)", borderRadius: "0.65rem", padding: "1rem", boxShadow: "var(--shadow-sm)" }}>
            <h2 style={{ fontSize: "0.875rem", margin: "0 0 0.5rem" }}>{t(`intelligence.${INVENTORY_METRIC_LABEL_KEYS[metric.code] ?? "unknownMetric"}`, { defaultValue: t("intelligence.unknownMetric") })}</h2>
              <strong style={{ display: "block", fontSize: "1.25rem" }}>{metricValue(metric, canReadValue, i18n.language, t("intelligence.metrics.daysCoverage"))}</strong>
            </article>)}
          </div>
          <section aria-label={t("intelligence.allMetricsTitle")} style={{ marginBlockStart: "1.25rem" }}>
            <h3 style={{ margin: "0 0 0.5rem", fontSize: "1rem" }}>{t("intelligence.allMetricsTitle")}</h3>
            {visibleMetrics.length === 0 ? <p role="status">{normalizedProductSearch ? t("intelligence.noProductMatches") : categoryFilter !== "all" ? t("intelligence.noCategoryMatches") : t("intelligence.metricsNotReturned")}</p> : <div style={{ display: "grid", gap: "0.5rem" }}>
              {visibleMetrics.map((metric, index) => <div key={`${metric.code}|${metric.unitCode}|${metric.currencyCode ?? ""}|${index}`} style={{ display: "flex", flexWrap: "wrap", justifyContent: "space-between", gap: "0.75rem", borderBlockStart: "1px solid var(--color-border-subtle)", paddingBlock: "0.65rem" }}>
                <span>{t(`intelligence.${INVENTORY_METRIC_LABEL_KEYS[metric.code] ?? "unknownMetric"}`, { defaultValue: t("intelligence.unknownMetric") })}{metric.categoryLabel ? ` · ${metric.categoryLabel}` : ""}{metric.subjectLabel ? ` · ${metric.subjectLabel}` : ""}</span>
                <span>{metricValue(metric, canReadValue, i18n.language, t("intelligence.metrics.daysCoverage"))} <small style={{ color: "var(--color-content-muted)" }}>{t("intelligence.positionCount", { count: metric.count })}</small></span>
              </div>)}
            </div>}
          </section>
        </Surface>

      </> : !shownResult && !allowed["analysis.inventory-intelligence.result.read"]
        ? <Alert variant="info">{t("intelligence.resultNoPermission")}</Alert>
        : !shownResult && !resultQuery.isLoading && <EmptyState title={t("intelligence.noSavedResultTitle")} description={candidateRun && !candidateIsExact ? t("intelligence.compatibilityUnknown") : t("intelligence.noSavedResultDescription")} />}

      {displayCompleted && allowed["analysis.inventory-intelligence.recommendation.read"] && <Surface title={t("intelligence.recommendationsTitle")} description={t("intelligence.recommendationsDescription")}>
        {reviewMutation.isError && <Alert variant="danger" title={t("intelligence.reviewFailedTitle")}>{t("intelligence.reviewFailedDescription")}</Alert>}
        {recommendations.isLoading ? <LoadingState message={t("intelligence.loadingRecommendations")} />
          : recommendations.isError ? <ErrorState title={t("intelligence.recommendationsErrorTitle")} message={t("intelligence.recommendationsErrorDescription")} onRetry={() => void recommendations.refetch()} />
            : visibleRecommendations.length === 0 ? <EmptyState title={normalizedProductSearch ? t("intelligence.noProductMatches") : categoryFilter !== "all" ? t("intelligence.noCategoryMatches") : t("intelligence.noRecommendationsTitle")} description={normalizedProductSearch ? t("intelligence.clearProductFilter") : categoryFilter !== "all" ? t("intelligence.clearCategoryFilter") : t("intelligence.noRecommendationsDescription")} />
              : <div style={{ display: "grid", gap: "0.75rem" }}>
                {visibleRecommendations.map((recommendation) => {
                  const destination = canOpenInventoryRuleRoute(recommendation.ruleCode, can) ? recommendationDestination(recommendation.ruleCode) : undefined;
                    const ruleKey = recommendation.ruleCode.replaceAll(".", "_").replaceAll("-", "_");
                  return <article key={recommendation.id} style={{ background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", padding: "1rem", boxShadow: "var(--shadow-sm)" }}>
                    <div style={{ display: "flex", flexWrap: "wrap", justifyContent: "space-between", gap: "0.5rem", alignItems: "start" }}>
                      <div><h3 style={{ margin: 0 }}>{t(`intelligence.rules.${ruleKey}`, { defaultValue: t("intelligence.unknownRecommendation") })}</h3>
                        {recommendation.subjectLabel && <p style={{ margin: "0.3rem 0", fontWeight: 600 }}>{recommendation.subjectLabel}</p>}
                        <p style={{ margin: "0.3rem 0", lineHeight: 1.5 }}>{isArabic ? recommendation.explanation : recommendation.explanationEn ?? t("intelligence.recommendationExplanationUnavailable")}</p>
                        {recommendation.ownerFunction && <p style={{ margin: "0.25rem 0", color: "var(--color-content-muted)" }}>{t("intelligence.responsibleFunction")}: {recommendation.ownerFunction}</p>}
                        <p style={{ margin: "0.25rem 0", color: "var(--color-content-muted)" }}>{t("intelligence.recommendationStatus")}: {t(`intelligence.status.${recommendation.status}`, { defaultValue: t("intelligence.status.unknown") })}</p>
                      </div>
                      <div style={{ textAlign: "end" }}>
                        {recommendation.quantity != null && recommendation.unitCode && <div><QuantityDisplay value={{ value: String(recommendation.quantity), unitOfMeasure: recommendation.unitCode }} /></div>}
                        {recommendation.amount != null && recommendation.currency && canReadValue && <div>{t("intelligence.observedAmount")}: <MoneyDisplay value={{ amount: String(recommendation.amount), currency: recommendation.currency }} /></div>}
                      </div>
                    </div>
                    <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem", marginBlockStart: "0.75rem" }}>
                      {destination && <Link to={destination} className="ui-link">{t("intelligence.openWorkflow")}</Link>}
                      {allowed["analysis.inventory-intelligence.evidence.read"] && <Button variant="secondary" size="compact" onPress={() => setSelectedRecommendation(recommendation)}>{t("intelligence.viewEvidence")}</Button>}
                      {allowed["analysis.inventory-intelligence.recommendation.review"] && ["Pending", "Open"].includes(recommendation.status) && <>
                        <Button variant="secondary" size="compact" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: recommendation.id, decision: "Accepted", expectedVersion: recommendation.version })}>{t("intelligence.reviewAccept")}</Button>
                        <Button variant="secondary" size="compact" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: recommendation.id, decision: "Deferred", expectedVersion: recommendation.version })}>{t("intelligence.reviewDefer")}</Button>
                        <Button variant="tertiary" size="compact" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: recommendation.id, decision: "Rejected", expectedVersion: recommendation.version })}>{t("intelligence.reviewReject")}</Button>
                      </>}
                    </div>
                  </article>;
                })}
              </div>}
      </Surface>}

      {selectedRecommendation && allowed["analysis.inventory-intelligence.evidence.read"] && <Surface title={t("intelligence.evidenceTitle")} description={selectedRecommendation.subjectLabel ?? undefined}>
          {evidence.isLoading ? <LoadingState message={t("intelligence.loadingEvidence")} />
          : evidence.isError ? <ErrorState title={t("intelligence.evidenceErrorTitle")} message={t("intelligence.evidenceErrorDescription")} onRetry={() => void evidence.refetch()} />
            : linkedEvidence.length === 0 ? <EmptyState title={t("intelligence.evidenceUnavailableTitle")} description={t("intelligence.evidenceUnavailableDescription")} />
              : linkedEvidence.map((item, index) => <div key={`${item.sourceType}|${item.sourceItemId}|${index}`} style={{ borderBlockStart: "1px solid var(--color-border-subtle)", paddingBlock: "0.75rem" }}>
                <strong>{t(`intelligence.evidenceTypes.${item.evidenceType}`, { defaultValue: t("intelligence.evidenceTypes.other") })}</strong>
                {item.warehouseLabel && <p>{item.warehouseLabel}</p>}
                <p>{isArabic ? item.explanation : item.explanationEn ?? t("intelligence.evidenceExplanationUnavailable")}</p>
                {item.quantity != null && item.unitCode && <QuantityDisplay value={{ value: String(item.quantity), unitOfMeasure: item.unitCode }} />}
              </div>)}
        {evidence.hasNextPage && <Button variant="secondary" isLoading={evidence.isFetchingNextPage} onPress={() => void evidence.fetchNextPage()}>{t("intelligence.moreEvidence")}</Button>}
        <Button variant="tertiary" onPress={() => setSelectedRecommendation(null)}>{t("intelligence.closeEvidence")}</Button>
      </Surface>}

      {allowed["analysis.inventory-intelligence.history.read"] && <Surface title={t("intelligence.historyTitle")} description={t("intelligence.historyDescription")}>
        {history.isLoading ? <LoadingState message={t("intelligence.loadingHistory")} />
          : history.isError ? <ErrorState title={t("intelligence.historyErrorTitle")} message={t("intelligence.historyErrorDescription")} onRetry={() => void history.refetch()} />
            : historyRuns.length === 0 ? <EmptyState title={t("intelligence.noHistoryTitle")} description={t("intelligence.noHistoryDescription")} />
              : <div style={{ display: "grid", gap: "0.5rem" }}>
                {historyRuns.map((run) => <button key={run.id} type="button" onClick={() => { mutation.reset(); setSelectedRecommendation(null); updateParams(setParams, { runId: run.id }); }} style={{ display: "flex", flexWrap: "wrap", justifyContent: "space-between", gap: "0.5rem", textAlign: "start", padding: "0.75rem", border: "1px solid #cbd5e1", borderRadius: "0.5rem", background: "#fff", cursor: "pointer", color: "inherit" }}>
                  <span>{run.fromDate && run.toDate ? <><LocalDateDisplay value={run.fromDate} /> — <LocalDateDisplay value={run.toDate} /></> : t("intelligence.periodUnavailable")}{run.asOfDate && <> · {t("intelligence.snapshotDate")}: <LocalDateDisplay value={run.asOfDate} /></>}</span>
                  <span>{run.branchId ? outlet?.branches?.find((item) => item.id === run.branchId)?.name ?? t("intelligence.branchScopeUnavailable") : t("intelligence.allAuthorizedBranches")}</span>
                  {run.warehouseId && <span>{warehouses.find((warehouse) => warehouse.id === run.warehouseId)?.name ?? t("intelligence.warehouseScopeUnavailable")}</span>}
                  <span>{t(`intelligence.status.${run.status}`, { defaultValue: t("intelligence.status.unknown") })}</span>
                  <span><DateTimeDisplay value={run.requestedAt} type="datetime" /></span>
                </button>)}
                {history.hasNextPage && <Button variant="secondary" isLoading={history.isFetchingNextPage} onPress={() => void history.fetchNextPage()}>{t("intelligence.moreHistory")}</Button>}
              </div>}
      </Surface>}

      {historyRuns.length > 0 && allowed["analysis.inventory-intelligence.result.read"] && candidateRun && !candidateIsExact && !runIdFromUrl && <Alert variant="info" title={t("intelligence.compatibilityTitle")}>{t("intelligence.compatibilityUnknown")}</Alert>}
      <span hidden data-request-signature={requestSignature} />
    </main>
  );
}
