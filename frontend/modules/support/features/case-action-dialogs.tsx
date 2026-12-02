import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Checkbox } from "../../../components/primitives/checkbox.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { supportApi } from "../services/support-api.ts";
import { mapSupportError, translateFulfillmentState } from "../utils.ts";
import type {
  LookupPaymentRefundEligibility,
  LookupSalesOrderReturnEligibility,
  PartyContextInfo,
  SupportChannel
} from "../types.ts";

function uniqueOptions(items: readonly { id: string; label: string }[]): { id: string; label: string }[] {
  const seen = new Set<string>();
  const out: { id: string; label: string }[] = [];
  for (const item of items) {
    if (!item.id || seen.has(item.id)) continue;
    seen.add(item.id);
    out.push(item);
  }
  return out;
}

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
  party,
  onSuccess
}: BaseModalProps & {
  readonly legalEntityId: string;
  readonly customerPartyId?: string | null;
  readonly party?: PartyContextInfo | null;
}): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [capability, setCapability] = useState<"service" | "quality" | "returns" | "refunds" | "crm">("service");
  const [selectedOrderId, setSelectedOrderId] = useState("");
  const [orderEligibility, setOrderEligibility] = useState<LookupSalesOrderReturnEligibility | null>(null);
  const [selectedLines, setSelectedLines] = useState<Record<string, string>>({});
  const [selectedPaymentId, setSelectedPaymentId] = useState("");
  const [paymentEligibility, setPaymentEligibility] = useState<LookupPaymentRefundEligibility | null>(null);
  const [refundAmount, setRefundAmount] = useState("");
  const [selectedEquipmentId, setSelectedEquipmentId] = useState("");
  const [selectedProductId, setSelectedProductId] = useState("");
  const [crmName, setCrmName] = useState("");
  const [crmEmail, setCrmEmail] = useState("");
  const [crmPhone, setCrmPhone] = useState("");
  const [notes, setNotes] = useState("");
  const [pendingHandoffId, setPendingHandoffId] = useState<string | null>(null);
  const [pendingOpKey, setPendingOpKey] = useState<string>(() => crypto.randomUUID());
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const draftStorageKey = `todir:support:handoff-draft:${caseId}`;
  const isLockedToPending = Boolean(pendingHandoffId);
  const handoffTitle = t(`handoff.titles.${capability}`);
  const submitLabel = isLockedToPending ? t("handoff.resumePending") : t(`handoff.submitActions.${capability}`);

  const clearDraft = () => {
    try {
      sessionStorage.removeItem(draftStorageKey);
    } catch {
      // ignore storage failure
    }
    setPendingHandoffId(null);
    setPendingOpKey(crypto.randomUUID());
    setErr(null);
  };

  useEffect(() => {
    if (!isOpen) return;
    setErr(null);
    try {
      const raw = sessionStorage.getItem(draftStorageKey);
      if (raw) {
        const parsed = JSON.parse(raw) as {
          capability?: "service" | "quality" | "returns" | "refunds" | "crm";
          pendingHandoffId?: string | null;
          pendingOpKey?: string;
          selectedOrderId?: string;
          selectedLines?: Record<string, string>;
          selectedPaymentId?: string;
          refundAmount?: string;
          selectedEquipmentId?: string;
          selectedProductId?: string;
          crmName?: string;
          crmEmail?: string;
          crmPhone?: string;
          notes?: string;
        };
        if (parsed.pendingOpKey) {
          if (parsed.capability) setCapability(parsed.capability);
          setPendingHandoffId(parsed.pendingHandoffId ?? null);
          setPendingOpKey(parsed.pendingOpKey);
          setSelectedOrderId(parsed.selectedOrderId ?? "");
          setSelectedLines(parsed.selectedLines ?? {});
          setSelectedPaymentId(parsed.selectedPaymentId ?? "");
          setRefundAmount(parsed.refundAmount ?? "");
          setSelectedEquipmentId(parsed.selectedEquipmentId ?? "");
          setSelectedProductId(parsed.selectedProductId ?? "");
          if (parsed.crmName !== undefined) setCrmName(parsed.crmName);
          if (parsed.crmEmail !== undefined) setCrmEmail(parsed.crmEmail);
          if (parsed.crmPhone !== undefined) setCrmPhone(parsed.crmPhone);
          setNotes(parsed.notes ?? "");
          return;
        }
      }
    } catch {
      // ignore corrupt draft
    }
    setCapability("service");
    setPendingHandoffId(null);
    setPendingOpKey(crypto.randomUUID());
    setSelectedOrderId("");
    setOrderEligibility(null);
    setSelectedLines({});
    setSelectedPaymentId("");
    setPaymentEligibility(null);
    setRefundAmount("");
    setNotes("");
  }, [isOpen, draftStorageKey]);

  useEffect(() => {
    if (!isOpen) return;
    if (!pendingHandoffId && !notes && !selectedOrderId && !selectedPaymentId && !refundAmount) return;
    try {
      sessionStorage.setItem(
        draftStorageKey,
        JSON.stringify({
          capability,
          pendingHandoffId,
          pendingOpKey,
          selectedOrderId,
          selectedLines,
          selectedPaymentId,
          refundAmount,
          selectedEquipmentId,
          selectedProductId,
          crmName,
          crmEmail,
          crmPhone,
          notes
        })
      );
    } catch {
      // ignore storage quota errors
    }
  }, [
    isOpen,
    draftStorageKey,
    capability,
    pendingHandoffId,
    pendingOpKey,
    selectedOrderId,
    selectedLines,
    selectedPaymentId,
    refundAmount,
    selectedEquipmentId,
    selectedProductId,
    crmName,
    crmEmail,
    crmPhone,
    notes
  ]);

  useEffect(() => {
    if (isOpen && party) {
      setCrmName(party.displayName);
      setCrmEmail(party.email ?? "");
      setCrmPhone(party.phone ?? "");
    }
  }, [isOpen, party]);

  const ordersQuery = useQuery({
    queryKey: ["support", "handoff-orders", legalEntityId, customerPartyId],
    queryFn: async () => {
      const orders = await supportApi.lookupSalesOrders(legalEntityId);
      return customerPartyId ? orders.filter((o) => o.partyId === customerPartyId) : orders;
    },
    enabled: isOpen && capability === "returns" && Boolean(legalEntityId),
    retry: false
  });

  const paymentsQuery = useQuery({
    queryKey: ["support", "handoff-payments", legalEntityId, customerPartyId],
    queryFn: async () => {
      const payments = await supportApi.lookupCustomerPayments(legalEntityId);
      return customerPartyId
        ? payments.filter((p) => (p.partyId ?? p.customerPartyId) === customerPartyId || !p.partyId)
        : payments;
    },
    enabled: isOpen && capability === "refunds" && Boolean(legalEntityId),
    retry: false
  });

  const equipmentQuery = useQuery({
    queryKey: ["support", "handoff-equipment", legalEntityId, customerPartyId],
    queryFn: () => supportApi.lookupInstalledBase(legalEntityId, customerPartyId!),
    enabled: isOpen && capability === "service" && Boolean(legalEntityId && customerPartyId),
    retry: false
  });

  const productsQuery = useQuery({
    queryKey: ["support", "handoff-products"],
    queryFn: () => supportApi.lookupProducts(),
    enabled: isOpen && capability === "quality",
    retry: false
  });

  useEffect(() => {
    if (!selectedOrderId || capability !== "returns") {
      setOrderEligibility(null);
      setSelectedLines({});
      return;
    }
    let cancelled = false;
    void supportApi.lookupSalesOrderReturnEligibility(legalEntityId, selectedOrderId).then((elig) => {
      if (!cancelled) {
        setOrderEligibility(elig);
        setSelectedLines({});
      }
    }).catch(() => {
      if (!cancelled) setOrderEligibility(null);
    });
    return () => { cancelled = true; };
  }, [selectedOrderId, capability, legalEntityId]);

  useEffect(() => {
    if (!selectedPaymentId || capability !== "refunds") {
      setPaymentEligibility(null);
      return;
    }
    let cancelled = false;
    void supportApi.lookupPaymentRefundEligibility(legalEntityId, selectedPaymentId).then((elig) => {
      if (!cancelled) {
        setPaymentEligibility(elig);
        if (elig.eligible) setRefundAmount(String(elig.remainingRefundableAmount));
      }
    }).catch(() => {
      if (!cancelled) setPaymentEligibility(null);
    });
    return () => { cancelled = true; };
  }, [selectedPaymentId, capability, legalEntityId]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErr(null);

    if (!customerPartyId && (capability === "returns" || capability === "refunds" || capability === "crm")) {
      setErr(t("customer360.unknownCustomerHint"));
      return;
    }

    const opKey = pendingOpKey;
    let requestType = "field_service";
    let contextObj: Record<string, unknown> = {
      legalEntityId,
      customerPartyId: customerPartyId ?? undefined,
      reason: notes.trim()
    };

    if (capability === "service") {
      requestType = "field_service";
      contextObj = {
        ...contextObj,
        installedBaseId: selectedEquipmentId || undefined
      };
    } else if (capability === "quality") {
      requestType = "customer_complaint";
      contextObj = {
        ...contextObj,
        productId: selectedProductId || undefined
      };
    } else if (capability === "returns") {
      requestType = "sales_return";
      if (!orderEligibility) {
        setErr(t("handoff.selectOrder"));
        return;
      }
      const chosenLines = orderEligibility.lines
        .filter((l) => selectedLines[l.lineId] !== undefined)
        .map((l) => {
          const qty = Number(selectedLines[l.lineId]);
          return { line: l, qty };
        });
      if (chosenLines.length === 0) {
        setErr(t("handoff.lineRequired"));
        return;
      }
      for (const item of chosenLines) {
        if (!item.line.eligible || !Number.isFinite(item.qty) || item.qty <= 0 || item.qty > item.line.remainingReturnableQuantity) {
          setErr(t("handoff.invalidQty"));
          return;
        }
      }
      if (!notes.trim()) {
        setErr(t("handoff.returnReason"));
        return;
      }
      contextObj = {
        legalEntityId: orderEligibility.legalEntityId,
        branchId: orderEligibility.branchId ?? null,
        customerPartyId: orderEligibility.partyId,
        sourceDocumentId: orderEligibility.orderId,
        sourceDocumentType: "SalesOrder",
        lines: chosenLines.map((item) => ({
          sourceLineId: item.line.lineId,
          productVariantId: item.line.productVariantId ?? null,
          quantity: item.qty,
          description: item.line.description,
          unitOfMeasureId: item.line.unitOfMeasureId ?? null,
          warehouseId: orderEligibility.warehouseId ?? null
        })),
        reason: notes.trim(),
        idempotencyKey: opKey
      };
    } else if (capability === "refunds") {
      requestType = "refund_review";
      if (!paymentEligibility) {
        setErr(t("handoff.selectPayment"));
        return;
      }
      if (!paymentEligibility.eligible) {
        setErr(t("handoff.paymentNotEligible"));
        return;
      }
      const parsedAmount = Number(refundAmount);
      if (!Number.isFinite(parsedAmount) || parsedAmount <= 0 || parsedAmount > paymentEligibility.remainingRefundableAmount) {
        setErr(t("handoff.invalidQty"));
        return;
      }
      if (!notes.trim()) {
        setErr(t("labels.reason"));
        return;
      }
      contextObj = {
        legalEntityId: paymentEligibility.legalEntityId,
        customerPartyId: paymentEligibility.partyId ?? customerPartyId,
        originalPaymentId: paymentEligibility.paymentId,
        paymentAccountId: paymentEligibility.paymentAccountId,
        amount: refundAmount.trim(),
        reasonCode: notes.trim().slice(0, 64),
        requestedDate: new Date().toISOString().slice(0, 10),
        idempotencyKey: opKey
      };
    } else if (capability === "crm") {
      requestType = "commercial_referral";
      if (!crmName.trim() || (!crmEmail.trim() && !crmPhone.trim()) || !notes.trim()) {
        setErr(t("labels.reason"));
        return;
      }
      contextObj = {
        legalEntityId,
        customerPartyId,
        displayName: crmName.trim(),
        email: crmEmail.trim() || null,
        phone: crmPhone.trim() || null,
        reason: notes.trim(),
        idempotencyKey: opKey
      };
    }

    setPending(true);
    try {
      if (pendingHandoffId) {
        await supportApi.executeHandoff(pendingHandoffId);
      } else {
        const created = await supportApi.createHandoff(caseId, {
          targetCapability: capability,
          requestType,
          contextJson: JSON.stringify(contextObj),
          idempotencyKey: opKey
        });
        setPendingHandoffId(created.id);
        await supportApi.executeHandoff(created.id);
      }
      try {
        sessionStorage.removeItem(draftStorageKey);
      } catch {
        // ignore storage failure
      }
      setPendingHandoffId(null);
      setPendingOpKey(crypto.randomUUID());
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
      title={handoffTitle}
      footer={
        <div style={{ display: "flex", gap: "0.75rem", justifyContent: "flex-end", flexWrap: "wrap" }}>
          <Button variant="secondary" onPress={onClose} isDisabled={pending}>{t("actions.cancel")}</Button>
          {isLockedToPending && (
            <Button variant="secondary" onPress={clearDraft} isDisabled={pending}>
              {t("handoff.discardAndNew")}
            </Button>
          )}
          <Button variant="primary" type="submit" form="handoff-form" isLoading={pending}>
            {submitLabel}
          </Button>
        </div>
      }
    >
      <form id="handoff-form" onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "0.85rem" }}>
        {err && <Alert variant="danger">{err}</Alert>}
        {isLockedToPending && <Alert variant="warning">{t("handoff.pendingLockedNotice")}</Alert>}
        <Alert variant="info">{t("labels.handoffDisclaimer")}</Alert>
        <fieldset disabled={isLockedToPending} style={{ border: "none", padding: 0, margin: 0, display: "flex", flexDirection: "column", gap: "0.85rem" }}>

        <Select
          label={t("labels.targetCapability")}
          selectedKey={capability}
          isDisabled={isLockedToPending}
          onSelectionChange={(k) => {
            if (!k || isLockedToPending) return;
            setCapability(String(k) as typeof capability);
            setErr(null);
          }}
          options={[
            { id: "service", label: t("handoffCapabilities.service") },
            { id: "quality", label: t("handoffCapabilities.quality") },
            { id: "returns", label: t("handoffCapabilities.returns") },
            { id: "refunds", label: t("handoffCapabilities.refunds") },
            { id: "crm", label: t("handoffCapabilities.crm") }
          ]}
        />

        {capability === "quality" && (
          <>
            <Alert variant="warning">{t("handoff.qualityNotNcrNotice")}</Alert>
            {(productsQuery.data?.length ?? 0) > 0 && (
              <Select
                label={t("extraLabels.selectProduct")}
                selectedKey={selectedProductId}
                onSelectionChange={(k) => setSelectedProductId(k ? String(k) : "")}
                options={uniqueOptions(
                  (productsQuery.data ?? []).map((p) => ({
                    id: p.id,
                    label: p.sku ? `${p.name} (${p.sku})` : p.name
                  }))
                )}
              />
            )}
          </>
        )}

        {capability === "service" && (equipmentQuery.data?.length ?? 0) > 0 && (
          <Select
            label={t("customer360.equipment")}
            selectedKey={selectedEquipmentId}
            onSelectionChange={(k) => setSelectedEquipmentId(k ? String(k) : "")}
            options={uniqueOptions(
              (equipmentQuery.data ?? []).map((eq) => ({
                id: eq.id,
                label: `${eq.productName ?? t("customer360.equipment")} (${eq.serialNumber ?? "—"})`
              }))
            )}
          />
        )}

        {capability === "returns" && (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
            <Select
              label={t("handoff.selectOrder")}
              selectedKey={selectedOrderId}
              onSelectionChange={(k) => setSelectedOrderId(k ? String(k) : "")}
              options={uniqueOptions(
                (ordersQuery.data ?? []).map((o) => ({
                  id: o.id,
                  label: o.orderDate ? `${o.number} — ${translateFulfillmentState(t, o.fulfillmentState)} (${o.orderDate})` : `${o.number} — ${translateFulfillmentState(t, o.fulfillmentState)}`
                }))
              )}
            />
            {orderEligibility && (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem", border: "1px solid #cbd5e1", borderRadius: "8px", padding: "0.75rem" }}>
                {orderEligibility.lines.map((line) => {
                  const checked = selectedLines[line.lineId] !== undefined;
                  return (
                    <div key={line.lineId} style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.5rem", flexWrap: "wrap" }}>
                      <Checkbox
                        isSelected={checked}
                        isDisabled={!line.eligible}
                        onChange={(isSel) => {
                          setSelectedLines((prev) => {
                            const next = { ...prev };
                            if (isSel) next[line.lineId] = "";
                            else delete next[line.lineId];
                            return next;
                          });
                        }}
                      >
                        {line.description} · {t("handoff.deliveredQty")}: {line.deliveredQuantity} · {t("handoff.alreadyReturnedQty")}: {line.alreadyReturnedOrRequestedQuantity} ·{" "}
                        <strong>{t("handoff.remainingReturnableQty")}: {line.remainingReturnableQuantity}</strong>
                      </Checkbox>
                      {checked && (
                        <div style={{ width: "120px" }}>
                          <TextField
                            aria-label={t("handoff.requestedQty")}
                            placeholder={t("handoff.requestedQty")}
                            type="number"
                            value={selectedLines[line.lineId] ?? ""}
                            onChange={(val) => setSelectedLines((prev) => ({ ...prev, [line.lineId]: val }))}
                          />
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        )}

        {capability === "refunds" && (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
            <Alert variant="warning">{t("handoff.refundReviewNotice")}</Alert>
            <Select
              label={t("handoff.selectPayment")}
              selectedKey={selectedPaymentId}
              onSelectionChange={(k) => {
                const key = k ? String(k) : "";
                setSelectedPaymentId(key);
              }}
              options={uniqueOptions(
                (paymentsQuery.data ?? []).map((p) => ({
                  id: p.id,
                  label: `${p.number ?? p.reference ?? p.id.slice(0, 8)} — ${p.amount} ${p.currencyCode} (${p.paymentDate ?? p.valueDate ?? ""})`
                }))
              )}
            />
            {paymentEligibility && (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.5rem" }}>
                <div style={{ fontSize: "0.8125rem", color: "#334e68" }}>
                  {t("handoff.alreadyRefundedQty")}: <BidiText>{`${paymentEligibility.alreadyRequestedOrRefundedAmount} ${paymentEligibility.currencyCode}`}</BidiText> ·{" "}
                  <strong>{t("handoff.refundableAmount")}: <BidiText>{`${paymentEligibility.remainingRefundableAmount} ${paymentEligibility.currencyCode}`}</BidiText></strong>
                </div>
                {!paymentEligibility.eligible ? (
                  <Alert variant="danger">{t("handoff.paymentNotEligible")}</Alert>
                ) : (
                  <div style={{ display: "flex", alignItems: "center", gap: "0.75rem" }}>
                    <div style={{ flex: 1 }}>
                      <TextField
                        label={t("labels.refundAmount")}
                        type="number"
                        value={refundAmount}
                        onChange={setRefundAmount}
                        isRequired
                      />
                    </div>
                    <div style={{ paddingTop: "1.4rem", fontWeight: 700 }}>
                      <BidiText>{paymentEligibility.currencyCode}</BidiText>
                    </div>
                  </div>
                )}
              </div>
            )}
          </div>
        )}

        {capability === "crm" && (
          <div style={{ display: "flex", flexDirection: "column", gap: "0.65rem" }}>
            <Alert variant="info">{t("handoff.crmContactReuse")}</Alert>
            <TextField label={t("labels.customer")} value={crmName} onChange={setCrmName} isRequired />
            <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.65rem" }}>
              <TextField label={t("channels.Email")} value={crmEmail} onChange={setCrmEmail} inputDir="ltr" />
              <TextField label={t("labels.phoneNumber")} value={crmPhone} onChange={setCrmPhone} inputDir="ltr" />
            </div>
          </div>
        )}

        <TextArea label={t("labels.reason")} value={notes} onChange={setNotes} rows={2} isRequired />
        </fieldset>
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
            { id: "Inbound", label: t("phoneDirections.Inbound") },
            { id: "Outbound", label: t("phoneDirections.Outbound") }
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

export function CaseReferenceDialog({
  isOpen,
  onClose,
  caseId,
  legalEntityId,
  customerPartyId,
  onSuccess
}: BaseModalProps & { readonly legalEntityId: string; readonly customerPartyId?: string | null }): React.JSX.Element | null {
  const { t } = useTranslation("support");
  const [recordKind, setRecordKind] = useState<"SalesOrder" | "CustomerInvoice" | "Product" | "ServiceRequest">("SalesOrder");
  const [selectedId, setSelectedId] = useState("");
  const [selectedLabel, setSelectedLabel] = useState("");
  const [pending, setPending] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const ordersQuery = useQuery({
    queryKey: ["support", "ref-orders", legalEntityId],
    queryFn: () => supportApi.lookupSalesOrders(legalEntityId),
    enabled: isOpen && recordKind === "SalesOrder" && Boolean(legalEntityId),
    retry: false
  });

  const invoicesQuery = useQuery({
    queryKey: ["support", "ref-invoices", legalEntityId, customerPartyId],
    queryFn: () => supportApi.lookupCustomerInvoices(legalEntityId, customerPartyId!),
    enabled: isOpen && recordKind === "CustomerInvoice" && Boolean(legalEntityId && customerPartyId),
    retry: false
  });

  const productsQuery = useQuery({
    queryKey: ["support", "ref-products"],
    queryFn: () => supportApi.lookupProducts(),
    enabled: isOpen && recordKind === "Product",
    retry: false
  });

  const serviceQuery = useQuery({
    queryKey: ["support", "ref-service", legalEntityId],
    queryFn: () => supportApi.lookupServiceRequests(legalEntityId),
    enabled: isOpen && recordKind === "ServiceRequest" && Boolean(legalEntityId),
    retry: false
  });

  const options: { id: string; label: string }[] =
    recordKind === "SalesOrder"
      ? (ordersQuery.data ?? []).map((o) => ({ id: o.id, label: `${o.number} (${o.orderDate})` }))
      : recordKind === "CustomerInvoice"
        ? (invoicesQuery.data ?? []).map((i) => ({ id: i.id, label: `${i.number ?? i.invoiceNumber ?? i.id.slice(0, 8)}` }))
        : recordKind === "Product"
          ? (productsQuery.data ?? []).map((p) => ({ id: p.id, label: p.sku ? `${p.name} (${p.sku})` : p.name }))
          : (serviceQuery.data ?? []).map((s) => ({ id: s.id, label: `${s.requestNumber} — ${s.title}` }));

  const moduleMap: Record<typeof recordKind, string> = {
    SalesOrder: "sales",
    CustomerInvoice: "invoicing",
    Product: "inventory",
    ServiceRequest: "service"
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedId) {
      setErr(t("extraLabels.selectRecordRequired"));
      return;
    }
    setPending(true);
    setErr(null);
    try {
      const label = selectedLabel || options.find((o) => o.id === selectedId)?.label;
      await supportApi.addReference(caseId, {
        sourceModule: moduleMap[recordKind],
        sourceType: recordKind,
        sourceId: selectedId,
        ...(label ? { referenceLabel: label } : {})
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
          label={t("labels.sourceType")}
          selectedKey={recordKind}
          onSelectionChange={(k) => {
            if (!k) return;
            setRecordKind(String(k) as typeof recordKind);
            setSelectedId("");
            setSelectedLabel("");
          }}
          options={[
            { id: "SalesOrder", label: t("extraLabels.selectOrder") },
            { id: "CustomerInvoice", label: t("extraLabels.selectInvoice") },
            { id: "Product", label: t("extraLabels.selectProduct") },
            { id: "ServiceRequest", label: t("extraLabels.selectServiceRequest") }
          ]}
        />
        <Select
          label={t("extraLabels.searchRecord")}
          selectedKey={selectedId}
          onSelectionChange={(k) => {
            const key = k ? String(k) : "";
            setSelectedId(key);
            const opt = options.find((o) => o.id === key);
            if (opt) setSelectedLabel(opt.label);
          }}
          options={options}
        />
        <TextField label={t("labels.referenceLabel")} value={selectedLabel} onChange={setSelectedLabel} />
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

  const casesQuery = useQuery({
    queryKey: ["support", "merge-candidates", caseId],
    queryFn: async () => (await supportApi.listCases(undefined, 1, 50)).items,
    enabled: isOpen && mode === "merge"
  });

  const candidates = (casesQuery.data ?? []).filter((c) => c.id !== caseId && c.status !== "Merged");

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (mode === "merge" && !targetCaseId) {
      setErr(t("extraLabels.selectTargetCase"));
      return;
    }
    setPending(true);
    setErr(null);
    try {
      if (mode === "merge") {
        await supportApi.mergeCase(caseId, targetCaseId, reason.trim());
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
          <Select
            label={t("extraLabels.selectTargetCase")}
            selectedKey={targetCaseId}
            onSelectionChange={(k) => setTargetCaseId(k ? String(k) : "")}
            options={candidates.map((c) => ({
              id: c.id,
              label: `${c.number} — ${c.subject}`
            }))}
          />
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
