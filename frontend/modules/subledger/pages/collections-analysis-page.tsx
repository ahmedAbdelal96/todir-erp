import React, { useEffect, useMemo, useRef, useState } from "react";
import { useOutletContext, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useQueryClient } from "@tanstack/react-query";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { ListPage, Surface, type PageHelpContent } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  ClockIcon,
  EmptyState,
  ErrorState,
  FileTextIcon,
  LoadingState,
  Spinner,
  SubledgerIcon,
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
import { useSubledgerScope } from "../hooks/subledger-queries.ts";
import {
  collectionsAnalysisKeys,
  useCancelCollectionsAnalysis,
  useCollectionsAnalysisEvidence,
  useCollectionsAnalysisRecommendations,
  useCollectionsAnalysisResult,
  useCollectionsAnalysisRuns,
  useCollectionsAnalysisStatus,
  useReviewCollectionsRecommendation,
  useStartCollectionsAnalysis
} from "../hooks/collections-analysis-queries.ts";
import type {
  AnalysisEvidence,
  AnalysisMetric,
  AnalysisRecommendation,
  AnalysisRun,
  RecommendationDecision
} from "../services/collections-analysis-api.ts";
import {
  buildRunRequestSignature,
  classifyAnalysisApiError,
  classifyApiError,
  classifyRunFailureCode,
  clearPendingRunSubmission,
  deduplicateByStableKey,
  findMetric,
  getLocalIsoDate,
  getStableEvidenceIdentity,
  groupMetricsByCurrency,
  isModuleReadOnly,
  readPendingRunSubmission,
  resolveAnalysisPermissions,
  savePendingRunSubmission,
  summarizeRecommendationCustomers,
  type PendingRunSubmission
} from "../components/collections-analysis-helpers.ts";
import { RecommendationExplanation } from "../components/recommendation-explanation.tsx";
import { CollectionsRecommendationReviewDialog } from "../features/collections-recommendation-review-dialog.tsx";
import {
  CollectionsDetailDrawer,
  type CollectionsDrawerSelection
} from "../features/collections-detail-drawer.tsx";

const money = (amount: string | number | null | undefined, currency: string) => (
  <MoneyDisplay
    value={amount == null ? null : { amount: String(amount), currency }}
    displayCurrencyCode
  />
);

function formatBusinessDate(value: string, isArabic: boolean): string {
  const parsed = new Date(`${value}T00:00:00Z`);
  if (!Number.isFinite(parsed.getTime())) return value;
  return new Intl.DateTimeFormat(isArabic ? "ar-EG-u-nu-latn" : "en-US", {
    day: "numeric",
    month: "short",
    year: "numeric"
  }).format(parsed);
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
    case "Queued":
    case "Running":
    default:
      return "info";
  }
}

export function CollectionsAnalysisPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("subledger");
  const isArabic = i18n.language.startsWith("ar");
  const queryClient = useQueryClient();
  const tenant = useOptionalTenantContext();
  const userContext = useOptionalUserContext();
  const subledgerScope = useSubledgerScope();
  const legalEntity = useOptionalLegalEntityContext();
  const permissions = useOptionalPermissions();
  const capabilities = useOptionalCapabilities();
  const outletCtx = useOutletContext<WorkspaceOutletContext | undefined>();
  const effectiveAccess = outletCtx?.effectiveAccess;
  const tenantId = effectiveAccess?.tenantId || tenant?.tenantId || subledgerScope.tenantId || "";
  const legalEntityId =
    effectiveAccess?.legalEntityId || legalEntity?.legalEntityId || subledgerScope.legalEntityId || "";
  const authorizedBranches = (outletCtx?.branches ?? []).filter((branch) => branch.legalEntityId === legalEntityId);
  const actorId = userContext?.userId || "anon";
  const membershipId = effectiveAccess?.membershipId || "nomem";
  const [params, setParams] = useSearchParams();

  const selectedRunId = params.get("runId") ?? undefined;
  const dueBefore = params.get("dueBefore") ?? getLocalIsoDate();

  // Fail-closed permission evaluation against authoritative effective-access projection
  const perm = useMemo(
    () => resolveAnalysisPermissions(permissions, effectiveAccess),
    [effectiveAccess, permissions]
  );
  const scopedPermKey = `${actorId}|${membershipId}|${perm.fingerprint}`;
  const readOnlyLifecycle = isModuleReadOnly(capabilities, effectiveAccess);

  const requestSignature = useMemo(
    () => buildRunRequestSignature(tenantId, legalEntityId, dueBefore, actorId, membershipId),
    [actorId, dueBefore, legalEntityId, membershipId, tenantId]
  );

  const [recStatusFilter, setRecStatusFilter] = useState<"ALL" | AnalysisRecommendation["status"]>("ALL");
  const [recPriorityFilter, setRecPriorityFilter] = useState<"ALL" | AnalysisRecommendation["priority"]>("ALL");
  const [drawerSelection, setDrawerSelection] = useState<CollectionsDrawerSelection>(null);
  const [reviewTarget, setReviewTarget] = useState<AnalysisRecommendation | null>(null);
  const [reviewConflict, setReviewConflict] = useState(false);
  const [reviewError, setReviewError] = useState<string | null>(null);
  const [historyExpanded, setHistoryExpanded] = useState(false);
  const [uncertainSubmission, setUncertainSubmission] = useState<PendingRunSubmission | null>(() => {
    const existing = readPendingRunSubmission(requestSignature);
    // If a persisted "submitting" entry exists at initial mount/reload, it was interrupted before acknowledgement
    return existing ? { ...existing, state: "uncertain" } : null;
  });
  const [slowAck, setSlowAck] = useState(false);
  const [existingRunNotice, setExistingRunNotice] = useState<{ runId: string; status: string } | null>(null);
  const [cancellationPendingRunId, setCancellationPendingRunId] = useState<string | null>(null);
  const [cancelRaceCompletedNotice, setCancelRaceCompletedNotice] = useState(false);

  // Complete asynchronous identity guard across actor, membership, tenant, entity, permissions, run, and review dialog
  const activeScopeRef = useRef({
    tenantId,
    legalEntityId,
    actorId,
    membershipId,
    permKey: scopedPermKey,
    selectedRunId,
    reviewTargetId: reviewTarget?.id
  });
  activeScopeRef.current = {
    tenantId,
    legalEntityId,
    actorId,
    membershipId,
    permKey: scopedPermKey,
    selectedRunId,
    reviewTargetId: reviewTarget?.id
  };
  const lastStableScopeRef = useRef<string | undefined>(undefined);

  const runs = useCollectionsAnalysisRuns(
    tenantId,
    legalEntityId,
    scopedPermKey,
    perm.canReadHistory
  );
  const status = useCollectionsAnalysisStatus(
    selectedRunId,
    tenantId,
    legalEntityId,
    scopedPermKey,
    Boolean(selectedRunId && (perm.canReadHistory || perm.canReadOwn))
  );

  const isRunForActiveEntity = Boolean(status.data && status.data.legalEntityId === legalEntityId);
  const isRunCompleted = status.data?.status === "Completed" && isRunForActiveEntity;
  const completedRunId = isRunCompleted ? selectedRunId : undefined;

  const result = useCollectionsAnalysisResult(
    completedRunId,
    tenantId,
    legalEntityId,
    scopedPermKey,
    Boolean(completedRunId && perm.canReadResult)
  );
  const evidence = useCollectionsAnalysisEvidence(
    completedRunId,
    tenantId,
    legalEntityId,
    scopedPermKey,
    Boolean(completedRunId && perm.canReadEvidence)
  );
  const recommendations = useCollectionsAnalysisRecommendations(
    completedRunId,
    tenantId,
    legalEntityId,
    scopedPermKey,
    Boolean(completedRunId && perm.canReadRecommendations)
  );

  const start = useStartCollectionsAnalysis(tenantId, legalEntityId, scopedPermKey);
  const cancel = useCancelCollectionsAnalysis(tenantId, legalEntityId, scopedPermKey);
  const review = useReviewCollectionsRecommendation(completedRunId, tenantId, legalEntityId, scopedPermKey);

  const resetMutationsRef = useRef({ resetStart: start.reset, resetCancel: cancel.reset });
  resetMutationsRef.current = { resetStart: start.reset, resetCancel: cancel.reset };

  // Clear all entity/tenant-scoped local state and URL runId on scope transitions
  useEffect(() => {
    const scopeKey = `${tenantId}|${legalEntityId}`;
    if (!legalEntityId) return;
    if (lastStableScopeRef.current && lastStableScopeRef.current !== scopeKey) {
      setDrawerSelection(null);
      setReviewTarget(null);
      setReviewConflict(false);
      setReviewError(null);
      setExistingRunNotice(null);
      setCancellationPendingRunId(null);
      setCancelRaceCompletedNotice(false);
      resetMutationsRef.current.resetStart();
      resetMutationsRef.current.resetCancel();
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          next.delete("runId");
          return next;
        },
        { replace: true }
      );
    }
    lastStableScopeRef.current = scopeKey;
  }, [legalEntityId, setParams, tenantId]);

  // Synchronize pending uncertain submission from scoped sessionStorage (promoting interrupted submitting -> uncertain)
  useEffect(() => {
    const existing = readPendingRunSubmission(requestSignature);
    if (existing && existing.state === "submitting" && !start.isPending) {
      const promoted: PendingRunSubmission = { ...existing, state: "uncertain" };
      savePendingRunSubmission(promoted);
      setUncertainSubmission(promoted);
      return;
    }
    setUncertainSubmission(existing);
  }, [requestSignature, start.isPending]);

  // Surface slow acknowledgement notice if POST /runs takes > 3s
  useEffect(() => {
    if (!start.isPending) {
      setSlowAck(false);
      return;
    }
    const timer = window.setTimeout(() => setSlowAck(true), 3000);
    return () => window.clearTimeout(timer);
  }, [start.isPending]);

  // Track cancellation race outcome when run reaches terminal state
  useEffect(() => {
    if (!selectedRunId || !status.data?.status) return;
    if (cancellationPendingRunId === selectedRunId) {
      if (status.data.status === "Completed") {
        setCancellationPendingRunId(null);
        setCancelRaceCompletedNotice(true);
      } else if (status.data.status === "Cancelled" || status.data.status === "Failed") {
        setCancellationPendingRunId(null);
      }
    }
  }, [cancellationPendingRunId, selectedRunId, status.data?.status]);

  // Fail-closed cross-entity URL guard: if a runId in the URL belongs to another legal entity (e.g. after remount or link paste), clear it
  useEffect(() => {
    if (selectedRunId && status.data && status.data.legalEntityId !== legalEntityId) {
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          next.delete("runId");
          return next;
        },
        { replace: true }
      );
    }
  }, [legalEntityId, selectedRunId, setParams, status.data]);

  // Clear stale modal/drawer/mutation state when permissions, actor, membership, or selected run change
  useEffect(() => {
    setDrawerSelection(null);
    setReviewTarget(null);
    setReviewConflict(false);
    setReviewError(null);
    setCancelRaceCompletedNotice(false);
    resetMutationsRef.current.resetCancel();
  }, [selectedRunId, scopedPermKey]);

  const historyItems = useMemo(
    () =>
      deduplicateByStableKey(
        runs.data?.pages.flatMap((page) => page.items) ?? [],
        (run) => run.id
      ),
    [runs.data]
  );

  const evidenceItems = useMemo(
    () =>
      deduplicateByStableKey(
        evidence.data?.pages.flatMap((page) => page.items) ?? [],
        (ev, idx) => getStableEvidenceIdentity(ev) ?? `${ev.sourceReference}|${ev.dueDate ?? ""}|${ev.openAmount}|${idx}`
      ),
    [evidence.data]
  );

  const latestEvidenceNextCursor = evidence.data?.pages.length
    ? (evidence.data.pages[evidence.data.pages.length - 1]?.nextCursor ?? null)
    : undefined;

  const handleStartAnalysis = (mode: "new" | "recover" | "forceNew" = "new") => {
    if (!tenantId || !legalEntityId || !perm.canCreateRun || readOnlyLifecycle || start.isPending) return;

    const existingPending = mode === "forceNew" ? null : readPendingRunSubmission(requestSignature);
    if (mode === "forceNew") {
      clearPendingRunSubmission(requestSignature);
      setUncertainSubmission(null);
    }

    const idempotencyKey =
      existingPending && (mode === "recover" || existingPending.state === "uncertain")
        ? existingPending.idempotencyKey
        : generateKey();

    const storedPending = savePendingRunSubmission({
      signature: requestSignature,
      idempotencyKey,
      state: existingPending?.state === "uncertain" ? "uncertain" : "submitting",
      submittedAt: existingPending?.submittedAt ?? Date.now()
    });
    const submittingEntry: PendingRunSubmission = storedPending;
    setExistingRunNotice(null);
    setCancelRaceCompletedNotice(false);

    const capturedScope = {
      tenantId,
      legalEntityId,
      actorId,
      membershipId,
      permKey: scopedPermKey,
      signature: requestSignature
    };

    start.mutate(
      { request: { dueBefore, pageSize: 200 }, idempotencyKey },
      {
        onSuccess: (created) => {
          clearPendingRunSubmission(capturedScope.signature);
          // Ignore late callback if user switched tenant, legal entity, actor, membership, or permissions while in flight
          if (
            activeScopeRef.current.tenantId !== capturedScope.tenantId ||
            activeScopeRef.current.legalEntityId !== capturedScope.legalEntityId ||
            activeScopeRef.current.actorId !== capturedScope.actorId ||
            activeScopeRef.current.membershipId !== capturedScope.membershipId ||
            activeScopeRef.current.permKey !== capturedScope.permKey
          ) {
            return;
          }
          setUncertainSubmission(null);
          if (created.existing) {
            setExistingRunNotice({ runId: created.runId, status: created.status });
          }
          setParams((current) => {
            const next = new URLSearchParams(current);
            next.set("runId", created.runId);
            return next;
          });
        },
        onError: (err) => {
          if (
            activeScopeRef.current.tenantId !== capturedScope.tenantId ||
            activeScopeRef.current.legalEntityId !== capturedScope.legalEntityId ||
            activeScopeRef.current.actorId !== capturedScope.actorId ||
            activeScopeRef.current.membershipId !== capturedScope.membershipId ||
            activeScopeRef.current.permKey !== capturedScope.permKey
          ) {
            return;
          }
          const kind = classifyAnalysisApiError(err);
          if (kind === "idempotency_conflict") {
            clearPendingRunSubmission(capturedScope.signature);
            setUncertainSubmission(null);
            return;
          }
          if (
            kind === "processing_paused" ||
            kind === "admission_capacity" ||
            kind === "module_unavailable" ||
            kind === "unauthorized"
          ) {
            // If recovering an already-uncertain submission while paused/at-capacity, preserve the uncertain identity
            if (submittingEntry.state === "uncertain") {
              const preserved = savePendingRunSubmission({ ...submittingEntry, state: "uncertain" });
              setUncertainSubmission(preserved);
            } else {
              clearPendingRunSubmission(capturedScope.signature);
              setUncertainSubmission(null);
            }
            return;
          }
          // Network interruption or transient 5xx: preserve exact idempotency key for safe recovery
          const uncertain = savePendingRunSubmission({
            signature: capturedScope.signature,
            idempotencyKey: submittingEntry.idempotencyKey,
            state: "uncertain",
            submittedAt: submittingEntry.submittedAt
          });
          setUncertainSubmission(uncertain);
        }
      }
    );
  };

  const handleDiscardUncertainSubmission = () => {
    clearPendingRunSubmission(requestSignature);
    setUncertainSubmission(null);
    start.reset();
  };

  const handleSelectRun = (runId: string) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      next.set("runId", runId);
      return next;
    });
  };

  const handleReviewSubmit = async (input: {
    id: string;
    decision: RecommendationDecision;
    expectedVersion: number;
    note?: string | undefined;
  }) => {
    const capturedScope = {
      tenantId,
      legalEntityId,
      actorId,
      membershipId,
      permKey: scopedPermKey,
      runId: completedRunId,
      recommendationId: input.id
    };
    setReviewConflict(false);
    setReviewError(null);
    try {
      await review.mutateAsync(input);
      if (
        activeScopeRef.current.tenantId === capturedScope.tenantId &&
        activeScopeRef.current.legalEntityId === capturedScope.legalEntityId &&
        activeScopeRef.current.actorId === capturedScope.actorId &&
        activeScopeRef.current.membershipId === capturedScope.membershipId &&
        activeScopeRef.current.permKey === capturedScope.permKey &&
        activeScopeRef.current.selectedRunId === capturedScope.runId &&
        activeScopeRef.current.reviewTargetId === capturedScope.recommendationId
      ) {
        setReviewTarget(null);
      }
    } catch (err) {
      if (
        activeScopeRef.current.tenantId !== capturedScope.tenantId ||
        activeScopeRef.current.legalEntityId !== capturedScope.legalEntityId ||
        activeScopeRef.current.actorId !== capturedScope.actorId ||
        activeScopeRef.current.membershipId !== capturedScope.membershipId ||
        activeScopeRef.current.permKey !== capturedScope.permKey ||
        activeScopeRef.current.selectedRunId !== capturedScope.runId ||
        activeScopeRef.current.reviewTargetId !== capturedScope.recommendationId
      ) {
        return;
      }
      const kind = classifyApiError(err);
      if (kind === "conflict") {
        setReviewConflict(true);
      } else if (kind === "unauthorized") {
        setReviewError(t("collectionsAnalysis.noReviewPermissionMessage"));
      } else {
        setReviewError(t("collectionsAnalysis.reviewErrorMessage"));
      }
    }
  };

  const filteredRecommendations = useMemo(() => {
    const items = recommendations.data ?? [];
    return items.filter((item) => {
      if (recStatusFilter !== "ALL" && item.status !== recStatusFilter) return false;
      if (recPriorityFilter !== "ALL" && item.priority !== recPriorityFilter) return false;
      return true;
    });
  }, [recommendations.data, recPriorityFilter, recStatusFilter]);

  const customerSummaryCount = useMemo(
    () => summarizeRecommendationCustomers(recommendations.data ?? []),
    [recommendations.data]
  );

  // Keep review dialog synchronized with authoritative refreshed recommendation after 409 conflict
  useEffect(() => {
    if (!reviewTarget || !recommendations.data) return;
    const latest = recommendations.data.find((r) => r.id === reviewTarget.id);
    if (latest && latest.version !== reviewTarget.version) {
      setReviewTarget(latest);
    }
  }, [recommendations.data, reviewTarget]);

  const pageHelp: PageHelpContent = useMemo(
    () => ({
      title: t("collectionsAnalysis.help.title"),
      summary: t("collectionsAnalysis.help.summary"),
      workflowSteps: [
        { step: 1, title: t("collectionsAnalysis.scopeTitle"), description: t("collectionsAnalysis.help.step1") },
        { step: 2, title: t("collectionsAnalysis.start"), description: t("collectionsAnalysis.help.step2") },
        { step: 3, title: t("collectionsAnalysis.recommendationsTitle"), description: t("collectionsAnalysis.help.step3") },
        { step: 4, title: t("collectionsAnalysis.reviewAction"), description: t("collectionsAnalysis.help.step4") }
      ],
      keyConcepts: [
        {
          term: t("collectionsAnalysis.grossOpenDebit"),
          explanation: t("collectionsAnalysis.help.conceptGrossOpen")
        },
        {
          term: t("collectionsAnalysis.openCredit"),
          explanation: t("collectionsAnalysis.help.conceptOpenCredit")
        },
        {
          term: t("collectionsAnalysis.signedNetOpen"),
          explanation: t("collectionsAnalysis.help.conceptSignedNet")
        }
      ],
      proTips: [t("collectionsAnalysis.help.tip1"), t("collectionsAnalysis.help.tip2")],
      faqs: [
        {
          question: t("collectionsAnalysis.help.faq1Q"),
          answer: t("collectionsAnalysis.help.faq1A")
        },
        {
          question: t("collectionsAnalysis.help.faq2Q"),
          answer: t("collectionsAnalysis.help.faq2A")
        }
      ]
    }),
    [t]
  );

  if (!legalEntityId) {
    return (
      <Alert variant="warning" title={t("collectionsAnalysis.noScopeTitle")}>
        {t("collectionsAnalysis.noScopeDescription")}
      </Alert>
    );
  }

  const statusErrorKind = classifyApiError(status.error);
  const resultErrorKind = classifyApiError(result.error);
  const recsErrorKind = classifyApiError(recommendations.error);
  const evidenceErrorKind = classifyApiError(evidence.error);
  const evidenceDetailedErrorKind = classifyAnalysisApiError(evidence.error);
  const runsErrorKind = classifyApiError(runs.error);
  const runsDetailedErrorKind = classifyAnalysisApiError(runs.error);
  const startErrorKind = classifyAnalysisApiError(start.error);
  const cancelErrorKind = classifyAnalysisApiError(cancel.error);

  const isWaitingOrRunning =
    status.data?.status === "Queued" || status.data?.status === "Running";

  const formatMetricCount = (metric: AnalysisMetric | undefined): string =>
    metric ? t("collectionsAnalysis.itemsCount", { count: metric.count }) : t("collectionsAnalysis.notAvailable");

  const renderHeadlineMetrics = (metrics: readonly AnalysisMetric[], version: number) => {
    const currencyGroups = groupMetricsByCurrency(metrics);
    if (currencyGroups.length === 0) {
      return null;
    }

    const showCurrencyHeader = currencyGroups.length > 1;

    return (
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {currencyGroups.map((group) => {
          const groupMetrics = group.metrics;
          const grossOpen = findMetric(groupMetrics, "gross_open_debit");
          const grossOverdue = findMetric(groupMetrics, "gross_overdue_debit");
          const signedNetOpen = findMetric(groupMetrics, "signed_net_open_position");

          const grossDue = findMetric(groupMetrics, "gross_due_debit");
          const openCredit = findMetric(groupMetrics, "open_credit_balance");
          const signedNetDue = findMetric(groupMetrics, "signed_net_due_position");

          if (version < 3 || (!grossOpen && !grossOverdue && !signedNetOpen)) {
            return (
              <div key={group.currency} style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                {showCurrencyHeader && (
                  <div style={{ fontSize: "0.875rem", fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
                    {group.currency}
                  </div>
                )}
                <div
                  style={{
                    display: "grid",
                    gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                    gap: "0.875rem"
                  }}
                >
                  {groupMetrics.slice(0, 3).map((metric) => (
                    <div
                      key={`${metric.code}-${metric.currency}`}
                      style={{
                        backgroundColor: "var(--color-surface-card, #ffffff)",
                        border: "1px solid var(--color-border-default, #cbd5e1)",
                        borderRadius: "var(--radius-lg, 0.75rem)",
                        boxShadow: "var(--shadow-sm)",
                        padding: "1rem 1.25rem"
                      }}
                    >
                      <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)", fontWeight: 600 }}>
                        {t(`collectionsAnalysis.metricLabels.${metric.code}`, { defaultValue: metric.labelAr })}
                      </div>
                      <div style={{ marginTop: "0.35rem", fontSize: "1.25rem", fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
                        {money(metric.amount, metric.currency)}
                      </div>
                      <div style={{ marginTop: "0.2rem", fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                        {formatMetricCount(metric)}
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            );
          }

          // Neutral financial iconography & colors — signed net position is never colored green/red as success/failure
          const headlines = [
            {
              key: "gross_open_debit",
              label: t("collectionsAnalysis.grossOpenDebit"),
              metric: grossOpen,
              helper: formatMetricCount(grossOpen),
              icon: <FileTextIcon size={20} />,
              iconBg: "#f0f9ff",
              iconBorder: "#bae6fd",
              iconColor: "#0284c7"
            },
            {
              key: "gross_overdue_debit",
              label: t("collectionsAnalysis.grossOverdueDebit"),
              metric: grossOverdue,
              helper: formatMetricCount(grossOverdue),
              icon: <ClockIcon size={20} />,
              iconBg: "#fef2f2",
              iconBorder: "#fecaca",
              iconColor: "#dc2626"
            },
            {
              key: "signed_net_open_position",
              label: t("collectionsAnalysis.signedNetOpen"),
              metric: signedNetOpen,
              helper: formatMetricCount(signedNetOpen),
              icon: <SubledgerIcon size={20} />,
              iconBg: "#f1f5f9",
              iconBorder: "#cbd5e1",
              iconColor: "#334155"
            }
          ];

          return (
            <div key={group.currency} style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              {showCurrencyHeader && (
                <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                  <StatusBadge intent="neutral" label={group.currency} size="small" />
                </div>
              )}
              <div
                style={{
                  display: "grid",
                  gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                  gap: "0.875rem"
                }}
              >
                {headlines.map((card) => (
                  <div
                    key={`${group.currency}-${card.key}`}
                    style={{
                      backgroundColor: "var(--color-surface-card, #ffffff)",
                      border: "1px solid var(--color-border-default, #cbd5e1)",
                      borderRadius: "var(--radius-lg, 0.75rem)",
                      boxShadow: "var(--shadow-sm)",
                      padding: "1rem 1.25rem",
                      display: "flex",
                      alignItems: "center",
                      justifyContent: "space-between",
                      gap: "0.75rem"
                    }}
                  >
                    <div style={{ minWidth: 0 }}>
                      <div style={{ fontSize: "0.8125rem", fontWeight: 600, color: "var(--color-content-secondary, #334155)" }}>
                        {card.label}
                      </div>
                      <div style={{ marginTop: "0.3rem", fontSize: "1.35rem", fontWeight: 800, color: "var(--color-content-primary, #0f172a)" }}>
                        {card.metric ? money(card.metric.amount, card.metric.currency) : "—"}
                      </div>
                      <div style={{ marginTop: "0.2rem", fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                        {card.helper}
                      </div>
                    </div>
                    <div
                      style={{
                        width: "42px",
                        height: "42px",
                        flexShrink: 0,
                        borderRadius: "var(--radius-lg, 0.75rem)",
                        backgroundColor: card.iconBg,
                        border: `1px solid ${card.iconBorder}`,
                        color: card.iconColor,
                        display: "flex",
                        alignItems: "center",
                        justifyContent: "center"
                      }}
                    >
                      {card.icon}
                    </div>
                  </div>
                ))}
              </div>

              {/* Supporting financial metrics strip */}
              <div
                style={{
                  display: "flex",
                  flexWrap: "wrap",
                  gap: "1rem",
                  padding: "0.75rem 1rem",
                  backgroundColor: "var(--color-surface-card, #ffffff)",
                  border: "1px solid var(--color-border-default, #cbd5e1)",
                  borderRadius: "var(--radius-md, 0.5rem)",
                  fontSize: "0.8125rem",
                  alignItems: "center",
                  justifyContent: "space-between"
                }}
              >
                <div style={{ display: "flex", flexWrap: "wrap", gap: "1.25rem", alignItems: "center" }}>
                  <span>
                    <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                      {t("collectionsAnalysis.grossDueDebit")}:
                    </span>
                    <strong>{grossDue ? money(grossDue.amount, grossDue.currency) : "—"}</strong>{" "}
                    <span style={{ color: "var(--color-content-muted, #64748b)", fontSize: "0.75rem" }}>
                      ({formatMetricCount(grossDue)})
                    </span>
                  </span>
                  <span>
                    <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                      {t("collectionsAnalysis.openCredit")}:
                    </span>
                    <strong>{openCredit ? money(openCredit.amount, openCredit.currency) : "—"}</strong>{" "}
                    <span style={{ color: "var(--color-content-muted, #64748b)", fontSize: "0.75rem" }}>
                      ({formatMetricCount(openCredit)})
                    </span>
                  </span>
                  <span>
                    <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                      {t("collectionsAnalysis.signedNetDue")}:
                    </span>
                    <strong>{signedNetDue ? money(signedNetDue.amount, signedNetDue.currency) : "—"}</strong>{" "}
                    <span style={{ color: "var(--color-content-muted, #64748b)", fontSize: "0.75rem" }}>
                      ({formatMetricCount(signedNetDue)})
                    </span>
                  </span>
                </div>
                <span style={{ color: "var(--color-content-muted, #64748b)", fontSize: "0.75rem" }}>
                  {`${t("collectionsAnalysis.signedPositionNotice")} (${group.currency})`}
                </span>
              </div>
            </div>
          );
        })}
      </div>
    );
  };

  const visibleHistoryRows = historyExpanded ? historyItems : historyItems.slice(0, 5);
  const isV3Result = (result.data?.definitionVersion ?? 2) >= 3;

  return (
    <ListPage
      title={t("collectionsAnalysis.title")}
      subtitle={t("collectionsAnalysis.subtitle")}
      help={pageHelp}
      primaryAction={
        perm.canCreateRun && !readOnlyLifecycle
          ? {
              label: t("collectionsAnalysis.start"),
              onPress: () => handleStartAnalysis("new"),
              isLoading: start.isPending,
              isDisabled: start.isPending
            }
          : undefined
      }
      secondaryActions={
        perm.canReadHistory ? (
          <Button
            variant="secondary"
            size="compact"
            onPress={() => setHistoryExpanded((prev) => !prev)}
          >
            {historyExpanded
              ? t("collectionsAnalysis.collapseHistory")
              : t("collectionsAnalysis.expandHistory")}
          </Button>
        ) : undefined
      }
    >
      {readOnlyLifecycle && (
        <Alert variant="warning" title={t("collectionsAnalysis.readOnlyTitle")}>
          {t("collectionsAnalysis.readOnlyMessage")}
        </Alert>
      )}

      {/* Compact Analysis Scope & New-Run Cutoff Strip */}
      <Surface
        padding="compact"
        title={t("collectionsAnalysis.scopeTitle")}
        description={
          legalEntity?.name
            ? t("collectionsAnalysis.scopeEntityContext", { entity: legalEntity.name })
            : t("collectionsAnalysis.scopeDescription")
        }
      >
        <div
          style={{
            display: "flex",
            flexWrap: "wrap",
            alignItems: "flex-end",
            justifyContent: "space-between",
            gap: "1rem"
          }}
        >
          <div style={{ display: "flex", flexWrap: "wrap", alignItems: "flex-end", gap: "1rem" }}>
            <label
              style={{
                display: "grid",
                gap: "0.35rem",
                color: "var(--color-content-primary, #0f172a)",
                fontWeight: 600,
                fontSize: "0.875rem"
              }}
            >
              <span>{t("collectionsAnalysis.dueBefore")}</span>
              <input
                aria-label={t("collectionsAnalysis.dueBefore")}
                type="date"
                value={dueBefore}
                onChange={(event) => {
                  setParams((current) => {
                    const next = new URLSearchParams(current);
                    next.set("dueBefore", event.target.value);
                    return next;
                  });
                }}
                style={{
                  minHeight: "2.375rem",
                  border: "1px solid var(--color-border-default, #cbd5e1)",
                  borderRadius: "var(--radius-md, 0.5rem)",
                  paddingInline: "0.75rem",
                  backgroundColor: "#ffffff",
                  color: "var(--color-content-primary, #0f172a)"
                }}
              />
            </label>
            <div
              style={{
                fontSize: "0.8125rem",
                color: "var(--color-content-muted, #64748b)",
                maxWidth: "38rem",
                lineHeight: 1.5
              }}
            >
              <div>{t("collectionsAnalysis.branchScopeNotice")}</div>
              <div>{t("collectionsAnalysis.currentDataNotice")}</div>
            </div>
          </div>

          {result.data && (
            <div
              style={{
                display: "flex",
                flexWrap: "wrap",
                alignItems: "center",
                gap: "0.625rem",
                padding: "0.5rem 0.75rem",
                backgroundColor: "var(--color-surface-subtle, #f8fafc)",
                border: "1px solid var(--color-border-subtle, #e2e8f0)",
                borderRadius: "var(--radius-md, 0.5rem)",
                fontSize: "0.8125rem"
              }}
            >
              <StatusBadge intent="success" label={t("collectionsAnalysis.savedSnapshotBadge")} size="small" />
              <span>
                {t("collectionsAnalysis.resultCutoffLabel")}:{" "}
                <strong>
                  <LocalDateDisplay value={result.data.cutoffDate} />
                </strong>
              </span>
              <span>
                {t("collectionsAnalysis.publishedAt")}{" "}
                <strong>
                  <DateTimeDisplay value={result.data.publishedAt} type="datetime" />
                </strong>
              </span>
                <span style={{ color: "var(--color-content-muted, #64748b)" }}>
                  {t("collectionsAnalysis.savedSnapshotDescription")}
                </span>
            </div>
          )}
        </div>
      </Surface>

      {slowAck && start.isPending && (
        <div role="status" aria-live="polite">
          <Alert variant="info" title={t("collectionsAnalysis.waitingTitle")}>
            {t("collectionsAnalysis.slowAckNotice")}
          </Alert>
        </div>
      )}

      {existingRunNotice && (
        <div role="status" aria-live="polite">
          <Alert variant="info" title={t("collectionsAnalysis.existingRunReusedTitle")}>
            {t("collectionsAnalysis.existingRunReusedMessage")}
          </Alert>
        </div>
      )}

      {cancelRaceCompletedNotice && (
        <div role="status" aria-live="polite">
          <Alert variant="info" title={t("collectionsAnalysis.cancelRaceCompletedTitle")}>
            {t("collectionsAnalysis.cancelRaceCompletedMessage")}
          </Alert>
        </div>
      )}

      {start.isError && startErrorKind === "processing_paused" && (
        <div role="status" aria-live="polite">
          <Alert variant="warning" title={t("collectionsAnalysis.processingPausedTitle")}>
            {uncertainSubmission?.state === "uncertain"
              ? t("collectionsAnalysis.processingPausedWithUncertain")
              : t("collectionsAnalysis.processingPausedMessage")}
          </Alert>
        </div>
      )}

      {start.isError && startErrorKind === "admission_capacity" && (
        <div role="status" aria-live="polite">
          <Alert variant="warning" title={t("collectionsAnalysis.admissionCapacityTitle")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <span>{t("collectionsAnalysis.admissionCapacityMessage")}</span>
              {perm.canCreateRun && !readOnlyLifecycle && (
                <div>
                  <Button
                    size="compact"
                    variant="secondary"
                    isLoading={start.isPending}
                    onPress={() => handleStartAnalysis(uncertainSubmission ? "recover" : "new")}
                  >
                    {t("collectionsAnalysis.startNewRunAfterFailure")}
                  </Button>
                </div>
              )}
            </div>
          </Alert>
        </div>
      )}

      {start.isError && startErrorKind === "idempotency_conflict" && (
        <Alert variant="warning" title={t("collectionsAnalysis.idempotencyConflictTitle")}>
          {t("collectionsAnalysis.idempotencyConflictMessage")}
        </Alert>
      )}

      {start.isError && startErrorKind === "module_unavailable" && (
        <Alert variant="warning" title={t("collectionsAnalysis.moduleUnavailableTitle")}>
          {t("collectionsAnalysis.moduleUnavailableMessage")}
        </Alert>
      )}

      {uncertainSubmission?.state === "uncertain" && startErrorKind !== "processing_paused" && (
        <div role="status" aria-live="polite">
          <Alert variant="warning" title={t("collectionsAnalysis.uncertainSubmissionTitle")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <span>
                {uncertainSubmission.persisted === false
                  ? t("collectionsAnalysis.uncertainSubmissionInMemoryMessage")
                  : t("collectionsAnalysis.uncertainSubmissionMessage")}
              </span>
              <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
                {perm.canCreateRun && !readOnlyLifecycle && (
                  <Button
                    size="compact"
                    variant="primary"
                    isLoading={start.isPending}
                    onPress={() => handleStartAnalysis("recover")}
                  >
                    {t("collectionsAnalysis.recoverSubmission")}
                  </Button>
                )}
                {perm.canReadHistory && (
                  <Button
                    size="compact"
                    variant="secondary"
                    onPress={() => void runs.refetch()}
                  >
                    {t("collectionsAnalysis.checkSavedHistory")}
                  </Button>
                )}
                <Button
                  size="compact"
                  variant="ghost"
                  onPress={handleDiscardUncertainSubmission}
                >
                  {t("collectionsAnalysis.discardAndStartFresh")}
                </Button>
              </div>
            </div>
          </Alert>
        </div>
      )}

      {start.isError &&
        startErrorKind !== "processing_paused" &&
        startErrorKind !== "admission_capacity" &&
        startErrorKind !== "idempotency_conflict" &&
        startErrorKind !== "module_unavailable" &&
        uncertainSubmission?.state !== "uncertain" && (
          <Alert variant="danger" title={t("collectionsAnalysis.runErrorTitle")}>
            {t("collectionsAnalysis.runError")}
          </Alert>
        )}

      {/* State 1: Not requested / no selected run (no redundant primary button) */}
      {!selectedRunId && (
        <EmptyState
          title={t("collectionsAnalysis.notRequestedTitle")}
          description={t("collectionsAnalysis.notRequestedDescription")}
        />
      )}

      {/* Selected Run Status States */}
      {selectedRunId && !(perm.canReadHistory || perm.canReadOwn) && (
        <Alert variant="warning" title={t("collectionsAnalysis.noStatusPermissionTitle")}>
          {t("collectionsAnalysis.noStatusPermissionMessage")}
        </Alert>
      )}

      {selectedRunId && (perm.canReadHistory || perm.canReadOwn) && status.isLoading && (
        <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingResult")} />
      )}

      {selectedRunId && status.isError && statusErrorKind === "unauthorized" && (
        <Alert variant="warning" title={t("collectionsAnalysis.noStatusPermissionTitle")}>
          {t("collectionsAnalysis.noStatusPermissionMessage")}
        </Alert>
      )}

      {selectedRunId && status.isError && statusErrorKind === "unavailable" && (
        <Alert variant="warning" title={t("collectionsAnalysis.unavailableResultTitle")}>
          {t("collectionsAnalysis.unavailableResultMessage")}
        </Alert>
      )}

      {selectedRunId && status.isError && statusErrorKind === "network" && (
        <ErrorState
          title={t("collectionsAnalysis.statusNetworkErrorTitle")}
          message={t("collectionsAnalysis.statusNetworkErrorMessage")}
          onRetry={() => void status.refetch()}
        />
      )}

      {/* State 2 & 3: Waiting (Queued) / Processing (Running) */}
      {selectedRunId && isWaitingOrRunning && status.data && (
        <div role="status" aria-live="polite">
          <Surface padding="normal">
            <div
              style={{
                display: "flex",
                flexWrap: "wrap",
                alignItems: "center",
                justifyContent: "space-between",
                gap: "1rem"
              }}
            >
              <div style={{ display: "flex", alignItems: "center", gap: "0.875rem" }}>
                <Spinner size="medium" />
                <div>
                  <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                    <strong style={{ fontSize: "1rem", color: "var(--color-content-primary, #0f172a)" }}>
                      {cancellationPendingRunId === selectedRunId
                        ? t("collectionsAnalysis.cancellationPendingTitle")
                        : status.data.status === "Queued"
                          ? t("collectionsAnalysis.waitingTitle")
                          : t("collectionsAnalysis.processingTitle")}
                    </strong>
                    <StatusBadge
                      size="small"
                      intent={cancellationPendingRunId === selectedRunId ? "warning" : "info"}
                      label={t(`collectionsAnalysis.statuses.${status.data.status}`)}
                    />
                  </div>
                  <p style={{ margin: "0.25rem 0 0", fontSize: "0.875rem", color: "var(--color-content-muted, #64748b)" }}>
                    {cancellationPendingRunId === selectedRunId
                      ? t("collectionsAnalysis.cancellationPendingMessage")
                      : t("collectionsAnalysis.inProgress")}
                  </p>
                </div>
              </div>

              {perm.canCancel && !readOnlyLifecycle && cancellationPendingRunId !== selectedRunId && (
                <Button
                  variant="danger"
                  size="compact"
                  isLoading={cancel.isPending}
                  isDisabled={cancel.isPending}
                  onPress={() =>
                    cancel.mutate(selectedRunId, {
                      onSuccess: () => {
                        setCancellationPendingRunId(selectedRunId);
                      }
                    })
                  }
                >
                  {t("collectionsAnalysis.cancelRun")}
                </Button>
              )}
            </div>
            {cancel.isError && (
              <div style={{ marginTop: "0.75rem" }}>
                <Alert variant="danger" title={t("collectionsAnalysis.cancelErrorTitle")}>
                  {cancelErrorKind === "unauthorized"
                    ? t("collectionsAnalysis.cancelUnauthorizedMessage")
                    : cancelErrorKind === "unavailable"
                      ? t("collectionsAnalysis.cancelUnavailableMessage")
                      : t("collectionsAnalysis.cancelErrorMessage")}
                </Alert>
              </div>
            )}
          </Surface>
        </div>
      )}

      {/* State 7: Failed Analysis */}
      {selectedRunId && status.data?.status === "Failed" && (() => {
        const failureReason = classifyRunFailureCode(status.data.failureCode);
        const failTitle =
          failureReason === "dataset_limit_reached"
            ? t("collectionsAnalysis.failedDatasetLimitTitle")
            : failureReason === "source_unavailable"
              ? t("collectionsAnalysis.failedSourceUnavailableTitle")
              : failureReason === "processing_paused"
                ? t("collectionsAnalysis.failedPausedTitle")
                : t("collectionsAnalysis.failedTitle");
        const failDesc =
          failureReason === "dataset_limit_reached"
            ? t("collectionsAnalysis.failedDatasetLimitDescription")
            : failureReason === "source_unavailable"
              ? t("collectionsAnalysis.failedSourceUnavailableDescription")
              : failureReason === "processing_paused"
                ? t("collectionsAnalysis.failedPausedDescription")
                : t("collectionsAnalysis.failedDescription");

        return (
          <div role="status" aria-live="polite">
            <Alert variant="danger" title={failTitle}>
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                <span>{failDesc}</span>
                <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
                  {failureReason !== "dataset_limit_reached" && perm.canCreateRun && !readOnlyLifecycle && (
                    <Button
                      size="compact"
                      variant="primary"
                      isLoading={start.isPending}
                      onPress={() => handleStartAnalysis("forceNew")}
                    >
                      {t("collectionsAnalysis.startNewRunAfterFailure")}
                    </Button>
                  )}
                  <Button
                    size="compact"
                    variant="secondary"
                    onPress={() => void status.refetch()}
                  >
                    {t("collectionsAnalysis.refreshStatus")}
                  </Button>
                </div>
              </div>
            </Alert>
          </div>
        );
      })()}

      {/* State 11: Cancelled Analysis */}
      {selectedRunId && status.data?.status === "Cancelled" && (
        <div role="status" aria-live="polite">
          <Alert variant="warning" title={t("collectionsAnalysis.cancelledTitle")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <span>{t("collectionsAnalysis.cancelledDescription")}</span>
              {perm.canCreateRun && !readOnlyLifecycle && (
                <div>
                  <Button
                    size="compact"
                    variant="secondary"
                    isLoading={start.isPending}
                    onPress={() => handleStartAnalysis("forceNew")}
                  >
                    {t("collectionsAnalysis.startNewRunAfterFailure")}
                  </Button>
                </div>
              )}
            </div>
          </Alert>
        </div>
      )}

      {/* Completed Run: Result, Metrics, Warnings, and Decision Tabs */}
      {isRunCompleted && (
        <>
          {!perm.canReadResult ? (
            <Alert variant="warning" title={t("collectionsAnalysis.noResultPermissionTitle")}>
              {t("collectionsAnalysis.noResultPermissionMessage")}
            </Alert>
          ) : result.isLoading ? (
            <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingPublishedResources")} />
          ) : result.isError ? (
            resultErrorKind === "unauthorized" ? (
              <Alert variant="warning" title={t("collectionsAnalysis.noResultPermissionTitle")}>
                {t("collectionsAnalysis.noResultPermissionMessage")}
              </Alert>
            ) : resultErrorKind === "unavailable" ? (
              <Alert variant="warning" title={t("collectionsAnalysis.unavailableResultTitle")}>
                {t("collectionsAnalysis.unavailableResultMessage")}
              </Alert>
            ) : (
              <ErrorState
                title={t("collectionsAnalysis.resultErrorTitle")}
                message={t("collectionsAnalysis.resultErrorMessage")}
                onRetry={() => void result.refetch()}
              />
            )
          ) : result.data ? (
            <>
              {/* Headline 3 KPIs + Supporting Metrics Strip */}
              <section aria-label={t("collectionsAnalysis.metricsTitle")}>
                {renderHeadlineMetrics(result.data.metrics, result.data.definitionVersion)}
              </section>

              {/* Decision-First Tabbed Workspace: Recommendations First */}
              <Surface padding="normal">
                <Tabs defaultSelectedKey="recommendations">
                  <TabList aria-label={t("collectionsAnalysis.workspaceTabsLabel")}>
                    <Tab
                      id="recommendations"
                      badge={
                        perm.canReadRecommendations && recommendations.data ? (
                          <StatusBadge size="small" intent="info" label={String(recommendations.data.length)} />
                        ) : undefined
                      }
                    >
                      {t("collectionsAnalysis.recommendationsTitle")}
                    </Tab>
                    <Tab
                      id="customers"
                      badge={
                        <StatusBadge size="small" intent="neutral" label={String(result.data.partySummaries.length)} />
                      }
                    >
                      {t("collectionsAnalysis.partiesTitle")}
                    </Tab>
                    <Tab
                      id="evidence"
                      badge={
                        perm.canReadEvidence && evidenceItems.length > 0 ? (
                          <StatusBadge size="small" intent="neutral" label={String(evidenceItems.length)} />
                        ) : undefined
                      }
                    >
                      {t("collectionsAnalysis.evidenceTitle")}
                    </Tab>
                  </TabList>

                  {/* TAB 1: Recommendations */}
                  <TabPanel id="recommendations">
                    {!perm.canReadRecommendations ? (
                      <Alert variant="warning" title={t("collectionsAnalysis.noRecommendationsPermissionTitle")}>
                        {t("collectionsAnalysis.noRecommendationsPermissionMessage")}
                      </Alert>
                    ) : recommendations.isLoading ? (
                      <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingPublishedResources")} />
                    ) : recommendations.isError ? (
                      recsErrorKind === "unauthorized" ? (
                        <Alert variant="warning" title={t("collectionsAnalysis.noRecommendationsPermissionTitle")}>
                          {t("collectionsAnalysis.noRecommendationsPermissionMessage")}
                        </Alert>
                      ) : recsErrorKind === "unavailable" ? (
                        <Alert variant="warning" title={t("collectionsAnalysis.unavailableResultTitle")}>
                          {t("collectionsAnalysis.unavailableResultMessage")}
                        </Alert>
                      ) : (
                        <ErrorState
                          title={t("collectionsAnalysis.recommendationsErrorTitle")}
                          message={t("collectionsAnalysis.recommendationsErrorMessage")}
                          onRetry={() => void recommendations.refetch()}
                        />
                      )
                    ) : recommendations.isSuccess && recommendations.data.length === 0 ? (
                      <Alert variant="success" title={t("collectionsAnalysis.noRecommendationTitle")}>
                        {t("collectionsAnalysis.noRecommendation")}
                      </Alert>
                    ) : recommendations.data ? (
                      <div style={{ display: "flex", flexDirection: "column", gap: "0.875rem" }}>
                        <div
                          style={{
                            display: "flex",
                            flexWrap: "wrap",
                            alignItems: "center",
                            justifyContent: "space-between",
                            gap: "0.75rem",
                            padding: "0.625rem 0.875rem",
                            backgroundColor: "var(--color-surface-subtle, #f8fafc)",
                            border: "1px solid var(--color-border-subtle, #e2e8f0)",
                            borderRadius: "var(--radius-md, 0.5rem)"
                          }}
                        >
                          <div style={{ fontSize: "0.8125rem", color: "var(--color-content-secondary, #334155)" }}>
                            <strong>
                              {customerSummaryCount.unidentifiedCount > 0
                                ? t("collectionsAnalysis.recommendationSummaryWithUnidentified", {
                                    count: recommendations.data.length,
                                    customers: customerSummaryCount.knownCount,
                                    unidentified: customerSummaryCount.unidentifiedCount
                                  })
                                : t("collectionsAnalysis.recommendationSummaryCount", {
                                    count: recommendations.data.length,
                                    customers: customerSummaryCount.knownCount
                                  })}
                            </strong>
                            {" — "}
                            <span>{t("collectionsAnalysis.advisoryNotice")}</span>
                          </div>

                          {/* Status & Priority Filter Chips */}
                          <div style={{ display: "flex", flexWrap: "wrap", gap: "0.375rem" }}>
                            {(["ALL", "Open", "Accepted", "Deferred", "Rejected"] as const).map((statusKey) => (
                              <Button
                                key={statusKey}
                                size="compact"
                                variant={recStatusFilter === statusKey ? "primary" : "secondary"}
                                onPress={() => setRecStatusFilter(statusKey)}
                              >
                                {statusKey === "ALL"
                                  ? t("collectionsAnalysis.filterAll")
                                  : t(`collectionsAnalysis.recommendationStatuses.${statusKey}`)}
                              </Button>
                            ))}
                            {(["ALL", "High", "Medium"] as const).map((priorityKey) => (
                              <Button
                                key={`prio-${priorityKey}`}
                                size="compact"
                                variant={recPriorityFilter === priorityKey ? "primary" : "ghost"}
                                onPress={() => setRecPriorityFilter(priorityKey)}
                              >
                                {priorityKey === "ALL"
                                  ? t("collectionsAnalysis.allPriorities")
                                  : t(`collectionsAnalysis.priorities.${priorityKey}`)}
                              </Button>
                            ))}
                          </div>
                        </div>

                        {filteredRecommendations.length === 0 ? (
                          <EmptyState
                            title={t("collectionsAnalysis.filteredEmptyTitle")}
                            description={t("collectionsAnalysis.filteredEmptyDescription")}
                            action={
                              <Button
                                variant="secondary"
                                size="compact"
                                onPress={() => {
                                  setRecStatusFilter("ALL");
                                  setRecPriorityFilter("ALL");
                                }}
                              >
                                {t("collectionsAnalysis.clearFilters")}
                              </Button>
                            }
                          />
                        ) : (
                          <div style={{ display: "grid", gap: "0.75rem" }}>
                            {filteredRecommendations.map((item) => (
                              <div
                                key={item.id}
                                style={{
                                  display: "flex",
                                  flexWrap: "wrap",
                                  alignItems: "center",
                                  justifyContent: "space-between",
                                  gap: "0.875rem",
                                  padding: "1rem",
                                  backgroundColor: "var(--color-surface-card, #ffffff)",
                                  border: "1px solid var(--color-border-default, #cbd5e1)",
                                  borderRadius: "var(--radius-md, 0.5rem)",
                                  boxShadow: "var(--shadow-xs)"
                                }}
                              >
                                <div style={{ flex: "1 1 18rem", minWidth: 0, display: "grid", gap: "0.35rem" }}>
                                  <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center", gap: "0.5rem" }}>
                                    <strong style={{ fontSize: "0.9375rem", color: "var(--color-content-primary, #0f172a)" }}>
                                      {item.partyLabel ?? t("collectionsAnalysis.unnamedCustomer")}
                                    </strong>
                                    <StatusBadge
                                      size="small"
                                      intent={
                                        item.priority === "High"
                                          ? "danger"
                                          : item.priority === "Medium"
                                            ? "warning"
                                            : "neutral"
                                      }
                                      label={t(`collectionsAnalysis.priorities.${item.priority}`)}
                                    />
                                    <StatusBadge
                                      size="small"
                                      intent={
                                        item.status === "Accepted"
                                          ? "success"
                                          : item.status === "Rejected"
                                            ? "danger"
                                            : item.status === "Deferred"
                                              ? "warning"
                                              : "info"
                                      }
                                      label={t(`collectionsAnalysis.recommendationStatuses.${item.status}`)}
                                    />
                                    <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                                      {t(`collectionsAnalysis.rules.${item.ruleCode}`, {
                                        defaultValue: t("collectionsAnalysis.defaultRuleLabel")
                                      })}
                                    </span>
                                  </div>

                                  <div style={{ fontSize: "0.875rem", color: "var(--color-content-secondary, #334155)", lineHeight: 1.5 }}>
                                    <RecommendationExplanation recommendation={item} />
                                  </div>

                                  {item.sourceReference && (
                                    <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)" }}>
                                      {t("collectionsAnalysis.sourceReference")}:{" "}
                                      <BidiText>{item.sourceReference}</BidiText>
                                    </div>
                                  )}
                                </div>

                                <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem", alignItems: "center" }}>
                                  <Button
                                    size="compact"
                                    variant="secondary"
                                    onPress={() => setDrawerSelection({ kind: "recommendation", item })}
                                  >
                                    {t("collectionsAnalysis.viewEvidence")}
                                  </Button>
                                  {perm.canReview && !readOnlyLifecycle && item.status === "Open" && (
                                    <Button
                                      size="compact"
                                      variant="primary"
                                      onPress={() => {
                                        setReviewConflict(false);
                                        setReviewError(null);
                                        setReviewTarget(item);
                                      }}
                                    >
                                      {t("collectionsAnalysis.reviewAction")}
                                    </Button>
                                  )}
                                </div>
                              </div>
                            ))}
                          </div>
                        )}
                      </div>
                    ) : null}
                  </TabPanel>

                  {/* TAB 2: Customer Concentration (Governed Table with full readable columns) */}
                  <TabPanel id="customers">
                    {result.data.partySummaries.length === 0 ? (
                      <EmptyState title={t("collectionsAnalysis.noRows")} />
                    ) : (
                      <Table density="compact" isStriped>
                        <TableHeader>
                          <TableRow>
                            <TableHead style={{ minWidth: "180px" }}>{t("collectionsAnalysis.customer")}</TableHead>
                            {isV3Result ? (
                              <>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.grossOpenDebit")}</TableHead>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.grossOverdueDebit")}</TableHead>
                                <TableHead align="end" style={{ minWidth: "135px" }}>{t("collectionsAnalysis.openCredit")}</TableHead>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.signedNetOpen")}</TableHead>
                              </>
                            ) : (
                              <>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.openBalance")}</TableHead>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.overdueBalance")}</TableHead>
                              </>
                            )}
                            <TableHead align="end" style={{ minWidth: "95px" }}>{t("collectionsAnalysis.openItems")}</TableHead>
                            <TableHead style={{ minWidth: "105px" }}>{t("collectionsAnalysis.actions")}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {result.data.partySummaries.map((party, idx) => (
                            <TableRow key={party.partyId ?? `${party.label}-${idx}`}>
                              <TableCell style={{ fontWeight: 600 }}>{party.label}</TableCell>
                              {isV3Result ? (
                                <>
                                  <TableCell align="end">{money(party.grossOpenDebitAmount, party.currency)}</TableCell>
                                  <TableCell align="end">{money(party.grossOverdueDebitAmount, party.currency)}</TableCell>
                                  <TableCell align="end">{money(party.openCreditAmount, party.currency)}</TableCell>
                                  <TableCell align="end">{money(party.signedNetOpenAmount, party.currency)}</TableCell>
                                </>
                              ) : (
                                <>
                                  <TableCell align="end">{money(party.openAmount, party.currency)}</TableCell>
                                  <TableCell align="end">{money(party.overdueAmount, party.currency)}</TableCell>
                                </>
                              )}
                              <TableCell align="end">{party.openItemCount}</TableCell>
                              <TableCell>
                                <Button
                                  size="compact"
                                  variant="secondary"
                                  onPress={() => setDrawerSelection({ kind: "party", item: party })}
                                >
                                  {t("collectionsAnalysis.inspect")}
                                </Button>
                              </TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                    )}
                  </TabPanel>

                  {/* TAB 3: Supporting Evidence (Governed Table with full readable columns) */}
                  <TabPanel id="evidence">
                    {!perm.canReadEvidence ? (
                      <Alert variant="warning" title={t("collectionsAnalysis.noEvidencePermissionTitle")}>
                        {t("collectionsAnalysis.noEvidencePermissionMessage")}
                      </Alert>
                    ) : evidence.isError ? (
                      evidenceErrorKind === "unauthorized" ? (
                        <Alert variant="warning" title={t("collectionsAnalysis.noEvidencePermissionTitle")}>
                          {t("collectionsAnalysis.noEvidencePermissionMessage")}
                        </Alert>
                      ) : evidenceErrorKind === "unavailable" ? (
                        <Alert variant="warning" title={t("collectionsAnalysis.unavailableResultTitle")}>
                          {t("collectionsAnalysis.unavailableResultMessage")}
                        </Alert>
                      ) : evidenceDetailedErrorKind === "cursor_invalid" ? (
                        <Alert variant="warning" title={t("collectionsAnalysis.cursorInvalidTitle")}>
                          <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                            <span>{t("collectionsAnalysis.cursorInvalidMessage")}</span>
                            <div>
                              <Button
                                size="compact"
                                variant="secondary"
                                onPress={() =>
                                  void queryClient.resetQueries({
                                    queryKey: collectionsAnalysisKeys.evidence(
                                      completedRunId ?? "",
                                      tenantId,
                                      legalEntityId,
                                      scopedPermKey
                                    )
                                  })
                                }
                              >
                                {t("collectionsAnalysis.reloadFromStart")}
                              </Button>
                            </div>
                          </div>
                        </Alert>
                      ) : (
                        <ErrorState
                          title={t("collectionsAnalysis.evidenceErrorTitle")}
                          message={t("collectionsAnalysis.evidenceErrorMessage")}
                          onRetry={() => void evidence.refetch()}
                        />
                      )
                    ) : (
                      <div style={{ display: "flex", flexDirection: "column", gap: "0.875rem" }}>
                        {result.data.warnings.includes("analysis.evidence_sampled") && (
                          <Alert variant="warning" title={t("collectionsAnalysis.sampledEvidenceTitle")}>
                            {t("collectionsAnalysis.warnings.analysis.evidence_sampled")}
                          </Alert>
                        )}
                        {evidence.isLoading && evidenceItems.length === 0 ? (
                          <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingPublishedResources")} />
                        ) : evidenceItems.length === 0 ? (
                          <EmptyState title={t("collectionsAnalysis.noEvidence")} />
                        ) : (
                          <Table density="compact" isStriped>
                            <TableHeader>
                              <TableRow>
                                <TableHead style={{ minWidth: "180px" }}>{t("collectionsAnalysis.customer")}</TableHead>
                                <TableHead style={{ minWidth: "155px" }}>{t("collectionsAnalysis.sourceReference")}</TableHead>
                                <TableHead style={{ minWidth: "135px" }}>{t("collectionsAnalysis.evidenceType")}</TableHead>
                                <TableHead style={{ minWidth: "130px" }}>{t("collectionsAnalysis.dueDate")}</TableHead>
                                <TableHead align="end" style={{ minWidth: "145px" }}>{t("collectionsAnalysis.openBalance")}</TableHead>
                                <TableHead style={{ minWidth: "240px" }}>{t("collectionsAnalysis.explanation")}</TableHead>
                                <TableHead style={{ minWidth: "105px" }}>{t("collectionsAnalysis.actions")}</TableHead>
                              </TableRow>
                            </TableHeader>
                            <TableBody>
                              {evidenceItems.map((ev, idx) => (
                                <TableRow key={ev.sourceItemId ?? `${ev.sourceReference}-${idx}`}>
                                  <TableCell style={{ fontWeight: 600 }}>
                                    {ev.partyLabel ?? t("collectionsAnalysis.unnamedCustomer")}
                                  </TableCell>
                                  <TableCell>
                                    <BidiText>{ev.sourceReference}</BidiText>
                                  </TableCell>
                                  <TableCell>
                                    <StatusBadge
                                      size="small"
                                      intent={
                                        ev.evidenceType === "overdue_receivable"
                                          ? "danger"
                                          : ev.evidenceType === "available_credit"
                                            ? "info"
                                            : "neutral"
                                      }
                                      label={t(`collectionsAnalysis.evidenceTypes.${ev.evidenceType}`, {
                                        defaultValue: t("collectionsAnalysis.unknownEvidence")
                                      })}
                                    />
                                  </TableCell>
                                  <TableCell>
                                    {ev.dueDate ? <LocalDateDisplay value={ev.dueDate} /> : "—"}
                                  </TableCell>
                                  <TableCell align="end">{money(ev.openAmount, ev.currency)}</TableCell>
                                  <TableCell>
                                    {isArabic ? ev.explanation : ev.explanationEn ?? ev.explanation}
                                  </TableCell>
                                  <TableCell>
                                    <Button
                                      size="compact"
                                      variant="secondary"
                                      onPress={() => setDrawerSelection({ kind: "evidence", item: ev })}
                                    >
                                      {t("collectionsAnalysis.inspect")}
                                    </Button>
                                  </TableCell>
                                </TableRow>
                              ))}
                            </TableBody>
                          </Table>
                        )}
                        {evidence.hasNextPage && (
                          <div style={{ display: "flex", justifyContent: "center" }}>
                            <Button
                              variant="secondary"
                              isDisabled={evidence.isFetchingNextPage}
                              onPress={() => void evidence.fetchNextPage()}
                            >
                              {t("collectionsAnalysis.loadMoreEvidence")}
                            </Button>
                          </div>
                        )}
                      </div>
                    )}
                  </TabPanel>
                </Tabs>
              </Surface>

              {/* Concise scope & completeness notices placed after the primary decision workspace */}
              {result.data.warnings.length > 0 && (
                <Alert variant="warning" title={t("collectionsAnalysis.warningsTitle")}>
                  <ul style={{ margin: 0, paddingInlineStart: "1.25rem", display: "grid", gap: "0.25rem" }}>
                    {result.data.warnings.map((warning) => (
                      <li key={warning}>
                        {t(`collectionsAnalysis.warnings.${warning}`, {
                          defaultValue: t("collectionsAnalysis.unknownWarning")
                        })}
                      </li>
                    ))}
                  </ul>
                </Alert>
              )}
            </>
          ) : null}
        </>
      )}

      {/* Compact Saved Analysis History (Auto-height Table, zero excess empty whitespace) */}
      <Surface
        padding="compact"
        title={t("collectionsAnalysis.historyTitle")}
        description={t("collectionsAnalysis.historyDescription")}
        headerActions={
          perm.canReadHistory && historyItems.length > 5 ? (
            <Button
              size="compact"
              variant="ghost"
              onPress={() => setHistoryExpanded((prev) => !prev)}
            >
              {historyExpanded
                ? t("collectionsAnalysis.collapseHistory")
                : t("collectionsAnalysis.expandHistory")}
            </Button>
          ) : undefined
        }
      >
        {!perm.canReadHistory ? (
          <Alert variant="info" title={t("collectionsAnalysis.noHistoryPermissionTitle")}>
            {t("collectionsAnalysis.noHistoryPermissionMessage")}
          </Alert>
        ) : runs.isError ? (
          runsErrorKind === "unauthorized" ? (
            <Alert variant="info" title={t("collectionsAnalysis.noHistoryPermissionTitle")}>
              {t("collectionsAnalysis.noHistoryPermissionMessage")}
            </Alert>
          ) : runsDetailedErrorKind === "cursor_invalid" ? (
            <Alert variant="warning" title={t("collectionsAnalysis.cursorInvalidTitle")}>
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                <span>{t("collectionsAnalysis.cursorInvalidMessage")}</span>
                <div>
                  <Button
                    size="compact"
                    variant="secondary"
                    onPress={() =>
                      void queryClient.resetQueries({
                        queryKey: collectionsAnalysisKeys.runs(tenantId, legalEntityId, scopedPermKey)
                      })
                    }
                  >
                    {t("collectionsAnalysis.reloadFromStart")}
                  </Button>
                </div>
              </div>
            </Alert>
          ) : (
            <ErrorState
              title={t("collectionsAnalysis.historyErrorTitle")}
              message={t("collectionsAnalysis.historyErrorMessage")}
              onRetry={() => void runs.refetch()}
            />
          )
        ) : runs.isLoading && historyItems.length === 0 ? (
          <LoadingState variant="skeleton" message={t("collectionsAnalysis.loadingResult")} />
        ) : visibleHistoryRows.length === 0 ? (
          <p style={{ margin: "0.5rem 0", fontSize: "0.875rem", color: "var(--color-content-muted, #64748b)" }}>
            {t("collectionsAnalysis.noHistory")}
          </p>
        ) : (
          <>
            <Table density="compact" isStriped>
              <TableHeader>
                <TableRow>
                  <TableHead style={{ minWidth: "160px" }}>{t("collectionsAnalysis.analysisDate")}</TableHead>
                  <TableHead style={{ minWidth: "180px" }}>{t("collectionsAnalysis.branchScope")}</TableHead>
                  <TableHead style={{ minWidth: "185px" }}>{t("collectionsAnalysis.requestedAt")}</TableHead>
                  <TableHead style={{ minWidth: "130px" }}>{t("collectionsAnalysis.status")}</TableHead>
                  <TableHead style={{ minWidth: "185px" }}>{t("collectionsAnalysis.completedAt")}</TableHead>
                  <TableHead style={{ minWidth: "135px" }}>{t("collectionsAnalysis.openResult")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {visibleHistoryRows.map((run) => (
                  <TableRow key={run.id} isSelected={run.id === selectedRunId}>
                    <TableCell>
                      {run.dueBefore ? formatBusinessDate(run.dueBefore, isArabic) : "—"}
                    </TableCell>
                    <TableCell>
                      {run.branchId
                        ? authorizedBranches.find((branch) => branch.id === run.branchId)?.name ?? t("collectionsAnalysis.authorizedHistoricalBranch")
                        : t("collectionsAnalysis.allAuthorizedBranches")}
                    </TableCell>
                    <TableCell>
                      <DateTimeDisplay value={run.requestedAt} type="datetime" />
                    </TableCell>
                    <TableCell>
                      <StatusBadge
                        size="small"
                        intent={getRunStatusIntent(run.status)}
                        label={t(`collectionsAnalysis.statuses.${run.status}`)}
                      />
                    </TableCell>
                    <TableCell>
                      {run.completedAt ? <DateTimeDisplay value={run.completedAt} type="datetime" /> : "—"}
                    </TableCell>
                    <TableCell>
                      <Button
                        size="compact"
                        variant={run.id === selectedRunId ? "primary" : "secondary"}
                        onPress={() => handleSelectRun(run.id)}
                      >
                        {run.id === selectedRunId
                          ? t("collectionsAnalysis.viewing")
                          : t("collectionsAnalysis.view")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            {historyExpanded && runs.hasNextPage && (
              <div style={{ display: "flex", justifyContent: "center", marginTop: "0.75rem" }}>
                <Button
                  variant="secondary"
                  size="compact"
                  isDisabled={runs.isFetchingNextPage}
                  onPress={() => void runs.fetchNextPage()}
                >
                  {t("collectionsAnalysis.loadMoreHistory")}
                </Button>
              </div>
            )}
          </>
        )}
      </Surface>

      {/* Focused Recommendation Review Modal */}
      <CollectionsRecommendationReviewDialog
        recommendation={reviewTarget}
        isOpen={Boolean(reviewTarget)}
        onClose={() => {
          setReviewTarget(null);
          setReviewConflict(false);
          setReviewError(null);
        }}
        onSubmit={handleReviewSubmit}
        isPending={review.isPending}
        isReadOnly={readOnlyLifecycle}
        canReview={perm.canReview}
        conflictError={reviewConflict}
        submitError={reviewError}
      />

      {/* Detail & Evidence QuickPeekDrawer */}
      <CollectionsDetailDrawer
        selection={drawerSelection}
        onClose={() => setDrawerSelection(null)}
        runId={completedRunId}
        tenantId={tenantId}
        legalEntityId={legalEntityId}
        permKey={scopedPermKey}
        evidenceItems={evidenceItems}
        evidenceNextCursor={latestEvidenceNextCursor}
        recommendations={recommendations.data ?? []}
        canReadSubledger={perm.canReadSubledger}
        canReadEvidence={perm.canReadEvidence}
        canReview={perm.canReview}
        isReadOnly={readOnlyLifecycle}
        definitionVersion={result.data?.definitionVersion ?? 3}
        onOpenReview={(rec) => {
          setReviewConflict(false);
          setReviewError(null);
          setReviewTarget(rec);
        }}
      />
    </ListPage>
  );
}
