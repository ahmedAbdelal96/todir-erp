import { httpClient } from "./http-client.ts";

export interface PlatformNotificationItem {
  id: string;
  legalEntityId: string;
  ownerModule: string;
  ownerEntityType: string;
  ownerEntityId: string;
  resourceVersion: number;
  policyVersionId: string | null;
  titleKey: string;
  summaryKey: string;
  createdAt: string;
  readAt: string | null;
}

export interface PlatformNotificationPage {
  items: PlatformNotificationItem[];
  nextBefore: string | null;
  nextBeforeId: string | null;
  unreadCount: number;
}

export const notificationInboxApi = {
  list(legalEntityId: string, before?: string | null, beforeId?: string | null, unreadOnly = false): Promise<PlatformNotificationPage> {
    const params = new URLSearchParams({ legalEntityId, pageSize: "25" });
    if (before && beforeId) {
      params.set("before", before);
      params.set("beforeId", beforeId);
    }
    if (unreadOnly) params.set("unreadOnly", "true");
    return httpClient<PlatformNotificationPage>(`/api/v1/notifications?${params.toString()}`, { legalEntityId });
  },
  markRead(id: string, legalEntityId: string): Promise<void> {
    const params = new URLSearchParams({ legalEntityId });
    return httpClient<void>(`/api/v1/notifications/${encodeURIComponent(id)}/read?${params.toString()}`, {
      method: "POST",
      body: JSON.stringify({}),
      legalEntityId
    });
  },
  markReadMany(ids: readonly string[], legalEntityId: string): Promise<void> {
    const params = new URLSearchParams({ legalEntityId });
    return httpClient<void>(`/api/v1/notifications/read?${params.toString()}`, {
      method: "POST",
      body: JSON.stringify({ notificationIds: ids }),
      legalEntityId
    });
  }
};
