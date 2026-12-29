import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { usePartyList } from "../../directory/public.ts";
import { paymentApi } from "../../payments/public.ts";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { realEstateApi } from "../services/real-estate-api.ts";
import { useDevelopments, useInquiries, useOffers, useRealEstateMutations } from "../hooks/use-real-estate-queries.ts";
import { RealEstateMoney, useRealEstateEnumLabel, useRealEstateErrorMessage } from "./real-estate-badges.tsx";
import type { InquiryDto, PropertyUnitDto, ReservationSummaryDto } from "../types.ts";
import styles from "../real-estate.module.css";

export function CreateInquiryDialog({
  entityId,
  defaultDevelopmentId,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly defaultDevelopmentId?: string | undefined;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: devs } = useDevelopments(entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 50, status: "Active" });
  const { data: leads } = useQuery({
    queryKey: ["real-estate-crm-leads", entityId],
    queryFn: ({ signal }) => realEstateApi.listCrmLeads(entityId, signal),
    enabled: isOpen && Boolean(entityId)
  });
  const { data: opps } = useQuery({
    queryKey: ["real-estate-crm-opps", entityId],
    queryFn: ({ signal }) => realEstateApi.listCrmOpportunities(entityId, signal),
    enabled: isOpen && Boolean(entityId)
  });

  const [developmentId, setDevelopmentId] = useState(defaultDevelopmentId ?? "");
  const [customerPartyId, setCustomerPartyId] = useState("");
  const [crmLeadId, setCrmLeadId] = useState("");
  const [crmOpportunityId, setCrmOpportunityId] = useState("");
  const [channelCode, setChannelCode] = useState("Direct");
  const [sourceReference, setSourceReference] = useState("");
  const [notes, setNotes] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      setError(null);
      if (!developmentId && (defaultDevelopmentId || devs?.[0]?.id)) {
        setDevelopmentId(defaultDevelopmentId ?? devs?.[0]?.id ?? "");
      }
    }
  }, [isOpen, defaultDevelopmentId, devs, developmentId]);

  const handleSubmit = async () => {
    setError(null);
    if (!developmentId) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.createInquiry.mutateAsync({
        body: {
          developmentId,
          customerPartyId: customerPartyId || null,
          channelCode,
          sourceReference: sourceReference.trim() || null,
          notes: notes.trim() || null,
          crmLeadId: crmLeadId || null,
          crmOpportunityId: crmOpportunityId || null
        }
      });
      setSourceReference("");
      setNotes("");
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.createInquiry")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.createInquiry.isPending} onPress={handleSubmit}>{t("actions.createInquiry")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <div className={styles.grid2}>
          <Select
            label={t("fields.development")}
            selectedKey={developmentId || null}
            onSelectionChange={k => setDevelopmentId(String(k ?? ""))}
            options={(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))}
            isRequired
          />
          <Select
            label={t("fields.channelCode")}
            selectedKey={channelCode}
            onSelectionChange={k => setChannelCode(String(k ?? "Direct"))}
            options={["Direct", "Phone", "Broker", "Referral", "Website"].map(c => ({ id: c, label: enumLabel("channelCode", c) }))}
          />
          <Select
            label={t("fields.customer")}
            selectedKey={customerPartyId || "__none__"}
            onSelectionChange={k => setCustomerPartyId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))]}
          />
          <Select
            label={t("fields.crmLead")}
            selectedKey={crmLeadId || "__none__"}
            onSelectionChange={k => setCrmLeadId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(leads?.items ?? []).map(l => ({ id: l.id, label: l.displayName ?? l.title ?? l.contactName ?? l.id }))]}
          />
          <Select
            label={t("fields.crmOpportunity")}
            selectedKey={crmOpportunityId || "__none__"}
            onSelectionChange={k => setCrmOpportunityId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(opps?.items ?? []).map(o => ({ id: o.id, label: o.title ?? o.name ?? o.id }))]}
          />
          <TextField label={t("fields.sourceReference")} value={sourceReference} onChange={setSourceReference} />
        </div>
        <TextArea label={t("fields.notes")} value={notes} onChange={setNotes} rows={3} />
      </div>
    </Dialog>
  );
}

export function QualifyInquiryDialog({
  entityId,
  inquiry,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly inquiry: InquiryDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 50, status: "Active" });
  const [customerPartyId, setCustomerPartyId] = useState(inquiry.customerPartyId ?? "");
  const [notes, setNotes] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    try {
      await mutations.qualifyInquiry.mutateAsync({
        inquiryId: inquiry.id,
        body: { customerPartyId: customerPartyId || null, notes: notes.trim() || null }
      });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.qualifyInquiry")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.qualifyInquiry.isPending} onPress={handleSubmit}>{t("actions.qualifyInquiry")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <Select
          label={t("fields.customer")}
          selectedKey={customerPartyId || "__none__"}
          onSelectionChange={k => setCustomerPartyId(k === "__none__" ? "" : String(k ?? ""))}
          options={[{ id: "__none__", label: "—" }, ...(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))]}
        />
        <TextArea label={t("fields.notes")} value={notes} onChange={setNotes} rows={3} />
      </div>
    </Dialog>
  );
}

export function CloseInquiryDialog({
  entityId,
  inquiry,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly inquiry: InquiryDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!reason.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.closeInquiry.mutateAsync({ inquiryId: inquiry.id, body: { reason: reason.trim() } });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.closeInquiry")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.closeInquiry.isPending} onPress={handleSubmit}>{t("actions.closeInquiry")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <TextField label={t("fields.reason")} value={reason} onChange={setReason} isRequired />
      </div>
    </Dialog>
  );
}

export function ReserveOrHoldUnitDialog({
  entityId,
  mode,
  unit,
  defaultOfferId,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly mode: "hold" | "reserve";
  readonly unit: PropertyUnitDto;
  readonly defaultOfferId?: string | undefined;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: devs } = useDevelopments(entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 50, status: "Active" });
  const { data: offers } = useOffers(entityId, { developmentId: unit.developmentId, propertyRightId: unit.propertyRightId, page: 1, pageSize: 20 });
  const { data: inquiries } = useInquiries(entityId, { developmentId: unit.developmentId, page: 1, pageSize: 20 });

  const [customerPartyId, setCustomerPartyId] = useState("");
  const [offerId, setOfferId] = useState(defaultOfferId ?? "");
  const [inquiryId, setInquiryId] = useState("");
  const [holdMinutes, setHoldMinutes] = useState("60");
  const [sourceReference, setSourceReference] = useState("");
  const [error, setError] = useState<string | null>(null);

  const development = devs?.find(d => d.id === unit.developmentId);

  const handleSubmit = async () => {
    setError(null);
    if (!development) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      if (mode === "hold") {
        await mutations.createHold.mutateAsync({
          body: {
            developmentId: unit.developmentId,
            propertyRightIds: [unit.propertyRightId],
            customerPartyId: customerPartyId || null,
            holdMinutes: Math.max(5, Math.min(1440, Number(holdMinutes) || 60)),
            inquiryId: inquiryId || null,
            offerId: offerId || null,
            sourceReference: sourceReference.trim() || null,
            expectedDevelopmentVersion: development.version
          }
        });
      } else {
        await mutations.createReservation.mutateAsync({
          body: {
            developmentId: unit.developmentId,
            propertyRightIds: [unit.propertyRightId],
            customerPartyId: customerPartyId || null,
            inquiryId: inquiryId || null,
            offerId: offerId || null,
            sourceReference: sourceReference.trim() || null,
            expectedDevelopmentVersion: development.version
          }
        });
      }
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={mode === "hold" ? t("actions.createHold") : t("actions.createReservation")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button
            variant="primary"
            isDisabled={mutations.createHold.isPending || mutations.createReservation.isPending}
            onPress={handleSubmit}
          >
            {mode === "hold" ? t("actions.createHold") : t("actions.createReservation")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        {mode === "hold" && <Alert variant="info">{t("messages.holdExpiryNotice")}</Alert>}
        <div className={styles.grid2}>
          <TextField label={t("fields.unitCode")} value={unit.unitCode} isReadOnly inputDir="ltr" />
          <Select
            label={t("fields.customer")}
            selectedKey={customerPartyId || "__none__"}
            onSelectionChange={k => setCustomerPartyId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))]}
          />
          <Select
            label={t("fields.offer")}
            selectedKey={offerId || "__none__"}
            onSelectionChange={k => setOfferId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(offers?.items ?? []).map(o => ({ id: o.id, label: `v${o.currentRevision} — ${o.negotiatedPrice} ${o.currencyCode}` }))]}
          />
          <Select
            label={t("fields.inquiry")}
            selectedKey={inquiryId || "__none__"}
            onSelectionChange={k => setInquiryId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...(inquiries?.items ?? []).map(i => ({ id: i.id, label: `${enumLabel("channelCode", i.channelCode)} — ${i.sourceReference ?? i.createdAt.slice(0, 10)}` }))]}
          />
          {mode === "hold" && (
            <TextField label={t("fields.holdMinutes")} value={holdMinutes} onChange={setHoldMinutes} inputDir="ltr" />
          )}
          <TextField label={t("fields.sourceReference")} value={sourceReference} onChange={setSourceReference} />
        </div>
      </div>
    </Dialog>
  );
}

export function LinkDepositDialog({
  entityId,
  reservation,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly reservation: ReservationSummaryDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: payments } = useQuery({
    queryKey: ["real-estate-payments-lookup", entityId, reservation.customerPartyId],
    queryFn: () => paymentApi.listPayments({ legalEntityId: entityId, direction: "Incoming", state: "Completed", page: 1, pageSize: 50 }),
    enabled: isOpen && Boolean(entityId)
  });

  const [paymentId, setPaymentId] = useState("");
  const [error, setError] = useState<string | null>(null);

  const selectedPayment = payments?.items.find(p => p.id === paymentId);

  const handleSubmit = async () => {
    setError(null);
    if (!paymentId) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.linkReservationDeposit.mutateAsync({
        reservationId: reservation.id,
        body: { paymentId, expectedVersion: reservation.expectedVersion }
      });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.linkDeposit")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.linkReservationDeposit.isPending} onPress={handleSubmit}>{t("actions.linkDeposit")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <Alert variant="info">{t("messages.depositOptionalHint")}</Alert>
        <Select
          label={t("fields.depositPayment")}
          selectedKey={paymentId || null}
          onSelectionChange={k => setPaymentId(String(k ?? ""))}
          options={(payments?.items ?? []).map(p => ({
            id: p.id,
            label: `${p.number} — ${p.amount} ${p.currencyCode} (${p.paymentDate})`
          }))}
          isRequired
        />
        {selectedPayment && (
          <div className={styles.summaryStrip}>
            <div className={styles.summaryItem}>
              <span className={styles.summaryLabel}>{t("fields.depositAmount")}</span>
              <span className={styles.summaryValue}>
                <RealEstateMoney amount={Number(selectedPayment.amount)} currencyCode={selectedPayment.currencyCode} />
              </span>
            </div>
          </div>
        )}
      </div>
    </Dialog>
  );
}

export function ReservationActionDialog({
  entityId,
  mode,
  reservation,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly mode: "cancel" | "dispute";
  readonly reservation: ReservationSummaryDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const enumLabel = useRealEstateEnumLabel();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!reason.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      if (mode === "cancel") {
        await mutations.cancelReservation.mutateAsync({
          reservationId: reservation.id,
          body: { reason: reason.trim(), expectedVersion: reservation.expectedVersion }
        });
      } else {
        await mutations.disputeReservation.mutateAsync({
          reservationId: reservation.id,
          body: { reason: reason.trim(), expectedVersion: reservation.expectedVersion }
        });
      }
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={mode === "cancel" ? t("actions.cancelReservation") : t("actions.disputeReservation")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button
            variant={mode === "cancel" ? "danger" : "primary"}
            isDisabled={mutations.cancelReservation.isPending || mutations.disputeReservation.isPending}
            onPress={handleSubmit}
          >
            {mode === "cancel" ? t("actions.cancelReservation") : t("actions.disputeReservation")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <TextField label={t("fields.reason")} value={reason} onChange={setReason} isRequired />
      </div>
    </Dialog>
  );
}
