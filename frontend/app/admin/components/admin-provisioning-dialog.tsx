import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  Select,
  TextField
} from "../../../components/primitives/index.ts";
import { StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useCreateProvisioningMutation,
  useResetProvisioningCredentialMutation,
  useRetryProvisioningMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  controlPlaneApi,
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlaneCustomerSummary,
  type ControlPlaneProvisioningOperation,
  type ControlPlaneProvisioningRequest
} from "../services/control-plane-api.ts";
import { AdminMfaStepUpDialog } from "./admin-mfa-step-up-dialog.tsx";

function slugifyAscii(input: string): string {
  const cleaned = input
    .toLowerCase()
    .replace(/[^a-z0-9-]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 40);
  return cleaned.length >= 3 ? cleaned : `co-${Date.now().toString().slice(-6)}`;
}

export interface AdminProvisioningDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly customer: ControlPlaneCustomerSummary;
  readonly existingOperationId?: string | undefined;
  readonly onProvisioned: (operation: ControlPlaneProvisioningOperation) => void;
}

export function AdminProvisioningDialog({
  isOpen,
  onClose,
  customer,
  existingOperationId,
  onProvisioned
}: AdminProvisioningDialogProps): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canRetry = hasPermission("control_plane.provisioning.retry");
  const createMutation = useCreateProvisioningMutation(operatorId, permissionFingerprint);
  const retryMutation = useRetryProvisioningMutation(operatorId, permissionFingerprint);
  const resetCredentialMutation = useResetProvisioningCredentialMutation();

  const [form, setForm] = useState<ControlPlaneProvisioningRequest>(() => {
    const slug = slugifyAscii(customer.companyName || customer.contactName);
    const emailPrefix = customer.email?.includes("@")
      ? (customer.email.split("@")[0] ?? "admin").replace(/[^a-zA-Z0-9._-]/g, "") || "admin"
      : "admin";
    return {
      tenantSlug: slug,
      tenantName: customer.companyName || customer.contactName,
      loginDomain: `${slug}.todir.local`,
      legalName: customer.companyName || customer.contactName,
      countryCode: "EG",
      currencyCode: "EGP",
      timeZone: "Africa/Cairo",
      locale: "ar-EG",
      branchCode: "HQ",
      branchName: "Main Branch",
      administratorName: customer.contactName,
      administratorEmailPrefix: emailPrefix
    };
  });

  const idempotencyKeyRef = useRef<string>(`prov-${customer.id.slice(0, 8)}-${Date.now()}`);
  const [operation, setOperation] = useState<ControlPlaneProvisioningOperation | null>(null);
  const [oneTimePassword, setOneTimePassword] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [mfaPendingAction, setMfaPendingAction] = useState<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!isOpen) {
      setOneTimePassword(null);
      setError(null);
      return;
    }
    if (existingOperationId && operation?.id !== existingOperationId) {
      void controlPlaneApi
        .getProvisioning(existingOperationId)
        .then((op) => setOperation(op))
        .catch(() => undefined);
    }
  }, [existingOperationId, isOpen, operation?.id]);

  const executeProvisioning = async () => {
    setError(null);
    try {
      const op = await createMutation.mutateAsync({
        request: {
          ...form,
          customerId: customer.id,
          tenantSlug: form.tenantSlug.trim().toLowerCase(),
          loginDomain: form.loginDomain.trim().toLowerCase(),
          countryCode: form.countryCode.trim().toUpperCase(),
          currencyCode: form.currencyCode.trim().toUpperCase(),
          branchCode: form.branchCode.trim().toUpperCase(),
          administratorEmailPrefix: form.administratorEmailPrefix.trim().toLowerCase()
        },
        idempotencyKey: idempotencyKeyRef.current
      });
      setOperation(op);
      setOneTimePassword(op.temporaryPassword ?? null);
      onProvisioned(op);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPendingAction(() => executeProvisioning);
        return;
      }
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleRetry = async () => {
    if (!operation) return;
    setError(null);
    try {
      const op = await retryMutation.mutateAsync(operation.id);
      setOperation(op);
      setOneTimePassword(op.temporaryPassword ?? null);
      if (op.status === "Ready") {
        onProvisioned(op);
      }
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPendingAction(() => handleRetry);
        return;
      }
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleResetCredential = async () => {
    if (!operation) return;
    setError(null);
    try {
      const result = await resetCredentialMutation.mutateAsync(operation.id);
      setOneTimePassword(result.temporaryPassword);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPendingAction(() => handleResetCredential);
        return;
      }
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const handleRefreshStatus = async () => {
    if (!operation) return;
    try {
      const fresh = await controlPlaneApi.getProvisioning(operation.id);
      setOperation(fresh);
      if (fresh.status === "Ready") {
        onProvisioned(fresh);
      }
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <>
      <Dialog
        isOpen={isOpen}
        onOpenChange={(open) => {
          if (!open) {
            setOneTimePassword(null);
            onClose();
          }
        }}
        title={t("controlPlane:provisioning.title")}
        size="large"
      >
        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
            {t("controlPlane:provisioning.subtitle")}
          </p>

          {error ? (
            <Alert variant="danger" title={t("common:states.error")}>
              {error}
            </Alert>
          ) : null}

          {operation ? (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }} data-testid="provisioning-operation-status">
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "0.5rem" }}>
                <strong>{t("controlPlane:provisioning.statusLabel")}</strong>
                <StatusBadge
                  label={t(`controlPlane:provisioning.statusNames.${operation.status}`, {
                    defaultValue: operation.status
                  })}
                  intent={
                    operation.status === "Ready"
                      ? "success"
                      : operation.status === "FailedRecoverable"
                        ? "danger"
                        : "info"
                  }
                />
              </div>

              {operation.status === "Ready" ? (
                <Alert variant="success" title={t("controlPlane:provisioning.statusNames.Ready")}>
                  {t("controlPlane:provisioning.readyBanner")}
                </Alert>
              ) : null}

              {operation.steps && operation.steps.length > 0 ? (
                <div style={{ display: "flex", flexDirection: "column", gap: "0.4rem" }}>
                  <span style={{ fontWeight: 600, fontSize: "0.8125rem" }}>
                    {t("controlPlane:provisioning.stepsLabel")}
                  </span>
                  {operation.steps.map((step) => (
                    <div
                      key={step.key}
                      style={{
                        display: "flex",
                        justifyContent: "space-between",
                        alignItems: "center",
                        padding: "0.5rem 0.75rem",
                        border: "1px solid var(--color-border-subtle, #e2e8f0)",
                        borderRadius: "var(--radius-md, 0.5rem)",
                        fontSize: "0.8125rem"
                      }}
                    >
                      <span>
                        {t(`controlPlane:provisioning.stepNames.${step.key}`, {
                          defaultValue: step.key
                        })}
                      </span>
                      <StatusBadge
                        label={step.status}
                        intent={step.status === "Completed" ? "success" : "info"}
                      />
                    </div>
                  ))}
                </div>
              ) : null}

              {oneTimePassword ? (
                <Alert variant="warning" title={t("controlPlane:provisioning.oneTimePasswordTitle")}>
                  <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                    <span>{t("controlPlane:provisioning.oneTimePasswordWarning")}</span>
                    <code
                      data-testid="provisioning-one-time-password"
                      style={{
                        padding: "0.4rem 0.6rem",
                        borderRadius: "0.375rem",
                        backgroundColor: "var(--color-surface-card, #ffffff)",
                        border: "1px solid var(--color-border-default, #cbd5e1)",
                        fontFamily: "var(--font-mono)",
                        fontSize: "0.9375rem",
                        userSelect: "all"
                      }}
                    >
                      <BidiText>{oneTimePassword}</BidiText>
                    </code>
                    <div>
                      <Button
                        variant="secondary"
                        size="compact"
                        onClick={() => setOneTimePassword(null)}
                      >
                        {t("controlPlane:provisioning.hidePassword")}
                      </Button>
                    </div>
                  </div>
                </Alert>
              ) : null}

              <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem", flexWrap: "wrap" }}>
                <Button variant="secondary" onClick={() => void handleRefreshStatus()}>
                  {t("common:actions.retry")}
                </Button>
                {operation.status === "FailedRecoverable" && canRetry ? (
                  <Button
                    variant="primary"
                    isLoading={retryMutation.isPending}
                    onClick={() => void handleRetry()}
                  >
                    {t("controlPlane:provisioning.retry")}
                  </Button>
                ) : null}
                {operation.status === "Ready" && canRetry && !oneTimePassword ? (
                  <Button
                    variant="secondary"
                    isLoading={resetCredentialMutation.isPending}
                    onClick={() => void handleResetCredential()}
                  >
                    {t("controlPlane:provisioning.resetCredential")}
                  </Button>
                ) : null}
                <Button
                  variant="primary"
                  onClick={() => {
                    setOneTimePassword(null);
                    onClose();
                  }}
                >
                  {t("common:actions.close")}
                </Button>
              </div>
            </div>
          ) : (
            <form
              onSubmit={(e) => {
                e.preventDefault();
                void executeProvisioning();
              }}
              style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
            >
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.75rem" }}>
                <TextField
                  id="cp-prov-slug"
                  label={t("controlPlane:provisioning.fields.tenantSlug")}
                  value={form.tenantSlug}
                  onChange={(val) => setForm((p) => ({ ...p, tenantSlug: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-name"
                  label={t("controlPlane:provisioning.fields.tenantName")}
                  value={form.tenantName}
                  onChange={(val) => setForm((p) => ({ ...p, tenantName: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-domain"
                  label={t("controlPlane:provisioning.fields.loginDomain")}
                  value={form.loginDomain}
                  onChange={(val) => setForm((p) => ({ ...p, loginDomain: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-legal"
                  label={t("controlPlane:provisioning.fields.legalName")}
                  value={form.legalName}
                  onChange={(val) => setForm((p) => ({ ...p, legalName: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-country"
                  label={t("controlPlane:provisioning.fields.countryCode")}
                  value={form.countryCode}
                  onChange={(val) => setForm((p) => ({ ...p, countryCode: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-currency"
                  label={t("controlPlane:provisioning.fields.currencyCode")}
                  value={form.currencyCode}
                  onChange={(val) => setForm((p) => ({ ...p, currencyCode: val }))}
                  isRequired
                />
                <Select
                  label={t("controlPlane:provisioning.fields.timeZone")}
                  selectedKey={form.timeZone}
                  onSelectionChange={(key) => setForm((p) => ({ ...p, timeZone: String(key) }))}
                  options={[
                    { id: "Africa/Cairo", label: "Africa/Cairo" },
                    { id: "Asia/Riyadh", label: "Asia/Riyadh" },
                    { id: "Asia/Dubai", label: "Asia/Dubai" },
                    { id: "UTC", label: "UTC" }
                  ]}
                />
                <Select
                  label={t("controlPlane:provisioning.fields.locale")}
                  selectedKey={form.locale}
                  onSelectionChange={(key) => setForm((p) => ({ ...p, locale: String(key) }))}
                  options={[
                    { id: "ar-EG", label: "ar-EG" },
                    { id: "ar-SA", label: "ar-SA" },
                    { id: "en-US", label: "en-US" }
                  ]}
                />
                <TextField
                  id="cp-prov-branch-code"
                  label={t("controlPlane:provisioning.fields.branchCode")}
                  value={form.branchCode}
                  onChange={(val) => setForm((p) => ({ ...p, branchCode: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-branch-name"
                  label={t("controlPlane:provisioning.fields.branchName")}
                  value={form.branchName}
                  onChange={(val) => setForm((p) => ({ ...p, branchName: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-admin-name"
                  label={t("controlPlane:provisioning.fields.administratorName")}
                  value={form.administratorName}
                  onChange={(val) => setForm((p) => ({ ...p, administratorName: val }))}
                  isRequired
                />
                <TextField
                  id="cp-prov-admin-prefix"
                  label={t("controlPlane:provisioning.fields.administratorEmailPrefix")}
                  value={form.administratorEmailPrefix}
                  onChange={(val) => setForm((p) => ({ ...p, administratorEmailPrefix: val }))}
                  isRequired
                />
              </div>

              <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
                <Button type="button" variant="secondary" onClick={onClose}>
                  {t("common:actions.cancel")}
                </Button>
                <Button
                  type="submit"
                  variant="primary"
                  isLoading={createMutation.isPending}
                  data-testid="submit-provisioning-btn"
                >
                  {t("controlPlane:provisioning.submit")}
                </Button>
              </div>
            </form>
          )}
        </div>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPendingAction)}
        onClose={() => setMfaPendingAction(null)}
        onVerified={async () => {
          const fn = mfaPendingAction;
          setMfaPendingAction(null);
          if (fn) await fn();
        }}
      />
    </>
  );
}
