import React, { useState } from "react";
import { useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { RefundDialog, useCompleteManualPayment, usePaymentAccounts, usePaymentList, usePaymentRecord } from "../../payments/public.ts";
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
  useAmendmentRefund,
  useAmendments,
  useContract,
  useCustomerSources,
  usePaymentRefundEligibility,
  useRealEstateMutations,
  useRealEstateScope
} from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, RealEstateMoney, RefundStateBadge, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { AmendmentKind, AmendmentPreview } from "../types.ts";
import styles from "../real-estate.module.css";

const CANCELLATION_KINDS: readonly AmendmentKind[] = ["Cancellation", "Termination", "Release", "Refund"];

export function ContractCancellationPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);
  const completeManualPayment = useCompleteManualPayment();

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: history, refetch: refetchHistory } = useAmendments(scope.entityId, id, 1);
  const primaryBuyerId = contract?.parties.find(p => p.roleCode === "Buyer")?.partyId ?? contract?.parties[0]?.partyId ?? null;
  const { data: sources } = useCustomerSources(scope.entityId, primaryBuyerId, { page: 1, pageSize: 50 });
  const { data: paymentAccounts } = usePaymentAccounts(scope.entityId);
  const { data: paymentsPage } = usePaymentList({ legalEntityId: scope.entityId, ...(primaryBuyerId ? { partyId: primaryBuyerId } : {}), page: 1, pageSize: 50 });

  const canPreview = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");
  const canRecord = canPreview && scope.can("realestate.authority.verify");
  const canCreateRefund = scope.can("payments.refund.create");
  const canCompleteRefund = scope.can("payments.complete_manual");

  const [kind, setKind] = useState<AmendmentKind>("Cancellation");
  const [effectiveOn, setEffectiveOn] = useState(new Date().toISOString().slice(0, 10));
  const [reason, setReason] = useState("");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [priorActionId, setPriorActionId] = useState("");
  const [refundRequested, setRefundRequested] = useState("");
  const [refundReceiptId, setRefundReceiptId] = useState("");
  const [preview, setPreview] = useState<AmendmentPreview | null>(null);
  const [recordKey, setRecordKey] = useState<string>(() => generateKey());
  const [selectedReviewId, setSelectedReviewId] = useState<string | null>(null);
  const [refundDialogOpen, setRefundDialogOpen] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [savedNotice, setSavedNotice] = useState<string | null>(null);

  const { data: refundPos, refetch: refetchRefundPos } = useAmendmentRefund(scope.entityId, id, selectedReviewId);
  const { data: originalPayment } = usePaymentRecord(scope.entityId, refundPos?.originalPaymentId ?? "");
  const { data: refundEligibility, refetch: refetchEligibility } = usePaymentRefundEligibility(
    scope.entityId,
    refundPos?.originalPaymentId ?? null,
    Boolean(refundPos?.originalPaymentId)
  );

  const cancellationRecords = (history ?? []).filter(r => r.preview.terms.kind === "Cancellation");
  const terminationRecords = (history ?? []).filter(r => r.preview.terms.kind === "Termination");
  const refundRecords = (history ?? []).filter(r => r.preview.terms.kind === "Refund");

  const priorCandidates =
    kind === "Termination" || kind === "Refund"
      ? cancellationRecords
      : kind === "Release"
        ? terminationRecords
        : [];

  const handlePreview = async () => {
    if (!contract) return;
    setFormError(null);
    setSavedNotice(null);
    try {
      const res = await mutations.previewAmendment.mutateAsync({
        contractId: contract.id,
        body: {
          kind,
          expectedRevision: contract.revision,
          effectiveOn,
          reason: reason.trim(),
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          ...(priorActionId ? { priorActionId } : {}),
          ...(kind === "Refund" ? { refundRequested: Number(refundRequested) || 0 } : {}),
          ...(kind === "Refund" && refundReceiptId ? { refundReceiptId } : {})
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
      const rec = await mutations.recordAmendment.mutateAsync({
        contractId: contract.id,
        body: { terms: preview.terms, previewToken: preview.previewToken },
        key: recordKey
      });
      setPreview(null);
      setSavedNotice(t("messages.savedSuccess"));
      if (kind === "Refund") setSelectedReviewId(rec.id);
      await refetchHistory();
    } catch (e) {
      setFormError(getErrorMessage(e));
    }
  };

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <>
      <DocumentPage
        documentType={t("tasks.cancellation")}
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
          { label: t("fields.originalConsideration"), value: <RealEstateMoney amount={contract.totalConsideration} currencyCode={contract.currencyCode} /> },
          { label: t("fields.refundRequested"), value: <RealEstateMoney amount={refundPos?.requested ?? null} currencyCode={contract.currencyCode} /> },
          { label: t("fields.refundPaid"), value: <RealEstateMoney amount={refundPos?.paid ?? null} currencyCode={contract.currencyCode} /> },
          { label: t("fields.remainingRequested"), value: <RealEstateMoney amount={refundPos?.remainingRequested ?? null} currencyCode={contract.currencyCode} />, isEmphasized: true }
        ]}
        metadataSection={
          <div className={styles.stack}>
            {formError && <Alert variant="danger" title={t("messages.errorTitle")}>{formError}</Alert>}
            {savedNotice && <Alert variant="success">{savedNotice}</Alert>}
            <Alert variant="warning">{t("messages.refundGateNotice")}</Alert>
            <div className={styles.grid3}>
              <Select
                label={t("fields.eventType")}
                selectedKey={kind}
                onSelectionChange={k => { setKind((k as AmendmentKind) ?? "Cancellation"); setPriorActionId(""); setPreview(null); }}
                options={CANCELLATION_KINDS.map(k => ({ id: k, label: t(`enums.amendmentKind.${k}`) }))}
              />
              {priorCandidates.length > 0 && (
                <Select
                  label={t("fields.priorAction")}
                  selectedKey={priorActionId || null}
                  onSelectionChange={k => { setPriorActionId(String(k ?? "")); setPreview(null); }}
                  options={priorCandidates.map(r => ({
                    id: r.id,
                    label: `${t(`enums.amendmentKind.${r.preview.terms.kind}` as never)} — ${r.preview.terms.effectiveOn} (${r.preview.terms.reason})`
                  }))}
                />
              )}
              <TextField label={t("fields.effectiveOn")} type="date" value={effectiveOn} onChange={v => { setEffectiveOn(v); setPreview(null); }} inputDir="ltr" />
              <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={v => { setAuthorityReference(v); setPreview(null); }} />
              <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={v => { setEvidenceReference(v); setPreview(null); }} />
              <TextField label={t("fields.reason")} value={reason} onChange={v => { setReason(v); setPreview(null); }} isRequired />
              {kind === "Refund" && (
                <>
                  <TextField label={t("fields.refundRequested")} value={refundRequested} onChange={v => { setRefundRequested(v); setPreview(null); }} inputDir="ltr" />
                  <Select
                    label={t("fields.paymentReceipt")}
                    selectedKey={refundReceiptId || "__default__"}
                    onSelectionChange={k => { setRefundReceiptId(k === "__default__" ? "" : String(k ?? "")); setPreview(null); }}
                    options={[
                      { id: "__default__", label: "—" },
                      ...(sources?.credits ?? []).filter(c => c.paymentId).map(c => {
                        const pRec = paymentsPage?.items.find(p => p.id === c.paymentId);
                        return { id: c.paymentId!, label: `${pRec?.number ?? c.sourceReference} — ${c.original} ${c.currency}` };
                      }),
                      ...(paymentsPage?.items ?? [])
                        .filter(p => p.state === "Completed" && !(sources?.credits ?? []).some(c => c.paymentId === p.id))
                        .map(p => ({ id: p.id, label: `${p.number} — ${p.amount} ${p.currencyCode}` }))
                    ]}
                  />
                </>
              )}
            </div>
          </div>
        }
        linesSection={
          <div className={styles.stack}>
            {refundRecords.length > 0 && (
              <Surface title={t("actions.requestRefund")} padding="normal">
                <div className={styles.stack}>
                  <Select
                    label={t("fields.priorAction")}
                    selectedKey={selectedReviewId || null}
                    onSelectionChange={k => setSelectedReviewId(String(k ?? ""))}
                    options={refundRecords.map(r => ({
                      id: r.id,
                      label: `${r.preview.terms.effectiveOn} — ${r.preview.terms.refundRequested ?? 0} ${contract.currencyCode}`
                    }))}
                  />
                  {refundPos && (
                    <div className={styles.stack}>
                      <div className={styles.rowBetween}>
                        <RefundStateBadge status={refundPos.state} />
                        {canCreateRefund && refundEligibility?.eligible && refundPos.uncommittedRequest > 0 && originalPayment && (
                          <Button variant="primary" size="small" onPress={() => setRefundDialogOpen(true)}>
                            {t("actions.createRefundDraft")}
                          </Button>
                        )}
                      </div>
                      <div className={styles.summaryStrip}>
                        <div className={styles.summaryItem}>
                          <span className={styles.summaryLabel}>{t("fields.refundRequested")}</span>
                          <span className={styles.summaryValue}><RealEstateMoney amount={refundPos.requested} currencyCode={refundPos.currency} /></span>
                        </div>
                        <div className={styles.summaryItem}>
                          <span className={styles.summaryLabel}>{t("fields.refundPending")}</span>
                          <span className={styles.summaryValue}><RealEstateMoney amount={refundPos.pending} currencyCode={refundPos.currency} /></span>
                        </div>
                        <div className={styles.summaryItem}>
                          <span className={styles.summaryLabel}>{t("fields.refundPaid")}</span>
                          <span className={styles.summaryValue}><RealEstateMoney amount={refundPos.paid} currencyCode={refundPos.currency} /></span>
                        </div>
                        <div className={styles.summaryItem}>
                          <span className={styles.summaryLabel}>{t("fields.remainingRequested")}</span>
                          <span className={styles.summaryValue}><RealEstateMoney amount={refundPos.remainingRequested} currencyCode={refundPos.currency} /></span>
                        </div>
                        <div className={styles.summaryItem}>
                          <span className={styles.summaryLabel}>{t("fields.uncommittedRequest")}</span>
                          <span className={styles.summaryValue}><RealEstateMoney amount={refundPos.uncommittedRequest} currencyCode={refundPos.currency} /></span>
                        </div>
                      </div>
                      {refundPos.payments.length > 0 && (
                        <div className={styles.tableWrap}>
                          <Table>
                            <TableHeader>
                              <TableRow>
                                <TableHead>{t("fields.code")}</TableHead>
                                <TableHead>{t("fields.signedOn")}</TableHead>
                                <TableHead>{t("fields.amount")}</TableHead>
                                <TableHead>{t("fields.state")}</TableHead>
                                <TableHead>{t("actions.inspect")}</TableHead>
                              </TableRow>
                            </TableHeader>
                            <TableBody>
                              {refundPos.payments.map(p => (
                                <TableRow key={p.refundPaymentId}>
                                  <TableCell><BidiText>{p.paymentNumber}</BidiText></TableCell>
                                  <TableCell><RealEstateDate value={p.paymentDate} /></TableCell>
                                  <TableCell><RealEstateMoney amount={p.amount} currencyCode={p.currency} /></TableCell>
                                  <TableCell>{p.state}</TableCell>
                                  <TableCell>
                                    {(p.state === "Draft" || p.state === "Pending") && canCompleteRefund && (
                                      <Button
                                        variant="primary"
                                        size="small"
                                        onPress={async () => {
                                          await completeManualPayment.mutateAsync({ legalEntityId: scope.entityId, paymentId: p.refundPaymentId });
                                          await Promise.all([refetchRefundPos(), refetchEligibility()]);
                                        }}
                                      >
                                        {t("actions.completeRefundDraft")}
                                      </Button>
                                    )}
                                  </TableCell>
                                </TableRow>
                              ))}
                            </TableBody>
                          </Table>
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </Surface>
            )}

            <Surface title={t("fields.cancellationHistory")} padding="none">
              <div className={styles.tableWrap}>
                <Table layout="auto">
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.eventType")}</TableHead>
                      <TableHead>{t("fields.effectiveOn")}</TableHead>
                      <TableHead>{t("fields.reason")}</TableHead>
                      <TableHead>{t("fields.state")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {(history ?? []).length === 0 ? (
                      <TableRow><TableCell colSpan={4}>{t("messages.emptyAmendments")}</TableCell></TableRow>
                    ) : (
                      (history ?? []).map(rec => (
                        <TableRow key={rec.id}>
                          <TableCell>{t(`enums.amendmentKind.${rec.preview.terms.kind}` as never, { defaultValue: rec.preview.terms.kind })}</TableCell>
                          <TableCell><RealEstateDate value={rec.preview.terms.effectiveOn} /></TableCell>
                          <TableCell>{rec.preview.terms.reason}</TableCell>
                          <TableCell>{t(`enums.amendmentState.${rec.preview.state}` as never, { defaultValue: rec.preview.state })}</TableCell>
                        </TableRow>
                      ))
                    )}
                  </TableBody>
                </Table>
              </div>
            </Surface>
          </div>
        }
      />

      {originalPayment && (
        <RefundDialog
          payment={originalPayment}
          isOpen={refundDialogOpen}
          onOpenChange={setRefundDialogOpen}
          legalEntityId={scope.entityId}
          accounts={paymentAccounts ?? []}
          onSuccess={() => { refetchRefundPos(); refetchEligibility(); }}
        />
      )}
    </>
  );
}
