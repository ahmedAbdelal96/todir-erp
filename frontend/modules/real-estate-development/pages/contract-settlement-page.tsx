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
import { useContract, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { AmendmentPreview } from "../types.ts";
import styles from "../real-estate.module.css";

export function ContractSettlementPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const canPreview = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");
  const canRecord = canPreview && scope.can("realestate.authority.verify");

  const [effectiveOn, setEffectiveOn] = useState(new Date().toISOString().slice(0, 10));
  const [concession, setConcession] = useState("0");
  const [concessionComponent, setConcessionComponent] = useState("");
  const [reason, setReason] = useState("");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [preview, setPreview] = useState<AmendmentPreview | null>(null);
  const [recordKey, setRecordKey] = useState<string>(() => generateKey());
  const [formError, setFormError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const handlePreview = async () => {
    if (!contract) return;
    setFormError(null);
    setSavedNotice(null);
    try {
      const res = await mutations.previewAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          kind: "EarlySettlement",
          expectedRevision: contract.revision,
          effectiveOn,
          reason: reason.trim(),
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          concession: Number(concession) || 0,
          ...(concessionComponent ? { concessionComponent } : {})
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
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <DocumentPage
      documentType={t("tasks.settlement")}
      documentNumber={contract.contractNumber}
      headerActions={
        <div className={styles.row}>
          {canPreview && (
            <Button variant="secondary" isDisabled={!reason.trim() || mutations.previewAmendment.isPending} onPress={handlePreview}>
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
        { label: t("fields.originalConsideration"), value: <RealEstateMoney amount={preview?.originalConsideration ?? contract.totalConsideration} currencyCode={contract.currencyCode} /> },
        { label: t("fields.settledAmount"), value: <RealEstateMoney amount={preview?.applied ?? null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.confirmedOpen"), value: <RealEstateMoney amount={preview?.confirmedOpen ?? null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.commercialRemaining"), value: <RealEstateMoney amount={preview?.commercialRemaining ?? null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.proposedRemaining"), value: <RealEstateMoney amount={preview?.proposedRemaining ?? null} currencyCode={contract.currencyCode} />, isEmphasized: true }
      ]}
      metadataSection={
        <div className={styles.stack}>
          {formError && <Alert variant="danger" title={t("messages.errorTitle")}>{formError}</Alert>}
          {savedNotice && <Alert variant="success">{savedNotice}</Alert>}
          <Alert variant="warning">{t("messages.settlementGateNotice")}</Alert>
          <div className={styles.grid3}>
            <TextField label={t("fields.effectiveOn")} type="date" value={effectiveOn} onChange={v => { setEffectiveOn(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.concession")} value={concession} onChange={v => { setConcession(v); setPreview(null); }} inputDir="ltr" />
            <Select
              label={t("fields.concessionComponent")}
              selectedKey={concessionComponent || "__auto__"}
              onSelectionChange={k => { setConcessionComponent(k === "__auto__" ? "" : String(k ?? "")); setPreview(null); }}
              options={[
                { id: "__auto__", label: "—" },
                ...Array.from(new Set(contract.schedule.map(s => s.componentCode))).map(c => ({ id: c, label: t(`enums.componentCode.${c}` as never, { defaultValue: c }) }))
              ]}
            />
            <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={v => { setAuthorityReference(v); setPreview(null); }} />
            <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={v => { setEvidenceReference(v); setPreview(null); }} />
            <TextField label={t("fields.reason")} value={reason} onChange={v => { setReason(v); setPreview(null); }} isRequired />
          </div>
        </div>
      }
      linesSection={
        <Surface title={t("tasks.settlement")} padding="none">
          <div className={styles.tableWrap}>
            <Table layout="auto">
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.componentCode")}</TableHead>
                  <TableHead>{t("fields.contractAmount")}</TableHead>
                  <TableHead>{t("fields.settledAmount")}</TableHead>
                  <TableHead>{t("fields.confirmedOpen")}</TableHead>
                  <TableHead>{t("fields.concession")}</TableHead>
                  <TableHead>{t("fields.proposedRemaining")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {(preview?.impact?.settlementComponents ?? []).length === 0 ? (
                  <TableRow><TableCell colSpan={6}>{t("messages.previewRequired")}</TableCell></TableRow>
                ) : (
                  (preview?.impact?.settlementComponents ?? []).map(sc => (
                    <TableRow key={sc.component}>
                      <TableCell>{t(`enums.componentCode.${sc.component}` as never, { defaultValue: sc.component })}</TableCell>
                      <TableCell><RealEstateMoney amount={sc.scheduled} currencyCode={contract.currencyCode} /></TableCell>
                      <TableCell><RealEstateMoney amount={sc.applied} currencyCode={contract.currencyCode} /></TableCell>
                      <TableCell><RealEstateMoney amount={sc.issuedOpen} currencyCode={contract.currencyCode} /></TableCell>
                      <TableCell><RealEstateMoney amount={sc.proposedConcession} currencyCode={contract.currencyCode} /></TableCell>
                      <TableCell><RealEstateMoney amount={sc.proposedRemaining} currencyCode={contract.currencyCode} /></TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
        </Surface>
      }
    />
  );
}
