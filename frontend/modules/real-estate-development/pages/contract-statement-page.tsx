import React, { useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { RecordPage } from "../../../components/pages/record-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useCollections,
  useContract,
  useCreditReservations,
  useCustomerSources,
  useRealEstateScope
} from "../hooks/use-real-estate-queries.ts";
import {
  CoverageBadge,
  InstrumentBadge,
  MaturityBadge,
  RealEstateDate,
  RealEstateMoney,
  useRealEstateErrorMessage
} from "../components/real-estate-badges.tsx";
import type { ApplicationEvidence, ReceiptStatus, StatementInstallment } from "../types.ts";
import styles from "../real-estate.module.css";

export function ContractStatementPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const [agingDate, setAgingDate] = useState(new Date().toISOString().slice(0, 10));
  const { data: contract, isLoading: contractLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: statement, isLoading: stmtLoading } = useCollections(scope.entityId, { agingDate, contractId: id, page: 1, pageSize: 100 }, Boolean(id));
  const primaryBuyerId = contract?.parties.find(p => p.roleCode === "Buyer")?.partyId ?? contract?.parties[0]?.partyId ?? null;
  const { data: sources } = useCustomerSources(scope.entityId, primaryBuyerId, { page: 1, pageSize: 50 });
  const { data: creditHolds } = useCreditReservations(scope.entityId, id, Boolean(id));

  const deduped = useMemo(() => {
    const rowMap = new Map<string, StatementInstallment>();
    for (const item of statement?.items ?? []) {
      rowMap.set(`${item.contractId}-${item.revision}-${item.sequence}`, item);
    }
    const rows = Array.from(rowMap.values());

    const receiptMap = new Map<string, ReceiptStatus>();
    for (const r of statement?.receipts ?? []) {
      receiptMap.set(r.paymentId, r);
    }
    const receipts = Array.from(receiptMap.values());

    const appMap = new Map<string, ApplicationEvidence & { sequence: number }>();
    for (const row of rows) {
      for (const app of row.source?.applications ?? []) {
        appMap.set(app.applicationId, { ...app, sequence: row.sequence });
      }
    }
    const applications = Array.from(appMap.values());

    const isVerifiedPage = statement?.coverage === "VerifiedPage";
    const settledTotal = isVerifiedPage ? rows.reduce((sum, r) => sum + (r.source?.settled ?? 0), 0) : null;
    const outstandingTotal = isVerifiedPage ? rows.reduce((sum, r) => sum + (r.outstanding ?? 0), 0) : null;
    const paperTotal = rows.reduce((sum, r) => sum + r.instruments.reduce((acc, ins) => acc + ins.activeCoverage, 0), 0);

    const creditItems = sources?.credits ?? [];
    const unallocatedTotal = creditItems.some(c => c.available === null)
      ? null
      : creditItems.reduce((sum, c) => sum + (c.available ?? 0), 0);
    const reservedTotal = creditItems.reduce((sum, c) => sum + c.reserved, 0);

    return { rows, receipts, applications, settledTotal, outstandingTotal, paperTotal, unallocatedTotal, reservedTotal };
  }, [statement, sources]);

  if (contractLoading || stmtLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <RecordPage
      title={t("tasks.statement")}
      recordCode={contract.contractNumber}
      status="info"
      statusLabel={t(`enums.pageCoverage.${statement?.coverage ?? "NoData"}` as never, { defaultValue: statement?.coverage ?? "NoData" })}
      headerActions={
        <div className={styles.row}>
          <Button variant="primary" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/collect`)}>
            {t("actions.collectPayment")}
          </Button>
          <Button variant="secondary" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}`)}>
            {t("actions.viewDetails")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        <Alert variant="info">{t("messages.agingLimitationNotice")}</Alert>
        {statement?.coverage === "Incomplete" && <Alert variant="warning">{t("messages.unlinkedContractNotice")}</Alert>}

        <div className={styles.filterCard}>
          <div className={styles.rowBetween}>
            <TextField label={t("fields.agingDate")} type="date" value={agingDate} onChange={setAgingDate} inputDir="ltr" />
            <div className={styles.row}>
              <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/reschedule`)}>
                {t("actions.rescheduleInstallments")}
              </Button>
              <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/settlement`)}>
                {t("actions.earlySettlement")}
              </Button>
              <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/cancellation`)}>
                {t("actions.cancellationRefund")}
              </Button>
            </div>
          </div>
        </div>

        <div className={styles.summaryStrip}>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.originalConsideration")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={contract.totalConsideration} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.settledAmount")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={deduped.settledTotal} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.outstandingAmount")}</span>
            <span className={styles.summaryValue}>{deduped.outstandingTotal === null ? t("messages.unverifiedBalance") : <RealEstateMoney amount={deduped.outstandingTotal} currencyCode={contract.currencyCode} />}</span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.unallocatedCredit")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={deduped.unallocatedTotal} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.reservedAmount")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={deduped.reservedTotal} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.paperCoverage")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={deduped.paperTotal} currencyCode={contract.currencyCode} /></span>
          </div>
        </div>

        <Surface title={t("fields.paymentSchedule")} padding="none">
          <div className={styles.tableWrap}>
            <Table layout="auto">
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.sequence")}</TableHead>
                  <TableHead>{t("fields.componentCode")}</TableHead>
                  <TableHead>{t("fields.dueDate")}</TableHead>
                  <TableHead>{t("fields.maturity")}</TableHead>
                  <TableHead>{t("fields.contractAmount")}</TableHead>
                  <TableHead>{t("fields.settledAmount")}</TableHead>
                  <TableHead>{t("fields.outstandingAmount")}</TableHead>
                  <TableHead>{t("fields.coverage")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {deduped.rows.map(row => (
                  <TableRow key={`${row.revision}-${row.sequence}`}>
                    <TableCell><BidiText>{row.sequence}</BidiText></TableCell>
                    <TableCell>{t(`enums.componentCode.${row.component}` as never, { defaultValue: row.component })}</TableCell>
                    <TableCell><RealEstateDate value={row.dueDate} /></TableCell>
                    <TableCell><MaturityBadge status={row.maturity} /></TableCell>
                    <TableCell><RealEstateMoney amount={row.contractAmount} currencyCode={row.currency} /></TableCell>
                    <TableCell><RealEstateMoney amount={row.source?.settled ?? null} currencyCode={row.currency} /></TableCell>
                    <TableCell>{row.outstanding === null ? <span className={styles.mutedText}>{t("messages.unverifiedBalance")}</span> : <RealEstateMoney amount={row.outstanding} currencyCode={row.currency} />}</TableCell>
                    <TableCell>
                      <div className={styles.row}>
                        <CoverageBadge status={row.coverage} />
                        {row.source?.obligation.invoiceId && (
                          <Link to={`/invoicing/${encodeURIComponent(row.source.obligation.invoiceId)}`}>
                            {t("fields.invoiceId")}
                          </Link>
                        )}
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        </Surface>

        <Surface title={t("fields.paymentReceipt")} padding="none">
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.code")}</TableHead>
                  <TableHead>{t("fields.signedOn")}</TableHead>
                  <TableHead>{t("fields.receivedAmount")}</TableHead>
                  <TableHead>{t("fields.state")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {deduped.receipts.length === 0 ? (
                  <TableRow><TableCell colSpan={4}>{t("messages.noDepositLinkedYet")}</TableCell></TableRow>
                ) : (
                  deduped.receipts.map(r => (
                    <TableRow key={r.paymentId}>
                      <TableCell><Link to="/payments"><BidiText>{r.paymentNumber}</BidiText></Link></TableCell>
                      <TableCell><RealEstateDate value={r.paymentDate} /></TableCell>
                      <TableCell><RealEstateMoney amount={r.amount} currencyCode={r.currency} /></TableCell>
                      <TableCell>{r.state}</TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
        </Surface>

        {deduped.applications.length > 0 && (
          <Surface title={t("fields.allocatedAmount")} padding="none">
            <div className={styles.tableWrap}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.sequence")}</TableHead>
                    <TableHead>{t("fields.sourceReference")}</TableHead>
                    <TableHead>{t("fields.applicationDate")}</TableHead>
                    <TableHead>{t("fields.allocatedAmount")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {deduped.applications.map(app => (
                    <TableRow key={app.applicationId}>
                      <TableCell><BidiText>{app.sequence}</BidiText></TableCell>
                      <TableCell><BidiText>{app.creditReference}</BidiText></TableCell>
                      <TableCell><RealEstateDate value={app.appliedOn} /></TableCell>
                      <TableCell><RealEstateMoney amount={app.applied} currencyCode={app.creditCurrency} /></TableCell>
                      <TableCell>{app.reversedOn ? <RealEstateDate value={app.reversedOn} /> : t("enums.rowCoverage.Verified")}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </Surface>
        )}

        {(sources?.instruments.length ?? 0) > 0 && (
          <Surface title={t("fields.paperCoverage")} padding="none">
            <div className={styles.tableWrap}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.chequeMaturity")}</TableHead>
                    <TableHead>{t("fields.amount")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                    <TableHead>{t("actions.inspect")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {sources?.instruments.map(ins => (
                    <TableRow key={`${ins.seriesId}-${ins.version}`}>
                      <TableCell><RealEstateDate value={ins.maturity} /></TableCell>
                      <TableCell><RealEstateMoney amount={ins.amount} currencyCode={ins.currency} /></TableCell>
                      <TableCell><InstrumentBadge status={ins.state} /></TableCell>
                      <TableCell>
                        <Link to={`/real-estate-development/instruments?seriesId=${encodeURIComponent(ins.seriesId)}`}>{t("actions.viewDetails")}</Link>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </Surface>
        )}

        {(creditHolds?.length ?? 0) > 0 && (
          <Surface title={t("fields.reservedAmount")} padding="none">
            <div className={styles.tableWrap}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.sequence")}</TableHead>
                    <TableHead>{t("fields.reservedAmount")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {creditHolds?.map(ch => (
                    <TableRow key={ch.hold.id}>
                      <TableCell><BidiText>{ch.hold.sequence}</BidiText></TableCell>
                      <TableCell><RealEstateMoney amount={ch.hold.amount} currencyCode={contract.currencyCode} /></TableCell>
                      <TableCell>{t(`enums.creditHoldState.${ch.state}` as never, { defaultValue: ch.state })}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </Surface>
        )}
      </div>
    </RecordPage>
  );
}
