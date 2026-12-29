import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { useDevelopments, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { useRealEstateErrorMessage } from "./real-estate-badges.tsx";
import type { PaymentPlanLineInput, PriceRuleInput } from "../types.ts";
import styles from "../real-estate.module.css";

const SCOPE_KINDS = ["Development", "UnitType", "Location", "Unit"] as const;
const UNIT_TYPES = ["Apartment", "Villa", "Commercial", "Plot", "Building", "LandParcel", "Other"] as const;
const ALLOCATION_KINDS = ["Percentage", "FixedAmount", "Residual"] as const;
const DUE_DATE_BASES = ["FixedDate", "ContractDate", "Handover", "CustomEvent"] as const;
const COMPONENTS = ["DOWNPAYMENT", "INSTALLMENT", "HANDOVER", "MAINTENANCE", "UnitPrice"] as const;

export function PriceListDialog({
  entityId,
  mode,
  priceListId,
  initialEffectiveFrom,
  initialEffectiveTo,
  initialRules,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly mode: "create" | "revise";
  readonly priceListId?: string | undefined;
  readonly initialEffectiveFrom?: string | undefined;
  readonly initialEffectiveTo?: string | null | undefined;
  readonly initialRules?: readonly PriceRuleInput[] | undefined;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const { baseCurrencyCode } = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: devs } = useDevelopments(entityId);

  const [developmentId, setDevelopmentId] = useState(devs?.[0]?.id ?? "");
  const [code, setCode] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [currencyCode, setCurrencyCode] = useState(baseCurrencyCode || "EGP");
  const [effectiveFrom, setEffectiveFrom] = useState(initialEffectiveFrom ?? new Date().toISOString().slice(0, 10));
  const [effectiveTo, setEffectiveTo] = useState(initialEffectiveTo ?? "");
  const [rules, setRules] = useState<PriceRuleInput[]>(
    initialRules && initialRules.length > 0
      ? [...initialRules]
      : [{ scopeKind: "Development", fixedPrice: 1000000, areaRate: null, areaBasis: null, unitType: null, scopeReference: null, includedPremium: 0 }]
  );
  const [error, setError] = useState<string | null>(null);

  const updateRule = (idx: number, patch: Partial<PriceRuleInput>) => {
    setRules(prev => prev.map((r, i) => (i === idx ? { ...r, ...patch } : r)));
  };

  const handleSubmit = async () => {
    setError(null);
    const targetDevId = developmentId || devs?.[0]?.id || "";
    if (mode === "create" && (!targetDevId || !code.trim() || !displayName.trim())) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      if (mode === "create") {
        await mutations.createPriceList.mutateAsync({
          body: {
            developmentId: targetDevId,
            code: code.trim(),
            displayName: displayName.trim(),
            currencyCode: currencyCode.trim() || baseCurrencyCode || "EGP",
            effectiveFrom,
            effectiveTo: effectiveTo || null,
            rules
          }
        });
      } else if (priceListId) {
        await mutations.createPriceListRevision.mutateAsync({
          priceListId,
          body: { effectiveFrom, effectiveTo: effectiveTo || null, rules }
        });
      }
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={mode === "create" ? t("actions.createPriceList") : t("actions.revisePriceList")}
      size="large"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button
            variant="primary"
            isDisabled={mutations.createPriceList.isPending || mutations.createPriceListRevision.isPending}
            onPress={handleSubmit}
          >
            {t("actions.save")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        {mode === "create" && (
          <div className={styles.grid2}>
            <Select
              label={t("fields.development")}
              selectedKey={developmentId || devs?.[0]?.id || null}
              onSelectionChange={k => setDevelopmentId(String(k ?? ""))}
              options={(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))}
            />
            <TextField label={t("fields.code")} value={code} onChange={setCode} inputDir="ltr" isRequired />
            <TextField label={t("fields.displayName")} value={displayName} onChange={setDisplayName} isRequired />
            <TextField label={t("fields.currencyCode")} value={currencyCode} onChange={setCurrencyCode} inputDir="ltr" />
          </div>
        )}
        <div className={styles.grid2}>
          <TextField label={t("fields.effectiveFrom")} type="date" value={effectiveFrom} onChange={setEffectiveFrom} inputDir="ltr" />
          <TextField label={t("fields.effectiveTo")} type="date" value={effectiveTo} onChange={setEffectiveTo} inputDir="ltr" />
        </div>
        <div className={styles.subSection}>
          <div className={styles.rowBetween}>
            <strong>{t("fields.priceList")}</strong>
            <Button
              variant="secondary"
              size="small"
              onPress={() => setRules(prev => [...prev, { scopeKind: "UnitType", unitType: "Apartment", fixedPrice: null, areaRate: 15000, areaBasis: "PlannedArea", scopeReference: null, includedPremium: 0 }])}
            >
              {t("actions.addRow")}
            </Button>
          </div>
          <div className={styles.stack}>
            {rules.map((rule, idx) => (
              <div key={idx} className={styles.grid3}>
                <Select
                  label={t("fields.scopeKind")}
                  selectedKey={rule.scopeKind}
                  onSelectionChange={k => updateRule(idx, { scopeKind: String(k ?? "Development") })}
                  options={SCOPE_KINDS.map(s => ({ id: s, label: t(`enums.scopeKind.${s}`) }))}
                />
                {rule.scopeKind === "UnitType" ? (
                  <Select
                    label={t("fields.unitType")}
                    selectedKey={rule.unitType ?? "Apartment"}
                    onSelectionChange={k => updateRule(idx, { unitType: String(k ?? "Apartment") })}
                    options={UNIT_TYPES.map(u => ({ id: u, label: t(`enums.unitType.${u}`) }))}
                  />
                ) : rule.scopeKind === "Location" || rule.scopeKind === "Unit" ? (
                  <TextField
                    label={t("fields.scopeReference")}
                    value={rule.scopeReference ?? ""}
                    onChange={v => updateRule(idx, { scopeReference: v || null })}
                    inputDir="ltr"
                  />
                ) : (
                  <div />
                )}
                <TextField
                  label={t("fields.fixedPrice")}
                  value={rule.fixedPrice?.toString() ?? ""}
                  onChange={v => updateRule(idx, { fixedPrice: v ? Number(v) : null })}
                  inputDir="ltr"
                />
                <TextField
                  label={t("fields.areaRate")}
                  value={rule.areaRate?.toString() ?? ""}
                  onChange={v => updateRule(idx, { areaRate: v ? Number(v) : null })}
                  inputDir="ltr"
                />
                <TextField
                  label={t("fields.includedPremium")}
                  value={rule.includedPremium.toString()}
                  onChange={v => updateRule(idx, { includedPremium: Number(v) || 0 })}
                  inputDir="ltr"
                />
                <div style={{ display: "flex", alignItems: "flex-end" }}>
                  <Button variant="ghost" size="small" isDisabled={rules.length <= 1} onPress={() => setRules(prev => prev.filter((_, i) => i !== idx))}>
                    {t("actions.removeRow")}
                  </Button>
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>
    </Dialog>
  );
}

export function PaymentPlanDialog({
  entityId,
  mode,
  planId,
  initialLines,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly mode: "create" | "revise";
  readonly planId?: string | undefined;
  readonly initialLines?: readonly PaymentPlanLineInput[] | undefined;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const { baseCurrencyCode } = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: devs } = useDevelopments(entityId);

  const [developmentId, setDevelopmentId] = useState(devs?.[0]?.id ?? "");
  const [code, setCode] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [currencyCode, setCurrencyCode] = useState(baseCurrencyCode || "EGP");
  const [lines, setLines] = useState<PaymentPlanLineInput[]>(
    initialLines && initialLines.length > 0
      ? [...initialLines]
      : [
          { sequence: 1, allocationKind: "Percentage", percentage: 20, amount: null, dueDateBasis: "ContractDate", daysAfterBasis: 0, dueDate: null, componentCode: "DOWNPAYMENT" },
          { sequence: 2, allocationKind: "Residual", percentage: null, amount: null, dueDateBasis: "Handover", daysAfterBasis: null, dueDate: null, componentCode: "HANDOVER" }
        ]
  );
  const [error, setError] = useState<string | null>(null);

  const updateLine = (idx: number, patch: Partial<PaymentPlanLineInput>) => {
    setLines(prev => prev.map((l, i) => (i === idx ? { ...l, ...patch } : l)));
  };

  const handleSubmit = async () => {
    setError(null);
    const targetDevId = developmentId || devs?.[0]?.id || "";
    if (mode === "create" && (!targetDevId || !code.trim() || !displayName.trim())) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      const normalized = lines.map((l, i) => ({ ...l, sequence: i + 1 }));
      if (mode === "create") {
        await mutations.createPaymentPlan.mutateAsync({
          body: {
            developmentId: targetDevId,
            code: code.trim(),
            displayName: displayName.trim(),
            currencyCode: currencyCode.trim() || baseCurrencyCode || "EGP",
            lines: normalized
          }
        });
      } else if (planId) {
        await mutations.createPaymentPlanRevision.mutateAsync({
          planId,
          body: { lines: normalized }
        });
      }
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={mode === "create" ? t("actions.createPaymentPlan") : t("actions.revisePaymentPlan")}
      size="large"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button
            variant="primary"
            isDisabled={mutations.createPaymentPlan.isPending || mutations.createPaymentPlanRevision.isPending}
            onPress={handleSubmit}
          >
            {t("actions.save")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        {mode === "create" && (
          <div className={styles.grid2}>
            <Select
              label={t("fields.development")}
              selectedKey={developmentId || devs?.[0]?.id || null}
              onSelectionChange={k => setDevelopmentId(String(k ?? ""))}
              options={(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))}
            />
            <TextField label={t("fields.code")} value={code} onChange={setCode} inputDir="ltr" isRequired />
            <TextField label={t("fields.displayName")} value={displayName} onChange={setDisplayName} isRequired />
            <TextField label={t("fields.currencyCode")} value={currencyCode} onChange={setCurrencyCode} inputDir="ltr" />
          </div>
        )}
        <div className={styles.subSection}>
          <div className={styles.rowBetween}>
            <strong>{t("fields.paymentPlan")}</strong>
            <Button
              variant="secondary"
              size="small"
              onPress={() => setLines(prev => [...prev, { sequence: prev.length + 1, allocationKind: "FixedAmount", amount: 100000, percentage: null, dueDateBasis: "FixedDate", dueDate: new Date().toISOString().slice(0, 10), daysAfterBasis: null, componentCode: "INSTALLMENT" }])}
            >
              {t("actions.addRow")}
            </Button>
          </div>
          <div className={styles.stack}>
            {lines.map((line, idx) => (
              <div key={idx} className={styles.grid3}>
                <Select
                  label={t("fields.componentCode")}
                  selectedKey={line.componentCode}
                  onSelectionChange={k => updateLine(idx, { componentCode: String(k ?? "INSTALLMENT") })}
                  options={COMPONENTS.map(c => ({ id: c, label: t(`enums.componentCode.${c}`) }))}
                />
                <Select
                  label={t("fields.allocationKind")}
                  selectedKey={line.allocationKind}
                  onSelectionChange={k => updateLine(idx, { allocationKind: String(k ?? "Percentage") })}
                  options={ALLOCATION_KINDS.map(a => ({ id: a, label: t(`enums.allocationKind.${a}`) }))}
                />
                {line.allocationKind === "Percentage" ? (
                  <TextField label={t("fields.percentage")} value={line.percentage?.toString() ?? ""} onChange={v => updateLine(idx, { percentage: v ? Number(v) : null, amount: null })} inputDir="ltr" />
                ) : line.allocationKind === "FixedAmount" ? (
                  <TextField label={t("fields.amount")} value={line.amount?.toString() ?? ""} onChange={v => updateLine(idx, { amount: v ? Number(v) : null, percentage: null })} inputDir="ltr" />
                ) : (
                  <div />
                )}
                <Select
                  label={t("fields.dueDateBasis")}
                  selectedKey={line.dueDateBasis}
                  onSelectionChange={k => updateLine(idx, { dueDateBasis: String(k ?? "ContractDate") })}
                  options={DUE_DATE_BASES.map(d => ({ id: d, label: t(`enums.dueDateBasis.${d}`) }))}
                />
                {line.dueDateBasis === "FixedDate" ? (
                  <TextField label={t("fields.dueDate")} type="date" value={line.dueDate ?? ""} onChange={v => updateLine(idx, { dueDate: v || null })} inputDir="ltr" />
                ) : line.dueDateBasis === "ContractDate" ? (
                  <TextField label={t("fields.daysAfterBasis")} value={line.daysAfterBasis?.toString() ?? "0"} onChange={v => updateLine(idx, { daysAfterBasis: Number(v) || 0 })} inputDir="ltr" />
                ) : (
                  <div />
                )}
                <div style={{ display: "flex", alignItems: "flex-end" }}>
                  <Button variant="ghost" size="small" isDisabled={lines.length <= 1} onPress={() => setLines(prev => prev.filter((_, i) => i !== idx))}>
                    {t("actions.removeRow")}
                  </Button>
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>
    </Dialog>
  );
}
