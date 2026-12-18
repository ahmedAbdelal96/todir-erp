import { useEffect, useRef, useState, type CSSProperties, type JSX } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useOutletContext } from "react-router-dom";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { DateTimeDisplay } from "../../../components/fields/date-time-display.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import type { PurchaseRequisitionWorkItem } from "../types.ts";
import { useDecideRequisitionMutation, usePurchasingMyWork, usePurchasingMyWorkItem } from "../hooks/use-purchasing-queries.ts";
import { ApiError } from "../../../core/api/http-client.ts";

export function PurchasingMyWorkPage(): JSX.Element {
  const { t, i18n } = useTranslation(["purchasing", "common"]);
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const { tenantId = "", membershipId = "", legalEntityId = "" } = useOutletContext<WorkspaceOutletContext>();
  const [searchParams, setSearchParams] = useSearchParams();
  const [cursor, setCursor] = useState<{ before: string; id: string } | null>(null);
  const [selected, setSelected] = useState<PurchaseRequisitionWorkItem | null>(null);
  const work = usePurchasingMyWork(tenantId, membershipId, legalEntityId, cursor?.before, cursor?.id);
  const requestedId = searchParams.get("requisition");
  const linkedWork = usePurchasingMyWorkItem(tenantId, membershipId, legalEntityId, requestedId);
  const contextKey = `${tenantId}/${membershipId}/${legalEntityId}`;
  const previousContext = useRef(contextKey);

  useEffect(() => {
    if (linkedWork.data) setSelected(linkedWork.data);
  }, [linkedWork.data]);

  useEffect(() => {
    if (previousContext.current === contextKey) return;
    previousContext.current = contextKey;
    setSelected(null);
    setCursor(null);
    if (requestedId) {
      const next = new URLSearchParams(searchParams);
      next.delete("requisition");
      setSearchParams(next, { replace: true });
    }
  }, [contextKey, requestedId, searchParams, setSearchParams]);

  const dismiss = () => {
    setSelected(null);
    if (requestedId) {
      const next = new URLSearchParams(searchParams);
      next.delete("requisition");
      setSearchParams(next, { replace: true });
    }
  };

  return (
    <div style={pageStyle}>
      <div style={{ maxWidth: "76rem", marginInline: "auto", display: "grid", gap: "1rem" }}>
        <header>
          <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.6rem" }}>{t("myWork.title")}</h1>
          <p style={{ marginBlock: ".4rem 0", color: "var(--color-content-muted)" }}>{t("myWork.subtitle")}</p>
        </header>
        {work.isLoading ? <section role="status" style={cardStyle}>{t("common:states.loading")}</section> : null}
        {work.isError ? <section role="alert" style={cardStyle}>
          <p>{t("myWork.loadFailed")}</p>
          <Button variant="secondary" onPress={() => void work.refetch()}>{t("myWork.retry")}</Button>
        </section> : null}
        {work.isSuccess && work.data.items.length === 0 && !requestedId ? <section style={cardStyle}>{t("myWork.empty")}</section> : null}
        {requestedId && linkedWork.isLoading ? <section role="status" style={cardStyle}>{t("common:states.loading")}</section> : null}
        {requestedId && linkedWork.isError && linkedWork.error instanceof ApiError && linkedWork.error.status === 404 ? <section role="status" style={cardStyle}>{t("myWork.noLongerAvailable")}</section> : null}
        {requestedId && linkedWork.isError && !(linkedWork.error instanceof ApiError && linkedWork.error.status === 404) ? <section role="alert" style={cardStyle}>
          <p>{t("myWork.loadFailed")}</p><button type="button" onClick={() => void linkedWork.refetch()}>{t("myWork.retry")}</button>
        </section> : null}
        {work.data?.items.map((item) => (
          <article key={item.id} style={cardStyle}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: "1rem", flexWrap: "wrap" }}>
              <div>
                <h2 style={{ margin: 0, fontSize: "1.05rem", color: "var(--color-content-primary)" }}>{t("myWork.notificationTitle")}</h2>
                {item.summary ? <p style={{ margin: ".35rem 0 0", color: "var(--color-content-secondary)" }}>{item.summary}</p> : null}
                <div style={{ marginBlockStart: ".5rem", display: "flex", gap: ".5rem", flexWrap: "wrap", color: "var(--color-content-muted)", fontSize: ".9rem" }}>
                  <span>{t("myWork.requestedOn")}: <DateTimeDisplay value={item.requestedDate} locale={locale} /></span>
                  <span aria-hidden="true">·</span>
                  <span>{t("myWork.amount")}: <MoneyDisplay value={{ amount: String(item.totalAmount), currency: item.currencyCode }} locale={locale} /></span>
                </div>
              </div>
              <span style={statusStyle}>{t("myWork.pending")}</span>
            </div>
            <Button variant="primary" onPress={() => setSelected(item)}>{t("myWork.review")}</Button>
          </article>
        ))}
        {work.data?.nextBefore && work.data.nextBeforeId ? <Button variant="secondary" onPress={() => setCursor({ before: work.data!.nextBefore!, id: work.data!.nextBeforeId! })}>{t("common:pagination.next")}</Button> : null}
      </div>
      {selected ? <DecisionDialog item={selected} tenantId={tenantId} membershipId={membershipId} legalEntityId={legalEntityId} onClose={dismiss} /> : null}
    </div>
  );
}

function DecisionDialog({ item, tenantId, membershipId, legalEntityId, onClose }: {
  readonly item: PurchaseRequisitionWorkItem;
  readonly tenantId: string;
  readonly membershipId: string;
  readonly legalEntityId: string;
  readonly onClose: () => void;
}): JSX.Element {
  const { t, i18n } = useTranslation(["purchasing", "common"]);
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const [reason, setReason] = useState<string>();
  const [error, setError] = useState<string>();
  const decision = useDecideRequisitionMutation(tenantId, membershipId, legalEntityId, item.id);
  const submit = async (action: "approve" | "reject") => {
    if (!reason?.trim()) { setError(t("myWork.reasonRequired")); return; }
    setError(undefined);
    try {
      await decision.mutateAsync({ decision: action, version: item.version, reason: reason.trim() });
      onClose();
    } catch {
      setError(decision.error instanceof Error && "status" in decision.error && decision.error.status === 409
        ? t("myWork.stale") : t("myWork.actionFailed"));
    }
  };
  return (
    <Dialog isOpen onClose={onClose} title={t("myWork.dialogTitle")} description={t("myWork.reasonHint")} size="medium">
      <form onSubmit={(event) => event.preventDefault()} style={{ display: "grid", gap: ".9rem" }}>
        <div style={cardInsetStyle}>
          <strong>{t("myWork.notificationTitle")}</strong>
          {item.summary ? <p style={{ margin: 0 }}>{item.summary}</p> : null}
          <div>{t("myWork.requestedOn")}: <DateTimeDisplay value={item.requestedDate} locale={locale} /></div>
          <div>{t("myWork.amount")}: <MoneyDisplay value={{ amount: String(item.totalAmount), currency: item.currencyCode }} locale={locale} /></div>
        </div>
        <label style={{ display: "grid", gap: ".35rem" }}>
          <span>{t("myWork.reason")}</span>
          <textarea required aria-required="true" value={reason ?? ""} onChange={(event) => {
            setReason(event.target.value);
            if (event.target.value.trim()) setError(undefined);
          }} rows={3} maxLength={500} style={textareaStyle} />
        </label>
        {error ? <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)" }}>{error}</p> : null}
        {decision.isError && !error ? <p role="alert">{t("myWork.actionFailed")}</p> : null}
        <div style={{ display: "flex", gap: ".6rem", flexWrap: "wrap", justifyContent: "flex-end" }}>
          <Button variant="secondary" isDisabled={decision.isPending} onPress={onClose}>{t("myWork.close")}</Button>
          <Button variant="secondary" isDisabled={decision.isPending} onPress={() => void submit("reject")}>{t("myWork.reject")}</Button>
          <Button variant="primary" isLoading={decision.isPending} onPress={() => void submit("approve")}>{decision.isPending ? t("common:states.saving") : t("myWork.approve")}</Button>
        </div>
      </form>
    </Dialog>
  );
}

const pageStyle: CSSProperties = { minHeight: "100vh", padding: "1.5rem clamp(1rem, 3vw, 2.5rem)", background: "var(--color-surface-page, #f0f4f8)" };
const cardStyle: CSSProperties = { background: "#fff", border: "1px solid #cbd5e1", borderRadius: ".75rem", padding: "1rem 1.25rem", boxShadow: "0 1px 2px rgba(16,42,67,.08), 0 8px 20px rgba(16,42,67,.06)", display: "grid", gap: ".85rem" };
const cardInsetStyle: CSSProperties = { background: "#f8fafc", border: "1px solid #cbd5e1", borderRadius: ".5rem", padding: ".75rem", display: "grid", gap: ".35rem" };
const statusStyle: CSSProperties = { borderRadius: 999, padding: ".25rem .65rem", background: "#eff6ff", color: "#1e3a8a", fontSize: ".85rem", fontWeight: 700 };
const textareaStyle: CSSProperties = { width: "100%", boxSizing: "border-box", border: "1px solid #64748b", borderRadius: ".5rem", padding: ".65rem", background: "#fff", color: "var(--color-content-primary)", font: "inherit" };
