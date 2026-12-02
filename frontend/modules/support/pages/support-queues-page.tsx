import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/table.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import {
  useMySupportPresence,
  useSupportQueueWork,
  useSupportQueues
} from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import {
  buildSupportHelp,
  caseStatusIntent,
  mapSupportError,
  priorityIntent,
  translatePriority,
  translateQueueName,
  translateStatus
} from "../utils.ts";

export function SupportQueuesPage(): React.JSX.Element {
  const { t } = useTranslation("support");
  const navigate = useNavigate();
  const { canAssign } = useSupportAccess();

  const queuesQuery = useSupportQueues();
  const presenceQuery = useMySupportPresence();
  const [selectedQueueId, setSelectedQueueId] = useState("");
  const [presenceValue, setPresenceValue] = useState("Available");
  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const queues = queuesQuery.data ?? [];
  useEffect(() => {
    if (queues.length > 0 && !queues.some((q) => q.id === selectedQueueId)) {
      const first = queues[0];
      if (first) setSelectedQueueId(first.id);
    }
  }, [queues, selectedQueueId]);

  useEffect(() => {
    if (presenceQuery.data?.presence) {
      setPresenceValue(presenceQuery.data.presence);
    }
  }, [presenceQuery.data]);

  const workQuery = useSupportQueueWork(selectedQueueId, Boolean(selectedQueueId));

  const handleAssignNext = async () => {
    if (!selectedQueueId) return;
    setPending(true);
    setFeedback(null);
    try {
      const assigned = await supportApi.assignNextFromQueue(selectedQueueId);
      void queuesQuery.refetch();
      void workQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.claimed") });
      navigate(`/support/cases/${assigned.id}`);
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handlePresenceChange = async (nextPresence: string) => {
    setPresenceValue(nextPresence);
    if (!canAssign) return;
    try {
      await supportApi.setMyPresence(nextPresence);
      void presenceQuery.refetch();
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-queues-page">
      <PageHeader
        title={t("tabs.queues")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "queues")}
        primaryAction={
          canAssign && selectedQueueId
            ? {
                label: t("actions.assignNext"),
                onClick: () => void handleAssignNext(),
                isLoading: pending
              }
            : undefined
        }
        secondaryActions={
          <div style={{ minWidth: "180px" }}>
            <Select
              aria-label={t("presence.Available")}
              selectedKey={presenceValue}
              onSelectionChange={(k) => k && void handlePresenceChange(String(k))}
              options={[
                { id: "Available", label: t("presence.Available") },
                { id: "Busy", label: t("presence.Busy") },
                { id: "Away", label: t("presence.Away") },
                { id: "Offline", label: t("presence.Offline") }
              ]}
            />
          </div>
        }
      />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <div style={{ display: "grid", gridTemplateColumns: "minmax(260px, 1fr) minmax(0, 2fr)", gap: "1.25rem", alignItems: "start" }}>
        <Surface title={t("labels.queue")}>
          {queuesQuery.isLoading ? (
            <LoadingState message={t("labels.loading")} />
          ) : queues.length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
              {queues.map((q) => {
                const isSelected = q.id === selectedQueueId;
                return (
                  <div
                    key={q.id}
                    onClick={() => setSelectedQueueId(q.id)}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      padding: "0.75rem",
                      borderRadius: "var(--radius-md, 8px)",
                      border: isSelected ? "2px solid #102a43" : "1px solid #cbd5e1",
                      backgroundColor: isSelected ? "#f0f4f8" : "#ffffff",
                      cursor: "pointer"
                    }}
                  >
                    <span style={{ fontWeight: 700 }}>{translateQueueName(t, q.name)}</span>
                    <StatusBadge intent={q.openWorkCount > 5 ? "warning" : "info"} label={<BidiText>{String(q.openWorkCount)}</BidiText>} size="small" />
                  </div>
                );
              })}
            </div>
          )}
        </Surface>

        <Surface title={t("tabs.inbox")}>
          {workQuery.isLoading ? (
            <LoadingState message={t("labels.loading")} />
          ) : (workQuery.data ?? []).length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <Table aria-label={t("tabs.queues")}>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("labels.caseNumber")}</TableHead>
                  <TableHead>{t("labels.subject")}</TableHead>
                  <TableHead>{t("labels.priority")}</TableHead>
                  <TableHead>{t("labels.status")}</TableHead>
                  <TableHead>{t("actions.openCase")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {(workQuery.data ?? []).map((item) => (
                  <TableRow key={item.id}>
                    <TableCell><BidiText>{item.number}</BidiText></TableCell>
                    <TableCell>{item.subject}</TableCell>
                    <TableCell>
                      <StatusBadge intent={priorityIntent(item.priority)} label={translatePriority(t, item.priority)} size="small" />
                    </TableCell>
                    <TableCell>
                      <StatusBadge intent={caseStatusIntent(item.status)} label={translateStatus(t, item.status)} size="small" />
                    </TableCell>
                    <TableCell>
                      <Button size="small" variant="primary" onPress={() => navigate(`/support/cases/${item.id}`)}>
                        {t("actions.openCase")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </Surface>
      </div>
    </div>
  );
}
