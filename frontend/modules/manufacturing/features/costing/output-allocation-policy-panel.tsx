import React, { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useOptionalPermissions } from "../../../../core/runtime/runtime-provider.tsx";
import { fetchEffectiveAccess } from "../../../../core/runtime/effective-access.ts";
import { Button } from "../../../../components/primitives/button.tsx";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Select } from "../../../../components/primitives/select.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { ProductPicker, type ProductPickerSelection } from "../../../catalog/public.ts";
import { manufacturingApi } from "../../services/manufacturing-api.ts";
import { usePlantsQuery } from "../../hooks/use-manufacturing.ts";
import type { CreateOutputCostAllocationPolicyRequest, OutputCostAllocationPolicyLine } from "../../types.ts";

interface RuleDraft {
  readonly outputType: string;
  readonly productVariantId: string;
  readonly plannedBaseQuantity: string;
  readonly allocationBasis: string;
  readonly allocationValue: string;
}

const newRule = (): RuleDraft => ({ outputType: "Good", productVariantId: "", plannedBaseQuantity: "1", allocationBasis: "Percentage", allocationValue: "100" });

export function OutputAllocationPolicyPanel({ legalEntityId }: { readonly legalEntityId: string }): React.JSX.Element {
  const { t } = useTranslation("manufacturing");
  const queryClient = useQueryClient();
  const permissionContext = useOptionalPermissions();
  const { data: effectiveAccess } = useQuery({
    queryKey: ["manufacturing", "output-allocation-access", legalEntityId],
    queryFn: () => fetchEffectiveAccess(legalEntityId),
    enabled: Boolean(legalEntityId && !permissionContext),
    staleTime: 30_000
  });
  const effectivePermissions = effectiveAccess?.permissions ?? [];
  const canRead = permissionContext?.hasPermission("manufacturing.cost.read") ?? effectivePermissions.includes("manufacturing.cost.read");
  const canManage = permissionContext?.hasPermission("manufacturing.cost.manage") ?? effectivePermissions.includes("manufacturing.cost.manage");
  const { data: plants = [] } = usePlantsQuery(legalEntityId);
  const [plantId, setPlantId] = useState("");
  const selectedPlantId = plantId || plants[0]?.id || "";
  const queryKey = ["manufacturing", "output-allocation-policies", legalEntityId, selectedPlantId] as const;
  const { data: policies = [], isLoading, isError } = useQuery({
    queryKey,
    queryFn: () => manufacturingApi.listOutputCostAllocationPolicies(legalEntityId, selectedPlantId),
    enabled: Boolean(canRead && legalEntityId && selectedPlantId),
    staleTime: 15_000
  });
  const [isOpen, setOpen] = useState(false);
  const [effectiveFrom, setEffectiveFrom] = useState(new Date().toISOString().slice(0, 10));
  const [residualTreatment, setResidualTreatment] = useState("RetainInWip");
  const [lossTreatment, setLossTreatment] = useState("RetainInWip");
  const [rules, setRules] = useState<RuleDraft[]>([newRule()]);
  const createMutation = useMutation({
    mutationFn: (request: CreateOutputCostAllocationPolicyRequest) => manufacturingApi.createOutputCostAllocationPolicy(legalEntityId, selectedPlantId, request),
    onSuccess: () => queryClient.invalidateQueries({ queryKey })
  });
  const approveMutation = useMutation({
    mutationFn: (policyId: string) => manufacturingApi.approveOutputCostAllocationPolicy(legalEntityId, selectedPlantId, policyId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey })
  });
  const plantOptions = useMemo(() => plants.map((plant) => ({ id: plant.id, label: `${plant.name} (${plant.code})` })), [plants]);

  if (!canRead) return <></>;

  const updateRule = (index: number, change: Partial<RuleDraft>) => setRules((current) => current.map((rule, item) => item === index ? { ...rule, ...change } : rule));
  const submit = async () => {
    const lines = rules.map((rule) => ({
      outputType: rule.outputType,
      productVariantId: rule.outputType === "Loss" ? null : rule.productVariantId || null,
      plannedBaseQuantity: Number(rule.plannedBaseQuantity),
      allocationBasis: rule.allocationBasis,
      allocationValue: Number(rule.allocationValue)
    }));
    if (!lines.length || lines.some((line) => line.plannedBaseQuantity <= 0 || (line.outputType !== "Loss" && !line.productVariantId))) return;
    await createMutation.mutateAsync({ effectiveFrom, residualTreatment, lossTreatment, lines });
    setOpen(false);
    setRules([newRule()]);
  };

  return (
    <section style={{ background: "#fff", border: "1px solid #cbd5e1", borderRadius: 8, padding: 16, marginBottom: 16, boxShadow: "0 1px 3px rgba(0,0,0,0.05)" }}>
      <div style={{ display: "flex", alignItems: "end", justifyContent: "space-between", flexWrap: "wrap", gap: 12, marginBottom: 12 }}>
        <div>
          <h3 style={{ margin: 0, color: "#102a43" }}>{t("costing.outputAllocationPolicies.title")}</h3>
          <p style={{ margin: "4px 0 0", color: "#64748b" }}>{t("costing.outputAllocationPolicies.description")}</p>
        </div>
        {canManage && <Button onPress={() => setOpen(true)} isDisabled={!selectedPlantId}>{t("costing.outputAllocationPolicies.create")}</Button>}
      </div>
      <div style={{ maxWidth: 440, marginBottom: 12 }}>
        <Select label={t("costing.outputAllocationPolicies.plant")} selectedKey={selectedPlantId || null} onSelectionChange={(key) => setPlantId(String(key))} options={plantOptions} />
      </div>
      {isLoading ? <div>{t("common.loading", "Loading…")}</div> : isError ? <div role="alert">{t("costing.outputAllocationPolicies.loadError")}</div> : policies.length === 0 ? <div>{t("costing.outputAllocationPolicies.empty")}</div> : (
        <div style={{ overflowX: "auto" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", minWidth: 680 }}>
            <thead><tr>
              <th style={{ textAlign: "start", padding: 10 }}>{t("costing.outputAllocationPolicies.version")}</th>
              <th style={{ textAlign: "start", padding: 10 }}>{t("costing.outputAllocationPolicies.effectiveFrom")}</th>
              <th style={{ textAlign: "start", padding: 10 }}>{t("costing.outputAllocationPolicies.state")}</th>
              <th style={{ textAlign: "start", padding: 10 }}>{t("costing.outputAllocationPolicies.rules")}</th>
              <th style={{ textAlign: "start", padding: 10 }}>{t("costing.outputAllocationPolicies.action")}</th>
            </tr></thead>
            <tbody>{policies.map((policy) => (
              <tr key={policy.id}>
                <td style={{ padding: 10 }}>{policy.version}</td>
                <td style={{ padding: 10 }}>{policy.effectiveFrom}</td>
                <td style={{ padding: 10 }}>{t(`costing.outputAllocationPolicies.states.${policy.state}`, { defaultValue: t("costing.outputAllocationPolicies.states.unknown") })}</td>
                <td style={{ padding: 10 }}>{policy.lines.map((line: OutputCostAllocationPolicyLine) => `${t(`costing.outputAllocationPolicies.types.${line.outputType}` as any)} · ${line.allocationValue} ${line.allocationBasis === "Percentage" ? "%" : policy.currencyCode}`).join("، ")}</td>
                <td style={{ padding: 10 }}>{canManage && policy.state === "Draft" && <Button size="small" isLoading={approveMutation.isPending} onPress={() => void approveMutation.mutateAsync(policy.id)}>{t("costing.outputAllocationPolicies.approve")}</Button>}</td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      )}
      {createMutation.isError && <div role="alert">{t("costing.outputAllocationPolicies.saveError")}</div>}
      {approveMutation.isError && <div role="alert">{t("costing.outputAllocationPolicies.approveError")}</div>}

      <Dialog isOpen={isOpen} onOpenChange={setOpen} title={t("costing.outputAllocationPolicies.createTitle")}>
        <div style={{ display: "grid", gap: 12, paddingBlock: 12, maxHeight: "65vh", overflowY: "auto" }}>
          <TextField type="date" label={t("costing.outputAllocationPolicies.effectiveFrom")} value={effectiveFrom} onChange={setEffectiveFrom} isRequired />
          <Select label={t("costing.outputAllocationPolicies.residualTreatment")} selectedKey={residualTreatment} onSelectionChange={(key) => setResidualTreatment(String(key))} options={[
            { id: "RetainInWip", label: t("costing.outputAllocationPolicies.retainWip") }, { id: "AssignToOutput", label: t("costing.outputAllocationPolicies.assignResidual") }
          ]} />
          <Select label={t("costing.outputAllocationPolicies.lossTreatment")} selectedKey={lossTreatment} onSelectionChange={(key) => setLossTreatment(String(key))} options={[
            { id: "RetainInWip", label: t("costing.outputAllocationPolicies.retainLoss") }, { id: "AbsorbIntoGoodOutputs", label: t("costing.outputAllocationPolicies.absorbLoss") }
          ]} />
          {rules.map((rule, index) => (
            <div key={index} style={{ display: "grid", gap: 10, border: "1px solid #cbd5e1", borderRadius: 8, padding: 12 }}>
              <div style={{ display: "flex", gap: 8, alignItems: "end" }}>
                <Select label={t("costing.outputAllocationPolicies.outputType")} selectedKey={rule.outputType} onSelectionChange={(key) => updateRule(index, { outputType: String(key), productVariantId: String(key) === "Loss" ? "" : rule.productVariantId })} options={[
                  { id: "Good", label: t("costing.outputAllocationPolicies.types.Good") }, { id: "CoProduct", label: t("costing.outputAllocationPolicies.types.CoProduct") }, { id: "ByProduct", label: t("costing.outputAllocationPolicies.types.ByProduct") }, { id: "Loss", label: t("costing.outputAllocationPolicies.types.Loss") }
                ]} />
                <Button variant="secondary" size="small" isDisabled={rules.length === 1} onPress={() => setRules((current) => current.filter((_, item) => item !== index))}>{t("costing.outputAllocationPolicies.removeRule")}</Button>
              </div>
              {rule.outputType !== "Loss" && <ProductPicker label={t("costing.outputAllocationPolicies.product")} value={rule.productVariantId} isRequired onChange={(selection: ProductPickerSelection) => updateRule(index, { productVariantId: selection.variantId })} />}
              <TextField type="number" min="0.0000000001" step="any" label={t("costing.outputAllocationPolicies.plannedQuantity")} value={rule.plannedBaseQuantity} onChange={(value) => updateRule(index, { plannedBaseQuantity: value })} isRequired />
              <Select label={t("costing.outputAllocationPolicies.basis")} selectedKey={rule.allocationBasis} onSelectionChange={(key) => updateRule(index, { allocationBasis: String(key), allocationValue: String(key) === "Residual" ? "0" : rule.allocationValue || "100" })} options={[
                { id: "Percentage", label: t("costing.outputAllocationPolicies.percentage") }, { id: "FixedValue", label: t("costing.outputAllocationPolicies.fixedValue") }, { id: "Residual", label: t("costing.outputAllocationPolicies.residual") }
              ]} />
              {rule.allocationBasis !== "Residual" && <TextField type="number" min="0.000001" step="any" label={t("costing.outputAllocationPolicies.value")} value={rule.allocationValue} onChange={(value) => updateRule(index, { allocationValue: value })} isRequired />}
            </div>
          ))}
          <Button variant="secondary" onPress={() => setRules((current) => [...current, newRule()])}>{t("costing.outputAllocationPolicies.addRule")}</Button>
          <div style={{ display: "flex", justifyContent: "flex-end", gap: 8 }}>
            <Button variant="secondary" onPress={() => setOpen(false)}>{t("common.cancel", "Cancel")}</Button>
            <Button onPress={() => void submit()} isLoading={createMutation.isPending}>{t("costing.outputAllocationPolicies.submit")}</Button>
          </div>
        </div>
      </Dialog>
    </section>
  );
}
