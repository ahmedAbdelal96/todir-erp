import React from "react";
import { useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { RecordPage } from "../../../components/pages/record-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useContract, useContractInstallments , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import {
  ContractBadge,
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
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const { data: contract, isLoading, isError, error, refetch } = useContract(scope.entityId, id);
  const { data: installments } = useContractInstallments(scope.entityId, id);

  if (isLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !contract) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <RecordPage
      title={t("tasks.contracts")}
      recordCode={contract.contractNumber}
      status="info"
      statusLabel={t(`enums.contractState.${contract.state}` as never, { defaultValue: contract.state })}
      headerActions={
        <div className={styles.row}>
          <ContractBadge status={contract.state} />
          <LegalEffectBadge status={contract.legalEffectState} />
          <FinanceEffectBadge status={contract.financeEffectState} />
          <PossessionBadge status={contract.possessionState} />
        </div>
      }
    >
      <div className={styles.stack}>
        <Alert variant="warning">{t("messages.contractGateNotice")}</Alert>

        <div className={styles.summaryStrip}>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.signedOn")}</span>
            <span className={styles.summaryValue}><RealEstateDate value={contract.signedOn} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.totalConsideration")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={contract.totalConsideration} currencyCode={contract.currencyCode} /></span>
          </div>
          <div className={styles.summaryItem}>
            <span className={styles.summaryLabel}>{t("fields.depositAmount")}</span>
            <span className={styles.summaryValue}><RealEstateMoney amount={contract.depositAmount} currencyCode={contract.depositCurrencyCode} /></span>
          </div>
        </div>

        <Surface title={t("fields.partyRole")} padding="none">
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
        </Surface>

        <Surface title={t("fields.paymentPlan")} padding="none">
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
        </Surface>
      </div>
    </RecordPage>
  );
}
