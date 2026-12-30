import React, { useState } from "react";
import { useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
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
import { useAmendments, useAvailabilitySearch, useContract, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { AmendmentPreview } from "../types.ts";
import styles from "../real-estate.module.css";

export function ContractSwapPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: availableUnits } = useAvailabilitySearch(scope.entityId, { availabilityStatus: "Available", page: 1, pageSize: 100 });
  const { data: history, refetch: refetchHistory } = useAmendments(scope.entityId, id, 1);

  const canPreview = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");
  const canRecord = canPreview && scope.can("realestate.authority.verify");

  const [targetRightId, setTargetRightId] = useState("");
  const [replacementPrice, setReplacementPrice] = useState("");
  const [proposedCarry, setProposedCarry] = useState("0");
  const [effectiveOn, setEffectiveOn] = useState(new Date().toISOString().slice(0, 10));
  const [reason, setReason] = useState("");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [preview, setPreview] = useState<AmendmentPreview | null>(null);
  const [recordKey, setRecordKey] = useState<string>(() => generateKey());
  const [formError, setFormError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const eligibleUnits = (availableUnits?.items ?? []).filter(u => u.propertyRightId !== contract?.propertyRightId);

  const handlePreview = async () => {
    if (!contract || !targetRightId) return;
    setFormError(null);
    setSavedNotice(null);
    try {
      const res = await mutations.previewAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          kind: "Swap",
          expectedRevision: contract.revision,
          effectiveOn,
          reason: reason.trim(),
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          targetRightId,
          replacementPrice: Number(replacementPrice) || 0,
          proposedCarry: Number(proposedCarry) || 0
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
      documentType={t("tasks.swap")}
      documentNumber={contract.contractNumber}
      headerActions={
        <div className={styles.row}>
          {canPreview && (
            <Button variant="secondary" isDisabled={!targetRightId || !(Number(replacementPrice) > 0) || !reason.trim() || mutations.previewAmendment.isPending} onPress={handlePreview}>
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
        { label: t("fields.replacementPrice"), value: <RealEstateMoney amount={Number(replacementPrice) || null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.priceDifference"), value: <RealEstateMoney amount={preview?.priceDifference ?? null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.proposedRemaining"), value: <RealEstateMoney amount={preview?.proposedRemaining ?? null} currencyCode={contract.currencyCode} />, isEmphasized: true }
      ]}
      metadataSection={
        <div className={styles.stack}>
          {formError && <Alert variant="danger" title={t("messages.errorTitle")}>{formError}</Alert>}
          {savedNotice && <Alert variant="success">{savedNotice}</Alert>}
          <Alert variant="warning">{t("messages.swapGateNotice")}</Alert>
          <div className={styles.grid3}>
            <Select
              label={t("fields.targetProperty")}
              selectedKey={targetRightId || null}
              onSelectionChange={k => { setTargetRightId(String(k ?? "")); setPreview(null); }}
              options={eligibleUnits.map(u => ({ id: u.propertyRightId, label: `${u.unitCode} (${t(`enums.unitType.${u.unitType}`, { defaultValue: u.unitType })})` }))}
            />
            <TextField label={t("fields.replacementPrice")} value={replacementPrice} onChange={v => { setReplacementPrice(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.proposedCarry")} value={proposedCarry} onChange={v => { setProposedCarry(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.proposalEffectiveOn")} type="date" value={effectiveOn} onChange={v => { setEffectiveOn(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={v => { setAuthorityReference(v); setPreview(null); }} />
            <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={v => { setEvidenceReference(v); setPreview(null); }} />
            <TextField label={t("fields.reason")} value={reason} onChange={v => { setReason(v); setPreview(null); }} isRequired />
          </div>
        </div>
      }
      linesSection={
        <Surface title={t("fields.revision")} padding="none">
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.eventType")}</TableHead>
                  <TableHead>{t("fields.effectiveOn")}</TableHead>
                  <TableHead>{t("fields.priceDifference")}</TableHead>
                  <TableHead>{t("fields.reason")}</TableHead>
                  <TableHead>{t("fields.state")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {(history ?? []).filter(h => h.preview.terms.kind === "Swap").map(h => (
                  <TableRow key={h.id}>
                    <TableCell>{t("enums.amendmentKind.Swap")}</TableCell>
                    <TableCell><RealEstateDate value={h.preview.terms.effectiveOn} /></TableCell>
                    <TableCell><RealEstateMoney amount={h.preview.priceDifference ?? null} currencyCode={h.preview.currency} /></TableCell>
                    <TableCell>{h.preview.terms.reason}</TableCell>
                    <TableCell>{t(`enums.amendmentState.${h.preview.state}` as never, { defaultValue: h.preview.state })}</TableCell>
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
