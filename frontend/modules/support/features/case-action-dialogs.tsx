import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { supportApi } from "../services/support-api.ts";
import { mapSupportError } from "../utils.ts";
import type { SupportChannel } from "../types.ts";

interface BaseModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly caseId: string;
  readonly onSuccess: () => void;
}

export function ResolveCaseDialog({ isOpen, onClose, caseId, onSuccess }: BaseModalProps): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [resolutionCode, setResolutionCode] = useState("SOLVED");
  const [resolutionNotes, setResolutionNotes] = useState("");
  const [publicResolution, setPublicResolution] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      await supportApi.changeStatus(caseId, {
        status: "Resolved",
        reason: "agent_resolved",
        resolutionCode: resolutionCode.trim() || "SOLVED",
        resolutionNotes: resolutionNotes.trim() || null,
        publicResolution: publicResolution.trim() || null
      });
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.resolveCase")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="resolve-case-form" isLoading={pending}>{t("actions.resolveCase")}</Button>
        </div>
      }
    >
      <form id="resolve-case-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        <TextField label={t("labels.resolutionCode")} value={resolutionCode} onChange={setResolutionCode} isRequired />
        <TextArea label={t("labels.publicResolution")} value={publicResolution} onChange={setPublicResolution} rows={3} />
        <TextArea label={t("labels.resolutionNotes")} value={resolutionNotes} onChange={setResolutionNotes} rows={2} />
      </form>
    </Dialog>
  );
}

export function WaitingOnDialog({ isOpen, onClose, caseId, onSuccess }: BaseModalProps): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [waitingOn, setWaitingOn] = useState("Customer");
  const [reason, setReason] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      await supportApi.changeStatus(caseId, {
        status: "Open",
        waitingOn,
        reason: reason.trim() || waitingOn
      });
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.setWaiting")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="waiting-case-form" isLoading={pending}>{t("actions.save")}</Button>
        </div>
      }
    >
      <form id="waiting-case-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        <Select
          label={t("labels.waitingOn")}
          selectedKey={waitingOn}
          onSelectionChange={(k) => k && setWaitingOn(String(k))}
          options={[
            { id: "Customer", label: t("waitingOn.Customer") },
            { id: "InternalTeam", label: t("waitingOn.InternalTeam") },
            { id: "ThirdParty", label: t("waitingOn.ThirdParty") },
            { id: "None", label: t("waitingOn.None") }
          ]}
        />
        <TextField label={t("labels.reason")} value={reason} onChange={setReason} />
      </form>
    </Dialog>
  );
}

export function HandoffDialog({
  isOpen,
  onClose,
  caseId,
  legalEntityId,
  customerPartyId,
  onSuccess
}: BaseModalProps & { readonly legalEntityId: string; readonly customerPartyId?: string | null }): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [capability, setCapability] = useState("service");
  const [requestType, setRequestType] = useState("field_service");
  const [salesOrderId, setSalesOrderId] = useState("");
  const [salesLineId, setSalesLineId] = useState("");
  const [returnQuantity, setReturnQuantity] = useState("1");
  const [paymentId, setPaymentId] = useState("");
  const [refundAmount, setRefundAmount] = useState("");
  const [currencyCode, setCurrencyCode] = useState("EGP");
  const [notes, setNotes] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      const contextObj: Record<string, unknown> = {
        legalEntityId,
        customerPartyId: customerPartyId ?? undefined,
        reason: notes.trim() || requestType
      };
      if (capability === "returns") {
        contextObj.salesOrderId = salesOrderId.trim();
        contextObj.salesOrderLineId = salesLineId.trim();
        contextObj.quantity = Number(returnQuantity) || 1;
      } else if (capability === "refunds") {
        contextObj.paymentId = paymentId.trim();
        contextObj.amount = Number(refundAmount) || 0;
        contextObj.currencyCode = currencyCode.trim() || "EGP";
      }
      await supportApi.createHandoff(caseId, {
        targetCapability: capability,
        requestType: requestType.trim() || capability,
        contextJson: JSON.stringify(contextObj)
      });
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.createHandoff")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="handoff-form" isLoading={pending}>{t("actions.createHandoff")}</Button>
        </div>
      }
    >
      <form id="handoff-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        <Alert variant="info">{t("labels.handoffDisclaimer")}</Alert>
        <Select
          label={t("labels.targetCapability")}
          selectedKey={capability}
          onSelectionChange={(k) => {
            if (!k) return;
            const val = String(k);
            setCapability(val);
            setRequestType(
              val === "service"
                ? "field_service"
                : val === "quality"
                  ? "customer_complaint"
                  : val === "returns"
                    ? "sales_return"
                    : val === "refunds"
                      ? "refund_review"
                      : "commercial_referral"
            );
          }}
          options={[
            { id: "service", label: t("handoffCapabilities.service") },
            { id: "quality", label: t("handoffCapabilities.quality") },
            { id: "returns", label: t("handoffCapabilities.returns") },
            { id: "refunds", label: t("handoffCapabilities.refunds") },
            { id: "crm", label: t("handoffCapabilities.crm") }
          ]}
        />
        <TextField label={t("labels.requestType")} value={requestType} onChange={setRequestType} isRequired />
        {capability === "returns" && (
          <>
            <TextField label={t("labels.salesOrderId")} value={salesOrderId} onChange={setSalesOrderId} isRequired />
            <TextField label={t("labels.salesLineId")} value={salesLineId} onChange={setSalesLineId} isRequired />
            <TextField label={t("labels.returnQuantity")} value={returnQuantity} onChange={setReturnQuantity} type="number" isRequired />
          </>
        )}
        {capability === "refunds" && (
          <>
            <TextField label={t("labels.paymentId")} value={paymentId} onChange={setPaymentId} isRequired />
            <div style={{ display: "grid", gridTemplateColumns: "1fr 120px", gap: "0.75rem" }}>
              <TextField label={t("labels.refundAmount")} value={refundAmount} onChange={setRefundAmount} type="number" isRequired />
              <TextField label={t("labels.currencyCode")} value={currencyCode} onChange={setCurrencyCode} isRequired />
            </div>
          </>
        )}
        <TextArea label={t("labels.reason")} value={notes} onChange={setNotes} rows={2} />
      </form>
    </Dialog>
  );
}

export function PhoneInteractionDialog({ isOpen, onClose, caseId, onSuccess }: BaseModalProps): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [direction, setDirection] = useState("Inbound");
  const [phoneNumber, setPhoneNumber] = useState("");
  const [durationSeconds, setDurationSeconds] = useState("120");
  const [outcome, setOutcome] = useState("Connected");
  const [notes, setNotes] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      await supportApi.addPhoneInteraction(caseId, {
        direction,
        phoneNumber: phoneNumber.trim(),
        startedAt: new Date().toISOString(),
        durationSeconds: Number(durationSeconds) || null,
        outcome: outcome.trim() || null,
        notes: notes.trim() || null
      });
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.logPhone")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="phone-log-form" isLoading={pending}>{t("actions.save")}</Button>
        </div>
      }
    >
      <form id="phone-log-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        <Select
          label={t("labels.phoneDirection")}
          selectedKey={direction}
          onSelectionChange={(k) => k && setDirection(String(k))}
          options={[
            { id: "Inbound", label: "Inbound" },
            { id: "Outbound", label: "Outbound" }
          ]}
        />
        <TextField label={t("labels.phoneNumber")} value={phoneNumber} onChange={setPhoneNumber} inputDir="ltr" isRequired />
        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField label={t("labels.phoneDuration")} value={durationSeconds} onChange={setDurationSeconds} type="number" />
          <TextField label={t("labels.phoneOutcome")} value={outcome} onChange={setOutcome} />
        </div>
        <TextArea label={t("labels.description")} value={notes} onChange={setNotes} rows={2} />
      </form>
    </Dialog>
  );
}

export function CaseReferenceDialog({ isOpen, onClose, caseId, onSuccess }: BaseModalProps): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [sourceModule, setSourceModule] = useState("sales");
  const [sourceType, setSourceType] = useState("SalesOrder");
  const [sourceId, setSourceId] = useState("");
  const [referenceLabel, setReferenceLabel] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      await supportApi.addReference(caseId, {
        sourceModule,
        sourceType: sourceType.trim(),
        sourceId: sourceId.trim(),
        ...(referenceLabel.trim() ? { referenceLabel: referenceLabel.trim() } : {})
      });
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.addReference")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="case-ref-form" isLoading={pending}>{t("actions.save")}</Button>
        </div>
      }
    >
      <form id="case-ref-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        <Select
          label={t("labels.sourceModule")}
          selectedKey={sourceModule}
          onSelectionChange={(k) => k && setSourceModule(String(k))}
          options={[
            { id: "sales", label: "Sales" },
            { id: "invoicing", label: "Invoicing" },
            { id: "inventory", label: "Inventory" },
            { id: "service", label: "Service" },
            { id: "quality", label: "Quality" },
            { id: "payments", label: "Payments" },
            { id: "crm", label: "CRM" }
          ]}
        />
        <TextField label={t("labels.sourceType")} value={sourceType} onChange={setSourceType} isRequired />
        <TextField label={t("labels.sourceId")} value={sourceId} onChange={setSourceId} inputDir="ltr" isRequired />
        <TextField label={t("labels.referenceLabel")} value={referenceLabel} onChange={setReferenceLabel} />
      </form>
    </Dialog>
  );
}

export function MergeSplitDialog({
  isOpen,
  mode,
  onClose,
  caseId,
  onSuccess
}: BaseModalProps & { readonly mode: "merge" | "split" }): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [targetCaseId, setTargetCaseId] = useState("");
  const [subject, setSubject] = useState("");
  const [description, setDescription] = useState("");
  const [channel, setChannel] = useState<SupportChannel>("Manual");
  const [reason, setReason] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setPending(true);
    setErr(null);
    try {
      if (mode === "merge") {
        await supportApi.mergeCase(caseId, targetCaseId.trim(), reason.trim());
      } else {
        await supportApi.splitCase(caseId, {
          subject: subject.trim(),
          description: description.trim(),
          channel,
          reason: reason.trim()
        });
      }
      onSuccess();
      onClose();
    } catch (error) {
      setErr(mapSupportError(error, t));
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={mode === "merge" ? t("actions.mergeCase") : t("actions.splitCase")}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          <Button variant="primary" type="submit" form="merge-split-form" isLoading={pending}>{t("actions.submit")}</Button>
        </div>
      }
    >
      <form id="merge-split-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        {mode === "merge" ? (
          <TextField label={t("labels.targetCaseId")} value={targetCaseId} onChange={setTargetCaseId} inputDir="ltr" isRequired />
        ) : (
          <>
            <TextField label={t("labels.subject")} value={subject} onChange={setSubject} isRequired />
            <TextArea label={t("labels.description")} value={description} onChange={setDescription} rows={3} isRequired />
            <Select
              label={t("labels.channel")}
              selectedKey={channel}
              onSelectionChange={(k) => k && setChannel(String(k) as SupportChannel)}
              options={(["Manual", "Phone", "Email", "WhatsApp", "Portal", "Chat"] as const).map((c) => ({
                id: c,
                label: t(`channels.${c}`)
              }))}
            />
          </>
        )}
        <TextField label={t("labels.reason")} value={reason} onChange={setReason} isRequired />
      </form>
    </Dialog>
  );
}
