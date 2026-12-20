import { useState, type CSSProperties, type JSX } from "react";
import { Link, useOutletContext } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import type { WorkspaceOutletContext } from "../router/route-contract.ts";
import { Button } from "../../components/primitives/button.tsx";
import { DateTimeDisplay } from "../../components/fields/date-time-display.tsx";
import { ApiError } from "../../core/api/http-client.ts";
import { notificationInboxApi } from "../../core/api/notification-inbox.ts";
import { notificationKeys, useMarkNotificationRead, useMarkNotificationsRead } from "../../core/api/use-notification-inbox.ts";

export function NotificationCenterPage(): JSX.Element {
  const { t, i18n } = useTranslation(["common", "purchasing", "support", "projects", "expenses"]);
  const translateModuleNotification = (namespace: "projects" | "expenses" | "support", key: string): string => {
    const moduleKey = key.startsWith(`${namespace}.`) ? key.slice(namespace.length + 1) : key;
    return String(t(moduleKey as never, { ns: namespace }));
  };
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const { tenantId = "", membershipId = "", legalEntityId = "", permissions } = useOutletContext<WorkspaceOutletContext>();
  const [cursor, setCursor] = useState<{ before: string; id: string } | null>(null);
  const [unreadOnly, setUnreadOnly] = useState(false);
  const queryClient = useQueryClient();
  const preferencesQuery = useQuery({
    queryKey: ["notification-channel-preferences", tenantId, membershipId, legalEntityId],
    queryFn: () => notificationInboxApi.getPreferences(legalEntityId),
    enabled: Boolean(tenantId && membershipId && legalEntityId),
    staleTime: 30_000
  });
  const savePreferences = useMutation({
    mutationFn: notificationInboxApi.savePreferences,
    onMutate: async (next) => {
      const key = ["notification-channel-preferences", tenantId, membershipId, legalEntityId] as const;
      await queryClient.cancelQueries({ queryKey: key });
      const previous = queryClient.getQueryData<typeof next>(key);
      queryClient.setQueryData(key, next);
      return { key, previous };
    },
    onError: (_error, _next, context) => {
      if (context?.previous) queryClient.setQueryData(context.key, context.previous);
    },
    onSuccess: (saved, _next, context) => queryClient.setQueryData(context?.key ?? ["notification-channel-preferences", tenantId, membershipId, legalEntityId], saved)
  });
  const query = useQuery({
    queryKey: [...notificationKeys.list(tenantId, membershipId, legalEntityId), unreadOnly, cursor?.before ?? "first", cursor?.id ?? ""],
    queryFn: () => notificationInboxApi.list(legalEntityId, cursor?.before, cursor?.id, unreadOnly),
    enabled: Boolean(tenantId && membershipId && legalEntityId),
    staleTime: 30_000,
    refetchInterval: (currentQuery) => currentQuery.state.error instanceof ApiError && currentQuery.state.error.status === 401 ? false : 60_000,
    refetchIntervalInBackground: false,
    refetchOnWindowFocus: true
  });
  const deliveryNotificationIds = (query.data?.items ?? []).map(item => item.id);
  const deliveryQuery = useQuery({
    queryKey: ["notification-delivery-status", tenantId, membershipId, legalEntityId, ...deliveryNotificationIds],
    queryFn: () => notificationInboxApi.deliveryStatuses(legalEntityId, deliveryNotificationIds),
    enabled: Boolean(tenantId && membershipId && legalEntityId && deliveryNotificationIds.length > 0),
    staleTime: 10_000,
    refetchInterval: 60_000,
    refetchIntervalInBackground: false
  });
  const markRead = useMarkNotificationRead(tenantId, membershipId, legalEntityId);
  const markVisibleRead = useMarkNotificationsRead(tenantId, membershipId, legalEntityId);
  const visibleUnreadIds = (query.data?.items ?? []).filter(item => !item.readAt).map(item => item.id);

  return (
    <div style={{ minHeight: "100vh", padding: "1.5rem clamp(1rem, 3vw, 2.5rem)", background: "var(--color-surface-page, #f0f4f8)" }}>
      <div style={{ maxWidth: "68rem", marginInline: "auto", display: "grid", gap: "1rem" }}>
        <header>
          <h1 style={{ margin: 0, color: "var(--color-content-primary)", fontSize: "1.6rem" }}>{t("common:notifications.title")}</h1>
          <p style={{ marginBlock: ".4rem 0", color: "var(--color-content-secondary)" }}>{t("common:notifications.subtitle")}</p>
          {permissions?.hasAnyPermission("purchasing.request.read", "support.case.read") ? <Link to="/my-work" style={{ display: "inline-block", marginBlockStart: ".75rem", color: "var(--color-brand-primary)" }}>{t("common:notifications.myWork")}</Link> : null}
        </header>
        {preferencesQuery.isLoading ? <section role="status" style={cardStyle}>{t("common:states.loading")}</section> : null}
        {preferencesQuery.isError ? <section role="alert" style={cardStyle}>{t("common:notifications.preferencesSaveFailed")}</section> : null}
        {preferencesQuery.data ? <section style={cardStyle} aria-labelledby="notification-preferences-title">
          <h2 id="notification-preferences-title" style={{ margin: "0 0 .75rem", color: "var(--color-content-primary)", fontSize: "1rem" }}>{t("common:notifications.channelPreferencesTitle")}</h2>
          <p style={{ marginBlock: "0 .75rem", color: "var(--color-content-secondary)" }}>{t("common:notifications.channelPreferencesDescription")}</p>
          <div style={{ display: "grid", gap: ".65rem" }}>
            <label style={{ display: "flex", alignItems: "center", gap: ".55rem" }}>
              <input type="checkbox" checked={preferencesQuery.data.emailEnabled} disabled={savePreferences.isPending || !preferencesQuery.data.emailAvailable} onChange={(event) => savePreferences.mutate({ ...preferencesQuery.data!, emailEnabled: event.target.checked })} />
              {t("common:notifications.emailChannel")}
              {!preferencesQuery.data.emailAvailable ? <span style={{ color: "var(--color-content-muted)", fontSize: ".875rem" }}>{t("common:notifications.channelUnavailable")}</span> : null}
            </label>
            <label style={{ display: "flex", alignItems: "center", gap: ".55rem" }}>
              <input type="checkbox" checked={preferencesQuery.data.whatsAppEnabled} disabled={savePreferences.isPending || !preferencesQuery.data.whatsAppAvailable} onChange={(event) => savePreferences.mutate({ ...preferencesQuery.data!, whatsAppEnabled: event.target.checked })} />
              {t("common:notifications.whatsAppChannel")}
              {!preferencesQuery.data.whatsAppAvailable ? <span style={{ color: "var(--color-content-muted)", fontSize: ".875rem" }}>{t("common:notifications.channelUnavailable")}</span> : null}
            </label>
          </div>
          {savePreferences.isPending ? <p role="status" style={{ marginBlock: ".75rem 0" }}>{t("common:states.saving")}</p> : null}
          {savePreferences.isError ? <p role="alert" style={{ marginBlock: ".75rem 0", color: "var(--color-status-danger)" }}>{t("common:notifications.preferencesSaveFailed")}</p> : null}
        </section> : null}
        <label style={{ display: "inline-flex", alignItems: "center", gap: ".5rem", color: "var(--color-content-primary)" }}>
          <input type="checkbox" checked={unreadOnly} onChange={(event) => { setUnreadOnly(event.target.checked); setCursor(null); }} />
          {t("common:notifications.unreadOnly")}
        </label>
        {visibleUnreadIds.length > 1 ? <Button variant="secondary" isLoading={markVisibleRead.isPending} onPress={() => markVisibleRead.mutate(visibleUnreadIds)}>{t("common:notifications.markAllVisibleRead")}</Button> : null}
        {markVisibleRead.isError ? <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)" }}>{t("common:notifications.markAllReadFailed")}</p> : null}
        {query.isLoading ? <section role="status" style={cardStyle}>{t("common:states.loading")}</section> : null}
        {query.isError ? <section role="alert" style={cardStyle}>
          <p>{t("common:notifications.loadFailed")}</p>
          <Button variant="secondary" onPress={() => void query.refetch()}>{t("common:actions.retry")}</Button>
        </section> : null}
        {query.isSuccess && query.data.items.length === 0 && !cursor ? <section style={cardStyle}>
          <p style={{ margin: 0 }}>{unreadOnly ? t("common:notifications.noUnread") : t("common:notifications.empty")}</p>
          {permissions?.hasAnyPermission("purchasing.request.read", "support.case.read") ? <Link to="/my-work" style={{ color: "var(--color-brand-primary)" }}>{t("common:notifications.myWork")}</Link> : null}
        </section> : null}
        {query.data?.items.map((item) => {
          const isPurchasingApproval = item.ownerModule === "purchasing" && item.ownerEntityType === "purchase_requisition";
          const isSupportCase = item.ownerModule === "support" && item.ownerEntityType === "support_case";
          const isProjectException = item.ownerModule === "projects" && item.ownerEntityType === "project" && item.titleKey === "notifications.closeExceptionTitle";
          const isExpense = item.ownerModule === "expenses" && item.ownerEntityType === "expense";
          const canOpen = item.legalEntityId === legalEntityId && ((isPurchasingApproval && (permissions?.hasPermission("purchasing.request.read") ?? false)) || (isSupportCase && (permissions?.hasPermission("support.case.read") ?? false)) || (isProjectException && (permissions?.hasPermission("projects.read") ?? false)) || (isExpense && (permissions?.hasPermission("expenses.read") ?? false)));
          const isActionable = canOpen && isPurchasingApproval && (permissions?.hasAllPermissions("purchasing.request.read", "purchasing.request.approve") ?? false);
          const title = isPurchasingApproval ? t("purchasing:myWork.notificationTitle") : isSupportCase ? translateModuleNotification("support", item.titleKey) : isProjectException ? translateModuleNotification("projects", item.titleKey) : isExpense ? translateModuleNotification("expenses", item.titleKey) : t("common:notifications.title");
          const summary = isPurchasingApproval ? t("purchasing:myWork.notificationSummary") : isSupportCase ? translateModuleNotification("support", item.summaryKey) : isProjectException ? translateModuleNotification("projects", item.summaryKey) : isExpense ? translateModuleNotification("expenses", item.summaryKey) : t("common:notifications.subtitle");
          const destination = isPurchasingApproval ? ["", "purchasing", "my-work"].join("/") + ["?", "requisition", "=", encodeURIComponent(item.ownerEntityId)].join("") : isSupportCase ? ["", "support", "cases", encodeURIComponent(item.ownerEntityId)].join("/") : isProjectException ? ["", "projects", encodeURIComponent(item.ownerEntityId)].join("/") : ["", "expenses"].join("/");
          const openLabel = isProjectException ? t("projects:notifications.openProject") : isExpense ? t("expenses:notifications.openExpenses") : t("common:notifications.openWork");
          const deliveryStatuses = deliveryQuery.data?.filter(status => status.notificationId === item.id) ?? [];
          return (
            <article key={item.id} style={{ ...cardStyle, borderInlineStart: item.readAt ? undefined : "4px solid var(--color-brand-primary)" }}>
              <div style={{ display: "flex", alignItems: "flex-start", justifyContent: "space-between", gap: "1rem", flexWrap: "wrap" }}>
                <div>
                  <h2 style={{ margin: 0, fontSize: "1rem", color: "var(--color-content-primary)" }}>
                    {title}
                  </h2>
                  <p style={{ marginBlock: ".35rem", color: "var(--color-content-secondary)" }}>
                    {summary}
                  </p>
                  <DateTimeDisplay value={item.createdAt} type="datetime" locale={locale} />
                </div>
                <span style={{ color: item.readAt ? "var(--color-content-muted)" : "var(--color-brand-primary)", fontSize: ".875rem" }}>
                  {item.readAt ? t("purchasing:myWork.read") : t("purchasing:myWork.unread")}
                </span>
              </div>
              <div style={{ display: "flex", flexWrap: "wrap", gap: ".75rem", marginBlockStart: ".75rem" }}>
                {canOpen ? <Link to={destination} style={actionStyle}>{openLabel}</Link> : null}
                {isActionable ? <span style={{ color: "var(--color-brand-primary)" }}>{t("common:notifications.actionable")}</span> : <span style={{ color: "var(--color-content-muted)" }}>{t("common:notifications.informational")}</span>}
                {(isPurchasingApproval || isSupportCase || isProjectException || isExpense) && item.legalEntityId !== legalEntityId ? <span style={{ color: "var(--color-content-muted)" }}>{t("common:notifications.differentEntity")}</span> : null}
                {markRead.isError && markRead.variables === item.id ? <span role="alert" style={{ color: "var(--color-status-danger)" }}>{t("common:notifications.markReadFailed")}</span> : null}
                {!item.readAt ? <Button variant="secondary" isDisabled={markRead.isPending} onPress={() => markRead.mutate(item.id)}>{t("common:notifications.markRead")}</Button> : null}
              </div>
              {deliveryQuery.isError ? <p role="status" style={{ marginBlock: ".65rem 0 0", color: "var(--color-content-muted)" }}>{t("common:notifications.deliveryStatusUnavailable")}</p> : deliveryStatuses.length > 0 ? <ul aria-label={t("common:notifications.deliveryStatusLabel")} style={{ display: "flex", flexWrap: "wrap", gap: ".5rem 1rem", marginBlock: ".65rem 0 0", paddingInlineStart: "1.25rem", color: "var(--color-content-secondary)" }}>
                {deliveryStatuses.map(status => <li key={`${status.channel}-${status.updatedAt}`}>{t(`common:notifications.delivery${status.status}` as never, { channel: t(`common:notifications.channel${status.channel}` as never) })}</li>)}
              </ul> : null}
            </article>
          );
        })}
        {query.data?.nextBefore && query.data.nextBeforeId ? <Button variant="secondary" onPress={() => {
          const next = { before: query.data!.nextBefore!, id: query.data!.nextBeforeId! };
          setCursor(next);
        }}>{t("common:pagination.next")}</Button> : null}
      </div>
    </div>
  );
}

const cardStyle: CSSProperties = { background: "#ffffff", border: "1px solid #cbd5e1", borderRadius: ".75rem", padding: "1rem 1.25rem", boxShadow: "0 1px 2px rgba(16,42,67,.08), 0 8px 20px rgba(16,42,67,.06)" };
const actionStyle: CSSProperties = { display: "inline-flex", alignItems: "center", justifyContent: "center", minHeight: "2.5rem", padding: ".45rem .8rem", border: "1px solid #94a3b8", borderRadius: ".5rem", background: "#fff", color: "var(--color-content-primary)", font: "inherit", textDecoration: "none", cursor: "pointer" };
