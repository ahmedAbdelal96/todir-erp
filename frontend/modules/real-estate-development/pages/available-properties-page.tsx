import React, { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Pagination } from "../../../components/primitives/pagination.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useAvailabilitySearch, useDevelopments, usePropertyDetail , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { AvailabilityBadge, RealEstateArea, RealEstateDate, ReleaseBadge, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import { ReserveOrHoldUnitDialog } from "../components/commercial-dialogs.tsx";
import type { PropertyUnitDto } from "../types.ts";
import styles from "../real-estate.module.css";

const UNIT_TYPES = ["Apartment", "Villa", "Commercial", "Plot", "Building", "LandParcel", "Other"] as const;
const AVAIL_STATUSES = ["Available", "Held", "Reserved", "Contracted", "Unreleased", "Disputed", "Withdrawn", "Blocked"] as const;

export function AvailablePropertiesPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const [developmentId, setDevelopmentId] = useState("");
  const [unitType, setUnitType] = useState("");
  const [availabilityStatus, setAvailabilityStatus] = useState("");
  const [search, setSearch] = useState("");
  const [sortBy, setSortBy] = useState<"unitCode" | "area" | "deliveryDate">("unitCode");
  const [page, setPage] = useState(1);
  const [selectedUnit, setSelectedUnit] = useState<PropertyUnitDto | null>(null);
  const [claimModalMode, setClaimModalMode] = useState<"hold" | "reserve" | null>(null);
  const [mobileFiltersOpen, setMobileFiltersOpen] = useState(false);

  const canOffer = scope.can("realestate.offer.manage") || scope.can("realestate.pricing.read");
  const canReserve = scope.can("realestate.reservation.manage");

  const { data: devs } = useDevelopments(scope.entityId);
  const devMap = new Map((devs ?? []).map(d => [d.id, `${d.developmentCode} — ${d.displayName}`]));
  const { data, isLoading, isError, error, refetch } = useAvailabilitySearch(scope.entityId, {
    ...(developmentId ? { developmentId } : {}),
    ...(unitType ? { unitType } : {}),
    ...(availabilityStatus ? { availabilityStatus } : {}),
    ...(search.trim() ? { search: search.trim() } : {}),
    sortBy,
    sortDir: "asc",
    page,
    pageSize: 25
  });

  const { data: detail, isLoading: detailLoading } = usePropertyDetail(scope.entityId, selectedUnit?.id ?? null);

  const filterBar = (
    <div className={styles.filterCard}>
      <div className={styles.mobileFilterToggle}>
        <strong>{t("filters.toggleFilters")}</strong>
        <Button variant="secondary" size="small" onPress={() => setMobileFiltersOpen(prev => !prev)}>
          {t("filters.toggleFilters")}
        </Button>
      </div>
      <div className={`${styles.grid3} ${mobileFiltersOpen ? "" : styles.filterFieldsCollapsed}`}>
        <Select
          label={t("fields.development")}
          selectedKey={developmentId || "__all__"}
          onSelectionChange={k => { setDevelopmentId(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
          options={[{ id: "__all__", label: t("filters.allDevelopments") }, ...(devs ?? []).map(d => ({ id: d.id, label: `${d.developmentCode} — ${d.displayName}` }))]}
        />
        <Select
          label={t("fields.unitType")}
          selectedKey={unitType || "__all__"}
          onSelectionChange={k => { setUnitType(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
          options={[{ id: "__all__", label: t("filters.allUnitTypes") }, ...UNIT_TYPES.map(u => ({ id: u, label: t(`enums.unitType.${u}`) }))]}
        />
        <Select
          label={t("fields.availabilityStatus")}
          selectedKey={availabilityStatus || "__all__"}
          onSelectionChange={k => { setAvailabilityStatus(k === "__all__" ? "" : String(k ?? "")); setPage(1); }}
          options={[{ id: "__all__", label: t("filters.allStatuses") }, ...AVAIL_STATUSES.map(s => ({ id: s, label: t(`enums.availabilityStatus.${s}`) }))]}
        />
        <TextField label={t("fields.unitCode")} placeholder={t("fields.search")} value={search} onChange={v => { setSearch(v); setPage(1); }} inputDir="ltr" />
        <Select
          label={t("fields.sortBy")}
          selectedKey={sortBy}
          onSelectionChange={k => setSortBy((k as "unitCode" | "area" | "deliveryDate") ?? "unitCode")}
          options={[
            { id: "unitCode", label: t("enums.sortBy.unitCode") },
            { id: "area", label: t("enums.sortBy.area") },
            { id: "deliveryDate", label: t("enums.sortBy.deliveryDate") }
          ]}
        />
      </div>
    </div>
  );

  return (
    <>
      <ListPage
        title={t("tasks.units")}
        secondaryActions={
          <Button variant="secondary" onPress={() => refetch()}>
            {t("actions.refresh")}
          </Button>
        }
        filterBar={filterBar}
        pagination={
          data && (page > 1 || data.hasMore) ? (
            <Pagination
              page={page}
              totalPages={data.hasMore ? page + 1 : page}
              onPageChange={setPage}
            />
          ) : undefined
        }
      >
        <Surface padding="none">
          {isLoading ? (
            <LoadingState message={t("messages.loading")} />
          ) : isError ? (
            <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />
          ) : !data || data.items.length === 0 ? (
            <EmptyState title={t("messages.emptyUnits")} />
          ) : (
            <>
              <div className={`${styles.tableWrap} ${styles.desktopOnly}`}>
                <Table layout="auto">
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t("fields.unitCode")}</TableHead>
                      <TableHead>{t("fields.development")}</TableHead>
                      <TableHead>{t("fields.unitType")}</TableHead>
                      <TableHead>{t("fields.purpose")}</TableHead>
                      <TableHead>{t("fields.plannedArea")}</TableHead>
                      <TableHead>{t("fields.expectedDeliveryDate")}</TableHead>
                      <TableHead>{t("fields.releaseState")}</TableHead>
                      <TableHead>{t("fields.availabilityStatus")}</TableHead>
                      <TableHead>{t("actions.inspect")}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {data.items.map(unit => (
                      <TableRow key={unit.id} onClick={() => setSelectedUnit(unit)} style={{ cursor: "pointer" }}>
                        <TableCell><BidiText>{unit.unitCode}</BidiText></TableCell>
                        <TableCell>{devMap.get(unit.developmentId) ?? "—"}</TableCell>
                        <TableCell>{t(`enums.unitType.${unit.unitType}`, { defaultValue: unit.unitType })}</TableCell>
                        <TableCell>{t(`enums.purpose.${unit.purpose}`, { defaultValue: unit.purpose })}</TableCell>
                        <TableCell><RealEstateArea area={unit.plannedArea} areaUnitCode={unit.areaUnitCode} /></TableCell>
                        <TableCell><RealEstateDate value={unit.expectedDeliveryDate} /></TableCell>
                        <TableCell><ReleaseBadge status={unit.releaseState} /></TableCell>
                        <TableCell><AvailabilityBadge status={unit.availabilityStatus} /></TableCell>
                        <TableCell>
                          <Button variant="secondary" size="small" onPress={() => setSelectedUnit(unit)}>
                            {t("actions.viewDetails")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
              <div className={styles.mobileCardList}>
                {data.items.map(unit => (
                  <div key={unit.id} className={styles.mobileCard}>
                    <div className={styles.mobileCardHeader}>
                      <strong><BidiText>{unit.unitCode}</BidiText></strong>
                      <AvailabilityBadge status={unit.availabilityStatus} />
                    </div>
                    <div className={styles.mobileCardMeta}>
                      <span>{devMap.get(unit.developmentId) ?? "—"}</span>
                      <span>{t(`enums.unitType.${unit.unitType}`, { defaultValue: unit.unitType })}</span>
                      <RealEstateArea area={unit.plannedArea} areaUnitCode={unit.areaUnitCode} />
                    </div>
                    <div className={styles.mobileCardActions}>
                      {unit.availabilityStatus === "Available" && canReserve && (
                        <Button variant="primary" size="small" onPress={() => { setSelectedUnit(unit); setClaimModalMode("reserve"); }}>
                          {t("actions.createReservation")}
                        </Button>
                      )}
                      <Button variant="secondary" size="small" onPress={() => setSelectedUnit(unit)}>
                        {t("actions.viewDetails")}
                      </Button>
                    </div>
                  </div>
                ))}
              </div>
            </>
          )}
        </Surface>
      </ListPage>

      <Dialog
        isOpen={Boolean(selectedUnit) && !claimModalMode}
        onClose={() => setSelectedUnit(null)}
        title={selectedUnit?.unitCode ?? t("tasks.units")}
        description={selectedUnit ? t(`enums.unitType.${selectedUnit.unitType}`, { defaultValue: selectedUnit.unitType }) : undefined}
        size="large"
      >
        {selectedUnit && (
          <div className={styles.stack}>
            <div className={styles.row}>
              <AvailabilityBadge status={selectedUnit.availabilityStatus} />
              <ReleaseBadge status={selectedUnit.releaseState} />
            </div>
            {(selectedUnit.availabilityStatus === "Held" || selectedUnit.availabilityStatus === "Reserved" || selectedUnit.availabilityStatus === "Contracted" || selectedUnit.availabilityStatus === "Disputed") && (
              <Alert variant="info">{t("messages.noBuyerPiiNotice")}</Alert>
            )}
            <div className={styles.summaryStrip}>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.development")}</span>
                <span className={styles.summaryValue}>{devMap.get(selectedUnit.developmentId) ?? "—"}</span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.plannedArea")}</span>
                <span className={styles.summaryValue}><RealEstateArea area={selectedUnit.plannedArea} areaUnitCode={selectedUnit.areaUnitCode} /></span>
              </div>
            </div>
            {detailLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : detail ? (
              <>
                <div className={styles.drawerSection}>
                  <strong>{t("fields.location")}</strong>
                  <span className={styles.mutedText}>
                    {detail.locationPath.length > 0
                      ? detail.locationPath.map(l => `${l.locationCode} (${l.displayName})`).join(" / ")
                      : "—"}
                  </span>
                </div>
                <div className={styles.drawerSection}>
                  <strong>{t("fields.rightKind")}</strong>
                  {detail.rights.map(r => (
                    <div key={r.propertyRightId} className={styles.listItem}>
                      <span>{t(`enums.rightKind.${r.rightKind}`, { defaultValue: r.rightKind })}</span>
                      <AvailabilityBadge status={r.availabilityStatus} />
                    </div>
                  ))}
                </div>
                {selectedUnit.availabilityStatus === "Available" && (
                  <div className={styles.row}>
                    {canOffer && (
                      <Button
                        variant="secondary"
                        onPress={() => navigate(`/real-estate-development/offers/new?developmentId=${encodeURIComponent(selectedUnit.developmentId)}&propertyRightId=${encodeURIComponent(selectedUnit.propertyRightId)}`)}
                      >
                        {t("actions.prepareOffer")}
                      </Button>
                    )}
                    {canReserve && (
                      <>
                        <Button variant="secondary" onPress={() => setClaimModalMode("hold")}>{t("actions.createHold")}</Button>
                        <Button variant="primary" onPress={() => setClaimModalMode("reserve")}>{t("actions.createReservation")}</Button>
                      </>
                    )}
                  </div>
                )}
              </>
            ) : null}
          </div>
        )}
      </Dialog>

      {selectedUnit && claimModalMode && (
        <ReserveOrHoldUnitDialog
          entityId={scope.entityId}
          mode={claimModalMode}
          unit={selectedUnit}
          isOpen
          onClose={() => { setClaimModalMode(null); refetch(); }}
        />
      )}
    </>
  );
}
