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

export interface NotificationChannelPreferences {
  legalEntityId: string;
  emailEnabled: boolean;
  whatsAppEnabled: boolean;
  emailAvailable: boolean;
  whatsAppAvailable: boolean;
}

export interface NotificationDeliveryStatus {
  notificationId: string;
  channel: "Email" | "WhatsApp" | "Sms";
  status: "Pending" | "Sent" | "Delivered" | "Read" | "Failed" | "Unknown";
  updatedAt: string;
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
  deliveryStatuses(legalEntityId: string, notificationIds: readonly string[]): Promise<NotificationDeliveryStatus[]> {
    const params = new URLSearchParams({ legalEntityId });
    for (const id of notificationIds.slice(0, 25)) params.append("notificationIds", id);
    return httpClient<NotificationDeliveryStatus[]>(`/api/v1/notifications/delivery-statuses?${params.toString()}`, { legalEntityId });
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
  },
  getPreferences(legalEntityId: string): Promise<NotificationChannelPreferences> {
    return httpClient<NotificationChannelPreferences>(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(legalEntityId)}`, { legalEntityId });
  },
  savePreferences(preferences: NotificationChannelPreferences): Promise<NotificationChannelPreferences> {
    return httpClient<NotificationChannelPreferences>(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(preferences.legalEntityId)}`, {
      method: "PUT", body: JSON.stringify(preferences), legalEntityId: preferences.legalEntityId
    });
  }
};
