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
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useAvailabilitySearch, useDevelopments, useRealEstateMutations, useReservation, useReservations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { DepositBadge, RealEstateDate, RealEstateMoney, ReservationBadge, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import { LinkDepositDialog, ReservationActionDialog } from "../components/commercial-dialogs.tsx";
import type { ReservationSummaryDto } from "../types.ts";
import styles from "../real-estate.module.css";

const RESERVATION_STATES = ["Reserved", "Held", "Converted", "Released", "Disputed", "Expired"] as const;

export function ReservationsPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const [developmentId, setDevelopmentId] = useState("");
  const [state, setState] = useState("");
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<ReservationSummaryDto | null>(null);
  const [dialogMode, setDialogMode] = useState<"deposit" | "cancel" | "dispute" | null>(null);
  const [banner, setBanner] = useState<string | null>(null);

  const canManage = scope.can("realestate.reservation.manage");
  const canLinkDeposit = canManage && scope.can("payments.read");
  const canContract = scope.can("realestate.contract.manage");

  const { data: devs } = useDevelopments(scope.entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const { data: unitsPage } = useAvailabilitySearch(scope.entityId, { page: 1, pageSize: 100 });
  const { data: selectedDetail } = useReservation(scope.entityId, selected?.id ?? null);
  const devMap = new Map((devs ?? []).map(d => [d.id, `${d.developmentCode} — ${d.displayName}`]));
  const partyMap = new Map((parties?.items ?? []).map(p => [p.id, p.displayName]));
  const unitByRightMap = new Map((unitsPage?.items ?? []).map(u => [u.propertyRightId, `${u.unitCode} (${t(`enums.unitType.${u.unitType}`, { defaultValue: u.unitType })})`]));
  const { data, isLoading, isError, error, refetch } = useReservations(scope.entityId, {
    ...(developmentId ? { developmentId } : {}),
    ...(state ? { state } : {}),
    page,
    pageSize: 25
  });

  const handleExpireHolds = async () => {
    setBanner(null);
    const res = await mutations.expireHolds.mutateAsync();
    setBanner(t("messages.expiredHoldsResult", { count: res.expiredCount }));
  };

  const isProtected = Boolean(selected && (selected.depositPaymentId !== null || selected.state === "Disputed" || selected.state === "Converted" || selected.state === "Released"));
  const selectedUnitLabels = (selectedDetail?.propertyRightIds ?? []).map(rid => unitByRightMap.get(rid)).filter(Boolean);

  return (
    <>
      <ListPage
        title={t("tasks.reservations")}
        secondaryActions={
          <div className={styles.row}>
            {canManage && (
              <Button variant="secondary" isDisabled={mutations.expireHolds.isPending} onPress={handleExpireHolds}>
                {t("actions.expireHolds")}
              </Button>
            )}
            <Button variant="secondary" onPress={() => refetch()}>{t("actions.refresh")}</Button>
          </div>
        }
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
                options={[{ id: "__all__", label: t("filters.allStatuses") }, ...RESERVATION_STATES.map(s => ({ id: s, label: t(`enums.reservationState.${s}`) }))]}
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
        <div className={styles.stack}>
          {banner && <Alert variant="info">{banner}</Alert>}
          <Surface padding="none">
            {isLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : isError ? (
              <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />
            ) : !data || data.items.length === 0 ? (
              <EmptyState title={t("messages.emptyReservations")} />
            ) : (
              <div className={styles.tableWrap}>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.reservationNumber")}</TableHead>
                      <TableHead>{t("fields.development")}</TableHead>
                      <TableHead>{t("fields.customer")}</TableHead>
                      <TableHead>{t("fields.state")}</TableHead>
                      <TableHead>{t("fields.depositState")}</TableHead>
                      <TableHead>{t("fields.depositAmount")}</TableHead>
                      <TableHead>{t("fields.inquiryDate")}</TableHead>
                      <TableHead>{t("actions.inspect")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {data.items.map(res => (
                      <TableRow key={res.id} onClick={() => setSelected(res)} style={{ cursor: "pointer" }}>
                        <TableCell><BidiText>{res.reservationNumber}</BidiText></TableCell>
                        <TableCell>{devMap.get(res.developmentId) ?? "—"}</TableCell>
                        <TableCell>{res.customerPartyId ? (partyMap.get(res.customerPartyId) ?? "—") : "—"}</TableCell>
                        <TableCell><ReservationBadge status={res.state} /></TableCell>
                        <TableCell><DepositBadge status={res.depositState} /></TableCell>
                        <TableCell><RealEstateMoney amount={res.depositAmount} currencyCode={res.depositCurrencyCode} /></TableCell>
                        <TableCell><RealEstateDate value={res.createdAt.slice(0, 10)} /></TableCell>
                        <TableCell>
                          <Button variant="secondary" size="small" onPress={() => setSelected(res)}>{t("actions.viewDetails")}</Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            )}
          </Surface>
        </div>
      </ListPage>

      <Dialog
        isOpen={Boolean(selected) && !dialogMode}
        onClose={() => setSelected(null)}
        title={selected?.reservationNumber ?? t("tasks.reservations")}
        size="medium"
      >
        {selected && (
          <div className={styles.stack}>
            <div className={styles.row}>
              <ReservationBadge status={selected.state} />
              <DepositBadge status={selected.depositState} />
            </div>
            {(selected.depositPaymentId !== null || selected.state === "Disputed") && (
              <Alert variant="warning">{t("messages.reservationProtectedNotice")}</Alert>
            )}
            <div className={styles.summaryStrip}>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.development")}</span>
                <span className={styles.summaryValue}>{devMap.get(selected.developmentId) ?? "—"}</span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.unit")}</span>
                <span className={styles.summaryValue}>
                  {selectedUnitLabels.length > 0 ? selectedUnitLabels.join("، ") : "—"}
                </span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.customer")}</span>
                <span className={styles.summaryValue}>
                  {selected.customerPartyId ? (partyMap.get(selected.customerPartyId) ?? "—") : "—"}
                </span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.depositAmount")}</span>
                <span className={styles.summaryValue}>
                  {selected.depositPaymentId ? (
                    <RealEstateMoney amount={selected.depositAmount} currencyCode={selected.depositCurrencyCode} />
                  ) : (
                    t("messages.noDepositLinkedYet")
                  )}
                </span>
              </div>
            </div>
            {selected.state === "Reserved" && (
              <div className={styles.row}>
                {canLinkDeposit && !selected.depositPaymentId && (
                  <Button variant="primary" onPress={() => setDialogMode("deposit")}>{t("actions.linkDeposit")}</Button>
                )}
                {canContract && (
                  <Button
                    variant={!canLinkDeposit || selected.depositPaymentId ? "primary" : "secondary"}
                    onPress={() => navigate(`/real-estate-development/contracts/new?reservationId=${encodeURIComponent(selected.id)}`)}
                  >
                    {t("actions.convertToContract")}
                  </Button>
                )}
              </div>
            )}
            {canManage && (selected.state === "Reserved" || !isProtected) && (
              <div className={styles.dangerSection}>
                <span className={styles.mutedText}>{t("messages.destructiveActionWarning")}</span>
                <div className={styles.row}>
                  {selected.state === "Reserved" && (
                    <Button variant="secondary" onPress={() => setDialogMode("dispute")}>{t("actions.disputeReservation")}</Button>
                  )}
                  {!isProtected && (
                    <Button variant="danger" onPress={() => setDialogMode("cancel")}>{t("actions.cancelReservation")}</Button>
                  )}
                </div>
              </div>
            )}
          </div>
        )}
      </Dialog>

      {selected && dialogMode === "deposit" && (
        <LinkDepositDialog entityId={scope.entityId} reservation={selected} isOpen onClose={() => { setDialogMode(null); setSelected(null); }} />
      )}
      {selected && (dialogMode === "cancel" || dialogMode === "dispute") && (
        <ReservationActionDialog entityId={scope.entityId} mode={dialogMode} reservation={selected} isOpen onClose={() => { setDialogMode(null); setSelected(null); }} />
      )}
    </>
  );
}
