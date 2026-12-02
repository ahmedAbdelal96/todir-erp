import React, { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Select } from "../../../components/primitives/select.tsx";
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
  const navigate = useNavigate();

  const contextQuery = useQuery({
    queryKey: ["support", "portal", "context"],
    queryFn: () => supportApi.portalGetContext(),
    retry: false
  });

  const isAuthorizedPortalUser = Boolean(contextQuery.data && contextQuery.data.scopes.length > 0);
  const casesQuery = usePortalCases(1, 25);
  const [selectedCaseId, setSelectedCaseId] = useState("");
  const caseDetailQuery = usePortalCase(selectedCaseId, Boolean(selectedCaseId) && isAuthorizedPortalUser);

  const [showCreate, setShowCreate] = useState(false);
  const [selectedScopeId, setSelectedScopeId] = useState("");
  const [subject, setSubject] = useState("");
  const [description, setDescription] = useState("");
  const [replyText, setReplyText] = useState("");
  const [csatScore, setCsatScore] = useState("5");
  const [csatComment, setCsatComment] = useState("");
  const [kbQuery, setKbQuery] = useState("");
  const [kbResults, setKbResults] = useState<readonly { id: string; title: string; slug: string }[]>([]);
  const [pending, setPending] = useState(false);
  const [selectedFileName, setSelectedFileName] = useState("");
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  useEffect(() => {
    const firstScope = contextQuery.data?.scopes[0];
    if (firstScope && !selectedScopeId) {
      setSelectedScopeId(firstScope.id);
    }
  }, [contextQuery.data, selectedScopeId]);

  const activeScope = contextQuery.data?.scopes.find((s) => s.id === selectedScopeId) ?? contextQuery.data?.scopes[0];

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subject.trim() || !description.trim() || !contextQuery.data || !activeScope) return;
    setPending(true);
    setFeedback(null);
    try {
      const created = await supportApi.portalCreateCase({
        legalEntityId: contextQuery.data.defaultLegalEntityId,
        customerPartyId: activeScope.partyId,
        siteId: activeScope.siteId ?? null,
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

  const handleUploadAttachment = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (!selectedCaseId || !file) return;
    setSelectedFileName(file.name);
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.portalUploadAttachment(selectedCaseId, file);
      void caseDetailQuery.refetch();
      setFeedback({ tone: "success", text: t("portal.attachmentUploaded") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleDownloadAttachment = async (fileId: string) => {
    if (!selectedCaseId) return;
    setFeedback(null);
    try {
      const att = await supportApi.portalGetAttachment(selectedCaseId, fileId);
      if (att.downloadUrl) {
        window.open(att.downloadUrl, "_blank", "noopener,noreferrer");
      }
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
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

  const handleKbSearch = useCallback(async (_value?: string) => {
    try {
      setKbResults(await supportApi.portalSearchKnowledge(kbQuery.trim(), i18n.language));
    } catch {
      setKbResults([]);
    }
  }, [i18n.language, kbQuery]);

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
            <p style={{ margin: "0.25rem 0 0", opacity: 0.85, fontSize: "0.875rem" }}>
              {contextQuery.data ? `${contextQuery.data.displayName} — ${t("labels.portalSubtitle")}` : t("labels.portalSubtitle")}
            </p>
          </div>
          {isAuthorizedPortalUser ? (
            <Button variant="primary" onPress={() => setShowCreate((v) => !v)} data-testid="portal-new-case-btn">
              {t("actions.newCase")}
            </Button>
          ) : (
            <Button variant="primary" onPress={() => navigate("/login?redirect=/support/portal")} data-testid="portal-signin-btn">
              {t("portal.signIn")}
            </Button>
          )}
        </div>

        {contextQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : contextQuery.isError ? (
          <Surface title={t("labels.portalTitle")}>
            <div style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
              <Alert variant="warning">{t("portal.unauthenticated")}</Alert>
              <div>
                <Button variant="primary" onPress={() => navigate("/login?redirect=/support/portal")}>
                  {t("portal.signIn")}
                </Button>
              </div>
            </div>
          </Surface>
        ) : !isAuthorizedPortalUser ? (
          <Alert variant="warning">{t("portal.noScope")}</Alert>
        ) : (
          <>
            {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

            {showCreate && (
              <Surface title={t("actions.newCase")}>
                <form onSubmit={(e) => void handleCreate(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
                  {(contextQuery.data?.scopes.length ?? 0) > 1 ? (
                    <Select
                      label={t("portal.accountScope")}
                      selectedKey={selectedScopeId}
                      onSelectionChange={(k) => k && setSelectedScopeId(String(k))}
                      options={(contextQuery.data?.scopes ?? []).map((s) => ({
                        id: s.id,
                        label: `${s.partyName} (${s.role})`
                      }))}
                    />
                  ) : activeScope ? (
                    <div style={{ fontSize: "0.875rem", color: "#334e68" }}>
                      <strong>{t("portal.accountScope")}:</strong> {activeScope.partyName}
                    </div>
                  ) : null}
                  <TextField label={t("labels.subject")} value={subject} onChange={setSubject} isRequired />
                  <TextArea label={t("labels.description")} value={description} onChange={setDescription} rows={3} isRequired />
                  <div style={{ display: "flex", gap: "0.5rem", justifyContent: "flex-end" }}>
                    <Button variant="secondary" onPress={() => setShowCreate(false)}>{t("actions.cancel")}</Button>
                    <Button variant="primary" type="submit" isLoading={pending} data-testid="portal-submit-case-btn">
                      {t("actions.newCase")}
                    </Button>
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
                    onSearch={handleKbSearch}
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
                        <div style={{ fontWeight: 700, marginBottom: "0.25rem" }}>
                          {m.authorType === "Customer" ? t("labels.customerMessage") : t("labels.supportMessage")}
                        </div>
                        <div>{m.text}</div>
                        <div style={{ fontSize: "0.75rem", color: "#64748b", marginTop: "0.25rem" }}>
                          <BidiText>{formatShortDateTime(m.createdAt, i18n.language)}</BidiText>
                        </div>
                      </div>
                    ))}

                    <TextArea
                      label={t("actions.portalReply")}
                      value={replyText}
                      onChange={setReplyText}
                      rows={3}
                      placeholder={t("labels.replyPlaceholder")}
                    />
                    <Button variant="primary" isLoading={pending} onPress={() => void handleReply()}>
                      {t("actions.portalReply")}
                    </Button>

                    <div style={{ borderTop: "1px solid #e2e8f0", paddingTop: "0.75rem", display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                      <strong>{t("portal.attachments")}</strong>
                      {caseDetailQuery.data.attachments.length > 0 && (
                        <div style={{ display: "flex", flexDirection: "column", gap: "0.35rem" }}>
                          {caseDetailQuery.data.attachments.map((att) => (
                            <div
                              key={att.fileId}
                              style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.5rem", padding: "0.45rem 0.65rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}
                            >
                              <BidiText>{att.originalName || att.fileId}</BidiText>
                              <Button
                                size="small"
                                variant="secondary"
                                onPress={() => void handleDownloadAttachment(att.fileId)}
                              >
                                {t("portal.downloadAttachment")}
                              </Button>
                            </div>
                          ))}
                        </div>
                      )}
                      <div style={{ display: "flex", alignItems: "center", gap: "0.65rem", flexWrap: "wrap" }}>
                        <label
                          htmlFor="portal-file-input"
                          style={{ display: "inline-flex", alignItems: "center", justifyContent: "center", minHeight: "2.5rem", paddingInline: "1rem", border: "1px solid #94a3b8", borderRadius: "6px", background: "#ffffff", fontWeight: 600, cursor: pending ? "not-allowed" : "pointer", opacity: pending ? 0.6 : 1 }}
                        >
                          {t("portal.uploadAttachment")}
                          <input
                            id="portal-file-input"
                            type="file"
                            data-testid="portal-file-input"
                            aria-label={t("portal.uploadAttachment")}
                            onChange={(e) => void handleUploadAttachment(e)}
                            disabled={pending}
                            style={{ position: "absolute", width: 1, height: 1, overflow: "hidden", clip: "rect(0 0 0 0)" }}
                          />
                        </label>
                        <span style={{ fontSize: "0.875rem", color: "#475569" }}>{selectedFileName || t("portal.noFileSelected")}</span>
                      </div>
                    </div>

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
          </>
        )}
      </div>
    </div>
  );
}
