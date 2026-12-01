import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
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
import { useSlaAtRisk, useSupportEscalations } from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import { buildSupportHelp, formatShortDateTime, mapSupportError } from "../utils.ts";

export function SupportSlaPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();
  const { canMonitorSla, canOverrideSla, canEdit } = useSupportAccess();

  const atRiskQuery = useSlaAtRisk();
  const escalationsQuery = useSupportEscalations();

  const [overrideCaseId, setOverrideCaseId] = useState<string | null>(null);
  const [resolutionDueAt, setResolutionDueAt] = useState("");
  const [overrideReason, setOverrideReason] = useState("");
  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const handleRunMonitor = async () => {
    setPending(true);
    setFeedback(null);
    try {
      const res = await supportApi.monitorSla();
      void atRiskQuery.refetch();
      setFeedback({
        tone: "success",
        text: `${t("actions.monitorSla")}: ${res.firstResponseBreaches} / ${res.resolutionBreaches}`
      });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleOverrideSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!overrideCaseId || !overrideReason.trim() || !resolutionDueAt) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.overrideCaseSla(overrideCaseId, {
        resolutionDueAt: new Date(resolutionDueAt).toISOString(),
        reason: overrideReason.trim()
      });
      setOverrideCaseId(null);
      setOverrideReason("");
      setResolutionDueAt("");
      void atRiskQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.slaOverridden") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-sla-page">
      <PageHeader
        title={t("tabs.sla")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "sla")}
        primaryAction={
          canMonitorSla
            ? {
                label: t("actions.monitorSla"),
                onClick: () => void handleRunMonitor(),
                isLoading: pending
              }
            : undefined
        }
      />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <Surface title={t("overview.atRiskCases")}>
        {atRiskQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : (atRiskQuery.data ?? []).length === 0 ? (
          <EmptyState title={t("labels.noData")} />
        ) : (
          <Table aria-label={t("overview.atRiskCases")}>
            <TableHeader>
              <TableRow>
                <TableHead>{t("labels.caseNumber")}</TableHead>
                <TableHead>{t("labels.slaFirstResponse")}</TableHead>
                <TableHead>{t("labels.slaResolution")}</TableHead>
                <TableHead>{t("labels.status")}</TableHead>
                <TableHead>{t("actions.openCase")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
                {(atRiskQuery.data ?? []).map((item) => (
                <TableRow key={item.slaId}>
                  <TableCell>
                    <div>
                      <strong><BidiText>{item.caseNumber ?? item.caseId.slice(0, 8)}</BidiText></strong>
                      {item.subject && <div style={{ fontSize: "0.75rem", color: "#64748b" }}>{item.subject}</div>}
                    </div>
                  </TableCell>
                  <TableCell><BidiText>{formatShortDateTime(item.firstResponseDueAt, i18n.language)}</BidiText></TableCell>
                  <TableCell><BidiText>{formatShortDateTime(item.resolutionDueAt, i18n.language)}</BidiText></TableCell>
                  <TableCell>
                    <StatusBadge
                      size="small"
                      intent={item.firstResponseBreached || item.resolutionBreached ? "danger" : "warning"}
                      label={
                        item.firstResponseBreached || item.resolutionBreached
                          ? t("labels.slaBreached")
                          : t("labels.slaOnTrack")
                      }
                    />
                  </TableCell>
                  <TableCell>
                    <div style={{ display: "flex", gap: "0.4rem" }}>
                      <Button size="small" variant="primary" onPress={() => navigate(`/support/cases/${item.caseId}`)}>
                        {t("actions.openCase")}
                      </Button>
                      {canOverrideSla && (
                        <Button
                          size="small"
                          variant="secondary"
                          onPress={() => {
                            setOverrideCaseId(item.caseId);
                            setResolutionDueAt(item.resolutionDueAt.slice(0, 16));
                          }}
                        >
                          {t("actions.overrideSla")}
                        </Button>
                      )}
                    </div>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Surface>

      <Surface title={t("actions.escalate")}>
        {escalationsQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : (escalationsQuery.data ?? []).length === 0 ? (
          <EmptyState title={t("labels.noData")} />
        ) : (
          <Table aria-label={t("actions.escalate")}>
            <TableHeader>
              <TableRow>
                <TableHead>{t("labels.escalationType")}</TableHead>
                <TableHead>{t("labels.reason")}</TableHead>
                <TableHead>{t("labels.trigger")}</TableHead>
                <TableHead>{t("labels.status")}</TableHead>
                <TableHead>{t("actions.openCase")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {(escalationsQuery.data ?? []).map((esc) => (
                <TableRow key={esc.id}>
                  <TableCell>{esc.escalationType}</TableCell>
                  <TableCell>{esc.reason}</TableCell>
                  <TableCell>{esc.trigger}</TableCell>
                  <TableCell>
                    <StatusBadge size="small" intent={esc.status === "Resolved" ? "success" : "warning"} label={esc.status} />
                  </TableCell>
                  <TableCell>
                    <div style={{ display: "flex", gap: "0.4rem" }}>
                      <Button size="small" variant="secondary" onPress={() => navigate(`/support/cases/${esc.caseId}`)}>
                        {t("actions.openCase")}
                      </Button>
                      {canEdit && esc.status !== "Resolved" && (
                        <Button
                          size="small"
                          variant="primary"
                          onPress={async () => {
                            await supportApi.updateEscalationStatus(esc.id, "Resolved");
                            void escalationsQuery.refetch();
                          }}
                        >
                          {t("actions.resolveCase")}
                        </Button>
                      )}
                    </div>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Surface>

      <Dialog
        isOpen={Boolean(overrideCaseId)}
        onClose={() => setOverrideCaseId(null)}
        title={t("actions.overrideSla")}
        footer={
          <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" onPress={() => setOverrideCaseId(null)}>{t("actions.cancel")}</Button>
            <Button variant="primary" type="submit" form="sla-override-form" isLoading={pending}>{t("actions.save")}</Button>
          </div>
        }
      >
        <form id="sla-override-form" onSubmit={(e) => void handleOverrideSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
          <TextField
            label={t("labels.slaResolution")}
            type="datetime-local"
            value={resolutionDueAt}
            onChange={setResolutionDueAt}
            inputDir="ltr"
            isRequired
          />
          <TextField label={t("labels.reason")} value={overrideReason} onChange={setOverrideReason} isRequired />
        </form>
      </Dialog>
    </div>
  );
}
