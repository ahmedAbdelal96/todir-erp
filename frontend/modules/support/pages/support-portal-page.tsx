import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { SearchField } from "../../../components/primitives/search-field.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { usePortalCase, usePortalCases } from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import { caseStatusIntent, formatShortDateTime, mapSupportError, translateStatus } from "../utils.ts";

export function SupportPortalPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const casesQuery = usePortalCases(1, 25);
  const [selectedCaseId, setSelectedCaseId] = useState("");
  const caseDetailQuery = usePortalCase(selectedCaseId, Boolean(selectedCaseId));

  const [showCreate, setShowCreate] = useState(false);
  const [legalEntityId, setLegalEntityId] = useState("");
  const [subject, setSubject] = useState("");
  const [description, setDescription] = useState("");
  const [replyText, setReplyText] = useState("");
  const [csatScore, setCsatScore] = useState("5");
  const [csatComment, setCsatComment] = useState("");
  const [kbQuery, setKbQuery] = useState("");
  const [kbResults, setKbResults] = useState<readonly { id: string; title: string; slug: string }[]>([]);
  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subject.trim() || !description.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      const entityId = legalEntityId.trim() || (casesQuery.data?.[0]?.customerPartyId ? undefined : "");
      const created = await supportApi.portalCreateCase({
        legalEntityId: entityId || "00000000-0000-0000-0000-000000000000",
        subject: subject.trim(),
        description: description.trim()
      });
      setShowCreate(false);
      setSubject("");
      setDescription("");
      setSelectedCaseId(created.case.id);
      void casesQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.caseCreated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleReply = async () => {
    if (!selectedCaseId || !replyText.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.portalReplyCase(selectedCaseId, replyText.trim());
      setReplyText("");
      void caseDetailQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.replySent") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleCsat = async () => {
    if (!selectedCaseId) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.portalSubmitCsat(selectedCaseId, Number(csatScore) || 5, csatComment.trim() || null);
      setFeedback({ tone: "success", text: t("messages.csatSubmitted") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleKbSearch = async () => {
    try {
      setKbResults(await supportApi.portalSearchKnowledge(kbQuery.trim(), i18n.language));
    } catch {
      setKbResults([]);
    }
  };

  return (
    <div
      data-testid="support-portal-page"
      style={{
        minHeight: "100vh",
        backgroundColor: "var(--color-surface-page, #f0f4f8)",
        padding: "1.25rem"
      }}
    >
      <div style={{ maxWidth: "1040px", margin: "0 auto", display: "flex", flexDirection: "column", gap: "1.25rem" }}>
        <div
          style={{
            backgroundColor: "#102a43",
            color: "#ffffff",
            padding: "1.25rem 1.5rem",
            borderRadius: "var(--radius-lg, 12px)",
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: "1rem"
          }}
        >
          <div>
            <h1 style={{ margin: 0, fontSize: "1.35rem", fontWeight: 800 }}>{t("labels.portalTitle")}</h1>
            <p style={{ margin: "0.25rem 0 0", opacity: 0.85, fontSize: "0.875rem" }}>{t("labels.portalSubtitle")}</p>
          </div>
          <Button variant="primary" onPress={() => setShowCreate((v) => !v)}>
            {t("actions.newCase")}
          </Button>
        </div>

        {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

        {showCreate && (
          <Surface title={t("actions.newCase")}>
            <form onSubmit={(e) => void handleCreate(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
              <TextField label={t("labels.subject")} value={subject} onChange={setSubject} isRequired />
              <TextArea label={t("labels.description")} value={description} onChange={setDescription} rows={3} isRequired />
              <TextField label={t("labels.sourceId")} value={legalEntityId} onChange={setLegalEntityId} inputDir="ltr" />
              <div style={{ display: "flex", gap: "0.5rem", justifyContent: "flex-end" }}>
                <Button variant="secondary" onPress={() => setShowCreate(false)}>{t("actions.cancel")}</Button>
                <Button variant="primary" type="submit" isLoading={pending}>{t("actions.newCase")}</Button>
              </div>
            </form>
          </Surface>
        )}

        <Surface title={t("tabs.knowledge")}>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <div style={{ flex: 1, minWidth: "220px" }}>
              <SearchField
                ariaLabel={t("labels.knowledgeSearchPlaceholder")}
                placeholder={t("labels.knowledgeSearchPlaceholder")}
                value={kbQuery}
                onChange={setKbQuery}
                onSearch={() => void handleKbSearch()}
              />
            </div>
            <Button variant="secondary" onPress={() => void handleKbSearch()}>{t("actions.refresh")}</Button>
          </div>
          {kbResults.length > 0 && (
            <div style={{ marginTop: "0.75rem", display: "flex", flexDirection: "column", gap: "0.4rem" }}>
              {kbResults.map((a) => (
                <div key={a.id} style={{ padding: "0.5rem 0.75rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                  <strong>{a.title}</strong>
                </div>
              ))}
            </div>
          )}
        </Surface>

        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(300px, 1fr))", gap: "1.25rem", alignItems: "start" }}>
          <Surface title={t("tabs.inbox")}>
            {casesQuery.isLoading ? (
              <LoadingState message={t("labels.loading")} />
            ) : casesQuery.isError ? (
              <Alert variant="warning">{t("errors.support.portal_scope_denied")}</Alert>
            ) : (casesQuery.data ?? []).length === 0 ? (
              <EmptyState title={t("labels.noData")} />
            ) : (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                {(casesQuery.data ?? []).map((item) => (
                  <div
                    key={item.id}
                    onClick={() => setSelectedCaseId(item.id)}
                    style={{
                      padding: "0.75rem",
                      borderRadius: "var(--radius-md, 8px)",
                      border: selectedCaseId === item.id ? "2px solid #102a43" : "1px solid #cbd5e1",
                      cursor: "pointer"
                    }}
                  >
                    <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                      <strong><BidiText>{item.number}</BidiText></strong>
                      <StatusBadge size="small" intent={caseStatusIntent(item.status)} label={translateStatus(t, item.status)} />
                    </div>
                    <div style={{ marginTop: "0.25rem" }}>{item.subject}</div>
                  </div>
                ))}
              </div>
            )}
          </Surface>

          {selectedCaseId && caseDetailQuery.data && (
            <Surface title={caseDetailQuery.data.case.subject}>
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                {caseDetailQuery.data.messages.map((m) => (
                  <div
                    key={m.id}
                    style={{
                      padding: "0.65rem",
                      backgroundColor: "#f8fafc",
                      border: "1px solid #e2e8f0",
                      borderRadius: "6px"
                    }}
                  >
                    <div>{m.text}</div>
                    <div style={{ fontSize: "0.75rem", color: "#64748b", marginTop: "0.25rem" }}>
                      <BidiText>{formatShortDateTime(m.createdAt, i18n.language)}</BidiText>
                    </div>
                  </div>
                ))}

                <TextArea
                  label={t("actions.replyCustomer")}
                  value={replyText}
                  onChange={setReplyText}
                  rows={3}
                  placeholder={t("labels.replyPlaceholder")}
                />
                <Button variant="primary" isLoading={pending} onPress={() => void handleReply()}>
                  {t("actions.replyCustomer")}
                </Button>

                {(caseDetailQuery.data.case.status === "Resolved" || caseDetailQuery.data.case.status === "Closed") && (
                  <div style={{ borderTop: "1px solid #e2e8f0", paddingTop: "0.75rem", display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                    <TextField label={t("labels.csatScore")} type="number" value={csatScore} onChange={setCsatScore} />
                    <TextField label={t("labels.csatComment")} value={csatComment} onChange={setCsatComment} />
                    <Button variant="secondary" isLoading={pending} onPress={() => void handleCsat()}>
                      {t("labels.csatSubmit")}
                    </Button>
                  </div>
                )}
              </div>
            </Surface>
          )}
        </div>
      </div>
    </div>
  );
}
