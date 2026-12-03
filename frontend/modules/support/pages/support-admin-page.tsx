import React, { useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { ConfirmDialog } from "../../../components/primitives/confirm-dialog.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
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
import { Alert } from "../../../components/primitives/alert.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { PartyPicker } from "../../directory/public.ts";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import { SUPPORT_QUERY_KEYS } from "../hooks/use-support-queries.ts";
import { supportApi } from "../services/support-api.ts";
import { buildSupportHelp, mapSupportError } from "../utils.ts";
import type { SupportLegacyImportBatchView, SupportLegacyImportReconciliationView } from "../types.ts";

function parseDelimitedLine(line: string): string[] {
  const values: string[] = [];
  let value = "";
  let quoted = false;
  for (let i = 0; i < line.length; i += 1) {
    const char = line[i];
    if (char === '"' && line[i + 1] === '"' && quoted) { value += '"'; i += 1; continue; }
    if (char === '"') { quoted = !quoted; continue; }
    if (char === "," && !quoted) { values.push(value.trim()); value = ""; continue; }
    value += char;
  }
  values.push(value.trim());
  return values;
}

const optionalImportDateFields = ["OriginalUpdatedAt", "OriginalResolvedAt", "OriginalClosedAt"] as const;
const optionalImportTextFields = ["Description", "RequesterAddress", "RequesterDisplayName", "ExternalAgentReference", "WaitingOn"] as const;

function normalizeDate(value: unknown, errorCode: string, required: boolean): string | null {
  if (value === null || value === undefined || (typeof value === "string" && value.trim() === "")) {
    if (required) throw new Error(errorCode);
    return null;
  }
  if (typeof value !== "string" || Number.isNaN(Date.parse(value))) throw new Error(errorCode);
  return new Date(value).toISOString();
}

function normalizeLegacyRows(rows: unknown[]): unknown[] {
  return rows.map((value) => {
    if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error("support.import_payload_invalid");
    const row = { ...(value as Record<string, unknown>) };
    row.OriginalCreatedAt = normalizeDate(row.OriginalCreatedAt, "support.import_created_at_invalid", true);
    for (const field of optionalImportDateFields) row[field] = normalizeDate(row[field], "support.import_created_at_invalid", false);
    for (const field of optionalImportTextFields) {
      if (typeof row[field] === "string" && row[field].trim() === "") row[field] = null;
    }
    if (!Array.isArray(row.Messages)) throw new Error("support.import_message_count_invalid");
    row.Messages = row.Messages.map((message) => {
      if (!message || typeof message !== "object" || Array.isArray(message)) throw new Error("support.import_payload_invalid");
      const normalizedMessage = { ...(message as Record<string, unknown>) };
      if (typeof normalizedMessage.SenderExternalReference === "string" && normalizedMessage.SenderExternalReference.trim() === "") {
        normalizedMessage.SenderExternalReference = null;
      }
      normalizedMessage.OriginalCreatedAt = normalizeDate(normalizedMessage.OriginalCreatedAt, "support.import_message_created_at_invalid", true);
      return normalizedMessage;
    });
    return row;
  });
}

function parseLegacyFile(text: string, fileName: string): unknown[] {
  const trimmed = text.trim();
  if (!trimmed) throw new Error("support.import_file_empty");
  if (fileName.toLowerCase().endsWith(".csv")) {
    const lines = trimmed.split(/\r?\n/).filter(Boolean);
    const headers = parseDelimitedLine(lines[0] ?? "");
    try {
      return normalizeLegacyRows(lines.slice(1).map((line) => {
        const row = Object.fromEntries(parseDelimitedLine(line).map((value, index) => [headers[index] ?? `column_${index + 1}`, value]));
        for (const key of ["Messages", "messages"]) {
          if (typeof row[key] === "string" && row[key].trim()) row[key] = JSON.parse(row[key]);
        }
        return row;
      }));
    } catch (error) {
      if (error instanceof Error && error.message.startsWith("support.")) throw error;
      throw new Error("support.import_payload_invalid");
    }
  }
  try {
    if (fileName.toLowerCase().endsWith(".ndjson")) {
      return normalizeLegacyRows(trimmed.split(/\r?\n/).filter(Boolean).map((line) => JSON.parse(line)));
    }
    const parsed = JSON.parse(trimmed) as unknown;
    if (Array.isArray(parsed)) return normalizeLegacyRows(parsed);
    if (parsed && typeof parsed === "object" && Array.isArray((parsed as { rows?: unknown[] }).rows)) {
      return normalizeLegacyRows((parsed as { rows: unknown[] }).rows);
    }
  } catch (error) {
    if (error instanceof Error && error.message.startsWith("support.")) throw error;
    throw new Error("support.import_payload_invalid");
  }
  throw new Error("support.import_payload_invalid");
}

const importIssueLabels: Record<string, string> = {
  "support.import_unknown_requester": "labels.importIssues.unknownRequester",
  "support.import_historical_sla_unknown": "labels.importIssues.historicalSlaUnknown",
  "support.import_agent_unmapped": "labels.importIssues.agentUnmapped",
  "support.import_row_reference_invalid": "labels.importIssues.rowReferenceInvalid",
  "support.import_external_case_id_invalid": "labels.importIssues.externalCaseIdInvalid",
  "support.import_subject_invalid": "labels.importIssues.subjectInvalid",
  "support.import_state_invalid": "labels.importIssues.stateInvalid",
  "support.import_priority_invalid": "labels.importIssues.priorityInvalid",
  "support.import_severity_invalid": "labels.importIssues.severityInvalid",
  "support.import_channel_invalid": "labels.importIssues.channelInvalid",
  "support.import_created_at_invalid": "labels.importIssues.createdAtInvalid",
  "support.import_waiting_on_requires_open_state": "labels.importIssues.waitingOnRequiresOpen",
  "support.import_message_count_invalid": "labels.importIssues.messageCountInvalid",
  "support.import_message_reference_invalid": "labels.importIssues.messageReferenceInvalid",
  "support.import_message_text_invalid": "labels.importIssues.messageTextInvalid",
  "support.import_message_visibility_invalid": "labels.importIssues.messageVisibilityInvalid",
  "support.import_message_created_at_invalid": "labels.importIssues.messageCreatedAtInvalid"
};

export function SupportAdminPage(): React.JSX.Element {
  const { t } = useTranslation("support");
  const { legalEntityId, canManageSettings, canManagePrivacy, canImport } = useSupportAccess();

  const identitiesQuery = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.externalIdentities(),
    queryFn: () => supportApi.listExternalIdentities()
  });

  const casesQuery = useQuery({
    queryKey: ["support", "admin-cases"],
    queryFn: async () => (await supportApi.listCases(undefined, 1, 50)).items,
    enabled: canManagePrivacy
  });

  const scopesQuery = useQuery({
    queryKey: SUPPORT_QUERY_KEYS.portalScopes(),
    queryFn: () => supportApi.listPortalAccessScopes(),
    enabled: canManageSettings
  });

  const [identityChannel, setIdentityChannel] = useState("WhatsApp");
  const [identityAddress, setIdentityAddress] = useState("");
  const [identityName, setIdentityName] = useState("");
  const [linkIdentityId, setLinkIdentityId] = useState("");
  const [linkPartyId, setLinkPartyId] = useState("");
  const [linkReason, setLinkReason] = useState("");

  const [scopeIdentityId, setScopeIdentityId] = useState("");
  const [scopePartyId, setScopePartyId] = useState("");
  const [scopeRole, setScopeRole] = useState<"Requester" | "AccountAdmin">("Requester");
  const [scopeReason, setScopeReason] = useState("");

  const [privacyCaseId, setPrivacyCaseId] = useState("");
  const [privacyReason, setPrivacyReason] = useState("");
  const [legalHoldEnabled, setLegalHoldEnabled] = useState("true");
  const [redactConfirmOpen, setRedactConfirmOpen] = useState(false);

  const [sourceSystem, setSourceSystem] = useState("zendesk");
  const [batchRef, setBatchRef] = useState("BATCH-001");
  const [legacyRowsJson, setLegacyRowsJson] = useState("[]");
  const [importFileName, setImportFileName] = useState("");
  const [advancedImportOpen, setAdvancedImportOpen] = useState(false);
  const [importBatch, setImportBatch] = useState<SupportLegacyImportBatchView | null>(null);
  const [importReconciliation, setImportReconciliation] = useState<SupportLegacyImportReconciliationView | null>(null);
  const importRevisionRef = useRef(0);

  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const invalidateImportState = () => {
    importRevisionRef.current += 1;
    setImportBatch(null);
    setImportReconciliation(null);
  };

  const handleResolveIdentity = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setFeedback(null);
    try {
      const created = await supportApi.resolveExternalIdentity({
        channel: identityChannel,
        address: identityAddress.trim(),
        displayName: identityName.trim() || null
      });
      setLinkIdentityId(created.id);
      setIdentityAddress("");
      setIdentityName("");
      void identitiesQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.statusUpdated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleLinkIdentity = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!linkIdentityId || !linkPartyId || !linkReason.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.linkExternalIdentity(linkIdentityId, {
        partyId: linkPartyId,
        reason: linkReason.trim()
      });
      void identitiesQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.identityLinked") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleGrantScope = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!scopeIdentityId || !scopePartyId || !scopeReason.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.grantPortalAccessScope({
        externalIdentityId: scopeIdentityId,
        partyId: scopePartyId,
        role: scopeRole,
        reason: scopeReason.trim()
      });
      setScopeReason("");
      void scopesQuery.refetch();
      setFeedback({ tone: "success", text: t("messages.statusUpdated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleLegalHold = async () => {
    if (!privacyCaseId.trim() || !privacyReason.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.setLegalHold(privacyCaseId.trim(), legalHoldEnabled === "true", privacyReason.trim());
      setFeedback({ tone: "success", text: t("messages.legalHoldUpdated") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handleRedact = async () => {
    if (!privacyCaseId.trim() || !privacyReason.trim()) return;
    setPending(true);
    setFeedback(null);
    try {
      await supportApi.redactCase(privacyCaseId.trim(), privacyReason.trim());
      setFeedback({ tone: "success", text: t("messages.redacted") });
      setRedactConfirmOpen(false);
    } catch (err) {
      // Close the confirmation surface after a rejected privacy action so the
      // authoritative fail-closed reason remains visible to the administrator.
      setRedactConfirmOpen(false);
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  const handlePreviewImport = async () => {
    invalidateImportState();
    const operationRevision = importRevisionRef.current;
    setPending(true);
    setFeedback(null);
    try {
      const rows = parseLegacyFile(legacyRowsJson, importFileName || "legacy.json");
      const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(legacyRowsJson));
      const fileSha256 = Array.from(new Uint8Array(digest))
        .map((b) => b.toString(16).padStart(2, "0"))
        .join("");
      const batch = await supportApi.previewLegacyImport({
        legalEntityId,
        sourceSystem: sourceSystem.trim(),
        batchReference: batchRef.trim(),
        fileSha256,
        rows
      });
      if (operationRevision === importRevisionRef.current) setImportBatch(batch);
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    } finally {
      setPending(false);
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-admin-page">
      <PageHeader title={t("tabs.admin")} subtitle={t("moduleName")} help={buildSupportHelp(t, "admin")} />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(320px, 1fr))", gap: "1.25rem" }}>
        <Surface title={t("actions.resolveIdentity")}>
          <form onSubmit={(e) => void handleResolveIdentity(e)} style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
            <Select
              label={t("labels.channel")}
              selectedKey={identityChannel}
              onSelectionChange={(k) => k && setIdentityChannel(String(k))}
              options={[
                { id: "WhatsApp", label: t("channels.WhatsApp") },
                { id: "Email", label: t("channels.Email") },
                { id: "Phone", label: t("channels.Phone") },
                { id: "Portal", label: t("channels.Portal") }
              ]}
            />
            <TextField label={t("labels.phoneNumber")} value={identityAddress} onChange={setIdentityAddress} inputDir="ltr" isRequired />
            <TextField label={t("labels.title")} value={identityName} onChange={setIdentityName} />
            <Button variant="primary" type="submit" isLoading={pending}>{t("actions.resolveIdentity")}</Button>
          </form>
        </Surface>

        <Surface title={t("actions.linkIdentity")}>
          <form onSubmit={(e) => void handleLinkIdentity(e)} style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
            <Select
              label={t("actions.resolveIdentity")}
              selectedKey={linkIdentityId}
              onSelectionChange={(k) => k && setLinkIdentityId(String(k))}
              options={(identitiesQuery.data ?? []).map((id) => ({
                id: id.id,
                label: `${id.channel}: ${id.normalizedAddress}`
              }))}
            />
            <PartyPicker label={t("labels.customer")} value={linkPartyId} onChange={(id) => setLinkPartyId(id ?? "")} />
            <TextField label={t("labels.reason")} value={linkReason} onChange={setLinkReason} isRequired />
            <Button variant="primary" type="submit" isLoading={pending}>{t("actions.linkIdentity")}</Button>
          </form>
        </Surface>
      </div>

      {canManageSettings && (
        <Surface title={t("actions.grantPortalScope")}>
          <form onSubmit={(e) => void handleGrantScope(e)} style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: "0.75rem", marginBottom: "1rem", alignItems: "end" }}>
            <Select
              label={t("extraLabels.externalIdentity")}
              selectedKey={scopeIdentityId}
              onSelectionChange={(k) => k && setScopeIdentityId(String(k))}
              options={(identitiesQuery.data ?? []).map((id) => ({
                id: id.id,
                label: `${id.channel}: ${id.displayName ?? id.normalizedAddress}`
              }))}
            />
            <PartyPicker label={t("labels.customer")} value={scopePartyId} onChange={(id) => setScopePartyId(id ?? "")} />
            <Select
              label={t("extraLabels.portalRole")}
              selectedKey={scopeRole}
              onSelectionChange={(k) => k && setScopeRole(String(k) as "Requester" | "AccountAdmin")}
              options={[
                { id: "Requester", label: "Requester" },
                { id: "AccountAdmin", label: "AccountAdmin" }
              ]}
            />
            <TextField label={t("labels.reason")} value={scopeReason} onChange={setScopeReason} isRequired />
            <Button variant="primary" type="submit" isLoading={pending}>{t("actions.grantPortalScope")}</Button>
          </form>
          {(scopesQuery.data ?? []).length === 0 ? (
            <EmptyState title={t("labels.noData")} />
          ) : (
            <Table aria-label={t("actions.grantPortalScope")}>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("labels.status")}</TableHead>
                  <TableHead>{t("labels.customer")}</TableHead>
                  <TableHead>{t("labels.status")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {(scopesQuery.data ?? []).map((s) => (
                  <TableRow key={s.id}>
                    <TableCell>{s.role}</TableCell>
                    <TableCell><BidiText>{s.partyId}</BidiText></TableCell>
                    <TableCell>
                      <StatusBadge size="small" intent={s.active ? "success" : "neutral"} label={s.active ? t("presence.Available") : t("presence.Offline")} />
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </Surface>
      )}

      {canManagePrivacy && (
        <Surface title={t("actions.toggleLegalHold")}>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.75rem", marginBottom: "0.75rem" }}>
            <Select
              label={t("labels.caseNumber")}
              selectedKey={privacyCaseId}
              onSelectionChange={(k) => setPrivacyCaseId(k ? String(k) : "")}
                options={(casesQuery.data ?? []).map((c) => ({
                id: c.id,
                label: `${c.number} — ${c.subject}`
              }))}
            />
            <Select
              label={t("actions.toggleLegalHold")}
              selectedKey={legalHoldEnabled}
              onSelectionChange={(k) => k && setLegalHoldEnabled(String(k))}
              options={[
                { id: "true", label: t("labels.legalHoldActiveOption") },
                { id: "false", label: t("labels.legalHoldRelease") }
              ]}
            />
            <TextField label={t("labels.reason")} value={privacyReason} onChange={setPrivacyReason} />
          </div>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <Button variant="secondary" isLoading={pending} onPress={() => void handleLegalHold()}>
              {t("actions.toggleLegalHold")}
            </Button>
            <Button
              variant="danger"
              isLoading={pending}
              onPress={() => setRedactConfirmOpen(true)}
              isDisabled={!privacyCaseId.trim() || !privacyReason.trim()}
            >
              {t("actions.redactCase")}
            </Button>
          </div>
        </Surface>
      )}

      {canImport && (
        <Surface title={t("labels.sourceSystem")}>
          <div style={{ display: "flex", gap: "0.75rem", flexWrap: "wrap", marginBottom: "0.75rem" }}>
            <strong>{t("labels.importStepSource")}</strong>
            <span style={{ color: "#486581" }}>{t("labels.uploadImportFile")}</span>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))", gap: "0.75rem", marginBottom: "0.75rem" }}>
            <TextField label={t("labels.sourceSystem")} value={sourceSystem} onChange={(value) => { invalidateImportState(); setSourceSystem(value); }} inputDir="ltr" />
            <TextField label={t("labels.batchReference")} value={batchRef} onChange={(value) => { invalidateImportState(); setBatchRef(value); }} inputDir="ltr" />
            <label style={{ display: "flex", flexDirection: "column", gap: "0.35rem", fontWeight: 700 }}>
              <span>{t("labels.uploadImportFile")}</span>
              <input type="file" accept=".json,.ndjson,.csv" onChange={(e) => {
                const file = e.target.files?.[0];
                if (!file) return;
                invalidateImportState();
                setImportFileName(file.name);
                const fileRevision = importRevisionRef.current;
                void file.text().then((text) => {
                  if (fileRevision === importRevisionRef.current) setLegacyRowsJson(text);
                }).catch((err: unknown) => {
                  if (fileRevision === importRevisionRef.current) setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                });
              }} />
              {importFileName && <small style={{ color: "#486581" }}>{importFileName}</small>}
            </label>
          </div>
          <details open={advancedImportOpen} onToggle={(e) => setAdvancedImportOpen(e.currentTarget.open)}>
            <summary style={{ cursor: "pointer", fontWeight: 700 }}>{t("labels.advancedImport")}</summary>
            <div style={{ marginTop: "0.75rem" }}>
              <TextArea
                label={t("labels.legacyPayload")}
                value={legacyRowsJson}
                onChange={(value) => { invalidateImportState(); setLegacyRowsJson(value); }}
                rows={3}
              />
            </div>
          </details>
          <div style={{ display: "flex", gap: "0.5rem", marginTop: "0.75rem", flexWrap: "wrap" }}>
            <Button variant="primary" isLoading={pending} onPress={() => void handlePreviewImport()}>
              {t("labels.importStepReview")}
            </Button>
            {importBatch && (
              <>
                <div data-testid="legacy-import-preview" style={{ overflowX: "auto", marginTop: "0.75rem", width: "100%" }}>
                  <Table aria-label={t("labels.importStepReview")}>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("labels.rowReference")}</TableHead>
                        <TableHead>{t("labels.externalCaseId")}</TableHead>
                        <TableHead>{t("labels.status")}</TableHead>
                        <TableHead>{t("labels.validationIssues")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {importBatch.rows.map((row) => (
                        <TableRow key={row.rowReference} data-testid={`legacy-import-row-${row.rowReference}`}>
                          <TableCell><BidiText>{row.rowReference}</BidiText></TableCell>
                          <TableCell><BidiText>{row.externalCaseId}</BidiText></TableCell>
                          <TableCell>{row.status}</TableCell>
                          <TableCell>
                            {row.issues.length === 0
                              ? t("labels.noValidationIssues")
                              : row.issues.map((issue) => t((importIssueLabels[issue] ?? "labels.importValidationIssue") as never)).join("، ")}
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
                <Button
                  variant="secondary"
                  isLoading={pending}
                  data-testid="legacy-validate-btn"
                  onPress={async () => {
                    const operationRevision = importRevisionRef.current;
                    setPending(true);
                    setFeedback(null);
                    try {
                      const batch = await supportApi.validateLegacyImport(importBatch.batchId);
                      if (operationRevision === importRevisionRef.current) {
                        setImportReconciliation(null);
                        setImportBatch(batch);
                      }
                    } catch (err) {
                      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                    } finally {
                      setPending(false);
                    }
                  }}
                >
                  {t("labels.validateImport")}
                </Button>
                <Button
                  variant="primary"
                  isLoading={pending}
                  data-testid="legacy-commit-btn"
                  onPress={async () => {
                    const operationRevision = importRevisionRef.current;
                    setPending(true);
                    setFeedback(null);
                    try {
                      const batch = await supportApi.commitLegacyImport(importBatch.batchId);
                      if (operationRevision === importRevisionRef.current) {
                        setImportReconciliation(null);
                        setImportBatch(batch);
                      }
                    } catch (err) {
                      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                    } finally {
                      setPending(false);
                    }
                  }}
                >
                  {t("labels.commitImport")}
                </Button>
                <Button
                  variant="secondary"
                  isLoading={pending}
                  data-testid="legacy-reconcile-btn"
                  onPress={async () => {
                    const operationRevision = importRevisionRef.current;
                    setPending(true);
                    setFeedback(null);
                    try {
                      const reconciliation = await supportApi.reconcileLegacyImport(importBatch.batchId);
                      if (operationRevision === importRevisionRef.current) setImportReconciliation(reconciliation);
                    } catch (err) {
                      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
                    } finally {
                      setPending(false);
                    }
                  }}
                >
                  {t("labels.reconcileImport")}
                </Button>
              </>
            )}
          </div>
          {importReconciliation && (
            <div
              data-testid="legacy-import-reconciliation"
              data-source-system={importReconciliation.sourceSystem}
              data-batch-reference={importReconciliation.batchReference}
              data-source-cases={importReconciliation.sourceCases}
              data-imported={importReconciliation.imported}
              data-skipped={importReconciliation.skipped}
              data-errors={importReconciliation.errors}
              style={{ marginTop: "0.75rem", fontSize: "0.875rem" }}
            >
              <BidiText>{`${importReconciliation.sourceSystem} / ${importReconciliation.batchReference}: ${importReconciliation.imported} / ${importReconciliation.sourceCases}`}</BidiText>
            </div>
          )}
        </Surface>
      )}

      <ConfirmDialog
        isOpen={redactConfirmOpen}
        onOpenChange={setRedactConfirmOpen}
        title={t("actions.redactConfirmTitle")}
        description={t("actions.redactConfirmDescription")}
        confirmLabel={t("actions.redactCase")}
        cancelLabel={t("actions.cancel")}
        onConfirm={handleRedact}
        isPending={pending}
      />
    </div>
  );
}
