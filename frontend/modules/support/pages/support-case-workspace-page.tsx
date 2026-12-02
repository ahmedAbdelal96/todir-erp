import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { usePartyRecord } from "../../directory/public.ts";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import {
  useAddInternalNote,
  useChangeCaseStatus,
  useClaimSupportCase,
  useKnowledgeArticles,
  useReplyTemplates,
  useReplyToSupportCase,
  useSupportCase,
  useSupportCaseSubData,
  useSupportCategories,
  useTriageCase
} from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import { Customer360Panel } from "../features/customer-360-panel.tsx";
import {
  CaseReferenceDialog,
  HandoffDialog,
  MergeSplitDialog,
  PhoneInteractionDialog,
  ResolveCaseDialog,
  WaitingOnDialog
} from "../features/case-action-dialogs.tsx";
import {
  buildSupportHelp,
  caseStatusIntent,
  formatShortDateTime,
  handoffStateIntent,
  mapSupportError,
  priorityIntent,
  severityIntent,
  translateChannel,
  translateHandoffCapability,
  translateHandoffState,
  translatePriority,
  translateSeverity,
  translateStatus,
  translateWaitingOn
} from "../utils.ts";
import type { SupportPriority, SupportSeverity } from "../types.ts";

export function SupportCaseWorkspacePage(): React.JSX.Element {
  const { caseId = "" } = useParams<{ caseId: string }>();
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();
  const {
    legalEntityId,
    canEdit,
    canAssign,
    canReply,
    canInternalNote,
    canResolve,
    canClose,
    canCreate
  } = useSupportAccess();

  const caseQuery = useSupportCase(caseId);
  const sub = useSupportCaseSubData(caseId);
  const categoriesQuery = useSupportCategories();
  const templatesQuery = useReplyTemplates(i18n.language);
  const knowledgeQuery = useKnowledgeArticles();

  const partyQuery = usePartyRecord(caseQuery.data?.case.customerPartyId ?? "");

  const replyMutation = useReplyToSupportCase(caseId);
  const noteMutation = useAddInternalNote(caseId);
  const statusMutation = useChangeCaseStatus(caseId);
  const claimMutation = useClaimSupportCase();
  const triageMutation = useTriageCase(caseId);

  const [composerMode, setComposerMode] = useState<"reply" | "note">("reply");
  const [replyText, setReplyText] = useState(() => {
    try { return sessionStorage.getItem(`support:draft:${caseId}:reply`) ?? ""; } catch { return ""; }
  });
  const [noteText, setNoteText] = useState(() => {
    try { return sessionStorage.getItem(`support:draft:${caseId}:note`) ?? ""; } catch { return ""; }
  });
  const [triageCategoryId, setTriageCategoryId] = useState<string>("");
  const [triagePriority, setTriagePriority] = useState<SupportPriority>("Normal");
  const [triageSeverity, setTriageSeverity] = useState<SupportSeverity>("Normal");
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);
  const [aiOutput, setAiOutput] = useState<{ tool: string; text: string; insertable?: string | undefined; warnings: readonly string[] } | null>(null);
  const [aiPending, setAiPending] = useState(false);

  useEffect(() => {
    try {
      setReplyText(sessionStorage.getItem(`support:draft:${caseId}:reply`) ?? "");
      setNoteText(sessionStorage.getItem(`support:draft:${caseId}:note`) ?? "");
    } catch {
      setReplyText("");
      setNoteText("");
    }
  }, [caseId]);

  useEffect(() => {
    try {
      if (replyText) sessionStorage.setItem(`support:draft:${caseId}:reply`, replyText);
      else sessionStorage.removeItem(`support:draft:${caseId}:reply`);
    } catch { /* ignore storage quota */ }
  }, [caseId, replyText]);

  useEffect(() => {
    try {
      if (noteText) sessionStorage.setItem(`support:draft:${caseId}:note`, noteText);
      else sessionStorage.removeItem(`support:draft:${caseId}:note`);
    } catch { /* ignore storage quota */ }
  }, [caseId, noteText]);

  const [resolveOpen, setResolveOpen] = useState(false);
  const [waitingOpen, setWaitingOpen] = useState(false);
  const [handoffOpen, setHandoffOpen] = useState(false);
  const [phoneOpen, setPhoneOpen] = useState(false);
  const [refOpen, setRefOpen] = useState(false);
  const [mergeSplitMode, setMergeSplitMode] = useState<"merge" | "split" | null>(null);

  useEffect(() => {
    if (caseQuery.data) {
      setTriagePriority(caseQuery.data.case.priority);
      setTriageSeverity(caseQuery.data.case.severity);
      setTriageCategoryId(caseQuery.data.metadata?.categoryId ?? "");
    }
  }, [caseQuery.data]);

  const refreshAll = () => {
    void caseQuery.refetch();
    void sub.history.refetch();
    void sub.relations.refetch();
    void sub.references.refetch();
    void sub.phones.refetch();
    void sub.handoffs.refetch();
    void sub.escalations.refetch();
    void sub.sla.refetch();
  };

  if (caseQuery.isLoading) {
    return <LoadingState message={t("labels.loading")} />;
  }

  if (caseQuery.isError || !caseQuery.data) {
    return (
      <ErrorState
        title={t("errors.support.case_not_found")}
        onRetry={() => void caseQuery.refetch()}
      />
    );
  }

  const c = caseQuery.data.case;
  const meta = caseQuery.data.metadata;
  const messages = caseQuery.data.messages;
  const effectiveEntityId = meta?.legalEntityId ?? legalEntityId;

  const handleSendReply = async () => {
    if (!replyText.trim()) return;
    setFeedback(null);
    try {
      await replyMutation.mutateAsync(replyText.trim());
      setReplyText("");
      setFeedback({ tone: "success", text: t("messages.replySent") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const handleAddNote = async () => {
    if (!noteText.trim()) return;
    setFeedback(null);
    try {
      await noteMutation.mutateAsync(noteText.trim());
      setNoteText("");
      setFeedback({ tone: "success", text: t("messages.noteAdded") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const handleLifecycleTransition = async (target: "Open" | "Closed" | "Cancelled") => {
    setFeedback(null);
    try {
      await statusMutation.mutateAsync({
        status: target,
        reason: target === "Open" ? "reopened_by_agent" : `transition_${target.toLowerCase()}`
      });
      setFeedback({ tone: "success", text: t("messages.statusUpdated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const handleSaveTriage = async () => {
    setFeedback(null);
    try {
      await triageMutation.mutateAsync({
        categoryId: triageCategoryId || null,
        priority: triagePriority,
        severity: triageSeverity,
        reason: "agent_triage"
      });
      setFeedback({ tone: "success", text: t("messages.triageSaved") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const handleRunAi = async (
    tool: "summarize" | "classify" | "draft-reply" | "translate" | "duplicates" | "known-issues" | "handoff-summary"
  ) => {
    setAiPending(true);
    setFeedback(null);
    try {
      const res = await supportApi.runAiTool<Record<string, unknown>>(caseId, tool, {
        targetLanguage: i18n.language === "ar" ? "en" : "ar"
      });
      const val = res.value;
      let text: string = t("labels.noData");
      let insertable: string | undefined;
      if (val) {
        if (typeof val.text === "string") {
          text = val.text;
          if (tool === "draft-reply") insertable = val.text;
        } else if (typeof val.translatedText === "string") {
          text = val.translatedText;
          insertable = val.translatedText;
        } else if (typeof val.category === "string") {
          text = `${t("labels.category")}: ${String(val.category)}\n${t("labels.priority")}: ${String(val.priority ?? "—")}\n${t("labels.severity")}: ${String(val.severity ?? "—")}`;
        } else if (Array.isArray(val.suggestions)) {
          text = (val.suggestions as Array<Record<string, unknown>>)
            .map((s) => `• ${String(s.title ?? s.subject ?? s.code ?? "")}`)
            .join("\n") || t("labels.noData");
        } else {
          text = Object.entries(val)
            .filter(([, v]) => v !== null && v !== undefined && typeof v !== "object")
            .map(([, v]) => String(v))
            .join(" — ") || t("labels.noData");
        }
      }
      setAiOutput({ tool, text, insertable, warnings: res.metadata.warnings });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setAiPending(false);
    }
  };

  const handleExecuteHandoff = async (handoffId: string) => {
    setFeedback(null);
    try {
      await supportApi.executeHandoff(handoffId);
      void sub.handoffs.refetch();
      setFeedback({ tone: "success", text: t("messages.handoffExecuted") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-case-workspace">
      <PageHeader
        title={
          <span>
            <BidiText>{c.number}</BidiText> — {c.subject}
          </span>
        }
        subtitle={`${translateChannel(t, c.channel)} · ${
          partyQuery.data ? partyQuery.data.displayName : t("labels.unknownCustomer")
        }`}
        help={buildSupportHelp(t, "inbox")}
        status={
          <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
            <StatusBadge intent={caseStatusIntent(c.status)} label={translateStatus(t, c.status)} />
            {meta?.waitingOn && meta.waitingOn !== "None" && (
              <StatusBadge
                intent="warning"
                label={translateWaitingOn(t, meta.waitingOn)}
              />
            )}
            <StatusBadge intent={priorityIntent(c.priority)} label={translatePriority(t, c.priority)} />
            <StatusBadge intent={severityIntent(c.severity)} label={translateSeverity(t, c.severity)} />
          </div>
        }
        secondaryActions={
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <Button variant="secondary" size="small" onPress={() => navigate("/support/inbox")}>
              {t("actions.backToInbox")}
            </Button>
            {canAssign && !c.assignedAgentId && (
              <Button
                variant="secondary"
                size="small"
                isLoading={claimMutation.isPending}
                onPress={async () => {
                  try {
                    await claimMutation.mutateAsync(caseId);
                    setFeedback({ tone: "success", text: t("messages.claimed") });
                  } catch (err) {
                    setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                  }
                }}
              >
                {t("actions.claim")}
              </Button>
            )}
            {canEdit && c.status === "Open" && (
              <Button variant="secondary" size="small" onPress={() => setWaitingOpen(true)}>
                {t("actions.setWaiting")}
              </Button>
            )}
            {canResolve && (c.status === "New" || c.status === "Open") && (
              <Button variant="primary" size="small" onPress={() => setResolveOpen(true)}>
                {t("actions.resolveCase")}
              </Button>
            )}
            {canClose && c.status === "Resolved" && (
              <Button
                variant="primary"
                size="small"
                isLoading={statusMutation.isPending}
                onPress={() => void handleLifecycleTransition("Closed")}
              >
                {t("actions.closeCase")}
              </Button>
            )}
            {canEdit && (c.status === "Resolved" || c.status === "Closed") && (
              <Button
                variant="secondary"
                size="small"
                isLoading={statusMutation.isPending}
                onPress={() => void handleLifecycleTransition("Open")}
              >
                {t("actions.reopenCase")}
              </Button>
            )}
          </div>
        }
      />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <Surface title={t("labels.caseContext")}>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(190px, 1fr))", gap: "0.75rem" }}>
          <div><strong>{t("labels.customer")}:</strong> {partyQuery.data?.displayName ?? t("labels.unknownCustomer")}</div>
          <div><strong>{t("labels.requesterContact")}:</strong> {meta?.requesterContactName ?? (meta?.requesterContactId ? t("labels.noData") : t("labels.unknownCustomer"))}</div>
          <div><strong>{t("labels.assignedAgent")}:</strong> {meta?.assignedAgentName ?? (c.assignedAgentId ? t("labels.noData") : t("perspectives.unassigned"))}</div>
          <div><strong>{t("labels.waitingOn")}:</strong> {meta?.waitingOn ? translateWaitingOn(t, meta.waitingOn) : t("waitingOn.None")}</div>
          <div><strong>{t("labels.status")}:</strong> {translateStatus(t, c.status)}</div>
        </div>
      </Surface>

      <div
        style={{
          display: "grid",
          gridTemplateColumns: "minmax(0, 2fr) minmax(300px, 1fr)",
          gap: "1.25rem",
          alignItems: "start"
        }}
      >
        <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }}>
          <Surface title={t("labels.timeline")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              {messages.map((msg) => {
                const isInternal = msg.visibility === "Internal";
                return (
                  <div
                    key={msg.id}
                    data-testid={isInternal ? "timeline-internal-note" : "timeline-customer-message"}
                    style={{
                      padding: "0.85rem 1rem",
                      borderRadius: "var(--radius-md, 8px)",
                      backgroundColor: isInternal ? "#fffbeb" : "#f8fafc",
                      border: isInternal ? "1px solid #f59e0b" : "1px solid #cbd5e1"
                    }}
                  >
                    <div
                      style={{
                        display: "flex",
                        justifyContent: "space-between",
                        alignItems: "center",
                        marginBottom: "0.4rem",
                        gap: "0.5rem"
                      }}
                    >
                      <StatusBadge
                        intent={isInternal ? "warning" : "info"}
                        label={isInternal ? t("labels.internalOnlyBadge") : t("labels.customerVisibleBadge")}
                        size="small"
                      />
                      <span style={{ fontSize: "0.75rem", color: "var(--color-text-muted, #64748b)" }}>
                        <BidiText>{formatShortDateTime(msg.createdAt, i18n.language)}</BidiText>
                      </span>
                    </div>
                    <div style={{ whiteSpace: "pre-wrap", color: "var(--color-text-primary, #0f172a)" }}>
                      {msg.text}
                    </div>
                  </div>
                );
              })}
            </div>
          </Surface>

          {(canReply || canInternalNote) && (
            <Surface>
              <div style={{ display: "flex", gap: "0.5rem", marginBottom: "1rem", flexWrap: "wrap" }}>
                {canReply && (
                  <Button
                    size="small"
                    variant={composerMode === "reply" ? "primary" : "secondary"}
                    onPress={() => setComposerMode("reply")}
                    data-testid="composer-mode-reply"
                  >
                    {t("actions.replyCustomer")}
                  </Button>
                )}
                {canInternalNote && (
                  <Button
                    size="small"
                    variant={composerMode === "note" ? "primary" : "secondary"}
                    onPress={() => setComposerMode("note")}
                    data-testid="composer-mode-note"
                  >
                    {t("actions.addInternalNote")}
                  </Button>
                )}
              </div>

              {composerMode === "reply" && canReply ? (
                <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                  {(templatesQuery.data?.length ?? 0) > 0 && (
                    <Select
                      label={t("actions.useTemplate")}
                      selectedKey=""
                      onSelectionChange={(k) => {
                        const tpl = templatesQuery.data?.find((item) => item.id === String(k));
                        if (tpl) {
                          const rendered = tpl.body
                            .replace("{{CustomerName}}", partyQuery.data?.displayName ?? "")
                            .replace("{{CaseNumber}}", c.number);
                          setReplyText((prev) => (prev ? `${prev}\n${rendered}` : rendered));
                        }
                      }}
                      options={(templatesQuery.data ?? []).map((tpl) => ({
                        id: tpl.id,
                        label: tpl.name
                      }))}
                    />
                  )}
                  {(knowledgeQuery.data ?? []).filter((a) => a.status === "Published").length > 0 && (
                    <Select
                      label={t("extraLabels.knowledgeQuickInsert")}
                      selectedKey=""
                      onSelectionChange={(k) => {
                        const art = (knowledgeQuery.data ?? []).find((item) => item.id === String(k));
                        if (art) {
                          setReplyText((prev) => (prev ? `${prev}\n${art.title}` : art.title));
                        }
                      }}
                      options={(knowledgeQuery.data ?? [])
                        .filter((a) => a.status === "Published")
                        .map((a) => ({ id: a.id, label: a.title }))}
                    />
                  )}
                  <TextArea
                    label={t("actions.replyCustomer")}
                    value={replyText}
                    onChange={setReplyText}
                    rows={4}
                    placeholder={t("labels.replyPlaceholder")}
                    data-testid="reply-textarea"
                  />
                  <div style={{ display: "flex", gap: "0.5rem", justifyContent: "space-between", flexWrap: "wrap" }}>
                    <div style={{ display: "flex", gap: "0.4rem" }}>
                      <Button
                        size="small"
                        variant="secondary"
                        isLoading={aiPending}
                        onPress={() => void handleRunAi("draft-reply")}
                      >
                        {t("actions.aiDraftReply")}
                      </Button>
                      <Button
                        size="small"
                        variant="secondary"
                        isLoading={aiPending}
                        onPress={() => void handleRunAi("translate")}
                      >
                        {t("actions.aiTranslate")}
                      </Button>
                    </div>
                    <Button
                      variant="primary"
                      isLoading={replyMutation.isPending}
                      onPress={() => void handleSendReply()}
                      data-testid="send-reply-button"
                    >
                      {t("actions.replyCustomer")}
                    </Button>
                  </div>
                </div>
              ) : (
                <div
                  style={{
                    display: "flex",
                    flexDirection: "column",
                    gap: "0.75rem",
                    padding: "0.75rem",
                    backgroundColor: "#fffbeb",
                    border: "1px solid #fde68a",
                    borderRadius: "var(--radius-md, 8px)"
                  }}
                >
                  <TextArea
                    label={t("labels.internalOnlyBadge")}
                    value={noteText}
                    onChange={setNoteText}
                    rows={3}
                    placeholder={t("labels.internalNotePlaceholder")}
                    data-testid="internal-note-textarea"
                  />
                  <div style={{ display: "flex", justifyContent: "flex-end" }}>
                    <Button
                      variant="primary"
                      isLoading={noteMutation.isPending}
                      onPress={() => void handleAddNote()}
                      data-testid="save-internal-note-button"
                    >
                      {t("actions.addInternalNote")}
                    </Button>
                  </div>
                </div>
              )}
            </Surface>
          )}
        </div>

        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <Customer360Panel
            currentCaseId={caseId}
            legalEntityId={effectiveEntityId}
            customerPartyId={c.customerPartyId ?? null}
            party={partyQuery.data ?? null}
          />
          <Surface title={t("actions.saveTriage")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
              <Select
                label={t("labels.category")}
                selectedKey={triageCategoryId}
                onSelectionChange={(k) => setTriageCategoryId(k ? String(k) : "")}
                options={(categoriesQuery.data ?? []).map((cat) => ({
                  id: cat.id,
                  label: i18n.language === "ar" ? cat.nameAr : cat.nameEn
                }))}
              />
              <Select
                label={t("labels.priority")}
                selectedKey={triagePriority}
                onSelectionChange={(k) => k && setTriagePriority(String(k) as SupportPriority)}
                options={(["Low", "Normal", "High", "Urgent"] as const).map((p) => ({
                  id: p,
                  label: translatePriority(t, p)
                }))}
              />
              <Select
                label={t("labels.severity")}
                selectedKey={triageSeverity}
                onSelectionChange={(k) => k && setTriageSeverity(String(k) as SupportSeverity)}
                options={(["Minor", "Normal", "Major", "Critical"] as const).map((s) => ({
                  id: s,
                  label: translateSeverity(t, s)
                }))}
              />
              {canEdit && (
                <Button variant="secondary" size="small" isLoading={triageMutation.isPending} onPress={() => void handleSaveTriage()}>
                  {t("actions.saveTriage")}
                </Button>
              )}
            </div>
          </Surface>

          <Surface
            title={t("tabs.sla")}
            headerActions={
              canEdit && !sub.sla.data ? (
                <Button
                  size="small"
                  variant="secondary"
                  onPress={async () => {
                    try {
                      await supportApi.ensureCaseSla(caseId);
                      void sub.sla.refetch();
                      setFeedback({ tone: "success", text: t("messages.slaEnsured") });
                    } catch (err) {
                      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                    }
                  }}
                >
                  {t("actions.ensureSla")}
                </Button>
              ) : undefined
            }
          >
            {sub.sla.data ? (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.4rem", fontSize: "0.875rem" }}>
                <div>
                  <strong>{t("labels.slaFirstResponse")}:</strong>{" "}
                  <BidiText>{formatShortDateTime(sub.sla.data.firstResponseDueAt, i18n.language)}</BidiText>{" "}
                  <StatusBadge
                    size="small"
                    intent={sub.sla.data.firstResponseBreached ? "danger" : "success"}
                    label={sub.sla.data.firstResponseBreached ? t("labels.slaBreached") : t("labels.slaOnTrack")}
                  />
                </div>
                <div>
                  <strong>{t("labels.slaResolution")}:</strong>{" "}
                  <BidiText>{formatShortDateTime(sub.sla.data.resolutionDueAt, i18n.language)}</BidiText>{" "}
                  <StatusBadge
                    size="small"
                    intent={sub.sla.data.resolutionBreached ? "danger" : "success"}
                    label={sub.sla.data.resolutionBreached ? t("labels.slaBreached") : t("labels.slaOnTrack")}
                  />
                </div>
              </div>
            ) : (
              <span style={{ fontSize: "0.875rem", color: "var(--color-text-muted, #64748b)" }}>
                {t("labels.noData")}
              </span>
            )}
          </Surface>

          <Surface
            title={t("actions.createHandoff")}
            headerActions={
              canEdit ? (
                <Button size="small" variant="primary" onPress={() => setHandoffOpen(true)}>
                  {t("actions.createHandoff")}
                </Button>
              ) : undefined
            }
          >
            {(sub.handoffs.data ?? []).length === 0 ? (
              <span style={{ fontSize: "0.875rem", color: "var(--color-text-muted, #64748b)" }}>
                {t("labels.noData")}
              </span>
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                {(sub.handoffs.data ?? []).map((h) => (
                  <div
                    key={h.id}
                    style={{
                      padding: "0.6rem",
                      border: "1px solid var(--color-border-subtle, #e2e8f0)",
                      borderRadius: "var(--radius-md, 8px)",
                      display: "flex",
                      flexDirection: "column",
                      gap: "0.35rem"
                    }}
                  >
                    <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                      <span style={{ fontWeight: 700 }}>
                        {translateHandoffCapability(t, h.targetCapability)}
                      </span>
                      <StatusBadge
                        size="small"
                        intent={handoffStateIntent(h.state)}
                        label={translateHandoffState(t, h.state)}
                      />
                    </div>
                    {h.linkedObjectType && (
                      <div style={{ fontSize: "0.75rem", color: "var(--color-text-muted, #64748b)", display: "flex", flexDirection: "column", gap: "0.25rem" }}>
                        <div>
                          <BidiText>
                            {h.ownerReference
                              ? `${t(`handoff.ownerTypes.${h.linkedObjectType}`, { defaultValue: h.linkedObjectType })}: ${h.ownerReference}`
                              : t(`handoff.ownerTypes.${h.linkedObjectType}`, { defaultValue: h.linkedObjectType })}
                          </BidiText>
                        </div>
                        {h.ownerStatus && (
                          <div style={{ display: "flex", alignItems: "center", gap: "0.35rem" }}>
                            <span>{t("handoff.ownerProgress")}:</span>
                            <StatusBadge
                              size="small"
                              intent={
                                h.ownerStatus === "Resolved" ||
                                h.ownerStatus === "Closed" ||
                                h.ownerStatus === "Approved" ||
                                h.ownerStatus === "Converted" ||
                                h.ownerStatus === "Received"
                                  ? "success"
                                  : h.ownerStatus === "Rejected" || h.ownerStatus === "Cancelled"
                                    ? "danger"
                                    : "info"
                              }
                              label={t(`handoff.ownerStatuses.${h.ownerStatus}`, { defaultValue: h.ownerStatus })}
                            />
                          </div>
                        )}
                      </div>
                    )}
                    {h.lastError && h.state !== "Completed" && (
                      <div style={{ fontSize: "0.75rem", color: "#b91c1c" }}>
                        {t(`errors.${h.lastError}`, { defaultValue: h.lastError })}
                      </div>
                    )}
                    {canEdit && (h.state === "Requested" || h.state === "Accepted" || h.state === "InProgress") && (
                      <Button size="small" variant="secondary" onPress={() => void handleExecuteHandoff(h.id)}>
                        {t("handoff.resumePending")}
                      </Button>
                    )}
                  </div>
                ))}
              </div>
            )}
          </Surface>

          <Surface
            title={t("actions.addReference")}
            headerActions={
              canEdit ? (
                <div style={{ display: "flex", gap: "0.4rem" }}>
                  <Button size="small" variant="secondary" onPress={() => setRefOpen(true)}>
                    {t("actions.addReference")}
                  </Button>
                  <Button size="small" variant="secondary" onPress={() => setPhoneOpen(true)}>
                    {t("actions.logPhone")}
                  </Button>
                </div>
              ) : undefined
            }
          >
            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem", fontSize: "0.8125rem" }}>
              {(sub.references.data ?? []).map((r) => (
                <div key={r.id}>
                  <strong>{r.sourceModule}</strong> · {r.sourceType} (<BidiText>{r.referenceLabel ?? r.sourceId}</BidiText>)
                </div>
              ))}
              {(sub.phones.data ?? []).map((p) => (
                <div key={p.id}>
                  <strong>{p.direction}</strong> · <BidiText>{p.phoneNumber}</BidiText> ({p.outcome ?? "—"})
                </div>
              ))}
              {(sub.references.data?.length ?? 0) === 0 && (sub.phones.data?.length ?? 0) === 0 && (
                <span style={{ color: "var(--color-text-muted, #64748b)" }}>{t("labels.noData")}</span>
              )}
            </div>
          </Surface>

          <Surface title={t("actions.aiSummarize")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.6rem" }}>
              <Alert variant="info">{t("labels.aiDisclaimer")}</Alert>
              <div style={{ display: "flex", flexWrap: "wrap", gap: "0.4rem" }}>
                <Button size="small" variant="secondary" isLoading={aiPending} onPress={() => void handleRunAi("summarize")}>
                  {t("actions.aiSummarize")}
                </Button>
                <Button size="small" variant="secondary" isLoading={aiPending} onPress={() => void handleRunAi("classify")}>
                  {t("actions.aiClassify")}
                </Button>
                <Button size="small" variant="secondary" isLoading={aiPending} onPress={() => void handleRunAi("known-issues")}>
                  {t("actions.aiKnownIssues")}
                </Button>
                <Button size="small" variant="secondary" isLoading={aiPending} onPress={() => void handleRunAi("handoff-summary")}>
                  {t("actions.aiHandoffSummary")}
                </Button>
              </div>
              {aiOutput && (
                <div
                  style={{
                    padding: "0.65rem",
                    backgroundColor: "#f0f9ff",
                    border: "1px solid #bae6fd",
                    borderRadius: "var(--radius-md, 8px)",
                    fontSize: "0.875rem",
                    whiteSpace: "pre-wrap",
                    display: "flex",
                    flexDirection: "column",
                    gap: "0.5rem"
                  }}
                >
                  <div>{aiOutput.text}</div>
                  {aiOutput.insertable && canReply && (
                    <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                      <Button
                        size="small"
                        variant="secondary"
                        onPress={() => {
                          setComposerMode("reply");
                          setReplyText((prev) => (prev ? `${prev}\n${aiOutput.insertable}` : aiOutput.insertable ?? ""));
                        }}
                      >
                        {t("extraLabels.appendDraft")}
                      </Button>
                    </div>
                  )}
                </div>
              )}
            </div>
          </Surface>

          {(canEdit || canCreate) && (
            <Surface>
              <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                {canEdit && (
                  <Button size="small" variant="secondary" onPress={() => setMergeSplitMode("merge")}>
                    {t("actions.mergeCase")}
                  </Button>
                )}
                {canCreate && (
                  <Button size="small" variant="secondary" onPress={() => setMergeSplitMode("split")}>
                    {t("actions.splitCase")}
                  </Button>
                )}
              </div>
            </Surface>
          )}
        </div>
      </div>

      <ResolveCaseDialog isOpen={resolveOpen} onClose={() => setResolveOpen(false)} caseId={caseId} onSuccess={refreshAll} />
      <WaitingOnDialog isOpen={waitingOpen} onClose={() => setWaitingOpen(false)} caseId={caseId} onSuccess={refreshAll} />
      <HandoffDialog
        isOpen={handoffOpen}
        onClose={() => setHandoffOpen(false)}
        caseId={caseId}
        legalEntityId={effectiveEntityId}
        customerPartyId={c.customerPartyId ?? null}
        party={partyQuery.data ?? null}
        onSuccess={refreshAll}
      />
      <PhoneInteractionDialog isOpen={phoneOpen} onClose={() => setPhoneOpen(false)} caseId={caseId} onSuccess={refreshAll} />
      <CaseReferenceDialog
        isOpen={refOpen}
        onClose={() => setRefOpen(false)}
        caseId={caseId}
        legalEntityId={effectiveEntityId}
        customerPartyId={c.customerPartyId ?? null}
        onSuccess={refreshAll}
      />
      {mergeSplitMode && (
        <MergeSplitDialog
          isOpen
          mode={mergeSplitMode}
          onClose={() => setMergeSplitMode(null)}
          caseId={caseId}
          onSuccess={refreshAll}
        />
      )}
    </div>
  );
}
