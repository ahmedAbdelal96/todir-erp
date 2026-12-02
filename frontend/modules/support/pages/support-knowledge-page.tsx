import React, { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { SearchField } from "../../../components/primitives/search-field.tsx";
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
import { useKnowledgeArticles, useKnownIssues, useReplyTemplates } from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import {
  buildSupportHelp,
  formatVersionTag,
  mapSupportError,
  translateKnowledgeStatus,
  translateKnowledgeLocale,
  translateKnownIssueStatus
} from "../utils.ts";
import type { KnowledgeVersionView } from "../types.ts";

export function SupportKnowledgePage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const { canManageSettings } = useSupportAccess();

  const articlesQuery = useKnowledgeArticles();
  const templatesQuery = useReplyTemplates();
  const knownIssuesQuery = useKnownIssues();

  const [searchQuery, setSearchQuery] = useState("");
  const [searchResults, setSearchResults] = useState<readonly { id: string; slug: string; title: string; locale: string }[] | null>(null);
  const [articleModalOpen, setArticleModalOpen] = useState(false);
  const [slug, setSlug] = useState("");
  const [title, setTitle] = useState("");
  const [locale, setLocale] = useState(i18n.language === "ar" ? "ar" : "en");
  const [body, setBody] = useState("");

  const [selectedArticleId, setSelectedArticleId] = useState<string | null>(null);
  const [versions, setVersions] = useState<readonly KnowledgeVersionView[]>([]);

  const [knownIssueModalOpen, setKnownIssueModalOpen] = useState(false);
  const [kiCode, setKiCode] = useState("");
  const [kiTitle, setKiTitle] = useState("");
  const [kiDesc, setKiDesc] = useState("");
  const [kiWorkaround, setKiWorkaround] = useState("");

  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const handleSearch = useCallback(async (_value?: string) => {
    setFeedback(null);
    try {
      const results = await supportApi.searchKnowledge(searchQuery.trim(), undefined, false);
      setSearchResults(results);
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  }, [searchQuery, t]);

  const handleCreateArticle = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.createKnowledgeArticle({
        slug: slug.trim(),
        title: title.trim(),
        locale,
        body: body.trim()
      });
      setArticleModalOpen(false);
      setSlug("");
      setTitle("");
      setBody("");
      void articlesQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.statusUpdated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const openVersions = async (articleId: string) => {
    setSelectedArticleId(articleId);
    try {
      const list = await supportApi.listKnowledgeVersions(articleId);
      setVersions(list);
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const transitionVersion = async (versionId: string, action: "review" | "publish" | "retire") => {
    setPending(true);
    try {
      if (action === "review") await supportApi.reviewKnowledgeVersion(versionId);
      else if (action === "publish") await supportApi.publishKnowledgeVersion(versionId);
      else await supportApi.retireKnowledgeVersion(versionId);
      if (selectedArticleId) {
        setVersions(await supportApi.listKnowledgeVersions(selectedArticleId));
      }
      void articlesQuery.refetch();
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleCreateKnownIssue = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    try {
      await supportApi.createKnownIssue({
        code: kiCode.trim(),
        title: kiTitle.trim(),
        description: kiDesc.trim(),
        workaround: kiWorkaround.trim() || null
      });
      setKnownIssueModalOpen(false);
      setKiCode("");
      setKiTitle("");
      setKiDesc("");
      setKiWorkaround("");
      void knownIssuesQuery.refetch();
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-knowledge-page">
      <PageHeader
        title={t("tabs.knowledge")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "knowledge")}
        primaryAction={
          canManageSettings
            ? {
                label: t("actions.createArticle"),
                onClick: () => setArticleModalOpen(true)
              }
            : undefined
        }
        secondaryActions={
          canManageSettings ? (
            <Button variant="secondary" onPress={() => setKnownIssueModalOpen(true)}>
              {t("overview.recurringIssues")}
            </Button>
          ) : undefined
        }
      />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <Surface title={t("tabs.knowledge")}>
        <div style={{ display: "flex", gap: "0.75rem", marginBottom: "1rem", flexWrap: "wrap" }}>
          <div style={{ flex: 1, minWidth: "240px" }}>
            <SearchField
              ariaLabel={t("labels.knowledgeSearchPlaceholder")}
              placeholder={t("labels.knowledgeSearchPlaceholder")}
              value={searchQuery}
              onChange={setSearchQuery}
              onSearch={handleSearch}
            />
          </div>
          <Button variant="primary" onPress={() => void handleSearch()}>
            {t("actions.refresh")}
          </Button>
        </div>

        {searchResults && (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem", marginBottom: "1rem" }}>
            {searchResults.length === 0 ? (
              <EmptyState title={t("labels.noData")} />
            ) : (
              searchResults.map((r) => (
                <div
                  key={r.id}
                  style={{
                    padding: "0.65rem",
                    border: "1px solid #bae6fd",
                    backgroundColor: "#f0f9ff",
                    borderRadius: "var(--radius-md, 8px)"
                  }}
                >
                  <strong>{r.title}</strong> · <BidiText>{r.slug}</BidiText> ({translateKnowledgeLocale(t, r.locale)})
                </div>
              ))
            )}
          </div>
        )}

        {articlesQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : (articlesQuery.data ?? []).length === 0 ? (
          <EmptyState title={t("labels.noData")} />
        ) : (
          <Table aria-label={t("tabs.knowledge")}>
            <TableHeader>
              <TableRow>
                <TableHead>{t("labels.title")}</TableHead>
                <TableHead>{t("labels.slug")}</TableHead>
                <TableHead>{t("labels.locale")}</TableHead>
                <TableHead>{t("labels.status")}</TableHead>
                <TableHead>{t("actions.openArticle")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {(articlesQuery.data ?? []).map((a) => (
                <TableRow key={a.id}>
                  <TableCell>{a.title}</TableCell>
                  <TableCell><BidiText>{a.slug}</BidiText></TableCell>
                  <TableCell>{translateKnowledgeLocale(t, a.locale)}</TableCell>
                  <TableCell>
                    <StatusBadge
                      size="small"
                      intent={a.status === "Published" ? "success" : a.status === "InReview" ? "info" : "neutral"}
                      label={translateKnowledgeStatus(t, a.status)}
                    />
                  </TableCell>
                  <TableCell>
                    {canManageSettings ? (
                      <Button size="small" variant="secondary" onPress={() => void openVersions(a.id)}>
                        {t("actions.openArticle")}
                      </Button>
                    ) : (
                      "—"
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Surface>

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(300px, 1fr))", gap: "1.25rem" }}>
        <Surface title={t("overview.recurringIssues")}>
          {(knownIssuesQuery.data ?? []).length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
              {(knownIssuesQuery.data ?? []).map((ki) => (
                <div
                  key={ki.id}
                  style={{
                    padding: "0.75rem",
                    border: "1px solid var(--color-border-subtle, #e2e8f0)",
                    borderRadius: "var(--radius-md, 8px)"
                  }}
                >
                  <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                    <strong><BidiText>{ki.code}</BidiText> — {ki.title}</strong>
                    <StatusBadge
                      size="small"
                      intent={ki.status === "Resolved" ? "success" : "warning"}
                      label={translateKnownIssueStatus(t, ki.status)}
                    />
                  </div>
                  <div style={{ fontSize: "0.875rem", marginTop: "0.25rem" }}>{ki.description}</div>
                  {ki.workaround && (
                    <div style={{ fontSize: "0.8125rem", color: "var(--color-text-muted, #64748b)", marginTop: "0.25rem" }}>
                      {ki.workaround}
                    </div>
                  )}
                </div>
              ))}
            </div>
          )}
        </Surface>

        <Surface title={t("actions.useTemplate")}>
          {(templatesQuery.data ?? []).length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
              {(templatesQuery.data ?? []).map((tpl) => (
                <div
                  key={tpl.id}
                  style={{
                    padding: "0.75rem",
                    border: "1px solid var(--color-border-subtle, #e2e8f0)",
                    borderRadius: "var(--radius-md, 8px)"
                  }}
                >
                  <div style={{ fontWeight: 700 }}>{tpl.name} ({translateKnowledgeLocale(t, tpl.locale)})</div>
                  <div style={{ fontSize: "0.8125rem", color: "var(--color-text-muted, #64748b)" }}>{tpl.body}</div>
                </div>
              ))}
            </div>
          )}
        </Surface>
      </div>

      <Dialog
        isOpen={articleModalOpen}
        onClose={() => setArticleModalOpen(false)}
        title={t("tabs.knowledge")}
        footer={
          <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" onPress={() => setArticleModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button variant="primary" type="submit" form="kb-article-form" isLoading={pending}>{t("actions.save")}</Button>
          </div>
        }
      >
        <form id="kb-article-form" onSubmit={(e) => void handleCreateArticle(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
          <TextField label={t("labels.slug")} value={slug} onChange={setSlug} inputDir="ltr" isRequired />
          <TextField label={t("labels.title")} value={title} onChange={setTitle} isRequired />
          <Select
            label={t("labels.locale")}
            selectedKey={locale}
            onSelectionChange={(k) => k && setLocale(String(k))}
            options={[
              { id: "ar", label: t("locales.ar") },
              { id: "en", label: t("locales.en") }
            ]}
          />
          <TextArea label={t("labels.body")} value={body} onChange={setBody} rows={4} isRequired />
        </form>
      </Dialog>

      <Dialog
        isOpen={Boolean(selectedArticleId)}
        onClose={() => setSelectedArticleId(null)}
        title={t("tabs.knowledge")}
        size="large"
      >
        <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
          {versions.map((v) => (
            <div
              key={v.id}
              style={{
                padding: "0.75rem",
                border: "1px solid var(--color-border-subtle, #e2e8f0)",
                borderRadius: "var(--radius-md, 8px)",
                display: "flex",
                justifyContent: "space-between",
                alignItems: "center",
                gap: "0.75rem"
              }}
            >
              <div>
                <strong><BidiText>{formatVersionTag(v.versionNumber)}</BidiText> — {v.title}</strong>
                <div style={{ fontSize: "0.8125rem", color: "var(--color-text-muted, #64748b)" }}>{v.body}</div>
              </div>
              <div style={{ display: "flex", gap: "0.4rem", alignItems: "center" }}>
                <StatusBadge size="small" label={translateKnowledgeStatus(t, v.status)} />
                {v.status === "Draft" && (
                  <Button size="small" variant="secondary" isLoading={pending} onPress={() => void transitionVersion(v.id, "review")}>
                    {t("knowledgeStatuses.InReview")}
                  </Button>
                )}
                {v.status === "InReview" && (
                  <Button size="small" variant="primary" isLoading={pending} onPress={() => void transitionVersion(v.id, "publish")}>
                    {t("knowledgeStatuses.Published")}
                  </Button>
                )}
                {v.status === "Published" && (
                  <Button size="small" variant="secondary" isLoading={pending} onPress={() => void transitionVersion(v.id, "retire")}>
                    {t("knowledgeStatuses.Retired")}
                  </Button>
                )}
              </div>
            </div>
          ))}
        </div>
      </Dialog>

      <Dialog
        isOpen={knownIssueModalOpen}
        onClose={() => setKnownIssueModalOpen(false)}
        title={t("overview.recurringIssues")}
        footer={
          <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
            <Button variant="secondary" onPress={() => setKnownIssueModalOpen(false)}>{t("actions.cancel")}</Button>
            <Button variant="primary" type="submit" form="ki-form" isLoading={pending}>{t("actions.save")}</Button>
          </div>
        }
      >
        <form id="ki-form" onSubmit={(e) => void handleCreateKnownIssue(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
          <TextField label={t("labels.code")} value={kiCode} onChange={setKiCode} inputDir="ltr" isRequired />
          <TextField label={t("labels.title")} value={kiTitle} onChange={setKiTitle} isRequired />
          <TextArea label={t("labels.description")} value={kiDesc} onChange={setKiDesc} rows={3} isRequired />
          <TextArea label={t("labels.workaround")} value={kiWorkaround} onChange={setKiWorkaround} rows={2} />
        </form>
      </Dialog>
    </div>
  );
}
