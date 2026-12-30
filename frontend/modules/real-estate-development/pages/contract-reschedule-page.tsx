import React, { useMemo, useState } from "react";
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
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useAmendmentReconciliation,
  useAmendments,
  useContract,
  useContractInstallments,
  useIssuedObligations,
  useRealEstateMutations,
  useRealEstateScope
} from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { AmendmentPreview, ContractScheduleInput } from "../types.ts";
import styles from "../real-estate.module.css";

interface ReplacementDraft {
  sequence: number;
  amount: string;
  dueDate: string;
  componentCode: string;
}

export function ContractReschedulePage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: installmentsData } = useContractInstallments(scope.entityId, id);
  const { data: issued } = useIssuedObligations(scope.entityId, id);
  const { data: history, refetch: refetchHistory } = useAmendments(scope.entityId, id, 1);

  const canPreview = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");
  const canRecord = canPreview && scope.can("realestate.authority.verify");

  const currentSchedule = installmentsData?.installments ?? contract?.schedule ?? [];
  const issuedSeqs = new Set((issued ?? []).map(i => i.obligation.sequence));
  const maxSeq = currentSchedule.reduce((m, s) => Math.max(m, s.sequence), 0);

  const [selectedSeqs, setSelectedSeqs] = useState<number[]>([]);
  const [effectiveOn, setEffectiveOn] = useState(new Date().toISOString().slice(0, 10));
  const [reason, setReason] = useState("");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [replacements, setReplacements] = useState<ReplacementDraft[]>([
    { sequence: 101, amount: "", dueDate: new Date(Date.now() + 30 * 86400000).toISOString().slice(0, 10), componentCode: "INSTALLMENT" }
  ]);
  const [preview, setPreview] = useState<AmendmentPreview | null>(null);
  const [recordKey, setRecordKey] = useState<string>(() => generateKey());
  const [reconcileId, setReconcileId] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const { data: reconciliation } = useAmendmentReconciliation(scope.entityId, id, reconcileId);

  const eligibleRows = useMemo(
    () => currentSchedule.filter(s => !issuedSeqs.has(s.sequence)),
    [currentSchedule, issuedSeqs]
  );

  const toggleSeq = (seq: number) => {
    setPreview(null);
    setSelectedSeqs(prev => prev.includes(seq) ? prev.filter(x => x !== seq) : [...prev, seq]);
  };

  const handlePreview = async () => {
    if (!contract || selectedSeqs.length === 0) return;
    setFormError(null);
    setSavedNotice(null);
    const mappedReplacements: ContractScheduleInput[] = replacements.map((r, idx) => ({
      sequence: Math.max(maxSeq + 1, Number(r.sequence) || maxSeq + idx + 1) + idx,
      amount: Number(r.amount) || 0,
      currencyCode: contract.currencyCode,
      dueDateBasis: "FixedDate",
      dueDate: r.dueDate,
      componentCode: r.componentCode
    }));
    try {
      const res = await mutations.previewAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          kind: "Reschedule",
          expectedRevision: contract.revision,
          effectiveOn,
          reason: reason.trim(),
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          sequences: selectedSeqs,
          replacements: mappedReplacements
        }
      });
      setPreview(res);
      setRecordKey(generateKey());
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  const handleConfirmRevision = async () => {
    if (!contract || !preview) return;
    setFormError(null);
    try {
      await mutations.recordAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          terms: preview.terms,
          previewToken: preview.previewToken
        },
        key: recordKey
      });
      setPreview(null);
      setSelectedSeqs([]);
      setSavedNotice(t("messages.savedSuccess"));
      await Promise.all([refetch(), refetchHistory()]);
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <DocumentPage
      documentType={t("tasks.reschedule")}
      documentNumber={`${contract.contractNumber} — ${t("fields.versionLabel", { value: contract.revision })}`}
      headerActions={
        <div className={styles.row}>
          {canPreview && (
            <Button
              variant="secondary"
              isDisabled={selectedSeqs.length === 0 || !reason.trim() || mutations.previewAmendment.isPending}
              onPress={handlePreview}
            >
              {t("actions.previewAmendment")}
            </Button>
          )}
          {canRecord && (
            <Button
              variant="primary"
              isDisabled={!preview || mutations.recordAmendment.isPending}
              onPress={handleConfirmRevision}
            >
              {t("actions.confirmRevision")}
            </Button>
          )}
        </div>
      }
      summaryItems={[
        { label: t("fields.originalConsideration"), value: <RealEstateMoney amount={preview?.originalConsideration ?? contract.totalConsideration} currencyCode={contract.currencyCode} /> },
        { label: t("fields.commercialRemaining"), value: <RealEstateMoney amount={preview?.commercialRemaining ?? null} currencyCode={contract.currencyCode} /> },
        { label: t("fields.proposedRemaining"), value: <RealEstateMoney amount={preview?.proposedRemaining ?? null} currencyCode={contract.currencyCode} />, isEmphasized: true }
      ]}
      metadataSection={
        <div className={styles.stack}>
          {formError && <Alert variant="danger" title={t("messages.errorTitle")}>{formError}</Alert>}
          {savedNotice && <Alert variant="success">{savedNotice}</Alert>}
          <Alert variant="warning">{t("messages.rescheduleCommitWarning")}</Alert>
          {preview?.impact?.hasReservedCredit && (
            <Alert variant="danger">{t("errors.realestate.credit_reservation_conflict")}</Alert>
          )}
          <div className={styles.grid3}>
            <TextField label={t("fields.effectiveOn")} type="date" value={effectiveOn} onChange={v => { setEffectiveOn(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={v => { setAuthorityReference(v); setPreview(null); }} />
            <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={v => { setEvidenceReference(v); setPreview(null); }} />
            <TextField label={t("fields.reason")} value={reason} onChange={v => { setReason(v); setPreview(null); }} isRequired />
          </div>
        </div>
      }
      linesSection={
        <div className={styles.stack}>
          <Surface title={t("fields.paymentSchedule")} padding="none">
            <div className={styles.tableWrap}>
              <Table layout="auto">
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.sequence")}</TableHead>
                    <TableHead>{t("fields.componentCode")}</TableHead>
                    <TableHead>{t("fields.dueDate")}</TableHead>
                    <TableHead>{t("fields.amount")}</TableHead>
                    <TableHead>{t("fields.protectionStatus")}</TableHead>
                    <TableHead>{t("actions.inspect")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {currentSchedule.map(row => {
                    const isProtected = issuedSeqs.has(row.sequence);
                    const checked = selectedSeqs.includes(row.sequence);
                    return (
                      <TableRow key={row.sequence}>
                        <TableCell><BidiText>{row.sequence}</BidiText></TableCell>
                        <TableCell>{t(`enums.componentCode.${row.componentCode}` as never, { defaultValue: row.componentCode })}</TableCell>
                        <TableCell><RealEstateDate value={row.dueDate} /></TableCell>
                        <TableCell><RealEstateMoney amount={row.amount} currencyCode={row.currencyCode} /></TableCell>
                        <TableCell>
                          <span className={styles.mutedText}>{isProtected ? t("messages.protectedRow") : t("messages.eligibleRow")}</span>
                        </TableCell>
                        <TableCell>
                          {!isProtected && (
                            <Button variant={checked ? "primary" : "secondary"} size="small" onPress={() => toggleSeq(row.sequence)}>
                              {checked ? "✓" : t("actions.addRow")}
                            </Button>
                          )}
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </div>
          </Surface>

          <Surface title={t("tasks.reschedule")} padding="normal">
            <div className={styles.stack}>
              <div className={styles.rowBetween}>
                <span className={styles.mutedText}>
                  {t("fields.allocatedAmount")}: <RealEstateMoney amount={replacements.reduce((s, r) => s + (Number(r.amount) || 0), 0)} currencyCode={contract.currencyCode} />
                </span>
                <Button
                  variant="secondary"
                  size="small"
                  onPress={() => setReplacements(prev => [...prev, { sequence: maxSeq + prev.length + 1, amount: "", dueDate: new Date(Date.now() + (prev.length + 1) * 30 * 86400000).toISOString().slice(0, 10), componentCode: "INSTALLMENT" }])}
                >
                  {t("actions.addRow")}
                </Button>
              </div>
              <div className={styles.tableWrap}>
                <Table layout="auto" density="compact">
                  <TableHeader>
                    <TableRow>
                      <TableHead>#</TableHead>
                      <TableHead>{t("fields.componentCode")}</TableHead>
                      <TableHead>{t("fields.dueDate")}</TableHead>
                      <TableHead>{t("fields.amount")}</TableHead>
                      <TableHead>{t("actions.removeRow")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {replacements.map((rep, idx) => (
                      <TableRow key={idx}>
                        <TableCell><BidiText>{idx + 1}</BidiText></TableCell>
                        <TableCell>
                          <Select
                            label={t("fields.componentCode")}
                            selectedKey={rep.componentCode}
                            onSelectionChange={k => { setPreview(null); setReplacements(prev => prev.map((x, i) => i === idx ? { ...x, componentCode: String(k ?? "INSTALLMENT") } : x)); }}
                            options={["DOWNPAYMENT", "INSTALLMENT", "HANDOVER", "MAINTENANCE"].map(c => ({ id: c, label: t(`enums.componentCode.${c}` as never) }))}
                          />
                        </TableCell>
                        <TableCell>
                          <TextField
                            label={t("fields.dueDate")}
                            type="date"
                            value={rep.dueDate}
                            onChange={v => { setPreview(null); setReplacements(prev => prev.map((x, i) => i === idx ? { ...x, dueDate: v } : x)); }}
                            inputDir="ltr"
                          />
                        </TableCell>
                        <TableCell>
                          <TextField
                            label={t("fields.amount")}
                            value={rep.amount}
                            onChange={v => { setPreview(null); setReplacements(prev => prev.map((x, i) => i === idx ? { ...x, amount: v } : x)); }}
                            inputDir="ltr"
                          />
                        </TableCell>
                        <TableCell>
                          <Button variant="secondary" size="small" isDisabled={replacements.length <= 1} onPress={() => setReplacements(prev => prev.filter((_, i) => i !== idx))}>
                            {t("actions.removeRow")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            </div>
          </Surface>

          {preview && (
            <Surface title={t("actions.previewAmendment")} padding="none">
              <div className={styles.tableWrap}>
                <Table layout="auto">
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.sequence")}</TableHead>
                      <TableHead>{t("fields.componentCode")}</TableHead>
                      <TableHead>{t("fields.dueDate")}</TableHead>
                      <TableHead>{t("fields.amount")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {[...preview.proposed].sort((a, b) => (a.dueDate ?? "").localeCompare(b.dueDate ?? "")).map(line => (
                      <TableRow key={line.sequence}>
                        <TableCell><BidiText>{line.sequence}</BidiText></TableCell>
                        <TableCell>{t(`enums.componentCode.${line.componentCode}` as never, { defaultValue: line.componentCode })}</TableCell>
                        <TableCell><RealEstateDate value={line.dueDate} /></TableCell>
                        <TableCell><RealEstateMoney amount={line.amount} currencyCode={line.currencyCode} /></TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            </Surface>
          )}

          {(history?.length ?? 0) > 0 && (
            <Surface title={t("fields.revision")} padding="none">
              <div className={styles.tableWrap}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.revision")}</TableHead>
                      <TableHead>{t("fields.eventType")}</TableHead>
                      <TableHead>{t("fields.effectiveOn")}</TableHead>
                      <TableHead>{t("fields.reason")}</TableHead>
                      <TableHead>{t("actions.reconcileAmendment")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {history?.map(rec => (
                      <TableRow key={rec.id}>
                        <TableCell><BidiText>{rec.preview.resultRevision}</BidiText></TableCell>
                        <TableCell>{t(`enums.amendmentKind.${rec.preview.terms.kind}` as never, { defaultValue: rec.preview.terms.kind })}</TableCell>
                        <TableCell><RealEstateDate value={rec.preview.terms.effectiveOn} /></TableCell>
                        <TableCell>{rec.preview.terms.reason}</TableCell>
                        <TableCell>
                          <Button variant="secondary" size="small" onPress={() => setReconcileId(rec.id)}>
                            {t("actions.reconcileAmendment")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
              {reconciliation && (
                <div style={{ padding: "1rem" }}>
                  <Alert variant={reconciliation.ownerBalancesChanged ? "warning" : "info"}>
                    {reconciliation.reviewState}
                  </Alert>
                </div>
              )}
            </Surface>
          )}
        </div>
      }
    />
  );
}
