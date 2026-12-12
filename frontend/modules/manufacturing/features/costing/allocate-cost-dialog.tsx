import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { useAllocateOutputCostMutation } from "../../hooks/use-manufacturing.ts";

export interface AllocateCostDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly orderId: string;
  readonly outputId: string;
  readonly currencyCode: string;
}

export function AllocateCostDialog({ isOpen, onClose, orderId, outputId, currencyCode }: AllocateCostDialogProps): React.JSX.Element {
  const { t } = useTranslation("manufacturing");
  const allocateMutation = useAllocateOutputCostMutation();

  const [allocationBasis, setAllocationBasis] = useState<"FixedValue" | "Percentage" | "Residual">("Residual");
  const [allocationValue, setAllocationValue] = useState("");
  const [allocatedAmount, setAllocatedAmount] = useState("");
  const requestIdentity = useRef({ key: "", payload: "" });

  useEffect(() => {
    if (!isOpen) return;
    setAllocationBasis("Residual");
    setAllocationValue("");
    setAllocatedAmount("");
    requestIdentity.current = { key: `cost-allocation-${crypto.randomUUID()}`, payload: "" };
  }, [isOpen, outputId]);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const amountVal = allocationBasis === "FixedValue" ? Number(allocatedAmount) : 0;
    const allocationVal = allocationBasis === "FixedValue" ? amountVal
      : allocationBasis === "Residual" ? 0 : Number(allocationValue);
    if (!currencyCode || !Number.isFinite(allocationVal) || allocationVal < 0
      || (allocationBasis === "Percentage" && allocationVal > 100)
      || (allocationBasis === "FixedValue" && (!Number.isFinite(amountVal) || amountVal <= 0))) return;

    const request = {
      outputId,
      allocationBasis,
      allocationValue: allocationVal,
      allocatedAmount: amountVal,
      currencyCode: currencyCode.trim().toUpperCase()
    };
    const payload = JSON.stringify(request);
    if (requestIdentity.current.payload !== payload) {
      requestIdentity.current = { key: `cost-allocation-${crypto.randomUUID()}`, payload };
    }

    allocateMutation.mutate(
      {
        orderId,
        request: {
          ...request,
          idempotencyKey: requestIdentity.current.key
        }
      },
      {
        onSuccess: () => {
          onClose();
        }
      }
    );
  };

  const isLoading = allocateMutation.isPending;

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("costing.allocateCost")}
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "16px" }}>
        <div style={{ display: "flex", flexDirection: "column", gap: "6px" }}>
          <label style={{ fontSize: "13px", fontWeight: 600, color: "#1e293b" }}>
            {t("costing.allocationBasis")}
          </label>
          <select
            value={allocationBasis}
            onChange={(e) => setAllocationBasis(e.target.value as "FixedValue" | "Percentage" | "Residual")}
            style={{
              padding: "8px 12px",
              borderRadius: "6px",
              border: "1px solid #cbd5e1",
              fontSize: "14px",
              background: "#ffffff"
            }}
          >
            <option value="FixedValue">{t("costing.allocationBasisFixedValue")}</option>
            <option value="Percentage">{t("costing.allocationBasisPercentage")}</option>
            <option value="Residual">{t("costing.allocationBasisResidual")}</option>
          </select>
        </div>

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "12px" }}>
          {allocationBasis === "Percentage" && <TextField
            label={t(allocationBasis === "Percentage" ? "costing.allocationPercentage" : "costing.allocationValue")}
            type="number"
            value={allocationValue}
            onChange={setAllocationValue}
            min="0"
            max={allocationBasis === "Percentage" ? "100" : undefined}
            required
          />}
          {allocationBasis === "FixedValue" && <TextField
            label={t("costing.allocatedAmount")}
            type="number"
            value={allocatedAmount}
            onChange={setAllocatedAmount}
            min="0.000001"
            required
          />}
        </div>

        <TextField
          label={t("common.currency")}
          value={currencyCode}
          isReadOnly
          required
        />

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "8px", marginTop: "12px" }}>
          <Button type="button" variant="secondary" onClick={onClose} disabled={isLoading}>
            {t("common.cancel")}
          </Button>
          <Button type="submit" variant="primary" disabled={isLoading || !currencyCode
            || (allocationBasis !== "Residual" && !allocationValue)
            || (allocationBasis === "FixedValue" && !allocatedAmount)}>
            {isLoading ? t("common.loading") : t("common.save")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
