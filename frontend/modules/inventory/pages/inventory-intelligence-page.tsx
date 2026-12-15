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
import { catalogApi, type ResolvedVariantIdentity } from "../../catalog/public.ts";
import { ar } from "../i18n/ar.ts";
import {
  INVENTORY_METRIC_LABEL_KEYS,
  INVENTORY_RULE_ROUTE,
  INVENTORY_INTELLIGENCE_CODE,
  canOpenInventoryRuleRoute,
  inventoryIntelligenceApi,
  inventoryAnalysisRequestSignature,
  inventoryProjectionIdentity,
  inventoryProductDisplayName,
  inventoryExpiryRecommendationRisk,
  inventoryDaysUntilExpiryAtSnapshot,
  compareInventoryDecimal,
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
type InventoryExpiryFilter = "all" | "expired" | "near-expiry";
const INVENTORY_ANALYSIS_PAGE_SIZE = 10;
const ARIA_SORT_VALUES = { ascending: "ascending", descending: "descending", none: "none" } as const;

function priorityRank(priority: string): number {
  return ({ Critical: 4, High: 3, Medium: 2, Low: 1 } as Readonly<Record<string, number>>)[priority] ?? 0;
}

function valueBarWidth(amount: string | number, maximum: string | number): number {
  const value = Number(amount);
  const max = Number(maximum);
  if (!Number.isFinite(value) || !Number.isFinite(max) || max <= 0 || value <= 0) return 0;
  return Math.min(100, (value / max) * 100);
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
  const requestedExpiryFilter = params.get("risk");
  const activeExpiryFilter: InventoryExpiryFilter = requestedExpiryFilter === "expired" || requestedExpiryFilter === "near-expiry" ? requestedExpiryFilter : "all";
  const [productSearch, setProductSearch] = useState("");
  const [categoryFilter, setCategoryFilter] = useState("all");
  const [tablePage, setTablePage] = useState(0);
  const [valueSharePage, setValueSharePage] = useState(0);
  const [expandedAvailabilityRows, setExpandedAvailabilityRows] = useState<ReadonlySet<string>>(() => new Set());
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
  const permissionFingerprint = [...ANALYSIS_PERMISSIONS, "inventory.stock.read", "inventory.cost.read", "inventory.valuation.read", "catalog.product.read",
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
  const recommendationsList = recommendations.data ?? [];
  const presentationProductVariantIds = [...new Set([
    ...(projections?.availability.map((row) => row.productVariantId) ?? []),
    ...(projections?.movement.map((row) => row.productVariantId) ?? []),
    ...(projections?.productValues.map((row) => row.productVariantId) ?? []),
    ...(projections?.lotRisks.map((row) => row.productVariantId) ?? []),
    ...(projections?.operationalRisks.map((row) => row.productVariantId) ?? []),
    ...recommendationsList.map((item) => item.productVariantId).filter((id): id is string => Boolean(id))
  ])].sort().slice(0, 500);
  const localizedProductNamesQuery = useQuery({
    queryKey: ["inventory", "intelligence", "localized-product-names", tenantId, legalEntityId, actorId, branchId ?? "all", permissionFingerprint, presentationProductVariantIds],
    queryFn: () => catalogApi.resolveBatch(presentationProductVariantIds, legalEntityId),
    enabled: Boolean(displayCompleted && projections && can("catalog.product.read") && presentationProductVariantIds.length),
    staleTime: 300_000,
    retry: false
  });
  const localizedProductNames = useMemo(() => new Map((localizedProductNamesQuery.data ?? []).map((item: ResolvedVariantIdentity) => [item.variantId, item])), [localizedProductNamesQuery.data]);
  const metrics = (details?.metrics ?? []).filter((metric) => metric.code !== "carrying-value" || canReadValue);
  const isArabic = i18n.language.startsWith("ar");
  const normalizedProductSearch = productSearch.trim().toLocaleLowerCase(i18n.language);
  const productLabel = (productVariantId: string | null | undefined, fallback: string) => {
    const product = productVariantId ? localizedProductNames.get(productVariantId) : undefined;
    return inventoryProductDisplayName(product, fallback, i18n.language);
  };
  const matchesProductSearch = (productVariantId: string | null | undefined, fallback: string) =>
    !normalizedProductSearch || productLabel(productVariantId, fallback).toLocaleLowerCase(i18n.language).includes(normalizedProductSearch) ||
      fallback.toLocaleLowerCase(i18n.language).includes(normalizedProductSearch);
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
  const projectionAvailabilityRows = projections?.availability.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && matchesProductSearch(row.productVariantId, row.productLabel))
    .sort((left, right) => (right.uncoveredDemandPercentage ?? -1) - (left.uncoveredDemandPercentage ?? -1) ||
      productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language) || left.unitCode.localeCompare(right.unitCode, i18n.language)) ?? [];
  const demandCandidatesInScope = (projections?.availability ?? [])
    .filter((row) => row.confirmedDemandQuantity !== null && Number(row.confirmedDemandQuantity) > 0 &&
      row.uncoveredDemandQuantity !== null && (categoryFilter === "all" || row.categoryId === categoryFilter) &&
      matchesProductSearch(row.productVariantId, row.productLabel));
  const demandRowsInScope = demandCandidatesInScope.filter((row) => row.coveredDemandQuantity !== null && row.coveredDemandQuantity !== undefined &&
      row.coveredDemandPercentage !== null && row.coveredDemandPercentage !== undefined &&
      row.uncoveredDemandPercentage !== null && row.uncoveredDemandPercentage !== undefined);
  const demandCoverageRows = demandRowsInScope
    .sort((left, right) => Number(right.uncoveredDemandPercentage) - Number(left.uncoveredDemandPercentage) ||
      productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language) || left.unitCode.localeCompare(right.unitCode, i18n.language))
    .slice(0, 5);
  const demandCoverageUnavailableForSavedResult = demandRowsInScope.length === 0 && demandCandidatesInScope.length > 0;
  const projectionMovementRows = projections?.movement.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && matchesProductSearch(row.productVariantId, row.productLabel))
    .sort((left, right) => (left.coverageDays ?? Number.POSITIVE_INFINITY) - (right.coverageDays ?? Number.POSITIVE_INFINITY) || left.unitCode.localeCompare(right.unitCode, i18n.language) ||
      productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language)) ?? [];
  const projectionValueRows = canReadValue ? projections?.productValues.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) && matchesProductSearch(row.productVariantId, row.productLabel))
    .sort((left, right) => left.currencyCode.localeCompare(right.currencyCode) || compareInventoryDecimal(String(right.carryingValue), String(left.carryingValue)) || productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language)) ?? [] : [];
  const projectionCategoryRows = canReadValue ? projections?.categoryValues.filter((row) => categoryFilter === "all" || row.categoryId === categoryFilter) ?? [] : [];
  const projectionValueGroups = [...new Set(projectionValueRows.map((row) => row.currencyCode))].map((currencyCode) => ({
    currencyCode,
    rows: projectionValueRows.filter((row) => row.currencyCode === currencyCode)
      .sort((left, right) => compareInventoryDecimal(String(right.carryingValue), String(left.carryingValue)) ||
        productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language))
  }));
  const projectionCategoryGroups = [...new Set(projectionCategoryRows.map((row) => row.currencyCode))].map((currencyCode) => ({
    currencyCode,
    rows: projectionCategoryRows.filter((row) => row.currencyCode === currencyCode)
      .sort((left, right) => compareInventoryDecimal(String(right.carryingValue), String(left.carryingValue)) ||
        left.categoryLabel.localeCompare(right.categoryLabel, i18n.language))
  }));
  const projectionLotRisks = projections?.lotRisks.filter((row) => (categoryFilter === "all" || row.categoryId === categoryFilter) &&
    (activeExpiryFilter === "all" || row.risk === (activeExpiryFilter === "expired" ? "Expired" : "NearExpiry")) && matchesProductSearch(row.productVariantId, row.productLabel))
    .sort((left, right) => left.risk.localeCompare(right.risk) || left.expiresOn.localeCompare(right.expiresOn) || productLabel(left.productVariantId, left.productLabel).localeCompare(productLabel(right.productVariantId, right.productLabel), i18n.language)) ?? [];
  const projectionOperationalRisks = projections?.operationalRisks.filter((row) => matchesProductSearch(row.productVariantId, row.productLabel)) ?? [];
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
    updateParams(setParams, { view: key === "overview" ? null : String(key), risk: String(key) === "risks" ? params.get("risk") : null });
  };
  const changeExpiryView = (risk: InventoryExpiryFilter) => {
    setTablePage(0);
    updateParams(setParams, { view: "risks", risk: risk === "all" ? null : risk });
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
    if (recommendation.ruleCode === "expiry.review") {
      const expiryRisk = inventoryExpiryRecommendationRisk(recommendation, projections?.lotRisks);
      return t(expiryRisk === "Expired" ? "intelligence.expiredExpiryReview" : expiryRisk === "NearExpiry" ? "intelligence.nearExpiryExpiryReview" : "intelligence.genericExpiryReview");
    }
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
  const expiryRelativeLabel = (expiresOn: string) => {
    const days = details ? inventoryDaysUntilExpiryAtSnapshot(expiresOn, details.snapshotDate) : null;
    if (days === null) return "—";
    if (days > 0) return t("intelligence.daysRemaining", { count: days });
    if (days < 0) return t("intelligence.daysOverdue", { count: Math.abs(days) });
    return t("intelligence.expiredOnSnapshot");
  };
  const displayedQuantityPrecision = (quantity: string | number) => {
    const fraction = String(quantity).split(".")[1] ?? "";
    return Math.min(8, fraction.replace(/0+$/, "").length);
  };
  const recommendationCard = (recommendation: InventoryAnalysisRecommendation, compact = false) => {
    const destination = canOpenInventoryRuleRoute(recommendation.ruleCode, can) ? recommendationDestination(recommendation.ruleCode) : undefined;
    return <article key={recommendation.id} data-testid="inventory-recommendation-card" className={`inventory-intelligence-recommendation${compact ? " inventory-intelligence-recommendation--compact" : ""}`} style={{ borderInlineStartColor: recommendation.priority === "Critical" ? "#b91c1c" : recommendation.priority === "High" ? "#c2410c" : "#2563eb" }}>
      <div className="inventory-intelligence-recommendation-heading">
        <div className="inventory-intelligence-recommendation-main">
          <h3>{recommendationRuleLabel(recommendation)}</h3>
          {recommendation.subjectLabel && <p className="inventory-intelligence-recommendation-product"><bdi>{productLabel(recommendation.productVariantId, recommendation.subjectLabel)}</bdi></p>}
        </div>
        <div className="inventory-intelligence-recommendation-state">
          <span className={`inventory-intelligence-priority inventory-intelligence-priority--${recommendation.priority.toLowerCase()}`}>{priorityLabel(recommendation.priority)}</span>
          <span className="inventory-intelligence-recommendation-status">{t(`intelligence.status.${recommendation.status}`, { defaultValue: t("intelligence.status.unknown") })}</span>
        </div>
      </div>
      {!compact && <p className="inventory-intelligence-recommendation-explanation">{isArabic ? recommendation.explanation : recommendation.explanationEn ?? t("intelligence.recommendationExplanationUnavailable")}</p>}
      <div className="inventory-intelligence-recommendation-context">
        <span><strong>{t("intelligence.responsibleFunction")}:</strong> {recommendationOwner(recommendation.ownerFunction)}</span>
        {recommendation.quantity != null && recommendation.unitCode && <span><strong>{t("intelligence.observedQuantity")}:</strong> <QuantityDisplay value={{ value: String(recommendation.quantity), unitOfMeasure: recommendation.unitCode }} /></span>}
        {recommendation.amount != null && recommendation.currency && canReadValue && <span className="inventory-intelligence-recommendation-exposure"><strong>{t("intelligence.observedAmount")}:</strong> <MoneyDisplay value={{ amount: String(recommendation.amount), currency: recommendation.currency }} /></span>}
      </div>
      <div className="inventory-intelligence-recommendation-actions">
        <span className="inventory-intelligence-recommendation-action-label"><strong>{t("intelligence.nextStepTitle")}:</strong> {recommendationAction(recommendation)}</span>
      </div>
      {(allowed["analysis.inventory-intelligence.evidence.read"] || destination) && <div className="inventory-intelligence-recommendation-buttons">
        {allowed["analysis.inventory-intelligence.evidence.read"] && <Button size="compact" variant="secondary" onPress={() => setSelectedRecommendation(recommendation)}>{t("intelligence.openDetails")}</Button>}
        {destination && <Link to={destination} className="ui-link">{t("intelligence.openWorkflow")}</Link>}
      </div>}
    </article>;
  };
  const overviewExceptionRow = (recommendation: InventoryAnalysisRecommendation) => {
    const destination = canOpenInventoryRuleRoute(recommendation.ruleCode, can) ? recommendationDestination(recommendation.ruleCode) : undefined;
    return <li key={recommendation.id} className="inventory-intelligence-exception-row" data-testid="inventory-intelligence-exception-row">
      <div className="inventory-intelligence-exception-main">
        <strong>{recommendationRuleLabel(recommendation)}</strong>
        {recommendation.subjectLabel && <span className="inventory-intelligence-exception-product"><bdi>{productLabel(recommendation.productVariantId, recommendation.subjectLabel)}</bdi></span>}
        <span className="inventory-intelligence-exception-next-step">{recommendationAction(recommendation)}</span>
      </div>
      <div className="inventory-intelligence-exception-actions">
        <span className={`inventory-intelligence-priority inventory-intelligence-priority--${recommendation.priority.toLowerCase()}`}>{priorityLabel(recommendation.priority)}</span>
        {allowed["analysis.inventory-intelligence.evidence.read"] && <Button size="compact" variant="secondary" onPress={() => setSelectedRecommendation(recommendation)}>{t("intelligence.openDetails")}</Button>}
        {destination && <Link to={destination} className="ui-link">{t("intelligence.openWorkflow")}</Link>}
      </div>
    </li>;
  };
  return (
    <main className="inventory-intelligence-page" style={{ display: "grid", gap: "0.8rem", padding: "1rem", minWidth: 0 }} data-testid="inventory-intelligence-page">
      <header className="inventory-intelligence-header">
        <div className="inventory-intelligence-header-main">
          <h1 className="inventory-intelligence-title">{t("intelligence.title")}</h1>
          <div className="inventory-intelligence-run-meta">
            <span data-testid="inventory-analysis-completeness" style={{ color: completenessTone, fontWeight: 700 }}>{completenessLabel}</span>
            {shownResult && <span className="inventory-intelligence-last-run">{t("intelligence.lastSuccessfulAnalysis")}: <DateTimeDisplay value={shownResult.publishedAt} type="datetime" /></span>}
            {details && <span className="inventory-intelligence-period">{t("intelligence.snapshotDate")} <LocalDateDisplay value={details.snapshotDate} /> · {t("intelligence.periodMeaning")} <LocalDateDisplay value={details.activityFrom} /> — <LocalDateDisplay value={details.activityTo} /></span>}
          </div>
        </div>
        <div className="inventory-intelligence-refresh">
          {displayRunId
            ? <Button variant="secondary" size="compact" aria-label={t("intelligence.refresh")}
                onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">↻</Button>
            : <Button onPress={() => void startAnalysis()} isDisabled={!canSubmit} isLoading={mutation.isPending || activeRun} data-testid="inventory-analysis-run">{t("intelligence.run")}</Button>}
        </div>
      </header>

      <div className="inventory-intelligence-controls" style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
        <details className="inventory-intelligence-control-panel" style={{ flex: "1 1 18rem", border: "1px solid var(--color-border-default)", borderRadius: "0.65rem", background: "#fff", padding: "0.65rem 0.85rem" }}>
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
        {details && <details className="inventory-intelligence-control-panel" style={{ flex: "1 1 18rem", border: "1px solid var(--color-border-default)", borderRadius: "0.65rem", background: "#fff", padding: "0.65rem 0.85rem" }}>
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
          <div className="inventory-intelligence-overview">
            <div className="inventory-intelligence-kpis" data-testid="inventory-intelligence-kpis">
              {projections && <>
                <Button variant="ghost" className="inventory-intelligence-kpi inventory-intelligence-kpi-button inventory-intelligence-kpi--shortage" data-testid="inventory-intelligence-kpi" aria-label={t("intelligence.kpis.uncoveredDemandProducts")} onPress={() => changeView("availability")}>
                  <h2>{t("intelligence.kpis.uncoveredDemandProducts")}</h2>
                  <strong>{projections.summary.productsWithUncoveredDemand.toLocaleString(i18n.language)}</strong>
                </Button>
                <Button variant="ghost" className="inventory-intelligence-kpi inventory-intelligence-kpi-button inventory-intelligence-kpi--nonmoving" data-testid="inventory-intelligence-kpi" aria-label={t("intelligence.kpis.nonmovingProducts")} onPress={() => changeView("movement")}>
                  <h2>{t("intelligence.kpis.nonmovingProducts")}</h2>
                  <strong>{projections.summary.productsWithPositiveStockNoObservedConsumption.toLocaleString(i18n.language)}</strong>
                </Button>
              </>}
              {headlineValue.length > 0 && <Button variant="ghost" className="inventory-intelligence-kpi inventory-intelligence-kpi-button inventory-intelligence-kpi--value" data-testid="inventory-intelligence-kpi" aria-label={t("intelligence.kpis.carryingValue")} onPress={() => changeView("value")}>
                <h2>{t("intelligence.kpis.carryingValue")}</h2>
                <div>{headlineValue.map((metric) => <strong key={metric.currencyCode}><MoneyDisplay value={{ amount: String(metric.amount), currency: metric.currencyCode! }} /></strong>)}</div>
              </Button>}
              {projections && canReadValue && headlineValue.length === 0 && <p className="inventory-intelligence-value-unavailable" data-testid="inventory-intelligence-value-unavailable">{t("intelligence.kpis.valueUnavailable")}</p>}
              {!projections && headlineCountAvailable && <article data-testid="inventory-intelligence-kpi" className="inventory-intelligence-kpi">
                <h2>{t("intelligence.kpis.reviewItems")}</h2>
                <strong>{t("intelligence.kpis.reviewItemsValue", { count: recommendationsList.length })}</strong>
                {shownResult.warnings.some((warning) => warning.startsWith("analysis.inventory_recommendations_bounded:")) && <small>{t("intelligence.kpis.boundedItems")}</small>}
              </article>}
            </div>
            {projections && <div className="inventory-intelligence-signal-chips" data-testid="inventory-intelligence-operational-indicators">
              <Button variant="ghost" className="inventory-intelligence-signal inventory-intelligence-signal--expired" aria-label={`${projections.summary.expiredLotCount} ${t("intelligence.kpis.expiredLotsLabel")}`} onPress={() => changeExpiryView("expired")}><strong>{projections.summary.expiredLotCount.toLocaleString(i18n.language)}</strong> {t("intelligence.kpis.expiredLotsLabel")}</Button>
              <Button variant="ghost" className="inventory-intelligence-signal inventory-intelligence-signal--near-expiry" aria-label={`${projections.summary.nearExpiryLotCount} ${t("intelligence.kpis.nearExpiryLotsLabel")}`} onPress={() => changeExpiryView("near-expiry")}><strong>{projections.summary.nearExpiryLotCount.toLocaleString(i18n.language)}</strong> {t("intelligence.kpis.nearExpiryLotsLabel")}</Button>
              <Button variant="ghost" className="inventory-intelligence-signal inventory-intelligence-signal--exception" aria-label={`${projections.summary.materialOperationalExceptionCount} ${t("intelligence.kpis.operationalExceptionsLabel")}`} onPress={() => changeExpiryView("all")}><strong>{projections.summary.materialOperationalExceptionCount.toLocaleString(i18n.language)}</strong> {t("intelligence.kpis.operationalExceptionsLabel")}</Button>
              {canReadValue && projections.summary.nonmovingCarryingValueByCurrency.map((item) => <Button key={item.currencyCode} variant="ghost" className="inventory-intelligence-signal inventory-intelligence-signal--nonmoving-value" onPress={() => changeView("movement")}>{t("intelligence.kpis.nonmovingExposureShort")}: <strong><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></strong></Button>)}
            </div>}
            <div className="inventory-intelligence-overview-grid">
              {projections && <Surface title={t("intelligence.demandCoverageTitle")} description={t("intelligence.demandCoverageDescription")} padding="compact">
                {demandCoverageRows.length === 0 ? <EmptyState title={t(demandCoverageUnavailableForSavedResult ? "intelligence.demandCoverageOlderResultTitle" : "intelligence.demandCoverageUnavailableTitle")} description={t(demandCoverageUnavailableForSavedResult ? "intelligence.demandCoverageOlderResultDescription" : "intelligence.demandCoverageUnavailableDescription")} /> : <div style={{ display: "grid", gap: "0.7rem" }} data-testid="inventory-demand-coverage-comparison">
                  <div aria-hidden="true" style={{ display: "flex", flexWrap: "wrap", gap: "0.8rem", color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>
                    <span><i style={{ display: "inline-block", width: ".7rem", height: ".7rem", borderRadius: "2px", background: "#166534", marginInlineEnd: ".35rem" }} />{t("intelligence.demandCoveredLegend")}</span>
                    <span><i style={{ display: "inline-block", width: ".7rem", height: ".7rem", borderRadius: "2px", background: "#c2410c", marginInlineEnd: ".35rem" }} />{t("intelligence.demandUncoveredLegend")}</span>
                  </div>
                  {demandCoverageRows.map((row) => {
                    const uncovered = Number(row.uncoveredDemandQuantity);
                    const coveredPercent = Number(row.coveredDemandPercentage);
                    const uncoveredPercent = Number(row.uncoveredDemandPercentage);
                    const formatPercent = (value: number) => new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 1 }).format(value);
                    return <div key={inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode)} className="inventory-intelligence-coverage-row">
                      <div className="inventory-intelligence-coverage-heading">
                        <strong><bdi>{productLabel(row.productVariantId, row.productLabel)}</bdi></strong>
                        <span><bdi>{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</bdi> · <bdi>{row.unitCode}</bdi></span>
                        {row.demandStatus === "Partial" && <span className="inventory-intelligence-partial-badge">{t("intelligence.demandCoveragePartial")}</span>}
                      </div>
                      <div role="img" aria-label={t("intelligence.demandCoverageAccessible", { covered: `${row.coveredDemandQuantity} ${row.unitCode}`, uncovered: `${uncovered} ${row.unitCode}`, coveredPercent: `${formatPercent(coveredPercent)}%`, uncoveredPercent: `${formatPercent(uncoveredPercent)}%` })}
                        className="inventory-intelligence-coverage-bar">
                        {coveredPercent > 0 && <span aria-hidden="true" style={{ width: `${coveredPercent}%`, background: "#166534" }} />}
                        {uncoveredPercent > 0 && <span aria-hidden="true" style={{ width: `${uncoveredPercent}%`, background: "#c2410c" }} />}
                      </div>
                      <div className="inventory-intelligence-coverage-values">
                        <span className="inventory-intelligence-coverage-covered"><strong>{t("intelligence.demandCoveredPercent", { percent: `${formatPercent(coveredPercent)}%` })}</strong> · <QuantityDisplay hideUnit value={{ value: String(row.coveredDemandQuantity), unitOfMeasure: row.unitCode }} /></span>
                        <span className="inventory-intelligence-coverage-uncovered"><strong>{t("intelligence.demandUncoveredPercent", { percent: `${formatPercent(uncoveredPercent)}%` })}</strong> · <QuantityDisplay hideUnit value={{ value: String(uncovered), unitOfMeasure: row.unitCode }} /></span>
                      </div>
                    </div>;
                  })}
                </div>}
              </Surface>}
              <Surface title={t("intelligence.resultTitle")} description={t("intelligence.overviewPriorityDescription")} padding="compact">
                {allowed["analysis.inventory-intelligence.recommendation.read"] ? recommendations.isLoading ? <LoadingState message={t("intelligence.loadingRecommendations")} />
                  : recommendations.isError ? <ErrorState title={t("intelligence.recommendationsErrorTitle")} message={t("intelligence.recommendationsErrorDescription")} onRetry={() => void recommendations.refetch()} />
                  : overviewRecommendations.length === 0 ? <EmptyState title={t("intelligence.noRecommendationsTitle")} description={t("intelligence.noRecommendationsDescription")} />
                  : <><ul className="inventory-intelligence-exception-list">{overviewRecommendations.map(overviewExceptionRow)}</ul>
                      {sortedRecommendations.length > overviewRecommendations.length && <Button variant="secondary" size="compact" onPress={() => changeView("recommendations")}>{t("intelligence.views.allRecommendations")}</Button>}</>
                  : <Alert variant="info">{t("intelligence.recommendationsNoPermission")}</Alert>}
              </Surface>
            </div>
            {reviewMutation.isError && <Alert variant="danger" title={t("intelligence.reviewFailedTitle")}>{t("intelligence.reviewFailedDescription")}</Alert>}
          </div>
        </TabPanel>
        <TabPanel id="availability">
          <Surface title={t("intelligence.availabilityTitle")} description={t(categoryFilter === "all" ? "intelligence.availabilityDescription" : "intelligence.categoryAvailabilityDescription")}>
            {presentationFilters(true)}
            {projections ? projectionAvailabilityRows.length === 0 ? noProjectionRowsState() : <div className="inventory-intelligence-table-scroll" role="region" aria-label={t("intelligence.availabilityTable")} tabIndex={0}><Table density="compact" aria-label={t("intelligence.availabilityTable")} className="inventory-intelligence-availability-table" style={{ minWidth: "760px" }}>
              <colgroup><col style={{ width: "38%" }} /><col style={{ width: "14%" }} /><col style={{ width: "15%" }} /><col style={{ width: "17%" }} /><col style={{ width: "16%" }} /></colgroup>
              <TableHeader><TableRow>
                <TableHead>{t("intelligence.productColumn")}</TableHead>
                <TableHead align="end">{t("intelligence.freeStockColumn")}</TableHead>
                <TableHead align="end">{t("intelligence.confirmedDemandColumn")}</TableHead>
                <TableHead align="end">{t("intelligence.uncoveredDemandColumn")}</TableHead>
                <TableHead>{t("intelligence.reviewAction")}</TableHead>
              </TableRow></TableHeader>
              <TableBody>{pageSlice(projectionAvailabilityRows).map((row) => {
                const rowIdentity = inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode);
                const isExpanded = expandedAvailabilityRows.has(rowIdentity);
                const review = sortedRecommendations.find((item) => item.productVariantId === row.productVariantId
                  && ["shortage.review", "purchase.need.review"].includes(item.ruleCode));
                return <React.Fragment key={rowIdentity}>
                  <TableRow>
                    <TableCell className="inventory-intelligence-availability-product">
                      <strong><bdi>{productLabel(row.productVariantId, row.productLabel)}</bdi></strong>
                      <span className="inventory-intelligence-uom"><bdi>{row.unitCode}</bdi></span>
                      <Button size="compact" variant="ghost" aria-expanded={isExpanded} aria-controls={`inventory-availability-details-${rowIdentity}`}
                        onPress={() => setExpandedAvailabilityRows((current) => { const next = new Set(current); if (next.has(rowIdentity)) next.delete(rowIdentity); else next.add(rowIdentity); return next; })}>
                        {t(isExpanded ? "intelligence.hideAvailabilityDetails" : "intelligence.showAvailabilityDetails")}
                      </Button>
                    </TableCell>
                    <TableCell className="inventory-intelligence-quantity-cell" align="end"><QuantityDisplay hideUnit value={{ value: String(row.freeQuantity), unitOfMeasure: row.unitCode }} /></TableCell>
                    <TableCell className="inventory-intelligence-quantity-cell" align="end">{row.confirmedDemandQuantity === null ? "—" : <QuantityDisplay hideUnit value={{ value: String(row.confirmedDemandQuantity), unitOfMeasure: row.unitCode }} />}</TableCell>
                    <TableCell className="inventory-intelligence-quantity-cell" align="end">{row.uncoveredDemandQuantity === null ? "—" : <QuantityDisplay hideUnit value={{ value: String(row.uncoveredDemandQuantity), unitOfMeasure: row.unitCode }} />}</TableCell>
                    <TableCell>{review ? <Button size="compact" variant="secondary" onPress={() => setSelectedRecommendation(review)}>{t("intelligence.reviewShortage")}</Button> : "—"}</TableCell>
                  </TableRow>
                  {isExpanded && <TableRow className="inventory-intelligence-availability-details-row"><TableCell colSpan={5}>
                    <div id={`inventory-availability-details-${rowIdentity}`} className="inventory-intelligence-availability-details">
                      <span><strong>{t("intelligence.warehouseColumn")}:</strong> {row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</span>
                      <span><strong>{t("intelligence.physicalStockColumn")}:</strong> <QuantityDisplay hideUnit value={{ value: String(row.physicalQuantity), unitOfMeasure: row.unitCode }} /></span>
                      <span><strong>{t("intelligence.reservedStockColumn")}:</strong> <QuantityDisplay hideUnit value={{ value: String(row.reservedQuantity), unitOfMeasure: row.unitCode }} /></span>
                      <span><strong>{t("intelligence.openSupplyColumn")}:</strong> {row.openSupplyQuantity === null ? "—" : <QuantityDisplay hideUnit value={{ value: String(row.openSupplyQuantity), unitOfMeasure: row.unitCode }} />}</span>
                      <span><strong>{t("intelligence.demandCoverageState")}:</strong> {t(`intelligence.demand${row.demandStatus}`)}</span>
                    </div>
                  </TableCell></TableRow>}
                </React.Fragment>;
              })}</TableBody>
            </Table></div> : availabilityRowsArray.length === 0 ? <EmptyState title={t("intelligence.noFactsTitle")} description={t("intelligence.noFactsDescription")} /> : <Table density="compact" aria-label={t("intelligence.availabilityTable")}>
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
          </Surface>
        </TabPanel>
        <TabPanel id="movement">
          <Surface title={t("intelligence.movementTitle")} description={t("intelligence.movementDescription")}>
            {presentationFilters(true)}
            {projections ? projectionMovementRows.length === 0 ? noProjectionRowsState() : <><div className="inventory-intelligence-table-scroll" role="region" aria-label={t("intelligence.movementTitle")} tabIndex={0}><Table density="compact" aria-label={t("intelligence.movementTitle")} className="inventory-intelligence-movement-table" style={{ minWidth: "1120px" }}><colgroup><col style={{ width: "19rem" }} /><col style={{ width: "5.5rem" }} /><col style={{ width: "13rem" }} /><col style={{ width: "8rem" }} /><col style={{ width: "8rem" }} /><col style={{ width: "9rem" }} /><col style={{ width: "10rem" }} /><col style={{ width: "8rem" }} /><col style={{ width: "10rem" }} /></colgroup><TableHeader><TableRow>{(["productColumn", "unitColumn", "warehouseColumn", "currentStockColumn", "grossIssuesColumn", "netConsumptionColumn", "lastConsumptionColumn", "coverageColumn", "carryingValueColumn"] as const).map((key) => <TableHead key={key}>{t(`intelligence.${key}`)}</TableHead>)}</TableRow></TableHeader><TableBody>{pageSlice(projectionMovementRows).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, row.scopeKind, row.warehouseId, row.unitCode)}><TableCell className="inventory-intelligence-product-cell">{productLabel(row.productVariantId, row.productLabel)}</TableCell><TableCell><bdi>{row.unitCode}</bdi></TableCell><TableCell className="inventory-intelligence-secondary-cell">{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</TableCell><TableCell className="inventory-intelligence-number-cell" align="end"><QuantityDisplay hideUnit decimals={4} value={{ value: String(row.currentStockQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell className="inventory-intelligence-number-cell" align="end"><QuantityDisplay hideUnit decimals={4} value={{ value: String(row.grossIssueQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell className="inventory-intelligence-number-cell" align="end"><QuantityDisplay hideUnit decimals={4} value={{ value: String(row.netEligibleConsumptionQuantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell>{row.lastEligibleConsumptionDate ? <LocalDateDisplay value={row.lastEligibleConsumptionDate} /> : "—"}</TableCell><TableCell className="inventory-intelligence-number-cell" align="end">{row.coverageDays?.toLocaleString(i18n.language, { maximumFractionDigits: 1 }) ?? "—"}</TableCell><TableCell className="inventory-intelligence-number-cell" align="end">{canReadValue && row.carryingValue !== null && row.currencyCode ? <MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /> : "—"}</TableCell></TableRow>)}</TableBody></Table></div>{pageControls(projectionMovementRows.length)}</>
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
                <div className="inventory-intelligence-value-summary" data-testid="inventory-intelligence-value-summary"><h3>{t("intelligence.valueSummaryTitle")}</h3><div>{projections.summary.carryingValueByCurrency.map((item) => <span key={item.currencyCode}><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></span>)}</div></div>
                <section className="inventory-intelligence-concentration" aria-label={t("intelligence.rankedProducts")}>
                  <h3>{t("intelligence.rankedProducts")}</h3>
                  {projectionValueGroups.map((group) => { const maximum = group.rows[0]?.carryingValue ?? 0; return <section key={group.currencyCode} className="inventory-intelligence-concentration-currency" aria-label={`${t("intelligence.rankedProducts")} ${group.currencyCode}`}><h4><bdi>{group.currencyCode}</bdi></h4><ol className="inventory-intelligence-ranked-list">{group.rows.slice(0, 5).map((row, index) => <li key={`${row.productVariantId}|${row.currencyCode}`} className="inventory-intelligence-ranked-row"><span className="inventory-intelligence-ranked-label"><bdi>{index + 1}. {productLabel(row.productVariantId, row.productLabel)}</bdi></span><span className="inventory-intelligence-value-bar" role="img" aria-label={t("intelligence.valueShareFor", { subject: productLabel(row.productVariantId, row.productLabel) })}><span style={{ width: `${valueBarWidth(String(row.carryingValue), String(maximum))}%` }} /></span><strong className="inventory-intelligence-ranked-amount"><MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /></strong></li>)}</ol></section>; })}
                </section>
                <section className="inventory-intelligence-concentration" aria-label={t("intelligence.rankedCategories")}>
                  <h3>{t("intelligence.rankedCategories")}</h3>
                  {projectionCategoryGroups.map((group) => { const maximum = group.rows[0]?.carryingValue ?? 0; return <section key={group.currencyCode} className="inventory-intelligence-concentration-currency" aria-label={`${t("intelligence.rankedCategories")} ${group.currencyCode}`}><h4><bdi>{group.currencyCode}</bdi></h4><ol className="inventory-intelligence-ranked-list">{group.rows.slice(0, 5).map((row, index) => <li key={`${row.categoryId}|${row.currencyCode}`} className="inventory-intelligence-ranked-row"><span className="inventory-intelligence-ranked-label"><bdi>{index + 1}. {row.categoryLabel}</bdi></span><span className="inventory-intelligence-value-bar" role="img" aria-label={t("intelligence.valueShareFor", { subject: row.categoryLabel })}><span style={{ width: `${valueBarWidth(String(row.carryingValue), String(maximum))}%` }} /></span><strong className="inventory-intelligence-ranked-amount"><MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /></strong></li>)}</ol></section>; })}
                </section>
                <h3 className="inventory-intelligence-detail-heading">{t("intelligence.valueByProductTitle")}</h3>
                <div className="inventory-intelligence-table-scroll" role="region" aria-label={t("intelligence.valueByProductTitle")} tabIndex={0}><Table density="compact" aria-label={t("intelligence.valueByProductTitle")} className="inventory-intelligence-value-table" style={{ minWidth: "900px" }}><colgroup><col style={{ width: "24rem" }} /><col style={{ width: "18rem" }} /><col style={{ width: "9rem" }} /><col style={{ width: "13rem" }} /></colgroup><TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.categoryColumn")}</TableHead><TableHead>{t("intelligence.sourceCurrencyColumn")}</TableHead><TableHead align="end">{t("intelligence.carryingValueColumn")}</TableHead></TableRow></TableHeader><TableBody>{pageSlice(projectionValueRows).map((row) => <TableRow key={`product|${row.productVariantId}|${row.currencyCode}`}><TableCell className="inventory-intelligence-product-cell">{productLabel(row.productVariantId, row.productLabel)}</TableCell><TableCell className="inventory-intelligence-secondary-cell">{row.categoryLabel ?? "—"}</TableCell><TableCell><bdi>{row.currencyCode}</bdi></TableCell><TableCell className="inventory-intelligence-number-cell" align="end"><MoneyDisplay value={{ amount: String(row.carryingValue), currency: row.currencyCode }} /></TableCell></TableRow>)}</TableBody></Table></div>{pageControls(projectionValueRows.length)}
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
            <Select label={t("intelligence.expiryRiskFilterLabel")} selectedKey={activeExpiryFilter}
              onSelectionChange={(key) => changeExpiryView(String(key) as InventoryExpiryFilter)}
              options={[{ id: "all", label: t("intelligence.expiryRiskFilterAll") }, { id: "expired", label: t("intelligence.expiryRiskFilterExpired") }, { id: "near-expiry", label: t("intelligence.expiryRiskFilterNear") }]} />
            {projections ? <>
              <p className="inventory-intelligence-snapshot-note">{t("intelligence.expirySnapshotNote")} <LocalDateDisplay value={details.snapshotDate} /></p>
              {(["Expired", "NearExpiry"] as const).map((risk) => {
                const rows = projectionLotRisks.filter((item) => item.risk === risk);
                const title = risk === "Expired" ? t("intelligence.expiredLotDetails") : t("intelligence.nearExpiryLotDetails");
                return <section key={risk} style={{ marginBlockEnd: "1rem" }}>
                  <h3>{title}</h3>
                  {rows.length === 0 ? <p>{t("intelligence.noRiskRows")}</p> : <div className="inventory-intelligence-table-scroll" role="region" aria-label={title} tabIndex={0}><Table density="compact" aria-label={title} className="inventory-intelligence-risk-table" style={{ minWidth: "960px" }}>
                    <colgroup><col style={{ width: "190px" }} /><col style={{ width: "150px" }} /><col style={{ width: "150px" }} /><col style={{ width: "120px" }} /><col style={{ width: "110px" }} /><col style={{ width: "160px" }} /><col style={{ width: "120px" }} /></colgroup>
                    <TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.riskLotNumber")}</TableHead><TableHead>{t("intelligence.warehouseColumn")}</TableHead><TableHead>{t("intelligence.riskQuantity")}</TableHead><TableHead>{t("intelligence.riskExpiryDate")}</TableHead><TableHead>{t("intelligence.riskStateAndTiming")}</TableHead><TableHead>{t("intelligence.reviewAction")}</TableHead></TableRow></TableHeader>
                    <TableBody>{pageSlice(rows).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, "Lot", row.warehouseId, row.unitCode, row.lotId)}>
                      <TableCell className="inventory-intelligence-product-cell">{productLabel(row.productVariantId, row.productLabel)}</TableCell><TableCell className="inventory-intelligence-risk-lot"><bdi>{row.lotNumber ?? "—"}</bdi></TableCell><TableCell className="inventory-intelligence-secondary-cell">{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</TableCell>
                      <TableCell className="inventory-intelligence-number-cell" align="end"><QuantityDisplay decimals={displayedQuantityPrecision(row.quantity)} value={{ value: String(row.quantity), unitOfMeasure: row.unitCode }} /></TableCell>
                      <TableCell><LocalDateDisplay value={row.expiresOn} /></TableCell><TableCell><div className="inventory-intelligence-risk-status-timing"><span className={`inventory-intelligence-risk-state inventory-intelligence-risk-state--${row.risk.toLowerCase()}`}>{row.risk === "Expired" ? t("intelligence.expiredExpiryReview") : t("intelligence.nearExpiryExpiryReview")}</span><span className="inventory-intelligence-risk-relative-time">{expiryRelativeLabel(row.expiresOn)}</span></div></TableCell>
                      <TableCell>{(() => { const recommendation = expiryRecommendations.find((item) => item.lotId === row.lotId && item.productVariantId === row.productVariantId); const destination = canOpenInventoryRuleRoute("expiry.review", can) ? recommendationDestination("expiry.review") : undefined; return <div className="inventory-intelligence-risk-actions">{recommendation && allowed["analysis.inventory-intelligence.evidence.read"] && <Button size="compact" variant="secondary" aria-label={t("intelligence.openRiskDetails", { lot: row.lotNumber ?? row.productLabel })} onPress={() => setSelectedRecommendation(recommendation)}>{t("intelligence.shortReviewAction")}</Button>}{destination && <Link to={destination} className="ui-link">{t("intelligence.openWorkflow")}</Link>}</div>; })()}</TableCell>
                    </TableRow>)}</TableBody>
                  </Table></div>}
                </section>;
              })}
              <h3>{t("intelligence.operationalRiskDetails")}</h3>
              {projectionOperationalRisks.length > 0 ? <div className="inventory-intelligence-table-scroll" role="region" aria-label={t("intelligence.operationalRiskDetails")} tabIndex={0}><Table density="compact" aria-label={t("intelligence.operationalRiskDetails")} className="inventory-intelligence-operational-risk-table" style={{ minWidth: "760px" }}>
                <TableHeader><TableRow><TableHead>{t("intelligence.productColumn")}</TableHead><TableHead>{t("intelligence.warehouseColumn")}</TableHead><TableHead>{t("intelligence.riskStatus")}</TableHead><TableHead align="end">{t("intelligence.riskQuantity")}</TableHead><TableHead>{t("intelligence.unitColumn")}</TableHead></TableRow></TableHeader>
                <TableBody>{pageSlice(projectionOperationalRisks).map((row) => <TableRow key={inventoryProjectionIdentity(row.productVariantId, "Risk", row.warehouseId, row.unitCode, row.lotId)}>
                  <TableCell className="inventory-intelligence-product-cell">{productLabel(row.productVariantId, row.productLabel)}</TableCell><TableCell className="inventory-intelligence-secondary-cell">{row.warehouseLabel ?? t("intelligence.authorizedInventoryScope")}</TableCell><TableCell>{row.kind === "RestrictedStock" ? t("intelligence.riskKinds.RestrictedStock") : row.kind === "NegativeStock" ? t("intelligence.riskKinds.NegativeStock") : row.kind === "RepeatedAdjustment" ? t("intelligence.riskKinds.RepeatedAdjustment") : t("intelligence.riskKinds.InTransit")}</TableCell>
                  <TableCell className="inventory-intelligence-number-cell" align="end"><QuantityDisplay hideUnit decimals={4} value={{ value: String(row.quantity), unitOfMeasure: row.unitCode }} /></TableCell><TableCell><bdi>{row.unitCode}</bdi></TableCell>
                </TableRow>)}</TableBody>
              </Table></div> : <p>{t("intelligence.noRiskRows")}</p>}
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
