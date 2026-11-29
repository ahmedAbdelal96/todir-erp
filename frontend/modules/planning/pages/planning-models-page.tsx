import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import { MoneyField } from "../../../components/fields/money-field.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { LocalDateDisplay } from "../../../components/fields/local-date-display.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { Tabs, TabList, Tab, TabPanel } from "../../../components/primitives/tabs.tsx";
import { PlanningHeader } from "../components/planning-header.tsx";
import { PlanningStatusBadge } from "../components/planning-status-badge.tsx";
import { PlanningNoScopePrompt } from "../components/planning-no-scope-prompt.tsx";
import { PlanningContextBar } from "../components/planning-context-bar.tsx";
import { usePlanningScope } from "../hooks/use-planning-scope.ts";
import { usePlanningAccess } from "../hooks/use-planning-access.ts";
import {
  usePlanVersions,
  useOpexLines,
  useAddOpexLine,
  useWorkforcePlan,
  useWorkforceCostImpact,
  useAddWorkforceLine,
  useCapexPlan,
  useAddCapexItem,
  usePrioritizeCapex,
  useApproveCapexBudget,
  useAddRevenueDriver,
  useAddWorkingCapital,
  useAddPlanningFx,
  useAssumptions,
  useCreateAssumption
} from "../hooks/use-planning-queries.ts";
import { mapPlanningError } from "../services/planning-error-map.ts";
import { toMoney, parseSafeDecimal } from "../utils.ts";

export function PlanningModelsPage(): React.JSX.Element {
  const { t } = useTranslation("planning");
  const { legalEntityId, currencyCode, isReady } = usePlanningScope();
  const {
    canEditVersions,
    canReadWorkforce,
    canReadSensitiveWorkforce,
    canReadCapex,
    canManageCapex,
    canManageAssumptions
  } = usePlanningAccess();

  const { data: versions = [] } = usePlanVersions(isReady);
  const [selectedVersionId, setSelectedVersionId] = useState("");
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  useEffect(() => {
    if (versions.length > 0 && !versions.some((v) => v.id === selectedVersionId)) {
      const draft = versions.find((v) => v.state === "Draft") ?? versions[0];
      if (draft) setSelectedVersionId(draft.id);
    }
  }, [versions, selectedVersionId]);

  const activeVersion = versions.find((v) => v.id === selectedVersionId);
  const isDraft = activeVersion?.state === "Draft";

  const opexQuery = useOpexLines(selectedVersionId, legalEntityId);
  const workforceQuery = useWorkforcePlan(selectedVersionId, canReadWorkforce && Boolean(selectedVersionId));
  const workforceImpactQuery = useWorkforceCostImpact(selectedVersionId, canReadWorkforce && Boolean(selectedVersionId));
  const capexQuery = useCapexPlan(selectedVersionId, canReadCapex && Boolean(selectedVersionId));
  const assumptionsQuery = useAssumptions(selectedVersionId);

  const addOpex = useAddOpexLine();
  const addWorkforce = useAddWorkforceLine();
  const addCapex = useAddCapexItem();
  const prioritizeCapex = usePrioritizeCapex();
  const approveCapex = useApproveCapexBudget();
  const addRevenue = useAddRevenueDriver();
  const addWorkingCapital = useAddWorkingCapital();
  const addFx = useAddPlanningFx();
  const createAssumption = useCreateAssumption();

  // Modal and Form States - clean empty initial inputs without hardcoded demo strings
  const [isOpexModalOpen, setIsOpexModalOpen] = useState(false);
  const [opexCategory, setOpexCategory] = useState("");
  const [opexMethod, setOpexMethod] = useState<"Fixed" | "Variable" | "Recurring" | "DriverBased">("Fixed");
  const [opexPeriod, setOpexPeriod] = useState("2027-01-01");
  const [opexBase, setOpexBase] = useState("");

  const [isWorkforceModalOpen, setIsWorkforceModalOpen] = useState(false);
  const [wfPeriod, setWfPeriod] = useState("2027-01-01");
  const [wfFte, setWfFte] = useState("");
  const [wfCost, setWfCost] = useState("");

  const [isCapexModalOpen, setIsCapexModalOpen] = useState(false);
  const [capexName, setCapexName] = useState("");
  const [capexCategory, setCapexCategory] = useState("");
  const [capexAmount, setCapexAmount] = useState("");
  const [capexPeriod, setCapexPeriod] = useState("2027-01-01");

  const [revKey, setRevKey] = useState("");
  const [revPeriod, setRevPeriod] = useState("2027-01-01");
  const [revVolume, setRevVolume] = useState("");
  const [revPrice, setRevPrice] = useState("");

  const [wcPeriod, setWcPeriod] = useState("2027-01-01");
  const [wcDso, setWcDso] = useState("");
  const [wcDpo, setWcDpo] = useState("");
  const [wcInv, setWcInv] = useState("");

  const [fxPeriod, setFxPeriod] = useState("2027-01-01");
  const [fxFrom, setFxFrom] = useState("");
  const [fxRate, setFxRate] = useState("");

  const [isAssumptionModalOpen, setIsAssumptionModalOpen] = useState(false);
  const [assumptionCode, setAssumptionCode] = useState("");
  const [assumptionName, setAssumptionName] = useState("");
  const [assumptionUnit, setAssumptionUnit] = useState("");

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

  return (
    <div data-testid="planning-models-page" style={{ padding: "0 0 2rem 0" }}>
      <PlanningHeader
        title={t("navigation.models")}
        subtitle={t("subtitle")}
      />

      {feedback ? (
        <div style={{ marginBottom: "1rem" }}>
          <Alert variant={feedback.tone}>{feedback.text}</Alert>
        </div>
      ) : null}

      <PlanningContextBar
        versions={versions}
        selectedVersionId={selectedVersionId}
        onVersionChange={setSelectedVersionId}
        extraControls={activeVersion ? <PlanningStatusBadge status={activeVersion.state} /> : undefined}
      />

      <Surface style={{ padding: "1.25rem" }}>
        <Tabs defaultSelectedKey="opex">
          <div style={{ overflowX: "auto", maxWidth: "100%" }}>
            <TabList aria-label={t("navigation.models")}>
              <Tab id="opex">{t("labels.opex")}</Tab>
              <Tab id="revenue">{t("labels.revenue")}</Tab>
              {canReadWorkforce ? <Tab id="workforce">{t("labels.workforce")}</Tab> : null}
              {canReadCapex ? <Tab id="capex">{t("labels.capex")}</Tab> : null}
              <Tab id="wc-fx">{t("labels.wcFx")}</Tab>
              <Tab id="assumptions">{t("labels.assumptions")}</Tab>
            </TabList>
          </div>

          {/* OPEX Panel */}
          <TabPanel id="opex">
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", margin: "1rem 0" }}>
              <h3 style={{ margin: 0, fontSize: "1rem" }}>{t("labels.opex")}</h3>
              {canEditVersions && isDraft ? (
                <Button variant="primary" onPress={() => setIsOpexModalOpen(true)}>+ {t("actions.addLine")}</Button>
              ) : null}
            </div>
            {opexQuery.isLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : (opexQuery.data ?? []).length === 0 ? (
              <EmptyState title={t("messages.noData")} />
            ) : (
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.875rem" }}>
                <thead>
                  <tr style={{ borderBottom: "2px solid #e2e8f0", textAlign: "start", color: "#475569" }}>
                    <th style={{ padding: "8px 12px" }}>{t("fields.category")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.method")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.period")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.plannedAmount")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.source")}</th>
                  </tr>
                </thead>
                <tbody>
                  {(opexQuery.data ?? []).map((o) => (
                    <tr key={o.id} style={{ borderBottom: "1px solid #f1f5f9" }}>
                      <td style={{ padding: "8px 12px" }}>{o.categoryCode}</td>
                      <td style={{ padding: "8px 12px" }}>{o.method}</td>
                      <td style={{ padding: "8px 12px" }}><LocalDateDisplay value={o.periodStart} /></td>
                      <td style={{ padding: "8px 12px", fontWeight: 700 }}><MoneyDisplay value={toMoney(o.plannedAmount, currencyCode)} /></td>
                      <td style={{ padding: "8px 12px", color: "#64748b" }}>{o.source}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </TabPanel>

          {/* Revenue Drivers Panel */}
          <TabPanel id="revenue">
            <form
              onSubmit={(e) => {
                e.preventDefault();
                if (!selectedVersionId) return;
                const volParsed = parseSafeDecimal(revVolume, { requirePositive: true });
                const priceParsed = parseSafeDecimal(revPrice, { requirePositive: true });
                if (!revKey.trim() || !volParsed.isValid || !priceParsed.isValid) {
                  setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
                  return;
                }
                void runMutation(() =>
                  addRevenue.mutateAsync({
                    planVersionId: selectedVersionId,
                    legalEntityId,
                    periodStart: revPeriod,
                    driverKey: revKey.trim(),
                    volume: volParsed.value,
                    price: priceParsed.value,
                    currencyCode,
                    source: "Model Driver"
                  })
                );
              }}
              style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "1rem", marginTop: "1rem", alignItems: "end" }}
            >
              <TextField label={t("fields.driverKey")} value={revKey} onChange={setRevKey} isRequired />
              <LocalDateField label={t("fields.period")} value={revPeriod} onChange={setRevPeriod} />
              <TextField label={t("fields.volume")} value={revVolume} onChange={setRevVolume} type="text" inputMode="decimal" isRequired />
              <MoneyField label={t("fields.price")} value={{ amount: revPrice, currency: currencyCode }} onChange={(v) => setRevPrice(v.amount)} defaultCurrency={currencyCode} />
              <Button type="submit" variant="primary" isDisabled={!canEditVersions || !isDraft || addRevenue.isPending}>
                {t("actions.saveChanges")}
              </Button>
            </form>
          </TabPanel>

          {/* Workforce Panel */}
          {canReadWorkforce ? (
            <TabPanel id="workforce">
              {!canReadSensitiveWorkforce ? (
                <div style={{ margin: "1rem 0" }}>
                  <Alert variant="info">{t("messages.workforceConfidentialNotice")}</Alert>
                </div>
              ) : null}
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", margin: "1rem 0" }}>
                <h3 style={{ margin: 0, fontSize: "1rem" }}>{t("labels.workforce")}</h3>
                {canEditVersions && isDraft ? (
                  <Button variant="primary" onPress={() => setIsWorkforceModalOpen(true)}>+ {t("actions.addLine")}</Button>
                ) : null}
              </div>
              {workforceImpactQuery.data && workforceImpactQuery.data.length > 0 ? (
                <Surface style={{ padding: "0.75rem", marginBottom: "1rem", backgroundColor: "#f8fafc" }}>
                  <strong>{t("labels.totalWorkforceImpact")}:</strong>{" "}
                  {workforceImpactQuery.data.reduce((s, w) => s + w.fte, 0)} {t("fields.fte")} —{" "}
                  <MoneyDisplay
                    value={toMoney(
                      workforceImpactQuery.data.reduce((s, w) => s + w.cost, 0),
                      currencyCode
                    )}
                  />
                </Surface>
              ) : null}
              {(workforceQuery.data ?? []).length === 0 ? (
                <EmptyState title={t("messages.noData")} />
              ) : (
                <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.875rem" }}>
                  <thead>
                    <tr style={{ borderBottom: "2px solid #e2e8f0", textAlign: "start", color: "#475569" }}>
                      <th style={{ padding: "8px 12px" }}>{t("fields.period")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.fte")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.averageCost")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.source")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(workforceQuery.data ?? []).map((w) => (
                      <tr key={w.id} style={{ borderBottom: "1px solid #f1f5f9" }}>
                        <td style={{ padding: "8px 12px" }}><LocalDateDisplay value={w.periodStart} /></td>
                        <td style={{ padding: "8px 12px" }}>{w.fte}</td>
                        <td style={{ padding: "8px 12px" }}><MoneyDisplay value={toMoney(w.averageCost, currencyCode)} /></td>
                        <td style={{ padding: "8px 12px", color: "#64748b" }}>{w.source}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </TabPanel>
          ) : null}

          {/* CapEx Panel */}
          {canReadCapex ? (
            <TabPanel id="capex">
              <div style={{ margin: "1rem 0" }}>
                <Alert variant="info">{t("messages.capexDisclaimer")}</Alert>
              </div>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", margin: "1rem 0" }}>
                <h3 style={{ margin: 0, fontSize: "1rem" }}>{t("labels.capex")}</h3>
                {canManageCapex && isDraft ? (
                  <Button variant="primary" onPress={() => setIsCapexModalOpen(true)}>+ {t("actions.addLine")}</Button>
                ) : null}
              </div>
              {(capexQuery.data ?? []).length === 0 ? (
                <EmptyState title={t("messages.noData")} />
              ) : (
                <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.875rem" }}>
                  <thead>
                    <tr style={{ borderBottom: "2px solid #e2e8f0", textAlign: "start", color: "#475569" }}>
                      <th style={{ padding: "8px 12px" }}>{t("fields.name")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.category")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.plannedAmount")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.purchasePeriod")}</th>
                      <th style={{ padding: "8px 12px" }}>{t("fields.priority")}</th>
                      {canManageCapex && isDraft ? <th style={{ padding: "8px 12px" }}>{t("fields.modelSection")}</th> : null}
                    </tr>
                  </thead>
                  <tbody>
                    {(capexQuery.data ?? []).map((c) => (
                      <tr key={c.id} style={{ borderBottom: "1px solid #f1f5f9" }}>
                        <td style={{ padding: "8px 12px", fontWeight: 700 }}>{c.name}</td>
                        <td style={{ padding: "8px 12px" }}>{c.category}</td>
                        <td style={{ padding: "8px 12px" }}><MoneyDisplay value={toMoney(c.plannedAmount, currencyCode)} /></td>
                        <td style={{ padding: "8px 12px" }}><LocalDateDisplay value={c.purchasePeriod} /></td>
                        <td style={{ padding: "8px 12px" }}>{c.priority}</td>
                        {canManageCapex && isDraft ? (
                          <td style={{ padding: "8px 12px" }}>
                            <div style={{ display: "flex", gap: "0.35rem" }}>
                              <Button
                                variant="secondary"
                                isDisabled={prioritizeCapex.isPending}
                                onPress={() => void runMutation(() => prioritizeCapex.mutateAsync({ id: c.id, priority: 1 }))}
                              >
                                {t("labels.priorityOne")}
                              </Button>
                              <Button
                                variant="secondary"
                                isDisabled={approveCapex.isPending}
                                onPress={() => void runMutation(() => approveCapex.mutateAsync(c.id))}
                              >
                                {t("actions.approve")}
                              </Button>
                            </div>
                          </td>
                        ) : null}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </TabPanel>
          ) : null}

          {/* Working Capital & FX Panel */}
          <TabPanel id="wc-fx">
            <div style={{ margin: "1rem 0" }}>
              <Alert variant="info">{t("messages.fxDisclaimer")}</Alert>
            </div>
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(280px, 1fr))", gap: "1.5rem" }}>
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  if (!selectedVersionId) return;
                  const dsoParsed = parseSafeDecimal(wcDso, { allowNegative: false });
                  const dpoParsed = parseSafeDecimal(wcDpo, { allowNegative: false });
                  const invParsed = parseSafeDecimal(wcInv, { allowNegative: false });
                  if (!dsoParsed.isValid || !dpoParsed.isValid || !invParsed.isValid) {
                    setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
                    return;
                  }
                  void runMutation(() =>
                    addWorkingCapital.mutateAsync({
                      planVersionId: selectedVersionId,
                      legalEntityId,
                      periodStart: wcPeriod,
                      dso: dsoParsed.value,
                      dpo: dpoParsed.value,
                      inventoryDays: invParsed.value
                    })
                  );
                }}
                style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}
              >
                <LocalDateField label={t("fields.period")} value={wcPeriod} onChange={setWcPeriod} />
                <TextField label={t("fields.dso")} value={wcDso} onChange={setWcDso} type="text" inputMode="numeric" isRequired />
                <TextField label={t("fields.dpo")} value={wcDpo} onChange={setWcDpo} type="text" inputMode="numeric" isRequired />
                <TextField label={t("fields.inventoryDays")} value={wcInv} onChange={setWcInv} type="text" inputMode="numeric" isRequired />
                <Button type="submit" variant="primary" isDisabled={!canEditVersions || !isDraft || addWorkingCapital.isPending}>
                  {t("actions.saveChanges")}
                </Button>
              </form>

              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  if (!selectedVersionId) return;
                  const rateParsed = parseSafeDecimal(fxRate, { requirePositive: true });
                  if (!fxFrom.trim() || !rateParsed.isValid) {
                    setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
                    return;
                  }
                  void runMutation(() =>
                    addFx.mutateAsync({
                      planVersionId: selectedVersionId,
                      periodStart: fxPeriod,
                      fromCurrency: fxFrom.trim().toUpperCase(),
                      toCurrency: currencyCode,
                      rate: rateParsed.value,
                      rateType: "Planning",
                      source: "Manual Planning FX"
                    })
                  );
                }}
                style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}
              >
                <LocalDateField label={t("fields.period")} value={fxPeriod} onChange={setFxPeriod} />
                <TextField label={t("fields.fromCurrency")} value={fxFrom} onChange={setFxFrom} isRequired />
                <TextField label={t("fields.rate")} value={fxRate} onChange={setFxRate} type="text" inputMode="decimal" isRequired />
                <Button type="submit" variant="primary" isDisabled={!canEditVersions || !isDraft || addFx.isPending}>
                  {t("actions.saveChanges")}
                </Button>
              </form>
            </div>
          </TabPanel>

          {/* Assumptions Panel */}
          <TabPanel id="assumptions">
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", margin: "1rem 0" }}>
              <h3 style={{ margin: 0, fontSize: "1rem" }}>{t("labels.assumptions")}</h3>
              {canManageAssumptions && isDraft ? (
                <Button variant="primary" onPress={() => setIsAssumptionModalOpen(true)}>+ {t("actions.addLine")}</Button>
              ) : null}
            </div>
            {(assumptionsQuery.data ?? []).length === 0 ? (
              <EmptyState title={t("messages.noData")} />
            ) : (
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.875rem" }}>
                <thead>
                  <tr style={{ borderBottom: "2px solid #e2e8f0", textAlign: "start", color: "#475569" }}>
                    <th style={{ padding: "8px 12px" }}>{t("fields.code")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.name")}</th>
                    <th style={{ padding: "8px 12px" }}>{t("fields.unit")}</th>
                  </tr>
                </thead>
                <tbody>
                  {(assumptionsQuery.data ?? []).map((a) => (
                    <tr key={a.id} style={{ borderBottom: "1px solid #f1f5f9" }}>
                      <td style={{ padding: "8px 12px", fontWeight: 700 }}>{a.code}</td>
                      <td style={{ padding: "8px 12px" }}>{a.name}</td>
                      <td style={{ padding: "8px 12px" }}>{a.unit}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </TabPanel>
        </Tabs>
      </Surface>

      {/* OPEX Modal */}
      <Dialog isOpen={isOpexModalOpen} onClose={() => setIsOpexModalOpen(false)} title={t("labels.opex")} size="small">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!selectedVersionId) return;
            const baseParsed = parseSafeDecimal(opexBase, { requirePositive: true });
            if (!opexCategory.trim() || !baseParsed.isValid) {
              setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
              return;
            }
            void runMutation(async () => {
              await addOpex.mutateAsync({
                planVersionId: selectedVersionId,
                legalEntityId,
                categoryCode: opexCategory.trim(),
                periodStart: opexPeriod,
                method: opexMethod,
                baseAmount: baseParsed.value,
                driverValue: 0,
                rate: 0,
                growthPercent: 0,
                inflationPercent: 0,
                currencyCode
              });
              setIsOpexModalOpen(false);
              setOpexCategory("");
              setOpexBase("");
            });
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField label={t("fields.category")} value={opexCategory} onChange={setOpexCategory} isRequired />
          <Select
            label={t("fields.method")}
            selectedKey={opexMethod}
            onSelectionChange={(k) => k && setOpexMethod(k as typeof opexMethod)}
            options={[
              { id: "Fixed", label: "Fixed" },
              { id: "Variable", label: "Variable" },
              { id: "Recurring", label: "Recurring" },
              { id: "DriverBased", label: "DriverBased" }
            ]}
          />
          <LocalDateField label={t("fields.period")} value={opexPeriod} onChange={setOpexPeriod} isRequired />
          <MoneyField
            label={t("fields.baseAmount")}
            value={{ amount: opexBase, currency: currencyCode }}
            onChange={(v) => setOpexBase(v.amount)}
            defaultCurrency={currencyCode}
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsOpexModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={addOpex.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>

      {/* Workforce Modal */}
      <Dialog isOpen={isWorkforceModalOpen} onClose={() => setIsWorkforceModalOpen(false)} title={t("labels.workforce")} size="small">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!selectedVersionId) return;
            const fteParsed = parseSafeDecimal(wfFte, { requirePositive: true });
            const costParsed = parseSafeDecimal(wfCost, { requirePositive: true });
            if (!fteParsed.isValid || !costParsed.isValid) {
              setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
              return;
            }
            void runMutation(async () => {
              await addWorkforce.mutateAsync({
                planVersionId: selectedVersionId,
                legalEntityId,
                periodStart: wfPeriod,
                fte: fteParsed.value,
                averageCost: costParsed.value,
                currencyCode
              });
              setIsWorkforceModalOpen(false);
              setWfFte("");
              setWfCost("");
            });
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <LocalDateField label={t("fields.period")} value={wfPeriod} onChange={setWfPeriod} isRequired />
          <TextField label={t("fields.fte")} value={wfFte} onChange={setWfFte} type="text" inputMode="decimal" isRequired />
          <MoneyField
            label={t("fields.averageCost")}
            value={{ amount: wfCost, currency: currencyCode }}
            onChange={(v) => setWfCost(v.amount)}
            defaultCurrency={currencyCode}
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsWorkforceModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={addWorkforce.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>

      {/* CapEx Modal */}
      <Dialog isOpen={isCapexModalOpen} onClose={() => setIsCapexModalOpen(false)} title={t("labels.capex")} size="small">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!selectedVersionId) return;
            const capexParsed = parseSafeDecimal(capexAmount, { requirePositive: true });
            if (!capexName.trim() || !capexCategory.trim() || !capexParsed.isValid) {
              setFeedback({ tone: "danger", text: t("errors.amountInvalid") });
              return;
            }
            void runMutation(async () => {
              await addCapex.mutateAsync({
                planVersionId: selectedVersionId,
                legalEntityId,
                name: capexName.trim(),
                category: capexCategory.trim(),
                plannedAmount: capexParsed.value,
                currencyCode,
                purchasePeriod: capexPeriod,
                priority: 1
              });
              setIsCapexModalOpen(false);
              setCapexName("");
              setCapexCategory("");
              setCapexAmount("");
            });
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField label={t("fields.name")} value={capexName} onChange={setCapexName} isRequired />
          <TextField label={t("fields.category")} value={capexCategory} onChange={setCapexCategory} isRequired />
          <MoneyField
            label={t("fields.plannedAmount")}
            value={{ amount: capexAmount, currency: currencyCode }}
            onChange={(v) => setCapexAmount(v.amount)}
            defaultCurrency={currencyCode}
          />
          <LocalDateField label={t("fields.purchasePeriod")} value={capexPeriod} onChange={setCapexPeriod} isRequired />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsCapexModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={addCapex.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>

      {/* Assumption Modal */}
      <Dialog isOpen={isAssumptionModalOpen} onClose={() => setIsAssumptionModalOpen(false)} title={t("fields.assumptionSection")} size="small">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!selectedVersionId) return;
            if (!assumptionCode.trim() || !assumptionName.trim() || !assumptionUnit.trim()) {
              setFeedback({ tone: "danger", text: t("errors.generic") });
              return;
            }
            void runMutation(async () => {
              await createAssumption.mutateAsync({
                planVersionId: selectedVersionId,
                code: assumptionCode.trim().toUpperCase(),
                name: assumptionName.trim(),
                unit: assumptionUnit.trim()
              });
              setIsAssumptionModalOpen(false);
              setAssumptionCode("");
              setAssumptionName("");
              setAssumptionUnit("");
            });
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField label={t("fields.code")} value={assumptionCode} onChange={setAssumptionCode} isRequired />
          <TextField label={t("fields.name")} value={assumptionName} onChange={setAssumptionName} isRequired />
          <TextField label={t("fields.unit")} value={assumptionUnit} onChange={setAssumptionUnit} isRequired />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onPress={() => setIsAssumptionModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button type="submit" variant="primary" isDisabled={createAssumption.isPending}>{t("actions.confirm")}</Button>
          </div>
        </form>
      </Dialog>
    </div>
  );
}
