import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";

export interface ComplianceCancellationDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly onConfirm: (reason: string) => Promise<void>;
  readonly isCancelling?: boolean;
}

export function ComplianceCancellationDialog({ isOpen, onClose, onConfirm, isCancelling = false }: ComplianceCancellationDialogProps): React.JSX.Element | null {
  const { t } = useTranslation("invoicing");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  if (!isOpen) return null;

  const confirm = async () => {
    if (reason.trim().length < 3) {
      setError(t("detail.complianceCancelReasonRequired"));
      return;
    }
    setError(null);
    try {
      await onConfirm(reason.trim());
      setReason("");
      onClose();
    } catch {
      setError(t("detail.complianceActionUnavailable"));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => { if (!open) onClose(); }} title={t("detail.complianceCancelTitle")} size="medium">
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem", padding: "0.5rem 0" }}>
        <p style={{ margin: 0, color: "var(--color-content-secondary, #475569)" }}>{t("detail.complianceCancelWarning")}</p>
        <label style={{ display: "grid", gap: "0.375rem", color: "#334155", fontSize: "0.875rem", fontWeight: 700 }}>
          {t("detail.complianceCancelReasonLabel")}
          <TextField value={reason} onChange={setReason} aria-label={t("detail.complianceCancelReasonLabel")} isRequired />
        </label>
        {error && <p role="alert" style={{ margin: 0, color: "#b91c1c", fontWeight: 600 }}>{error}</p>}
        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", borderTop: "1px solid #cbd5e1", paddingTop: "0.75rem" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={isCancelling}>{t("correction.cancel")}</Button>
          <Button variant="danger" onPress={confirm} isDisabled={isCancelling} isLoading={isCancelling}>{t("detail.complianceCancelAction")}</Button>
        </div>
      </div>
    </Dialog>
  );
}
