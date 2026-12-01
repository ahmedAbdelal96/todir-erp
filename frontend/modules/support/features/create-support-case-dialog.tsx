import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { PartyPicker } from "../../directory/public.ts";
import { useCreateSupportCase } from "../hooks/use-support-queries.ts";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import { mapSupportError } from "../utils.ts";
import type { SupportChannel, SupportPriority, SupportSeverity } from "../types.ts";

export interface CreateSupportCaseDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly onCreated?: (caseId: string) => void;
}

const CHANNELS: readonly SupportChannel[] = ["Manual", "Phone", "Email", "WhatsApp", "Portal", "Chat"];
const PRIORITIES: readonly SupportPriority[] = ["Low", "Normal", "High", "Urgent"];
const SEVERITIES: readonly SupportSeverity[] = ["Minor", "Normal", "Major", "Critical"];

export function CreateSupportCaseDialog({
  isOpen,
  onClose,
  onCreated
}: CreateSupportCaseDialogProps): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const { legalEntityId } = useSupportAccess();
  const createCase = useCreateSupportCase();

  const [customerPartyId, setCustomerPartyId] = useState<string>("");
  const [subject, setSubject] = useState("");
  const [description, setDescription] = useState("");
  const [channel, setChannel] = useState<SupportChannel>("Phone");
  const [priority, setPriority] = useState<SupportPriority>("Normal");
  const [severity, setSeverity] = useState<SupportSeverity>("Normal");
  const [errorText, setErrorText] = useState<string | null>(null);

  const resetAndClose = () => {
    setSubject("");
    setDescription("");
    setCustomerPartyId("");
    setChannel("Phone");
    setPriority("Normal");
    setSeverity("Normal");
    setErrorText(null);
    onClose();
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subject.trim() || !description.trim() || !legalEntityId) {
      setErrorText(t("labels.errorGeneric"));
      return;
    }
    setErrorText(null);
    try {
      const created = (await createCase.mutateAsync({
        legalEntityId,
        customerPartyId: customerPartyId || null,
        subject: subject.trim(),
        description: description.trim(),
        channel,
        priority,
        severity
      })) as { case: { id: string } };
      resetAndClose();
      onCreated?.(created.case.id);
    } catch (err) {
      setErrorText(mapSupportError(err, t));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={resetAndClose}
      title={t("actions.newCase")}
      size="medium"
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={resetAndClose} isDisabled={createCase.isPending}>
            {t("actions.cancel")}
          </Button>
          <Button
            variant="primary"
            type="submit"
            form="create-support-case-form"
            isLoading={createCase.isPending}
          >
            {t("actions.newCase")}
          </Button>
        </div>
      }
    >
      <form
        id="create-support-case-form"
        onSubmit={(e) => void handleSubmit(e)}
        style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
      >
        {errorText && <Alert variant="danger">{errorText}</Alert>}

        <PartyPicker
          label={t("labels.customer")}
          value={customerPartyId}
          onChange={(id) => setCustomerPartyId(id ?? "")}
        />

        <TextField
          label={t("labels.subject")}
          value={subject}
          onChange={setSubject}
          isRequired
          placeholder={t("labels.subject")}
        />

        <TextArea
          label={t("labels.description")}
          value={description}
          onChange={setDescription}
          isRequired
          rows={4}
          placeholder={t("labels.description")}
        />

        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(160px, 1fr))", gap: "0.75rem" }}>
          <Select
            label={t("labels.channel")}
            selectedKey={channel}
            onSelectionChange={(k) => k && setChannel(String(k) as SupportChannel)}
            options={CHANNELS.map((c) => ({ id: c, label: t(`channels.${c}`) }))}
          />
          <Select
            label={t("labels.priority")}
            selectedKey={priority}
            onSelectionChange={(k) => k && setPriority(String(k) as SupportPriority)}
            options={PRIORITIES.map((p) => ({ id: p, label: t(`priorities.${p}`) }))}
          />
          <Select
            label={t("labels.severity")}
            selectedKey={severity}
            onSelectionChange={(k) => k && setSeverity(String(k) as SupportSeverity)}
            options={SEVERITIES.map((s) => ({ id: s, label: t(`severities.${s}`) }))}
          />
        </div>
      </form>
    </Dialog>
  );
}
