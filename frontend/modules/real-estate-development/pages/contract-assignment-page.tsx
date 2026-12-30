import React, { useState } from "react";
import { useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { usePartyList } from "../../directory/public.ts";
import { generateKey } from "../../../core/api/http-client.ts";
import { DocumentPage } from "../../../components/pages/document-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { useAmendments, useContract, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { AmendmentPreview } from "../types.ts";
import styles from "../real-estate.module.css";

export function ContractAssignmentPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const { data: history, refetch: refetchHistory } = useAmendments(scope.entityId, id, 1);

  const canPreview = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");
  const canRecord = canPreview && scope.can("realestate.authority.verify");

  const [newBuyerId, setNewBuyerId] = useState("");
  const [obligationTreatment, setObligationTreatment] = useState<"Preserve" | "TransferRequested">("Preserve");
  const [privateConsideration, setPrivateConsideration] = useState("");
  const [effectiveOn, setEffectiveOn] = useState(new Date().toISOString().slice(0, 10));
  const [reason, setReason] = useState("");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [preview, setPreview] = useState<AmendmentPreview | null>(null);
  const [recordKey, setRecordKey] = useState<string>(() => generateKey());
  const [formError, setFormError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const currentBuyerIds = new Set((contract?.parties ?? []).filter(p => p.roleCode === "Buyer" || p.roleCode === "CoBuyer").map(p => p.partyId));
  const eligibleBuyers = (parties?.items ?? []).filter(p => !currentBuyerIds.has(p.id));

  const handlePreview = async () => {
    if (!contract || !newBuyerId) return;
    setFormError(null);
    setSavedNotice(null);
    try {
      const res = await mutations.previewAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          kind: "Assignment",
          expectedRevision: contract.revision,
          effectiveOn,
          reason: reason.trim(),
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          newBuyerId,
          obligationTreatment,
          ...(privateConsideration.trim() ? { privateConsideration: Number(privateConsideration) || 0 } : {})
        }
      });
      setPreview(res);
      setRecordKey(generateKey());
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  const handleRecord = async () => {
    if (!contract || !preview) return;
    setFormError(null);
    try {
      await mutations.recordAmendment.mutateAsync({
        contractId: contract.id,
        body: { terms: preview.terms, previewToken: preview.previewToken },
        key: recordKey
      });
      setSavedNotice(t("messages.savedSuccess"));
      await refetchHistory();
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <DocumentPage
      documentType={t("tasks.assignment")}
      documentNumber={contract.contractNumber}
      headerActions={
        <div className={styles.row}>
          {canPreview && (
            <Button variant="secondary" isDisabled={!newBuyerId || !reason.trim() || mutations.previewAmendment.isPending} onPress={handlePreview}>
              {t("actions.previewAmendment")}
            </Button>
          )}
          {canRecord && (
            <Button variant="primary" isDisabled={!preview || mutations.recordAmendment.isPending} onPress={handleRecord}>
              {t("actions.recordReviewOnly")}
            </Button>
          )}
        </div>
      }
      summaryItems={[
        { label: t("fields.originalConsideration"), value: <RealEstateMoney amount={contract.totalConsideration} currencyCode={contract.currencyCode} /> },
        { label: t("fields.newBuyer"), value: preview?.proposedBuyerName ?? "—" },
        { label: t("fields.privateConsideration"), value: privateConsideration ? <RealEstateMoney amount={Number(privateConsideration) || 0} currencyCode={contract.currencyCode} /> : "—" },
        { label: t("fields.legalEffectiveness"), value: t("fields.legalStatusPending") }
      ]}
      metadataSection={
        <div className={styles.stack}>
          {formError && <Alert variant="danger" title={t("messages.errorTitle")}>{formError}</Alert>}
          {savedNotice && <Alert variant="success">{savedNotice}</Alert>}
          <Alert variant="warning">{t("messages.assignmentGateNotice")}</Alert>
          <div className={styles.grid3}>
            <Select
              label={t("fields.newBuyer")}
              selectedKey={newBuyerId || null}
              onSelectionChange={k => { setNewBuyerId(String(k ?? "")); setPreview(null); }}
              options={eligibleBuyers.map(p => ({ id: p.id, label: p.displayName }))}
            />
            <Select
              label={t("fields.obligationTreatment")}
              selectedKey={obligationTreatment}
              onSelectionChange={k => { setObligationTreatment((k as "Preserve" | "TransferRequested") ?? "Preserve"); setPreview(null); }}
              options={[
                { id: "Preserve", label: t("enums.obligationTreatment.Preserve") },
                { id: "TransferRequested", label: t("enums.obligationTreatment.TransferRequested") }
              ]}
            />
            <TextField label={t("fields.privateConsideration")} value={privateConsideration} onChange={v => { setPrivateConsideration(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.proposalEffectiveOn")} type="date" value={effectiveOn} onChange={v => { setEffectiveOn(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={v => { setAuthorityReference(v); setPreview(null); }} />
            <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={v => { setEvidenceReference(v); setPreview(null); }} />
            <TextField label={t("fields.reason")} value={reason} onChange={v => { setReason(v); setPreview(null); }} isRequired />
          </div>
        </div>
      }
      linesSection={
        <Surface title={t("fields.contractParties")} padding="none">
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.customer")}</TableHead>
                  <TableHead>{t("fields.partyRole")}</TableHead>
                  <TableHead>{t("fields.effectiveOn")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {contract.parties.map((p, idx) => (
                  <TableRow key={`${p.partyId}-${idx}`}>
                    <TableCell>{p.partyNameSnapshot}</TableCell>
                    <TableCell>{t(`enums.partyRole.${p.roleCode}`, { defaultValue: p.roleCode })}</TableCell>
                    <TableCell><RealEstateDate value={contract.signedOn} /></TableCell>
                  </TableRow>
                ))}
                {(history ?? []).filter(h => h.preview.terms.kind === "Assignment").map(h => (
                  <TableRow key={h.id}>
                    <TableCell>{h.preview.proposedBuyerName ?? "—"}</TableCell>
                    <TableCell>{t("enums.amendmentKind.Assignment")}</TableCell>
                    <TableCell><RealEstateDate value={h.preview.terms.effectiveOn} /></TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        </Surface>
      }
    />
  );
}
