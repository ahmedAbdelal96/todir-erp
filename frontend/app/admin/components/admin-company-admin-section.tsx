import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  ErrorState,
  LoadingState,
  TextField
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useOffboardCustomerMutation,
  useResetProvisioningCredentialMutation,
  useRetryProvisioningMutation,
  useSetTenantAccessRestrictionMutation,
  useTenantAccessRestriction
} from "../hooks/use-control-plane-queries.ts";
import {
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlaneCustomerProvisioningSummary,
  type ControlPlaneCustomerSummary
} from "../services/control-plane-api.ts";
import { AdminMfaStepUpDialog } from "./admin-mfa-step-up-dialog.tsx";

export interface AdminCompanyAdminSectionProps {
  readonly customer: ControlPlaneCustomerSummary;
  readonly provisioning?: ControlPlaneCustomerProvisioningSummary | null | undefined;
  readonly tenantId?: string | undefined;
  readonly hasActiveAgreement: boolean;
  readonly onOpenProvisioning: () => void;
}

function getProvisioningStatusIntent(
  status: string
): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Ready":
      return "success";
    case "Failed":
      return "danger";
    case "Pending":
    case "InProgress":
    case "Provisioning":
      return "warning";
    default:
      return "info";
  }
}

export function AdminCompanyAdminSection({
  customer,
  provisioning,
  tenantId,
  hasActiveAgreement,
  onOpenProvisioning
}: AdminCompanyAdminSectionProps): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canProvisionCreate = hasPermission("control_plane.provisioning.create");
  const canProvisionRetry = hasPermission("control_plane.provisioning.retry");
  const canRestrict = hasPermission("control_plane.access.restrict");
  const canRestore = hasPermission("control_plane.access.restore");

  const effectiveTenantId = provisioning?.tenantId ?? tenantId;

  const restrictionQuery = useTenantAccessRestriction(
    operatorId,
    permissionFingerprint,
    effectiveTenantId,
    Boolean(effectiveTenantId && (canRestrict || canRestore))
  );

  const retryMutation = useRetryProvisioningMutation(operatorId, permissionFingerprint);
  const resetCredentialMutation = useResetProvisioningCredentialMutation();
  const restrictionMutation = useSetTenantAccessRestrictionMutation(
    operatorId,
    permissionFingerprint,
    effectiveTenantId ?? "",
    customer.id
  );
  const offboardMutation = useOffboardCustomerMutation(
    operatorId,
    permissionFingerprint,
    customer.id,
    effectiveTenantId ?? ""
  );

  const [oneTimePassword, setOneTimePassword] = useState<string | null>(null);
  const [actionFeedback, setActionFeedback] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [restrictionDialogMode, setRestrictionDialogMode] = useState<"block" | "restore" | null>(null);
  const [restrictionReason, setRestrictionReason] = useState("");
  const [offboardOpen, setOffboardOpen] = useState(false);
  const [offboardReason, setOffboardReason] = useState("");

  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  const runRetry = async () => {
    if (!provisioning) return;
    setActionError(null);
    setActionFeedback(null);
    try {
      await retryMutation.mutateAsync(provisioning.operationId);
      setActionFeedback(t("controlPlane:companyAdmin.retrySuccess"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => runRetry);
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const runCredentialReset = async () => {
    if (!provisioning) return;
    setActionError(null);
    setActionFeedback(null);
    try {
      const result = await resetCredentialMutation.mutateAsync(provisioning.operationId);
      setOneTimePassword(result.temporaryPassword);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => runCredentialReset);
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const executeRestrictionChange = async (blocked: boolean, reason: string) => {
    if (!effectiveTenantId) return;
    setActionError(null);
    setActionFeedback(null);
    try {
      const result = await restrictionMutation.mutateAsync({
        expectedVersion: restrictionQuery.data?.version ?? 0,
        blocked,
        reason
      });
      setRestrictionDialogMode(null);
      setRestrictionReason("");
      setActionFeedback(
        blocked
          ? t("controlPlane:companyAdmin.blockSuccess", {
              webCount: result.revokedWebSessions,
              mobileCount: result.revokedMobileSessions,
              supportCount: result.revokedSupportGrants
            })
          : t("controlPlane:companyAdmin.restoreSuccess")
      );
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => executeRestrictionChange(blocked, reason));
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const executeOffboard = async (reason: string) => {
    if (!effectiveTenantId) return;
    setActionError(null);
    setActionFeedback(null);
    try {
      await offboardMutation.mutateAsync({
        expectedVersion: customer.version,
        tenantId: effectiveTenantId,
        reason
      });
      setOffboardOpen(false);
      setOffboardReason("");
      setActionFeedback(t("controlPlane:companyAdmin.offboardSuccess"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => executeOffboard(reason));
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const isBlocked = restrictionQuery.data?.status === "Blocked";

  return (
    <Surface>
      <div
        data-testid="company-admin-section"
        style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
      >
        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: "0.75rem"
          }}
        >
          <div>
            <h2 style={{ margin: 0, fontSize: "1.1rem" }}>
              {t("controlPlane:companyAdmin.title")}
            </h2>
            <p style={{ margin: "0.2rem 0 0", color: "var(--color-content-muted)", fontSize: "0.85rem" }}>
              {t("controlPlane:companyAdmin.subtitle")}
            </p>
          </div>
          {!provisioning && !effectiveTenantId && canProvisionCreate ? (
            <Button variant="primary" size="compact" data-testid="open-provision-company-btn" onClick={onOpenProvisioning}>
              {t("controlPlane:customerProfile.commercialActions.provisionCompany")}
            </Button>
          ) : null}
        </div>

        {actionFeedback ? (
          <Alert variant="success" title={t("controlPlane:companyAdmin.title")}>
            {actionFeedback}
          </Alert>
        ) : null}

        {actionError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {actionError}
          </Alert>
        ) : null}

        {oneTimePassword ? (
          <Alert
            variant="warning"
            title={t("controlPlane:provisioning.oneTimePasswordTitle")}
          >
            <div style={{ display: "flex", flexDirection: "column", gap: "0.4rem" }}>
              <span>{t("controlPlane:provisioning.oneTimePasswordWarning")}</span>
              <code
                data-testid="company-admin-one-time-password"
                style={{
                  padding: "0.35rem 0.6rem",
                  background: "var(--color-surface-canvas)",
                  border: "1px solid var(--color-border-strong)",
                  borderRadius: "4px",
                  fontWeight: 700,
                  width: "fit-content"
                }}
              >
                <BidiText>{oneTimePassword}</BidiText>
              </code>
              <div>
                <Button variant="secondary" size="compact" onClick={() => setOneTimePassword(null)}>
                  {t("common:actions.close")}
                </Button>
              </div>
            </div>
          </Alert>
        ) : null}

        {customer.status === "FormerCustomer" && isBlocked ? (
          <Alert variant="warning" title={t("controlPlane:companyAdmin.reactivationNoticeTitle")}>
            {t("controlPlane:companyAdmin.reactivationNoticeBody")}
          </Alert>
        ) : null}

        {!effectiveTenantId ? (
          <Alert variant="info" title={t("controlPlane:companyAdmin.notProvisionedTitle")}>
            {t("controlPlane:companyAdmin.notProvisionedBody")}
          </Alert>
        ) : (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                gap: "0.75rem"
              }}
            >
              <div
                style={{
                  padding: "0.75rem",
                  border: "1px solid var(--color-border-default)",
                  borderRadius: "6px"
                }}
              >
                <div style={{ fontSize: "0.78rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:companyAdmin.companyLabel")}
                </div>
                <div style={{ fontWeight: 600, marginTop: "0.2rem" }}>
                  {customer.companyName || customer.contactName}
                </div>
                {provisioning ? (
                  <div style={{ marginTop: "0.4rem", display: "flex", gap: "0.4rem", alignItems: "center" }}>
                    <StatusBadge
                      label={t(`controlPlane:provisioning.statusNames.${provisioning.status}`, {
                        defaultValue: provisioning.status
                      })}
                      intent={getProvisioningStatusIntent(provisioning.status)}
                    />
                    <span style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                      <DateTimeDisplay value={provisioning.updatedAt} />
                    </span>
                  </div>
                ) : null}
              </div>

              <div
                style={{
                  padding: "0.75rem",
                  border: "1px solid var(--color-border-default)",
                  borderRadius: "6px"
                }}
              >
                <div style={{ fontSize: "0.78rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:companyAdmin.commercialAccessLabel")}
                </div>
                <div style={{ marginTop: "0.25rem", display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                  <StatusBadge
                    label={
                      hasActiveAgreement
                        ? t("controlPlane:companyAdmin.agreementActive")
                        : t("controlPlane:companyAdmin.agreementNone")
                    }
                    intent={hasActiveAgreement ? "success" : "neutral"}
                  />
                  {restrictionQuery.isLoading ? (
                    <LoadingState message={t("common:states.loading")} />
                  ) : restrictionQuery.isError ? (
                    <ErrorState
                      title={t("controlPlane:companyAdmin.restrictionLoadError")}
                      message={t("controlPlane:errors.generic")}
                      onRetry={() => void restrictionQuery.refetch()}
                    />
                  ) : (
                    <StatusBadge
                      label={
                        isBlocked
                          ? t("controlPlane:companyAdmin.accessBlocked")
                          : t("controlPlane:companyAdmin.accessAllowed")
                      }
                      intent={isBlocked ? "danger" : "success"}
                    />
                  )}
                </div>
                {restrictionQuery.data?.reason ? (
                  <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)", marginTop: "0.35rem" }}>
                    {restrictionQuery.data.reason}
                  </div>
                ) : null}
              </div>
            </div>

            <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
              {provisioning && provisioning.status !== "Ready" && canProvisionRetry ? (
                <Button
                  variant="secondary"
                  size="compact"
                  data-testid="company-retry-provisioning-btn"
                  disabled={retryMutation.isPending}
                  onClick={() => void runRetry()}
                >
                  {t("controlPlane:provisioning.retry")}
                </Button>
              ) : null}

              {provisioning && canProvisionRetry ? (
                <Button
                  variant="secondary"
                  size="compact"
                  data-testid="company-reset-credential-btn"
                  disabled={resetCredentialMutation.isPending}
                  onClick={() => void runCredentialReset()}
                >
                  {t("controlPlane:provisioning.resetCredential")}
                </Button>
              ) : null}

              {canRestrict && !isBlocked ? (
                <Button
                  variant="danger"
                  size="compact"
                  data-testid="open-block-tenant-btn"
                  onClick={() => {
                    setActionError(null);
                    setRestrictionReason("");
                    setRestrictionDialogMode("block");
                  }}
                >
                  {t("controlPlane:companyAdmin.blockAccessAction")}
                </Button>
              ) : null}

              {canRestore && isBlocked ? (
                <Button
                  variant="primary"
                  size="compact"
                  data-testid="open-restore-tenant-btn"
                  onClick={() => {
                    setActionError(null);
                    setRestrictionReason("");
                    setRestrictionDialogMode("restore");
                  }}
                >
                  {t("controlPlane:companyAdmin.restoreAccessAction")}
                </Button>
              ) : null}

              {canRestrict && customer.status !== "FormerCustomer" ? (
                <Button
                  variant="danger"
                  size="compact"
                  data-testid="open-offboard-customer-btn"
                  onClick={() => {
                    setActionError(null);
                    setOffboardReason("");
                    setOffboardOpen(true);
                  }}
                >
                  {t("controlPlane:companyAdmin.offboardAction")}
                </Button>
              ) : null}
            </div>
          </div>
        )}
      </div>

      <Dialog
        isOpen={restrictionDialogMode !== null}
        onOpenChange={(open) => {
          if (!open) setRestrictionDialogMode(null);
        }}
        title={
          restrictionDialogMode === "block"
            ? t("controlPlane:companyAdmin.blockDialogTitle")
            : t("controlPlane:companyAdmin.restoreDialogTitle")
        }
        size="small"
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!restrictionReason.trim()) {
              setActionError(t("controlPlane:companyAdmin.reasonRequired"));
              return;
            }
            void executeRestrictionChange(
              restrictionDialogMode === "block",
              restrictionReason.trim()
            );
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <p style={{ margin: 0, fontSize: "0.9rem", color: "var(--color-content-muted)" }}>
            {restrictionDialogMode === "block"
              ? t("controlPlane:companyAdmin.blockDialogBody")
              : t("controlPlane:companyAdmin.restoreDialogBody")}
          </p>
          <TextField
            label={t("controlPlane:companyAdmin.reasonLabel")}
            value={restrictionReason}
            onChange={setRestrictionReason}
            required
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button
              type="button"
              variant="secondary"
              onClick={() => setRestrictionDialogMode(null)}
            >
              {t("common:actions.cancel")}
            </Button>
            <Button
              type="submit"
              variant={restrictionDialogMode === "block" ? "danger" : "primary"}
              disabled={restrictionMutation.isPending}
              data-testid="confirm-restriction-btn"
            >
              {t("common:actions.confirm")}
            </Button>
          </div>
        </form>
      </Dialog>

      <Dialog
        isOpen={offboardOpen}
        onOpenChange={setOffboardOpen}
        title={t("controlPlane:companyAdmin.offboardDialogTitle")}
        size="small"
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!offboardReason.trim()) {
              setActionError(t("controlPlane:companyAdmin.reasonRequired"));
              return;
            }
            void executeOffboard(offboardReason.trim());
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <Alert variant="warning" title={t("controlPlane:companyAdmin.offboardWarningTitle")}>
            {t("controlPlane:companyAdmin.offboardWarningBody")}
          </Alert>
          <TextField
            label={t("controlPlane:companyAdmin.reasonLabel")}
            value={offboardReason}
            onChange={setOffboardReason}
            required
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setOffboardOpen(false)}>
              {t("common:actions.cancel")}
            </Button>
            <Button
              type="submit"
              variant="danger"
              disabled={offboardMutation.isPending}
              data-testid="confirm-offboard-btn"
            >
              {t("controlPlane:companyAdmin.offboardAction")}
            </Button>
          </div>
        </form>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPending)}
        onClose={() => setMfaPending(null)}
        onVerified={() => {
          const action = mfaPending;
          setMfaPending(null);
          if (action) void action();
        }}
      />
    </Surface>
  );
}
