import React, { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { usePartyList } from "../../directory/public.ts";
import { DocumentPage } from "../../../components/pages/document-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import {
  useAvailabilitySearch,
  useDevelopments,
  useOffer,
  useOffers,
  useRealEstateMutations,
  useReservation,
  useReservations
, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { ContractPartyInput, ContractScheduleInput } from "../types.ts";
import styles from "../real-estate.module.css";

const PARTY_ROLES = ["Buyer", "CoBuyer", "Representative", "Beneficiary", "Payer"] as const;
const LIABILITY_BASES = ["JointAndSeveral", "Individual", "Joint", "Several", "Unspecified", "Other"] as const;
const DUE_DATE_BASES = ["FixedDate", "ContractDate", "EventTriggered"] as const;
const COMPONENTS = ["DOWNPAYMENT", "INSTALLMENT", "HANDOVER", "MAINTENANCE", "UnitPrice"] as const;

export function ContractDocumentPage(): React.JSX.Element {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const initialResId = searchParams.get("reservationId") ?? "";
  const [reservationId, setReservationId] = useState(initialResId);
  const { data: devs } = useDevelopments(scope.entityId);
  const { data: reservations } = useReservations(scope.entityId, { state: "Reserved", page: 1, pageSize: 50 });
  const { data: selectedReservation } = useReservation(scope.entityId, reservationId || null);
  const { data: partiesLookup } = usePartyList({ page: 1, pageSize: 50, status: "Active" });

  const [developmentId, setDevelopmentId] = useState("");
  const [propertyRightId, setPropertyRightId] = useState("");
  const [offerId, setOfferId] = useState("");
  const [contractNumber, setContractNumber] = useState(`CNT-${new Date().getFullYear()}-${String(Math.floor(1000 + Math.random() * 9000))}`);
  const [signedOn, setSignedOn] = useState(new Date().toISOString().slice(0, 10));
  const [evidenceReference, setEvidenceReference] = useState("");
  const [currencyCode, setCurrencyCode] = useState(scope.baseCurrencyCode || "EGP");
  const [totalConsideration, setTotalConsideration] = useState("1000000");
  const [commercialTermsReference, setCommercialTermsReference] = useState("");
  const [parties, setParties] = useState<ContractPartyInput[]>([
    { partyId: "", roleCode: "Buyer", ownershipShare: 100, liabilityBasis: "JointAndSeveral", authorityReference: null }
  ]);
  const [schedule, setSchedule] = useState<ContractScheduleInput[]>([
    { sequence: 1, amount: 1000000, currencyCode: scope.baseCurrencyCode || "EGP", dueDateBasis: "FixedDate", dueDate: new Date().toISOString().slice(0, 10), componentCode: "DOWNPAYMENT" }
  ]);
  const [error, setError] = useState<string | null>(null);

  const { data: units } = useAvailabilitySearch(scope.entityId, { ...(developmentId ? { developmentId } : {}), page: 1, pageSize: 100 });
  const { data: offers } = useOffers(scope.entityId, { ...(developmentId ? { developmentId } : {}), page: 1, pageSize: 50 });
  const { data: activeOffer } = useOffer(scope.entityId, offerId || null);

  useEffect(() => {
    if (selectedReservation) {
      setDevelopmentId(selectedReservation.developmentId);
      if (selectedReservation.propertyRightIds[0]) setPropertyRightId(selectedReservation.propertyRightIds[0]);
      if (selectedReservation.offerId) setOfferId(selectedReservation.offerId);
      if (selectedReservation.customerPartyId) {
        setParties([{ partyId: selectedReservation.customerPartyId, roleCode: "Buyer", ownershipShare: 100, liabilityBasis: "JointAndSeveral", authorityReference: null }]);
      }
    }
  }, [selectedReservation]);

  useEffect(() => {
    if (activeOffer) {
      setCurrencyCode(activeOffer.terms.currencyCode);
      setTotalConsideration(activeOffer.terms.negotiatedPrice.toString());
      setSchedule(
        activeOffer.terms.schedule.map(s => {
          const basis = s.dueDateBasis === "FixedDate" || s.dueDateBasis === "ContractDate" ? s.dueDateBasis : "EventTriggered";
          return {
            sequence: s.sequence,
            amount: s.amount,
            currencyCode: s.currencyCode,
            dueDateBasis: basis,
            dueDate: basis === "FixedDate" ? s.dueDate : null,
            componentCode: s.componentCode
          };
        })
      );
    }
  }, [activeOffer]);

  useEffect(() => {
    if (!reservationId && !developmentId && devs?.[0]) setDevelopmentId(devs[0].id);
    if (!parties[0]?.partyId && partiesLookup?.items[0]) {
      setParties(prev => prev.map((p, i) => (i === 0 ? { ...p, partyId: partiesLookup.items[0]!.id } : p)));
    }
  }, [devs, partiesLookup, reservationId, developmentId, parties]);

  const handleSubmit = async () => {
    setError(null);
    if (!developmentId || !propertyRightId || !contractNumber.trim() || !evidenceReference.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      const created = await mutations.createContract.mutateAsync({
        body: {
          developmentId,
          propertyRightId,
          contractNumber: contractNumber.trim(),
          reservationId: reservationId || null,
          offerId: offerId || null,
          offerRevisionId: null,
          signedOn,
          evidenceReference: evidenceReference.trim(),
          currencyCode: currencyCode.trim() || scope.baseCurrencyCode || "EGP",
          totalConsideration: Number(totalConsideration) || 0,
          parties,
          schedule: schedule.map((s, idx) => ({ ...s, sequence: idx + 1, currencyCode: currencyCode.trim() || scope.baseCurrencyCode || "EGP" })),
          commercialTermsReference: commercialTermsReference.trim() || null
        }
      });
      navigate(`/real-estate-development/contracts/${encodeURIComponent(created.id)}`, { replace: true });
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <DocumentPage
      documentType={t("fields.saleContract")}
      documentNumber={contractNumber || t("nav.newContract")}
      headerActions={
        <Button variant="primary" isDisabled={mutations.createContract.isPending} onPress={handleSubmit}>
          {t("actions.registerContract")}
        </Button>
      }
      summaryItems={[
        { label: t("fields.contractMode"), value: reservationId ? t("messages.conversionFromReservation") : t("messages.directContractPath") },
        ...(selectedReservation?.depositPaymentId
          ? [{ label: t("fields.depositReference"), value: <RealEstateMoney amount={selectedReservation.depositAmount} currencyCode={selectedReservation.depositCurrencyCode} /> }]
          : []),
        { label: t("fields.totalConsideration"), value: <RealEstateMoney amount={Number(totalConsideration) || 0} currencyCode={currencyCode} />, isEmphasized: true }
      ]}
      metadataSection={
        <div className={styles.stack}>
          {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
          <Alert variant="warning">{t("messages.contractGateNotice")}</Alert>
          <div className={styles.grid3}>
            <Select
              label={t("fields.reservation")}
              selectedKey={reservationId || "__none__"}
              onSelectionChange={k => setReservationId(k === "__none__" ? "" : String(k ?? ""))}
              options={[{ id: "__none__", label: "—" }, ...(reservations?.items ?? []).map(r => ({ id: r.id, label: r.reservationNumber }))]}
            />
            <Select
              label={t("fields.development")}
              selectedKey={developmentId || null}
              onSelectionChange={k => setDevelopmentId(String(k ?? ""))}
              options={(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))}
            />
            <Select
              label={t("fields.unit")}
              selectedKey={propertyRightId || null}
              onSelectionChange={k => setPropertyRightId(String(k ?? ""))}
              options={(units?.items ?? []).map(u => ({ id: u.propertyRightId, label: `${u.unitCode} (${t(`enums.availabilityStatus.${u.availabilityStatus}`, { defaultValue: u.availabilityStatus })})` }))}
            />
            <Select
              label={t("fields.offer")}
              selectedKey={offerId || "__none__"}
              onSelectionChange={k => setOfferId(k === "__none__" ? "" : String(k ?? ""))}
              options={[{ id: "__none__", label: "—" }, ...(offers?.items ?? []).map(o => ({ id: o.id, label: `v${o.currentRevision} — ${o.negotiatedPrice} ${o.currencyCode}` }))]}
            />
            <TextField label={t("fields.contractNumber")} value={contractNumber} onChange={setContractNumber} inputDir="ltr" isRequired />
            <TextField label={t("fields.signedOn")} type="date" value={signedOn} onChange={setSignedOn} inputDir="ltr" isRequired />
            <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={setEvidenceReference} inputDir="ltr" isRequired />
            <TextField label={t("fields.currencyCode")} value={currencyCode} onChange={setCurrencyCode} inputDir="ltr" />
            <TextField label={t("fields.totalConsideration")} value={totalConsideration} onChange={setTotalConsideration} inputDir="ltr" />
            <TextField label={t("fields.commercialTermsReference")} value={commercialTermsReference} onChange={setCommercialTermsReference} inputDir="ltr" />
          </div>
        </div>
      }
      linesSection={
        <div className={styles.stack}>
          <Surface
            title={t("fields.partyRole")}
            headerActions={
              <Button
                variant="secondary"
                size="small"
                onPress={() => setParties(prev => [...prev, { partyId: partiesLookup?.items[0]?.id ?? "", roleCode: "CoBuyer", ownershipShare: 0, liabilityBasis: "Several", authorityReference: null }])}
              >
                {t("actions.addParty")}
              </Button>
            }
          >
            <div className={styles.stack}>
              {parties.map((p, idx) => (
                <div key={idx} className={styles.grid3}>
                  <Select
                    label={t("fields.customer")}
                    selectedKey={p.partyId || null}
                    onSelectionChange={k => setParties(prev => prev.map((x, i) => (i === idx ? { ...x, partyId: String(k ?? "") } : x)))}
                    options={(partiesLookup?.items ?? []).map(pt => ({ id: pt.id, label: pt.displayName }))}
                  />
                  <Select
                    label={t("fields.partyRole")}
                    selectedKey={p.roleCode}
                    onSelectionChange={k => setParties(prev => prev.map((x, i) => (i === idx ? { ...x, roleCode: String(k ?? "Buyer") } : x)))}
                    options={PARTY_ROLES.map(r => ({ id: r, label: t(`enums.partyRole.${r}`) }))}
                  />
                  <TextField
                    label={t("fields.ownershipShare")}
                    value={p.ownershipShare?.toString() ?? ""}
                    onChange={v => setParties(prev => prev.map((x, i) => (i === idx ? { ...x, ownershipShare: v ? Number(v) : null } : x)))}
                    inputDir="ltr"
                  />
                  <Select
                    label={t("fields.liabilityBasis")}
                    selectedKey={p.liabilityBasis}
                    onSelectionChange={k => setParties(prev => prev.map((x, i) => (i === idx ? { ...x, liabilityBasis: String(k ?? "JointAndSeveral") } : x)))}
                    options={LIABILITY_BASES.map(b => ({ id: b, label: t(`enums.liabilityBasis.${b}`) }))}
                  />
                  <TextField
                    label={t("fields.authorityReference")}
                    value={p.authorityReference ?? ""}
                    onChange={v => setParties(prev => prev.map((x, i) => (i === idx ? { ...x, authorityReference: v || null } : x)))}
                    inputDir="ltr"
                  />
                  <div style={{ display: "flex", alignItems: "flex-end" }}>
                    <Button variant="ghost" size="small" isDisabled={parties.length <= 1} onPress={() => setParties(prev => prev.filter((_, i) => i !== idx))}>
                      {t("actions.removeRow")}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          </Surface>

          <Surface
            title={t("fields.paymentPlan")}
            headerActions={
              <Button
                variant="secondary"
                size="small"
                onPress={() => setSchedule(prev => [...prev, { sequence: prev.length + 1, amount: 0, currencyCode, dueDateBasis: "FixedDate", dueDate: signedOn, componentCode: "INSTALLMENT" }])}
              >
                {t("actions.addRow")}
              </Button>
            }
          >
            <div className={styles.stack}>
              {schedule.map((row, idx) => (
                <div key={idx} className={styles.grid3}>
                  <Select
                    label={t("fields.componentCode")}
                    selectedKey={row.componentCode}
                    onSelectionChange={k => setSchedule(prev => prev.map((x, i) => (i === idx ? { ...x, componentCode: String(k ?? "INSTALLMENT") } : x)))}
                    options={COMPONENTS.map(c => ({ id: c, label: t(`enums.componentCode.${c}`) }))}
                  />
                  <TextField
                    label={t("fields.amount")}
                    value={row.amount.toString()}
                    onChange={v => setSchedule(prev => prev.map((x, i) => (i === idx ? { ...x, amount: Number(v) || 0 } : x)))}
                    inputDir="ltr"
                  />
                  <Select
                    label={t("fields.dueDateBasis")}
                    selectedKey={row.dueDateBasis}
                    onSelectionChange={k => setSchedule(prev => prev.map((x, i) => (i === idx ? { ...x, dueDateBasis: String(k ?? "FixedDate") } : x)))}
                    options={DUE_DATE_BASES.map(d => ({ id: d, label: t(`enums.dueDateBasis.${d}`) }))}
                  />
                  <TextField
                    label={t("fields.dueDate")}
                    type="date"
                    value={row.dueDate ?? ""}
                    onChange={v => setSchedule(prev => prev.map((x, i) => (i === idx ? { ...x, dueDate: v || null } : x)))}
                    inputDir="ltr"
                  />
                  <div style={{ display: "flex", alignItems: "flex-end" }}>
                    <Button variant="ghost" size="small" isDisabled={schedule.length <= 1} onPress={() => setSchedule(prev => prev.filter((_, i) => i !== idx))}>
                      {t("actions.removeRow")}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          </Surface>
        </div>
      }
    />
  );
}
