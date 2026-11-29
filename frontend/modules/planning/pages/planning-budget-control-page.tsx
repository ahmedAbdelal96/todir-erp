import React, { useState, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { MoneyField } from "../../../components/fields/money-field.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { PlanningHeader } from "../components/planning-header.tsx";
import { PlanningStatusBadge } from "../components/planning-status-badge.tsx";
import { PlanningNoScopePrompt } from "../components/planning-no-scope-prompt.tsx";
import { usePlanningScope } from "../hooks/use-planning-scope.ts";
import { usePlanningAccess } from "../hooks/use-planning-access.ts";
import {
  useBudgetPolicies,
  useBudgetBuckets,
  useBucketAvailability,
  useBudgetOverrides,
  useCheckBudget,
  useRequestBudgetOverride,
  useDecideBudgetOverride,
  useReconcileBudgetControl,
  useCreateBudgetPolicy
} from "../hooks/use-planning-queries.ts";
import { mapPlanningError } from "../services/planning-error-map.ts";
import { toMoney, parseSafeDecimal } from "../utils.ts";
import type { BudgetCheckView, BudgetControlReconciliationView, BudgetOverrideView } from "../types.ts";

export function PlanningBudgetControlPage(): React.JSX.Element {
  const { t } = useTranslation("planning");
  const { legalEntityId, currencyCode, isReady } = usePlanningScope();
  const { canManageBudget, canRequestOverride, canApproveOverride } = usePlanningAccess();

  const policiesQuery = useBudgetPolicies(legalEntityId);
  const bucketsQuery = useBudgetBuckets(legalEntityId);

  const policies = policiesQuery.data ?? [];
  const buckets = bucketsQuery.data ?? [];
  const activePolicy = policies[0] ?? null;

  const [selectedBucketId, setSelectedBucketId] = useState<string>("");
  const [customBucketId, setCustomBucketId] = useState("");
  const [isManualBucket, setIsManualBucket] = useState(false);

  const [proposedAmount, setProposedAmount] = useState("");
  const [checkSourceDoc, setCheckSourceDoc] = useState("");
  const [checkResult, setCheckResult] = useState<BudgetCheckView | null>(null);
  const [overrideResult, setOverrideResult] = useState<BudgetOverrideView | null>(null);
  const [reconcileResult, setReconcileResult] = useState<BudgetControlReconciliationView | null>(null);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const [isPolicyOpen, setIsPolicyOpen] = useState(false);
  const [policyName, setPolicyName] = useState("");
  const [policyMode, setPolicyMode] = useState("Warn");
  const [policyBasis, setPolicyBasis] = useState("CommitmentAndActual");
  const [policyThreshold, setPolicyThreshold] = useState("90");

  const [isOverrideOpen, setIsOverrideOpen] = useState(false);
  const [overrideSourceModule, setOverrideSourceModule] = useState<"purchasing" | "expenses">("purchasing");
  const [overrideDocId, setOverrideDocId] = useState("");
  const [overrideReason, setOverrideReason] = useState("");

  const [isDecisionModalOpen, setIsDecisionModalOpen] = useState(false);
  const [pendingDecision, setPendingDecision] = useState<"Approved" | "Rejected">("Approved");
  const [decisionReason, setDecisionReason] = useState("");
  const [selectedOverrideId, setSelectedOverrideId] = useState<string | null>(null);

  const effectiveBucketId = isManualBucket
    ? customBucketId.trim()
    : selectedBucketId || (buckets.length > 0 ? buckets[0]!.id : customBucketId.trim());

  const availabilityQuery = useBucketAvailability(effectiveBucketId);
  const overridesQuery = useBudgetOverrides(effectiveBucketId, Boolean(effectiveBucketId));
  const checkBudget = useCheckBudget();
  const requestOverride = useRequestBudgetOverride();
  const decideOverride = useDecideBudgetOverride();
  const reconcileControl = useReconcileBudgetControl();
  const createPolicy = useCreateBudgetPolicy();

  const overridesList: BudgetOverrideView[] = useMemo(() => {
    const list: BudgetOverrideView[] = [];
    if (overrideResult) {
      list.push(overrideResult);
    }
    if (overridesQuery.data) {
      for (const item of overridesQuery.data) {
        if (!list.some((o) => o.id === item.id)) {
          list.push(item);
        }
      }
    }
    return list;
  }, [overrideResult, overridesQuery.data]);

  if (!isReady) {
    return <PlanningNoScopePrompt />;
  }

  const runMutation = async (fn: () => Promise<unknown>) => {
    setFeedback(null);
    try {
      await fn();
      setFeedback({ tone: "success", text: t("messages.savedSuccess") });
    } catch (err) {
      const mapped = mapPlanningError(err);
      setFeedback({ tone: "danger", text: t(mapped.messageKey as never) });
    }
  };

  const handleExecuteCheck = () => {
    const parsed = parseSafeDecimal(proposedAmount, { requirePositive: true });
    if (!effectiveBucketId) {
      setFeedback({ tone: "danger", text: t("messages.noBucketsFound") });
      return;
    }
    if (!parsed.isValid) {
      setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
      return;
    }
    void runMutation(async () => {
      const res = await checkBudget.mutateAsync({
        bucketId: effectiveBucketId,
        proposedAmount: parsed.value,
        sourceModule: "purchasing",
        sourceDocumentId: checkSourceDoc.trim() || `DOC-CHK-${Date.now()}`,
        sourceLineId: "1",
        sourceVersion: "1",
        reserve: false
      });
      setCheckResult(res);
    });
  };

  const handleExecuteOverrideRequest = (e: React.FormEvent) => {
    e.preventDefault();
    const parsed = parseSafeDecimal(proposedAmount, { requirePositive: true });
    if (!effectiveBucketId) {
      setFeedback({ tone: "danger", text: t("messages.noBucketsFound") });
      return;
    }
    if (!overrideDocId.trim() || !overrideReason.trim() || !parsed.isValid) {
      setFeedback({ tone: "danger", text: t("errors.reasonRequired") });
      return;
    }
    void runMutation(async () => {
      const res = await requestOverride.mutateAsync({
        bucketId: effectiveBucketId,
        sourceModule: overrideSourceModule,
        sourceDocumentId: overrideDocId.trim(),
        sourceLineId: "1",
        sourceVersion: "1",
        amount: parsed.value,
        currencyCode,
        reason: overrideReason.trim()
      });
      setOverrideResult(res);
      setIsOverrideOpen(false);
      setOverrideReason("");
      void overridesQuery.refetch();
    });
  };

  const handleExecuteDecision = () => {
    const targetOverrideId = selectedOverrideId || overrideResult?.id || overridesList[0]?.id;
    if (!targetOverrideId || !decisionReason.trim()) {
      setFeedback({ tone: "danger", text: t("errors.reasonRequired") });
      return;
    }
    void runMutation(async () => {
      await decideOverride.mutateAsync({
        id: targetOverrideId,
        request: { decision: pendingDecision, reason: decisionReason.trim() }
      });
      setOverrideResult((prev) => (prev && prev.id === targetOverrideId ? { ...prev, state: pendingDecision } : null));
      setIsDecisionModalOpen(false);
      setDecisionReason("");
      setSelectedOverrideId(null);
      void overridesQuery.refetch();
    });
  };

  const bucketOptions = [
    ...buckets.map((b) => ({
      id: b.id,
      label: `${b.metricCode} — ${b.periodStart} (${t("fields.availableAmount")}: ${b.available.toLocaleString()} ${b.currencyCode})`
    })),
    { id: "__manual__", label: t("fields.customBucketId") }
  ];

  return (
    <div data-testid="planning-budget-control-page" style={{ padding: "0 0 2rem 0" }}>
      <PlanningHeader
        title={t("navigation.budgetControl")}
        subtitle={t("subtitle")}
        primaryAction={
          canManageBudget
            ? { label: t("actions.createPolicy"), onPress: () => setIsPolicyOpen(true) }
            : undefined
        }
        secondaryActions={
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            {canRequestOverride && policies.length > 0 ? (
              <Button variant="secondary" onPress={() => setIsOverrideOpen(true)}>
                {t("actions.requestOverride")}
              </Button>
            ) : null}
            {canManageBudget && policies.length > 0 ? (
              <Button
                variant="secondary"
                isDisabled={reconcileControl.isPending}
                onPress={() =>
                  void runMutation(async () => {
                    const res = await reconcileControl.mutateAsync({
                      bucketId: effectiveBucketId || null,
                      rebuild: false
                    });
                    setReconcileResult(res);
                  })
                }
              >
                {t("actions.reconcileControl")}
              </Button>
            ) : null}
          </div>
        }
      />

      {feedback ? (
        <div style={{ marginBottom: "1rem" }}>
          <Alert variant={feedback.tone}>{feedback.text}</Alert>
        </div>
      ) : null}

      {/* Fail-Closed State: Legal entity has no configured budget control policy */}
      {!policiesQuery.isLoading && policies.length === 0 ? (
        <Surface style={{ padding: "2rem", marginBottom: "1.5rem", textAlign: "center" }}>
          <div style={{ maxWidth: "600px", margin: "0 auto" }}>
            <h3 style={{ margin: "0 0 0.75rem 0", fontSize: "1.15rem", color: "#102a43", fontWeight: 700 }}>
              {t("fields.policyMode")}
            </h3>
            <p style={{ color: "#64748b", fontSize: "0.95rem", lineHeight: 1.6, marginBottom: "1.25rem" }}>
              {t("messages.noBudgetControlPolicy")}
            </p>
            {canManageBudget ? (
              <Button variant="primary" onPress={() => setIsPolicyOpen(true)}>
                {t("actions.createPolicy")}
              </Button>
            ) : null}
          </div>
        </Surface>
      ) : (
        <>
          {/* Active Policy Summary Card */}
          {activePolicy ? (
            <Surface style={{ padding: "1rem 1.25rem", marginBottom: "1.25rem" }}>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "0.75rem" }}>
                <div>
                  <span style={{ fontSize: "0.8rem", color: "#64748b", display: "block" }}>{t("fields.policyMode")}</span>
                  <strong style={{ fontSize: "1rem", color: "#102a43" }}>{activePolicy.name}</strong>
                </div>
                <div style={{ display: "flex", gap: "1rem", alignItems: "center", flexWrap: "wrap" }}>
                  <div>
                    <span style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.horizon")}: </span>
                    <strong style={{ fontSize: "0.875rem" }}>{t(`statuses.${activePolicy.controlHorizon}`, activePolicy.controlHorizon)}</strong>
                  </div>
                  <div>
                    <span style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.thresholdPercent")}: </span>
                    <strong style={{ fontSize: "0.875rem" }}>{activePolicy.thresholdPercent}%</strong>
                  </div>
                  <div>
                    <PlanningStatusBadge status={activePolicy.mode} />
                  </div>
                </div>
              </div>
            </Surface>
          ) : null}

          {/* Availability & Budget Check Surface */}
          <Surface style={{ padding: "1.25rem", marginBottom: "1.25rem" }}>
            <h2 style={{ margin: "0 0 1rem 0", fontSize: "1.05rem", color: "#102a43", fontWeight: 700 }}>
              {t("actions.checkAvailability")}
            </h2>
            <div style={{ display: "flex", gap: "1rem", flexWrap: "wrap", alignItems: "flex-end" }}>
              {/* Searchable Server-Backed Bucket Selector */}
              <div style={{ minWidth: "280px", flex: "1 1 280px" }}>
                {isManualBucket ? (
                  <div>
                    <TextField
                      label={t("fields.customBucketId")}
                      value={customBucketId}
                      onChange={setCustomBucketId}
                    />
                    <button
                      type="button"
                      onClick={() => setIsManualBucket(false)}
                      style={{ background: "none", border: "none", color: "#0284c7", fontSize: "0.75rem", cursor: "pointer", padding: "0.25rem 0", textDecoration: "underline" }}
                    >
                      {t("messages.selectBucketPrompt")}
                    </button>
                  </div>
                ) : (
                  <Select
                    label={t("fields.bucketId")}
                    selectedKey={selectedBucketId || (buckets[0]?.id ?? "")}
                    onSelectionChange={(k) => {
                      if (k === "__manual__") {
                        setIsManualBucket(true);
                      } else if (k) {
                        setSelectedBucketId(String(k));
                      }
                    }}
                    options={bucketOptions}
                  />
                )}
              </div>
              <div style={{ width: "180px" }}>
                <MoneyField
                  label={t("fields.amount")}
                  value={{ amount: proposedAmount, currency: currencyCode }}
                  onChange={(v) => setProposedAmount(v.amount)}
                  defaultCurrency={currencyCode}
                />
              </div>
              <div style={{ minWidth: "200px", flex: "1 1 200px" }}>
                <TextField
                  label={t("fields.sourceDocumentId")}
                  value={checkSourceDoc}
                  onChange={setCheckSourceDoc}
                />
              </div>
              <Button
                variant="primary"
                isDisabled={checkBudget.isPending || !effectiveBucketId}
                onPress={handleExecuteCheck}
              >
                {t("actions.checkAvailability")}
              </Button>
            </div>

            {/* Availability Status Display */}
            {availabilityQuery.data ? (
              <div
                style={{
                  marginTop: "1.25rem",
                  display: "grid",
                  gridTemplateColumns: "repeat(auto-fit, minmax(160px, 1fr))",
                  gap: "1rem",
                  padding: "1rem",
                  backgroundColor: "#f8fafc",
                  border: "1px solid #e2e8f0",
                  borderRadius: "8px"
                }}
              >
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.currentBudget")}</div>
                  <div style={{ fontWeight: 700, fontSize: "1rem", color: "#102a43" }}>
                    <MoneyDisplay value={toMoney(availabilityQuery.data.currentBudget, currencyCode)} />
                  </div>
                </div>
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.actualAmount")}</div>
                  <div style={{ fontWeight: 700, fontSize: "1rem", color: "#0f766e" }}>
                    <MoneyDisplay value={toMoney(availabilityQuery.data.actual, currencyCode)} />
                  </div>
                </div>
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.commitmentAmount")}</div>
                  <div style={{ fontWeight: 700, fontSize: "1rem", color: "#c2410c" }}>
                    <MoneyDisplay value={toMoney(availabilityQuery.data.commitment, currencyCode)} />
                  </div>
                </div>
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.precommitmentAmount")}</div>
                  <div style={{ fontWeight: 700, fontSize: "1rem", color: "#b45309" }}>
                    <MoneyDisplay value={toMoney(availabilityQuery.data.precommitment, currencyCode)} />
                  </div>
                </div>
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.availableAmount")}</div>
                  <div style={{ fontWeight: 700, fontSize: "1rem", color: "#1e40af" }}>
                    <MoneyDisplay value={toMoney(availabilityQuery.data.available, currencyCode)} />
                  </div>
                </div>
                <div>
                  <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{t("fields.policyMode")}</div>
                  <div style={{ marginTop: "0.25rem" }}>
                    <PlanningStatusBadge status={availabilityQuery.data.mode} />
                  </div>
                </div>
              </div>
            ) : null}

            {/* Check Result Banner */}
            {checkResult ? (
              <div style={{ marginTop: "1rem" }}>
                <Alert
                  variant={
                    checkResult.decision === "Block"
                      ? "danger"
                      : checkResult.decision === "Warn" || checkResult.decision === "RequireApproval"
                        ? "warning"
                        : "success"
                  }
                >
                  <div style={{ display: "flex", gap: "1.5rem", flexWrap: "wrap", alignItems: "center" }}>
                    <span>
                      <strong>{t("fields.decision")}:</strong>{" "}
                      <span style={{ fontWeight: 700 }}>
                        {t(`statuses.${checkResult.decision}`, checkResult.decision)}
                      </span>
                    </span>
                    <span>
                      <strong>{t("fields.availableBefore")}:</strong>{" "}
                      <MoneyDisplay value={toMoney(checkResult.availableBefore, currencyCode)} />
                    </span>
                    <span>
                      <strong>{t("fields.availableAfter")}:</strong>{" "}
                      <MoneyDisplay value={toMoney(checkResult.availableAfter, currencyCode)} />
                    </span>
                    {checkResult.reasons.length > 0 ? (
                      <span>
                        <strong>{t("fields.reason")}:</strong> {checkResult.reasons.join(", ")}
                      </span>
                    ) : null}
                  </div>
                </Alert>
              </div>
            ) : null}
          </Surface>

          {/* Reconciliation Outcome */}
          {reconcileResult ? (
            <Surface style={{ padding: "1.25rem", marginBottom: "1.25rem" }}>
              <h3 style={{ margin: "0 0 0.75rem 0", fontSize: "1rem" }}>{t("actions.reconcileControl")}</h3>
              <div style={{ display: "flex", gap: "2rem", flexWrap: "wrap" }}>
                <div>
                  <strong>{t("labels.bucketsCount")}:</strong> {reconcileResult.bucketCount}
                </div>
                <div>
                  <strong>{t("labels.discrepancy")}:</strong>{" "}
                  <MoneyDisplay value={toMoney(reconcileResult.discrepancyAmount, currencyCode)} />
                </div>
                <div>
                  <PlanningStatusBadge status={reconcileResult.state} />
                </div>
              </div>
            </Surface>
          ) : null}

          {/* Override Request Tracking */}
          {overridesList.map((item) => (
            <Surface key={item.id} style={{ padding: "1.25rem", marginBottom: "1.25rem" }}>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: "0.75rem", flexWrap: "wrap", gap: "0.5rem" }}>
                <h3 style={{ margin: 0, fontSize: "1rem" }}>{t("actions.requestOverride")}</h3>
                <PlanningStatusBadge status={item.state} />
              </div>
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "1rem", fontSize: "0.875rem" }}>
                <div><strong>{t("fields.sourceDocument")}:</strong> {item.sourceDocumentId}</div>
                <div><strong>{t("fields.amount")}:</strong> <MoneyDisplay value={toMoney(item.amount, currencyCode)} /></div>
                <div><strong>{t("fields.reason")}:</strong> {item.reason}</div>
              </div>
              {canApproveOverride && item.state === "Pending" ? (
                <div style={{ display: "flex", gap: "0.5rem", marginTop: "1rem" }}>
                  <Button
                    variant="primary"
                    onPress={() => {
                      setSelectedOverrideId(item.id);
                      setPendingDecision("Approved");
                      setIsDecisionModalOpen(true);
                    }}
                  >
                    {t("actions.approveOverride")}
                  </Button>
                  <Button
                    variant="secondary"
                    onPress={() => {
                      setSelectedOverrideId(item.id);
                      setPendingDecision("Rejected");
                      setIsDecisionModalOpen(true);
                    }}
                  >
                    {t("actions.rejectOverride")}
                  </Button>
                </div>
              ) : null}
            </Surface>
          ))}
        </>
      )}

      {/* Create Policy Modal */}
      <Dialog isOpen={isPolicyOpen} onClose={() => setIsPolicyOpen(false)} title={t("fields.policyMode")} size="medium">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            const parsed = parseSafeDecimal(policyThreshold, { requirePositive: true });
            if (!policyName.trim() || !parsed.isValid) {
              setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
              return;
            }
            void runMutation(async () => {
              await createPolicy.mutateAsync({
                legalEntityId,
                name: policyName.trim(),
                mode: policyMode,
                basis: policyBasis,
                thresholdPercent: parsed.value
              });
              setIsPolicyOpen(false);
              void policiesQuery.refetch();
            });
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField label={t("fields.name")} value={policyName} onChange={setPolicyName} isRequired />
          <Select
            label={t("fields.policyMode")}
            selectedKey={policyMode}
            onSelectionChange={(k) => k && setPolicyMode(String(k))}
            options={[
              { id: "None", label: t("statuses.NoControl") },
              { id: "Warn", label: t("statuses.Warn") },
              { id: "RequireApproval", label: t("statuses.RequireApproval") },
              { id: "Block", label: t("statuses.Block") }
            ]}
          />
          <TextField
            label={t("fields.thresholdPercent")}
            value={policyThreshold}
            onChange={setPolicyThreshold}
            isRequired
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsPolicyOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={createPolicy.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>

      {/* Request Override Modal */}
      <Dialog isOpen={isOverrideOpen} onClose={() => setIsOverrideOpen(false)} title={t("actions.requestOverride")} size="medium">
        <form onSubmit={handleExecuteOverrideRequest} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <Select
            label={t("fields.sourceModule")}
            selectedKey={overrideSourceModule}
            onSelectionChange={(k) => setOverrideSourceModule(k === "expenses" ? "expenses" : "purchasing")}
            options={[
              { id: "purchasing", label: "المشتريات (Purchasing)" },
              { id: "expenses", label: "المصروفات (Expenses)" }
            ]}
          />
          <TextField
            label={t("fields.sourceDocumentId")}
            value={overrideDocId}
            onChange={setOverrideDocId}
            isRequired
          />
          <TextField
            label={t("fields.reason")}
            value={overrideReason}
            onChange={setOverrideReason}
            isRequired
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsOverrideOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={requestOverride.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>

      {/* Override Decision Modal */}
      <Dialog isOpen={isDecisionModalOpen} onClose={() => setIsDecisionModalOpen(false)} title={t("fields.decision")} size="small">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            handleExecuteDecision();
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField label={t("fields.reason")} value={decisionReason} onChange={setDecisionReason} isRequired />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsDecisionModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={decideOverride.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>
    </div>
  );
}