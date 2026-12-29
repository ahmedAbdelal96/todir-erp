import React, { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { usePartyList } from "../../directory/public.ts";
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
import { useAvailabilitySearch, useDevelopments, useOffers, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { OfferBadge, RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import styles from "../real-estate.module.css";

const OFFER_STATES = ["Draft", "Issued", "Withdrawn", "Expired", "Accepted"] as const;

export function OffersPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const [developmentId, setDevelopmentId] = useState("");
  const [state, setState] = useState("");
  const [page, setPage] = useState(1);

  const canManage = scope.can("realestate.offer.manage");
  const { data: devs } = useDevelopments(scope.entityId);
  const { data: unitsPage } = useAvailabilitySearch(scope.entityId, { page: 1, pageSize: 100 });
  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const devMap = new Map((devs ?? []).map(d => [d.id, `${d.developmentCode} — ${d.displayName}`]));
  const unitByRightMap = new Map((unitsPage?.items ?? []).map(u => [u.propertyRightId, u.unitCode]));
  const partyMap = new Map((parties?.items ?? []).map(p => [p.id, p.displayName]));
  const { data, isLoading, isError, error, refetch } = useOffers(scope.entityId, {
    ...(developmentId ? { developmentId } : {}),
    ...(state ? { state } : {}),
    page,
    pageSize: 25
  });

  return (
    <ListPage
      title={t("tasks.offers")}
      primaryAction={canManage ? { label: t("actions.prepareOffer"), onPress: () => navigate("/real-estate-development/offers/new") } : undefined}
      secondaryActions={<Button variant="secondary" onPress={() => refetch()}>{t("actions.refresh")}</Button>}
      filterBar={
        <div className={styles.filterCard}>
          <div className={styles.grid2}>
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
              options={[{ id: "__all__", label: t("filters.allStatuses") }, ...OFFER_STATES.map(s => ({ id: s, label: t(`enums.offerState.${s}`) }))]}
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
            title={t("messages.emptyOffers")}
            action={canManage ? <Button variant="primary" onPress={() => navigate("/real-estate-development/offers/new")}>{t("actions.prepareOffer")}</Button> : undefined}
          />
        ) : (
          <div className={styles.tableWrap}>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.unit")}</TableHead>
                  <TableHead>{t("fields.development")}</TableHead>
                  <TableHead>{t("fields.customer")}</TableHead>
                  <TableHead>{t("fields.revision")}</TableHead>
                  <TableHead>{t("fields.negotiatedPrice")}</TableHead>
                  <TableHead>{t("fields.validUntil")}</TableHead>
                  <TableHead>{t("fields.state")}</TableHead>
                  <TableHead>{t("actions.viewDetails")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.items.map(offer => (
                  <TableRow key={offer.id} onClick={() => navigate(`/real-estate-development/offers/${encodeURIComponent(offer.id)}`)} style={{ cursor: "pointer" }}>
                    <TableCell><BidiText>{unitByRightMap.get(offer.propertyRightId) ?? "—"}</BidiText></TableCell>
                    <TableCell>{devMap.get(offer.developmentId) ?? "—"}</TableCell>
                    <TableCell>{offer.customerPartyId ? (partyMap.get(offer.customerPartyId) ?? "—") : "—"}</TableCell>
                    <TableCell><BidiText>{t("fields.versionLabel", { value: offer.currentRevision })}</BidiText></TableCell>
                    <TableCell><RealEstateMoney amount={offer.negotiatedPrice} currencyCode={offer.currencyCode} /></TableCell>
                    <TableCell><RealEstateDate value={offer.validUntil} /></TableCell>
                    <TableCell><OfferBadge status={offer.state} /></TableCell>
                    <TableCell>
                      <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/offers/${encodeURIComponent(offer.id)}`)}>
                        {t("actions.viewDetails")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        )}
      </Surface>
    </ListPage>
  );
}
