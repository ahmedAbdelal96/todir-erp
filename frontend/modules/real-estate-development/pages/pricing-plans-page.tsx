import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { useDevelopments, usePaymentPlans, usePriceLists, useRealEstateMutations, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { RealEstateDate, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import { PaymentPlanDialog, PriceListDialog } from "../components/pricing-dialogs.tsx";
import styles from "../real-estate.module.css";

export function PricingPlansPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const canManage = scope.can("realestate.pricing.manage");
  const { data: devs } = useDevelopments(scope.entityId);
  const { data: priceLists, isLoading: plLoading, refetch: refetchPl } = usePriceLists(scope.entityId, { page: 1, pageSize: 50 });
  const { data: paymentPlans, isLoading: ppLoading, refetch: refetchPp } = usePaymentPlans(scope.entityId, { page: 1, pageSize: 50 });

  const [plDialog, setPlDialog] = useState<{ mode: "create" | "revise"; id?: string } | null>(null);
  const [ppDialog, setPpDialog] = useState<{ mode: "create" | "revise"; id?: string } | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const handlePublishPl = async (id: string) => {
    setActionError(null);
    try {
      await mutations.publishPriceList.mutateAsync({ priceListId: id });
    } catch (e) {
      setActionError(getErrorMessage(e));
    }
  };

  const handlePublishPp = async (id: string) => {
    setActionError(null);
    try {
      await mutations.publishPaymentPlan.mutateAsync({ planId: id });
    } catch (e) {
      setActionError(getErrorMessage(e));
    }
  };

  return (
    <>
      <ListPage
        title={t("tasks.pricing")}
        secondaryActions={
          <div className={styles.row}>
            {canManage && (
              <>
                <Button variant="secondary" isDisabled={!devs || devs.length === 0} onPress={() => setPpDialog({ mode: "create" })}>{t("actions.createPaymentPlan")}</Button>
                <Button variant="primary" isDisabled={!devs || devs.length === 0} onPress={() => setPlDialog({ mode: "create" })}>{t("actions.createPriceList")}</Button>
              </>
            )}
            <Button variant="secondary" onPress={() => { refetchPl(); refetchPp(); }}>{t("actions.refresh")}</Button>
          </div>
        }
      >
        <div className={styles.stack}>
          {actionError && <Alert variant="danger" title={t("messages.errorTitle")}>{actionError}</Alert>}

          <Surface title={t("fields.priceList")} padding="none">
            {plLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : !priceLists || priceLists.items.length === 0 ? (
              <EmptyState title={t("messages.emptyPriceLists")} />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.code")}</TableHead>
                    <TableHead>{t("fields.displayName")}</TableHead>
                    <TableHead>{t("fields.currencyCode")}</TableHead>
                    <TableHead>{t("fields.revision")}</TableHead>
                    <TableHead>{t("fields.effectiveFrom")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                    {canManage && <TableHead>{t("actions.save")}</TableHead>}
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {priceLists.items.map(pl => (
                    <TableRow key={pl.id}>
                      <TableCell><BidiText>{pl.code}</BidiText></TableCell>
                      <TableCell>{pl.displayName}</TableCell>
                      <TableCell><BidiText>{pl.currencyCode}</BidiText></TableCell>
                      <TableCell><BidiText>{t("fields.versionLabel", { value: pl.currentRevision })}</BidiText></TableCell>
                      <TableCell><RealEstateDate value={pl.effectiveFrom} /></TableCell>
                      <TableCell>
                        <StatusBadge intent={pl.state === "Published" ? "success" : "neutral"} label={pl.state === "Published" ? t("enums.offerState.Issued") : t("enums.offerState.Draft")} />
                      </TableCell>
                      {canManage && (
                        <TableCell>
                          <div className={styles.row}>
                            <Button variant="secondary" size="small" onPress={() => setPlDialog({ mode: "revise", id: pl.id })}>
                              {t("actions.revisePriceList")}
                            </Button>
                            {pl.state !== "Published" && (
                              <Button variant="primary" size="small" onPress={() => handlePublishPl(pl.id)}>
                                {t("actions.publishPriceList")}
                              </Button>
                            )}
                          </div>
                        </TableCell>
                      )}
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </Surface>

          <Surface title={t("fields.paymentPlan")} padding="none">
            {ppLoading ? (
              <LoadingState message={t("messages.loading")} />
            ) : !paymentPlans || paymentPlans.items.length === 0 ? (
              <EmptyState title={t("messages.emptyPaymentPlans")} />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.code")}</TableHead>
                    <TableHead>{t("fields.displayName")}</TableHead>
                    <TableHead>{t("fields.currencyCode")}</TableHead>
                    <TableHead>{t("fields.revision")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                    {canManage && <TableHead>{t("actions.save")}</TableHead>}
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {paymentPlans.items.map(pp => (
                    <TableRow key={pp.id}>
                      <TableCell><BidiText>{pp.code}</BidiText></TableCell>
                      <TableCell>{pp.displayName}</TableCell>
                      <TableCell><BidiText>{pp.currencyCode}</BidiText></TableCell>
                      <TableCell><BidiText>{t("fields.versionLabel", { value: pp.currentRevision })}</BidiText></TableCell>
                      <TableCell>
                        <StatusBadge intent={pp.state === "Published" ? "success" : "neutral"} label={pp.state === "Published" ? t("enums.offerState.Issued") : t("enums.offerState.Draft")} />
                      </TableCell>
                      {canManage && (
                        <TableCell>
                          <div className={styles.row}>
                            <Button variant="secondary" size="small" onPress={() => setPpDialog({ mode: "revise", id: pp.id })}>
                              {t("actions.revisePaymentPlan")}
                            </Button>
                            {pp.state !== "Published" && (
                              <Button variant="primary" size="small" onPress={() => handlePublishPp(pp.id)}>
                                {t("actions.publishPaymentPlan")}
                              </Button>
                            )}
                          </div>
                        </TableCell>
                      )}
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </Surface>
        </div>
      </ListPage>

      {plDialog && (
        <PriceListDialog
          entityId={scope.entityId}
          mode={plDialog.mode}
          priceListId={plDialog.id}
          isOpen
          onClose={() => setPlDialog(null)}
        />
      )}
      {ppDialog && (
        <PaymentPlanDialog
          entityId={scope.entityId}
          mode={ppDialog.mode}
          planId={ppDialog.id}
          isOpen
          onClose={() => setPpDialog(null)}
        />
      )}
    </>
  );
}
