import React, { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Pagination } from "../../../components/primitives/pagination.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useContracts, useDevelopments , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import {
  ContractBadge,
  FinanceEffectBadge,
  LegalEffectBadge,
  RealEstateDate,
  RealEstateMoney,
  useRealEstateErrorMessage
} from "../components/real-estate-badges.tsx";
import styles from "../real-estate.module.css";

const CONTRACT_STATES = ["Recorded", "Disputed", "Terminated", "Superseded"] as const;
const LEGAL_STATES = ["PendingReview", "Blocked", "Effective"] as const;

export function ContractsPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const [developmentId, setDevelopmentId] = useState("");
  const [state, setState] = useState("");
  const [legalEffectState, setLegalEffectState] = useState("");
  const [page, setPage] = useState(1);

  const canManage = scope.can("realestate.contract.manage");
  const { data: devs } = useDevelopments(scope.entityId);
  const { data, isLoading, isError, error, refetch } = useContracts(scope.entityId, {
    ...(developmentId ? { developmentId } : {}),
    ...(state ? { state } : {}),
    ...(legalEffectState ? { legalEffectState } : {}),
    page,
    pageSize: 25
  });

  return (
    <ListPage
      title={t("tasks.contracts")}
      primaryAction={canManage ? { label: t("actions.registerContract"), onPress: () => navigate("/real-estate-development/contracts/new") } : undefined}
      secondaryActions={<Button variant="secondary" onPress={() => refetch()}>{t("actions.refresh")}</Button>}
      filterBar={
        <div className={styles.filterCard}>
          <div className={styles.grid3}>
            <Select
              label={t("fields.development")}
              selectedKey={developmentId || "__all__"}
              onSelectionChange={k => { setDevelopmentId(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
              options={[{ id: "__all__", label: t("filters.allDevelopments") }, ...(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))]}
            />
            <Select
              label={t("fields.state")}
              selectedKey={state || "__all__"}
              onSelectionChange={k => { setState(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
              options={[{ id: "__all__", label: t("filters.allStatuses") }, ...CONTRACT_STATES.map(s => ({ id: s, label: t(`enums.contractState.${s}`) }))]}
            />
            <Select
              label={t("fields.legalEffectState")}
              selectedKey={legalEffectState || "__all__"}
              onSelectionChange={k => { setLegalEffectState(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
              options={[{ id: "__all__", label: t("filters.allStatuses") }, ...LEGAL_STATES.map(s => ({ id: s, label: t(`enums.legalEffectState.${s}`) }))]}
            />
          </div>
        </div>
      }
      pagination={
        data && (page > 1 || data.hasMore) ? (
          <Pagination page={page} totalPages={data.hasMore ? page + 1 : page} onPageChange={setPage} />
        ) : undefined
      }
    >
      <Surface padding="none">
        {isLoading ? (
          <LoadingState message={t("messages.loading")} />
        ) : isError ? (
          <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />
        ) : !data || data.items.length === 0 ? (
          <EmptyState
            title={t("messages.emptyContracts")}
            action={canManage ? <Button variant="primary" onPress={() => navigate("/real-estate-development/contracts/new")}>{t("actions.registerContract")}</Button> : undefined}
          />
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t("fields.contractNumber")}</TableHead>
                <TableHead>{t("fields.signedOn")}</TableHead>
                <TableHead>{t("fields.totalConsideration")}</TableHead>
                <TableHead>{t("fields.state")}</TableHead>
                <TableHead>{t("fields.legalEffectState")}</TableHead>
                <TableHead>{t("fields.financeEffectState")}</TableHead>
                <TableHead>{t("actions.viewDetails")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.items.map(c => (
                <TableRow key={c.id} onClick={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(c.id)}`)} style={{ cursor: "pointer" }}>
                  <TableCell><BidiText>{c.contractNumber}</BidiText></TableCell>
                  <TableCell><RealEstateDate value={c.signedOn} /></TableCell>
                  <TableCell><RealEstateMoney amount={c.totalConsideration} currencyCode={c.currencyCode} /></TableCell>
                  <TableCell><ContractBadge status={c.state} /></TableCell>
                  <TableCell><LegalEffectBadge status={c.legalEffectState} /></TableCell>
                  <TableCell><FinanceEffectBadge status={c.financeEffectState} /></TableCell>
                  <TableCell>
                    <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(c.id)}`)}>
                      {t("actions.viewDetails")}
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Surface>
    </ListPage>
  );
}
