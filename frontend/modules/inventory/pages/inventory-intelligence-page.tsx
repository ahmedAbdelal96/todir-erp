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
import { Tabs, TabList, Tab, TabPanel } from "../../../components/primitives/tabs.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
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
  inventoryProjectionIdentity,
  isExactInventoryAnalysisMatch,
  type InventoryAnalysisEvidence,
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
import "./inventory-intelligence-page.css";

const ANALYSIS_PERMISSIONS = [
  "analysis.inventory-intelligence.history.read",
  "analysis.inventory-intelligence.run.create",
  "analysis.inventory-intelligence.result.read",
  "analysis.inventory-intelligence.recommendation.read",
  "analysis.inventory-intelligence.evidence.read",
  "analysis.inventory-intelligence.recommendation.review",
  "analysis.inventory-intelligence.value.read"
] as const;

const INVENTORY_ANALYSIS_VIEWS = ["overview", "availability", "movement", "value", "risks", "recommendations", "history"] as const;
type InventoryAnalysisView = (typeof INVENTORY_ANALYSIS_VIEWS)[number];
const INVENTORY_ANALYSIS_PAGE_SIZE = 10;
const ARIA_SORT_VALUES = { ascending: "ascending", descending: "descending", none: "none" } as const;

function priorityRank(priority: string): number {
  return ({ Critical: 4, High: 3, Medium: 2, Low: 1 } as Readonly<Record<string, number>>)[priority] ?? 0;
}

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
  const requestedView = params.get("view");
  const [productSearch, setProductSearch] = useState("");
  const [categoryFilter, setCategoryFilter] = useState("all");
  const [tablePage, setTablePage] = useState(0);
  const [valueSharePage, setValueSharePage] = useState(0);
  const [metricSort, setMetricSort] = useState<{ field: "subject" | "fact"; direction: "asc" | "desc" }>({ field: "fact", direction: "asc" });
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
  const viewAllowed = (view: InventoryAnalysisView) =>
    (view !== "value" || (allowed["analysis.inventory-intelligence.value.read"] && can("inventory.cost.read") && can("inventory.valuation.read"))) &&
    (view !== "recommendations" || allowed["analysis.inventory-intelligence.recommendation.read"]) &&
    (view !== "history" || allowed["analysis.inventory-intelligence.history.read"]);
  const activeView: InventoryAnalysisView = INVENTORY_ANALYSIS_VIEWS.includes(requestedView as InventoryAnalysisView) && viewAllowed(requestedView as InventoryAnalysisView)
    ? requestedView as InventoryAnalysisView
    : "overview";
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
  const history = useInventoryAnalysisHistory(scope, allowed["analysis.inventory-intelligence.history.read"] && activeView === "history");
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
  useEffect(() => { setTablePage(0); setValueSharePage(0); }, [activeView, categoryFilter, productSearch]);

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
  const projections = details?.projections ?? null;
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

  const evidenceItems = evidence.data?.pages.flatMap((page) => page.items) ?? [];
  const linkedEvidence = selectedRecommendation?.evidenceReferences?.flatMap((reference) => {
    const parts = reference.split("|");
    if (parts.length < 2) return [];
    return evidenceItems.filter((item) => item.sourceType === parts[0] && item.sourceItemId === parts[1]);
  }) ?? [];
  const resultWarnings = shownResult?.warnings.map(inventoryWarningKey).filter((warning): warning is InventoryWarningMessage => warning !== null) ?? [];
  const completenessLabel = details?.completeness === "Complete"
    ? t("intelligence.completeness.complete")
    : details ? t("intelligence.completeness.partial") : t("intelligence.completeness.unavailable");
  const completenessTone = details?.completeness === "Complete" ? "#166534" : details ? "#9a3412" : "var(--color-content-muted)";
  const branchName = displayedBranchId
    ? outlet?.branches?.find((item) => item.id === displayedBranchId)?.name ?? t("intelligence.branchScopeUnavailable")
    : t("intelligence.allAuthorizedBranches");
  const warehouseName = details?.warehouseId
    ? warehouses.find((warehouse) => warehouse.id === details.warehouseId)?.name ?? t("intelligence.warehouseScopeUnavailable")
    : null;
  const carryingValues = canReadValue ? metrics.filter((metric) => metric.code === "carrying-value") : [];
  const headlineValue = projections && canReadValue
    ? projections.summary.carryingValueByCurrency.map((value) => ({ amount: value.amount, currencyCode: value.currencyCode, unitCode: "", code: "carrying-value", count: 0 } as (typeof metrics)[number]))
    : carryingValues.length === 1 ? carryingValues : [];
  const headlineCountAvailable = Boolean(displayCompleted && allowed["analysis.inventory-intelligence.recommendation.read"] && recommendations.data);
  const sortedRecommendations = [...visibleRecommendations].sort((left, right) => priorityRank(right.priority) - priorityRank(left.priority));
  const overviewRecommendations = sortedRecommendations.slice(0, 3);
  const metricOrder = (left: (typeof metrics)[number], right: (typeof metrics)[number]) =>
    t(`intelligence.${INVENTORY_METRIC_LABEL_KEYS[left.code] ?? "unknownMetric"}`, { defaultValue: t("intelligence.unknownMetric") })
      .localeCompare(t(`intelligence.${INVENTORY_METRIC_LABEL_KEYS[right.code] ?? "unknownMetric"}`, { defaultValue: t("intelligence.unknownMetric") }), i18n.language)
      || (left.subjectLabel ?? "").localeCompare(right.subjectLabel ?? "", i18n.language);
  const sortMetricRows = (rows: readonly (typeof metrics)[number][]) => [...rows].sort((left, right) => {
    const primary = metricSort.field === "subject"
      ? (left.subjectLabel ?? left.categoryLabel ?? "").localeCompare(right.subjectLabel ?? right.categoryLabel ?? "", i18n.language)
      : metricOrder(left, right);
    return (metricSort.direction === "asc" ? primary : -primary) || metricOrder(left, right);
  });
  const toggleMetricSort = (field: "subject" | "fact") => {
    setMetricSort((current) => ({ field, direction: current.field === field && current.direction === "asc" ? "desc" : "asc" }));
    setTablePage(0);
  };
  const movementMetrics = visibleMetrics.filter((metric) => [
    "observed-issues-by-product", "issue-movement-frequency", "last-eligible-consumption", "days-coverage", "observed-returns", "observed-adjustments"
  ].includes(metric.code)).sort(metricOrder);
  const movementSubjectIdentities = new Set(movementMetrics.map((metric) => metric.subjectLabel?.trim() ?? ""));
  const movementCategoryIdentities = new Set(movementMetrics.map((metric) => metric.categoryId ?? metric.categoryLabel ?? ""));
  const commonMovementSubject = movementSubjectIdentities.size === 1 ? [...movementSubjectIdentities][0] : null;
  const valueMetrics = visibleMetrics.filter((metric) => [
    "carrying-value-by-product", "category.carrying-value", "observed-value-share"
  ].includes(metric.code)).sort(metricOrder);
  const valueDetailMetrics = valueMetrics.filter((metric) => metric.code === "carrying-value-by-product" || metric.code === "category.carrying-value");
  const valueShareMetrics = valueMetrics.filter((metric) => metric.code === "observed-value-share");
  const riskMetrics = visibleMetrics.filter((metric) => metric.code === "expired-positive-stock" || metric.code === "negative-stock-incidents" || metric.code.startsWith("stock-status.")).sort(metricOrder);
  const expiryRecommendations = sortedRecommendations.filter((recommendation) => recommendation.ruleCode === "expiry.review");
  const availabilityCodeMap: Readonly<Record<string, string>> = {
    physical: categoryFilter === "all" ? "physical-stock" : "category.physical-stock",
    reserved: categoryFilter === "all" ? "reserved-stock" : "category.reserved-stock",
    available: categoryFilter === "all" ? "available-stock" : "category.available-stock",
    demand: categoryFilter === "all" ? "confirmed-demand" : "category.confirmed-demand",
    demandReserved: categoryFilter === "all" ? "reserved-confirmed-demand" : "category.reserved-demand",
    uncovered: categoryFilter === "all" ? "uncovered-demand" : "category.uncovered-demand",
    unallocated: categoryFilter === "all" ? "unallocated-confirmed-demand" : "category.unallocated-confirmed-demand"
  };
  const availabilityMetrics = metrics.filter((metric) => {
    if (categoryFilter === "all") return ["physical-stock", "reserved-stock", "available-stock", "confirmed-demand", "reserved-confirmed-demand", "uncovered-demand", "unallocated-confirmed-demand"].includes(metric.code);
    return metric.categoryId === categoryFilter && metric.code.startsWith("category.")
      && ["category.physical-stock", "category.reserved-stock", "category.available-stock", "category.confirmed-demand", "category.reserved-demand", "category.uncovered-demand", "category.unallocated-confirmed-demand"].includes(metric.code);
  });
  const availabilityRows = new Map<string, { unitCode: string; currencyCode: string | null; categoryId: string | null; categoryLabel: string | null; values: Map<string, (typeof metrics)[number]> }>();
  for (const metric of availabilityMetrics) {
    const categoryId = categoryFilter === "all" ? null : metric.categoryId ?? null;
    const currencyCode = metric.currencyCode ?? null;
    const key = `${categoryId ?? "all"}|${metric.unitCode}|${currencyCode ?? ""}`;
    const row = availabilityRows.get(key) ?? { unitCode: metric.unitCode, currencyCode, categoryId, categoryLabel: metric.categoryLabel ?? null, values: new Map() };
    const field = Object.entries(availabilityCodeMap).find(([, code]) => code === metric.code)?.[0];
    if (field) row.values.set(field, metric);
    availabilityRows.set(key, row);
  }
  const availabilityRowsArray = [...availabilityRows.values()].sort((left, right) =>
    (left.categoryLabel ?? "").localeCompare(right.categoryLabel ?? "", i18n.language) || left.unitCode.localeCompare(right.unitCode, i18n.language)
      || (left.currencyCode ?? "").localeCompare(right.currencyCode ?? "", i18n.language));
  const projectionAvailabilityRows = projections?.availability.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && (!normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch)))
    .sort((left, right) => Number(right.uncoveredDemandQuantity ?? 0) - Number(left.uncoveredDemandQuantity ?? 0) || left.productLabel.localeCompare(right.productLabel, i18n.language)) ?? [];
  const demandCandidatesInScope = (projections?.availability ?? [])
    .filter((row) => row.confirmedDemandQuantity !== null && Number(row.confirmedDemandQuantity) > 0 &&
      row.uncoveredDemandQuantity !== null && (categoryFilter === "all" || row.categoryId === categoryFilter) &&
      (!normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch)));
  const demandRowsInScope = demandCandidatesInScope.filter((row) => row.coveredDemandQuantity !== null && row.coveredDemandQuantity !== undefined &&
      row.coveredDemandPercentage !== null && row.coveredDemandPercentage !== undefined &&
      row.uncoveredDemandPercentage !== null && row.uncoveredDemandPercentage !== undefined);
  const demandCoverageRows = demandRowsInScope
    .sort((left, right) => Number(right.uncoveredDemandQuantity) - Number(left.uncoveredDemandQuantity) ||
      left.productLabel.localeCompare(right.productLabel, i18n.language) || left.unitCode.localeCompare(right.unitCode))
    .slice(0, 5);
  const demandCoverageUnavailableForSavedResult = demandRowsInScope.length === 0 && demandCandidatesInScope.length > 0;
  const projectionMovementRows = projections?.movement.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && (!normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch))) ?? [];
  const projectionValueRows = canReadValue ? projections?.productValues.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && (!normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch))) ?? [] : [];
  const projectionCategoryRows = canReadValue ? projections?.categoryValues.filter((row) => categoryFilter === "all" || row.categoryId === categoryFilter) ?? [] : [];
  const projectionLotRisks = projections?.lotRisks.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && (!normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch))) ?? [];
  const projectionOperationalRisks = projections?.operationalRisks.filter((row) => !normalizedProductSearch || row.productLabel.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch)) ?? [];
  const riskProjectionPageCount = Math.max(...["Expired", "NearExpiry"].map((risk) => projectionLotRisks.filter((item) => item.risk === risk).length), projectionOperationalRisks.length);
  const activeFilteredCount = activeView === "movement" ? (projections ? projectionMovementRows.length : movementMetrics.length)
    : activeView === "value" ? (projections ? projectionValueRows.length : valueDetailMetrics.length)
    : activeView === "risks" ? (projections ? riskProjectionPageCount : riskMetrics.length)
    : activeView === "recommendations" ? sortedRecommendations.length
    : activeView === "availability" ? (projections ? projectionAvailabilityRows.length : availabilityRowsArray.length)
    : activeView === "history" ? historyRuns.length : 0;
  const pageCount = Math.max(1, Math.ceil(activeFilteredCount / INVENTORY_ANALYSIS_PAGE_SIZE));
  const safeTablePage = Math.min(tablePage, pageCount - 1);
  const pageSlice = <T,>(items: readonly T[]): readonly T[] => items.slice(safeTablePage * INVENTORY_ANALYSIS_PAGE_SIZE, (safeTablePage + 1) * INVENTORY_ANALYSIS_PAGE_SIZE);
  const valueSharePageCount = Math.max(1, Math.ceil(valueShareMetrics.length / INVENTORY_ANALYSIS_PAGE_SIZE));
  const safeValueSharePage = Math.min(valueSharePage, valueSharePageCount - 1);
  const valueShareSlice = valueShareMetrics.slice(safeValueSharePage * INVENTORY_ANALYSIS_PAGE_SIZE, (safeValueSharePage + 1) * INVENTORY_ANALYSIS_PAGE_SIZE);
  const pageControls = (count: number) => count > INVENTORY_ANALYSIS_PAGE_SIZE ? <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem", marginBlockStart: "0.75rem" }}>
    <span style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.pageOf", { page: safeTablePage + 1, pages: Math.ceil(count / INVENTORY_ANALYSIS_PAGE_SIZE) })}</span>
    <div style={{ display: "flex", gap: "0.5rem" }}>
      <Button size="compact" variant="secondary" isDisabled={safeTablePage === 0} onPress={() => setTablePage((page) => Math.max(0, page - 1))}>{t("intelligence.previousPage")}</Button>
      <Button size="compact" variant="secondary" isDisabled={safeTablePage + 1 >= Math.ceil(count / INVENTORY_ANALYSIS_PAGE_SIZE)} onPress={() => setTablePage((page) => page + 1)}>{t("intelligence.nextPage")}</Button>
    </div>
  </div> : null;
  const changeView = (key: React.Key) => {
    setTablePage(0);
    updateParams(setParams, { view: key === "overview" ? null : String(key) });
  };
  const presentationFilters = (allowSearch: boolean) => <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 14rem), 1fr))", gap: "0.75rem", marginBlockEnd: "0.75rem" }}>
    {allowSearch && <TextField label={t("intelligence.filterResultByProduct")} value={productSearch} onChange={(value) => { setProductSearch(value); setTablePage(0); setValueSharePage(0); }} />}
    {categoryOptions.length > 0 && <Select label={t("intelligence.filterResultByCategory")} selectedKey={categoryFilter}
      onSelectionChange={(key) => { setCategoryFilter(String(key)); setTablePage(0); setValueSharePage(0); }}
      options={[{ id: "all", label: t("intelligence.allCategories") }, ...categoryOptions]} />}
  </div>;
  const noProjectionRowsState = () => <EmptyState
    title={normalizedProductSearch ? t("intelligence.noProductMatches") : categoryFilter !== "all" ? t("intelligence.noCategoryMatches") : t("intelligence.noFactsTitle")}
    description={normalizedProductSearch ? t("intelligence.clearProductFilter") : categoryFilter !== "all" ? t("intelligence.clearCategoryFilter") : t("intelligence.noFactsDescription")} />;
  const metricTitle = (metric: (typeof metrics)[number]) => t(`intelligence.${INVENTORY_METRIC_LABEL_KEYS[metric.code] ?? "unknownMetric"}`, { defaultValue: t("intelligence.unknownMetric") });
  const resultMetricTable = (rows: readonly (typeof metrics)[number][], options: { includeCategory?: boolean; hideSubject?: boolean } = {}) => rows.length === 0
    ? <EmptyState title={normalizedProductSearch ? t("intelligence.noProductMatches") : categoryFilter !== "all" ? t("intelligence.noCategoryMatches") : t("intelligence.noFactsTitle")}
        description={normalizedProductSearch ? t("intelligence.clearProductFilter") : categoryFilter !== "all" ? t("intelligence.clearCategoryFilter") : t("intelligence.noFactsDescription")} />
    : <>
      <Table density="compact" aria-label={t("intelligence.savedFactsTable")}>
        <TableHeader><TableRow>
          {!options.hideSubject && <TableHead aria-sort={metricSort.field === "subject" ? metricSort.direction === "asc" ? ARIA_SORT_VALUES.ascending : ARIA_SORT_VALUES.descending : ARIA_SORT_VALUES.none}><Button size="compact" variant="ghost" aria-label={t("intelligence.sortByProduct")} onPress={() => toggleMetricSort("subject")}>{t("intelligence.productOrScope")}</Button></TableHead>}
          {options.includeCategory && <TableHead>{t("intelligence.categoryColumn")}</TableHead>}
          <TableHead aria-sort={metricSort.field === "fact" ? metricSort.direction === "asc" ? ARIA_SORT_VALUES.ascending : ARIA_SORT_VALUES.descending : ARIA_SORT_VALUES.none}><Button size="compact" variant="ghost" aria-label={t("intelligence.sortByFact")} onPress={() => toggleMetricSort("fact")}>{t("intelligence.factColumn")}</Button></TableHead>
          <TableHead align="end">{t("intelligence.valueColumn")}</TableHead>
        </TableRow></TableHeader>
        <TableBody>{pageSlice(sortMetricRows(rows)).map((metric, index) => <TableRow key={`${metric.code}|${metric.subjectLabel ?? ""}|${metric.categoryId ?? ""}|${metric.unitCode}|${metric.currencyCode ?? ""}|${safeTablePage * INVENTORY_ANALYSIS_PAGE_SIZE + index}`}>
          {!options.hideSubject && <TableCell>{metric.subjectLabel ? <bdi>{metric.subjectLabel}</bdi> : t("intelligence.overallScope")}</TableCell>}
          {options.includeCategory && <TableCell>{metric.categoryLabel ?? "—"}</TableCell>}
          <TableCell>{metricTitle(metric)}</TableCell>
          <TableCell align="end">{metricValue(metric, canReadValue, i18n.language, t("intelligence.metrics.daysCoverage"))}</TableCell>
        </TableRow>)}</TableBody>
      </Table>
      {pageControls(rows.length)}
    </>;
  const recommendationRuleLabel = (recommendation: InventoryAnalysisRecommendation) => {
    const ruleKey = recommendation.ruleCode.replaceAll(".", "_").replaceAll("-", "_");
    return t(`intelligence.rules.${ruleKey}`, { defaultValue: t("intelligence.unknownRecommendation") });
  };
  const recommendationOwner = (owner: string | null | undefined) => {
    if (!owner) return t("intelligence.ownerUnavailable");
    const ownerKeys: Readonly<Record<string, "manufacturingInventory" | "salesInventory" | "purchasing" | "inventory" | "qualityInventory">> = {
      "الإنتاج والمخزون": "manufacturingInventory", "المبيعات والمخزون": "salesInventory", "المشتريات": "purchasing",
      "إدارة المخزون": "inventory", "الجودة والمخزون": "qualityInventory"
    };
    const key = ownerKeys[owner];
    return key ? t(`intelligence.ownerFunctions.${key}`, { defaultValue: owner }) : (isArabic ? owner : t("intelligence.ownerUnavailable"));
  };
  const priorityLabel = (priority: string) => t(`intelligence.priority.${priority}`, { defaultValue: t("intelligence.priority.Unspecified") });
  const evidenceSourceReference = (item: InventoryAnalysisEvidence) => {
    const typedPrefix = item.sourceType ? `${item.sourceType}:` : null;
    const knownDocumentPrefix = item.evidenceType === "ConfirmedSalesDemand" && item.sourceReference.startsWith("SalesOrder:") ? "SalesOrder:" : null;
    const prefix = typedPrefix && item.sourceReference.startsWith(typedPrefix) ? typedPrefix : knownDocumentPrefix;
    return prefix ? item.sourceReference.slice(prefix.length) : item.sourceReference;
  };
  const recommendationAction = (recommendation: InventoryAnalysisRecommendation) => {
    const actionKey = recommendation.ruleCode.replaceAll(".", "_").replaceAll("-", "_");
    const localized = t(`intelligence.ruleActions.${actionKey}`, { defaultValue: "" });
    return localized || (isArabic ? recommendation.suggestedAction ?? t("intelligence.actionUnavailable") : t("intelligence.actionUnavailable"));
  };
  const recommendationCard = (recommendation: InventoryAnalysisRecommendation, compact = false) => {
    const destination = canOpenInventoryRuleRoute(recommendation.ruleCode, can) ? recommendationDestination(recommendation.ruleCode) : undefined;
    return <article key={recommendation.id} data-testid="inventory-recommendation-card" style={{ display: "grid", gap: "0.45rem", padding: compact ? "0.75rem" : "1rem", background: "#fff", border: "1px solid #cbd5e1", borderInlineStart: `4px solid ${recommendation.priority === "Critical" ? "#b91c1c" : recommendation.priority === "High" ? "#c2410c" : "#2563eb"}`, borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "start", gap: "0.75rem", flexWrap: "wrap" }}>
        <div style={{ minWidth: 0 }}><h3 style={{ margin: 0, fontSize: "0.95rem" }}>{recommendationRuleLabel(recommendation)}</h3>
          {recommendation.subjectLabel && <p style={{ margin: "0.3rem 0 0", fontWeight: 600 }}><bdi>{recommendation.subjectLabel}</bdi></p>}
        </div>
        <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap", alignItems: "center" }}>
          <span style={{ padding: "0.2rem 0.5rem", borderRadius: "999px", background: "var(--color-surface-subtle)", fontSize: "0.75rem" }}>{priorityLabel(recommendation.priority)}</span>
          <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t(`intelligence.status.${recommendation.status}`, { defaultValue: t("intelligence.status.unknown") })}</span>
        </div>
      </div>
      {!compact && <p style={{ margin: 0, lineHeight: 1.5 }}>{isArabic ? recommendation.explanation : recommendation.explanationEn ?? t("intelligence.recommendationExplanationUnavailable")}</p>}
      {compact && <p style={{ margin: 0, color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}><strong>{t("intelligence.nextStepTitle")}:</strong> {recommendationAction(recommendation)}</p>}
      <div style={{ display: "flex", flexWrap: "wrap", gap: "0.75rem", alignItems: "center", justifyContent: "space-between" }}>
        <span style={{ color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>{t("intelligence.responsibleFunction")}: {recommendationOwner(recommendation.ownerFunction)}</span>
        <div style={{ display: "flex", alignItems: "center", gap: "0.75rem", flexWrap: "wrap" }}>
          {recommendation.quantity != null && recommendation.unitCode && <span>{t("intelligence.observedQuantity")}: <QuantityDisplay value={{ value: String(recommendation.quantity), unitOfMeasure: recommendation.unitCode }} /></span>}
          {recommendation.amount != null && recommendation.currency && canReadValue && <span>{t("intelligence.observedAmount")}: <MoneyDisplay value={{ amount: String(recommendation.amount), currency: recommendation.currency }} /></span>}
          {allowed["analysis.inventory-intelligence.evidence.read"] && <Button size="compact" variant="secondary" onPress={() => setSelectedRecommendation(recommendation)}>{t("intelligence.openDetails")}</Button>}
          {destination && <Link to={destination} className="ui-link">{t("intelligence.openWorkflow")}</Link>}
        </div>
      </div>
    </article>;
  };
  return (
    <main className="inventory-intelligence-page" style={{ display: "grid", gap: "0.8rem", padding: "1rem", minWidth: 0 }} data-testid="inventory-intelligence-page">
      <header style={{ display: "flex", justifyContent: "space-between", alignItems: "start", gap: "1rem", flexWrap: "wrap" }}>
        <div style={{ minWidth: 0 }}>
          <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.5rem" }}>{t("intelligence.title")}</h1>
          <p style={{ margin: "0.2rem 0 0", color: "var(--color-content-muted)", minWidth: 0, overflowWrap: "anywhere" }}>{t("intelligence.subtitle")}</p>
          <p style={{ margin: "0.4rem 0 0", color: "var(--color-content-secondary)", fontSize: "0.875rem" }}>
            <bdi>{outlet?.legalEntityName ?? t("intelligence.currentCompany")}</bdi> · {branchName}{warehouseName && <> · {warehouseName}</>}
          </p>
          <div style={{ display: "flex", alignItems: "center", flexWrap: "wrap", gap: "0.45rem", marginBlockStart: "0.5rem", fontSize: "0.8125rem" }}>
            <span data-testid="inventory-analysis-completeness" style={{ color: completenessTone, fontWeight: 700 }}>{completenessLabel}</span>
            {details && <span style={{ color: "var(--color-content-muted)" }}>· {t("intelligence.snapshotDate")} <LocalDateDisplay value={details.snapshotDate} /> · {t("intelligence.periodMeaning")} <LocalDateDisplay value={details.activityFrom} /> — <LocalDateDisplay value={details.activityTo} /></span>}
            {shownResult && <span style={{ color: "var(--color-content-muted)" }}>· {t("intelligence.lastSuccessfulAnalysis")} <DateTimeDisplay value={shownResult.publishedAt} type="datetime" /></span>}
          </div>
        </div>
        <div style={{ display: "flex", gap: "0.5rem", alignItems: "center" }}>
          {displayRunId
            ? <Button variant="secondary" size="compact" aria-label={t("intelligence.refresh")}
                onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">↻</Button>
            : <Button onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">{t("intelligence.run")}</Button>}
        </div>
      </header>

      <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
        <details style={{ flex: "1 1 18rem", border: "1px solid var(--color-border-default)", borderRadius: "0.65rem", background: "#fff", padding: "0.65rem 0.85rem" }}>
          <summary style={{ cursor: "pointer", fontWeight: 600 }}>{t("intelligence.filtersTitle")}</summary>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 12rem), 1fr))", gap: "0.75rem", alignItems: "end", marginBlockStart: "0.75rem" }}>
            <div><span style={{ color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>{t("intelligence.asOfDate")}</span><strong style={{ display: "block" }}><LocalDateDisplay value={filters.asOfDate} /></strong></div>
            <TextField label={t("intelligence.activityFrom")} type="date" value={filters.fromDate} onChange={(value) => changeFilters({ from: value })} />
            <TextField label={t("intelligence.activityTo")} type="date" value={filters.toDate} onChange={(value) => changeFilters({ to: value })} />
            <TextField label={t("intelligence.expiryHorizon")} type="number" min="0" step="1" value={String(filters.expiryHorizonDays)} onChange={(value) => changeFilters({ expiryDays: value })} />
            {can("inventory.stock.read") && <Select label={t("intelligence.warehouse")} selectedKey={filters.warehouseId ?? "all"}
              onSelectionChange={(key) => changeFilters({ warehouseId: key === "all" ? null : String(key) })}
              options={[{ id: "all", label: t("intelligence.allWarehouses") }, ...warehouses.map((warehouse) => ({ id: warehouse.id, label: warehouse.name } satisfies SelectOption))]}
              isDisabled={warehousesQuery.isError} />}
          </div>
          {filters.fromDate > filters.toDate && <Alert variant="danger">{t("intelligence.invalidPeriod")}</Alert>}
          <p style={{ marginBlock: "0.65rem 0", color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.savedResultSeparation")}</p>
        </details>
        {details && <details style={{ flex: "1 1 18rem", border: "1px solid var(--color-border-default)", borderRadius: "0.65rem", background: "#fff", padding: "0.65rem 0.85rem" }}>
          <summary style={{ cursor: "pointer", fontWeight: 600 }}>{t("intelligence.coveragePanel", { count: resultWarnings.length + details.unavailableSources.length + details.suppressedMetrics.length })}</summary>
          <div style={{ display: "grid", gap: "0.5rem", marginBlockStart: "0.75rem" }}>
            {details.completeness !== "Complete" && <Alert variant="warning" title={t("intelligence.partialTitle")}>{t("intelligence.partialDescription", { count: details.unavailableSources.length })}</Alert>}
            {details.unavailableSources.length > 0 && <ul style={{ margin: 0 }}>{details.unavailableSources.map((source) => <li key={source}>{t(sourceTranslationKey(source), { defaultValue: t("intelligence.sources.other") })}</li>)}</ul>}
            {resultWarnings.length > 0 && <ul style={{ margin: 0 }}>{resultWarnings.map((warning, index) => <li key={`${warning.key}|${index}`}>{warning.count === undefined ? t(warning.key) : t(warning.key, { count: warning.count })}</li>)}</ul>}
            {details.suppressedMetrics.length > 0 && <div><strong>{t("intelligence.suppressedTitle")}</strong><ul>{details.suppressedMetrics.map((metric) => <li key={metric}>{t(`intelligence.suppressedMetrics.${metric}`, { defaultValue: t("intelligence.unknownSuppressedMetric") })}</li>)}</ul></div>}
            <p style={{ margin: 0, color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.sourceReadAt")}: <DateTimeDisplay value={details.sourceReadAtUtc} type="datetime" /></p>
          </div>
        </details>}
      </div>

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
        <div className="inventory-intelligence-mobile-view-picker" style={{ display: "none" }}>
          <Select label={t("intelligence.viewsLabel")} selectedKey={activeView} onSelectionChange={(key) => changeView(String(key))}
            options={[
              { id: "overview", label: t("intelligence.views.overview") },
              { id: "availability", label: t("intelligence.views.availability") },
              { id: "movement", label: t("intelligence.views.movement") },
              ...(canReadValue ? [{ id: "value", label: t("intelligence.views.value") }] : []),
              { id: "risks", label: t("intelligence.views.risks") },
              ...(allowed["analysis.inventory-intelligence.recommendation.read"] ? [{ id: "recommendations", label: t("intelligence.views.recommendations") }] : []),
              ...(allowed["analysis.inventory-intelligence.history.read"] ? [{ id: "history", label: t("intelligence.views.history") }] : [])
            ]} />
        </div>
        <Tabs selectedKey={activeView} onSelectionChange={changeView} aria-label={t("intelligence.viewsLabel")} data-testid="inventory-intelligence-views">
        <TabList aria-label={t("intelligence.viewsLabel")} className="inventory-intelligence-view-list">
          <Tab id="overview">{t("intelligence.views.overview")}</Tab><Tab id="availability">{t("intelligence.views.availability")}</Tab>
          <Tab id="movement">{t("intelligence.views.movement")}</Tab><Tab id="value" isDisabled={!canReadValue}>{t("intelligence.views.value")}</Tab>
          <Tab id="risks">{t("intelligence.views.risks")}</Tab>
          {allowed["analysis.inventory-intelligence.recommendation.read"] && <Tab id="recommendations">{t("intelligence.views.recommendations")}</Tab>}
          {allowed["analysis.inventory-intelligence.history.read"] && <Tab id="history">{t("intelligence.views.history")}</Tab>}
        </TabList>

        <TabPanel id="overview">
          <div style={{ display: "grid", gap: "0.85rem" }}>
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 13rem), 1fr))", gap: "0.65rem" }} data-testid="inventory-intelligence-kpis">
              {headlineValue.length > 0 && <article data-testid="inventory-intelligence-kpi" style={{ padding: "0.75rem 0.9rem", background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
                <h2 style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>{t("intelligence.kpis.carryingValue")}</h2>
                <div style={{ display: "grid", gap: "0.15rem", marginBlockStart: "0.3rem" }}>{headlineValue.map((metric) => <strong key={metric.currencyCode} style={{ fontSize: "1.15rem" }}><MoneyDisplay value={{ amount: String(metric.amount), currency: metric.currencyCode! }} /></strong>)}</div>
              </article>}
              {projections && canReadValue && headlineValue.length === 0 && <article data-testid="inventory-intelligence-kpi" style={{ padding: "0.75rem 0.9rem", background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
                <h2 style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>{t("intelligence.kpis.carryingValue")}</h2>
                <span style={{ display: "block", marginBlockStart: "0.3rem" }}>{details?.branchId || details?.warehouseId ? t("intelligence.valueUnavailableForScope") : t("intelligence.valueUnavailableTitle")}</span>
              </article>}
              {projections && <>
                <article data-testid="inventory-intelligence-kpi" style={{ padding: "0.75rem 0.9rem", background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
                  <h2 style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>{t("intelligence.kpis.uncoveredDemandProducts")}</h2>
                  <strong style={{ display: "block", marginBlockStart: "0.3rem", fontSize: "1.15rem" }}>{projections.summary.productsWithUncoveredDemand.toLocaleString(i18n.language)}</strong>
                </article>
                <article data-testid="inventory-intelligence-kpi" style={{ padding: "0.75rem 0.9rem", background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
                  <h2 style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>{t("intelligence.kpis.nonmovingProducts")}</h2>
                  <strong style={{ display: "block", marginBlockStart: "0.3rem", fontSize: "1.15rem" }}>{projections.summary.productsWithPositiveStockNoObservedConsumption.toLocaleString(i18n.language)}</strong>
                </article>
              </>}
              {!projections && headlineCountAvailable && <article data-testid="inventory-intelligence-kpi" style={{ padding: "0.75rem 0.9rem", background: "#fff", border: "1px solid #cbd5e1", borderRadius: "0.65rem", boxShadow: "var(--shadow-sm)" }}>
                <h2 style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>{t("intelligence.kpis.reviewItems")}</h2>
                <strong style={{ display: "block", marginBlockStart: "0.3rem", fontSize: "1.15rem" }}>{t("intelligence.kpis.reviewItemsValue", { count: recommendationsList.length })}</strong>
                {shownResult.warnings.some((warning) => warning.startsWith("analysis.inventory_recommendations_bounded:")) && <small>{t("intelligence.kpis.boundedItems")}</small>}
              </article>}
            </div>
            {projections && <Surface title={t("intelligence.kpis.operationalSignals")} padding="compact">
              <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
                <span>{t("intelligence.kpis.expiredLots", { count: projections.summary.expiredLotCount })}</span>
                <span>{t("intelligence.kpis.nearExpiryLots", { count: projections.summary.nearExpiryLotCount })}</span>
                <span>{t("intelligence.kpis.operationalExceptions", { count: projections.summary.materialOperationalExceptionCount })}</span>
              </div>
              {canReadValue && projections.summary.nonmovingCarryingValueByCurrency.length > 0 && <p>{t("intelligence.kpis.nonmovingExposure")}: {projections.summary.nonmovingCarryingValueByCurrency.map((item) => <strong key={item.currencyCode} style={{ marginInlineStart: ".5rem" }}><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></strong>)}</p>}
            </Surface>}
            <Surface title={t("intelligence.resultTitle")} description={t("intelligence.overviewPriorityDescription")} padding="compact">
              <p style={{ marginBlock: "0 0.65rem", color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.snapshotScopeDescription")}</p>
              {allowed["analysis.inventory-intelligence.recommendation.read"] ? recommendations.isLoading ? <LoadingState message={t("intelligence.loadingRecommendations")} />
                : recommendations.isError ? <ErrorState title={t("intelligence.recommendationsErrorTitle")} message={t("intelligence.recommendationsErrorDescription")} onRetry={() => void recommendations.refetch()} />
                : overviewRecommendations.length === 0 ? <EmptyState title={t("intelligence.noRecommendationsTitle")} description={t("intelligence.noRecommendationsDescription")} />
                : <div style={{ display: "grid", gap: "0.55rem" }}>{overviewRecommendations.map((recommendation) => recommendationCard(recommendation, true))}
                    {sortedRecommendations.length > overviewRecommendations.length && <Button variant="secondary" size="compact" onPress={() => changeView("recommendations")}>{t("intelligence.views.allRecommendations")}</Button>}</div>
                : <Alert variant="info">{t("intelligence.recommendationsNoPermission")}</Alert>}
            </Surface>
            {projections && <Surface title={t("intelligence.demandCoverageTitle")} description={t("intelligence.demandCoverageDescription")} padding="compact">
              {demandCoverageRows.length === 0 ? <EmptyState title={t(demandCoverageUnavailableForSavedResult ? "intelligence.demandCoverageOlderResultTitle" : "intelligence.demandCoverageUnavailableTitle")} description={t(demandCoverageUnavailableForSavedResult ? "intelligence.demandCoverageOlderResultDescription" : "intelligence.demandCoverageUnavailableDescription")} /> : <div style={{ display: "grid", gap: "0.8rem" }} data-testid="inventory-demand-coverage-comparison">
                <div aria-hidden="true" style={{ display: "flex", flexWrap: "wrap", gap: "0.8rem", color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>
                  <span><i style={{ display: "inline-block", width: ".7rem", height: ".7rem", borderRadius: "2px", background: "#166534", marginInlineEnd: ".35rem" }} />{t("intelligence.demandCoveredLegend")}</span>
                  <span><i style={{ display: "inline-block", width: ".7rem", height: ".7rem", borderRadius: "2px", background: "#c2410c", marginInlineEnd: ".35rem" }} />{t("intelligence.demandUncoveredLegend")}</span>
                </div>
                {demandCoverageRows.map((row) => {
                  const uncovered = Number(row.uncoveredDemandQuantity);
                  const coveredPercent = Number(row.coveredDemandPercentage);
                  const uncoveredPercent = Number(row.uncoveredDemandPercentage);
                  return <div key={inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode)} style={{ display: "grid", gap: ".3rem" }}>
                    <div style={{ display: "flex", justifyContent: "space-between", gap: ".75rem", flexWrap: "wrap" }}>
                      <strong><bdi>{row.productLabel}</bdi></strong>
                      <span style={{ color: "var(--color-content-secondary)", fontSize: ".8125rem" }}><bdi>{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</bdi> · <bdi>{row.unitCode}</bdi></span>
                    </div>
                    <div role="img" aria-label={t("intelligence.demandCoverageAccessible", { covered: `${row.coveredDemandQuantity} ${row.unitCode}`, uncovered: `${uncovered} ${row.unitCode}` })}
                      style={{ display: "flex", width: "100%", minHeight: ".85rem", overflow: "hidden", borderRadius: "999px", background: "#e2e8f0", outline: "1px solid #94a3b8" }}>
                      {coveredPercent > 0 && <span aria-hidden="true" style={{ width: `${coveredPercent}%`, background: "#166534" }} />}
                      {uncoveredPercent > 0 && <span aria-hidden="true" style={{ width: `${uncoveredPercent}%`, background: "#c2410c" }} />}
                    </div>
                    <div style={{ display: "flex", justifyContent: "space-between", gap: ".75rem", flexWrap: "wrap", fontSize: ".8125rem" }}>
                      <span>{t("intelligence.demandCoveredValue")}: <QuantityDisplay value={{ value: String(row.coveredDemandQuantity), unitOfMeasure: row.unitCode }} /></span>
                      <span>{t("intelligence.demandUncoveredValue")}: <QuantityDisplay value={{ value: String(uncovered), unitOfMeasure: row.unitCode }} /></span>
                    </div>
                  </div>;
                })}
              </div>}
            </Surface>}
            {reviewMutation.isError && <Alert variant="danger" title={t("intelligence.reviewFailedTitle")}>{t("intelligence.reviewFailedDescription")}</Alert>}
          </div>
        </TabPanel>

        <TabPanel id="availability">
          <Surface title={t("intelligence.availabilityTitle")} description={t(categoryFilter === "all" ? "intelligence.availabilityDescription" : "intelligence.categoryAvailabilityDescription")}>
            {presentationFilters(false)}
            {projections ? projectionAvailabilityRows.length === 0 ? noProjectionRowsState() : <Table density="compact" aria-label={t("intelligence.availabilityTable")}><TableHeader><TableRow>
              <TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.warehouseColumn")}</TableHead><TableHead>{t("intelligence.unitColumn")}</TableHead>
              {(["physicalStockColumn", "reservedStockColumn", "freeStockColumn", "confirmedDemandColumn", "uncoveredDemandColumn", "openSupplyColumn"] as const).map((key) => <TableHead key={key} align="end">{t(`intelligence.${key}`)}</TableHead>)}
              <TableHead>{t("intelligence.demandCoverageState")}</TableHead><TableHead>{t("intelligence.reviewAction")}</TableHead>
            </TableRow></TableHeader><TableBody>
              {pageSlice(projectionAvailabilityRows).map((row) => {
                const review = sortedRecommendations.find((item) => item.productVariantId === row.productVariantId
                  && ["shortage.review", "purchase.need.review"].includes(item.ruleCode));
                return <TableRow key={inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode)}>
                  <TableCell>{row.productLabel}</TableCell><TableCell>{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</TableCell><TableCell><bdi>{row.unitCode}</bdi></TableCell>
                  {[row.physicalQuantity, row.reservedQuantity, row.freeQuantity, row.confirmedDemandQuantity, row.uncoveredDemandQuantity, row.openSupplyQuantity].map((amount, index) => <TableCell key={index} align="end">{amount === null ? "—" : <QuantityDisplay value={{ value: String(amount), unitOfMeasure: row.unitCode }} />}</TableCell>)}
                  <TableCell>{t(`intelligence.demand${row.demandStatus}`)}</TableCell>
                  <TableCell>{review ? <Button size="compact" variant="secondary" onPress={() => setSelectedRecommendation(review)}>{t("intelligence.reviewShortage")}</Button> : "—"}</TableCell>
                </TableRow>;
              })}</TableBody></Table>
              : availabilityRowsArray.length === 0 ? <EmptyState title={t("intelligence.noFactsTitle")} description={t("intelligence.noFactsDescription")} /> : <Table density="compact" aria-label={t("intelligence.availabilityTable")}>
              <TableHeader><TableRow>{categoryFilter !== "all" && <TableHead>{t("intelligence.categoryColumn")}</TableHead>}<TableHead>{t("intelligence.unitColumn")}</TableHead>
                {availabilityRowsArray.some((row) => row.currencyCode) && <TableHead>{t("intelligence.sourceCurrencyColumn")}</TableHead>}
                <TableHead align="end">{t("intelligence.metrics.physicalStock")}</TableHead><TableHead align="end">{t("intelligence.metrics.reservedStock")}</TableHead><TableHead align="end">{t("intelligence.metrics.availableStock")}</TableHead>
                <TableHead align="end">{t("intelligence.metrics.confirmedDemand")}</TableHead><TableHead align="end">{t("intelligence.metrics.reservedDemand")}</TableHead>
                <TableHead align="end">{t("intelligence.metrics.uncoveredDemand")}</TableHead><TableHead align="end">{t("intelligence.metrics.unallocatedConfirmedDemand")}</TableHead></TableRow></TableHeader>
              <TableBody>{pageSlice(availabilityRowsArray).map((row) => <TableRow key={`${row.categoryId ?? "all"}|${row.unitCode}|${row.currencyCode ?? ""}`}>
                {categoryFilter !== "all" && <TableCell>{row.categoryLabel ?? "—"}</TableCell>}<TableCell><bdi>{row.unitCode}</bdi></TableCell>
                {availabilityRowsArray.some((item) => item.currencyCode) && <TableCell><bdi>{row.currencyCode ?? "—"}</bdi></TableCell>}
                {(["physical", "reserved", "available", "demand", "demandReserved", "uncovered", "unallocated"] as const).map((field) => <TableCell key={field} align="end">{row.values.has(field) ? metricValue(row.values.get(field)!, canReadValue, i18n.language, t("intelligence.metrics.daysCoverage")) : "—"}</TableCell>)}
              </TableRow>)}</TableBody>
            </Table>}{pageControls(projections ? projectionAvailabilityRows.length : availabilityRowsArray.length)}
            <p style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.unitComparisonNote")}</p>
            {sortedRecommendations.filter((item) => item.ruleCode === "shortage.review" || item.ruleCode === "purchase.need.review").length > 0 && <section style={{ display: "grid", gap: "0.55rem", marginBlockStart: "1rem" }}>
              <h3 style={{ margin: 0 }}>{t("intelligence.shortageActionsTitle")}</h3>{sortedRecommendations.filter((item) => item.ruleCode === "shortage.review" || item.ruleCode === "purchase.need.review").slice(0, INVENTORY_ANALYSIS_PAGE_SIZE).map((item) => recommendationCard(item, true))}
            </section>}
          </Surface>
        </TabPanel>

        <TabPanel id="movement">
          <Surface title={t("intelligence.movementTitle")} description={t("intelligence.movementDescription")}>
            {presentationFilters(true)}
            {projections ? projectionMovementRows.length === 0 ? noProjectionRowsState() : <><Table density="compact" aria-label={t("intelligence.movementTitle")}><TableHeader><TableRow>{(["productColumn", "warehouseColumn", "currentStockColumn", "grossIssuesColumn", "netConsumptionColumn", "lastConsumptionColumn", "coverageColumn", "carryingValueColumn"] as const).map((key) => <TableHead key={key}>{t(`intelligence.${key}`)}</TableHead>)}</TableRow></TableHeader><TableBody>{pageSlice(projectionMovementRows).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode)}><TableCell>{row.productLabel}</TableCell><TableCell>{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</TableCell><TableCell><QuantityDisplay value={{ value: String(row.currentStockQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell><QuantityDisplay value={{ value: String(row.grossIssueQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell><QuantityDisplay value={{ value: String(row.netEligibleConsumptionQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell>{row.lastEligibleConsumptionDate ? <LocalDateDisplay value={row.lastEligibleConsumptionDate} /> : "—"}</TableCell><TableCell>{row.coverageDays?.toLocaleString(i18n.language) ?? "—"}</TableCell><TableCell>{canReadValue && row.carryingValue !== null && row.currencyCode ? <MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /> : "—"}</TableCell></TableRow>)}</TableBody></Table>{pageControls(projectionMovementRows.length)}</>
              : <>
            {commonMovementSubject && commonMovementSubject !== t("intelligence.overallScope").trim() && <p style={{ marginBlock: "0 0.75rem" }}>{t("intelligence.productOrScope")}: <bdi>{commonMovementSubject}</bdi></p>}
            {resultMetricTable(movementMetrics, {
              includeCategory: movementCategoryIdentities.size > 1 && movementMetrics.some((metric) => Boolean(metric.categoryLabel)),
              hideSubject: movementSubjectIdentities.size === 1
            })}
              </>}
          </Surface>
        </TabPanel>

        <TabPanel id="value">
          <Surface title={t("intelligence.valueTitle")} description={t("intelligence.valueDescription")}>
            {!canReadValue ? <Alert variant="info">{t("intelligence.valueRestricted")}</Alert> : <>
              {presentationFilters(true)}
              {projections ? projectionValueRows.length + projectionCategoryRows.length === 0 ? <EmptyState title={t("intelligence.valueUnavailableTitle")} description={t("intelligence.valueUnavailableDescription")} /> : <>
                <h3 style={{ marginBlock: "0 0.5rem" }}>{t("intelligence.valueByProductTitle")}</h3>
                <Table density="compact" aria-label={t("intelligence.valueByProductTitle")}><TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.categoryColumn")}</TableHead><TableHead>{t("intelligence.sourceCurrencyColumn")}</TableHead><TableHead align="end">{t("intelligence.carryingValueColumn")}</TableHead></TableRow></TableHeader><TableBody>{pageSlice(projectionValueRows).map((row) => <TableRow key={`product|${row.productVariantId}|${row.currencyCode}`}><TableCell>{row.productLabel}</TableCell><TableCell>{row.categoryLabel ?? "—"}</TableCell><TableCell><bdi>{row.currencyCode}</bdi></TableCell><TableCell align="end"><MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /></TableCell></TableRow>)}</TableBody></Table>{pageControls(projectionValueRows.length)}
                <h3 style={{ marginBlock: "1rem 0.5rem" }}>{t("intelligence.categoryConcentration")}</h3>
                <section aria-label={t("intelligence.categoryConcentration")} style={{ display: "grid", gap: ".5rem" }}>{projectionCategoryRows.map((row) => { const sameCurrency = projectionCategoryRows.filter((item) => item.currencyCode === row.currencyCode); const max = Math.max(...sameCurrency.map((item) => Number(item.carryingValue)), 0); return <div key={`${row.categoryId}|${row.currencyCode}`} style={{ display: "grid", gridTemplateColumns: "minmax(8rem, 1fr) minmax(8rem, 2fr) auto", gap: ".6rem", alignItems: "center" }}><span>{row.categoryLabel}</span><progress aria-label={`${row.categoryLabel} ${row.currencyCode}`} max={max || 1} value={Number(row.carryingValue)} style={{ width: "100%", accentColor: "var(--color-action-primary)" }} /><span><MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /></span></div>; })}</section>
              </> : valueMetrics.length === 0 ? <EmptyState title={t("intelligence.valueUnavailableTitle")} description={t("intelligence.valueUnavailableDescription")} /> : <>
                <h3 style={{ marginBlock: "0 0.5rem" }}>{t("intelligence.valueByProductTitle")}</h3>
                {resultMetricTable(valueDetailMetrics, { includeCategory: true })}
                {valueShareMetrics.length > 0 && <section style={{ marginBlockStart: "1rem" }}>
                  <h3 style={{ marginBlock: "0 0.5rem" }}>{t("intelligence.valueShareTitle")}</h3>
                  <div style={{ display: "grid", gap: "0.6rem" }}>
                    {valueShareSlice.map((metric, index) => <div key={`${metric.subjectLabel ?? ""}|${metric.categoryId ?? ""}|${metric.currencyCode ?? ""}|${safeValueSharePage * INVENTORY_ANALYSIS_PAGE_SIZE + index}`} style={{ display: "grid", gridTemplateColumns: "minmax(8rem, 1fr) minmax(8rem, 2fr) auto", gap: "0.75rem", alignItems: "center" }}>
                      <span><bdi>{metric.subjectLabel ?? metric.categoryLabel ?? t("intelligence.overallScope")}</bdi></span>
                      <progress aria-label={t("intelligence.valueShareFor", { subject: metric.subjectLabel ?? metric.categoryLabel ?? "" })} max={100} value={Number(metric.amount)} style={{ width: "100%", accentColor: "var(--color-action-primary)" }} />
                      <span><bdi>{metricValue(metric, canReadValue, i18n.language, t("intelligence.metrics.daysCoverage"))}</bdi> <bdi>{metric.currencyCode}</bdi></span>
                    </div>)}
                  </div>
                  {valueShareMetrics.length > INVENTORY_ANALYSIS_PAGE_SIZE && <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem", marginBlockStart: "0.75rem" }}>
                    <span style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.pageOf", { page: safeValueSharePage + 1, pages: valueSharePageCount })}</span>
                    <div style={{ display: "flex", gap: "0.5rem" }}><Button size="compact" variant="secondary" isDisabled={safeValueSharePage === 0} onPress={() => setValueSharePage((page) => Math.max(0, page - 1))}>{t("intelligence.previousPage")}</Button>
                      <Button size="compact" variant="secondary" isDisabled={safeValueSharePage + 1 >= valueSharePageCount} onPress={() => setValueSharePage((page) => page + 1)}>{t("intelligence.nextPage")}</Button></div>
                  </div>}
                  <p style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.valueShareNote")}</p>
                </section>}
              </>}
            </>}
          </Surface>
        </TabPanel>

        <TabPanel id="risks">
          <Surface title={t("intelligence.risksTitle")} description={t("intelligence.risksDescription")}>
            {presentationFilters(false)}
            {projections ? <>
              {(["Expired", "NearExpiry"] as const).map((risk) => {
                const rows = projectionLotRisks.filter((item) => item.risk === risk);
                const title = risk === "Expired" ? t("intelligence.expiredLotDetails") : t("intelligence.nearExpiryLotDetails");
                return <section key={risk} style={{ marginBlockEnd: "1rem" }}>
                  <h3>{title}</h3>
                  {rows.length === 0 ? <p>{t("intelligence.noRiskRows")}</p> : <Table density="compact" aria-label={title}>
                    <TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.warehouseColumn")}</TableHead><TableHead>{t("intelligence.riskLotNumber")}</TableHead><TableHead>{t("intelligence.riskExpiryDate")}</TableHead><TableHead>{t("intelligence.riskQuantity")}</TableHead></TableRow></TableHeader>
                    <TableBody>{pageSlice(rows).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, "Lot", row.warehouseId, row.unitCode, row.lotId)}>
                      <TableCell>{row.productLabel}</TableCell><TableCell>{row.warehouseLabel}</TableCell><TableCell><bdi>{row.lotNumber ?? "—"}</bdi></TableCell>
                      <TableCell><LocalDateDisplay value={row.expiresOn} /></TableCell><TableCell><QuantityDisplay value={{ value: String(row.quantity), unitOfMeasure: row.unitCode }} /></TableCell>
                    </TableRow>)}</TableBody>
                  </Table>}
                </section>;
              })}
              <h3>{t("intelligence.operationalRiskDetails")}</h3>
              {projectionOperationalRisks.length > 0 ? <Table density="compact" aria-label={t("intelligence.operationalRiskDetails")}>
                <TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.warehouseColumn")}</TableHead><TableHead>{t("intelligence.riskStatus")}</TableHead><TableHead>{t("intelligence.riskQuantity")}</TableHead></TableRow></TableHeader>
                <TableBody>{pageSlice(projectionOperationalRisks).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, "Risk", row.warehouseId, row.unitCode, row.lotId)}>
                  <TableCell>{row.productLabel}</TableCell><TableCell>{row.warehouseLabel}</TableCell><TableCell>{row.kind === "RestrictedStock" ? t("intelligence.riskKinds.RestrictedStock") : row.kind === "NegativeStock" ? t("intelligence.riskKinds.NegativeStock") : row.kind === "RepeatedAdjustment" ? t("intelligence.riskKinds.RepeatedAdjustment") : t("intelligence.riskKinds.InTransit")}</TableCell>
                  <TableCell><QuantityDisplay value={{ value: String(row.quantity), unitOfMeasure: row.unitCode }} /></TableCell>
                </TableRow>)}</TableBody>
              </Table> : <p>{t("intelligence.noRiskRows")}</p>}
              {pageControls(riskProjectionPageCount)}
            </> : resultMetricTable(riskMetrics, { includeCategory: true })}
            {expiryRecommendations.length > 0 && <section style={{ display: "grid", gap: "0.55rem", marginBlockStart: "1rem" }}><h3 style={{ margin: 0 }}>{t("intelligence.expiryActionsTitle")}</h3>{expiryRecommendations.slice(0, INVENTORY_ANALYSIS_PAGE_SIZE).map((item) => recommendationCard(item, true))}</section>}
            {!projections && metrics.some((metric) => metric.code === "expired-positive-stock") && <p style={{ color: "var(--color-content-muted)", fontSize: "0.8125rem" }}>{t("intelligence.lotDetailLimitation")}</p>}
          </Surface>
        </TabPanel>

        {allowed["analysis.inventory-intelligence.recommendation.read"] && <TabPanel id="recommendations">
          <Surface title={t("intelligence.recommendationsTitle")} description={t("intelligence.recommendationsDescription")}>
            {reviewMutation.isError && <Alert variant="danger" title={t("intelligence.reviewFailedTitle")}>{t("intelligence.reviewFailedDescription")}</Alert>}
            {presentationFilters(true)}
            {recommendations.isLoading ? <LoadingState message={t("intelligence.loadingRecommendations")} />
              : recommendations.isError ? <ErrorState title={t("intelligence.recommendationsErrorTitle")} message={t("intelligence.recommendationsErrorDescription")} onRetry={() => void recommendations.refetch()} />
              : sortedRecommendations.length === 0 ? <EmptyState title={normalizedProductSearch ? t("intelligence.noProductMatches") : categoryFilter !== "all" ? t("intelligence.noCategoryMatches") : t("intelligence.noRecommendationsTitle")} description={t("intelligence.noRecommendationsDescription")} />
              : <div style={{ display: "grid", gap: "0.65rem" }}>{pageSlice(sortedRecommendations).map((item) => recommendationCard(item))}{pageControls(sortedRecommendations.length)}</div>}
          </Surface>
        </TabPanel>}

        {allowed["analysis.inventory-intelligence.history.read"] && <TabPanel id="history">
          <Surface title={t("intelligence.historyTitle")} description={t("intelligence.historyDescription")}>
            {history.isLoading ? <LoadingState message={t("intelligence.loadingHistory")} />
              : history.isError ? <ErrorState title={t("intelligence.historyErrorTitle")} message={t("intelligence.historyErrorDescription")} onRetry={() => void history.refetch()} />
              : historyRuns.length === 0 ? <EmptyState title={t("intelligence.noHistoryTitle")} description={t("intelligence.noHistoryDescription")} />
              : <>
                <Table density="compact" aria-label={t("intelligence.historyTable")}><TableHeader><TableRow>
                  <TableHead>{t("intelligence.historyPeriodColumn")}</TableHead><TableHead>{t("intelligence.snapshotDate")}</TableHead><TableHead>{t("intelligence.branchScope")}</TableHead><TableHead>{t("intelligence.historyStatusColumn")}</TableHead><TableHead>{t("intelligence.historyExecutedColumn")}</TableHead>
                </TableRow></TableHeader><TableBody>{pageSlice(historyRuns).map((run) => <TableRow key={run.id}>
                  <TableCell>{run.fromDate && run.toDate ? <><LocalDateDisplay value={run.fromDate} /> — <LocalDateDisplay value={run.toDate} /></> : t("intelligence.periodUnavailable")}</TableCell>
                  <TableCell>{run.asOfDate ? <LocalDateDisplay value={run.asOfDate} /> : "—"}</TableCell>
                  <TableCell>{run.branchId ? outlet?.branches?.find((item) => item.id === run.branchId)?.name ?? t("intelligence.branchScopeUnavailable") : t("intelligence.allAuthorizedBranches")}</TableCell>
                  <TableCell>{t(`intelligence.status.${run.status}`, { defaultValue: t("intelligence.status.unknown") })}</TableCell>
                  <TableCell>{run.completedAt ? <DateTimeDisplay value={run.completedAt} type="datetime" /> : <DateTimeDisplay value={run.requestedAt} type="datetime" />}
                    {run.status === "Completed" && <Button size="compact" variant="tertiary" onPress={() => { mutation.reset(); setSelectedRecommendation(null); updateParams(setParams, { runId: run.id, view: null }); }}>{t("intelligence.openSavedResult")}</Button>}
                  </TableCell>
                </TableRow>)}</TableBody></Table>
                {pageControls(historyRuns.length)}
                {history.hasNextPage && safeTablePage + 1 >= pageCount && <Button variant="secondary" size="compact" isLoading={history.isFetchingNextPage} onPress={() => void history.fetchNextPage()}>{t("intelligence.moreHistory")}</Button>}
              </>}
          </Surface>
        </TabPanel>}
        </Tabs>
      </> : !shownResult && !allowed["analysis.inventory-intelligence.result.read"]
        ? <Alert variant="info">{t("intelligence.resultNoPermission")}</Alert>
        : !shownResult && !resultQuery.isLoading && <EmptyState title={t("intelligence.noSavedResultTitle")} description={candidateRun && !candidateIsExact ? t("intelligence.compatibilityUnknown") : t("intelligence.noSavedResultDescription")} />}

      {selectedRecommendation && allowed["analysis.inventory-intelligence.evidence.read"] && <Dialog isOpen onOpenChange={(open) => { if (!open) setSelectedRecommendation(null); }} title={recommendationRuleLabel(selectedRecommendation)} description={selectedRecommendation.subjectLabel ?? undefined} size="large">
        <div style={{ display: "grid", gap: "0.75rem" }}>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <strong>{priorityLabel(selectedRecommendation.priority)}</strong><span>· {t(`intelligence.status.${selectedRecommendation.status}`, { defaultValue: t("intelligence.status.unknown") })}</span>
            <span>· {t("intelligence.responsibleFunction")}: {recommendationOwner(selectedRecommendation.ownerFunction)}</span>
          </div>
          <p style={{ margin: 0, lineHeight: 1.6 }}>{isArabic ? selectedRecommendation.explanation : selectedRecommendation.explanationEn ?? t("intelligence.recommendationExplanationUnavailable")}</p>
          <Surface title={t("intelligence.nextStepTitle")} padding="compact" variant="subtle"><p style={{ margin: 0 }}>{recommendationAction(selectedRecommendation)}</p></Surface>
          {selectedRecommendation.quantity != null && selectedRecommendation.unitCode && <p style={{ margin: 0 }}>{t("intelligence.observedQuantity")}: <QuantityDisplay value={{ value: String(selectedRecommendation.quantity), unitOfMeasure: selectedRecommendation.unitCode }} /></p>}
          {selectedRecommendation.amount != null && selectedRecommendation.currency && canReadValue && <p style={{ margin: 0 }}>{t("intelligence.observedAmount")}: <MoneyDisplay value={{ amount: String(selectedRecommendation.amount), currency: selectedRecommendation.currency }} /></p>}
          {allowed["analysis.inventory-intelligence.evidence.read"] && <section aria-label={t("intelligence.evidenceTitle")}>
            <h3>{t("intelligence.evidenceTitle")}</h3>
            {evidence.isLoading ? <LoadingState message={t("intelligence.loadingEvidence")} />
              : evidence.isError ? <ErrorState title={t("intelligence.evidenceErrorTitle")} message={t("intelligence.evidenceErrorDescription")} onRetry={() => void evidence.refetch()} />
                : linkedEvidence.length === 0 ? <EmptyState title={t("intelligence.evidenceUnavailableTitle")} description={t("intelligence.evidenceUnavailableDescription")} />
                  : linkedEvidence.map((item, index) => <div key={`${item.sourceType}|${item.sourceItemId}|${index}`} style={{ borderBlockStart: "1px solid var(--color-border-default)", paddingBlock: "0.65rem" }}>
                    <strong>{t(`intelligence.evidenceTypes.${item.evidenceType}`, { defaultValue: t("intelligence.evidenceTypes.other") })}</strong>
                    {item.sourceReference && <p>{t("intelligence.sourceReferenceLabel")}: <bdi>{evidenceSourceReference(item)}</bdi></p>}
                    {item.warehouseLabel && <p>{item.warehouseLabel}</p>}
                    <p>{isArabic ? item.explanation : item.explanationEn ?? t("intelligence.evidenceExplanationUnavailable")}</p>
                    {item.dueDate && <p>{t("intelligence.evidenceDate")}: <LocalDateDisplay value={item.dueDate} /></p>}
                    {item.quantity != null && item.unitCode && <p>{t("intelligence.observedQuantity")}: <QuantityDisplay value={{ value: String(item.quantity), unitOfMeasure: item.unitCode }} /></p>}
                  </div>)}
            {evidence.hasNextPage && <Button variant="secondary" isLoading={evidence.isFetchingNextPage} onPress={() => void evidence.fetchNextPage()}>{t("intelligence.moreEvidence")}</Button>}
          </section>}
          {canOpenInventoryRuleRoute(selectedRecommendation.ruleCode, can) && recommendationDestination(selectedRecommendation.ruleCode) && <Link to={recommendationDestination(selectedRecommendation.ruleCode)!} className="ui-link">{t("intelligence.openWorkflow")}</Link>}
          {allowed["analysis.inventory-intelligence.recommendation.review"] && ["Pending", "Open"].includes(selectedRecommendation.status) && <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <Button variant="primary" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: selectedRecommendation.id, decision: "Accepted", expectedVersion: selectedRecommendation.version })}>{t("intelligence.reviewAccept")}</Button>
            <Button variant="secondary" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: selectedRecommendation.id, decision: "Deferred", expectedVersion: selectedRecommendation.version })}>{t("intelligence.reviewDefer")}</Button>
            <Button variant="tertiary" isDisabled={reviewMutation.isPending} onPress={() => reviewMutation.mutate({ recommendationId: selectedRecommendation.id, decision: "Rejected", expectedVersion: selectedRecommendation.version })}>{t("intelligence.reviewReject")}</Button>
          </div>}
        </div>
      </Dialog>}

      {historyRuns.length > 0 && allowed["analysis.inventory-intelligence.result.read"] && candidateRun && !candidateIsExact && !runIdFromUrl && <Alert variant="info" title={t("intelligence.compatibilityTitle")}>{t("intelligence.compatibilityUnknown")}</Alert>}
      <span hidden data-request-signature={requestSignature} />
    </main>
  );
}
