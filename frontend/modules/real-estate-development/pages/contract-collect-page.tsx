import React, { useMemo, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ReceivePaymentDialog, ReversalDialog, usePaymentAccounts, usePaymentList } from "../../payments/public.ts";
import { useOpenItemsQuery } from "../../subledger/public.ts";
import { useCustomerInvoices } from "../../invoicing/public.ts";
import type { PaymentRecord } from "../../payments/public.ts";
import { generateKey, httpClient } from "../../../core/api/http-client.ts";
import { DocumentPage } from "../../../components/pages/document-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useContract,
  useContractInstallments,
  useContracts,
  useCreditReservations,
  useCustomerSources,
  useIssuedObligations,
  useRealEstateMutations,
  useRealEstateScope
} from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { InstallmentAllocation } from "../types.ts";
import styles from "../real-estate.module.css";

interface AllocationLineDraft {
  contractId: string;
  revision: number;
  sequence: number;
  amount: string;
}

export function ContractCollectPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const initialSeq = Number(searchParams.get("sequence") ?? "1") || 1;

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: installmentsData } = useContractInstallments(scope.entityId, id);
  const { data: contractsPage } = useContracts(scope.entityId, { page: 1, pageSize: 50 });
  const { data: positions, refetch: refetchPositions } = useIssuedObligations(scope.entityId, id);
  const { data: holds, refetch: refetchHolds } = useCreditReservations(scope.entityId, id);

  const primaryBuyerId = contract?.parties.find(p => p.roleCode === "Buyer")?.partyId ?? contract?.parties[0]?.partyId ?? null;
  const { data: sources, refetch: refetchSources } = useCustomerSources(scope.entityId, primaryBuyerId, { page: 1, pageSize: 50 });
  const { data: paymentAccounts } = usePaymentAccounts(scope.entityId);
  const { data: paymentsPage, refetch: refetchPayments } = usePaymentList({
    legalEntityId: scope.entityId,
    ...(primaryBuyerId ? { partyId: primaryBuyerId } : {}),
    page: 1,
    pageSize: 50
  });
  const { data: invoicesPage } = useCustomerInvoices({
    legalEntityId: scope.entityId,
    ...(primaryBuyerId ? { partyId: primaryBuyerId } : {}),
    page: 1,
    pageSize: 50
  });
  const { data: openItemsPage } = useOpenItemsQuery({
    legalEntityId: scope.entityId,
    ...(primaryBuyerId ? { partyId: primaryBuyerId } : {}),
    limit: 50
  });

  const canManage = scope.can("realestate.contract.manage") && scope.can("subledger.application.create");
  const canCreatePayment = scope.can("payments.incoming.create");
  const canReverseApp = scope.can("subledger.application.reverse");
  const canReversePayment = scope.can("payments.reverse");

  // Receipt & Allocation state (with stable Idempotency-Key for safe retry)
  const [selectedPaymentId, setSelectedPaymentId] = useState("");
  const [applicationDate, setApplicationDate] = useState(new Date().toISOString().slice(0, 10));
  const [settlementDate, setSettlementDate] = useState(new Date().toISOString().slice(0, 10));
  const [selectedReservationId, setSelectedReservationId] = useState("");
  const [lines, setLines] = useState<AllocationLineDraft[]>([
    { contractId: id, revision: 1, sequence: initialSeq, amount: "" }
  ]);
  const [pendingApplyKey, setPendingApplyKey] = useState<string>(() => generateKey());
  const [applyError, setApplyError] = useState<string | null>(null);
  const [applySuccess, setApplySuccess] = useState<string | null>(null);
  const [lastResult, setLastResult] = useState<{ batchId: string; totalApplied: number; linesCount: number; alreadyApplied: boolean } | null>(null);

  // Link Issued Obligation Dialog
  const [linkOpen, setLinkOpen] = useState(false);
  const [linkSeq, setLinkSeq] = useState(String(initialSeq));
  const [linkInvoiceId, setLinkInvoiceId] = useState("");
  const [linkOpenItemId, setLinkOpenItemId] = useState("");
  const [linkEvidence, setLinkEvidence] = useState("");
  const [linkError, setLinkError] = useState<string | null>(null);

  // Credit Hold Dialog
  const [holdOpen, setHoldOpen] = useState(false);
  const [holdSeq, setHoldSeq] = useState(String(initialSeq));
  const [holdAmount, setHoldAmount] = useState("");
  const [holdError, setHoldError] = useState<string | null>(null);

  // Payments Owner Dialogs
  const [receiveOpen, setReceiveOpen] = useState(false);
  const [reversePaymentTarget, setReversePaymentTarget] = useState<PaymentRecord | null>(null);

  // Reverse Application Dialog
  const [reverseAppId, setReverseAppId] = useState<string | null>(null);
  const [reverseReason, setReverseReason] = useState("");
  const [reverseAppError, setReverseAppError] = useState<string | null>(null);

  const eligibleCredits = useMemo(() => {
    const items = (sources?.credits ?? []).filter(c => c.paymentId !== null);
    return items;
  }, [sources]);

  const selectedCredit = eligibleCredits.find(c => c.paymentId === selectedPaymentId);
  const completedPayments = useMemo(
    () => (paymentsPage?.items ?? []).filter(p => p.state === "Completed" && (!contract || p.currencyCode === contract.currencyCode)),
    [paymentsPage, contract]
  );

  const totalAllocatedInput = lines.reduce((sum, l) => sum + (Number(l.amount) || 0), 0);

  const handleApply = async () => {
    if (!selectedPaymentId) return;
    setApplyError(null);
    setApplySuccess(null);
    const parsedLines: InstallmentAllocation[] = lines
      .filter(l => (Number(l.amount) || 0) > 0)
      .map(l => ({
        contractId: l.contractId,
        revision: Number(l.revision) || (contract?.revision ?? 1),
        sequence: Number(l.sequence),
        amount: Number(l.amount)
      }));
    if (parsedLines.length === 0) {
      setApplyError(t("errors.realestate.allocation_invalid"));
      return;
    }
    try {
      const res = await mutations.applyReceipt.mutateAsync({
        body: {
          paymentId: selectedPaymentId,
          applicationDate,
          settlementDate,
          lines: parsedLines,
          ...(selectedReservationId ? { reservationId: selectedReservationId } : {})
        },
        key: pendingApplyKey
      });
      setPendingApplyKey(generateKey());
      const appliedSum = parsedLines.reduce((acc, x) => acc + x.amount, 0);
      setLastResult({
        batchId: res.batchId,
        totalApplied: appliedSum,
        linesCount: parsedLines.length,
        alreadyApplied: Boolean(res.alreadyApplied)
      });
      setLines([{ contractId: contract?.id ?? id, revision: contract?.revision ?? 1, sequence: initialSeq, amount: "" }]);
      setApplySuccess(t("messages.savedSuccess"));
      setSelectedReservationId("");
      await Promise.all([refetchPositions(), refetchHolds(), refetchSources(), refetchPayments()]);
    } catch (e) {
      // Preserve pendingApplyKey so retrying recovers the exact operation safely
      setApplyError(getErrorMessage(e));
    }
  };

  const handleLinkObligation = async () => {
    if (!contract || !primaryBuyerId || !linkInvoiceId || !linkOpenItemId || !linkEvidence.trim()) return;
    setLinkError(null);
    try {
      await mutations.linkIssuedObligation.mutateAsync({
        body: {
          contractId: contract.id,
          revision: contract.revision,
          sequence: Number(linkSeq),
          invoiceId: linkInvoiceId,
          openItemId: linkOpenItemId,
          buyerId: primaryBuyerId,
          evidence: linkEvidence.trim()
        }
      });
      setLinkOpen(false);
      setLinkEvidence("");
      await refetchPositions();
    } catch (e) {
      setLinkError(getErrorMessage(e));
    }
  };

  const handleReserveCredit = async () => {
    if (!contract || !selectedPaymentId || !(Number(holdAmount) > 0)) return;
    setHoldError(null);
    try {
      await mutations.reserveCredit.mutateAsync({
        body: {
          id: generateKey(),
          contractId: contract.id,
          revision: contract.revision,
          sequence: Number(holdSeq),
          paymentId: selectedPaymentId,
          amount: Number(holdAmount)
        }
      });
      setHoldOpen(false);
      setHoldAmount("");
      await Promise.all([refetchHolds(), refetchSources()]);
    } catch (e) {
      setHoldError(getErrorMessage(e));
    }
  };

  const handleReleaseHold = async (hold: { id: string; contractId: string; revision: number; sequence: number; paymentId: string; amount: number }) => {
    setApplyError(null);
    try {
      await mutations.releaseCredit.mutateAsync({ body: hold });
      await Promise.all([refetchHolds(), refetchSources()]);
    } catch (e) {
      setApplyError(getErrorMessage(e));
    }
  };

  const handleReverseApplication = async () => {
    if (!reverseAppId || !reverseReason.trim()) return;
    setReverseAppError(null);
    try {
      await httpClient("/api/v1/subledger/applications/" + encodeURIComponent(reverseAppId) + "/reverse", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          legalEntityId: { value: scope.entityId },
          applicationId: reverseAppId,
          idempotencyKey: generateKey(),
          effectiveDate: applicationDate,
          reason: reverseReason.trim()
        })
      });
      setReverseAppId(null);
      setReverseReason("");
      await Promise.all([refetchPositions(), refetchSources(), refetchPayments()]);
    } catch (e) {
      setReverseAppError(getErrorMessage(e));
    }
  };

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <>
      <DocumentPage
        documentType={t("tasks.collectPayment")}
        documentNumber={contract.contractNumber}
        headerActions={
          <div className={styles.row}>
            {canCreatePayment && (
              <Button variant="secondary" onPress={() => setReceiveOpen(true)}>
                {t("actions.collectPayment")}
              </Button>
            )}
            {canManage && (
              <Button variant="secondary" onPress={() => setLinkOpen(true)}>
                {t("actions.linkObligation")}
              </Button>
            )}
            {canManage && (
              <Button variant="primary" isDisabled={!selectedPaymentId || mutations.applyReceipt.isPending} onPress={handleApply}>
                {t("actions.applyReceipt")}
              </Button>
            )}
          </div>
        }
        summaryItems={[
          { label: t("fields.receivedAmount"), value: <RealEstateMoney amount={selectedCredit?.original ?? null} currencyCode={contract.currencyCode} /> },
          { label: t("fields.reservedAmount"), value: <RealEstateMoney amount={selectedCredit?.reserved ?? null} currencyCode={contract.currencyCode} /> },
          { label: t("fields.availableAmount"), value: <RealEstateMoney amount={selectedCredit?.available ?? null} currencyCode={contract.currencyCode} /> },
          { label: t("fields.allocatedAmount"), value: <RealEstateMoney amount={totalAllocatedInput} currencyCode={contract.currencyCode} />, isEmphasized: true }
        ]}
        metadataSection={
          <div className={styles.stack}>
            {applyError && <Alert variant="danger" title={t("messages.errorTitle")}>{applyError}</Alert>}
            {applySuccess && <Alert variant="success">{applySuccess}</Alert>}
            <Alert variant="info">{t("messages.paymentRecoveryNotice")}</Alert>
            <div className={styles.grid3}>
              <Select
                label={t("fields.paymentReceipt")}
                selectedKey={selectedPaymentId || null}
                onSelectionChange={k => { setSelectedPaymentId(String(k ?? "")); setLastResult(null); }}
                options={[
                  ...eligibleCredits.map(c => {
                    const pRec = completedPayments.find(p => p.id === c.paymentId);
                    const receiptNo = pRec?.number ?? c.sourceReference;
                    const datePart = pRec?.paymentDate ? ` · ${pRec.paymentDate}` : "";
                    return {
                      id: c.paymentId!,
                      label: `${receiptNo}${datePart} — ${c.original} ${c.currency} (${t("fields.availableAmount")}: ${c.available ?? 0})`
                    };
                  }),
                  ...completedPayments
                    .filter(p => !eligibleCredits.some(c => c.paymentId === p.id))
                    .map(p => ({ id: p.id, label: `${p.number} · ${p.paymentDate} — ${p.amount} ${p.currencyCode}` }))
                ]}
              />
              <TextField label={t("fields.applicationDate")} type="date" value={applicationDate} onChange={setApplicationDate} inputDir="ltr" />
              <TextField label={t("fields.settlementDate")} type="date" value={settlementDate} onChange={setSettlementDate} inputDir="ltr" />
            </div>
            {canManage && selectedPaymentId && (
              <div className={styles.row}>
                <Button variant="secondary" size="small" onPress={() => setHoldOpen(true)}>
                  {t("actions.reserveCredit")}
                </Button>
                {canReversePayment && (() => {
                  const pRec = completedPayments.find(p => p.id === selectedPaymentId);
                  return pRec ? (
                    <Button variant="danger" size="small" onPress={() => setReversePaymentTarget(pRec)}>
                      {t("actions.reverseReceipt")}
                    </Button>
                  ) : null;
                })()}
              </div>
            )}
          </div>
        }
        linesSection={
          <div className={styles.stack}>
            <div className={styles.summaryStrip}>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.receivedAmount")}</span>
                <span className={styles.summaryValue}><RealEstateMoney amount={selectedCredit?.original ?? null} currencyCode={contract.currencyCode} /></span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.allocatedAmount")}</span>
                <span className={styles.summaryValue}><RealEstateMoney amount={totalAllocatedInput} currencyCode={contract.currencyCode} /></span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.reservedAmount")}</span>
                <span className={styles.summaryValue}><RealEstateMoney amount={selectedCredit?.reserved ?? null} currencyCode={contract.currencyCode} /></span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.availableAmount")}</span>
                <span className={styles.summaryValue}><RealEstateMoney amount={selectedCredit?.available ?? null} currencyCode={contract.currencyCode} /></span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.remainingAfterAllocation")}</span>
                <span className={styles.summaryValue}>
                  <RealEstateMoney
                    amount={selectedCredit?.available !== undefined && selectedCredit?.available !== null ? Math.max(0, selectedCredit.available - totalAllocatedInput) : null}
                    currencyCode={contract.currencyCode}
                  />
                </span>
              </div>
            </div>

            {lastResult && (
              <Alert variant="success">
                <div className={styles.rowBetween}>
                  <span>
                    {t("messages.persistedAllocationResult")}: <RealEstateMoney amount={lastResult.totalApplied} currencyCode={contract.currencyCode} /> ({lastResult.linesCount})
                  </span>
                  <Button variant="secondary" size="small" onPress={() => setLastResult(null)}>
                    {t("actions.newAllocation")}
                  </Button>
                </div>
              </Alert>
            )}

            <Surface title={t("actions.applyReceipt")} padding="normal">
              <div className={styles.stack}>
                <div className={styles.row}>
                  <Button
                    variant="secondary"
                    size="small"
                    onPress={() => setLines(prev => [...prev, { contractId: contract.id, revision: contract.revision, sequence: 1, amount: "" }])}
                  >
                    {t("actions.addRow")}
                  </Button>
                </div>
                {lines.map((line, idx) => (
                  <div key={idx} className={styles.grid3}>
                    <Select
                      label={t("fields.saleContract")}
                      selectedKey={line.contractId}
                      onSelectionChange={k => setLines(prev => prev.map((r, i) => i === idx ? { ...r, contractId: String(k ?? contract.id) } : r))}
                      options={(contractsPage?.items ?? [contract]).map(c => ({ id: c.id, label: c.contractNumber }))}
                    />
                    <Select
                      label={t("fields.sequence")}
                      selectedKey={String(line.sequence)}
                      onSelectionChange={k => setLines(prev => prev.map((r, i) => i === idx ? { ...r, sequence: Number(k ?? 1) } : r))}
                      options={(installmentsData?.installments ?? contract.schedule).map(s => ({
                        id: String(s.sequence),
                        label: `#${s.sequence} — ${t(`enums.componentCode.${s.componentCode}` as never, { defaultValue: s.componentCode })} (${s.amount})`
                      }))}
                    />
                    <div className={styles.row}>
                      <TextField
                        label={t("fields.amount")}
                        value={line.amount}
                        onChange={v => setLines(prev => prev.map((r, i) => i === idx ? { ...r, amount: v } : r))}
                        inputDir="ltr"
                      />
                      <Button
                        variant="secondary"
                        size="small"
                        isDisabled={lines.length <= 1}
                        onPress={() => setLines(prev => prev.filter((_, i) => i !== idx))}
                      >
                        {t("actions.removeRow")}
                      </Button>
                    </div>
                  </div>
                ))}
              </div>
            </Surface>

            <Surface title={t("fields.paymentSchedule")} padding="none">
              <div className={styles.tableWrap}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.sequence")}</TableHead>
                      <TableHead>{t("fields.dueDate")}</TableHead>
                      <TableHead>{t("fields.contractAmount")}</TableHead>
                      <TableHead>{t("fields.settledAmount")}</TableHead>
                      <TableHead>{t("fields.outstandingAmount")}</TableHead>
                      <TableHead>{t("actions.inspect")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {(positions ?? []).map(pos => (
                      <TableRow key={`${pos.obligation.revision}-${pos.obligation.sequence}`}>
                        <TableCell><BidiText>{pos.obligation.sequence}</BidiText></TableCell>
                        <TableCell><RealEstateDate value={pos.dueDate} /></TableCell>
                        <TableCell><RealEstateMoney amount={pos.original} currencyCode={pos.currency} /></TableCell>
                        <TableCell><RealEstateMoney amount={pos.settled} currencyCode={pos.currency} /></TableCell>
                        <TableCell><RealEstateMoney amount={pos.outstanding} currencyCode={pos.currency} /></TableCell>
                        <TableCell>
                          <div className={styles.row}>
                            {canReverseApp && pos.applications.filter(a => !a.reversedOn).map(app => (
                              <Button key={app.applicationId} variant="secondary" size="small" onPress={() => setReverseAppId(app.applicationId)}>
                                {t("actions.reverseApplication")}
                              </Button>
                            ))}
                          </div>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            </Surface>

            {(holds?.length ?? 0) > 0 && (
              <Surface title={t("fields.reservedAmount")} padding="none">
                <div className={styles.tableWrap}>
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("fields.sequence")}</TableHead>
                        <TableHead>{t("fields.reservedAmount")}</TableHead>
                        <TableHead>{t("fields.state")}</TableHead>
                        <TableHead>{t("actions.inspect")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {(holds ?? []).map(ch => (
                        <TableRow key={ch.hold.id}>
                          <TableCell><BidiText>{ch.hold.sequence}</BidiText></TableCell>
                          <TableCell><RealEstateMoney amount={ch.hold.amount} currencyCode={contract.currencyCode} /></TableCell>
                          <TableCell>{t(`enums.creditHoldState.${ch.state}` as never, { defaultValue: ch.state })}</TableCell>
                          <TableCell>
                            {ch.state === "Reserved" && canManage && (
                              <div className={styles.row}>
                                <Button
                                  variant="primary"
                                  size="small"
                                  onPress={() => {
                                    setSelectedPaymentId(ch.hold.paymentId);
                                    setSelectedReservationId(ch.hold.id);
                                    setLines([{ contractId: ch.hold.contractId, revision: ch.hold.revision, sequence: ch.hold.sequence, amount: String(ch.hold.amount) }]);
                                  }}
                                >
                                  {t("actions.applyReceipt")}
                                </Button>
                                <Button variant="secondary" size="small" onPress={() => handleReleaseHold(ch.hold)}>
                                  {t("actions.releaseCredit")}
                                </Button>
                              </div>
                            )}
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
              </Surface>
            )}
          </div>
        }
      />

      <ReceivePaymentDialog
        isOpen={receiveOpen}
        onOpenChange={setReceiveOpen}
        legalEntityId={scope.entityId}
        accounts={paymentAccounts ?? []}
        onSuccess={() => { refetchPayments(); refetchSources(); }}
      />

      {reversePaymentTarget && (
        <ReversalDialog
          isOpen
          onOpenChange={open => { if (!open) setReversePaymentTarget(null); }}
          legalEntityId={scope.entityId}
          payment={reversePaymentTarget}
          onSuccess={() => { setReversePaymentTarget(null); refetchPayments(); refetchSources(); }}
        />
      )}

      <Dialog
        isOpen={linkOpen}
        onClose={() => setLinkOpen(false)}
        title={t("actions.linkObligation")}
        size="medium"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setLinkOpen(false)}>{t("actions.cancel")}</Button>
            <Button variant="primary" isDisabled={!linkInvoiceId || !linkOpenItemId || !linkEvidence.trim() || mutations.linkIssuedObligation.isPending} onPress={handleLinkObligation}>
              {t("actions.save")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {linkError && <Alert variant="danger" title={t("messages.errorTitle")}>{linkError}</Alert>}
          <Select
            label={t("fields.sequence")}
            selectedKey={linkSeq}
            onSelectionChange={k => setLinkSeq(String(k ?? "1"))}
            options={(installmentsData?.installments ?? contract.schedule).map(s => ({
              id: String(s.sequence),
              label: `#${s.sequence} — ${s.amount} ${s.currencyCode}`
            }))}
          />
          <Select
            label={t("fields.invoiceId")}
            selectedKey={linkInvoiceId || null}
            onSelectionChange={k => setLinkInvoiceId(String(k ?? ""))}
            options={(invoicesPage?.items ?? []).map(inv => ({ id: inv.id, label: `${inv.documentNumber ?? inv.id} — ${inv.total ?? ""}` }))}
          />
          <Select
            label={t("fields.openItemId")}
            selectedKey={linkOpenItemId || null}
            onSelectionChange={k => setLinkOpenItemId(String(k ?? ""))}
            options={(openItemsPage?.items ?? []).map(oi => ({ id: oi.id, label: `${oi.sourceDisplayNumber ?? oi.sourceReference} — ${oi.openTransactionAmount}` }))}
          />
          <TextField label={t("fields.evidenceReference")} value={linkEvidence} onChange={setLinkEvidence} isRequired />
        </div>
      </Dialog>

      <Dialog
        isOpen={holdOpen}
        onClose={() => setHoldOpen(false)}
        title={t("actions.reserveCredit")}
        size="small"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setHoldOpen(false)}>{t("actions.cancel")}</Button>
            <Button variant="primary" isDisabled={!(Number(holdAmount) > 0) || mutations.reserveCredit.isPending} onPress={handleReserveCredit}>
              {t("actions.reserveCredit")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {holdError && <Alert variant="danger" title={t("messages.errorTitle")}>{holdError}</Alert>}
          <Select
            label={t("fields.sequence")}
            selectedKey={holdSeq}
            onSelectionChange={k => setHoldSeq(String(k ?? "1"))}
            options={(installmentsData?.installments ?? contract.schedule).map(s => ({
              id: String(s.sequence),
              label: `#${s.sequence} — ${s.amount} ${s.currencyCode}`
            }))}
          />
          <TextField label={t("fields.reservedAmount")} value={holdAmount} onChange={setHoldAmount} inputDir="ltr" isRequired />
        </div>
      </Dialog>

      <Dialog
        isOpen={Boolean(reverseAppId)}
        onClose={() => setReverseAppId(null)}
        title={t("actions.reverseApplication")}
        size="small"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setReverseAppId(null)}>{t("actions.cancel")}</Button>
            <Button variant="danger" isDisabled={!reverseReason.trim()} onPress={handleReverseApplication}>
              {t("actions.confirmAction")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {reverseAppError && <Alert variant="danger" title={t("messages.errorTitle")}>{reverseAppError}</Alert>}
          <TextField label={t("fields.reason")} value={reverseReason} onChange={setReverseReason} isRequired />
        </div>
      </Dialog>
    </>
  );
}
