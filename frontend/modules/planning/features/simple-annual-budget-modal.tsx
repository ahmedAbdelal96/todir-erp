import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import { MoneyField } from "../../../components/fields/money-field.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import {
  useCreatePlanningCycle,
  useCreatePlanVersion,
  useCreateBaseline,
  useWriteGridBatch
} from "../hooks/use-planning-queries.ts";
import { mapPlanningError } from "../services/planning-error-map.ts";
import { parseSafeDecimal, generateFiscalPeriods } from "../utils.ts";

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

  const createCycle = useCreatePlanningCycle();
  const createVersion = useCreatePlanVersion();
  const createBaseline = useCreateBaseline();
  const writeGrid = useWriteGridBatch();

  const isPending =
    createCycle.isPending || createVersion.isPending || createBaseline.isPending || writeGrid.isPending;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);
    if (!name.trim() || !defaultModelVersionId) {
      setErrorMessage(t("errors.generic"));
      return;
    }

    // Strict decimal validation - no arbitrary Number() || 0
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

      // Step 3: Spread inputs across authoritative fiscal periods
      const fiscalPeriods = generateFiscalPeriods(startPeriod, endPeriod);
      const targetPeriods = spreadMethod === "Equal" ? fiscalPeriods : [startPeriod];
      const count = targetPeriods.length;

      const cells = [];
      if (revParsed > 0) {
        const revPerPeriod = Math.round((revParsed / count) * 100) / 100;
        for (const p of targetPeriods) {
          cells.push({
            legalEntityId,
            periodStart: p,
            metricCode: "Revenue",
            dimensionKey: {},
            amount: revPerPeriod,
            currencyCode,
            explicitZero: false,
            sourceLabel: `SME Budget:${spreadMethod}`
          });
        }
      }

      if (opexParsed > 0) {
        const opexPerPeriod = Math.round((opexParsed / count) * 100) / 100;
        for (const p of targetPeriods) {
          cells.push({
            legalEntityId,
            periodStart: p,
            metricCode: "OPEX",
            dimensionKey: {},
            amount: opexPerPeriod,
            currencyCode,
            explicitZero: false,
            sourceLabel: `SME Budget:${spreadMethod}`
          });
        }
      }

      if (cells.length > 0) {
        await writeGrid.mutateAsync({
          planVersionId: versionId,
          cells
        });
      }

      // Step 4: Create Authoritative Budget Baseline
      if (baselineParsed > 0) {
        await createBaseline.mutateAsync({
          planVersionId: versionId,
          name: `${name.trim()} Baseline`,
          originalTotal: baselineParsed,
          currencyCode
        });
      }

      onCreated?.(versionId);
      onClose();
    } catch (err) {
      const mapped = mapPlanningError(err);
      setErrorMessage(t(mapped.messageKey as never));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.createAnnualBudget")}
      size="medium"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorMessage ? <Alert variant="danger">{errorMessage}</Alert> : null}

        <TextField
          label={t("fields.name")}
          value={name}
          onChange={setName}
          isRequired
        />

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

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "1rem" }}>
          <MoneyField
            label={t("labels.revenueAmount")}
            value={{ amount: revenueAmount, currency: currencyCode }}
            onChange={(v) => setRevenueAmount(v.amount)}
            defaultCurrency={currencyCode}
          />
          <MoneyField
            label={t("labels.opexAmount")}
            value={{ amount: opexAmount, currency: currencyCode }}
            onChange={(v) => {
              setOpexAmount(v.amount);
              if (!baselineAmount) {
                setBaselineAmount(v.amount);
              }
            }}
            defaultCurrency={currencyCode}
          />
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "1rem" }}>
          <MoneyField
            label={t("fields.baselineAmount")}
            value={{ amount: baselineAmount, currency: currencyCode }}
            onChange={(v) => setBaselineAmount(v.amount)}
            defaultCurrency={currencyCode}
          />
          <Select
            label={t("fields.spreadMethod")}
            selectedKey={spreadMethod}
            onSelectionChange={(k) => k && setSpreadMethod(k as typeof spreadMethod)}
            options={[
              { id: "Equal", label: t("labels.equalSpread") },
              { id: "Single", label: t("labels.singlePeriod") }
            ]}
          />
        </div>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem", marginTop: "0.5rem" }}>
          <Button type="button" variant="secondary" onPress={onClose}>
            {t("actions.cancel")}
          </Button>
          <Button type="submit" variant="primary" isDisabled={isPending}>
            {t("actions.createAnnualBudget")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
