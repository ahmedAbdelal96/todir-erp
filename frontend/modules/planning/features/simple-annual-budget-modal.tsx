import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import { MoneyField } from "../../../components/fields/money-field.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import {
  useCreatePlanningCycle,
  useCreatePlanVersion,
  useCreateBaseline,
  useSpreadExact,
  useAddOpexLine
} from "../hooks/use-planning-queries.ts";
import { mapPlanningError } from "../services/planning-error-map.ts";
import { parseSafeDecimal, generateFiscalPeriods, toMoney } from "../utils.ts";

export interface SimpleAnnualBudgetModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly currencyCode: string;
  readonly defaultModelVersionId: string;
  readonly onCreated?: ((versionId: string) => void) | undefined;
}

export function SimpleAnnualBudgetModal({
  isOpen,
  onClose,
  legalEntityId,
  currencyCode,
  defaultModelVersionId,
  onCreated
}: SimpleAnnualBudgetModalProps): React.JSX.Element {
  const { t } = useTranslation("planning");
  const currentYear = new Date().getFullYear() + 1;
  const [name, setName] = useState(`FY${currentYear} Annual Budget`);
  const [startPeriod, setStartPeriod] = useState(`${currentYear}-01-01`);
  const [endPeriod, setEndPeriod] = useState(`${currentYear}-12-01`);
  const [revenueAmount, setRevenueAmount] = useState("");
  const [opexAmount, setOpexAmount] = useState("");
  const [baselineAmount, setBaselineAmount] = useState("");
  const [spreadMethod, setSpreadMethod] = useState<"Equal" | "Single">("Equal");
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  // Resumable state across partial network or step failures
  const [createdCycleId, setCreatedCycleId] = useState<string | null>(null);
  const [createdVersionId, setCreatedVersionId] = useState<string | null>(null);
  const [hasRecordedRevenue, setHasRecordedRevenue] = useState(false);
  const [hasRecordedOpex, setHasRecordedOpex] = useState(false);
  const [hasCreatedBaseline, setHasCreatedBaseline] = useState(false);

  const createCycle = useCreatePlanningCycle();
  const createVersion = useCreatePlanVersion();
  const createBaseline = useCreateBaseline();
  const spreadExact = useSpreadExact();
  const addOpexLine = useAddOpexLine();

  const isPending =
    createCycle.isPending ||
    createVersion.isPending ||
    createBaseline.isPending ||
    spreadExact.isPending ||
    addOpexLine.isPending;

  // Fiscal periods calculation
  const fiscalPeriods = useMemo(() => {
    return generateFiscalPeriods(startPeriod, endPeriod);
  }, [startPeriod, endPeriod]);

  // Exact period distribution preview using integer minor units (cents/piastres)
  const distributionPreview = useMemo(() => {
    const revParsed = parseSafeDecimal(revenueAmount, { allowNegative: false });
    const opexParsed = parseSafeDecimal(opexAmount, { allowNegative: false });
    const targetPeriods = spreadMethod === "Equal" ? fiscalPeriods : [startPeriod];
    const count = targetPeriods.length;
    if (count === 0) return [];

    const revCents = revParsed.isValid ? Math.round(revParsed.value * 100) : 0;
    const opexCents = opexParsed.isValid ? Math.round(opexParsed.value * 100) : 0;

    const revBase = Math.floor(revCents / count);
    let revRemainder = revCents - revBase * count;

    const opexBase = Math.floor(opexCents / count);
    let opexRemainder = opexCents - opexBase * count;

    return targetPeriods.map((p) => {
      const pRevCents = revBase + (revRemainder > 0 ? 1 : 0);
      if (revRemainder > 0) revRemainder--;

      const pOpexCents = opexBase + (opexRemainder > 0 ? 1 : 0);
      if (opexRemainder > 0) opexRemainder--;

      return {
        period: p,
        revenue: pRevCents / 100,
        opex: pOpexCents / 100
      };
    });
  }, [fiscalPeriods, spreadMethod, revenueAmount, opexAmount, startPeriod]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);
    if (!name.trim() || !defaultModelVersionId) {
      setErrorMessage(t("errors.generic"));
      return;
    }

    // Strict decimal validation
    let revParsed = 0;
    if (revenueAmount.trim()) {
      const res = parseSafeDecimal(revenueAmount, { allowNegative: false });
      if (!res.isValid) {
        setErrorMessage(t("errors.amountInvalid"));
        return;
      }
      revParsed = res.value;
    }

    let opexParsed = 0;
    if (opexAmount.trim()) {
      const res = parseSafeDecimal(opexAmount, { allowNegative: false });
      if (!res.isValid) {
        setErrorMessage(t("errors.amountInvalid"));
        return;
      }
      opexParsed = res.value;
    }

    let baselineParsed = 0;
    if (baselineAmount.trim()) {
      const res = parseSafeDecimal(baselineAmount, { allowNegative: false });
      if (!res.isValid) {
        setErrorMessage(t("errors.amountInvalid"));
        return;
      }
      baselineParsed = res.value;
    } else {
      // Default baseline to planned outlay (OPEX), or total budget basis
      baselineParsed = opexParsed > 0 ? opexParsed : revParsed;
    }

    try {
      // Step 1: Cycle creation (reused if already created on prior attempt)
      let cycleId = createdCycleId;
      if (!cycleId) {
        const cycle = await createCycle.mutateAsync({
          legalEntityId,
          name: name.trim(),
          cycleType: "AnnualBudget",
          horizon: "Monthly",
          startPeriod,
          endPeriod
        });
        cycleId = cycle.id;
        setCreatedCycleId(cycleId);
      }

      // Step 2: Version creation (reused if already created on prior attempt)
      let versionId = createdVersionId;
      if (!versionId) {
        const version = await createVersion.mutateAsync({
          cycleId,
          modelVersionId: defaultModelVersionId,
          name: `${name.trim()} - Base`,
          versionKind: "Budget"
        });
        versionId = version.id;
        setCreatedVersionId(versionId);
      }

      // Step 3: Spread Revenue to grid using server-authoritative spreading capability
      const targetPeriods = spreadMethod === "Equal" ? fiscalPeriods : [startPeriod];
      const count = targetPeriods.length;

      if (revParsed > 0 && !hasRecordedRevenue) {
        await spreadExact.mutateAsync({
          planVersionId: versionId,
          legalEntityId,
          metricCode: "Revenue",
          dimensionKey: {},
          total: revParsed,
          currencyCode,
          method: spreadMethod === "Equal" ? "Even" : "Manual",
          targetPeriods,
          weights: spreadMethod === "Equal" ? targetPeriods.map(() => 1) : [1]
        });
        setHasRecordedRevenue(true);
      }

      // Step 4: Record OPEX lines if provided (idempotent guard prevents duplicate lines on retry)
      if (opexParsed > 0 && !hasRecordedOpex) {
        const totalCents = Math.round(opexParsed * 100);
        const baseCents = Math.floor(totalCents / count);
        let remainderCents = totalCents - baseCents * count;

        for (let idx = 0; idx < count; idx++) {
          const p = targetPeriods[idx]!;
          const periodCents = baseCents + (remainderCents > 0 ? 1 : 0);
          if (remainderCents > 0) remainderCents--;
          const opexPeriod = periodCents / 100;

          await addOpexLine.mutateAsync({
            planVersionId: versionId,
            legalEntityId,
            categoryCode: "GeneralOperations",
            periodStart: p,
            method: "Fixed",
            baseAmount: opexPeriod,
            driverValue: 0,
            rate: 0,
            growthPercent: 0,
            inflationPercent: 0,
            currencyCode,
            source: `SME Budget:${spreadMethod}`
          });
        }
        setHasRecordedOpex(true);
      }

      // Step 5: Establish initial baseline with explicit amount (idempotent guard prevents duplicate baselines on retry)
      if (baselineParsed > 0 && !hasCreatedBaseline) {
        await createBaseline.mutateAsync({
          planVersionId: versionId,
          name: `${name.trim()} - Baseline`,
          originalTotal: baselineParsed,
          currencyCode
        });
        setHasCreatedBaseline(true);
      }

      // Complete and notify caller with new version ID
      onCreated?.(versionId);
      onClose();
    } catch (err) {
      console.error("[SimpleAnnualBudgetModal Error]", err);
      const mapped = mapPlanningError(err);
      setErrorMessage(`${t(mapped.messageKey as never)} (${mapped.code})`);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.createAnnualBudget")}
      size="large"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {/* Reassuring Educational Banner for SME Owner */}
        <Surface style={{ padding: "0.85rem 1rem", backgroundColor: "#f8fafc", border: "1px solid #cbd5e1", borderRadius: "6px" }}>
          <p style={{ margin: "0 0 0.5rem 0", fontSize: "0.875rem", color: "#1e293b", fontWeight: 600 }}>
            {t("sme.intro")}
          </p>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.5rem", fontSize: "0.8rem", color: "#475569" }}>
            <div>
              <strong style={{ color: "#0f766e" }}>• {t("labels.revenue")}:</strong> {t("sme.revenueHelp")}
            </div>
            <div>
              <strong style={{ color: "#c2410c" }}>• {t("labels.opex")}:</strong> {t("sme.opexHelp")}
            </div>
            <div>
              <strong style={{ color: "#1e40af" }}>• {t("fields.originalBudget")}:</strong> {t("sme.originalBudgetHelp")}
            </div>
          </div>
        </Surface>

        {errorMessage ? <Alert variant="danger">{errorMessage}</Alert> : null}

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "1rem" }}>
          <TextField
            label={t("fields.name")}
            value={name}
            onChange={setName}
            isRequired
          />
          <Select
            label={t("fields.spreadMethod")}
            selectedKey={spreadMethod}
            onSelectionChange={(k) => setSpreadMethod(k === "Single" ? "Single" : "Equal")}
            options={[
              { id: "Equal", label: t("labels.equalSpread") },
              { id: "Single", label: t("labels.singlePeriod") }
            ]}
          />
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "1rem" }}>
          <LocalDateField
            label={t("fields.startPeriod")}
            value={startPeriod}
            onChange={setStartPeriod}
            isRequired
          />
          <LocalDateField
            label={t("fields.endPeriod")}
            value={endPeriod}
            onChange={setEndPeriod}
            isRequired
          />
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "1rem" }}>
          <MoneyField
            label={t("labels.revenueAmount")}
            value={{ amount: revenueAmount, currency: currencyCode }}
            onChange={(v) => setRevenueAmount(v.amount)}
            defaultCurrency={currencyCode}
            isRequired
          />
          <MoneyField
            label={t("labels.opexAmount")}
            value={{ amount: opexAmount, currency: currencyCode }}
            onChange={(v) => setOpexAmount(v.amount)}
            defaultCurrency={currencyCode}
            isRequired
          />
          <MoneyField
            label={t("fields.baselineAmount")}
            value={{ amount: baselineAmount, currency: currencyCode }}
            onChange={(v) => setBaselineAmount(v.amount)}
            defaultCurrency={currencyCode}
          />
        </div>

        {/* Live Distribution Preview */}
        {distributionPreview.length > 0 && (revenueAmount || opexAmount) ? (
          <Surface style={{ padding: "0.75rem 1rem", backgroundColor: "#ffffff", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: "0.5rem", flexWrap: "wrap", gap: "0.5rem" }}>
              <span style={{ fontSize: "0.85rem", fontWeight: 700, color: "#102a43" }}>
                {t("sme.periodPreview")} ({distributionPreview.length} {t("fields.period")}):
              </span>
              <span style={{ fontSize: "0.75rem", color: "#64748b" }}>
                {t("sme.spreadExplain")}
              </span>
            </div>
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(130px, 1fr))", gap: "0.5rem", maxHeight: "120px", overflowY: "auto" }}>
              {distributionPreview.map((item) => (
                <div key={item.period} style={{ padding: "0.35rem 0.5rem", backgroundColor: "#f1f5f9", borderRadius: "4px", fontSize: "0.75rem" }}>
                  <div style={{ fontWeight: 600, color: "#334155" }}>{item.period}</div>
                  {item.revenue > 0 ? (
                    <div style={{ color: "#0f766e" }}>
                      + <MoneyDisplay value={toMoney(item.revenue, currencyCode)} />
                    </div>
                  ) : null}
                  {item.opex > 0 ? (
                    <div style={{ color: "#c2410c" }}>
                      - <MoneyDisplay value={toMoney(item.opex, currencyCode)} />
                    </div>
                  ) : null}
                </div>
              ))}
            </div>
          </Surface>
        ) : null}

        {/* Next Steps Guidance */}
        <p style={{ margin: 0, fontSize: "0.8rem", color: "#64748b", fontStyle: "italic" }}>
          💡 {t("sme.nextStepsHelp")}
        </p>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem", marginTop: "0.5rem" }}>
          <Button type="button" variant="secondary" onPress={onClose} isDisabled={isPending}>
            {t("actions.cancel")}
          </Button>
          <Button type="submit" variant="primary" isDisabled={isPending} isLoading={isPending}>
            {t("actions.createAnnualBudget")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
