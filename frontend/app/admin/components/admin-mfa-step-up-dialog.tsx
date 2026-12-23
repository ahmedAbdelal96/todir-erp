import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { verifyMfaStepUp } from "../../../core/api/auth-service.ts";
import { Alert, Button, Dialog, TextField } from "../../../components/primitives/index.ts";
import { extractControlPlaneErrorCode } from "../services/control-plane-api.ts";

export interface AdminMfaStepUpDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly onVerified: () => Promise<void> | void;
}

export function AdminMfaStepUpDialog({
  isOpen,
  onClose,
  onVerified
}: AdminMfaStepUpDialogProps): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const trimmed = code.trim();
    if (!/^\d{6}$/.test(trimmed)) {
      setError(t("controlPlane:mfaDialog.codeInvalid"));
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      await verifyMfaStepUp(trimmed);
      setCode("");
      onClose();
      await onVerified();
    } catch (err) {
      const errCode = extractControlPlaneErrorCode(err);
      setError(
        errCode === "auth.mfa_invalid_code"
          ? t("controlPlane:mfaDialog.codeRejected")
          : t("controlPlane:errors.mfaStepUpRequired")
      );
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => {
        if (!open) {
          setCode("");
          setError(null);
          onClose();
        }
      }}
      title={t("controlPlane:mfaDialog.title")}
      size="small"
    >
      <form onSubmit={(event) => void handleSubmit(event)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
          {t("controlPlane:mfaDialog.description")}
        </p>

        {error ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {error}
          </Alert>
        ) : null}

        <TextField
          id="cp-mfa-step-up-code"
          label={t("controlPlane:mfaDialog.codeLabel")}
          value={code}
          onChange={setCode}
          inputMode="numeric"
          placeholder="123456"
          isRequired
        />

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
          <Button
            type="button"
            variant="secondary"
            onClick={() => {
              setCode("");
              setError(null);
              onClose();
            }}
          >
            {t("common:actions.cancel")}
          </Button>
          <Button type="submit" variant="primary" isLoading={submitting} data-testid="submit-mfa-step-up-btn">
            {t("controlPlane:mfaDialog.submit")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
