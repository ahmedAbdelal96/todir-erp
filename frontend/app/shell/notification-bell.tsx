import type { JSX } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useNotificationInbox } from "../../core/api/use-notification-inbox.ts";

export function NotificationBell({ tenantId, membershipId, legalEntityId }: {
  readonly tenantId: string;
  readonly membershipId: string;
  readonly legalEntityId: string;
}): JSX.Element {
  const { t } = useTranslation("common");
  const query = useNotificationInbox(tenantId, membershipId, legalEntityId);
  const count = query.data?.unreadCount ?? 0;
  return (
    <Link className="topbar-icon-btn notification-bell" to="/notifications"
      aria-label={query.isError ? `${t("notifications.bellLabel", { count })}. ${t("notifications.refreshFailed")}` : t("notifications.bellLabel", { count })}
      title={query.isError ? t("notifications.refreshFailed") : t("notifications.bellLabel", { count })}>
      <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9" />
        <path d="M10 21h4" />
      </svg>
      {query.isError ? <span aria-hidden="true" style={{ position: "absolute", insetBlockStart: 1, insetInlineEnd: 1, minWidth: 17, height: 17, borderRadius: 999, paddingInline: 3, display: "grid", placeItems: "center", background: "#dc2626", color: "white", fontSize: 10, fontWeight: 700 }}>!</span> : count > 0 ? <span aria-live="polite" style={{ position: "absolute", insetBlockStart: 1, insetInlineEnd: 1, minWidth: 17, height: 17, borderRadius: 999, paddingInline: 3, display: "grid", placeItems: "center", background: "#dc2626", color: "white", fontSize: 10, fontWeight: 700 }}>{count > 99 ? t("notifications.unreadOverflow") : count}</span> : null}
    </Link>
  );
}
