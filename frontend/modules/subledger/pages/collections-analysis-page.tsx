import React, { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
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
  ShieldCheckIcon,
  Spinner,
  Tab,
  TabList,
  TabPanel,
  Tabs
} from "../../../components/primitives/index.ts";
import { DataGrid, type DataGridColumn } from "../../../components/grid/index.ts";
import {
  DateTimeDisplay,
  LocalDateDisplay,
  MoneyDisplay,
  StatusBadge
} from "../../../components/fields/index.ts";
import {
  useOptionalCapabilities,
  useOptionalLegalEntityContext,
  useOptionalPermissions
} from "../../../core/runtime/runtime-provider.tsx";
import { useSubledgerScope } from "../hooks/subledger-queries.ts";
import {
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
  AnalysisPartySummary,
  AnalysisRecommendation,
  AnalysisRun,
  RecommendationDecision
} from "../services/collections-analysis-api.ts";
import {
  classifyApiError,
  countDistinctRecommendationCustomers,
  findMetric,
  getLocalIsoDate,
  isModuleReadOnly,
  mergeCursorPages
} from "../components/collections-analysis-helpers.ts";
import { CollectionsRecommendationReviewDialog } from "../features/collections-recommendation-review-dialog.tsx";
import {
  CollectionsDetailDrawer,
  type CollectionsDrawerSelection
} from "../features/collections-detail-drawer.tsx";

const money = (amount: string | number | null | undefined, currency: string, coloredSign = false) => (
  <MoneyDisplay
    value={amount == null ? null : { amount: String(amount), currency }}
    displayCurrencyCode
    coloredSign={coloredSign}
  />
);

function getRunStatusIntent(status: AnalysisRun["status"]): "neutral" | "info" | "success" | "warning" | "danger" {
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
  const { legalEntityId } = useSubledgerScope();
  const legalEntity = useOptionalLegalEntityContext();
  const permissions = useOptionalPermissions();
  const capabilities = useOptionalCapabilities();
  const [params, setParams] = useSearchParams();

  const selectedRunId = params.get("runId") ?? undefined;
  const dueBefore = params.get("dueBefore") ?? getLocalIsoDate();

  // Permission evaluation (each capability evaluated independently)
  const canCreateRun = permissions?.hasPermission("analysis.run.create") ?? true;
  const canReadOwn = permissions?.hasPermission("analysis.run.read_own") ?? true;
  const canReadHistory = permissions?.hasPermission("analysis.history.read") ?? true;
  const canReadResult = permissions?.hasPermission("analysis.result.read") ?? true;
  const canReadEvidence = permissions?.hasPermission("analysis.evidence.read") ?? true;
  const canReadRecommendations = permissions?.hasPermission("analysis.recommendation.read") ?? true;
  const canReview = permissions?.hasPermission("analysis.recommendation.review") ?? true;
  const canCancel = permissions?.hasPermission("analysis.run.cancel") ?? true;
  const canReadSubledger = permissions?.hasPermission("subledger.read") ?? true;
  const readOnlyLifecycle = isModuleReadOnly(capabilities);

  // Cursor-keyed page maps prevent duplicate rows when pages refetch
  const [historyCursor, setHistoryCursor] = useState<string | undefined>();
  const [historyPages, setHistoryPages] = useState<Map<string, readonly AnalysisRun[]>>(() => new Map());
  const [historyCursorOrder, setHistoryCursorOrder] = useState<string[]>(["first"]);

  const [evidenceCursor, setEvidenceCursor] = useState<string | undefined>();
  const [evidencePages, setEvidencePages] = useState<Map<string, readonly AnalysisEvidence[]>>(() => new Map());
  const [evidenceCursorOrder, setEvidenceCursorOrder] = useState<string[]>(["first"]);

  const [recStatusFilter, setRecStatusFilter] = useState<"ALL" | AnalysisRecommendation["status"]>("ALL");
  const [recPriorityFilter, setRecPriorityFilter] = useState<"ALL" | AnalysisRecommendation["priority"]>("ALL");
  const [drawerSelection, setDrawerSelection] = useState<CollectionsDrawerSelection>(null);
  const [reviewTarget, setReviewTarget] = useState<AnalysisRecommendation | null>(null);
  const [reviewConflict, setReviewConflict] = useState(false);
  const [reviewError, setReviewError] = useState<string | null>(null);
  const [historyExpanded, setHistoryExpanded] = useState(false);

  const lastStableLegalEntityId = useRef<string | undefined>(undefined);

  // Clear all entity-scoped local state and URL runId on legal-entity transition
  useEffect(() => {
    if (!legalEntityId) return;
    if (lastStableLegalEntityId.current && lastStableLegalEntityId.current !== legalEntityId) {
      setHistoryCursor(undefined);
      setHistoryPages(new Map());
      setHistoryCursorOrder(["first"]);
      setEvidenceCursor(undefined);
      setEvidencePages(new Map());
      setEvidenceCursorOrder(["first"]);
      setDrawerSelection(null);
      setReviewTarget(null);
      setParams((current) => {
        const next = new URLSearchParams(current);
        next.delete("runId");
        return next;
      }, { replace: true });
    }
    lastStableLegalEntityId.current = legalEntityId;
  }, [legalEntityId, setParams]);

  // Reset evidence & filters when switching selectedRunId
  useEffect(() => {
    setEvidenceCursor(undefined);
    setEvidencePages(new Map());
    setEvidenceCursorOrder(["first"]);
    setDrawerSelection(null);
    setReviewTarget(null);
    setReviewConflict(false);
    setReviewError(null);
  }, [selectedRunId]);

  const runs = useCollectionsAnalysisRuns(legalEntityId, historyCursor, canReadHistory);
  const status = useCollectionsAnalysisStatus(
    selectedRunId,
    legalEntityId,
    Boolean(selectedRunId && (canReadHistory || canReadOwn))
  );

  const isRunCompleted = status.data?.status === "Completed";
  const completedRunId = isRunCompleted ? selectedRunId : undefined;

  const result = useCollectionsAnalysisResult(completedRunId, legalEntityId, Boolean(completedRunId && canReadResult));
  const evidence = useCollectionsAnalysisEvidence(
    completedRunId,
    legalEntityId,
    evidenceCursor,
    Boolean(completedRunId && canReadEvidence)
  );
  const recommendations = useCollectionsAnalysisRecommendations(
    completedRunId,
    legalEntityId,
    Boolean(completedRunId && canReadRecommendations)
  );

  // Merge history pages without duplicates
  useEffect(() => {
    if (!runs.data) return;
    const key = historyCursor ?? "first";
    setHistoryPages((prev) => {
      const next = new Map(prev);
      next.set(key, runs.data.items);
      return next;
    });
    setHistoryCursorOrder((prev) => (prev.includes(key) ? prev : [...prev, key]));
  }, [historyCursor, runs.data]);

  // Merge evidence pages without duplicates
  useEffect(() => {
    if (!evidence.data) return;
    const key = evidenceCursor ?? "first";
    setEvidencePages((prev) => {
      const next = new Map(prev);
      next.set(key, evidence.data.items);
      return next;
    });
    setEvidenceCursorOrder((prev) => (prev.includes(key) ? prev : [...prev, key]));
  }, [evidence.data, evidenceCursor]);

  const historyItems = useMemo(
    () => mergeCursorPages(historyPages, historyCursorOrder),
    [historyPages, historyCursorOrder]
  );

  const evidenceItems = useMemo(
    () => mergeCursorPages(evidencePages, evidenceCursorOrder),
    [evidencePages, evidenceCursorOrder]
  );

  const start = useStartCollectionsAnalysis(legalEntityId);
  const cancel = useCancelCollectionsAnalysis(legalEntityId);
  const review = useReviewCollectionsRecommendation(completedRunId, legalEntityId);

  const handleStartAnalysis = () => {
    if (!legalEntityId || !canCreateRun || readOnlyLifecycle || start.isPending) return;
    start.mutate(
      { request: { dueBefore, pageSize: 200 } },
      {
        onSuccess: (created) => {
          setParams((current) => {
            const next = new URLSearchParams(current);
            next.set("runId", created.runId);
            return next;
          });
        }
      }
    );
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
    setReviewConflict(false);
    setReviewError(null);
    try {
      await review.mutateAsync(input);
      setReviewTarget(null);
    } catch (err) {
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

  const distinctCustomerCount = useMemo(
    () => countDistinctRecommendationCustomers(recommendations.data ?? []),
    [recommendations.data]
  );

  const partyColumns = useMemo<readonly DataGridColumn<AnalysisPartySummary>[]>(() => {
    if ((result.data?.definitionVersion ?? 2) >= 3) {
      return [
        { id: "label", header: t("collectionsAnalysis.customer"), width: 190 },
        {
          id: "grossOpenDebitAmount",
          header: t("collectionsAnalysis.grossOpenDebit"),
          cellRenderer: ({ row }) => money(row.grossOpenDebitAmount, row.currency),
          align: "end"
        },
        {
          id: "grossOverdueDebitAmount",
          header: t("collectionsAnalysis.grossOverdueDebit"),
          cellRenderer: ({ row }) => money(row.grossOverdueDebitAmount, row.currency),
          align: "end"
        },
        {
          id: "openCreditAmount",
          header: t("collectionsAnalysis.openCredit"),
          cellRenderer: ({ row }) => money(row.openCreditAmount, row.currency),
          align: "end"
        },
        {
          id: "signedNetOpenAmount",
          header: t("collectionsAnalysis.signedNetOpen"),
          cellRenderer: ({ row }) => money(row.signedNetOpenAmount, row.currency, true),
          align: "end"
        },
        { id: "openItemCount", header: t("collectionsAnalysis.openItems"), align: "end" },
        {
          id: "partyActions",
          header: t("collectionsAnalysis.actions"),
          width: 110,
          cellRenderer: ({ row }) => (
            <Button
              size="compact"
              variant="secondary"
              onPress={() => setDrawerSelection({ kind: "party", item: row })}
            >
              {t("collectionsAnalysis.inspect")}
            </Button>
          )
        }
      ];
    }
    return [
      { id: "label", header: t("collectionsAnalysis.customer"), width: 190 },
      {
        id: "openAmount",
        header: t("collectionsAnalysis.openBalance"),
        cellRenderer: ({ row }) => money(row.openAmount, row.currency),
        align: "end"
      },
      {
        id: "overdueAmount",
        header: t("collectionsAnalysis.overdueBalance"),
        cellRenderer: ({ row }) => money(row.overdueAmount, row.currency),
        align: "end"
      },
      { id: "openItemCount", header: t("collectionsAnalysis.openItems"), align: "end" },
      {
        id: "partyActions",
        header: t("collectionsAnalysis.actions"),
        width: 110,
        cellRenderer: ({ row }) => (
          <Button
            size="compact"
            variant="secondary"
            onPress={() => setDrawerSelection({ kind: "party", item: row })}
          >
            {t("collectionsAnalysis.inspect")}
          </Button>
        )
      }
    ];
  }, [result.data?.definitionVersion, t]);

  const evidenceColumns = useMemo<readonly DataGridColumn<AnalysisEvidence>[]>(
    () => [
      {
        id: "partyLabel",
        header: t("collectionsAnalysis.customer"),
        width: 185,
        cellRenderer: ({ row }) => row.partyLabel ?? t("collectionsAnalysis.unnamedCustomer")
      },
      {
        id: "sourceReference",
        header: t("collectionsAnalysis.sourceReference"),
        width: 175,
        cellRenderer: ({ row }) => <BidiText>{row.sourceReference}</BidiText>
      },
      {
        id: "evidenceType",
        header: t("collectionsAnalysis.evidenceType"),
        width: 145,
        cellRenderer: ({ row }) => (
          <StatusBadge
            size="small"
            intent={
              row.evidenceType === "overdue_receivable"
                ? "danger"
                : row.evidenceType === "available_credit"
                  ? "info"
                  : "neutral"
            }
            label={t(`collectionsAnalysis.evidenceTypes.${row.evidenceType}`, {
              defaultValue: t("collectionsAnalysis.unknownEvidence")
            })}
          />
        )
      },
      {
        id: "dueDate",
        header: t("collectionsAnalysis.dueDate"),
        width: 135,
        cellRenderer: ({ row }) => (row.dueDate ? <LocalDateDisplay value={row.dueDate} /> : "—")
      },
      {
        id: "openAmount",
        header: t("collectionsAnalysis.openBalance"),
        width: 170,
        align: "end",
        cellRenderer: ({ row }) => money(row.openAmount, row.currency)
      },
      {
        id: "explanation",
        header: t("collectionsAnalysis.explanation"),
        width: 260,
        cellRenderer: ({ row }) =>
          isArabic ? row.explanation : row.explanationEn ?? row.explanation
      },
      {
        id: "evidenceActions",
        header: t("collectionsAnalysis.actions"),
        width: 115,
        cellRenderer: ({ row }) => (
          <Button
            size="compact"
            variant="secondary"
            onPress={() => setDrawerSelection({ kind: "evidence", item: row })}
          >
            {t("collectionsAnalysis.inspect")}
          </Button>
        )
      }
    ],
    [isArabic, t]
  );

  const runColumns = useMemo<readonly DataGridColumn<AnalysisRun>[]>(
    () => [
      {
        id: "requestedAt",
        header: t("collectionsAnalysis.requestedAt"),
        width: 210,
        cellRenderer: ({ value }) => <DateTimeDisplay value={String(value)} type="datetime" />
      },
      {
        id: "status",
        header: t("collectionsAnalysis.status"),
        width: 150,
        cellRenderer: ({ row }) => (
          <StatusBadge
            size="small"
            intent={getRunStatusIntent(row.status)}
            label={t(`collectionsAnalysis.statuses.${row.status}`)}
          />
        )
      },
      {
        id: "completedAt",
        header: t("collectionsAnalysis.completedAt"),
        width: 210,
        cellRenderer: ({ row }) =>
          row.completedAt ? <DateTimeDisplay value={row.completedAt} type="datetime" /> : "—"
      },
      {
        id: "id",
        header: t("collectionsAnalysis.openResult"),
        width: 140,
        cellRenderer: ({ row }) => (
          <Button
            size="compact"
            variant={row.id === selectedRunId ? "primary" : "secondary"}
            onPress={() => handleSelectRun(row.id)}
          >
            {row.id === selectedRunId ? t("collectionsAnalysis.viewing") : t("collectionsAnalysis.view")}
          </Button>
        )
      }
    ],
    [selectedRunId, t]
  );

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
      proTips: [
        t("collectionsAnalysis.help.tip1"),
        t("collectionsAnalysis.help.tip2")
      ],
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
  const runsErrorKind = classifyApiError(runs.error);

  const isWaitingOrRunning =
    status.data?.status === "Queued" || status.data?.status === "Running";

  const renderHeadlineMetrics = (metrics: readonly AnalysisMetric[], version: number) => {
    const primaryCurrency = metrics[0]?.currency ?? "EGP";
    const grossOpen = findMetric(metrics, "gross_open_debit");
    const grossOverdue = findMetric(metrics, "gross_overdue_debit");
    const signedNetOpen = findMetric(metrics, "signed_net_open_position");

    const grossDue = findMetric(metrics, "gross_due_debit");
    const openCredit = findMetric(metrics, "open_credit_balance");
    const signedNetDue = findMetric(metrics, "signed_net_due_position");

    if (version < 3 || (!grossOpen && !grossOverdue && !signedNetOpen)) {
      return (
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.875rem" }}>
          {metrics.slice(0, 3).map((metric) => (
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
            </div>
          ))}
        </div>
      );
    }

    const headlines = [
      {
        key: "gross_open_debit",
        label: t("collectionsAnalysis.grossOpenDebit"),
        metric: grossOpen,
        helper: t("collectionsAnalysis.itemsCount", { count: grossOpen?.count ?? 0 }),
        icon: <FileTextIcon size={20} />,
        iconBg: "#f0f9ff",
        iconBorder: "#bae6fd",
        iconColor: "#0284c7",
        coloredSign: false
      },
      {
        key: "gross_overdue_debit",
        label: t("collectionsAnalysis.grossOverdueDebit"),
        metric: grossOverdue,
        helper: t("collectionsAnalysis.itemsCount", { count: grossOverdue?.count ?? 0 }),
        icon: <ClockIcon size={20} />,
        iconBg: "#fef2f2",
        iconBorder: "#fecaca",
        iconColor: "#dc2626",
        coloredSign: false
      },
      {
        key: "signed_net_open_position",
        label: t("collectionsAnalysis.signedNetOpen"),
        metric: signedNetOpen,
        helper: t("collectionsAnalysis.itemsCount", { count: signedNetOpen?.count ?? 0 }),
        icon: <ShieldCheckIcon size={20} />,
        iconBg: "#ecfdf5",
        iconBorder: "#a7f3d0",
        iconColor: "#059669",
        coloredSign: true
      }
    ];

    return (
      <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
        <div
          style={{
            display: "grid",
            gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
            gap: "0.875rem"
          }}
        >
          {headlines.map((card) => (
            <div
              key={card.key}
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
                  {card.metric
                    ? money(card.metric.amount, card.metric.currency, card.coloredSign)
                    : "—"}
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
              <strong>{grossDue ? money(grossDue.amount, grossDue.currency) : "—"}</strong>
            </span>
            <span>
              <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                {t("collectionsAnalysis.openCredit")}:
              </span>
              <strong>{openCredit ? money(openCredit.amount, openCredit.currency) : "—"}</strong>
            </span>
            <span>
              <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                {t("collectionsAnalysis.signedNetDue")}:
              </span>
              <strong>{signedNetDue ? money(signedNetDue.amount, signedNetDue.currency, true) : "—"}</strong>
            </span>
          </div>
          <span style={{ color: "var(--color-content-muted, #64748b)", fontSize: "0.75rem" }}>
            {t("collectionsAnalysis.signedPositionNotice")} ({primaryCurrency})
          </span>
        </div>
      </div>
    );
  };

  return (
    <ListPage
      title={t("collectionsAnalysis.title")}
      subtitle={t("collectionsAnalysis.subtitle")}
      help={pageHelp}
      primaryAction={
        canCreateRun && !readOnlyLifecycle
          ? {
              label: t("collectionsAnalysis.start"),
              onPress: handleStartAnalysis,
              isLoading: start.isPending,
              isDisabled: start.isPending
            }
          : undefined
      }
      secondaryActions={
        canReadHistory ? (
          <Button
            variant="secondary"
            size="compact"
            onPress={() => setHistoryExpanded((prev) => !prev)}
          >
            {t("collectionsAnalysis.historyToggle", { count: historyItems.length })}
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
                onChange={(event) =>
                  setParams((current) => {
                    const next = new URLSearchParams(current);
                    next.set("dueBefore", event.target.value);
                    return next;
                  })
                }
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
            <div style={{ fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)", maxWidth: "38rem", lineHeight: 1.5 }}>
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
                <strong><LocalDateDisplay value={result.data.cutoffDate} /></strong>
              </span>
              <span>
                {t("collectionsAnalysis.publishedAt")}{" "}
                <strong><DateTimeDisplay value={result.data.publishedAt} type="datetime" /></strong>
              </span>
            </div>
          )}
        </div>
      </Surface>

      {start.isError && (
        <Alert variant="danger" title={t("collectionsAnalysis.runErrorTitle")}>
          {t("collectionsAnalysis.runError")}
        </Alert>
      )}

      {/* State 1: Not requested / no selected run */}
      {!selectedRunId && (
        <EmptyState
          title={t("collectionsAnalysis.notRequestedTitle")}
          description={t("collectionsAnalysis.notRequestedDescription")}
          action={
            canCreateRun && !readOnlyLifecycle ? (
              <Button variant="primary" onPress={handleStartAnalysis} isLoading={start.isPending}>
                {t("collectionsAnalysis.start")}
              </Button>
            ) : undefined
          }
        />
      )}

      {/* Selected Run Status States */}
      {selectedRunId && !(canReadHistory || canReadOwn) && (
        <Alert variant="warning" title={t("collectionsAnalysis.noStatusPermissionTitle")}>
          {t("collectionsAnalysis.noStatusPermissionMessage")}
        </Alert>
      )}

      {selectedRunId && (canReadHistory || canReadOwn) && status.isLoading && (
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
        <Surface padding="normal">
          <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center", justifyContent: "space-between", gap: "1rem" }}>
            <div style={{ display: "flex", alignItems: "center", gap: "0.875rem" }}>
              <Spinner size="medium" />
              <div>
                <div style={{ display: "flex", alignItems: "center", gap: "0.5rem" }}>
                  <strong style={{ fontSize: "1rem", color: "var(--color-content-primary, #0f172a)" }}>
                    {status.data.status === "Queued"
                      ? t("collectionsAnalysis.waitingTitle")
                      : t("collectionsAnalysis.processingTitle")}
                  </strong>
                  <StatusBadge
                    size="small"
                    intent="info"
                    label={t(`collectionsAnalysis.statuses.${status.data.status}`)}
                  />
                </div>
                <p style={{ margin: "0.25rem 0 0", fontSize: "0.875rem", color: "var(--color-content-muted, #64748b)" }}>
                  {t("collectionsAnalysis.inProgress")}
                </p>
              </div>
            </div>

            {canCancel && !readOnlyLifecycle && (
              <Button
                variant="danger"
                size="compact"
                isLoading={cancel.isPending}
                onPress={() => cancel.mutate(selectedRunId)}
              >
                {t("collectionsAnalysis.cancelRun")}
              </Button>
            )}
          </div>
          {cancel.isError && (
            <div style={{ marginTop: "0.75rem" }}>
              <Alert variant="danger" title={t("collectionsAnalysis.cancelErrorTitle")}>
                {t("collectionsAnalysis.cancelErrorMessage")}
              </Alert>
            </div>
          )}
        </Surface>
      )}

      {/* State 7: Failed Analysis */}
      {selectedRunId && status.data?.status === "Failed" && (
        <ErrorState
          title={t("collectionsAnalysis.failedTitle")}
          message={t("collectionsAnalysis.failedDescription")}
          onRetry={() => void status.refetch()}
        />
      )}

      {/* State 11: Cancelled Analysis */}
      {selectedRunId && status.data?.status === "Cancelled" && (
        <Alert variant="warning" title={t("collectionsAnalysis.cancelledTitle")}>
          {t("collectionsAnalysis.cancelledDescription")}
        </Alert>
      )}

      {/* Completed Run: Result, Metrics, Warnings, and Decision Tabs */}
      {isRunCompleted && (
        <>
          {!canReadResult ? (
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
                        canReadRecommendations && recommendations.data ? (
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
                        canReadEvidence && evidenceItems.length > 0 ? (
                          <StatusBadge size="small" intent="neutral" label={String(evidenceItems.length)} />
                        ) : undefined
                      }
                    >
                      {t("collectionsAnalysis.evidenceTitle")}
                    </Tab>
                  </TabList>

                  {/* TAB 1: Recommendations */}
                  <TabPanel id="recommendations">
                    {!canReadRecommendations ? (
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
                              {t("collectionsAnalysis.recommendationSummaryCount", {
                                count: recommendations.data.length,
                                customers: distinctCustomerCount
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
                            {filteredRecommendations.map((item) => {
                              const recText = isArabic ? item.explanation : item.explanationEn ?? item.explanation;
                              return (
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
                                  <div style={{ flex: "1 1 20rem", minWidth: 0, display: "grid", gap: "0.35rem" }}>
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
                                      {recText}
                                    </div>

                                    <div style={{ display: "flex", flexWrap: "wrap", gap: "1rem", fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)" }}>
                                      {item.amount != null && item.currency && (
                                        <span style={{ fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
                                          {money(item.amount, item.currency)}
                                        </span>
                                      )}
                                      {item.sourceReference && (
                                        <span>
                                          {t("collectionsAnalysis.sourceReference")}:{" "}
                                          <BidiText>{item.sourceReference}</BidiText>
                                        </span>
                                      )}
                                    </div>
                                  </div>

                                  <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem", alignItems: "center" }}>
                                    <Button
                                      size="compact"
                                      variant="secondary"
                                      onPress={() => setDrawerSelection({ kind: "recommendation", item })}
                                    >
                                      {t("collectionsAnalysis.viewEvidence")}
                                    </Button>
                                    {canReview && !readOnlyLifecycle && item.status === "Open" && (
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
                              );
                            })}
                          </div>
                        )}
                      </div>
                    ) : null}
                  </TabPanel>

                  {/* TAB 2: Customer Concentration */}
                  <TabPanel id="customers">
                    <DataGrid
                      columns={partyColumns}
                      staticRows={result.data.partySummaries}
                      emptyMessage={t("collectionsAnalysis.noRows")}
                    />
                  </TabPanel>

                  {/* TAB 3: Supporting Evidence */}
                  <TabPanel id="evidence">
                    {!canReadEvidence ? (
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
                        <DataGrid
                          columns={evidenceColumns}
                          staticRows={evidenceItems}
                          loading={evidence.isLoading && evidenceItems.length === 0}
                          emptyMessage={t("collectionsAnalysis.noEvidence")}
                        />
                        {evidence.data?.nextCursor && (
                          <div style={{ display: "flex", justifyContent: "center" }}>
                            <Button
                              variant="secondary"
                              isDisabled={evidence.isFetching}
                              onPress={() => setEvidenceCursor(evidence.data?.nextCursor ?? undefined)}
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
            </>
          ) : null}
        </>
      )}

      {/* Compact Saved Analysis History */}
      <Surface
        padding="compact"
        title={t("collectionsAnalysis.historyTitle")}
        description={t("collectionsAnalysis.historyDescription")}
        headerActions={
          canReadHistory ? (
            <Button
              size="compact"
              variant="ghost"
              onPress={() => setHistoryExpanded((prev) => !prev)}
            >
              {historyExpanded ? t("collectionsAnalysis.collapseHistory") : t("collectionsAnalysis.expandHistory")}
            </Button>
          ) : undefined
        }
      >
        {!canReadHistory ? (
          <Alert variant="info" title={t("collectionsAnalysis.noHistoryPermissionTitle")}>
            {t("collectionsAnalysis.noHistoryPermissionMessage")}
          </Alert>
        ) : runs.isError ? (
          runsErrorKind === "unauthorized" ? (
            <Alert variant="info" title={t("collectionsAnalysis.noHistoryPermissionTitle")}>
              {t("collectionsAnalysis.noHistoryPermissionMessage")}
            </Alert>
          ) : (
            <ErrorState
              title={t("collectionsAnalysis.historyErrorTitle")}
              message={t("collectionsAnalysis.historyErrorMessage")}
              onRetry={() => void runs.refetch()}
            />
          )
        ) : (
          <>
            <DataGrid
              columns={runColumns}
              staticRows={historyExpanded ? historyItems : historyItems.slice(0, 5)}
              loading={runs.isLoading && historyItems.length === 0}
              emptyMessage={t("collectionsAnalysis.noHistory")}
            />
            {historyExpanded && runs.data?.nextCursor && (
              <div style={{ display: "flex", justifyContent: "center", marginTop: "0.75rem" }}>
                <Button
                  variant="secondary"
                  size="compact"
                  isDisabled={runs.isFetching}
                  onPress={() => setHistoryCursor(runs.data?.nextCursor ?? undefined)}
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
        canReview={canReview}
        conflictError={reviewConflict}
        submitError={reviewError}
      />

      {/* Detail & Evidence QuickPeekDrawer */}
      <CollectionsDetailDrawer
        selection={drawerSelection}
        onClose={() => setDrawerSelection(null)}
        evidenceItems={evidenceItems}
        recommendations={recommendations.data ?? []}
        canReadSubledger={canReadSubledger}
        canReadEvidence={canReadEvidence}
        canReview={canReview}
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
