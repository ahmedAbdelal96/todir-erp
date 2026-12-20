import { useMemo, useState, type CSSProperties, type JSX } from "react";
import { Link, useOutletContext, useSearchParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "../../components/primitives/button.tsx";
import { BidiText } from "../../components/primitives/bidi-text.tsx";
import { DateTimeDisplay } from "../../components/fields/date-time-display.tsx";
import type { WorkspaceOutletContext } from "../router/route-contract.ts";
import { purchasingApi } from "../../modules/purchasing/public.ts";
import { supportApi } from "../../modules/support/public.ts";
import type { PurchaseRequisitionWorkItem } from "../../modules/purchasing/types.ts";
import type { SupportWorkItemView } from "../../modules/support/types.ts";

type ViewMode = "mine" | "team";
type SourceFilter = "all" | "purchasing" | "support";
type WorkRow =
  | { readonly source: "purchasing"; readonly item: PurchaseRequisitionWorkItem; readonly href: string; readonly dueAt: null; readonly nextAction: string }
  | { readonly source: "support"; readonly item: SupportWorkItemView; readonly href: string; readonly dueAt: string | null; readonly nextAction: string };

const card: CSSProperties = {
  border: "1px solid var(--color-border-default)",
  borderRadius: "var(--radius-lg)",
  background: "var(--color-surface-card)",
  boxShadow: "var(--shadow-card, 0 1px 2px rgb(16 42 67 / 8%), 0 4px 12px rgb(16 42 67 / 5%))",
  padding: "1rem"
};

export function OperationalWorkPage(): JSX.Element {
  const { t, i18n } = useTranslation(["common", "support"]);
  const [searchParams] = useSearchParams();
  const { tenantId = "", membershipId = "", legalEntityId = "", permissions } = useOutletContext<WorkspaceOutletContext>();
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const canPurchasing = permissions?.hasPermission("purchasing.request.read") ?? false;
  const canSupport = permissions?.hasPermission("support.case.read") ?? false;
  const [mode, setMode] = useState<ViewMode>(() => searchParams.get("mode") === "team" ? "team" : "mine");
  const [source, setSource] = useState<SourceFilter>("all");
  const [actionOnly, setActionOnly] = useState(false);
  const [purchasingPage, setPurchasingPage] = useState<{ before: string; id: string } | null>(null);
  const [supportCursor, setSupportCursor] = useState<string | null>(null);
  const [teamCursor, setTeamCursor] = useState<string | null>(null);
  const [queueId, setQueueId] = useState(() => searchParams.get("queue") ?? "");

  const purchasing = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "purchasing", purchasingPage?.before ?? "first", purchasingPage?.id ?? ""],
    queryFn: () => purchasingApi.listMyWork(legalEntityId, purchasingPage?.before, purchasingPage?.id),
    enabled: Boolean(mode === "mine" && canPurchasing && tenantId && membershipId && legalEntityId),
    staleTime: 15_000
  });
  const supportMine = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-mine", supportCursor ?? "first"],
    queryFn: () => supportApi.listMyWork(legalEntityId, supportCursor),
    enabled: Boolean(mode === "mine" && canSupport && tenantId && membershipId && legalEntityId && (source === "all" || source === "support")),
    staleTime: 15_000
  });
  const queues = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-queues"],
    queryFn: () => supportApi.listMyWorkQueues(legalEntityId),
    enabled: Boolean(mode === "team" && canSupport && tenantId && membershipId && legalEntityId),
    staleTime: 30_000
  });
  const teamWork = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-queue", queueId, teamCursor ?? "first"],
    queryFn: () => supportApi.listQueueWork(queueId, legalEntityId, teamCursor),
    enabled: Boolean(mode === "team" && canSupport && queueId && legalEntityId),
    staleTime: 15_000
  });

  const rows = useMemo<WorkRow[]>(() => {
    const result: WorkRow[] = [];
    if (mode === "team") {
      for (const item of teamWork.data?.items ?? []) result.push({ source: "support", item, href: `/support/cases/${encodeURIComponent(item.caseId)}`, dueAt: item.dueAt ?? null, nextAction: item.nextAction });
    } else {
      if (source !== "support") for (const item of purchasing.data?.items ?? []) result.push({ source: "purchasing", item, href: `/purchasing/my-work?requisition=${encodeURIComponent(item.id)}`, dueAt: null, nextAction: t("workCenter.purchasingApproval") });
      if (source !== "purchasing") for (const item of supportMine.data?.items ?? []) result.push({ source: "support", item, href: `/support/cases/${encodeURIComponent(item.caseId)}`, dueAt: item.dueAt ?? null, nextAction: item.nextAction });
    }
    return result
      .filter((row) => !actionOnly || row.source === "purchasing" || (row.item.status === "New" || row.item.status === "Open"))
      .sort((a, b) => {
        const aDue = a.dueAt ? Date.parse(a.dueAt) : Number.POSITIVE_INFINITY;
        const bDue = b.dueAt ? Date.parse(b.dueAt) : Number.POSITIVE_INFINITY;
        return aDue - bDue || a.source.localeCompare(b.source);
      });
  }, [actionOnly, mode, purchasing.data, source, supportMine.data, t, teamWork.data]);

  const isLoading = mode === "team" ? queues.isLoading || (Boolean(queueId) && teamWork.isLoading) :
    (source !== "support" && canPurchasing && purchasing.isLoading) || (source !== "purchasing" && canSupport && supportMine.isLoading);
  const isError = mode === "team" ? queues.isError || teamWork.isError :
    (source !== "support" && canPurchasing && purchasing.isError) || (source !== "purchasing" && canSupport && supportMine.isError);
  const isUnauthorized = [purchasing.error, supportMine.error, queues.error, teamWork.error].some((error) => typeof error === "object" && error !== null && "status" in error && error.status === 401);

  return (
    <main style={{ padding: "1.25rem", background: "var(--color-surface-page)", minHeight: "100%" }}>
      <div style={{ maxWidth: "76rem", marginInline: "auto", display: "grid", gap: "1rem" }}>
        <header style={{ ...card, borderTop: "4px solid var(--color-brand-primary)" }}>
          <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.55rem" }}>{t("workCenter.title")}</h1>
          <p style={{ margin: ".4rem 0 0", color: "var(--color-content-secondary)" }}>{t("workCenter.subtitle")}</p>
        </header>

        <section aria-label={t("workCenter.actionFilter")} style={{ ...card, display: "flex", gap: ".75rem", flexWrap: "wrap", alignItems: "end" }}>
          <div role="group" aria-label={t("workCenter.mine")} style={{ display: "flex", gap: ".5rem", flexWrap: "wrap" }}>
            <Button size="small" variant={mode === "mine" ? "primary" : "secondary"} aria-pressed={mode === "mine"} onPress={() => setMode("mine")}>{t("workCenter.mine")}</Button>
            {canSupport ? <Button size="small" variant={mode === "team" ? "primary" : "secondary"} aria-pressed={mode === "team"} onPress={() => setMode("team")}>{t("workCenter.team")}</Button> : null}
          </div>
          {mode === "mine" ? <label style={labelStyle}>{t("workCenter.source")}
            <select value={source} onChange={(event) => setSource(event.target.value as SourceFilter)} style={selectStyle}>
              <option value="all">{t("workCenter.allSources")}</option>
              {canPurchasing ? <option value="purchasing">{t("workCenter.purchasing")}</option> : null}
              {canSupport ? <option value="support">{t("workCenter.support")}</option> : null}
            </select>
          </label> : <label style={labelStyle}>{t("workCenter.queue")}
            <select value={queueId} onChange={(event) => { setQueueId(event.target.value); setTeamCursor(null); }} style={selectStyle}>
              <option value="">{t("workCenter.chooseQueue")}</option>
              {(queues.data ?? []).map((queue) => <option key={queue.id} value={queue.id}>{queue.name}</option>)}
            </select>
          </label>}
          <label style={labelStyle}>{t("workCenter.actionFilter")}
            <select value={actionOnly ? "action" : "all"} onChange={(event) => setActionOnly(event.target.value === "action")} style={selectStyle}>
              <option value="all">{t("workCenter.anyAction")}</option><option value="action">{t("workCenter.needsAction")}</option>
            </select>
          </label>
        </section>

        {isLoading ? <section role="status" style={card}>{t("states.loading")}</section> : null}
        {isUnauthorized ? <section role="alert" style={card}>{t("workCenter.unauthorized")}</section> : null}
        {isError && !isUnauthorized ? <section role="alert" style={card}>
          <p>{t("workCenter.loadFailed")}</p>
          <Button variant="secondary" onPress={() => { void purchasing.refetch(); void supportMine.refetch(); void queues.refetch(); void teamWork.refetch(); }}>{t("workCenter.retry")}</Button>
        </section> : null}
        {mode === "team" && !queues.isLoading && queues.data?.length === 0 ? <section style={card}>{t("workCenter.noQueues")}</section> : null}
        {mode === "team" && !queueId && (queues.data?.length ?? 0) > 0 ? <section style={card}>{t("workCenter.chooseQueue")}</section> : null}
        {!isLoading && !isError && rows.length === 0 && !(mode === "team" && !queueId) ? <section style={card}>{t("workCenter.empty")}</section> : null}

        <section aria-label={t("workCenter.title")} style={{ display: "grid", gap: ".75rem" }}>
          {rows.map((row) => {
            const isPurchasing = row.source === "purchasing";
            const status = row.source === "purchasing" ? t("workCenter.pendingApproval") : t(`statuses.${row.item.status}`, { ns: "support", defaultValue: row.item.status === "New" ? t("workCenter.statusNew") : t("workCenter.statusOpen") });
            const priority = row.source === "purchasing" ? null : t(`workCenter.priority${row.item.priority}`, { defaultValue: row.item.priority });
            const dueAt = row.dueAt;
            const overdue = dueAt ? Date.parse(dueAt) < Date.now() : false;
            return <article key={`${row.source}:${row.source === "purchasing" ? row.item.id : row.item.caseId}`} style={{ ...card, display: "grid", gridTemplateColumns: "minmax(0,1fr) auto", gap: ".75rem 1rem", alignItems: "start" }}>
              <div style={{ minWidth: 0 }}>
                <div style={{ display: "flex", alignItems: "center", gap: ".5rem", flexWrap: "wrap" }}>
                  <span style={sourcePill}>{t(row.source === "purchasing" ? "workCenter.purchasing" : "workCenter.support")}</span>
                  {mode === "team" ? <span style={metaPill}>{t("workCenter.sharedQueue")}</span> : null}
                  <span style={statusPill}>{status}</span>
                  {priority ? <span style={metaPill}>{priority}</span> : null}
                  {overdue ? <span style={{ ...statusPill, color: "var(--color-status-danger)" }}>{t("workCenter.overdue")}</span> : null}
                </div>
                <h2 style={{ margin: ".55rem 0 .25rem", fontSize: "1.05rem", color: "var(--color-content-primary)", overflowWrap: "anywhere" }}>
                  {row.source === "purchasing" ? <BidiText>{row.item.summary || t("workCenter.purchasingApproval")}</BidiText> : <><BidiText>{row.item.caseReference}</BidiText> · <BidiText>{row.item.title}</BidiText></>}
                </h2>
                {row.source === "support" && row.item.reason ? <p style={{ margin: ".2rem 0 .35rem", color: "var(--color-content-muted)" }}>{t("workCenter.reason")}: <BidiText>{row.item.reason}</BidiText></p> : null}
                {row.source === "support" && (row.item.assignedAgentName || row.item.queueName) ? <p style={{ margin: ".2rem 0 .35rem", color: "var(--color-content-secondary)" }}>{t("workCenter.responsible")}: <BidiText>{row.item.assignedAgentName ?? row.item.queueName}</BidiText></p> : null}
                <p style={{ margin: 0, color: "var(--color-content-secondary)" }}>{t("workCenter.nextAction")}: {row.source === "purchasing" ? t("workCenter.purchasingApproval") : t(row.item.nextAction === "triage" ? "workCenter.nextActionTriage" : "workCenter.nextActionContinue")}</p>
                <p style={{ margin: ".3rem 0 0", fontSize: ".9rem", color: overdue ? "var(--color-status-danger)" : "var(--color-content-muted)" }}>
                  {t("workCenter.due")}: {dueAt ? <DateTimeDisplay value={dueAt} type="datetime" locale={locale} /> : t("workCenter.noDue")}
                </p>
              </div>
              <Link to={row.href} style={openLink}>{t("workCenter.open")}</Link>
            </article>;
          })}
        </section>
        {mode === "mine" && source !== "support" && purchasing.data?.nextBefore && purchasing.data.nextBeforeId ? <Button variant="secondary" onPress={() => setPurchasingPage({ before: purchasing.data!.nextBefore!, id: purchasing.data!.nextBeforeId! })}>{t("workCenter.nextPage")} · {t("workCenter.purchasing")}</Button> : null}
        {mode === "mine" && source !== "purchasing" && supportMine.data?.nextCursor ? <Button variant="secondary" onPress={() => setSupportCursor(supportMine.data!.nextCursor!)}>{t("workCenter.nextPage")} · {t("workCenter.support")}</Button> : null}
        {mode === "team" && teamWork.data?.nextCursor ? <Button variant="secondary" onPress={() => setTeamCursor(teamWork.data!.nextCursor!)}>{t("workCenter.nextPage")}</Button> : null}
      </div>
    </main>
  );
}

const labelStyle: CSSProperties = { display: "grid", gap: ".3rem", color: "var(--color-content-primary)", fontSize: ".9rem" };
const selectStyle: CSSProperties = { minWidth: "12rem", minHeight: "2.5rem", padding: ".35rem .55rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-sm)", background: "var(--color-surface-card)", color: "var(--color-content-primary)" };
const sourcePill: CSSProperties = { borderRadius: "999px", padding: ".2rem .55rem", background: "var(--color-surface-page)", color: "var(--color-content-primary)", fontSize: ".82rem" };
const statusPill: CSSProperties = { borderRadius: "999px", padding: ".2rem .55rem", background: "var(--color-status-warning-bg, #fff7ed)", color: "var(--color-content-primary)", fontSize: ".82rem" };
const metaPill: CSSProperties = { borderRadius: "999px", padding: ".2rem .55rem", background: "var(--color-surface-page)", color: "var(--color-content-secondary)", fontSize: ".82rem" };
const openLink: CSSProperties = { alignSelf: "center", border: "1px solid var(--color-brand-primary)", borderRadius: "var(--radius-sm)", padding: ".5rem .75rem", color: "var(--color-brand-primary)", fontWeight: 600, textDecoration: "none", whiteSpace: "nowrap" };
