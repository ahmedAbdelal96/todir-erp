import React, { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { usePartyList } from "../../directory/public.ts";
import { bankingApi } from "../../banking/public.ts";
import { useOpenItemsQuery } from "../../subledger/public.ts";
import { generateKey } from "../../../core/api/http-client.ts";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useCustomerSources,
  useInstrumentBankEvidence,
  useInstrumentEvents,
  useRealEstateMutations,
  useRealEstateScope
} from "../hooks/use-real-estate-queries.ts";
import { InstrumentBadge, RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { InstrumentBatchResult, InstrumentRow } from "../types.ts";
import styles from "../real-estate.module.css";

interface BatchRowDraft {
  rowId: string;
  instrumentId: string;
  partyId: string;
  beneficiary: string;
  bank: string;
  numberLastFour: string;
  maturity: string;
  amount: string;
  currency: string;
  custodian: string;
  evidenceReference: string;
  openItemId: string;
  allocationAmount: string;
  status?: string;
  errorCode?: string | null;
}

function emptyBatchRow(defaultCurrency: string): BatchRowDraft {
  return {
    rowId: generateKey(),
    instrumentId: generateKey(),
    partyId: "",
    beneficiary: "",
    bank: "",
    numberLastFour: "",
    maturity: new Date().toISOString().slice(0, 10),
    amount: "",
    currency: defaultCurrency || "EGP",
    custodian: "",
    evidenceReference: "",
    openItemId: "",
    allocationAmount: ""
  };
}

export function InstrumentsPage(): React.JSX.Element {
  const [searchParams] = useSearchParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const canIncoming = scope.can("payments.incoming.create");
  const canOutgoing = scope.can("payments.outgoing.create");
  const canReconcile = scope.can("payments.provider.reconcile");
  const canCancelOrReplace = scope.can("payments.cancel_pending");
  const canStatementAlloc = scope.can("subledger.statement.read");
  const canBankAccounts = scope.can("banking.accounts.read");
  const canBankStatements = scope.can("banking.statements.read");

  // --- RE-UX07b: Register & Series Lookup ---
  const [selectedPartyId, setSelectedPartyId] = useState("");
  const [activeSeriesId, setActiveSeriesId] = useState(searchParams.get("seriesId") ?? "");
  const [inspectVersion, setInspectVersion] = useState<number | null>(null);

  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const { data: customerSources, refetch: refetchSources } = useCustomerSources(scope.entityId, selectedPartyId || null, { page: 1, pageSize: 50 });
  const { data: events, refetch: refetchEvents } = useInstrumentEvents(scope.entityId, activeSeriesId || null, 0);
  const { data: bankEvidence, isError: bankEvidenceMissing } = useInstrumentBankEvidence(
    scope.entityId,
    activeSeriesId || null,
    inspectVersion,
    Boolean(activeSeriesId && inspectVersion && canBankStatements)
  );
  const { data: openItemsPage } = useOpenItemsQuery({
    legalEntityId: scope.entityId,
    limit: 50
  });

  // Banking treasury accounts & statements for presentation/clearance
  const { data: treasuryAccounts } = useQuery({
    queryKey: ["real-estate-development", scope.entityId, "banking-accounts"],
    queryFn: () => bankingApi.listAccounts(scope.entityId, { page: 1, pageSize: 50 }),
    enabled: Boolean(scope.entityId && canBankAccounts)
  });

  // --- RE-UX07a: Batch Registration ---
  const [batchOpen, setBatchOpen] = useState(false);
  const [batchDirection, setBatchDirection] = useState<"incoming" | "outgoing">("incoming");
  const [batchId, setBatchId] = useState<string>(() => generateKey());
  const [occurredOn, setOccurredOn] = useState(new Date().toISOString().slice(0, 10));
  const [rows, setRows] = useState<BatchRowDraft[]>(() => [emptyBatchRow(scope.baseCurrencyCode)]);
  const [batchResult, setBatchResult] = useState<InstrumentBatchResult | null>(null);
  const [batchError, setBatchError] = useState<string | null>(null);

  // --- RE-UX07b: Lifecycle Event Dialog ---
  const [eventDialogOpen, setEventDialogOpen] = useState(false);
  const [eventType, setEventType] = useState<string>("Presented");
  const [eventDate, setEventDate] = useState(new Date().toISOString().slice(0, 10));
  const [eventCustodian, setEventCustodian] = useState("");
  const [eventEvidence, setEventEvidence] = useState("");
  const [treasuryAccountId, setTreasuryAccountId] = useState("");
  const [statementId, setStatementId] = useState("");
  const [statementLineId, setStatementLineId] = useState("");
  const [replaceNumberLastFour, setReplaceNumberLastFour] = useState("");
  const [replaceMaturity, setReplaceMaturity] = useState(new Date().toISOString().slice(0, 10));
  const [eventError, setEventError] = useState<string | null>(null);

  const { data: statementsPage } = useQuery({
    queryKey: ["real-estate-development", scope.entityId, "banking-statements", treasuryAccountId],
    queryFn: () => bankingApi.listStatements(scope.entityId, treasuryAccountId, 1, 25),
    enabled: Boolean(scope.entityId && treasuryAccountId && canBankStatements)
  });

  const { data: statementLinesPage } = useQuery({
    queryKey: ["real-estate-development", scope.entityId, "banking-lines", statementId],
    queryFn: () => bankingApi.listStatementLines(scope.entityId, statementId, 1, 50),
    enabled: Boolean(scope.entityId && statementId && canBankStatements)
  });

  useEffect(() => {
    if (!selectedPartyId && parties?.items[0]) {
      setSelectedPartyId(parties.items[0].id);
    }
  }, [parties, selectedPartyId]);

  const latestEvent = events && events.length > 0 ? events[events.length - 1] : null;

  const submitBatch = async (filterStatuses?: readonly string[]) => {
    setBatchError(null);
    const targetRows = rows.filter(r => !filterStatuses || !r.status || filterStatuses.includes(r.status));
    if (targetRows.length === 0) return;

    const payloadRows: InstrumentRow[] = targetRows.map(r => ({
      rowId: r.rowId,
      command: {
        eventType: batchDirection === "incoming" ? "Received" : "Issued",
        expectedVersion: 0,
        occurredOn,
        custodian: r.custodian.trim(),
        evidenceReference: r.evidenceReference.trim(),
        face: {
          instrumentId: r.instrumentId,
          partyId: r.partyId,
          beneficiary: r.beneficiary.trim(),
          bank: r.bank.trim(),
          numberLastFour: r.numberLastFour.trim(),
          maturity: r.maturity,
          amount: Number(r.amount) || 0,
          currency: r.currency.trim() || scope.baseCurrencyCode || "EGP",
          ...(batchDirection === "incoming" && canStatementAlloc && r.openItemId && Number(r.allocationAmount) > 0
            ? { allocations: [{ openItemId: r.openItemId, amount: Number(r.allocationAmount) }] }
            : {}),
          ...(batchDirection === "outgoing" ? { outgoing: true } : {})
        }
      }
    }));

    try {
      const res = await mutations.registerInstrumentBatch.mutateAsync({
        direction: batchDirection,
        batch: { batchId, rows: payloadRows }
      });
      setBatchResult(res);
      setRows(prev =>
        prev.map(r => {
          const matched = res.rows.find(x => x.rowId === r.rowId);
          return matched ? { ...r, status: matched.status, errorCode: matched.errorCode } : r;
        })
      );
      const firstAccepted = res.rows.find(x => x.status === "Accepted" && x.recorded);
      if (firstAccepted?.recorded) {
        setActiveSeriesId(firstAccepted.recorded.seriesId);
      }
      await refetchSources();
    } catch (e) {
      setBatchError(getErrorMessage(e));
    }
  };

  const handleRecordInstrumentEvent = async () => {
    if (!activeSeriesId || !latestEvent) return;
    setEventError(null);
    try {
      await mutations.recordInstrumentEvent.mutateAsync({
        seriesId: activeSeriesId,
        body: {
          eventType,
          expectedVersion: latestEvent.version,
          occurredOn: eventDate,
          custodian: eventCustodian.trim() || latestEvent.custodian,
          evidenceReference: eventEvidence.trim(),
          ...(eventType === "Presented" && treasuryAccountId ? { treasuryAccountId } : {}),
          ...((eventType === "ClearanceReported" || eventType === "Returned") && statementLineId ? { statementLineId } : {}),
          ...(eventType === "Replaced"
            ? {
                face: {
                  instrumentId: generateKey(),
                  partyId: latestEvent.face.partyId,
                  beneficiary: latestEvent.face.beneficiary,
                  bank: latestEvent.face.bank,
                  numberLastFour: replaceNumberLastFour.trim(),
                  maturity: replaceMaturity,
                  amount: latestEvent.face.amount,
                  currency: latestEvent.face.currency,
                  ...(latestEvent.face.allocations ? { allocations: latestEvent.face.allocations } : {}),
                  ...(latestEvent.face.outgoing ? { outgoing: true } : {})
                }
              }
            : {})
        }
      });
      setEventDialogOpen(false);
      setEventEvidence("");
      await refetchEvents();
      await refetchSources();
    } catch (e) {
      setEventError(getErrorMessage(e));
    }
  };

  return (
    <>
      <ListPage
        title={t("tasks.instruments")}
        primaryAction={
          canIncoming || canOutgoing
            ? {
                label: t("actions.registerBatch"),
                onPress: () => {
                  setBatchId(generateKey());
                  setBatchResult(null);
                  setBatchError(null);
                  setRows([emptyBatchRow(scope.baseCurrencyCode)]);
                  setBatchOpen(true);
                }
              }
            : undefined
        }
        secondaryActions={<Button variant="secondary" onPress={() => { refetchSources(); refetchEvents(); }}>{t("actions.refresh")}</Button>}
        filterBar={
          <div className={styles.filterCard}>
            <div className={styles.grid2}>
              <Select
                label={t("fields.customer")}
                selectedKey={selectedPartyId || null}
                onSelectionChange={k => { setSelectedPartyId(String(k ?? "")); setActiveSeriesId(""); }}
                options={(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))}
              />
            </div>
          </div>
        }
      >
        <div className={styles.stack}>
          <Alert variant="warning">{t("messages.chequePaperOnlyNotice")}</Alert>
          {!selectedPartyId && <Alert variant="info">{t("messages.selectCustomerForCheques")}</Alert>}

          <Surface title={t("tasks.instruments")} padding="none">
            <div className={styles.tableWrap}>
              <Table layout="auto">
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.chequeReference")}</TableHead>
                    <TableHead>{t("fields.customer")}</TableHead>
                    <TableHead>{t("fields.chequeMaturity")}</TableHead>
                    <TableHead>{t("fields.amount")}</TableHead>
                    <TableHead>{t("fields.obligationCoverage")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                    <TableHead>{t("actions.inspect")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {(customerSources?.instruments ?? []).length === 0 ? (
                    <TableRow><TableCell colSpan={7}>{t("messages.emptyInstruments")}</TableCell></TableRow>
                  ) : (
                    (customerSources?.instruments ?? []).map((ins, idx) => {
                      const covered = (ins.allocations ?? []).reduce((acc, a) => acc + a.amount, 0);
                      const partyLabel = parties?.items.find(p => p.id === selectedPartyId)?.displayName ?? "—";
                      return (
                        <TableRow key={`${ins.seriesId}-${ins.version}`} onClick={() => setActiveSeriesId(ins.seriesId)} style={{ cursor: "pointer" }}>
                          <TableCell><BidiText>{ins.instrumentId.slice(-6).toUpperCase()}</BidiText></TableCell>
                          <TableCell>{partyLabel}</TableCell>
                          <TableCell><RealEstateDate value={ins.maturity} /></TableCell>
                          <TableCell><RealEstateMoney amount={ins.amount} currencyCode={ins.currency} /></TableCell>
                          <TableCell>{covered > 0 ? <RealEstateMoney amount={covered} currencyCode={ins.currency} /> : "—"}</TableCell>
                          <TableCell><InstrumentBadge status={ins.state} /></TableCell>
                          <TableCell>
                            <Button variant="secondary" size="small" onPress={() => setActiveSeriesId(ins.seriesId)}>
                              {t("actions.viewDetails")}
                            </Button>
                          </TableCell>
                        </TableRow>
                      );
                    })
                  )}
                </TableBody>
              </Table>
            </div>
          </Surface>

          {activeSeriesId && (
            <Surface title={t("fields.eventType")} padding="none">
              {latestEvent && (
                <div className={styles.row}>
                  <Button variant="primary" size="small" onPress={() => setEventDialogOpen(true)}>
                    {t("actions.recordInstrumentEvent")}
                  </Button>
                </div>
              )}
              <div className={styles.tableWrap}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.revision")}</TableHead>
                      <TableHead>{t("fields.eventType")}</TableHead>
                      <TableHead>{t("fields.state")}</TableHead>
                      <TableHead>{t("fields.occurrenceDate")}</TableHead>
                      <TableHead>{t("fields.custodian")}</TableHead>
                      <TableHead>{t("fields.evidenceReference")}</TableHead>
                      <TableHead>{t("fields.financialEffect")}</TableHead>
                      <TableHead>{t("actions.verifyBankEvidence")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {(events ?? []).map(ev => (
                      <TableRow key={ev.version}>
                        <TableCell><BidiText>{ev.version}</BidiText></TableCell>
                        <TableCell>{ev.eventType}</TableCell>
                        <TableCell><InstrumentBadge status={ev.state} /></TableCell>
                        <TableCell><RealEstateDate value={ev.occurredOn} /></TableCell>
                        <TableCell>{ev.custodian}</TableCell>
                        <TableCell><BidiText>{ev.evidenceReference}</BidiText></TableCell>
                        <TableCell>{ev.financialEffect}</TableCell>
                        <TableCell>
                          {ev.bankEvidence && canBankStatements ? (
                            <Button variant="secondary" size="small" onPress={() => setInspectVersion(ev.version)}>
                              {t("actions.verifyBankEvidence")}
                            </Button>
                          ) : "—"}
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
              {inspectVersion !== null && bankEvidence && (
                <div style={{ padding: "1rem" }}>
                  <Alert variant={bankEvidence.status === "Verified" ? "success" : "warning"}>
                    {t(`enums.bankReconciliationStatus.${bankEvidence.status}` as never, { defaultValue: bankEvidence.status })} — <BidiText>{bankEvidence.recorded.reference}</BidiText>
                  </Alert>
                </div>
              )}
              {inspectVersion !== null && bankEvidenceMissing && (
                <div style={{ padding: "1rem" }}>
                  <Alert variant="warning">{t("enums.bankReconciliationStatus.ReconciliationRequired")}</Alert>
                </div>
              )}
            </Surface>
          )}
        </div>
      </ListPage>

      <Dialog
        isOpen={batchOpen}
        onClose={() => setBatchOpen(false)}
        title={t("actions.registerBatch")}
        size="wide"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setBatchOpen(false)}>{t("actions.close")}</Button>
            {batchResult && batchResult.unknown > 0 && (
              <Button variant="secondary" onPress={() => submitBatch(["Unknown"])}>
                {t("actions.retryUnknown")}
              </Button>
            )}
            <Button variant="primary" isDisabled={mutations.registerInstrumentBatch.isPending} onPress={() => submitBatch(["Rejected"])}>
              {t("actions.registerBatch")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {batchError && <Alert variant="danger" title={t("messages.errorTitle")}>{batchError}</Alert>}
          <Alert variant="info">{t("messages.chequePaperOnlyNotice")}</Alert>
          {batchResult && (
            <Alert variant={batchResult.rejected > 0 || batchResult.unknown > 0 ? "warning" : "success"}>
              {t("messages.batchResultSummary", {
                accepted: batchResult.accepted,
                total: batchResult.rows.length,
                rejected: batchResult.rejected,
                unknown: batchResult.unknown
              })}
            </Alert>
          )}
          <div className={styles.grid2}>
            <Select
              label={t("fields.eventType")}
              selectedKey={batchDirection}
              onSelectionChange={k => setBatchDirection((k as "incoming" | "outgoing") ?? "incoming")}
              options={[
                ...(canIncoming ? [{ id: "incoming", label: t("enums.instrumentState.Received") }] : []),
                ...(canOutgoing ? [{ id: "outgoing", label: t("enums.instrumentState.Issued") }] : [])
              ]}
            />
            <TextField label={t("fields.occurrenceDate")} type="date" value={occurredOn} onChange={setOccurredOn} inputDir="ltr" />
          </div>
          {rows.map((r, idx) => (
            <div key={r.rowId} className={styles.filterCard}>
              <div className={styles.grid3}>
                <Select
                  label={t("fields.customer")}
                  selectedKey={r.partyId || null}
                  onSelectionChange={k => setRows(prev => prev.map((x, i) => i === idx ? { ...x, partyId: String(k ?? "") } : x))}
                  options={(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))}
                />
                <TextField label={t("fields.beneficiary")} value={r.beneficiary} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, beneficiary: v } : x))} />
                <TextField label={t("fields.bankName")} value={r.bank} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, bank: v } : x))} />
                <TextField label={t("fields.numberLastFour")} value={r.numberLastFour} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, numberLastFour: v } : x))} inputDir="ltr" />
                <TextField label={t("fields.chequeMaturity")} type="date" value={r.maturity} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, maturity: v } : x))} inputDir="ltr" />
                <TextField label={t("fields.amount")} value={r.amount} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, amount: v } : x))} inputDir="ltr" />
                <TextField label={t("fields.custodian")} value={r.custodian} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, custodian: v } : x))} />
                <TextField label={t("fields.evidenceReference")} value={r.evidenceReference} onChange={v => setRows(prev => prev.map((x, i) => i === idx ? { ...x, evidenceReference: v } : x))} />
                {batchDirection === "incoming" && canStatementAlloc && (
                  <Select
                    label={t("fields.openItemId")}
                    selectedKey={r.openItemId || "__none__"}
                    onSelectionChange={k => setRows(prev => prev.map((x, i) => i === idx ? { ...x, openItemId: k === "__none__" ? "" : String(k ?? "") } : x))}
                    options={[{ id: "__none__", label: "—" }, ...(openItemsPage?.items ?? []).map(oi => ({ id: oi.id, label: `${oi.sourceDisplayNumber ?? oi.sourceReference} — ${oi.openTransactionAmount}` }))]}
                  />
                )}
              </div>
              {r.status && r.status !== "Accepted" && (
                <Alert variant="danger">{r.errorCode ?? r.status}</Alert>
              )}
            </div>
          ))}
          <Button variant="secondary" size="small" onPress={() => setRows(prev => [...prev, emptyBatchRow(scope.baseCurrencyCode)])}>
            {t("actions.addRow")}
          </Button>
        </div>
      </Dialog>

      <Dialog
        isOpen={eventDialogOpen}
        onClose={() => setEventDialogOpen(false)}
        title={t("actions.recordInstrumentEvent")}
        size="medium"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setEventDialogOpen(false)}>{t("actions.cancel")}</Button>
            <Button variant="primary" isDisabled={!eventEvidence.trim() || mutations.recordInstrumentEvent.isPending} onPress={handleRecordInstrumentEvent}>
              {t("actions.save")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {eventError && <Alert variant="danger" title={t("messages.errorTitle")}>{eventError}</Alert>}
          <Select
            label={t("fields.eventType")}
            selectedKey={eventType}
            onSelectionChange={k => setEventType(String(k ?? "Presented"))}
            options={[
              { id: "Transferred", label: t("enums.instrumentState.Transferred") },
              { id: "Presented", label: t("enums.instrumentState.Presented") },
              ...(canReconcile ? [{ id: "ClearanceReported", label: t("enums.instrumentState.ClearanceReported") }] : []),
              ...(canReconcile ? [{ id: "Returned", label: t("enums.instrumentState.Returned") }] : []),
              ...(canCancelOrReplace ? [{ id: "Replaced", label: t("enums.instrumentState.Replaced") }] : []),
              ...(canCancelOrReplace ? [{ id: "Cancelled", label: t("enums.instrumentState.Cancelled") }] : [])
            ]}
          />
          <TextField label={t("fields.occurrenceDate")} type="date" value={eventDate} onChange={setEventDate} inputDir="ltr" />
          <TextField label={t("fields.custodian")} value={eventCustodian} onChange={setEventCustodian} />
          <TextField label={t("fields.evidenceReference")} value={eventEvidence} onChange={setEventEvidence} isRequired />
          {(eventType === "Presented" || eventType === "ClearanceReported" || eventType === "Returned") && canBankAccounts && (
            <Select
              label={t("fields.treasuryAccount")}
              selectedKey={treasuryAccountId || "__none__"}
              onSelectionChange={k => { setTreasuryAccountId(k === "__none__" ? "" : String(k ?? "")); setStatementId(""); setStatementLineId(""); }}
              options={[{ id: "__none__", label: "—" }, ...(treasuryAccounts?.items ?? []).map(a => ({ id: a.id, label: `${a.code} — ${a.name}` }))]}
            />
          )}
          {(eventType === "ClearanceReported" || eventType === "Returned") && treasuryAccountId && canBankStatements && (
            <>
              <Select
                label={t("fields.statementId")}
                selectedKey={statementId || "__none__"}
                onSelectionChange={k => { setStatementId(k === "__none__" ? "" : String(k ?? "")); setStatementLineId(""); }}
                options={[{ id: "__none__", label: "—" }, ...(statementsPage?.items ?? []).map(s => ({ id: s.id, label: `${s.closingDate ?? s.openingDate ?? ""} — ${s.statementNumber}` }))]}
              />
              {statementId && (
                <Select
                  label={t("fields.statementLineId")}
                  selectedKey={statementLineId || "__none__"}
                  onSelectionChange={k => setStatementLineId(k === "__none__" ? "" : String(k ?? ""))}
                  options={[{ id: "__none__", label: "—" }, ...(statementLinesPage?.items ?? []).map(l => ({ id: l.id, label: `${l.bookingDate} — ${l.amount} ${l.currencyCode} (${l.reference ?? ""})` }))]}
                />
              )}
            </>
          )}
          {eventType === "Replaced" && (
            <div className={styles.grid2}>
              <TextField label={t("fields.numberLastFour")} value={replaceNumberLastFour} onChange={setReplaceNumberLastFour} inputDir="ltr" isRequired />
              <TextField label={t("fields.chequeMaturity")} type="date" value={replaceMaturity} onChange={setReplaceMaturity} inputDir="ltr" />
            </div>
          )}
        </div>
      </Dialog>
    </>
  );
}
