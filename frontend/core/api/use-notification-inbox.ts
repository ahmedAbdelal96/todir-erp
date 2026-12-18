import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "./http-client.ts";
import { notificationInboxApi } from "./notification-inbox.ts";

export const notificationKeys = {
  all: ["platform-notifications"] as const,
  list: (tenantId: string, membershipId: string, entityId: string) =>
    [...notificationKeys.all, tenantId, membershipId, entityId] as const
};

export function useNotificationInbox(tenantId: string, membershipId: string, entityId: string) {
  const client = useQueryClient();
  useEffect(() => {
    if (typeof BroadcastChannel === "undefined") return;
    const channel = new BroadcastChannel("platform-notification-inbox");
    channel.onmessage = (event: MessageEvent<{ tenantId?: string; membershipId?: string; entityId?: string }>) => {
      const message = event.data;
      if (message?.tenantId === tenantId && message.membershipId === membershipId && message.entityId === entityId) {
        void client.invalidateQueries({ queryKey: notificationKeys.list(tenantId, membershipId, entityId) });
      }
    };
    return () => channel.close();
  }, [client, tenantId, membershipId, entityId]);
  return useQuery({
    queryKey: notificationKeys.list(tenantId, membershipId, entityId),
    queryFn: () => notificationInboxApi.list(entityId),
    enabled: Boolean(tenantId && membershipId && entityId),
    staleTime: 30_000,
    refetchInterval: (query) => query.state.error instanceof ApiError && query.state.error.status === 401 ? false : 60_000,
    refetchIntervalInBackground: false,
    refetchOnWindowFocus: true
  });
}

export function useMarkNotificationRead(tenantId: string, membershipId: string, entityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => notificationInboxApi.markRead(id, entityId),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: notificationKeys.list(tenantId, membershipId, entityId) });
      if (typeof BroadcastChannel !== "undefined") {
        const channel = new BroadcastChannel("platform-notification-inbox");
        channel.postMessage({ tenantId, membershipId, entityId });
        channel.close();
      }
    }
  });
}

export function useMarkNotificationsRead(tenantId: string, membershipId: string, entityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (ids: readonly string[]) => notificationInboxApi.markReadMany(ids, entityId),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: notificationKeys.list(tenantId, membershipId, entityId) });
      if (typeof BroadcastChannel !== "undefined") {
        const channel = new BroadcastChannel("platform-notification-inbox");
        channel.postMessage({ tenantId, membershipId, entityId });
        channel.close();
      }
    }
  });
}
