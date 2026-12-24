import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  FilterBar,
  LoadingState,
  Pagination,
  SearchField,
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
  useControlPlaneOperatorCandidates,
  useControlPlaneOperatorDirectory,
  useControlPlaneOperatorHistory,
  useCreateOperatorMutation,
  useUpdateOperatorPermissionsMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type CreatedControlPlaneOperator,
  type ControlPlaneOperatorCandidate,
  type ControlPlaneOperatorSummary
} from "../services/control-plane-api.ts";
import { AdminMfaStepUpDialog } from "../components/admin-mfa-step-up-dialog.tsx";

const SELLER_PERMISSION_CATALOG: readonly string[] = [
  "control_plane.dashboard.read",
  "control_plane.inquiry.read",
  "control_plane.customer.read",
  "control_plane.customer.create",
  "control_plane.customer.manage",
  "control_plane.customer.assign",
  "control_plane.plan.read",
  "control_plane.plan.manage",
  "control_plane.plan.publish",
  "control_plane.trial.manage",
  "control_plane.subscription.read",
  "control_plane.subscription.manage",
  "control_plane.collection.read",
  "control_plane.collection.manage",
  "control_plane.collection.correct",
  "control_plane.provisioning.read",
  "control_plane.provisioning.create",
  "control_plane.provisioning.retry",
  "control_plane.support.read",
  "control_plane.access.restrict",
  "control_plane.access.restore",
  "control_plane.operations.read",
  "control_plane.operator.manage"
];

function getOperatorStatusIntent(
  status: string
): "success" | "warning" | "danger" | "neutral" {
  switch (status) {
    case "Active":
      return "success";
    case "Suspended":
      return "warning";
    case "Revoked":
      return "danger";
    default:
      return "neutral";
  }
}

export function AdminOperatorsPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint, refreshSession } = useAdminOutletContext();

  const [searchInput, setSearchInput] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [historyTarget, setHistoryTarget] = useState<string | undefined>(undefined);
  const [historyPage, setHistoryPage] = useState(1);
  const [historyOpen, setHistoryOpen] = useState(false);
  const [linkOpen, setLinkOpen] = useState(false);
  const [candidateSearch, setCandidateSearch] = useState("");
  const [appliedCandidateSearch, setAppliedCandidateSearch] = useState("");
  const [candidatePage, setCandidatePage] = useState(1);
  const [linkCandidate, setLinkCandidate] = useState<ControlPlaneOperatorCandidate | null>(null);
  const [linkPermissions, setLinkPermissions] = useState<readonly string[]>(["control_plane.dashboard.read"]);
  const [linkReason, setLinkReason] = useState("");
  const candidatesQuery = useControlPlaneOperatorCandidates(operatorId, permissionFingerprint, appliedCandidateSearch, candidatePage, linkOpen && !linkCandidate);

  const operatorsQuery = useControlPlaneOperatorDirectory(
    operatorId,
    permissionFingerprint,
    {
      search: appliedSearch || undefined,
      status: statusFilter || undefined,
      page,
      pageSize
    },
    true
  );

  const updateMutation = useUpdateOperatorPermissionsMutation(operatorId, permissionFingerprint);
  const createMutation = useCreateOperatorMutation(operatorId, permissionFingerprint);
  const historyQuery = useControlPlaneOperatorHistory(operatorId, permissionFingerprint, historyTarget, historyPage, historyOpen);

  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [newName, setNewName] = useState("");
  const [newEmailPrefix, setNewEmailPrefix] = useState("");
  const [newPermissions, setNewPermissions] = useState<readonly string[]>(["control_plane.dashboard.read"]);
  const [createdOperator, setCreatedOperator] = useState<CreatedControlPlaneOperator | null>(null);
  const [showTemporaryPassword, setShowTemporaryPassword] = useState(false);

  const [editingOp, setEditingOp] = useState<ControlPlaneOperatorSummary | null>(null);
  const [editStatus, setEditStatus] = useState<"Active" | "Suspended" | "Revoked">("Active");
  const [editPermissions, setEditPermissions] = useState<readonly string[]>([]);
  const [editReason, setEditReason] = useState("");
  const [formError, setFormError] = useState<string | null>(null);
  const [feedbackBanner, setFeedbackBanner] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  const openEditDialog = (op: ControlPlaneOperatorSummary) => {
    setEditingOp(op);
    setEditStatus(
      op.operatorStatus === "Suspended" || op.operatorStatus === "Revoked"
        ? op.operatorStatus
        : "Active"
    );
    setEditPermissions(op.permissionCodes);
    setEditReason("");
    setFormError(null);
  };

  const togglePermission = (code: string, checked: boolean) => {
    if (checked) {
      setEditPermissions((prev) => Array.from(new Set([...prev, code])));
    } else {
      setEditPermissions((prev) => prev.filter((item) => item !== code));
    }
  };

  const submitCreate = async (name: string, emailPrefix: string, permissionCodes: readonly string[]) => {
    setFormError(null);
    try {
      const created = await createMutation.mutateAsync({
        name: name.trim(),
        emailPrefix: emailPrefix.trim(),
        permissionCodes,
        reason: t("controlPlane:operators.createAuditReason")
      });
      setCreatedOperator(created);
      setIsCreateOpen(false);
      setNewName("");
      setNewEmailPrefix("");
      setNewPermissions(["control_plane.dashboard.read"]);
      setShowTemporaryPassword(false);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => submitCreate(name, emailPrefix, permissionCodes));
        return;
      }
      setFormError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const submitLink = async (candidate: ControlPlaneOperatorCandidate, permissionCodes: readonly string[], reason: string) => {
    setFormError(null);
    try {
      await updateMutation.mutateAsync({
        identityId: candidate.identityId,
        request: { expectedVersion: 0, permissionCodes, status: "Active", reason: reason.trim() }
      });
      setLinkOpen(false);
      setLinkCandidate(null);
      setFeedbackBanner(t("controlPlane:operators.updatedNotice"));
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => submitLink(candidate, permissionCodes, reason));
        return;
      }
      setFormError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const retryPendingAssignment = async (created: CreatedControlPlaneOperator) => {
    setFormError(null);
    try {
      const updated = await updateMutation.mutateAsync({
        identityId: created.id,
        request: {
          expectedVersion: 0,
          permissionCodes: created.permissionCodes,
          status: "Active",
          reason: t("controlPlane:operators.createAuditReason")
        }
      });
      setCreatedOperator({ ...created, assignmentPending: false, status: "Active", version: updated.version });
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => retryPendingAssignment(created));
        return;
      }
      setFormError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const submitUpdate = async (
    target: ControlPlaneOperatorSummary,
    status: "Active" | "Suspended" | "Revoked",
    permissionCodes: readonly string[],
    reason: string
  ) => {
    setFormError(null);
    setFeedbackBanner(null);
    try {
      await updateMutation.mutateAsync({
        identityId: target.identityId,
        request: {
          expectedVersion: target.permissionVersion,
          permissionCodes,
          status,
          reason
        }
      });
      setEditingOp(null);
      setFeedbackBanner(t("controlPlane:operators.updatedNotice"));
      if (target.identityId === operatorId) {
        await refreshSession();
      }
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => submitUpdate(target, status, permissionCodes, reason));
        return;
      }
      setFormError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  // A concurrent grant/removal can shrink the last result page. Return to the
  // last available page rather than trapping the user in an empty dialog.
  useEffect(() => {
    if (operatorsQuery.data && !operatorsQuery.isFetching) setPage((p) => Math.min(p, Math.max(1, Math.ceil(operatorsQuery.data!.totalCount / pageSize))));
  }, [operatorsQuery.data, operatorsQuery.isFetching, pageSize]);
  useEffect(() => {
    if (candidatesQuery.data && !candidatesQuery.isFetching) setCandidatePage((p) => Math.min(p, Math.max(1, Math.ceil(candidatesQuery.data!.totalCount / 20))));
  }, [candidatesQuery.data, candidatesQuery.isFetching]);
  useEffect(() => {
    if (historyQuery.data && !historyQuery.isFetching) setHistoryPage((p) => Math.min(p, Math.max(1, Math.ceil(historyQuery.data!.totalCount / 20))));
  }, [historyQuery.data, historyQuery.isFetching]);

  const items = operatorsQuery.data?.items ?? [];
  const totalCount = operatorsQuery.data?.totalCount ?? 0;

  return (
    <div data-testid="admin-operators-page">
      <ListPage
        title={t("controlPlane:operators.title")}
        subtitle={t("controlPlane:operators.subtitle")}
        primaryAction={{ label: t("controlPlane:operators.createAction"), onClick: () => { setFormError(null); setIsCreateOpen(true); } }}
      >
        {feedbackBanner ? (
          <Alert variant="success" title={t("controlPlane:operators.title")}>
            {feedbackBanner}
          </Alert>
        ) : null}

        <div style={{ marginBottom: "1rem", display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
          <Button variant="secondary" onClick={() => { setCandidateSearch(""); setAppliedCandidateSearch(""); setCandidatePage(1); setLinkCandidate(null); setLinkPermissions(["control_plane.dashboard.read"]); setLinkReason(""); setFormError(null); setLinkOpen(true); }}>{t("controlPlane:operators.linkAction")}</Button>
          <Button variant="secondary" onClick={() => { setHistoryTarget(undefined); setHistoryPage(1); setHistoryOpen(true); }}>{t("controlPlane:operators.history.action")}</Button>
        </div>

        <FilterBar
          activeFilterCount={(appliedSearch ? 1 : 0) + (statusFilter ? 1 : 0)}
          onApplyFilters={() => {
            setAppliedSearch(searchInput.trim());
            setPage(1);
          }}
          onResetFilters={() => {
            setSearchInput("");
            setAppliedSearch("");
            setStatusFilter("");
            setPage(1);
          }}
          isPending={operatorsQuery.isFetching}
          searchInput={
            <SearchField
              value={searchInput}
              onChange={(val) => setSearchInput(val)}
              onSearch={(val) => {
                setAppliedSearch(val.trim());
                setPage(1);
              }}
              placeholder={t("controlPlane:operators.searchPlaceholder")}
              ariaLabel={t("controlPlane:operators.searchPlaceholder")}
            />
          }
        >
          <Select
            label={t("controlPlane:operators.columns.operatorStatus")}
            value={statusFilter}
            onChange={(val) => {
              setStatusFilter(String(val ?? ""));
              setPage(1);
            }}
            options={[
              { id: "", label: t("controlPlane:operators.allStatuses") },
              { id: "Active", label: t("controlPlane:operators.status.Active") },
              { id: "Suspended", label: t("controlPlane:operators.status.Suspended") },
              { id: "Revoked", label: t("controlPlane:operators.status.Revoked") }
            ]}
          />
        </FilterBar>

        <Surface>
          {operatorsQuery.isLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : operatorsQuery.isError ? (
            <ErrorState
              title={t("controlPlane:operators.title")}
              message={t("controlPlane:operators.loadError")}
              onRetry={() => void operatorsQuery.refetch()}
            />
          ) : items.length === 0 ? (
            <EmptyState
              title={t("controlPlane:operators.emptyTitle")}
              description={t("controlPlane:operators.emptyDescription")}
            />
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:operators.columns.name")}</TableHead>
                    <TableHead>{t("controlPlane:operators.columns.email")}</TableHead>
                    <TableHead>{t("controlPlane:operators.columns.operatorStatus")}</TableHead>
                    <TableHead>{t("controlPlane:operators.columns.permissionsCount")}</TableHead>
                    <TableHead>{t("controlPlane:operators.columns.actions")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map((op) => (
                    <TableRow key={op.identityId}>
                      <TableCell>
                        <span style={{ fontWeight: 600 }}>{op.name}</span>
                      </TableCell>
                      <TableCell>
                        <BidiText>{op.email}</BidiText>
                      </TableCell>
                      <TableCell>
                        <StatusBadge
                          label={t(`controlPlane:operators.status.${op.operatorStatus}`, {
                            defaultValue: op.operatorStatus
                          })}
                          intent={getOperatorStatusIntent(op.operatorStatus)}
                        />
                      </TableCell>
                      <TableCell>
                        {t("controlPlane:operators.permissionsCountBadge", {
                          count: op.permissionCodes.length
                        })}
                      </TableCell>
                      <TableCell>
                        <Button
                          variant="secondary"
                          size="compact"
                          data-testid={`edit-operator-${op.identityId}`}
                          onClick={() => openEditDialog(op)}
                        >
                          {t("controlPlane:operators.manageAction")}
                        </Button>
                        <Button variant="secondary" size="compact" onClick={() => { setHistoryTarget(op.identityId); setHistoryPage(1); setHistoryOpen(true); }}>{t("controlPlane:operators.history.action")}</Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
              <div style={{ marginTop: "1rem" }}>
                <Pagination
                  page={page}
                  pageSize={pageSize}
                  totalItems={totalCount}
                  onPageChange={setPage}
                  onPageSizeChange={(nextSize) => {
                    setPageSize(nextSize);
                    setPage(1);
                  }}
                />
              </div>
            </div>
          )}
        </Surface>
      </ListPage>

      <Dialog isOpen={linkOpen} onOpenChange={setLinkOpen} title={t("controlPlane:operators.linkTitle")} size="large">
        {!linkCandidate ? (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
            <p>{t("controlPlane:operators.linkDescription")}</p>
            <SearchField value={candidateSearch} onChange={setCandidateSearch} onSearch={(value) => { setAppliedCandidateSearch(value.trim()); setCandidatePage(1); }} isPending={candidatesQuery.isFetching} placeholder={t("controlPlane:operators.searchPlaceholder")} ariaLabel={t("controlPlane:operators.searchPlaceholder")} />
            {candidatesQuery.isLoading ? <LoadingState message={t("common:states.loading")} /> : candidatesQuery.isError ? (
              <ErrorState title={t("controlPlane:operators.linkTitle")} message={t("controlPlane:operators.linkLoadError")} onRetry={() => void candidatesQuery.refetch()} />
            ) : !candidatesQuery.data?.items.length ? <EmptyState title={t("controlPlane:operators.linkEmpty")} /> : (
              <>
                <Table><TableHeader><TableRow><TableHead>{t("controlPlane:operators.columns.name")}</TableHead><TableHead>{t("controlPlane:operators.columns.email")}</TableHead><TableHead>{t("controlPlane:operators.columns.actions")}</TableHead></TableRow></TableHeader>
                  <TableBody>{candidatesQuery.data.items.map((candidate) => <TableRow key={candidate.identityId}><TableCell>{candidate.name}</TableCell><TableCell><BidiText>{candidate.email}</BidiText></TableCell><TableCell><Button variant="secondary" size="compact" onClick={() => { setLinkCandidate(candidate); setFormError(null); }}>{t("controlPlane:operators.linkAction")}</Button></TableCell></TableRow>)}</TableBody>
                </Table>
                <Pagination page={candidatePage} pageSize={20} totalItems={candidatesQuery.data.totalCount} onPageChange={setCandidatePage} />
              </>
            )}
          </div>
        ) : (
          <form onSubmit={(event) => { event.preventDefault(); if (linkPermissions.length && linkReason.trim()) void submitLink(linkCandidate, linkPermissions, linkReason); }} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div><strong>{linkCandidate.name}</strong><br /><BidiText>{linkCandidate.email}</BidiText></div>
            {formError ? <Alert variant="danger" title={t("common:states.error")}>{formError}</Alert> : null}
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(240px, 1fr))", gap: "0.45rem", maxHeight: "260px", overflowY: "auto" }}>
              {SELLER_PERMISSION_CATALOG.map((code) => <label key={code}><input type="checkbox" checked={linkPermissions.includes(code)} onChange={(event) => setLinkPermissions((previous) => event.target.checked ? [...previous, code] : previous.filter((item) => item !== code))} /> {t(`controlPlane:operators.permissionLabels.${code}`, { defaultValue: code })}</label>)}
            </div>
            <TextField label={t("controlPlane:operators.history.reason")} value={linkReason} onChange={setLinkReason} required />
            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
              <Button type="button" variant="secondary" onClick={() => setLinkCandidate(null)}>{t("controlPlane:operators.linkChooseAnother")}</Button>
              <Button type="submit" variant="primary" disabled={!linkReason.trim() || !linkPermissions.length || updateMutation.isPending}>{t("controlPlane:operators.linkAction")}</Button>
            </div>
          </form>
        )}
      </Dialog>

      <Dialog isOpen={historyOpen} onOpenChange={setHistoryOpen} title={t("controlPlane:operators.history.title")} size="large">
        {historyQuery.isLoading ? <LoadingState message={t("common:states.loading")} /> : historyQuery.isError ? (
          <ErrorState title={t("controlPlane:operators.history.title")} message={t("controlPlane:operators.history.loadError")} onRetry={() => void historyQuery.refetch()} />
        ) : !historyQuery.data?.items.length ? <EmptyState title={t("controlPlane:operators.history.empty")} /> : (
          <>
            <div style={{ overflowX: "auto" }}><Table><TableHeader><TableRow>
              <TableHead>{t("controlPlane:operators.history.event")}</TableHead>
              <TableHead>{t("controlPlane:operators.history.actor")}</TableHead>
              <TableHead>{t("controlPlane:operators.history.target")}</TableHead>
              <TableHead>{t("controlPlane:operators.history.time")}</TableHead>
              <TableHead>{t("controlPlane:operators.history.change")}</TableHead>
              <TableHead>{t("controlPlane:operators.history.reason")}</TableHead>
            </TableRow></TableHeader><TableBody>{historyQuery.data.items.map((event) => (
              <TableRow key={event.id}>
                <TableCell>{t(`controlPlane:operators.history.actions.${event.action}`, { defaultValue: event.action })}</TableCell>
                <TableCell>{event.actorName}</TableCell><TableCell>{event.targetName}</TableCell>
                <TableCell><DateTimeDisplay value={event.occurredAt} /></TableCell>
                <TableCell>{event.beforeStatus || event.afterStatus ? `${event.beforeStatus ? t(`controlPlane:operators.status.${event.beforeStatus}`, { defaultValue: event.beforeStatus }) : "—"} → ${event.afterStatus ? t(`controlPlane:operators.status.${event.afterStatus}`, { defaultValue: event.afterStatus }) : "—"}` : "—"}{event.afterPermissions.filter((code) => !event.beforePermissions.includes(code)).map((code) => <div key={`added-${code}`}>{t("controlPlane:operators.history.permissionAdded")}: {t(`controlPlane:operators.permissionLabels.${code}`, { defaultValue: code })}</div>)}{event.beforePermissions.filter((code) => !event.afterPermissions.includes(code)).map((code) => <div key={`removed-${code}`}>{t("controlPlane:operators.history.permissionRemoved")}: {t(`controlPlane:operators.permissionLabels.${code}`, { defaultValue: code })}</div>)}</TableCell>
                <TableCell>{event.reason}</TableCell>
              </TableRow>
            ))}</TableBody></Table></div>
            <Pagination page={historyPage} pageSize={20} totalItems={historyQuery.data.totalCount} onPageChange={setHistoryPage} />
          </>
        )}
      </Dialog>

      <Dialog
        isOpen={isCreateOpen}
        onOpenChange={(open) => { if (!open) setIsCreateOpen(false); }}
        title={t("controlPlane:operators.createDialogTitle")}
        size="large"
      >
        <form
          onSubmit={(event) => {
            event.preventDefault();
            if (!newName.trim() || !newEmailPrefix.trim() || newPermissions.length === 0) {
              setFormError(t("controlPlane:operators.createRequired"));
              return;
            }
            void submitCreate(newName, newEmailPrefix, newPermissions);
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          {formError ? <Alert variant="danger" title={t("common:states.error")}>{formError}</Alert> : null}
          <TextField label={t("controlPlane:operators.newNameLabel")} value={newName} onChange={setNewName} required />
          <TextField label={t("controlPlane:operators.emailPrefixLabel")} value={newEmailPrefix} onChange={setNewEmailPrefix} required />
          <div>
            <div style={{ fontWeight: 600, marginBottom: "0.5rem" }}>{t("controlPlane:operators.permissionsLabel")}</div>
            <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(240px, 1fr))", gap: "0.45rem", maxHeight: "260px", overflowY: "auto", padding: "0.5rem", border: "1px solid var(--color-border-default)", borderRadius: "6px" }}>
              {SELLER_PERMISSION_CATALOG.map((code) => (
                <label key={code} style={{ display: "flex", alignItems: "center", gap: "0.45rem", fontSize: "0.85rem", cursor: "pointer" }}>
                  <input type="checkbox" checked={newPermissions.includes(code)} onChange={(event) => setNewPermissions((current) => event.target.checked ? [...current, code] : current.filter((item) => item !== code))} />
                  <span>{t(`controlPlane:operators.permissionLabels.${code}`, { defaultValue: code })}</span>
                </label>
              ))}
            </div>
          </div>
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setIsCreateOpen(false)}>{t("common:actions.cancel")}</Button>
            <Button type="submit" variant="primary" disabled={createMutation.isPending} data-testid="create-operator-submit">{t("controlPlane:operators.createAction")}</Button>
          </div>
        </form>
      </Dialog>

      <Dialog
        isOpen={Boolean(createdOperator)}
        onOpenChange={(open) => { if (!open) { setCreatedOperator(null); setShowTemporaryPassword(false); } }}
        title={t("controlPlane:operators.createdTitle")}
      >
        {createdOperator ? (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <Alert variant={createdOperator.assignmentPending ? "warning" : "success"} title={t("controlPlane:operators.createdTitle")}>{t(createdOperator.assignmentPending ? "controlPlane:operators.pendingAssignment" : "controlPlane:operators.createdNotice")}</Alert>
            <div><strong>{createdOperator.name}</strong><br /><BidiText>{createdOperator.email}</BidiText></div>
            <div>
              <div style={{ fontWeight: 600, marginBottom: "0.5rem" }}>{t("controlPlane:operators.temporaryPasswordLabel")}</div>
              <code dir="ltr" data-testid="operator-temporary-password" style={{ display: "block", padding: "0.75rem", border: "1px solid var(--color-border-default)", borderRadius: "6px", overflowWrap: "anywhere" }}>{showTemporaryPassword ? createdOperator.temporaryPassword : "••••••••••••"}</code>
              <Button type="button" variant="secondary" size="compact" onClick={() => setShowTemporaryPassword((shown) => !shown)}>{t(showTemporaryPassword ? "controlPlane:operators.hidePassword" : "controlPlane:operators.showPassword")}</Button>
            </div>
            {createdOperator.assignmentPending ? <Button type="button" variant="primary" onClick={() => void retryPendingAssignment(createdOperator)}>{t("controlPlane:operators.retryAssignment")}</Button> : null}
            {formError ? <Alert variant="danger" title={t("common:states.error")}>{formError}</Alert> : null}
            <Button type="button" variant="secondary" onClick={() => { setCreatedOperator(null); setShowTemporaryPassword(false); }}>{t("common:actions.close")}</Button>
          </div>
        ) : null}
      </Dialog>

      <Dialog
        isOpen={Boolean(editingOp)}
        onOpenChange={(open) => {
          if (!open) setEditingOp(null);
        }}
        title={
          editingOp
            ? `${t("controlPlane:operators.editDialogTitle")} — ${editingOp.name}`
            : t("controlPlane:operators.editDialogTitle")
        }
        size="large"
      >
        {editingOp ? (
          <form
            onSubmit={(e) => {
              e.preventDefault();
              if (!editReason.trim()) {
                setFormError(t("controlPlane:companyAdmin.reasonRequired"));
                return;
              }
              void submitUpdate(editingOp, editStatus, editPermissions, editReason.trim());
            }}
            style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
          >
            {formError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {formError}
              </Alert>
            ) : null}

            <Select
              label={t("controlPlane:operators.columns.operatorStatus")}
              value={editStatus}
              onChange={(val) => {
                if (val === "Active" || val === "Suspended" || val === "Revoked") {
                  setEditStatus(val);
                }
              }}
              options={[
                { id: "Active", label: t("controlPlane:operators.status.Active") },
                { id: "Suspended", label: t("controlPlane:operators.status.Suspended") },
                { id: "Revoked", label: t("controlPlane:operators.status.Revoked") }
              ]}
            />

            <TextField
              label={t("controlPlane:companyAdmin.reasonLabel")}
              value={editReason}
              onChange={setEditReason}
              required
            />

            <div>
              <div style={{ fontWeight: 600, marginBottom: "0.5rem", fontSize: "0.9rem" }}>
                {t("controlPlane:operators.permissionsLabel")}
              </div>
              <div
                style={{
                  display: "grid",
                  gridTemplateColumns: "repeat(auto-fit, minmax(240px, 1fr))",
                  gap: "0.45rem",
                  maxHeight: "260px",
                  overflowY: "auto",
                  padding: "0.5rem",
                  border: "1px solid var(--color-border-default)",
                  borderRadius: "6px"
                }}
              >
                {SELLER_PERMISSION_CATALOG.map((code) => {
                  const checked = editPermissions.includes(code);
                  return (
                    <label
                      key={code}
                      style={{
                        display: "flex",
                        alignItems: "center",
                        gap: "0.45rem",
                        fontSize: "0.85rem",
                        cursor: "pointer"
                      }}
                    >
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={(e) => togglePermission(code, e.target.checked)}
                      />
                      <span>
                        {t(`controlPlane:operators.permissionLabels.${code}`, { defaultValue: code })}
                      </span>
                    </label>
                  );
                })}
              </div>
            </div>

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
              <Button type="button" variant="secondary" onClick={() => setEditingOp(null)}>
                {t("common:actions.cancel")}
              </Button>
              <Button
                type="submit"
                variant="primary"
                disabled={updateMutation.isPending}
                data-testid="save-operator-permissions-btn"
              >
                {t("common:actions.save")}
              </Button>
            </div>
          </form>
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
    </div>
  );
}
