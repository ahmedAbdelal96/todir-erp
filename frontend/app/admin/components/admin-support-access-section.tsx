import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  LoadingState,
  Select,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  TextField
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useApproveSupportAccessMutation,
  useControlPlaneAssignees,
  useRequestSupportAccessMutation,
  useRevokeSupportAccessMutation,
  useTenantSupportAccess,
  useTenantSupportCaseDetail,
  useTenantSupportCases
} from "../hooks/use-control-plane-queries.ts";
import {
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlaneSupportAccessGrant
} from "../services/control-plane-api.ts";
import { AdminMfaStepUpDialog } from "./admin-mfa-step-up-dialog.tsx";

export interface AdminSupportAccessSectionProps {
  readonly tenantId?: string | undefined;
}

function getGrantStatusIntent(
  status: string
): "success" | "warning" | "danger" | "info" | "neutral" {
  switch (status) {
    case "Approved":
    case "Active":
      return "success";
    case "Requested":
    case "Pending":
      return "warning";
    case "Revoked":
    case "Expired":
      return "danger";
    default:
      return "neutral";
  }
}

export function AdminSupportAccessSection({
  tenantId
}: AdminSupportAccessSectionProps): React.JSX.Element | null {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canSupportRead = hasPermission("control_plane.support.read");
  const canOperatorManage = hasPermission("control_plane.operator.manage");
  const canReadAssignees = canSupportRead || canOperatorManage;

  const supportAccessQuery = useTenantSupportAccess(
    operatorId,
    permissionFingerprint,
    tenantId,
    1,
    20,
    Boolean(tenantId && canSupportRead)
  );
  const operatorsQuery = useControlPlaneAssignees(
    operatorId,
    permissionFingerprint,
    canReadAssignees && Boolean(tenantId)
  );

  const requestMutation = useRequestSupportAccessMutation(
    operatorId,
    permissionFingerprint,
    tenantId ?? ""
  );
  const approveMutation = useApproveSupportAccessMutation(
    operatorId,
    permissionFingerprint,
    tenantId ?? ""
  );
  const revokeMutation = useRevokeSupportAccessMutation(
    operatorId,
    permissionFingerprint,
    tenantId ?? ""
  );

  const [requestOpen, setRequestOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [durationHours, setDurationHours] = useState("2");
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionFeedback, setActionFeedback] = useState<string | null>(null);

  const [activeGrantId, setActiveGrantId] = useState<string | null>(null);
  const [selectedCaseId, setSelectedCaseId] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  const casesQuery = useTenantSupportCases(
    operatorId,
    permissionFingerprint,
    tenantId,
    activeGrantId ?? undefined,
    1,
    20,
    Boolean(tenantId && activeGrantId && canSupportRead)
  );

  const caseDetailQuery = useTenantSupportCaseDetail(
    operatorId,
    permissionFingerprint,
    tenantId,
    selectedCaseId ?? undefined,
    activeGrantId ?? undefined,
    Boolean(tenantId && selectedCaseId && activeGrantId && canSupportRead)
  );

  const operatorNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const op of operatorsQuery.data?.items ?? []) {
      map.set(op.identityId, op.name);
    }
    return map;
  }, [operatorsQuery.data]);

  if (!tenantId || !canSupportRead) {
    return null;
  }

  const rawGrants = supportAccessQuery.data?.grants;
  const grants: readonly ControlPlaneSupportAccessGrant[] = Array.isArray(rawGrants)
    ? rawGrants
    : rawGrants && "items" in rawGrants
      ? rawGrants.items
      : [];

  const submitRequest = async (reqReason: string, hours: number) => {
    setActionError(null);
    setActionFeedback(null);
    const expiresAt = new Date(Date.now() + hours * 60 * 60 * 1000).toISOString();
    try {
      await requestMutation.mutateAsync({ reason: reqReason, expiresAt });
      setRequestOpen(false);
      setReason("");
      setActionFeedback(t("controlPlane:supportAccess.requestSuccess"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => submitRequest(reqReason, hours));
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const runApprove = async (grantId: string) => {
    setActionError(null);
    setActionFeedback(null);
    try {
      await approveMutation.mutateAsync(grantId);
      setActionFeedback(t("controlPlane:supportAccess.approveSuccess"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => runApprove(grantId));
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const runRevoke = async (grantId: string) => {
    setActionError(null);
    setActionFeedback(null);
    try {
      await revokeMutation.mutateAsync(grantId);
      if (activeGrantId === grantId) {
        setActiveGrantId(null);
        setSelectedCaseId(null);
      }
      setActionFeedback(t("controlPlane:supportAccess.revokeSuccess"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => runRevoke(grantId));
        return;
      }
      setActionError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const openCasesWithGrant = (grantId: string) => {
    setActionError(null);
    setSelectedCaseId(null);
    setActiveGrantId(grantId);
  };

  const casesErrorCode = casesQuery.isError ? extractControlPlaneErrorCode(casesQuery.error) : undefined;

  return (
    <Surface>
      <div
        data-testid="support-access-section"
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
              {t("controlPlane:supportAccess.title")}
            </h2>
            <p style={{ margin: "0.2rem 0 0", color: "var(--color-content-muted)", fontSize: "0.85rem" }}>
              {t("controlPlane:supportAccess.subtitle")}
            </p>
          </div>
          <Button
            variant="primary"
            size="compact"
            data-testid="open-request-support-access-btn"
            onClick={() => {
              setActionError(null);
              setReason("");
              setDurationHours("2");
              setRequestOpen(true);
            }}
          >
            {t("controlPlane:supportAccess.requestAction")}
          </Button>
        </div>

        {actionFeedback ? (
          <Alert variant="success" title={t("controlPlane:supportAccess.title")}>
            {actionFeedback}
          </Alert>
        ) : null}

        {actionError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {actionError}
          </Alert>
        ) : null}

        {supportAccessQuery.isLoading ? (
          <LoadingState message={t("common:states.loading")} />
        ) : supportAccessQuery.isError ? (
          <ErrorState
            title={t("controlPlane:supportAccess.title")}
            message={t("controlPlane:supportAccess.loadError")}
            onRetry={() => void supportAccessQuery.refetch()}
          />
        ) : grants.length === 0 ? (
          <EmptyState
            title={t("controlPlane:supportAccess.emptyTitle")}
            description={t("controlPlane:supportAccess.emptyDescription")}
          />
        ) : (
          <div style={{ overflowX: "auto" }}>
            <div style={{ minWidth: "560px" }}>
              <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("controlPlane:supportAccess.columns.requester")}</TableHead>
                  <TableHead>{t("controlPlane:supportAccess.columns.reason")}</TableHead>
                  <TableHead>{t("controlPlane:supportAccess.columns.status")}</TableHead>
                  <TableHead>{t("controlPlane:supportAccess.columns.expiresAt")}</TableHead>
                  <TableHead>{t("controlPlane:supportAccess.columns.actions")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {grants.map((grant) => {
                  const requesterLabel =
                    grant.supportActorId === operatorId
                      ? t("controlPlane:brand.operatorLabel")
                      : operatorNameById.get(grant.supportActorId) ??
                        t("controlPlane:supportAccess.otherOperator");
                  const isOwnGrant = grant.supportActorId === operatorId;
                  const isApproved = grant.status === "Approved" || grant.status === "Active";
                  return (
                    <TableRow key={grant.id}>
                      <TableCell>{requesterLabel}</TableCell>
                      <TableCell>{grant.reason}</TableCell>
                      <TableCell>
                        <StatusBadge
                          label={t(`controlPlane:supportAccess.status.${grant.status}`, {
                            defaultValue: grant.status
                          })}
                          intent={getGrantStatusIntent(grant.status)}
                        />
                      </TableCell>
                      <TableCell>
                        <DateTimeDisplay value={grant.expiresAt} />
                      </TableCell>
                      <TableCell>
                        <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                          {canOperatorManage && grant.status === "Requested" && !isOwnGrant ? (
                            <Button
                              variant="primary"
                              size="compact"
                              data-testid={`approve-support-grant-${grant.id}`}
                              disabled={approveMutation.isPending}
                              onClick={() => void runApprove(grant.id)}
                            >
                              {t("controlPlane:supportAccess.approveAction")}
                            </Button>
                          ) : null}
                          {canOperatorManage &&
                          (grant.status === "Requested" || isApproved) ? (
                            <Button
                              variant="danger"
                              size="compact"
                              data-testid={`revoke-support-grant-${grant.id}`}
                              disabled={revokeMutation.isPending}
                              onClick={() => void runRevoke(grant.id)}
                            >
                              {t("controlPlane:supportAccess.revokeAction")}
                            </Button>
                          ) : null}
                          {isApproved && isOwnGrant ? (
                            <Button
                              variant="secondary"
                              size="compact"
                              data-testid={`view-support-cases-${grant.id}`}
                              onClick={() => openCasesWithGrant(grant.id)}
                            >
                              {t("controlPlane:supportAccess.viewCasesAction")}
                            </Button>
                          ) : null}
                        </div>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
            </div>
          </div>
        )}

        {activeGrantId ? (
          <div
            data-testid="support-cases-panel"
            style={{
              marginTop: "0.5rem",
              padding: "0.9rem",
              border: "1px solid var(--color-border-default)",
              borderRadius: "6px",
              display: "flex",
              flexDirection: "column",
              gap: "0.75rem"
            }}
          >
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "0.5rem" }}>
              <h3 style={{ margin: 0, fontSize: "1rem" }}>
                {t("controlPlane:supportAccess.casesTitle")}
              </h3>
              <Button variant="secondary" size="compact" onClick={() => setActiveGrantId(null)}>
                {t("common:actions.close")}
              </Button>
            </div>

            {casesQuery.isLoading ? (
              <LoadingState message={t("common:states.loading")} />
            ) : casesQuery.isError ? (
              casesErrorCode === "auth.mfa_step_up_required" ? (
                <Alert variant="warning" title={t("controlPlane:errors.mfaStepUpRequired")}>
                  <div style={{ display: "flex", gap: "0.5rem", alignItems: "center", flexWrap: "wrap" }}>
                    <span>{t("controlPlane:supportAccess.mfaRequiredForCases")}</span>
                    <Button
                      variant="primary"
                      size="compact"
                      onClick={() =>
                        setMfaPending(() => async () => {
                          await casesQuery.refetch();
                        })
                      }
                    >
                      {t("controlPlane:mfa.verifyAction")}
                    </Button>
                  </div>
                </Alert>
              ) : (
                <ErrorState
                  title={t("controlPlane:supportAccess.casesTitle")}
                  message={t(getControlPlaneErrorMessageKey(casesQuery.error))}
                  onRetry={() => void casesQuery.refetch()}
                />
              )
            ) : (casesQuery.data?.items ?? []).length === 0 ? (
              <EmptyState
                title={t("controlPlane:supportAccess.casesEmptyTitle")}
                description={t("controlPlane:supportAccess.casesEmptyDescription")}
              />
            ) : (
              <div style={{ overflowX: "auto" }}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("controlPlane:supportAccess.caseColumns.number")}</TableHead>
                      <TableHead>{t("controlPlane:supportAccess.caseColumns.subject")}</TableHead>
                      <TableHead>{t("controlPlane:supportAccess.caseColumns.status")}</TableHead>
                      <TableHead>{t("controlPlane:supportAccess.caseColumns.priority")}</TableHead>
                      <TableHead>{t("controlPlane:supportAccess.caseColumns.updatedAt")}</TableHead>
                      <TableHead>{t("controlPlane:supportAccess.columns.actions")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {(casesQuery.data?.items ?? []).map((item) => (
                      <TableRow key={item.id}>
                        <TableCell>
                          <BidiText>{item.number}</BidiText>
                        </TableCell>
                        <TableCell>{item.subject}</TableCell>
                        <TableCell>
                          <StatusBadge label={item.status} intent="info" />
                        </TableCell>
                        <TableCell>{item.priority}</TableCell>
                        <TableCell>
                          <DateTimeDisplay value={item.updatedAt} />
                        </TableCell>
                        <TableCell>
                          <Button
                            variant="secondary"
                            size="compact"
                            onClick={() => setSelectedCaseId(item.id)}
                          >
                            {t("controlPlane:supportAccess.viewCaseDetails")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            )}
          </div>
        ) : null}
      </div>

      <Dialog
        isOpen={requestOpen}
        onOpenChange={setRequestOpen}
        title={t("controlPlane:supportAccess.requestDialogTitle")}
        size="small"
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!reason.trim()) {
              setActionError(t("controlPlane:companyAdmin.reasonRequired"));
              return;
            }
            const hours = Math.min(4, Math.max(1, Number(durationHours) || 2));
            void submitRequest(reason.trim(), hours);
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <p style={{ margin: 0, fontSize: "0.85rem", color: "var(--color-content-muted)" }}>
            {t("controlPlane:supportAccess.requestDialogBody")}
          </p>
          <TextField
            label={t("controlPlane:companyAdmin.reasonLabel")}
            value={reason}
            onChange={setReason}
            required
          />
          <Select
            label={t("controlPlane:supportAccess.durationLabel")}
            value={durationHours}
            onChange={(key) => setDurationHours(String(key ?? "2"))}
            options={[
              { id: "1", label: t("controlPlane:supportAccess.hoursOption", { count: 1 }) },
              { id: "2", label: t("controlPlane:supportAccess.hoursOption", { count: 2 }) },
              { id: "4", label: t("controlPlane:supportAccess.hoursOption", { count: 4 }) }
            ]}
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setRequestOpen(false)}>
              {t("common:actions.cancel")}
            </Button>
            <Button
              type="submit"
              variant="primary"
              disabled={requestMutation.isPending}
              data-testid="submit-support-access-btn"
            >
              {t("controlPlane:supportAccess.requestAction")}
            </Button>
          </div>
        </form>
      </Dialog>

      <Dialog
        isOpen={Boolean(selectedCaseId)}
        onOpenChange={(open) => {
          if (!open) setSelectedCaseId(null);
        }}
        title={t("controlPlane:supportAccess.caseDetailTitle")}
        size="medium"
      >
        {caseDetailQuery.isLoading ? (
          <LoadingState message={t("common:states.loading")} />
        ) : caseDetailQuery.isError ? (
          <ErrorState
            title={t("controlPlane:supportAccess.caseDetailTitle")}
            message={t(getControlPlaneErrorMessageKey(caseDetailQuery.error))}
            onRetry={() => void caseDetailQuery.refetch()}
          />
        ) : caseDetailQuery.data ? (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.9rem" }}>
            <div>
              <strong>
                <BidiText>{caseDetailQuery.data.case.number}</BidiText>
              </strong>{" "}
              — {caseDetailQuery.data.case.subject}
            </div>
            <Alert variant="info" title={t("controlPlane:supportAccess.customerVisibleOnlyTitle")}>
              {t("controlPlane:supportAccess.customerVisibleOnlyBody")}
            </Alert>
            {caseDetailQuery.data.customerVisibleMessages.length === 0 ? (
              <EmptyState
                title={t("controlPlane:supportAccess.messagesEmptyTitle")}
                description={t("controlPlane:supportAccess.messagesEmptyDescription")}
              />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.6rem" }}>
                {caseDetailQuery.data.customerVisibleMessages.map((msg) => (
                  <div
                    key={msg.id}
                    style={{
                      padding: "0.65rem",
                      border: "1px solid var(--color-border-default)",
                      borderRadius: "6px"
                    }}
                  >
                    <div
                      style={{
                        display: "flex",
                        justifyContent: "space-between",
                        fontSize: "0.8rem",
                        color: "var(--color-content-muted)"
                      }}
                    >
                      <span>{msg.authorName || msg.authorType}</span>
                      <DateTimeDisplay value={msg.createdAt} />
                    </div>
                    <p style={{ margin: "0.35rem 0 0", fontSize: "0.9rem" }}>{msg.text}</p>
                  </div>
                ))}
              </div>
            )}
          </div>
        ) : null}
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
