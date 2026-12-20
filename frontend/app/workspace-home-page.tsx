import { Link, useOutletContext } from "react-router-dom";
import { useQueries, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { PageHeader } from "../components/pages/page-header.tsx";
import { BidiText } from "../components/primitives/bidi-text.tsx";
import type { WorkspaceOutletContext } from "./router/route-contract.ts";
import { resolveEffectiveNavigation } from "./router/navigation-registry.ts";
import { WORKSPACE_DESTINATIONS } from "./router/destination-registry.ts";
import { evaluateEffectivePermissionCondition } from "../core/runtime/effective-access.ts";
import { notificationInboxApi } from "../core/api/notification-inbox.ts";
import { notificationKeys } from "../core/api/use-notification-inbox.ts";
import { purchasingApi } from "../modules/purchasing/public.ts";
import { supportApi } from "../modules/support/public.ts";
import { usePurchaseOrderManagementSummary } from "../modules/purchasing/hooks/use-purchasing-queries.ts";
import { useQuotationManagementSummary } from "../modules/sales/hooks/use-sales-queries.ts";

export function WorkspaceHomePage(): React.JSX.Element {
  const { t, i18n } = useTranslation(["workspace", "navigation", "common", "support"]);
  const { effectiveAccess, tenantId = "", membershipId = "", legalEntityId = "", branchId, permissions } = useOutletContext<WorkspaceOutletContext>();
  const modules = resolveEffectiveNavigation(effectiveAccess).filter((item) => item.id !== "home");
  const workDestination = effectiveAccess
    ? WORKSPACE_DESTINATIONS.find((destination) =>
        destination.id === "workspace-my-work" &&
        evaluateEffectivePermissionCondition(destination.permission, effectiveAccess)
      )
    : undefined;
  const canReadPurchasingWork = permissions?.hasAllPermissions("purchasing.request.read", "purchasing.request.approve") ?? false;
  const canReadSupportWork = permissions?.hasPermission("support.case.read") ?? false;
  const canReadNotifications = ["purchasing.request.read", "support.case.read", "expenses.read", "projects.read"].some((permission) => permissions?.hasPermission(permission));
  const canReadPurchasingSummary = permissions?.hasPermission("purchasing.po.read") ?? false;
  const canReadSalesSummary = permissions?.hasPermission("sales.quotation.read") ?? false;
  const today = new Date().toISOString().slice(0, 10);
  const periodStart = `${today.slice(0, 7)}-01`;
  const purchasingSummary = usePurchaseOrderManagementSummary(legalEntityId, branchId, Boolean(tenantId && canReadPurchasingSummary));
  const salesSummary = useQuotationManagementSummary(legalEntityId, periodStart, today, branchId, Boolean(tenantId && canReadSalesSummary));
  const approvals = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "purchasing", "first", ""],
    queryFn: () => purchasingApi.listMyWork(legalEntityId),
    enabled: Boolean(tenantId && membershipId && legalEntityId && canReadPurchasingWork),
    staleTime: 15_000
  });
  const assignedSupport = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-mine", "first"],
    queryFn: () => supportApi.listMyWork(legalEntityId),
    enabled: Boolean(tenantId && membershipId && legalEntityId && canReadSupportWork),
    staleTime: 15_000
  });
  const supportQueues = useQuery({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-queues"],
    queryFn: () => supportApi.listMyWorkQueues(legalEntityId),
    enabled: Boolean(tenantId && membershipId && legalEntityId && canReadSupportWork),
    staleTime: 30_000
  });
  const teamQueueWork = useQueries({ queries: (supportQueues.data ?? []).map((queue) => ({
    queryKey: ["operational-work", tenantId, membershipId, legalEntityId, "support-queue", queue.id, "first"],
    queryFn: () => supportApi.listQueueWork(queue.id, legalEntityId),
    enabled: Boolean(canReadSupportWork),
    staleTime: 15_000
  })) });
  const workSourcesLoaded = (!canReadPurchasingWork || approvals.isSuccess) && (!canReadSupportWork || (assignedSupport.isSuccess && supportQueues.isSuccess && teamQueueWork.every((query) => query.isSuccess)));
  const hasOperationalWork = Boolean(approvals.data?.items.length || assignedSupport.data?.items.length || teamQueueWork.some((query) => query.data?.items.length));
  const visibleSupportIds = new Set((assignedSupport.data?.items ?? []).map((item) => item.caseId));
  const teamQueueItems = (supportQueues.data ?? []).flatMap((queue, index) => (teamQueueWork[index]?.data?.items ?? [])
    .filter((item) => {
      if (visibleSupportIds.has(item.caseId)) return false;
      visibleSupportIds.add(item.caseId);
      return true;
    })
    .map((item) => ({ queue, item })));
  const showNoOperationalWork = (canReadPurchasingWork || canReadSupportWork) && workSourcesLoaded && !hasOperationalWork;
  const inbox = useQuery({
    queryKey: notificationKeys.list(tenantId, membershipId, legalEntityId),
    queryFn: () => notificationInboxApi.list(legalEntityId),
    enabled: Boolean(tenantId && membershipId && legalEntityId && canReadNotifications),
    staleTime: 30_000,
    refetchOnWindowFocus: true
  });

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.5rem" }}>
      <PageHeader title={t("title", { ns: "workspace" })} subtitle={t("description", { ns: "workspace" })} />
      <section aria-labelledby="workspace-work-summary" style={surfaceStyle}>
        <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: ".75rem", flexWrap: "wrap" }}>
          <h2 id="workspace-work-summary" style={sectionTitleStyle}>{t("workSummary", { ns: "workspace" })}</h2>
          {workDestination ? <Link to={workDestination.path} style={actionLinkStyle}>{t("openMyWork", { ns: "workspace" })}</Link> : null}
        </div>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(210px, 1fr))", gap: ".75rem", marginBlockStart: ".75rem" }}>
          {canReadPurchasingWork ? <SummaryCard title={t("approvals", { ns: "workspace" })} value={approvals.isError ? "—" : approvals.isLoading ? "…" : approvals.data?.nextBefore ? "25+" : approvals.data?.items.length ?? 0} href="/purchasing/my-work" detail={approvals.isError ? t("summaryUnavailable", { ns: "workspace" }) : undefined} /> : null}
          {canReadSupportWork ? <SummaryCard title={t("assignedCases", { ns: "workspace" })} value={assignedSupport.isError ? "—" : assignedSupport.isLoading ? "…" : assignedSupport.data?.nextCursor ? "25+" : assignedSupport.data?.items.length ?? 0} href="/my-work" detail={assignedSupport.isError ? t("summaryUnavailable", { ns: "workspace" }) : undefined} /> : null}
          {canReadSupportWork && supportQueues.data && supportQueues.data.length > 0 ? <SummaryCard title={t("teamQueues", { ns: "workspace" })} value={supportQueues.data.length} href={`/my-work?mode=team&queue=${encodeURIComponent(supportQueues.data[0]!.id)}`} /> : null}
          {canReadNotifications ? <SummaryCard title={t("unreadNotifications", { ns: "workspace" })} value={inbox.isError ? "—" : inbox.isLoading ? "…" : inbox.data?.unreadCount ?? 0} href="/notifications" detail={inbox.isError ? t("summaryUnavailable", { ns: "workspace" }) : undefined} /> : null}
        </div>
        {canReadPurchasingWork && approvals.data?.items.slice(0, 3).map((item) => <Link key={item.id} to={`/purchasing/my-work?requisition=${encodeURIComponent(item.id)}`} style={workRowStyle}>
          <span>{item.summary || t("approvals", { ns: "workspace" })}</span><span>{t("pendingApproval", { ns: "workspace" })}</span>
        </Link>)}
        {canReadSupportWork && assignedSupport.data?.items.slice(0, 3).map((item) => <Link key={item.caseId} to={`/support/cases/${encodeURIComponent(item.caseId)}`} style={workRowStyle}>
          <span><BidiText>{item.caseReference}</BidiText> · <BidiText>{item.title}</BidiText></span><span>{t(`statuses.${item.status}`, { ns: "support", defaultValue: t(item.status === "New" ? "statusNew" : "statusOpen", { ns: "workspace" }) })}</span>
        </Link>)}
        {canReadSupportWork && teamQueueItems.slice(0, 4).map(({ queue, item }) => <Link key={`${queue.id}:${item.caseId}`} to={`/support/cases/${encodeURIComponent(item.caseId)}`} style={workRowStyle}>
          <span><strong>{queue.name}</strong> · <BidiText>{item.caseReference}</BidiText> · <BidiText>{item.title}</BidiText> · {t("responsiblePerson", { ns: "workspace" })}: <BidiText>{item.assignedAgentName || t("unassigned", { ns: "workspace" })}</BidiText></span>
          <span>{item.status === "New" ? t("statusNew", { ns: "workspace" }) : t("statusOpen", { ns: "workspace" })} · {t("openCase", { ns: "workspace" })}</span>
        </Link>)}
        {showNoOperationalWork ? <p role="status" style={{ margin: ".75rem 0 0", color: "var(--color-content-muted)" }}>{t("noOperationalWork", { ns: "workspace" })}</p> : null}
      </section>
      {canReadPurchasingSummary || canReadSalesSummary ? <section aria-labelledby="workspace-management-summary" style={surfaceStyle}>
        <h2 id="workspace-management-summary" style={sectionTitleStyle}>{t("managementSummary", { ns: "workspace" })}</h2>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(260px, 1fr))", gap: ".75rem", marginBlockStart: ".75rem" }}>
          {canReadPurchasingSummary ? <ManagementCard
            title={t("purchasingOverview", { ns: "workspace" })}
            href="/purchasing"
            detail={purchasingSummary.isError ? t("summaryUnavailable", { ns: "workspace" }) : purchasingSummary.isLoading ? t("summaryLoading", { ns: "workspace" }) : [
              `${t("purchaseOrders", { ns: "workspace" })}: ${(purchasingSummary.data?.states ?? []).reduce((sum, item) => sum + item.count, 0)}`,
              ...(purchasingSummary.data?.openCommitmentsByCurrency ?? []).map((item) => `${t("openCommitment", { ns: "workspace" })}: ${Number(item.openNetCommitment).toLocaleString(i18n.resolvedLanguage)} ${item.currencyCode}`)
            ].join(" · ")}
          /> : null}
          {canReadSalesSummary ? <ManagementCard
            title={t("salesOverview", { ns: "workspace" })}
            href="/sales"
            detail={salesSummary.isError ? t("summaryUnavailable", { ns: "workspace" }) : salesSummary.isLoading ? t("summaryLoading", { ns: "workspace" }) : [
              `${t("customersInPeriod", { ns: "workspace" })}: ${salesSummary.data?.distinctCustomers ?? 0}`,
              ...(salesSummary.data?.values ?? []).map((item) => `${t(item.state === "Accepted" ? "acceptedValue" : "convertedValue", { ns: "workspace" })}: ${Number(item.grossValue).toLocaleString(i18n.resolvedLanguage)} ${item.currencyCode}`)
            ].join(" · ")}
          /> : null}
        </div>
      </section> : null}
      <section aria-label={t("launchpad", { ns: "workspace" })}>
        <h2 style={{ fontSize: "1.0625rem", fontWeight: 700, margin: "0 0 1rem 0", color: "var(--color-content-primary)" }}>
          {t("launchpad", { ns: "workspace" })}
        </h2>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(260px, 1fr))", gap: "1rem" }}>
          {workDestination ? <Link key={workDestination.id} to={workDestination.path} style={launchpadCardStyle}>
            <strong style={{ color: "var(--color-content-primary)" }}>{t(workDestination.labelKey as never, { ns: "common" })}</strong>
          </Link> : null}
          {canReadNotifications ? <Link to="/notifications" style={launchpadCardStyle}>
            <strong style={{ color: "var(--color-content-primary)" }}>{t("notifications.title", { ns: "common" })}</strong>
          </Link> : null}
          {modules.map((item) => (
            <Link key={item.id} to={item.path} style={launchpadCardStyle}>
              <strong style={{ color: "var(--color-content-primary)" }}>{t(item.navigationKey as never, { ns: "navigation" })}</strong>
            </Link>
          ))}
        </div>
      </section>
    </div>
  );
}

function ManagementCard({ title, detail, href }: { title: string; detail: string; href: string }): React.JSX.Element {
  return <Link to={href} style={{ ...launchpadCardStyle, alignItems: "flex-start", flexDirection: "column", gap: ".4rem" }}>
    <strong style={{ color: "var(--color-content-primary)" }}>{title}</strong>
    <span style={{ color: "var(--color-content-secondary)", fontSize: ".875rem" }}>{detail}</span>
  </Link>;
}

function SummaryCard({ title, value, href, detail }: { title: string; value: string | number; href: string; detail?: string | undefined }): React.JSX.Element {
  return <Link to={href} style={{ ...launchpadCardStyle, alignItems: "flex-start", flexDirection: "column", gap: ".25rem", minHeight: "5rem" }}>
    <span style={{ color: "var(--color-content-secondary)", fontSize: ".875rem" }}>{title}</span>
    <strong style={{ color: "var(--color-content-primary)", fontSize: "1.5rem" }}>{value}</strong>
    {detail ? <span style={{ color: "var(--color-content-muted)", fontSize: ".75rem" }}>{detail}</span> : null}
  </Link>;
}

const surfaceStyle: React.CSSProperties = { background: "var(--color-surface-card)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-lg)", padding: "1rem 1.25rem", boxShadow: "var(--shadow-card)" };
const sectionTitleStyle: React.CSSProperties = { margin: 0, fontSize: "1.0625rem", fontWeight: 700, color: "var(--color-content-primary)" };
const actionLinkStyle: React.CSSProperties = { color: "var(--color-brand-primary)", fontWeight: 600, textDecoration: "none" };
const workRowStyle: React.CSSProperties = { display: "flex", justifyContent: "space-between", alignItems: "center", gap: ".75rem", flexWrap: "wrap", padding: ".65rem .15rem", borderTop: "1px solid var(--color-border-subtle)", color: "var(--color-content-primary)", textDecoration: "none" };

const launchpadCardStyle: React.CSSProperties = {
  backgroundColor: "var(--color-surface-card)",
  border: "1px solid var(--color-border-default)",
  borderRadius: "var(--radius-lg)",
  padding: "1.25rem",
  display: "flex",
  alignItems: "center",
  minHeight: "4rem",
  cursor: "pointer",
  outline: "none",
  boxShadow: "var(--shadow-xs)",
  textDecoration: "none"
};
