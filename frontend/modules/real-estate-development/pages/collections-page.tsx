import React, { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { usePartyList } from "../../directory/public.ts";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Pagination } from "../../../components/primitives/pagination.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useAvailabilitySearch, useCollections, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { CoverageBadge, MaturityBadge, RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { StatementInstallment } from "../types.ts";
import styles from "../real-estate.module.css";

const MATURITY_STATES = ["Due", "Overdue", "Future", "Conditional", "Settled", "PastDateUnverified"] as const;
const COMPONENTS = ["DOWNPAYMENT", "INSTALLMENT", "HANDOVER", "MAINTENANCE", "UnitPrice"] as const;

export function CollectionsPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const [agingDate, setAgingDate] = useState(new Date().toISOString().slice(0, 10));
  const [search, setSearch] = useState("");
  const [buyerId, setBuyerId] = useState("");
  const [propertyRightId, setPropertyRightId] = useState("");
  const [component, setComponent] = useState("");
  const [maturity, setMaturity] = useState("");
  const [dueFrom, setDueFrom] = useState("");
  const [dueTo, setDueTo] = useState("");
  const [page, setPage] = useState(1);
  const [mobileFiltersOpen, setMobileFiltersOpen] = useState(false);

  const [eventRow, setEventRow] = useState<StatementInstallment | null>(null);
  const [occurrenceDate, setOccurrenceDate] = useState(new Date().toISOString().slice(0, 10));
  const [triggerReference, setTriggerReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [eventError, setEventError] = useState<string | null>(null);

  const canCollect = scope.can("realestate.contract.manage") && scope.can("subledger.application.create");
  const canRecordEvent = scope.can("realestate.contract.manage") && scope.can("realestate.authority.verify");

  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const { data: units } = useAvailabilitySearch(scope.entityId, { page: 1, pageSize: 100 });
  const partyMap = new Map((parties?.items ?? []).map(p => [p.id, p.displayName]));

  const { data, isLoading, isError, error, refetch } = useCollections(scope.entityId, {
    agingDate,
    ...(search.trim() ? { search: search.trim() } : {}),
    ...(buyerId ? { buyerId } : {}),
    ...(propertyRightId ? { propertyRightId } : {}),
    ...(component ? { component } : {}),
    ...(maturity ? { maturity } : {}),
    ...(dueFrom ? { dueFrom } : {}),
    ...(dueTo ? { dueTo } : {}),
    page,
    pageSize: 50
  });

  const handleRecordEvent = async () => {
    if (!eventRow) return;
    setEventError(null);
    try {
      await mutations.recordScheduleEvent.mutateAsync({
        contractId: eventRow.contractId,
        body: {
          revision: eventRow.revision,
          sequence: eventRow.sequence,
          occurrenceDate,
          triggerReference: triggerReference.trim(),
          evidenceReference: evidenceReference.trim()
        }
      });
      setEventRow(null);
      setTriggerReference("");
      setEvidenceReference("");
    } catch (e) {
      setEventError(getErrorMessage(e));
    }
  };

  return (
    <>
      <ListPage
        title={t("tasks.collections")}
        secondaryActions={<Button variant="secondary" onPress={() => refetch()}>{t("actions.refresh")}</Button>}
        filterBar={
          <div className={styles.filterCard}>
            <div className={styles.mobileFilterToggle}>
              <strong>{t("filters.toggleFilters")}</strong>
              <Button variant="secondary" size="small" onPress={() => setMobileFiltersOpen(prev => !prev)}>
                {t("filters.toggleFilters")}
              </Button>
            </div>
            <div className={`${styles.grid3} ${mobileFiltersOpen ? "" : styles.filterFieldsCollapsed}`}>
              <TextField label={t("fields.agingDate")} type="date" value={agingDate} onChange={v => { setAgingDate(v); setPage(1); }} inputDir="ltr" />
              <TextField label={t("fields.contractNumber")} placeholder={t("fields.search")} value={search} onChange={v => { setSearch(v); setPage(1); }} inputDir="ltr" />
              <Select
                label={t("fields.customer")}
                selectedKey={buyerId || "__all__"}
                onSelectionChange={k => { setBuyerId(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
                options={[{ id: "__all__", label: t("filters.allCustomers") }, ...(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))]}
              />
              <Select
                label={t("fields.unit")}
                selectedKey={propertyRightId || "__all__"}
                onSelectionChange={k => { setPropertyRightId(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
                options={[{ id: "__all__", label: t("filters.allUnits") }, ...(units?.items ?? []).map(u => ({ id: u.propertyRightId, label: u.unitCode }))]}
              />
              <Select
                label={t("fields.componentCode")}
                selectedKey={component || "__all__"}
                onSelectionChange={k => { setComponent(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
                options={[{ id: "__all__", label: t("filters.allComponents") }, ...COMPONENTS.map(c => ({ id: c, label: t(`enums.componentCode.${c}`) }))]}
              />
              <Select
                label={t("fields.maturity")}
                selectedKey={maturity || "__all__"}
                onSelectionChange={k => { setMaturity(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
                options={[{ id: "__all__", label: t("filters.allStatuses") }, ...MATURITY_STATES.map(m => ({ id: m, label: t(`enums.maturity.${m}`) }))]}
              />
              <TextField label={t("fields.dueFrom")} type="date" value={dueFrom} onChange={v => { setDueFrom(v); setPage(1); }} inputDir="ltr" />
              <TextField label={t("fields.dueTo")} type="date" value={dueTo} onChange={v => { setDueTo(v); setPage(1); }} inputDir="ltr" />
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
          <Alert variant="info">{t("messages.agingLimitationNotice")}</Alert>
          {data?.coverage === "Incomplete" && <Alert variant="warning">{t("messages.unlinkedContractNotice")}</Alert>}

          <Surface padding="none">
            {isLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : isError ? (
              <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />
            ) : !data || data.items.length === 0 ? (
              <EmptyState title={t("messages.emptyContracts")} />
            ) : (
              <>
                <div className={styles.rowBetween} style={{ padding: "0.75rem 1rem" }}>
                  <CoverageBadge status={data.coverage} />
                  <span className={styles.mutedText}>{t("fields.agingDate")}: <RealEstateDate value={data.agingDate} /></span>
                </div>
                <div className={`${styles.tableWrap} ${styles.desktopOnly}`}>
                  <Table layout="auto">
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("fields.contractNumber")}</TableHead>
                        <TableHead>{t("fields.unitCode")}</TableHead>
                        <TableHead>{t("fields.customer")}</TableHead>
                        <TableHead>{t("fields.componentCode")}</TableHead>
                        <TableHead>{t("fields.dueDate")}</TableHead>
                        <TableHead>{t("fields.maturity")}</TableHead>
                        <TableHead>{t("fields.contractAmount")}</TableHead>
                        <TableHead>{t("fields.outstandingAmount")}</TableHead>
                        <TableHead>{t("fields.paperCoverage")}</TableHead>
                        <TableHead>{t("fields.coverage")}</TableHead>
                        <TableHead>{t("actions.inspect")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {data.items.map(item => {
                        const paperTotal = item.instruments.reduce((acc, ins) => acc + ins.activeCoverage, 0);
                        return (
                          <TableRow key={`${item.contractId}-${item.revision}-${item.sequence}`}>
                            <TableCell>
                              <Link to={`/real-estate-development/contracts/${encodeURIComponent(item.contractId)}/statement`}>
                                <BidiText>{item.contractNumber}</BidiText>
                              </Link>
                            </TableCell>
                            <TableCell>{item.unitCode ? <BidiText>{item.unitCode}</BidiText> : "—"}</TableCell>
                            <TableCell>{item.buyers.map(b => partyMap.get(b)).filter(Boolean).join("، ") || "—"}</TableCell>
                            <TableCell>
                              <BidiText>{`#${item.sequence}`}</BidiText> — {t(`enums.componentCode.${item.component}` as never, { defaultValue: item.component })}
                            </TableCell>
                            <TableCell><RealEstateDate value={item.dueDate} /></TableCell>
                            <TableCell><MaturityBadge status={item.maturity} /></TableCell>
                            <TableCell><RealEstateMoney amount={item.contractAmount} currencyCode={item.currency} /></TableCell>
                            <TableCell>{item.outstanding === null ? <span className={styles.mutedText}>{t("messages.unverifiedBalance")}</span> : <RealEstateMoney amount={item.outstanding} currencyCode={item.currency} />}</TableCell>
                            <TableCell>{paperTotal > 0 ? <RealEstateMoney amount={paperTotal} currencyCode={item.currency} /> : "—"}</TableCell>
                            <TableCell><CoverageBadge status={item.coverage} /></TableCell>
                            <TableCell>
                              <div className={styles.row}>
                                {canCollect && (
                                  <Button
                                    variant="primary"
                                    size="small"
                                    onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(item.contractId)}/collect?sequence=${item.sequence}`)}
                                  >
                                    {t("actions.collectPayment")}
                                  </Button>
                                )}
                                {canRecordEvent && item.maturity === "Conditional" && (
                                  <Button variant="secondary" size="small" onPress={() => setEventRow(item)}>
                                    {t("actions.recordScheduleEvent")}
                                  </Button>
                                )}
                              </div>
                            </TableCell>
                          </TableRow>
                        );
                      })}
                    </TableBody>
                  </Table>
                </div>

                <div className={styles.mobileCardList}>
                  {data.items.map(item => (
                    <div key={`${item.contractId}-${item.revision}-${item.sequence}`} className={styles.mobileCard}>
                      <div className={styles.mobileCardHeader}>
                        <strong><BidiText>{item.contractNumber}</BidiText> — <BidiText>{`#${item.sequence}`}</BidiText></strong>
                        <MaturityBadge status={item.maturity} />
                      </div>
                      <div className={styles.mobileCardMeta}>
                        <span>{item.unitCode ?? "—"}</span>
                        <span>{t(`enums.componentCode.${item.component}` as never, { defaultValue: item.component })}</span>
                        {item.outstanding === null ? (
                          <span>{t("messages.unverifiedBalance")}</span>
                        ) : (
                          <RealEstateMoney amount={item.outstanding} currencyCode={item.currency} />
                        )}
                      </div>
                      <div className={styles.mobileCardActions}>
                        {canCollect && (
                          <Button variant="primary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(item.contractId)}/collect?sequence=${item.sequence}`)}>
                            {t("actions.collectPayment")}
                          </Button>
                        )}
                        <Button variant="secondary" size="small" onPress={() => navigate(`/real-estate-development/contracts/${encodeURIComponent(item.contractId)}/statement`)}>
                          {t("actions.openStatement")}
                        </Button>
                      </div>
                    </div>
                  ))}
                </div>
              </>
            )}
          </Surface>
        </div>
      </ListPage>

      <Dialog
        isOpen={Boolean(eventRow)}
        onClose={() => setEventRow(null)}
        title={t("actions.recordScheduleEvent")}
        size="small"
        footer={
          <div className={styles.row}>
            <Button variant="secondary" onPress={() => setEventRow(null)}>{t("actions.cancel")}</Button>
            <Button variant="primary" isDisabled={!triggerReference.trim() || !evidenceReference.trim() || mutations.recordScheduleEvent.isPending} onPress={handleRecordEvent}>
              {t("actions.save")}
            </Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {eventError && <Alert variant="danger" title={t("messages.errorTitle")}>{eventError}</Alert>}
          <TextField label={t("fields.occurrenceDate")} type="date" value={occurrenceDate} onChange={setOccurrenceDate} inputDir="ltr" isRequired />
          <TextField label={t("fields.triggerReference")} value={triggerReference} onChange={setTriggerReference} isRequired />
          <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={setEvidenceReference} isRequired />
        </div>
      </Dialog>
    </>
  );
}
