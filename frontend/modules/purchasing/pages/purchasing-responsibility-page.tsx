import { useId, useState, type CSSProperties, type JSX } from "react";
import { useOutletContext } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ApiError } from "../../../core/api/http-client.ts";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { DateTimeDisplay } from "../../../components/fields/date-time-display.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { generateKey } from "../../../core/api/http-client.ts";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import type { ApprovalResponsibilityConfiguration } from "../types.ts";
import { useApprovalResponsibility, useApprovalResponsibilityHistory, useLegacyApprovalRecovery, useRecoverLegacyApproval, useRevokeApprovalResponsibility } from "../hooks/use-purchasing-queries.ts";
import { ResponsibilityAssignmentDialog } from "../features/settings/responsibility-assignment-dialog.tsx";

export function PurchasingResponsibilityPage(): JSX.Element {
  const { t, i18n } = useTranslation(["purchasing", "common"]);
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const historyTitleId = useId();
  const { legalEntityId = "" } = useOutletContext<WorkspaceOutletContext>();
  const configuration = useApprovalResponsibility(legalEntityId);
  const [historyPage, setHistoryPage] = useState(1);
  const history = useApprovalResponsibilityHistory(legalEntityId, historyPage);
  const [legacyPage, setLegacyPage] = useState(1);
  const legacyRecovery = useLegacyApprovalRecovery(legalEntityId, legacyPage);
  const recoverLegacy = useRecoverLegacyApproval(legalEntityId);
  const revoke = useRevokeApprovalResponsibility(legalEntityId);
  const [editing, setEditing] = useState(false);
  const [revoking, setRevoking] = useState(false);
  const [reason, setReason] = useState("");
  const [formError, setFormError] = useState("");
  const [recoveryTarget, setRecoveryTarget] = useState<{ id: string; version: number } | null>(null);
  const [recoveryReason, setRecoveryReason] = useState("");
  const [recoveryError, setRecoveryError] = useState("");
  const [recoveryKey, setRecoveryKey] = useState("");

  const current = configuration.data;
  const statusKey = current?.routingStatus === "Configured" ? "configured"
    : current?.routingStatus === "Scheduled" ? "scheduled"
      : current?.routingStatus === "Ambiguous" ? "ambiguous" : "missing";
  const submitRevoke = async () => {
    if (!reason.trim()) { setFormError(t("responsibility.reasonForRevokeRequired")); return; }
    if (!current?.version) { setFormError(t("responsibility.noAssignment")); return; }
    setFormError("");
    try {
      await revoke.mutateAsync({ expectedVersion: current.version, reason: reason.trim() });
      setRevoking(false);
      setReason("");
    } catch (error: unknown) {
      const code = error instanceof ApiError
        ? (error.problemDetails as { code?: string } | undefined)?.code
        : undefined;
      setFormError(code === "platform.approval_responsibility_pending_work"
        ? t("responsibility.pendingWorkMustBeReassigned")
        : t("responsibility.revokeFailed"));
    }
  };

  const submitLegacyRecovery = async () => {
    if (!recoveryTarget || !recoveryReason.trim()) {
      setRecoveryError(t("responsibility.legacyReasonRequired"));
      return;
    }
    setRecoveryError("");
    try {
      await recoverLegacy.mutateAsync({
        id: recoveryTarget.id,
        command: { version: recoveryTarget.version, idempotencyKey: recoveryKey, reason: recoveryReason.trim() }
      });
      setRecoveryTarget(null);
      setRecoveryReason("");
      setRecoveryKey("");
    } catch (error: unknown) {
      const code = error instanceof ApiError
        ? (error.problemDetails as { code?: string } | undefined)?.code
        : undefined;
      setRecoveryError(code === "purchasing.request_stale"
        ? t("responsibility.legacyStale")
        : code?.includes("responsibility")
          ? t("responsibility.legacyResponsibilityRequired")
          : t("responsibility.legacyRecoverFailed"));
    }
  };

  return (
    <div style={pageStyle}>
      <div style={{ maxWidth: "68rem", marginInline: "auto", display: "grid", gap: "1rem" }}>
        <header>
          <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.6rem" }}>{t("responsibility.title")}</h1>
          <p style={{ marginBlock: ".4rem 0", color: "var(--color-content-muted)" }}>{t("responsibility.subtitle")}</p>
        </header>
        {configuration.isLoading ? <section role="status" style={cardStyle}>{t("common:states.loading")}</section> : null}
        {configuration.isError ? <section role="alert" style={cardStyle}>
          <p>{t("responsibility.saveFailed")}</p><Button variant="secondary" onPress={() => void configuration.refetch()}>{t("common:actions.retry")}</Button>
        </section> : null}
        {configuration.isSuccess && current ? <section style={cardStyle}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: "1rem", flexWrap: "wrap" }}>
            <div>
              <span style={statusStyle}>{t(`responsibility.${statusKey}`)}</span>
              <h2 style={{ margin: ".75rem 0 .25rem", fontSize: "1.1rem", color: "var(--color-content-primary)" }}>
                {current.assignmentMode === "Pool" ? t("responsibility.pool") : current.assignmentMode === "Individual" ? t("responsibility.individual") : t(`responsibility.${statusKey}`)}
              </h2>
              {current.effectiveFrom ? <div style={{ marginBlock: ".35rem 0", color: "var(--color-content-muted)" }}>
                <span>{t("responsibility.effectiveFrom")}: <DateTimeDisplay value={current.effectiveFrom} locale={locale} /></span>
                {current.effectiveTo ? <span> · {t("responsibility.effectiveTo")}: <DateTimeDisplay value={current.effectiveTo} locale={locale} /></span> : null}
              </div> : null}
            </div>
            <div style={{ display: "flex", gap: ".6rem", flexWrap: "wrap" }}>
              <Button variant="primary" onPress={() => setEditing(true)}>{current.routingStatus === "Missing" ? t("responsibility.newAssignment") : t("responsibility.editAssignment")}</Button>
              {current.routingStatus === "Configured" ? <Button variant="secondary" onPress={() => { setReason(""); setFormError(""); setRevoking(true); }}>{t("responsibility.revoke")}</Button> : null}
            </div>
          </div>
          <h3 style={{ margin: ".5rem 0 0", fontSize: "1rem" }}>{t("responsibility.assignedPeople")}</h3>
          {current.members.length ? <ul style={{ margin: 0, paddingInlineStart: "1.25rem", display: "grid", gap: ".5rem" }}>
            {current.members.map((member) => <li key={member.membershipId} style={{ display: "flex", justifyContent: "space-between", gap: "1rem", flexWrap: "wrap" }}>
              <span>{member.displayName}</span>
              <span style={{ color: member.eligible ? "#166534" : "#9a3412" }}>{member.eligible ? t("responsibility.eligible") : t("responsibility.cannotApprove")}</span>
            </li>)}
          </ul> : <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("responsibility.noPeople")}</p>}
          <p style={{ margin: 0, padding: ".75rem", borderRadius: ".5rem", background: "#f8fafc", border: "1px solid #cbd5e1" }}>{t("responsibility.separatePermission")}</p>
        </section> : null}
        {configuration.isSuccess && current && current.unroutedPendingCount > 0 ? <section role="alert" style={{ ...cardStyle, borderColor: "#b45309", borderInlineStartWidth: ".35rem" }}>
          <h2 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.1rem" }}>{t("responsibility.recoveryTitle")}</h2>
          <p style={{ margin: 0 }}>{t("responsibility.recoveryDescription", { count: current.unroutedPendingCount })}</p>
          <div><Button variant="primary" onPress={() => setEditing(true)}>{t("responsibility.recoverAction")}</Button></div>
        </section> : null}
        <section style={cardStyle} aria-labelledby="legacy-approval-recovery-title">
          <h2 id="legacy-approval-recovery-title" style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.1rem" }}>{t("responsibility.legacyTitle")}</h2>
          <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("responsibility.legacyDescription")}</p>
          {legacyRecovery.isLoading ? <p role="status">{t("common:states.loading")}</p> : null}
          {legacyRecovery.isError ? <div role="alert"><p>{t("responsibility.legacyLoadFailed")}</p><Button variant="secondary" onPress={() => void legacyRecovery.refetch()}>{t("common:actions.retry")}</Button></div> : null}
          {legacyRecovery.isSuccess && legacyRecovery.data.items.length === 0 ? <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("responsibility.legacyEmpty")}</p> : null}
          {legacyRecovery.data?.items.length ? <ul style={{ margin: 0, padding: 0, listStyle: "none", display: "grid", gap: ".5rem" }}>
            {legacyRecovery.data.items.map((item) => <li key={item.id} style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "1rem", flexWrap: "wrap", border: "1px solid #cbd5e1", borderRadius: ".5rem", padding: ".65rem .75rem" }}>
              <div style={{ display: "flex", gap: "1rem", flexWrap: "wrap", alignItems: "center" }}>
                <span>{t("responsibility.legacyRequestedOn")}: <DateTimeDisplay value={item.requestedDate} locale={locale} /></span>
                <span>{t("responsibility.legacyTotal")}: <MoneyDisplay value={{ amount: String(item.totalAmount), currency: item.currencyCode }} locale={locale} /></span>
                <span>{t("responsibility.legacyLines", { count: item.lineCount })}</span>
              </div>
              <Button variant="secondary" onPress={() => {
                setRecoveryTarget({ id: item.id, version: item.version });
                setRecoveryReason("");
                setRecoveryError("");
                setRecoveryKey(generateKey());
              }}>{t("responsibility.legacyRecoverAction")}</Button>
            </li>)}
          </ul> : null}
          {legacyRecovery.data && legacyPage * legacyRecovery.data.pageSize < legacyRecovery.data.totalCount
            ? <Button variant="secondary" onPress={() => setLegacyPage((page) => page + 1)}>{t("common:pagination.next")}</Button> : null}
        </section>
        <section style={cardStyle} aria-labelledby={historyTitleId}>
          <h2 id={historyTitleId} style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.1rem" }}>{t("responsibility.auditTitle")}</h2>
          {history.isLoading ? <p role="status">{t("common:states.loading")}</p> : null}
          {history.isError ? <div role="alert"><p>{t("responsibility.auditLoadFailed")}</p><Button variant="secondary" onPress={() => void history.refetch()}>{t("common:actions.retry")}</Button></div> : null}
          {history.data?.items.length === 0 ? <p style={{ margin: 0, color: "var(--color-content-muted)" }}>{t("responsibility.auditEmpty")}</p> : null}
          {history.data?.items.length ? <ol style={{ margin: 0, paddingInlineStart: "1.25rem", display: "grid", gap: ".5rem" }}>
            {history.data.items.map((item, index) => <li key={`${item.occurredAt}-${index}`}>
              <strong>{t(`responsibility.auditAction.${item.action}`, { defaultValue: t("responsibility.auditAction.Changed") })}</strong>
              <span> · {item.actorDisplayName}</span>
              <div style={{ color: "var(--color-content-muted)" }}><DateTimeDisplay value={item.occurredAt} type="datetime" locale={locale} /></div>
              {item.reason ? <p style={{ margin: ".25rem 0 0" }}>{item.reason}</p> : null}
            </li>)}
          </ol> : null}
          {history.data && historyPage * history.data.pageSize < history.data.totalCount ? <Button variant="secondary" onPress={() => setHistoryPage((page) => page + 1)}>{t("common:pagination.next")}</Button> : null}
        </section>
      </div>
      {editing && current ? <ResponsibilityAssignmentDialog entityId={legalEntityId} initial={current} onClose={() => setEditing(false)} onSaved={() => setEditing(false)} /> : null}
      {editing && !current ? <ResponsibilityAssignmentDialog entityId={legalEntityId} initial={emptyConfiguration(legalEntityId)} onClose={() => setEditing(false)} onSaved={() => setEditing(false)} /> : null}
      {revoking ? <Dialog isOpen onClose={() => setRevoking(false)} title={t("responsibility.revoke")} description={t("responsibility.confirmRevoke")} size="small">
        <div style={{ display: "grid", gap: ".75rem" }}>
          <label style={{ display: "grid", gap: ".35rem" }}><span>{t("responsibility.revokeReason")}</span><textarea value={reason} onChange={(event) => setReason(event.target.value)} maxLength={500} rows={3} style={textareaStyle} /></label>
          {formError ? <p role="alert" style={{ color: "var(--color-status-danger)", margin: 0 }}>{formError}</p> : null}
          <div style={{ display: "flex", gap: ".6rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" isDisabled={revoke.isPending} onPress={() => setRevoking(false)}>{t("responsibility.cancel")}</Button>
            <Button variant="danger" isLoading={revoke.isPending} onPress={() => void submitRevoke()}>{t("responsibility.revoke")}</Button>
          </div>
        </div>
      </Dialog> : null}
      {recoveryTarget ? <Dialog isOpen onClose={() => { if (!recoverLegacy.isPending) setRecoveryTarget(null); }} title={t("responsibility.legacyDialogTitle")} description={t("responsibility.legacyDialogDescription")} size="small">
        <div style={{ display: "grid", gap: ".75rem" }}>
          <label style={{ display: "grid", gap: ".35rem" }}><span>{t("responsibility.legacyReason")}</span><textarea value={recoveryReason} onChange={(event) => { setRecoveryReason(event.target.value); if (event.target.value.trim()) setRecoveryError(""); }} maxLength={500} rows={3} required aria-invalid={Boolean(recoveryError)} style={textareaStyle} /></label>
          {recoveryError ? <p role="alert" style={{ color: "var(--color-status-danger)", margin: 0 }}>{recoveryError}</p> : null}
          <div style={{ display: "flex", gap: ".6rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" isDisabled={recoverLegacy.isPending} onPress={() => setRecoveryTarget(null)}>{t("responsibility.cancel")}</Button>
            <Button variant="primary" isLoading={recoverLegacy.isPending} onPress={() => void submitLegacyRecovery()}>{t("responsibility.legacyConfirm")}</Button>
          </div>
        </div>
      </Dialog> : null}
    </div>
  );
}

function emptyConfiguration(entityId: string): ApprovalResponsibilityConfiguration {
  return { legalEntityId: entityId, ownerModule: "purchasing", ownerEntityType: "purchase_requisition", routingStatus: "Missing", assignmentMode: null, policyVersionId: null, version: null, effectiveFrom: null, effectiveTo: null, members: [], unroutedPendingCount: 0 };
}

const pageStyle: CSSProperties = { minHeight: "100vh", padding: "1.5rem clamp(1rem, 3vw, 2.5rem)", background: "var(--color-surface-page, #f0f4f8)" };
const cardStyle: CSSProperties = { background: "#fff", border: "1px solid #cbd5e1", borderRadius: ".75rem", padding: ".875rem 1rem", boxShadow: "0 1px 2px rgba(16,42,67,.08), 0 8px 20px rgba(16,42,67,.06)", display: "grid", gap: ".65rem" };
const statusStyle: CSSProperties = { display: "inline-block", borderRadius: 999, padding: ".25rem .65rem", background: "#eff6ff", color: "#1e3a8a", fontSize: ".85rem", fontWeight: 700 };
const textareaStyle: CSSProperties = { width: "100%", boxSizing: "border-box", border: "1px solid #64748b", borderRadius: ".5rem", padding: ".65rem", background: "#fff", color: "var(--color-content-primary)", font: "inherit" };
