import React, { useState } from "react";
import { useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { RecordPage } from "../../../components/pages/record-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useAvailabilitySearch, useDevelopment, useLocations, usePropertyDetail , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { AuthorityBadge, AvailabilityBadge, RealEstateArea, RealEstateDate, ReleaseBadge, useRealEstateErrorMessage, useRealEstateRevisionReason } from "../components/real-estate-badges.tsx";
import {
  BulkUnitsDialog,
  CreateLocationDialog,
  CreatePropertyRightDialog,
  CreateUnitDialog,
  ReleaseUnitDialog,
  ReviseUnitSpecDialog,
  VerifyAuthorityDialog
} from "../components/setup-dialogs.tsx";
import type { PropertyUnitDto } from "../types.ts";
import styles from "../real-estate.module.css";

export function DevelopmentWorkspacePage(): React.JSX.Element {
  const { id = "" } = useParams();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const formatRevisionReason = useRealEstateRevisionReason();

  const canManageProp = scope.can("realestate.property.manage");
  const canVerify = scope.can("realestate.authority.verify");
  const canRelease = scope.can("realestate.property.release");

  const { data: dev, isLoading: devLoading, isError, error, refetch } = useDevelopment(scope.entityId, id);
  const { data: locations } = useLocations(scope.entityId, id);
  const { data: unitsPage } = useAvailabilitySearch(scope.entityId, { developmentId: id, page: 1, pageSize: 100 }, Boolean(id));

  const [locOpen, setLocOpen] = useState(false);
  const [unitOpen, setUnitOpen] = useState(false);
  const [bulkOpen, setBulkOpen] = useState(false);
  const [selectedUnit, setSelectedUnit] = useState<PropertyUnitDto | null>(null);
  const [unitAction, setUnitAction] = useState<"revise" | "verify" | "release" | "right" | null>(null);

  const { data: detail } = usePropertyDetail(scope.entityId, selectedUnit?.id ?? null);
  const activeUnit = detail?.unit ?? selectedUnit;

  if (devLoading) return <LoadingState message={t("messages.loading")} />;
  if (isError || !dev) return <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />;

  return (
    <>
      <RecordPage
        title={dev.displayName}
        recordCode={dev.developmentCode}
        status={dev.authorityState === "Verified" ? "success" : "warning"}
        statusLabel={t(`enums.authorityState.${dev.authorityState}` as never, { defaultValue: dev.authorityState })}
        headerActions={
          <div className={styles.row}>
            {canManageProp && (
              <>
                <Button variant="secondary" onPress={() => setLocOpen(true)}>{t("actions.addLocation")}</Button>
                <Button variant="secondary" onPress={() => setBulkOpen(true)}>{t("actions.bulkAddUnits")}</Button>
                <Button variant="primary" onPress={() => setUnitOpen(true)}>{t("actions.addUnit")}</Button>
              </>
            )}
          </div>
        }
      >
        <div className={styles.stack}>
          <Surface title={t("fields.location")} padding="normal">
            {!locations || locations.length === 0 ? (
              <span className={styles.mutedText}>—</span>
            ) : (
              <div className={styles.row}>
                {locations.map(l => (
                  <div key={l.id} className={styles.listItem}>
                    <BidiText>{l.locationCode}</BidiText>
                    <span>{l.displayName} ({t(`enums.locationKind.${l.locationKind}`, { defaultValue: l.locationKind })})</span>
                  </div>
                ))}
              </div>
            )}
          </Surface>

          <Surface title={t("tasks.units")} padding="none">
            {!unitsPage || unitsPage.items.length === 0 ? (
              <EmptyState title={t("messages.emptyUnits")} />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.unitCode")}</TableHead>
                    <TableHead>{t("fields.unitType")}</TableHead>
                    <TableHead>{t("fields.plannedArea")}</TableHead>
                    <TableHead>{t("fields.releaseState")}</TableHead>
                    <TableHead>{t("fields.availabilityStatus")}</TableHead>
                    <TableHead>{t("actions.inspect")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {unitsPage.items.map(u => (
                    <TableRow key={u.id} onClick={() => setSelectedUnit(u)} style={{ cursor: "pointer" }}>
                      <TableCell><BidiText>{u.unitCode}</BidiText></TableCell>
                      <TableCell>{t(`enums.unitType.${u.unitType}`, { defaultValue: u.unitType })}</TableCell>
                      <TableCell><RealEstateArea area={u.plannedArea} areaUnitCode={u.areaUnitCode} /></TableCell>
                      <TableCell><ReleaseBadge status={u.releaseState} /></TableCell>
                      <TableCell><AvailabilityBadge status={u.availabilityStatus} /></TableCell>
                      <TableCell>
                        <Button variant="secondary" size="small" onPress={() => setSelectedUnit(u)}>{t("actions.viewDetails")}</Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </Surface>
        </div>
      </RecordPage>

      <Dialog
        isOpen={Boolean(selectedUnit) && !unitAction}
        onClose={() => setSelectedUnit(null)}
        title={selectedUnit?.unitCode ?? t("tasks.units")}
        size="large"
      >
        {selectedUnit && (
          <div className={styles.stack}>
            <div className={styles.row}>
              <ReleaseBadge status={(activeUnit ?? selectedUnit).releaseState} />
              <AvailabilityBadge status={(activeUnit ?? selectedUnit).availabilityStatus} />
            </div>
            <div className={styles.row}>
              {canManageProp && <Button variant="secondary" size="small" onPress={() => setUnitAction("revise")}>{t("actions.reviseSpec")}</Button>}
              {canVerify && <Button variant="secondary" size="small" onPress={() => setUnitAction("verify")}>{t("actions.verifyAuthority")}</Button>}
              {canRelease && <Button variant="primary" size="small" onPress={() => setUnitAction("release")}>{t("actions.changeRelease")}</Button>}
              {canManageProp && <Button variant="secondary" size="small" onPress={() => setUnitAction("right")}>{t("actions.addRight")}</Button>}
            </div>
            {detail && (
              <>
                <div className={styles.drawerSection}>
                  <strong>{t("fields.rightKind")}</strong>
                  {detail.rights.map(r => (
                    <div key={r.propertyRightId} className={styles.listItem}>
                      <span>{t(`enums.rightKind.${r.rightKind}`, { defaultValue: r.rightKind })}</span>
                      <AvailabilityBadge status={r.availabilityStatus} />
                    </div>
                  ))}
                </div>
                <div className={styles.drawerSection}>
                  <strong>{t("fields.revision")}</strong>
                  {detail.revisions.map(rev => (
                    <div key={rev.id} className={styles.listItem}>
                      <span>{t("fields.versionLabel", { value: rev.revision })}: {formatRevisionReason(rev.reason)}</span>
                      <RealEstateDate value={rev.createdAt.slice(0, 10)} />
                    </div>
                  ))}
                </div>
              </>
            )}
          </div>
        )}
      </Dialog>

      <CreateLocationDialog entityId={scope.entityId} developmentId={id} locations={locations ?? []} isOpen={locOpen} onClose={() => setLocOpen(false)} />
      <CreateUnitDialog entityId={scope.entityId} developmentId={id} locations={locations ?? []} isOpen={unitOpen} onClose={() => setUnitOpen(false)} />
      <BulkUnitsDialog entityId={scope.entityId} developmentId={id} isOpen={bulkOpen} onClose={() => setBulkOpen(false)} />

      {activeUnit && unitAction === "revise" && <ReviseUnitSpecDialog entityId={scope.entityId} unit={activeUnit} isOpen onClose={() => setUnitAction(null)} />}
      {activeUnit && unitAction === "verify" && <VerifyAuthorityDialog entityId={scope.entityId} unit={activeUnit} developmentVersion={dev.version} isOpen onClose={() => setUnitAction(null)} />}
      {activeUnit && unitAction === "release" && <ReleaseUnitDialog entityId={scope.entityId} unit={activeUnit} isOpen onClose={() => setUnitAction(null)} />}
      {activeUnit && unitAction === "right" && <CreatePropertyRightDialog entityId={scope.entityId} unit={activeUnit} canVerifyAuthority={canVerify} isOpen onClose={() => setUnitAction(null)} />}
    </>
  );
}
