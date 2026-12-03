import React, { useState } from "react";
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

function parseLegacyFile(text: string, fileName: string): unknown[] {
  const trimmed = text.trim();
  if (!trimmed) throw new Error("support.import_file_empty");
  if (fileName.toLowerCase().endsWith(".csv")) {
    const lines = trimmed.split(/\r?\n/).filter(Boolean);
    const headers = parseDelimitedLine(lines[0] ?? "");
    return lines.slice(1).map((line) => {
      const row = Object.fromEntries(parseDelimitedLine(line).map((value, index) => [headers[index] ?? `column_${index + 1}`, value]));
      for (const key of ["Messages", "messages"]) {
        if (typeof row[key] === "string" && row[key].trim()) row[key] = JSON.parse(row[key]);
      }
      return row;
    });
  }
  if (fileName.toLowerCase().endsWith(".ndjson")) return trimmed.split(/\r?\n/).filter(Boolean).map((line) => JSON.parse(line));
  const parsed = JSON.parse(trimmed) as unknown;
  if (Array.isArray(parsed)) return parsed;
  if (parsed && typeof parsed === "object" && Array.isArray((parsed as { rows?: unknown[] }).rows)) return (parsed as { rows: unknown[] }).rows;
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

  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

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
      setImportBatch(batch);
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
            <TextField label={t("labels.sourceSystem")} value={sourceSystem} onChange={setSourceSystem} inputDir="ltr" />
            <TextField label={t("labels.batchReference")} value={batchRef} onChange={setBatchRef} inputDir="ltr" />
            <label style={{ display: "flex", flexDirection: "column", gap: "0.35rem", fontWeight: 700 }}>
              <span>{t("labels.uploadImportFile")}</span>
              <input type="file" accept=".json,.ndjson,.csv" onChange={(e) => {
                const file = e.target.files?.[0];
                if (!file) return;
                setImportFileName(file.name);
                void file.text().then((text) => setLegacyRowsJson(text));
              }} />
              {importFileName && <small style={{ color: "#486581" }}>{importFileName}</small>}
            </label>
          </div>
          <details open={advancedImportOpen} onToggle={(e) => setAdvancedImportOpen(e.currentTarget.open)}>
            <summary style={{ cursor: "pointer", fontWeight: 700 }}>{t("labels.advancedImport")}</summary>
            <div style={{ marginTop: "0.75rem" }}>
              <TextArea label={t("labels.legacyPayload")} value={legacyRowsJson} onChange={setLegacyRowsJson} rows={3} />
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
                  onPress={async () => setImportBatch(await supportApi.validateLegacyImport(importBatch.batchId))}
                >
                  {t("labels.validateImport")}
                </Button>
                <Button
                  variant="primary"
                  isLoading={pending}
                  data-testid="legacy-commit-btn"
                  onPress={async () => setImportBatch(await supportApi.commitLegacyImport(importBatch.batchId))}
                >
                  {t("labels.commitImport")}
                </Button>
                <Button
                  variant="secondary"
                  isLoading={pending}
                  data-testid="legacy-reconcile-btn"
                  onPress={async () => setImportReconciliation(await supportApi.reconcileLegacyImport(importBatch.batchId))}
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
