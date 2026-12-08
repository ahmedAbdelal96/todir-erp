import React, { useEffect, useMemo, useRef, useState } from "react";
import { useOutletContext, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { ListPage, Surface, type PageHelpContent } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  Spinner,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import {
  DateTimeDisplay,
  LocalDateDisplay,
  MoneyDisplay,
  StatusBadge
} from "../../../components/fields/index.ts";
import { generateKey } from "../../../core/api/http-client.ts";
import {
  useOptionalCapabilities,
  useOptionalLegalEntityContext,
  useOptionalPermissions,
  useOptionalTenantContext,
  useOptionalUserContext
} from "../../../core/runtime/runtime-provider.tsx";
import {
  buildSalesRunRequestSignature,
  classifyRecommendationsState,
  classifySalesAnalysisError,
  classifySalesRunFailureCode,
  classifySourceReliability,
  clearPendingSalesSubmission,
  computePreviousPeriodPreview,
  deduplicateByStableKey,
  getStableEvidenceIdentity,
  readPendingSalesSubmission,
  resolveDimensionLabel,
  resolveSalesBranchScope,
  resolveSalesAnalysisPermissions,
  savePendingSalesSubmission,
  type PendingSalesRunSubmission
} from "../components/sales-intelligence-helpers.ts";
import {
  useCancelSalesAnalysis,
  useResolvedRecommendationEvidence,
  useReviewSalesRecommendation,
  useSalesAnalysisEvidence,
  useSalesAnalysisRecommendations,
  useSalesAnalysisResult,
  useSalesAnalysisRuns,
  useSalesAnalysisStatus,
  useStartSalesAnalysis
} from "../hooks/use-sales-intelligence-queries.ts";
import type {
  AnalysisRecommendation,
  AnalysisRun,
  RecommendationDecision,
  SalesDateBasis
} from "../services/sales-intelligence-api.ts";
import {
  SalesIntelligenceDetailDrawer,
  type SalesIntelligenceDrawerSelection
} from "../features/intelligence/sales-intelligence-detail-drawer.tsx";
import { SalesRecommendationReviewDialog } from "../features/intelligence/sales-recommendation-review-dialog.tsx";

function toIsoDate(date: Date): string {
  return date.toISOString().slice(0, 10);
}

function defaultPeriod(): { readonly fromDate: string; readonly toDate: string } {
  const now = new Date();
  const to = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()));
  const from = new Date(to.getTime() - 29 * 86_400_000);
  return { fromDate: toIsoDate(from), toDate: toIsoDate(to) };
}

type SalesPeriodPreset = "last30" | "currentMonth" | "previousMonth" | "custom";

function dateOnlyToUtc(value: string): Date {
  return new Date(`${value}T00:00:00Z`);
}

function formatBusinessDate(value: string, locale: "ar" | "en"): string {
  const parsed = dateOnlyToUtc(value);
  if (!Number.isFinite(parsed.getTime())) return value;
  return new Intl.DateTimeFormat(locale === "ar" ? "ar-EG-u-nu-latn" : "en-US", {
    day: "numeric",
    month: "short",
    year: "numeric"
  }).format(parsed);
}

function previousMonthPeriod(now = new Date()): { readonly fromDate: string; readonly toDate: string } {
  const year = now.getUTCFullYear();
  const month = now.getUTCMonth();
  const from = new Date(Date.UTC(year, month - 1, 1));
  const to = new Date(Date.UTC(year, month, 0));
  return { fromDate: toIsoDate(from), toDate: toIsoDate(to) };
}

function currentMonthPeriod(now = new Date()): { readonly fromDate: string; readonly toDate: string } {
  const from = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), 1));
  const to = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()));
  return { fromDate: toIsoDate(from), toDate: toIsoDate(to) };
}

function inclusiveRange(fromDate: string, toDateExclusive: string, locale: "ar" | "en"): string {
  const end = dateOnlyToUtc(toDateExclusive);
  end.setUTCDate(end.getUTCDate() - 1);
  return `${formatBusinessDate(fromDate, locale)} — ${formatBusinessDate(toIsoDate(end), locale)}`;
}

function getRunStatusIntent(
  status: AnalysisRun["status"]
): "neutral" | "info" | "success" | "warning" | "danger" {
  switch (status) {
    case "Completed":
      return "success";
    case "Failed":
      return "danger";
    case "Cancelled":
      return "warning";
    case "Running":
      return "info";
    default:
      return "neutral";
  }
}

function getPriorityIntent(priority: string): "danger" | "warning" | "info" | "neutral" {
  switch (priority) {
    case "High":
      return "danger";
    case "Medium":
      return "warning";
    case "Low":
      return "info";
    default:
      return "neutral";
  }
}

function getReviewStatusIntent(status: string): "neutral" | "info" | "success" | "warning" {
  switch (status) {
    case "Accepted":
      return "success";
    case "Deferred":
      return "info";
    case "Rejected":
      return "warning";
    default:
      return "neutral";
  }
}

function getReliabilityIntent(status: string): "success" | "warning" | "danger" {
  if (status === "Complete") return "success";
  if (status === "PartialWithWarnings") return "warning";
  return "danger";
}

function formatPercent(value: string | number | null | undefined): string {
  if (value === null || value === undefined || value === "") return "—";
  const num = Number(value);
  if (!Number.isFinite(num)) return "—";
  return `${num.toFixed(1)}%`;
}

const SALES_ANALYSIS_TABS = ["overview", "channels", "dimensions", "recommendations", "evidence", "history"] as const;
type SalesAnalysisTab = (typeof SALES_ANALYSIS_TABS)[number];

function readSalesAnalysisTab(value: string | null): SalesAnalysisTab {
  return SALES_ANALYSIS_TABS.includes(value as SalesAnalysisTab)
    ? value as SalesAnalysisTab
    : "overview";
}

function readDimensionFilter(value: string | null): "all" | "customer" | "product" | "branch" {
  return value === "customer" || value === "product" || value === "branch" ? value : "all";
}

function readMovementFilter(value: string | null): "all" | "growing" | "declining" {
  return value === "growing" || value === "declining" ? value : "all";
}

export function SalesIntelligencePage(): React.JSX.Element {
  const { t, i18n } = useTranslation("sales");
  const isArabic = i18n.language.startsWith("ar");
  const locale: "ar" | "en" = isArabic ? "ar" : "en";
  const [searchParams, setSearchParams] = useSearchParams();
  const outletCtx = useOutletContext<WorkspaceOutletContext | undefined>();
  const tenantCtx = useOptionalTenantContext();
  const legalEntityCtx = useOptionalLegalEntityContext();
  const userCtx = useOptionalUserContext();
  const capabilities = useOptionalCapabilities();
  const runtimePermissions = useOptionalPermissions();
  const permissionsCtx = outletCtx?.permissions ?? runtimePermissions;

  const tenantId = outletCtx?.tenantId ?? tenantCtx?.tenantId ?? "default-tenant";
  const legalEntityId = outletCtx?.legalEntityId ?? legalEntityCtx?.legalEntityId ?? "";
  const activeBranchId = outletCtx?.branchId ?? null;
  const branchScope = resolveSalesBranchScope(outletCtx?.branches ?? [], legalEntityId, activeBranchId);
  const authorizedBranches = branchScope.authorizedBranches;
  const hasMeaningfulBranchScopeChoice = branchScope.hasMeaningfulChoice;
  const actorId = outletCtx?.userId ?? userCtx?.userId ?? "anonymous";

  const isReadOnlyMode = Boolean(
    capabilities?.getState("analysis") === "ReadOnly" ||
      capabilities?.getState("sales") === "ReadOnly"
  );

  const permList = useMemo(
    () =>
      [
        "analysis.catalog.read",
        "analysis.sales-intelligence.run.create",
        "analysis.sales-intelligence.run.cancel",
        "analysis.sales-intelligence.history.read",
        "analysis.sales-intelligence.result.read",
        "analysis.sales-intelligence.evidence.read",
        "analysis.sales-intelligence.recommendation.read",
        "analysis.sales-intelligence.recommendation.review"
      ].filter((code) => permissionsCtx?.hasPermission(code) ?? false),
    [permissionsCtx]
  );
  const permKey = permList.join("|") || "none";

  const perms = useMemo(
    () => resolveSalesAnalysisPermissions((code) => permissionsCtx?.hasPermission(code) ?? false, isReadOnlyMode),
    [permissionsCtx, isReadOnlyMode]
  );

  const defaults = useMemo(() => defaultPeriod(), []);
  const [fromDate, setFromDate] = useState(defaults.fromDate);
  const [toDate, setToDate] = useState(defaults.toDate);
  const [periodPreset, setPeriodPreset] = useState<SalesPeriodPreset>("last30");
  const [branchScopeMode, setBranchScopeMode] = useState<"all" | "activeBranch">(branchScope.initialMode);
  const [drawerSelection, setDrawerSelection] = useState<SalesIntelligenceDrawerSelection>(null);
  const [reviewTarget, setReviewTarget] = useState<AnalysisRecommendation | null>(null);
  const [pendingSubmission, setPendingSubmission] = useState<PendingSalesRunSubmission | null>(null);
  const [submissionError, setSubmissionError] = useState<unknown>(null);
  const [formValidationMessage, setFormValidationMessage] = useState<string | null>(null);

  const submitLockRef = useRef(false);
  const activeScopeRef = useRef(`${tenantId}|${legalEntityId}|${actorId}|${permKey}`);
  const lastCommittedScopeRef = useRef<string | null>(
    legalEntityId ? `${tenantId}|${legalEntityId}|${actorId}` : null
  );
  const activeRunId = searchParams.get("runId") ?? undefined;
  const activeTab = readSalesAnalysisTab(searchParams.get("tab"));
  const dimensionFilter = readDimensionFilter(searchParams.get("dimension"));
  const movementFilter = readMovementFilter(searchParams.get("movement"));

  const effectiveBranchId = resolveSalesBranchScope(
    authorizedBranches,
    legalEntityId,
    activeBranchId,
    branchScopeMode
  ).effectiveBranchId;

  useEffect(() => {
    const nextScope = `${tenantId}|${legalEntityId}|${actorId}|${permKey}`;
    if (activeScopeRef.current !== nextScope) {
      activeScopeRef.current = nextScope;
    }
    if (!legalEntityId) return;
    const nextEntityScope = `${tenantId}|${legalEntityId}|${actorId}`;
    if (
      lastCommittedScopeRef.current !== null &&
      lastCommittedScopeRef.current !== nextEntityScope
    ) {
      setDrawerSelection(null);
      setReviewTarget(null);
      setSubmissionError(null);
      setFormValidationMessage(null);
      if (activeRunId) {
        const nextParams = new URLSearchParams(searchParams);
        nextParams.delete("runId");
        setSearchParams(nextParams, { replace: true });
      }
    }
    lastCommittedScopeRef.current = nextEntityScope;
  }, [actorId, activeRunId, legalEntityId, permKey, searchParams, setSearchParams, tenantId]);

  useEffect(() => {
    if (!tenantId || !legalEntityId) {
      setPendingSubmission(null);
      return;
    }
    setPendingSubmission(readPendingSalesSubmission(tenantId, legalEntityId, actorId));
  }, [actorId, legalEntityId, tenantId]);

  useEffect(() => {
    if ((!activeBranchId || !hasMeaningfulBranchScopeChoice) && branchScopeMode === "activeBranch") {
      setBranchScopeMode("all");
    }
  }, [activeBranchId, branchScopeMode, hasMeaningfulBranchScopeChoice]);
  const runsQuery = useSalesAnalysisRuns(
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    perms.canReadHistory
  );
  const statusQuery = useSalesAnalysisStatus(
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    Boolean(activeRunId)
  );

  const activeRunStatus = statusQuery.data?.status;
  const isRunCompleted = activeRunStatus === "Completed";

  const resultQuery = useSalesAnalysisResult(
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    Boolean(activeRunId && isRunCompleted && perms.canReadResult)
  );
  const evidenceQuery = useSalesAnalysisEvidence(
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    Boolean(activeRunId && isRunCompleted && perms.canReadEvidence)
  );
  const recommendationsQuery = useSalesAnalysisRecommendations(
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    Boolean(activeRunId && isRunCompleted && perms.canReadRecommendations)
  );

  const startMutation = useStartSalesAnalysis(tenantId, legalEntityId, actorId, permKey);
  const cancelMutation = useCancelSalesAnalysis(tenantId, legalEntityId, actorId, permKey);
  const reviewMutation = useReviewSalesRecommendation(
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey
  );

  const runHistory = useMemo(
    () =>
      deduplicateByStableKey(
        runsQuery.data?.pages.flatMap((p) => p.items) ?? [],
        (r) => r.id
      ),
    [runsQuery.data]
  );

  const loadedEvidence = useMemo(
    () =>
      deduplicateByStableKey(
        evidenceQuery.data?.pages.flatMap((p) => p.items) ?? [],
        getStableEvidenceIdentity
      ),
    [evidenceQuery.data]
  );

  const recommendations = useMemo(
    () =>
      deduplicateByStableKey(
        recommendationsQuery.data ?? [],
        (r) => r.id
      ),
    [recommendationsQuery.data]
  );

  const drawerRecommendation =
    drawerSelection?.kind === "recommendation" ? drawerSelection.item : null;

  const linkedEvidenceQuery = useResolvedRecommendationEvidence(
    drawerRecommendation,
    activeRunId,
    tenantId,
    legalEntityId,
    actorId,
    permKey,
    loadedEvidence,
    Boolean(evidenceQuery.hasNextPage),
    perms.canReadEvidence
  );

  const periodPreview = useMemo(
    () => computePreviousPeriodPreview(fromDate, toDate),
    [fromDate, toDate]
  );

  const selectPeriodPreset = (preset: SalesPeriodPreset) => {
    setPeriodPreset(preset);
    const next = preset === "last30"
      ? defaults
      : preset === "currentMonth"
        ? currentMonthPeriod()
        : preset === "previousMonth"
          ? previousMonthPeriod()
          : null;
    if (next) {
      setFromDate(next.fromDate);
      setToDate(next.toDate);
    }
  };

  const selectRun = (runId: string) => {
    const next = new URLSearchParams(searchParams);
    next.set("runId", runId);
    setSearchParams(next);
  };

  const updateViewParameter = (name: string, value: string, defaultValue: string) => {
    const next = new URLSearchParams(searchParams);
    if (value === defaultValue) next.delete(name);
    else next.set(name, value);
    setSearchParams(next, { replace: true });
  };

  const executeStartRun = async (reuseSubmission?: PendingSalesRunSubmission) => {
    if (submitLockRef.current || startMutation.isPending) return;
    if (!legalEntityId) return;

    const targetFrom = reuseSubmission?.fromDate ?? fromDate;
    const targetTo = reuseSubmission?.toDate ?? toDate;
    const targetBasis: SalesDateBasis = reuseSubmission?.dateBasis ?? "DocumentDate";
    const targetBranch = reuseSubmission ? reuseSubmission.branchId : effectiveBranchId;

    if (!targetFrom || !targetTo || targetTo < targetFrom) {
      setFormValidationMessage(t("intelligence.invalidPeriodMessage"));
      return;
    }

    setFormValidationMessage(null);
    setSubmissionError(null);
    submitLockRef.current = true;

    const scopeAtStart = activeScopeRef.current;
    const idempotencyKey = reuseSubmission?.idempotencyKey ?? generateKey();
    const signature =
      reuseSubmission?.signature ??
      buildSalesRunRequestSignature({
        tenantId,
        legalEntityId,
        branchId: targetBranch ?? null,
        fromDate: targetFrom,
        toDate: targetTo,
        dateBasis: targetBasis
      });

    const saved = savePendingSalesSubmission(tenantId, legalEntityId, actorId, {
      signature,
      idempotencyKey,
      createdAt: new Date().toISOString(),
      legalEntityId,
      branchId: targetBranch ?? null,
      fromDate: targetFrom,
      toDate: targetTo,
      dateBasis: targetBasis
    });

    try {
      const res = await startMutation.mutateAsync({
        request: {
          legalEntityId,
          branchId: targetBranch ?? null,
          code: "sales-intelligence",
          fromDate: targetFrom,
          toDate: targetTo,
          dateBasis: targetBasis,
          pageSize: 50
        },
        idempotencyKey
      });
      if (activeScopeRef.current !== scopeAtStart) return;
      clearPendingSalesSubmission(tenantId, legalEntityId, actorId);
      setPendingSubmission(null);
      selectRun(res.runId);
    } catch (err) {
      if (activeScopeRef.current !== scopeAtStart) return;
      const classified = classifySalesAnalysisError(err);
      setSubmissionError(err);
      if (classified.canRecoverSubmission) {
        setPendingSubmission(saved);
      } else {
        clearPendingSalesSubmission(tenantId, legalEntityId, actorId);
        setPendingSubmission(null);
      }
    } finally {
      submitLockRef.current = false;
    }
  };

  const getChannelLabel = (channel: string): string =>
    t(`intelligence.channels.${channel}`, { defaultValue: channel });

  const getSourceLabel = (source: string): string => {
    const sourceKey =
      source === "invoicing.finalized-receivable"
        ? "invoicingFinalizedReceivable"
        : source === "pos.completed-sales"
          ? "posCompletedSales"
          : "unknown";
    return t(`intelligence.sources.${sourceKey}`);
  };

  const getRuleLabel = (ruleCode: string): string =>
    t(`intelligence.rules.${ruleCode}`, { defaultValue: ruleCode });

  const details = resultQuery.data?.sales ?? null;
  const allWarnings = useMemo(() => {
    const merged = [
      ...(statusQuery.data?.warnings ?? []),
      ...(resultQuery.data?.warnings ?? [])
    ];
    return Array.from(new Set(merged));
  }, [resultQuery.data?.warnings, statusQuery.data?.warnings]);

  const overallReliability = useMemo(
    () => classifySourceReliability(details?.coverage, allWarnings),
    [allWarnings, details?.coverage]
  );

  const recommendationsAvailability = useMemo(
    () => classifyRecommendationsState(details, allWarnings, recommendations.length),
    [allWarnings, details, recommendations.length]
  );

  const filteredDimensions = useMemo(() => {
    const items = details?.dimensions ?? [];
    return items.filter((d) => {
      if (d.dimension === "channel") return false;
      if (dimensionFilter !== "all" && d.dimension !== dimensionFilter) return false;
      const change = Number(d.changeAmount);
      if (movementFilter === "growing" && !(change > 0)) return false;
      if (movementFilter === "declining" && !(change < 0)) return false;
      return true;
    });
  }, [details?.dimensions, dimensionFilter, movementFilter]);

  const classifiedSubmissionError = submissionError
    ? classifySalesAnalysisError(submissionError)
    : null;

  const pageHelp: PageHelpContent = {
    title: t("intelligence.helpTitle"),
    summary: t("intelligence.helpDescription"),
    proTips: [
      t("intelligence.helpTip1"),
      t("intelligence.helpTip2"),
      t("intelligence.helpTip3")
    ]
  };

  const hasAnyAccess =
    perms.canCreateRun ||
    perms.canReadHistory ||
    perms.canReadResult;

  if (!legalEntityId) {
    return (
      <ListPage
        title={t("intelligence.title")}
        subtitle={t("intelligence.subtitle")}
      >
        <LoadingState message={t("common.loading")} />
      </ListPage>
    );
  }

  if (!hasAnyAccess) {
    return (
      <ListPage
        title={t("intelligence.title")}
        subtitle={t("intelligence.subtitle")}
      >
        <ErrorState
          title={t("intelligence.accessDeniedTitle")}
          message={t("intelligence.accessDeniedBody")}
        />
      </ListPage>
    );
  }

  return (
    <ListPage
      title={t("intelligence.title")}
      subtitle={t("intelligence.subtitle")}
      help={pageHelp}
    >
      <div
        data-testid="sales-intelligence-page"
        style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}
      >
        {isReadOnlyMode ? (
          <Alert variant="info" title={t("intelligence.readOnlyTitle")}>
            {t("intelligence.readOnlyBody")}
          </Alert>
        ) : null}

        <Surface
          title={t("intelligence.setupTitle")}
          description={t("intelligence.setupSubtitle")}
        >
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
              <label htmlFor="sales-intel-period-preset" style={{ fontSize: "0.75rem", fontWeight: 600 }}>
                {t("intelligence.periodPresetLabel")}
              </label>
              <select
                id="sales-intel-period-preset"
                data-testid="sales-intel-period-preset"
                aria-label={t("intelligence.periodPresetLabel")}
                value={periodPreset}
                onChange={(event) => selectPeriodPreset(event.target.value as SalesPeriodPreset)}
                style={{
                  alignSelf: "flex-start",
                  minWidth: "12rem",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  background: "var(--color-surface-card)",
                  color: "var(--color-content-primary)"
                }}
              >
                <option value="last30">{t("intelligence.periodPresets.last30")}</option>
                <option value="currentMonth">{t("intelligence.periodPresets.currentMonth")}</option>
                <option value="previousMonth">{t("intelligence.periodPresets.previousMonth")}</option>
                <option value="custom">{t("intelligence.periodPresets.custom")}</option>
              </select>
            </div>

            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))",
                gap: "1rem",
                alignItems: "end"
              }}
            >
              {hasMeaningfulBranchScopeChoice ? <div>
                <label
                  htmlFor="sales-intel-branch-scope"
                  style={{ display: "block", fontSize: "0.75rem", fontWeight: 600, marginBottom: "0.25rem" }}
                >
                  {t("intelligence.branchScopeLabel")}
                </label>
                <select
                  id="sales-intel-branch-scope"
                  value={branchScopeMode}
                  onChange={(e) => setBranchScopeMode(e.target.value as "all" | "activeBranch")}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    background: "var(--color-surface-card)",
                    color: "var(--color-content-primary)"
                  }}
                >
                  <option value="all">{t("intelligence.allAuthorizedBranches")}</option>
                  {activeBranchId ? (
                    <option value="activeBranch">
                      {t("intelligence.activeBranchOption")}
                    </option>
                  ) : null}
                </select>
              </div> : null}

              <div>
                <label
                  htmlFor="sales-intel-from-date"
                  style={{ display: "block", fontSize: "0.75rem", fontWeight: 600, marginBottom: "0.25rem" }}
                >
                  {t("intelligence.fromDateLabel")}
                </label>
                <input
                  id="sales-intel-from-date"
                  type="date"
                  value={fromDate}
                  onChange={(e) => {
                    setPeriodPreset("custom");
                    setFromDate(e.target.value);
                  }}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    background: "var(--color-surface-card)",
                    color: "var(--color-content-primary)"
                  }}
                />
              </div>

              <div>
                <label
                  htmlFor="sales-intel-to-date"
                  style={{ display: "block", fontSize: "0.75rem", fontWeight: 600, marginBottom: "0.25rem" }}
                >
                  {t("intelligence.toDateLabel")}
                </label>
                <input
                  id="sales-intel-to-date"
                  type="date"
                  value={toDate}
                  onChange={(e) => {
                    setPeriodPreset("custom");
                    setToDate(e.target.value);
                  }}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    background: "var(--color-surface-card)",
                    color: "var(--color-content-primary)"
                  }}
                />
              </div>

            </div>

            {periodPreview ? (
              <div
                style={{
                  fontSize: "0.8125rem",
                  color: "var(--color-content-secondary)",
                  padding: "0.625rem 0.875rem",
                  borderRadius: "var(--radius-md)",
                  background: "var(--color-surface-subtle)",
                  border: "1px solid var(--color-border-subtle)"
                }}
              >
                {t("intelligence.comparisonExplanation", {
                  days: periodPreview.dayCount,
                  from: formatBusinessDate(periodPreview.comparisonFrom, locale),
                  to: formatBusinessDate(periodPreview.comparisonTo, locale)
                })}
              </div>
            ) : null}


            {formValidationMessage ? (
              <Alert variant="danger" title={t("intelligence.validationErrorTitle")}>
                {formValidationMessage}
              </Alert>
            ) : null}

            {classifiedSubmissionError ? (
              <Alert variant="danger" title={t("intelligence.submissionErrorTitle")}>
                {t(`intelligence.errors.${classifiedSubmissionError.category}`, {
                  defaultValue: t("intelligence.errors.server")
                })}
              </Alert>
            ) : null}

            {pendingSubmission ? (
              <Alert variant="warning" title={t("intelligence.recoveryTitle")}>
                <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                  <div>
                    {pendingSubmission.persistedToSession
                      ? t("intelligence.recoveryBodyPersisted")
                      : t("intelligence.recoveryBodyMemoryOnly")}
                  </div>
                  <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                    <Button
                      variant="primary"
                      size="compact"
                      disabled={startMutation.isPending}
                      onClick={() => void executeStartRun(pendingSubmission)}
                      data-testid="recover-sales-submission-btn"
                    >
                      {t("intelligence.recoveryAction")}
                    </Button>
                    <Button
                      variant="secondary"
                      size="compact"
                      onClick={() => {
                        clearPendingSalesSubmission(tenantId, legalEntityId, actorId);
                        setPendingSubmission(null);
                      }}
                    >
                      {t("intelligence.discardRecoveryAction")}
                    </Button>
                  </div>
                </div>
              </Alert>
            ) : null}

            <div style={{ display: "flex", alignItems: "center", justifyContent: "flex-end", gap: "0.75rem", flexWrap: "wrap" }}>
              {perms.canCreateRun ? (
                <Button
                  variant="primary"
                  isLoading={startMutation.isPending}
                  disabled={startMutation.isPending || !periodPreview}
                  onClick={() => void executeStartRun()}
                  data-testid="start-sales-analysis-btn"
                >
                  {t("intelligence.startAction")}
                </Button>
              ) : null}
            </div>
          </div>
        </Surface>

        {activeRunId && statusQuery.data ? (
          <Surface
            title={t("intelligence.activeRunTitle")}
            headerActions={
              (statusQuery.data.status === "Queued" || statusQuery.data.status === "Running") &&
              perms.canCancelRun ? (
                <Button
                  variant="secondary"
                  size="compact"
                  isLoading={cancelMutation.isPending}
                  onClick={() =>
                    void cancelMutation.mutateAsync({ runId: statusQuery.data.id })
                  }
                  data-testid="cancel-sales-analysis-btn"
                >
                  {t("intelligence.cancelAction")}
                </Button>
              ) : undefined
            }
          >
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <div style={{ display: "flex", flexWrap: "wrap", gap: "0.75rem", alignItems: "center" }}>
                <StatusBadge
                  label={t(`intelligence.runStatuses.${statusQuery.data.status}`, {
                    defaultValue: statusQuery.data.status
                  })}
                  intent={getRunStatusIntent(statusQuery.data.status)}
                />
                <span style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>
                  {t("intelligence.requestedAtLabel")}: <DateTimeDisplay value={statusQuery.data.requestedAt} />
                </span>
                {statusQuery.data.completedAt ? (
                  <span style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary)" }}>
                    {t("intelligence.completedAtLabel")}: <DateTimeDisplay value={statusQuery.data.completedAt} />
                  </span>
                ) : null}
              </div>

              {(statusQuery.data.status === "Queued" || statusQuery.data.status === "Running") ? (
                <div style={{ display: "flex", alignItems: "center", gap: "0.5rem", fontSize: "0.875rem" }}>
                  <Spinner size="small" />
                  <span>{t("intelligence.runningMessage")}</span>
                </div>
              ) : null}

              {statusQuery.data.status === "Failed" ? (
                <Alert variant="danger" title={t("intelligence.runFailedTitle")}>
                  {t(`intelligence.failureKinds.${classifySalesRunFailureCode(statusQuery.data.failureCode)}`, {
                    defaultValue: t("intelligence.failureKinds.generic")
                  })}
                </Alert>
              ) : null}

              {statusQuery.data.status === "Cancelled" ? (
                <Alert variant="warning" title={t("intelligence.runCancelledTitle")}>
                  {t("intelligence.runCancelledBody")}
                </Alert>
              ) : null}
            </div>
          </Surface>
        ) : null}

        {isRunCompleted && resultQuery.isLoading ? (
          <LoadingState message={t("intelligence.loadingResult")} />
        ) : null}

        {isRunCompleted && resultQuery.isError ? (
          <ErrorState
            title={t("intelligence.resultErrorTitle")}
            message={t("intelligence.resultErrorBody")}
          />
        ) : null}

        {isRunCompleted && resultQuery.data && details ? (
          <>
            <Alert
              variant={
                overallReliability === "Complete"
                  ? "success"
                  : overallReliability === "PartialWithWarnings"
                    ? "warning"
                    : "danger"
              }
              title={t(`intelligence.reliability.${overallReliability}.title`)}
              data-testid="sales-reliability-banner"
            >
              <div style={{ display: "flex", flexDirection: "column", gap: "0.375rem" }}>
                <div>{t(`intelligence.reliability.${overallReliability}.body`)}</div>
                <div style={{ fontSize: "0.8125rem" }}>
                  {t("intelligence.analysisWindowSummary", {
                    currentRange: inclusiveRange(details.currentFrom, details.currentToExclusive, locale),
                    comparisonRange: inclusiveRange(details.comparisonFrom, details.comparisonToExclusive, locale),
                    dateBasis: t(`intelligence.dateBasis${details.dateBasis}`, {
                      defaultValue: details.dateBasis
                    })
                  })}
                </div>
              </div>
            </Alert>

            <Tabs selectedKey={activeTab} onSelectionChange={(key) => updateViewParameter("tab", String(key), "overview")}>
              <TabList aria-label={t("intelligence.title")} data-testid="sales-analysis-tabs">
                <Tab id="overview">{t("intelligence.tabs.overview")}</Tab>
                <Tab id="channels">{t("intelligence.tabs.channels")}</Tab>
                <Tab id="dimensions">{t("intelligence.tabs.dimensions")}</Tab>
                <Tab id="recommendations">{t("intelligence.tabs.recommendations")}</Tab>
                <Tab id="evidence">{t("intelligence.tabs.evidence")}</Tab>
                <Tab id="history">{t("intelligence.tabs.history")}</Tab>
              </TabList>

              <TabPanel id="overview">
                <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem", paddingTop: "1rem" }}>
                  {details.currencySummaries.length === 0 ? (
                    <EmptyState
                      title={t("intelligence.noSalesDataTitle")}
                      description={t("intelligence.noSalesDataBody")}
                    />
                  ) : (
                    details.currencySummaries.map((summary) => (
                      <Surface
                        key={summary.currency}
                        title={`${t("intelligence.currencyOverviewTitle")} — ${summary.currency}`}
                        headerActions={
                          <StatusBadge
                            label={t(`intelligence.reliability.${summary.dataQuality}.badge`, {
                              defaultValue: summary.dataQuality
                            })}
                            intent={getReliabilityIntent(summary.dataQuality)}
                          />
                        }
                      >
                        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
                          <div
                            style={{
                              display: "grid",
                              gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                              gap: "1rem"
                            }}
                          >
                            <div style={{ padding: "1rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)", background: "var(--color-surface-subtle)" }}>
                              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                                {t("intelligence.currentNetSales")}
                              </div>
                              <div style={{ fontSize: "1.25rem", fontWeight: 700, marginTop: "0.25rem" }}>
                                <MoneyDisplay
                                  value={{ amount: String(summary.currentNetSales), currency: summary.currency }}
                                  displayCurrencyCode
                                />
                              </div>
                              <div style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary)", marginTop: "0.25rem" }}>
                                {t("intelligence.growthLabel")}: {formatPercent(summary.changePercent)}
                              </div>
                            </div>

                            <div style={{ padding: "1rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)", background: "var(--color-surface-subtle)" }}>
                              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                                {t("intelligence.grossSales")}
                              </div>
                              <div style={{ fontSize: "1.25rem", fontWeight: 700, marginTop: "0.25rem" }}>
                                <MoneyDisplay
                                  value={{ amount: String(summary.currentGrossSales), currency: summary.currency }}
                                  displayCurrencyCode
                                />
                              </div>
                              <div style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary)", marginTop: "0.25rem" }}>
                                {t("intelligence.documentCountLabel")}: {summary.currentDocumentCount}
                              </div>
                            </div>

                            <div style={{ padding: "1rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)", background: "var(--color-surface-subtle)" }}>
                              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                                {t("intelligence.returns")}
                              </div>
                              <div style={{ fontSize: "1.25rem", fontWeight: 700, marginTop: "0.25rem" }}>
                                <MoneyDisplay
                                  value={{ amount: String(summary.returns), currency: summary.currency }}
                                  displayCurrencyCode
                                />
                              </div>
                              <div style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary)", marginTop: "0.25rem" }}>
                                {t("intelligence.returnRateLabel")}: {formatPercent(summary.currentReturnRate)}
                              </div>
                            </div>
                          </div>

                          {details.performance && details.performance.length > 0 ? (
                            <div style={{ overflowX: "auto", width: "100%" }}>
                            <div style={{ minWidth: "560px" }}>
                            <Table>
                              <TableHeader>
                                <TableRow>
                                  <TableHead>{t("intelligence.metricColumn")}</TableHead>
                                  <TableHead>{t("intelligence.currentColumn")}</TableHead>
                                  <TableHead>{t("intelligence.previousColumn")}</TableHead>
                                  <TableHead>{t("intelligence.changeAmountColumn")}</TableHead>
                                  <TableHead>{t("intelligence.changePercentColumn")}</TableHead>
                                </TableRow>
                              </TableHeader>
                              <TableBody>
                                {details.performance
                                  .filter((m) => m.currency === summary.currency)
                                  .map((m) => {
                                    const isCount = m.code === "sales_document_count";
                                    const isRate = m.code === "return_rate";
                                    return (
                                      <TableRow key={`${m.currency}|${m.code}`}>
                                        <TableCell>
                                          {t(`intelligence.performanceMetrics.${m.code}`, {
                                            defaultValue: m.code
                                          })}
                                        </TableCell>
                                        <TableCell>
                                          {m.currentValue == null ? (
                                            "—"
                                          ) : isCount ? (
                                            String(m.currentValue)
                                          ) : isRate ? (
                                            formatPercent(m.currentValue)
                                          ) : (
                                            <MoneyDisplay
                                              value={{ amount: String(m.currentValue), currency: m.currency }}
                                              displayCurrencyCode
                                            />
                                          )}
                                        </TableCell>
                                        <TableCell>
                                          {m.previousValue == null ? (
                                            "—"
                                          ) : isCount ? (
                                            String(m.previousValue)
                                          ) : isRate ? (
                                            formatPercent(m.previousValue)
                                          ) : (
                                            <MoneyDisplay
                                              value={{ amount: String(m.previousValue), currency: m.currency }}
                                              displayCurrencyCode
                                            />
                                          )}
                                        </TableCell>
                                        <TableCell>
                                          {m.changeAmount == null ? (
                                            "—"
                                          ) : isCount ? (
                                            String(m.changeAmount)
                                          ) : isRate ? (
                                            formatPercent(m.changeAmount)
                                          ) : (
                                            <MoneyDisplay
                                              value={{ amount: String(m.changeAmount), currency: m.currency }}
                                              displayCurrencyCode
                                            />
                                          )}
                                        </TableCell>
                                        <TableCell>{formatPercent(m.changePercent)}</TableCell>
                                      </TableRow>
                                    );
                                  })}
                              </TableBody>
                            </Table>
                            </div>
                            </div>
                          ) : null}
                        </div>
                      </Surface>
                    ))
                  )}

                  {details.suppressedMetrics.length > 0 ? (
                    <Surface title={t("intelligence.suppressedMetricsTitle")}>
                      <ul style={{ margin: 0, paddingInlineStart: "1.25rem", fontSize: "0.875rem", lineHeight: 1.7 }}>
                        {details.suppressedMetrics.map((code) => (
                          <li key={code}>
                            {t(`intelligence.suppressedMetricNames.${code}`, { defaultValue: code })}
                          </li>
                        ))}
                      </ul>
                    </Surface>
                  ) : null}
                </div>
              </TabPanel>

              <TabPanel id="channels">
                <div style={{ paddingTop: "1rem" }}>
                  <Surface title={t("intelligence.channelsTitle")} description={t("intelligence.channelsSubtitle")}>
                    {details.channels.length === 0 ? (
                      <EmptyState
                        title={t("intelligence.noChannelsTitle")}
                        description={t("intelligence.noChannelsBody")}
                      />
                    ) : (
                      <div style={{ overflowX: "auto", width: "100%" }}>
                      <Table>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{t("intelligence.channelColumn")}</TableHead>
                            <TableHead>{t("intelligence.currencyColumn")}</TableHead>
                            <TableHead>{t("intelligence.currentNetSales")}</TableHead>
                            <TableHead>{t("intelligence.previousNetSales")}</TableHead>
                            <TableHead>{t("intelligence.changePercentColumn")}</TableHead>
                            <TableHead>{t("intelligence.documentCountLabel")}</TableHead>
                            <TableHead>{t("intelligence.returns")}</TableHead>
                            <TableHead>{t("intelligence.discounts")}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {details.channels.map((ch) => (
                            <TableRow
                              key={`${ch.channel}|${ch.currency}`}
                              onClick={() => setDrawerSelection({ kind: "channel", item: ch })}
                              style={{ cursor: "pointer" }}
                            >
                              <TableCell>{getChannelLabel(ch.channel)}</TableCell>
                              <TableCell>{ch.currency}</TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(ch.netSales), currency: ch.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(ch.previousNetSales), currency: ch.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                              <TableCell>{formatPercent(ch.changePercent)}</TableCell>
                              <TableCell>{ch.saleCount}</TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(ch.returns), currency: ch.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(ch.discountAmount), currency: ch.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                      </div>
                    )}
                  </Surface>
                </div>
              </TabPanel>

              <TabPanel id="dimensions">
                <div style={{ display: "flex", flexDirection: "column", gap: "1rem", paddingTop: "1rem" }}>
                  {details.diagnostics && details.diagnostics.length > 0 ? (
                    <Surface title={t("intelligence.diagnosticsTitle")}>
                      <Table>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{t("intelligence.diagnosticColumn")}</TableHead>
                            <TableHead>{t("intelligence.currencyColumn")}</TableHead>
                            <TableHead>{t("intelligence.valueColumn")}</TableHead>
                            <TableHead>{t("intelligence.qualityColumn")}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {details.diagnostics.map((diag) => (
                            <TableRow key={`${diag.currency}|${diag.code}`}>
                              <TableCell>
                                {t(`intelligence.diagnosticCodes.${diag.code}`, {
                                  defaultValue: diag.code
                                })}
                              </TableCell>
                              <TableCell>{diag.currency}</TableCell>
                              <TableCell>
                                {diag.value == null
                                  ? "—"
                                  : diag.code === "customer_top_five_share"
                                    ? formatPercent(diag.value)
                                    : Number(diag.value).toFixed(0)}
                              </TableCell>
                              <TableCell>
                                <StatusBadge
                                  label={t(`intelligence.reliability.${diag.dataQuality}.badge`, {
                                    defaultValue: diag.dataQuality
                                  })}
                                  intent={getReliabilityIntent(diag.dataQuality)}
                                />
                              </TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                    </Surface>
                  ) : null}

                  <Surface
                    title={t("intelligence.dimensionsTitle")}
                    headerActions={
                      <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                        <select
                          aria-label={t("intelligence.dimensionFilterLabel")}
                          value={dimensionFilter}
                          onChange={(e) =>
                            updateViewParameter("dimension", e.target.value, "all")
                          }
                          style={{
                            padding: "0.375rem 0.625rem",
                            borderRadius: "var(--radius-md)",
                            border: "1px solid var(--color-border-strong)",
                            background: "var(--color-surface-card)"
                          }}
                        >
                          <option value="all">{t("intelligence.dimensionFilters.all")}</option>
                          <option value="customer">{t("intelligence.dimensionFilters.customer")}</option>
                          <option value="product">{t("intelligence.dimensionFilters.product")}</option>
                          <option value="branch">{t("intelligence.dimensionFilters.branch")}</option>
                        </select>
                        <select
                          aria-label={t("intelligence.movementFilterLabel")}
                          value={movementFilter}
                          onChange={(e) =>
                            updateViewParameter("movement", e.target.value, "all")
                          }
                          style={{
                            padding: "0.375rem 0.625rem",
                            borderRadius: "var(--radius-md)",
                            border: "1px solid var(--color-border-strong)",
                            background: "var(--color-surface-card)"
                          }}
                        >
                          <option value="all">{t("intelligence.movementFilters.all")}</option>
                          <option value="growing">{t("intelligence.movementFilters.growing")}</option>
                          <option value="declining">{t("intelligence.movementFilters.declining")}</option>
                        </select>
                      </div>
                    }
                  >
                    {filteredDimensions.length === 0 ? (
                      <EmptyState
                        title={t("intelligence.noDimensionsTitle")}
                        description={t("intelligence.noDimensionsBody")}
                      />
                    ) : (
                      <Table>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{t("intelligence.dimensionTypeColumn")}</TableHead>
                            <TableHead>{t("intelligence.dimensionNameColumn")}</TableHead>
                            <TableHead>{t("intelligence.currencyColumn")}</TableHead>
                            <TableHead>{t("intelligence.currentColumn")}</TableHead>
                            <TableHead>{t("intelligence.previousColumn")}</TableHead>
                            <TableHead>{t("intelligence.shareColumn")}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {filteredDimensions.map((dim) => (
                            <TableRow key={`${dim.dimension}|${dim.identity}|${dim.currency}`}>
                              <TableCell>
                                {t(`intelligence.dimensionFilters.${dim.dimension}`, {
                                  defaultValue: dim.dimension
                                })}
                              </TableCell>
                              <TableCell>
                                <BidiText>
                                  {resolveDimensionLabel(dim, locale, {
                                    channelLabel: getChannelLabel,
                                    unattributedCustomerLabel: t("intelligence.unattributedCustomer"),
                                    unattributedProductLabel: t("intelligence.unattributedProduct"),
                                    branchlessLabel: t("intelligence.branchlessLabel"),
                                    historicalCustomerPrefix: t("intelligence.historicalCustomerPrefix"),
                                    historicalProductPrefix: t("intelligence.historicalProductPrefix"),
                                    historicalBranchPrefix: t("intelligence.historicalBranchPrefix")
                                  })}
                                </BidiText>
                              </TableCell>
                              <TableCell>{dim.currency}</TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(dim.currentAmount), currency: dim.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                              <TableCell>
                                <MoneyDisplay
                                  value={{ amount: String(dim.previousAmount), currency: dim.currency }}
                                  displayCurrencyCode
                                />
                              </TableCell>
                              <TableCell>{formatPercent(dim.currentShare)}</TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                    )}
                  </Surface>
                </div>
              </TabPanel>

              <TabPanel id="recommendations">
                <div style={{ paddingTop: "1rem" }}>
                  <Surface title={t("intelligence.recommendationsTitle")}>
                    {!perms.canReadRecommendations ? (
                      <Alert variant="warning" title={t("intelligence.recommendationsRestrictedTitle")}>
                        {t("intelligence.recommendationsRestrictedBody")}
                      </Alert>
                    ) : recommendationsQuery.isLoading ? (
                      <LoadingState message={t("intelligence.loadingRecommendations")} />
                    ) : recommendationsAvailability === "empty" && details.currencySummaries.length === 0 ? (
                      <EmptyState
                        title={t("intelligence.noSalesDataTitle")}
                        description={t("intelligence.noSalesDataBody")}
                      />
                    ) : recommendationsAvailability === "disabled" ? (
                      <Alert variant="info" title={t("intelligence.recommendationsDisabledTitle")}>
                        {t("intelligence.recommendationsDisabledBody")}
                      </Alert>
                    ) : recommendationsAvailability === "suppressed" ? (
                      <Alert variant="warning" title={t("intelligence.recommendationsSuppressedTitle")}>
                        {t("intelligence.recommendationsSuppressedBody")}
                      </Alert>
                    ) : recommendationsAvailability === "empty" ? (
                      <EmptyState
                        title={t("intelligence.recommendationsEmptyTitle")}
                        description={t("intelligence.recommendationsEmptyBody")}
                      />
                    ) : (
                      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
                        <p style={{ margin: 0, color: "var(--color-content-secondary)", fontSize: "0.8125rem" }}>
                          {t("intelligence.recommendationAmountNotice")}
                        </p>
                        <Table>
                          <TableHeader>
                            <TableRow>
                              <TableHead>{t("intelligence.priorityColumn")}</TableHead>
                              <TableHead>{t("intelligence.ruleColumn")}</TableHead>
                              <TableHead>{t("intelligence.explanationLabel")}</TableHead>
                              <TableHead>{t("intelligence.financialImpactLabel")}</TableHead>
                              <TableHead>{t("intelligence.statusColumn")}</TableHead>
                              <TableHead>{t("intelligence.actionsColumn")}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {recommendations.map((rec) => (
                              <TableRow key={rec.id}>
                                <TableCell>
                                  <StatusBadge
                                    label={t(`intelligence.priorities.${rec.priority}`, {
                                      defaultValue: rec.priority
                                    })}
                                    intent={getPriorityIntent(rec.priority)}
                                  />
                                </TableCell>
                                <TableCell>{getRuleLabel(rec.ruleCode)}</TableCell>
                                <TableCell>
                                  <BidiText>
                                    {isArabic ? rec.explanation : rec.explanationEn ?? rec.explanation}
                                  </BidiText>
                                </TableCell>
                                <TableCell>
                                  <MoneyDisplay
                                    value={{ amount: String(rec.amount), currency: rec.currency }}
                                    displayCurrencyCode
                                  />
                                </TableCell>
                                <TableCell>
                                  <StatusBadge
                                    label={t(`intelligence.reviewStatuses.${rec.status}`, {
                                      defaultValue: rec.status
                                    })}
                                    intent={getReviewStatusIntent(rec.status)}
                                  />
                                </TableCell>
                                <TableCell>
                                  <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                                    <Button
                                      variant="secondary"
                                      size="compact"
                                      onClick={() =>
                                        setDrawerSelection({ kind: "recommendation", item: rec })
                                      }
                                    >
                                      {t("intelligence.inspectEvidenceAction")}
                                    </Button>
                                    {perms.canReviewRecommendations ? (
                                      <Button
                                        variant="primary"
                                        size="compact"
                                        onClick={() => setReviewTarget(rec)}
                                      >
                                        {t("intelligence.reviewAction")}
                                      </Button>
                                    ) : null}
                                  </div>
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                        </Table>
                      </div>
                    )}
                  </Surface>
                </div>
              </TabPanel>

              <TabPanel id="evidence">
                <div style={{ display: "flex", flexDirection: "column", gap: "1rem", paddingTop: "1rem" }}>
                  <Surface title={t("intelligence.sourceCoverageTitle")}>
                    <Table>
                      <TableHeader>
                        <TableRow>
                          <TableHead>{t("intelligence.sourceColumn")}</TableHead>
                          <TableHead>{t("intelligence.evidencePeriod")}</TableHead>
                          <TableHead>{t("intelligence.includedDocsColumn")}</TableHead>
                          <TableHead>{t("intelligence.statusColumn")}</TableHead>
                          <TableHead>{t("intelligence.boundaryColumn")}</TableHead>
                        </TableRow>
                      </TableHeader>
                      <TableBody>
                        {details.coverage.map((cov) => (
                          <TableRow key={`${cov.source}|${cov.period}`}>
                            <TableCell>{getSourceLabel(cov.source)}</TableCell>
                            <TableCell>
                              {t(`intelligence.periods.${cov.period}`, { defaultValue: cov.period })}
                            </TableCell>
                            <TableCell>{cov.includedDocuments}</TableCell>
                            <TableCell>
                              <StatusBadge
                                label={t(`intelligence.reliability.${cov.status}.badge`, {
                                  defaultValue: cov.status
                                })}
                                intent={getReliabilityIntent(cov.status)}
                              />
                            </TableCell>
                            <TableCell>
                              {cov.populationBoundaryProven
                                ? t("intelligence.boundaryProven")
                                : t("intelligence.boundaryUnproven")}
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </Surface>

                  <Surface title={t("intelligence.evidenceLogTitle")}>
                    {!perms.canReadEvidence ? (
                      <Alert variant="warning" title={t("intelligence.evidenceRestrictedTitle")}>
                        {t("intelligence.evidenceRestrictedBody")}
                      </Alert>
                    ) : evidenceQuery.isLoading ? (
                      <LoadingState message={t("intelligence.loadingEvidence")} />
                    ) : loadedEvidence.length === 0 ? (
                      <EmptyState
                        title={t("intelligence.noEvidenceTitle")}
                        description={t("intelligence.noEvidenceBody")}
                      />
                    ) : (
                      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
                        <Table>
                          <TableHeader>
                            <TableRow>
                              <TableHead>{t("intelligence.evidencePeriod")}</TableHead>
                              <TableHead>{t("intelligence.evidenceTypeColumn")}</TableHead>
                              <TableHead>{t("intelligence.evidenceReference")}</TableHead>
                              <TableHead>{t("intelligence.evidenceDate")}</TableHead>
                              <TableHead>{t("intelligence.evidenceAmount")}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {loadedEvidence.map((ev) => (
                              <TableRow
                                key={getStableEvidenceIdentity(ev)}
                                onClick={() => setDrawerSelection({ kind: "evidence", item: ev })}
                                style={{ cursor: "pointer" }}
                              >
                                <TableCell>
                                  <StatusBadge
                                    label={t(`intelligence.periods.${ev.analysisPeriod ?? "Current"}`, {
                                      defaultValue: ev.analysisPeriod ?? "Current"
                                    })}
                                    intent={ev.analysisPeriod === "Comparison" ? "neutral" : "info"}
                                  />
                                </TableCell>
                                <TableCell>
                                  {t(`intelligence.evidenceTypes.${ev.evidenceType}`, {
                                    defaultValue: ev.evidenceType
                                  })}
                                </TableCell>
                                <TableCell>
                                  <BidiText>{ev.sourceReference}</BidiText>
                                </TableCell>
                                <TableCell>
                                  <LocalDateDisplay value={ev.dueDate} />
                                </TableCell>
                                <TableCell>
                                  <MoneyDisplay
                                    value={{ amount: String(ev.openAmount), currency: ev.currency }}
                                    displayCurrencyCode
                                  />
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                        </Table>

                        {evidenceQuery.hasNextPage ? (
                          <div>
                            <Button
                              variant="secondary"
                              isLoading={evidenceQuery.isFetchingNextPage}
                              onClick={() => void evidenceQuery.fetchNextPage()}
                            >
                              {t("intelligence.loadMoreAction")}
                            </Button>
                          </div>
                        ) : null}
                      </div>
                    )}
                  </Surface>
                </div>
              </TabPanel>

              <TabPanel id="history">
                <div style={{ paddingTop: "1rem" }}>
                  <Surface title={t("intelligence.historyTitle")}>
                    {!perms.canReadHistory ? (
                      <Alert variant="warning" title={t("intelligence.historyRestrictedTitle")}>
                        {t("intelligence.historyRestrictedBody")}
                      </Alert>
                    ) : runHistory.length === 0 ? (
                      <EmptyState
                        title={t("intelligence.noHistoryTitle")}
                        description={t("intelligence.noHistoryBody")}
                      />
                    ) : (
                      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
                        <Table>
                          <TableHeader>
                            <TableRow>
                              <TableHead>{t("intelligence.statusColumn")}</TableHead>
                              <TableHead>{t("intelligence.periodColumn")}</TableHead>
                              <TableHead>{t("intelligence.scopeColumn")}</TableHead>
                              <TableHead>{t("intelligence.requestedAtLabel")}</TableHead>
                              <TableHead>{t("intelligence.completedAtLabel")}</TableHead>
                              <TableHead>{t("intelligence.actionsColumn")}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {runHistory.map((run) => (
                              <TableRow key={run.id}>
                                <TableCell>
                                  <StatusBadge
                                    label={t(`intelligence.runStatuses.${run.status}`, {
                                      defaultValue: run.status
                                    })}
                                    intent={getRunStatusIntent(run.status)}
                                  />
                                </TableCell>
                                <TableCell>
                                  {run.fromDate && run.toDate
                                    ? t("intelligence.periodRange", {
                                        from: formatBusinessDate(run.fromDate, locale),
                                        to: formatBusinessDate(run.toDate, locale)
                                      })
                                    : "—"}
                                </TableCell>
                                <TableCell>
                                  {run.branchId
                                    ? authorizedBranches.find((branch) => branch.id === run.branchId)?.name ?? t("intelligence.authorizedBranchScope")
                                    : t("intelligence.allAuthorizedBranches")}
                                </TableCell>
                                <TableCell>
                                  <DateTimeDisplay value={run.requestedAt} />
                                </TableCell>
                                <TableCell>
                                  {run.completedAt ? <DateTimeDisplay value={run.completedAt} /> : "—"}
                                </TableCell>
                                <TableCell>
                                  <Button
                                    variant={run.id === activeRunId ? "primary" : "secondary"}
                                    size="compact"
                                    onClick={() => selectRun(run.id)}
                                  >
                                    {run.id === activeRunId
                                      ? t("intelligence.currentRunBadge")
                                      : run.status === "Completed"
                                        ? t("intelligence.openRunAction")
                                        : t("intelligence.openStatusAction")}
                                  </Button>
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                        </Table>

                        {runsQuery.hasNextPage ? (
                          <div>
                            <Button
                              variant="secondary"
                              isLoading={runsQuery.isFetchingNextPage}
                              onClick={() => void runsQuery.fetchNextPage()}
                            >
                              {t("intelligence.loadMoreAction")}
                            </Button>
                          </div>
                        ) : null}
                      </div>
                    )}
                  </Surface>
                </div>
              </TabPanel>
            </Tabs>
          </>
        ) : !activeRunId && perms.canReadHistory && runHistory.length > 0 ? (
          <Surface title={t("intelligence.historyTitle")}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("intelligence.statusColumn")}</TableHead>
                  <TableHead>{t("intelligence.periodColumn")}</TableHead>
                  <TableHead>{t("intelligence.scopeColumn")}</TableHead>
                  <TableHead>{t("intelligence.requestedAtLabel")}</TableHead>
                  <TableHead>{t("intelligence.completedAtLabel")}</TableHead>
                  <TableHead>{t("intelligence.actionsColumn")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {runHistory.map((run) => (
                  <TableRow key={run.id}>
                    <TableCell>
                      <StatusBadge
                        label={t(`intelligence.runStatuses.${run.status}`, {
                          defaultValue: run.status
                        })}
                        intent={getRunStatusIntent(run.status)}
                      />
                    </TableCell>
                    <TableCell>
                      {run.fromDate && run.toDate
                        ? t("intelligence.periodRange", {
                            from: formatBusinessDate(run.fromDate, locale),
                            to: formatBusinessDate(run.toDate, locale)
                          })
                        : "—"}
                    </TableCell>
                    <TableCell>
                      {run.branchId
                        ? authorizedBranches.find((branch) => branch.id === run.branchId)?.name ?? t("intelligence.authorizedBranchScope")
                        : t("intelligence.allAuthorizedBranches")}
                    </TableCell>
                    <TableCell>
                      <DateTimeDisplay value={run.requestedAt} />
                    </TableCell>
                    <TableCell>
                      {run.completedAt ? <DateTimeDisplay value={run.completedAt} /> : "—"}
                    </TableCell>
                    <TableCell>
                      <Button variant="secondary" size="compact" onClick={() => selectRun(run.id)}>
                        {run.status === "Completed"
                          ? t("intelligence.openRunAction")
                          : t("intelligence.openStatusAction")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </Surface>
        ) : null}

        <SalesIntelligenceDetailDrawer
          selection={drawerSelection}
          onClose={() => setDrawerSelection(null)}
          resolvedEvidence={linkedEvidenceQuery.data}
          isLoadingEvidence={linkedEvidenceQuery.isLoading}
          canReadEvidence={perms.canReadEvidence}
          canReviewRecommendations={perms.canReviewRecommendations}
          onReviewRecommendation={(rec) => setReviewTarget(rec)}
          getChannelLabel={getChannelLabel}
          getRuleLabel={getRuleLabel}
          getPriorityIntent={getPriorityIntent}
          getStatusIntent={getReviewStatusIntent}
        />

        <SalesRecommendationReviewDialog
          recommendation={reviewTarget}
          isSubmitting={reviewMutation.isPending}
          errorMessage={
            reviewMutation.isError ? t("intelligence.reviewSaveErrorBody") : null
          }
          onClose={() => setReviewTarget(null)}
          onSubmit={(decision: RecommendationDecision, note: string) => {
            if (!reviewTarget) return;
            void reviewMutation
              .mutateAsync({
                recommendationId: reviewTarget.id,
                decision,
                expectedVersion: reviewTarget.version ?? 1,
                note
              })
              .then(() => {
                setReviewTarget(null);
                setDrawerSelection(null);
              });
          }}
          getRuleLabel={getRuleLabel}
        />
      </div>
    </ListPage>
  );
}
