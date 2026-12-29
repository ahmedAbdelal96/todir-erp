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
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useDevelopments, useInquiries , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { InquiryBadge, RealEstateDate, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import { CloseInquiryDialog, CreateInquiryDialog, QualifyInquiryDialog } from "../components/commercial-dialogs.tsx";
import type { InquiryDto } from "../types.ts";
import styles from "../real-estate.module.css";

const INQUIRY_STATES = ["Open", "Qualified", "Closed", "Disputed"] as const;

export function InquiriesPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();

  const [developmentId, setDevelopmentId] = useState("");
  const [state, setState] = useState("");
  const [page, setPage] = useState(1);
  const [createOpen, setCreateOpen] = useState(false);
  const [selected, setSelected] = useState<InquiryDto | null>(null);
  const [action, setAction] = useState<"qualify" | "close" | null>(null);

  const canManage = scope.can("realestate.inquiry.manage");
  const canOffer = scope.can("realestate.offer.manage");
  const { data: devs } = useDevelopments(scope.entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 100, status: "Active" });
  const devMap = new Map((devs ?? []).map(d => [d.id, `${d.developmentCode} — ${d.displayName}`]));
  const partyMap = new Map((parties?.items ?? []).map(p => [p.id, p.displayName]));
  const { data, isLoading, isError, error, refetch } = useInquiries(scope.entityId, {
    ...(developmentId ? { developmentId } : {}),
    ...(state ? { state } : {}),
    page,
    pageSize: 25
  });

  return (
    <>
      <ListPage
        title={t("tasks.inquiries")}
        primaryAction={canManage ? { label: t("actions.createInquiry"), onPress: () => setCreateOpen(true) } : undefined}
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
                options={[{ id: "__all__", label: t("filters.allStatuses") }, ...INQUIRY_STATES.map(s => ({ id: s, label: t(`enums.inquiryState.${s}`) }))]}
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
              title={t("messages.emptyInquiries")}
              action={canManage ? <Button variant="primary" onPress={() => setCreateOpen(true)}>{t("actions.createInquiry")}</Button> : undefined}
            />
          ) : (
            <div className={styles.tableWrap}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.customer")}</TableHead>
                    <TableHead>{t("fields.development")}</TableHead>
                    <TableHead>{t("fields.channelCode")}</TableHead>
                    <TableHead>{t("fields.sourceReference")}</TableHead>
                    <TableHead>{t("fields.inquiryDate")}</TableHead>
                    <TableHead>{t("fields.state")}</TableHead>
                    <TableHead>{t("actions.inspect")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map(inq => (
                    <TableRow key={inq.id} onClick={() => setSelected(inq)} style={{ cursor: "pointer" }}>
                      <TableCell>
                        {inq.customerPartyId ? (partyMap.get(inq.customerPartyId) ?? "—") : t("messages.anonymousInquiry")}
                      </TableCell>
                      <TableCell>{devMap.get(inq.developmentId) ?? "—"}</TableCell>
                      <TableCell>{t(`enums.channelCode.${inq.channelCode}`, { defaultValue: inq.channelCode })}</TableCell>
                      <TableCell>{inq.sourceReference ? <BidiText>{inq.sourceReference}</BidiText> : "—"}</TableCell>
                      <TableCell><RealEstateDate value={inq.createdAt.slice(0, 10)} /></TableCell>
                      <TableCell><InquiryBadge status={inq.state} /></TableCell>
                      <TableCell>
                        <Button variant="secondary" size="small" onPress={() => setSelected(inq)}>{t("actions.viewDetails")}</Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          )}
        </Surface>
      </ListPage>

      <Dialog
        isOpen={Boolean(selected) && !action}
        onClose={() => setSelected(null)}
        title={selected ? (selected.customerPartyId ? (partyMap.get(selected.customerPartyId) ?? t("tasks.inquiries")) : t("messages.anonymousInquiry")) : t("tasks.inquiries")}
        size="medium"
      >
        {selected && (
          <div className={styles.stack}>
            <InquiryBadge status={selected.state} />
            <div className={styles.summaryStrip}>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.development")}</span>
                <span className={styles.summaryValue}>{devMap.get(selected.developmentId) ?? "—"}</span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.channelCode")}</span>
                <span className={styles.summaryValue}>{t(`enums.channelCode.${selected.channelCode}` as never, { defaultValue: selected.channelCode })}</span>
              </div>
              <div className={styles.summaryItem}>
                <span className={styles.summaryLabel}>{t("fields.inquiryDate")}</span>
                <span className={styles.summaryValue}><RealEstateDate value={selected.createdAt.slice(0, 10)} /></span>
              </div>
            </div>
            <div className={styles.drawerSection}>
              <span className={styles.summaryLabel}>{t("fields.sourceReference")}</span>
              <span>{selected.sourceReference ? <BidiText>{selected.sourceReference}</BidiText> : "—"}</span>
            </div>
            {(selected.crmLeadId || selected.crmOpportunityId) && (
              <div className={styles.drawerSection}>
                <span className={styles.summaryLabel}>{t("fields.crmLink")}</span>
                <span>{t("messages.crmLinked")}</span>
              </div>
            )}
            <div className={styles.row}>
              {canManage && selected.state === "Open" && (
                <Button variant="primary" onPress={() => setAction("qualify")}>{t("actions.qualifyInquiry")}</Button>
              )}
              {canOffer && selected.state !== "Closed" && (
                <Button variant="secondary" onPress={() => navigate("/real-estate-development/offers/new")}>{t("actions.prepareOffer")}</Button>
              )}
              {canManage && selected.state !== "Closed" && (
                <Button variant="secondary" onPress={() => setAction("close")}>{t("actions.closeInquiry")}</Button>
              )}
            </div>
          </div>
        )}
      </Dialog>

      <CreateInquiryDialog entityId={scope.entityId} isOpen={createOpen} onClose={() => setCreateOpen(false)} />
      {selected && action === "qualify" && (
        <QualifyInquiryDialog entityId={scope.entityId} inquiry={selected} isOpen onClose={() => { setAction(null); setSelected(null); }} />
      )}
      {selected && action === "close" && (
        <CloseInquiryDialog entityId={scope.entityId} inquiry={selected} isOpen onClose={() => { setAction(null); setSelected(null); }} />
      )}
    </>
  );
}
