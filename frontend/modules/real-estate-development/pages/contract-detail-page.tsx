import React from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { RecordPage } from "../../../components/pages/record-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useAvailabilitySearch,
  useContract,
  useContractInstallments,
  useDevelopments,
  useOffer,
  useRealEstateScope,
  useReservation
} from "../hooks/use-real-estate-queries.ts";
import {
  FinanceEffectBadge,
  LegalEffectBadge,
  PossessionBadge,
  RealEstateDate,
  RealEstateMoney,
  useRealEstateErrorMessage
} from "../components/real-estate-badges.tsx";
import styles from "../real-estate.module.css";

export function ContractDetailPage(): React.JSX.Element {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const canStatement = scope.can("realestate.contract.read") && scope.can("subledger.statement.read") && scope.can("subledger.read") && scope.can("payments.read") && scope.can("invoicing.customer_invoice.read");
  const canCollect = scope.can("realestate.contract.manage") && scope.can("subledger.application.create");
  const canAmend = scope.can("realestate.contract.manage") && scope.can("subledger.statement.read");

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: installments } = useContractInstallments(scope.entityId, id);
  const { data: devs } = useDevelopments(scope.entityId);
  const { data: unitsPage } = useAvailabilitySearch(scope.entityId, { page: 1, pageSize: 100 });
  const { data: linkedReservation } = useReservation(scope.entityId, contract?.reservationId ?? null);
  const { data: linkedOffer } = useOffer(scope.entityId, contract?.offerId ?? null);

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  const dev = (devs ?? []).find(d => d.id === contract.developmentId);
  const unit = (unitsPage?.items ?? []).find(u => u.propertyRightId === contract.propertyRightId);
  const primaryBuyer = contract.parties.find(p => p.roleCode === "Buyer") ?? contract.parties[0];
  const depositAmount = contract.depositAmount ?? installments?.depositAmount ?? null;
  const depositCurrency = contract.depositCurrencyCode ?? installments?.depositCurrencyCode ?? contract.currencyCode;

  return (
    <RecordPage
      title={t("fields.saleContract")}
      recordCode={contract.contractNumber}
      status="info"
      statusLabel={t(`enums.contractState.${contract.state}` as never, { defaultValue: contract.state })}
      headerActions={
        <div className={styles.row}>
          <LegalEffectBadge status={contract.legalEffectState} />
          <FinanceEffectBadge status={contract.financeEffectState} />
          <PossessionBadge status={contract.possessionState} />
        </div>
      }
    >
      <div className={styles.stack}>
        <Alert variant="warning">{t("messages.contractGateNotice")}</Alert>
        {(canStatement || canCollect || canAmend) && (
          <div className={styles.filterCard}>
            <div className={styles.row}>
              {canStatement && (
                <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/statement`)}>
                  {t("actions.openStatement")}
                </Button>
              )}
              {canCollect && (
                <Button variant="primary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/collect`)}>
                  {t("actions.collectPayment")}
                </Button>
              )}
              {canAmend && (
                <>
                  <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/reschedule`)}>
                    {t("actions.rescheduleInstallments")}
                  </Button>
                  <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/settlement`)}>
                    {t("actions.earlySettlement")}
                  </Button>
                  <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/cancellation`)}>
                    {t("actions.cancellationRefund")}
                  </Button>
                  <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/assignment`)}>
                    {t("actions.buyerAssignment")}
                  </Button>
                  <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(id)}/swap`)}>
                    {t("actions.unitSwap")}
                  </Button>
                </>
              )}
            </div>
          </div>
        )}

        <div className={styles.summaryStrip}>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.development")}</span>
            <span className={styles.summaryValue}>{dev ? `${dev.developmentCode} — ${dev.displayName}` : "—"}</span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.unit")}</span>
            <span className={styles.summaryValue}>
              {unit ? `${unit.unitCode} (${t(`enums.unitType.${unit.unitType}`, { defaultValue: unit.unitType })})` : "—"}
            </span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.customer")}</span>
            <span className={styles.summaryValue}>{primaryBuyer?.partyNameSnapshot ?? "—"}</span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.signedOn")}</span>
            <span className={styles.summaryValue}><RealEstateDate value={contract.signedOn} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.totalConsideration")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={contract.totalConsideration} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.depositReference")}</span>
            <span className={styles.summaryValue}>
              {depositAmount !== null ? (
                <RealEstateMoney amount={depositAmount} currencyCode={depositCurrency} />
              ) : (
                t("messages.noDepositLinkedYet")
              )}
            </span>
          </div>
          {linkedReservation && (
            <div className={styles.summaryItem}>
              <span className={styles.summaryLabel}>{t("fields.reservation")}</span>
              <span className={styles.summaryValue}>
                <Link to="/real-estate-development/reservations"><BidiText>{linkedReservation.reservationNumber}</BidiText></Link>
              </span>
            </div>
          )}
          {linkedOffer && (
            <div className={styles.summaryItem}>
              <span className={styles.summaryLabel}>{t("fields.linkedOffer")}</span>
              <span className={styles.summaryValue}>
                <Link to={`/real-estate-development/offers/${encodeURIComponent(linkedOffer.id)}`}>
                  <BidiText>{`${linkedOffer.terms.unitCode} — ${t("fields.versionLabel", { value: linkedOffer.revision })}`}</BidiText>
                </Link>
              </span>
            </div>
          )}
        </div>

        <Surface title={t("fields.contractParties")} padding="none">
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.customer")}</TableHead>
                  <TableHead>{t("fields.partyRole")}</TableHead>
                  <TableHead>{t("fields.ownershipShare")}</TableHead>
                  <TableHead>{t("fields.liabilityBasis")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {contract.parties.map((p, idx) => (
                  <TableRow key={`${p.partyId}-${idx}`}>
                    <TableCell>{p.partyNameSnapshot}</TableCell>
                    <TableCell>{t(`enums.partyRole.${p.roleCode}`, { defaultValue: p.roleCode })}</TableCell>
                    <TableCell>{p.ownershipShare !== null ? <BidiText>{t("fields.percentLabel", { value: p.ownershipShare })}</BidiText> : "—"}</TableCell>
                    <TableCell>{t(`enums.liabilityBasis.${p.liabilityBasis}`, { defaultValue: p.liabilityBasis })}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        </Surface>

        <Surface title={t("fields.paymentSchedule")} padding="none">
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.sequence")}</TableHead>
                  <TableHead>{t("fields.componentCode")}</TableHead>
                  <TableHead>{t("fields.dueDateBasis")}</TableHead>
                  <TableHead>{t("fields.dueDate")}</TableHead>
                  <TableHead>{t("fields.amount")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {(installments?.installments ?? contract.schedule).map(line => (
                  <TableRow key={line.sequence}>
                    <TableCell><BidiText>{line.sequence}</BidiText></TableCell>
                    <TableCell>{t(`enums.componentCode.${line.componentCode}`, { defaultValue: line.componentCode })}</TableCell>
                    <TableCell>{t(`enums.dueDateBasis.${line.dueDateBasis}`, { defaultValue: line.dueDateBasis })}</TableCell>
                    <TableCell><RealEstateDate value={line.dueDate} /></TableCell>
                    <TableCell><RealEstateMoney amount={line.amount} currencyCode={line.currencyCode} /></TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        </Surface>
      </div>
    </RecordPage>
  );
}
