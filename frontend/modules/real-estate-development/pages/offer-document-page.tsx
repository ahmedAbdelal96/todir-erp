import React, { useEffect, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { usePartyList } from "../../directory/public.ts";
import { DocumentPage } from "../../../components/pages/document-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import {
  useAvailabilitySearch,
  useOffer,
  usePaymentPlans,
  usePriceLists,
  useRealEstateMutations
, useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { OfferBadge, RealEstateDate, RealEstateMoney, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import type { OfferPreviewResult } from "../types.ts";
import styles from "../real-estate.module.css";

export function OfferDocumentPage(): React.JSX.Element {
  const { id } = useParams();
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { t } = useTranslation("realEstateDevelopment");
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(scope.entityId);

  const isNew = !id || id === "new";
  const canManage = scope.can("realestate.offer.manage");
  const canOverridePrice = scope.can("realestate.price.override");

  const { data: existingOffer, isLoading: offerLoading } = useOffer(scope.entityId, isNew ? null : id);
  const { data: units } = useAvailabilitySearch(scope.entityId, { availabilityStatus: "Available", page: 1, pageSize: 100 });
  const { data: priceLists } = usePriceLists(scope.entityId, { state: "Published", page: 1, pageSize: 50 });
  const { data: paymentPlans } = usePaymentPlans(scope.entityId, { state: "Published", page: 1, pageSize: 50 });
  const { data: parties } = usePartyList({ page: 1, pageSize: 50, status: "Active" });

  const [propertyRightId, setPropertyRightId] = useState(searchParams.get("propertyRightId") ?? "");
  const [priceListVersionId, setPriceListVersionId] = useState("");
  const [paymentPlanVersionId, setPaymentPlanVersionId] = useState("");
  const [comparePlanVersionId, setComparePlanVersionId] = useState("");
  const [customerPartyId, setCustomerPartyId] = useState("");
  const [priceDate, setPriceDate] = useState(new Date().toISOString().slice(0, 10));
  const [validUntil, setValidUntil] = useState(new Date(Date.now() + 14 * 86400000).toISOString().slice(0, 10));
  const [discountAmount, setDiscountAmount] = useState("0");
  const [discountReason, setDiscountReason] = useState("");
  const [withdrawReason, setWithdrawReason] = useState("");
  const [preview, setPreview] = useState<OfferPreviewResult | null>(null);
  const [comparePreview, setComparePreview] = useState<OfferPreviewResult | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (existingOffer) {
      setPropertyRightId(existingOffer.terms.propertyRightId);
      setPriceListVersionId(existingOffer.terms.priceListVersionId);
      setPaymentPlanVersionId(existingOffer.terms.paymentPlanVersionId);
      setPriceDate(existingOffer.terms.priceDate);
      setValidUntil(existingOffer.terms.validUntil);
      setDiscountAmount(existingOffer.terms.discountAmount.toString());
      setPreview(existingOffer.terms);
    }
  }, [existingOffer]);

  useEffect(() => {
    if (isNew) {
      if (!propertyRightId && units?.items[0]) setPropertyRightId(units.items[0].propertyRightId);
      if (!priceListVersionId && priceLists?.items[0]) setPriceListVersionId(priceLists.items[0].currentVersionId);
      if (!paymentPlanVersionId && paymentPlans?.items[0]) setPaymentPlanVersionId(paymentPlans.items[0].currentVersionId);
    }
  }, [isNew, units, priceLists, paymentPlans, propertyRightId, priceListVersionId, paymentPlanVersionId]);

  if (!isNew && offerLoading) return <LoadingState message={t("messages.loading")} />;

  const buildRequest = (planVersionId = paymentPlanVersionId) => ({
    propertyRightId,
    priceListVersionId,
    paymentPlanVersionId: planVersionId,
    customerPartyId: customerPartyId || null,
    priceDate,
    validUntil,
    discountAmount: canOverridePrice ? Number(discountAmount) || 0 : 0,
    discountReason: canOverridePrice && discountReason.trim() ? discountReason.trim() : null
  });

  const handlePreview = async () => {
    setError(null);
    try {
      const res = await mutations.previewOffer.mutateAsync(buildRequest());
      setPreview(res);
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  const handleCompare = async () => {
    setError(null);
    if (!comparePlanVersionId) return;
    try {
      const res = await mutations.previewOffer.mutateAsync(buildRequest(comparePlanVersionId));
      setComparePreview(res);
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  const handleSave = async () => {
    setError(null);
    if (!preview) {
      setError(t("messages.previewRequired"));
      return;
    }
    try {
      if (isNew) {
        const created = await mutations.createOffer.mutateAsync({
          body: { terms: buildRequest(), expectedSnapshotFingerprint: preview.snapshotFingerprint }
        });
        navigate(`/real-estate-development/offers/${encodeURIComponent(created.id)}`, { replace: true });
      } else if (existingOffer) {
        const revised = await mutations.reviseOffer.mutateAsync({
          offerId: existingOffer.id,
          body: {
            terms: buildRequest(),
            expectedSnapshotFingerprint: preview.snapshotFingerprint,
            expectedRevision: existingOffer.revision
          }
        });
        setPreview(revised.terms);
      }
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  const handleIssue = async () => {
    if (!existingOffer) return;
    setError(null);
    try {
      await mutations.issueOffer.mutateAsync({ offerId: existingOffer.id });
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  const handleWithdraw = async () => {
    if (!existingOffer || !withdrawReason.trim()) return;
    setError(null);
    try {
      await mutations.withdrawOffer.mutateAsync({
        offerId: existingOffer.id,
        body: { reason: withdrawReason.trim(), expectedRevision: existingOffer.revision }
      });
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  const activeTerms = preview ?? existingOffer?.terms ?? null;

  return (
    <DocumentPage
      documentType={t("fields.offer")}
      documentNumber={existingOffer ? `v${existingOffer.revision}` : t("nav.newOffer")}
      headerActions={
        <div className={styles.row}>
          {existingOffer && <OfferBadge status={existingOffer.state} />}
          <Button variant="secondary" onPress={handlePreview} isDisabled={mutations.previewOffer.isPending || !propertyRightId || !priceListVersionId || !paymentPlanVersionId}>
            {t("actions.previewOffer")}
          </Button>
          {canManage && (
            <Button variant="primary" onPress={handleSave} isDisabled={!preview || mutations.createOffer.isPending || mutations.reviseOffer.isPending}>
              {isNew ? t("actions.saveOffer") : t("actions.reviseOffer")}
            </Button>
          )}
          {canManage && existingOffer?.state === "Draft" && (
            <Button variant="primary" onPress={handleIssue} isDisabled={mutations.issueOffer.isPending}>
              {t("actions.issueOffer")}
            </Button>
          )}
        </div>
      }
      summaryItems={
        activeTerms
          ? [
              { label: t("fields.basePrice"), value: <RealEstateMoney amount={activeTerms.basePrice} currencyCode={activeTerms.currencyCode} /> },
              { label: t("fields.discountAmount"), value: <RealEstateMoney amount={activeTerms.discountAmount} currencyCode={activeTerms.currencyCode} /> },
              { label: t("fields.negotiatedPrice"), value: <RealEstateMoney amount={activeTerms.negotiatedPrice} currencyCode={activeTerms.currencyCode} />, isEmphasized: true }
            ]
          : undefined
      }
      metadataSection={
        <div className={styles.stack}>
          {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
          <Alert variant="info">{t("messages.offerImmutableNotice")}</Alert>
          <div className={styles.grid3}>
            <Select
              label={t("fields.unit")}
              selectedKey={propertyRightId || null}
              onSelectionChange={k => { setPropertyRightId(String(k ?? "")); setPreview(null); }}
              options={(units?.items ?? []).map(u => ({ id: u.propertyRightId, label: `${u.unitCode} (${t(`enums.unitType.${u.unitType}`, { defaultValue: u.unitType })})` }))}
              isDisabled={!isNew}
            />
            <Select
              label={t("fields.priceList")}
              selectedKey={priceListVersionId || null}
              onSelectionChange={k => { setPriceListVersionId(String(k ?? "")); setPreview(null); }}
              options={(priceLists?.items ?? []).map(p => ({ id: p.currentVersionId, label: `${p.code} — ${p.displayName} (v${p.currentRevision})` }))}
            />
            <Select
              label={t("fields.paymentPlan")}
              selectedKey={paymentPlanVersionId || null}
              onSelectionChange={k => { setPaymentPlanVersionId(String(k ?? "")); setPreview(null); }}
              options={(paymentPlans?.items ?? []).map(p => ({ id: p.currentVersionId, label: `${p.code} — ${p.displayName} (v${p.currentRevision})` }))}
            />
            <Select
              label={t("fields.customer")}
              selectedKey={customerPartyId || "__none__"}
              onSelectionChange={k => setCustomerPartyId(k === "__none__" ? "" : String(k ?? ""))}
              options={[{ id: "__none__", label: "—" }, ...(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))]}
            />
            <TextField label={t("fields.priceDate")} type="date" value={priceDate} onChange={v => { setPriceDate(v); setPreview(null); }} inputDir="ltr" />
            <TextField label={t("fields.validUntil")} type="date" value={validUntil} onChange={v => { setValidUntil(v); setPreview(null); }} inputDir="ltr" />
            {canOverridePrice && (
              <>
                <TextField label={t("fields.discountAmount")} value={discountAmount} onChange={v => { setDiscountAmount(v); setPreview(null); }} inputDir="ltr" />
                <TextField label={t("fields.discountReason")} value={discountReason} onChange={setDiscountReason} />
              </>
            )}
          </div>
          {canManage && existingOffer && (existingOffer.state === "Draft" || existingOffer.state === "Issued") && (
            <div className={styles.row}>
              <TextField label={t("fields.reason")} value={withdrawReason} onChange={setWithdrawReason} />
              <Button variant="danger" onPress={handleWithdraw} isDisabled={!withdrawReason.trim() || mutations.withdrawOffer.isPending}>
                {t("actions.withdrawOffer")}
              </Button>
            </div>
          )}
        </div>
      }
      linesSection={
        <div className={styles.stack}>
          {activeTerms ? (
            <Surface title={t("fields.paymentPlan")} padding="none">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("fields.sequence")}</TableHead>
                    <TableHead>{t("fields.componentCode")}</TableHead>
                    <TableHead>{t("fields.allocationKind")}</TableHead>
                    <TableHead>{t("fields.dueDateBasis")}</TableHead>
                    <TableHead>{t("fields.dueDate")}</TableHead>
                    <TableHead>{t("fields.amount")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {activeTerms.schedule.map(line => (
                    <TableRow key={line.sequence}>
                      <TableCell><BidiText>{line.sequence}</BidiText></TableCell>
                      <TableCell>{t(`enums.componentCode.${line.componentCode}`, { defaultValue: line.componentCode })}</TableCell>
                      <TableCell>{t(`enums.allocationKind.${line.allocationKind}`, { defaultValue: line.allocationKind })}</TableCell>
                      <TableCell>{t(`enums.dueDateBasis.${line.dueDateBasis}`, { defaultValue: line.dueDateBasis })}</TableCell>
                      <TableCell><RealEstateDate value={line.dueDate} /></TableCell>
                      <TableCell><RealEstateMoney amount={line.amount} currencyCode={line.currencyCode} /></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </Surface>
          ) : (
            <Alert variant="info">{t("messages.previewRequired")}</Alert>
          )}

          <Surface title={t("actions.compareOffer")} padding="normal">
            <div className={styles.stack}>
              <span className={styles.mutedText}>{t("messages.comparisonHint")}</span>
              <div className={styles.row}>
                <Select
                  label={t("fields.paymentPlan")}
                  selectedKey={comparePlanVersionId || null}
                  onSelectionChange={k => setComparePlanVersionId(String(k ?? ""))}
                  options={(paymentPlans?.items ?? []).map(p => ({ id: p.currentVersionId, label: `${p.code} — ${p.displayName}` }))}
                />
                <Button variant="secondary" onPress={handleCompare} isDisabled={!comparePlanVersionId || !propertyRightId || !priceListVersionId}>
                  {t("actions.compareOffer")}
                </Button>
              </div>
              {comparePreview && (
                <div className={styles.summaryStrip}>
                  <div className={styles.summaryItem}>
                    <span className={styles.summaryLabel}>{t("fields.negotiatedPrice")}</span>
                    <span className={styles.summaryValue}><RealEstateMoney amount={comparePreview.negotiatedPrice} currencyCode={comparePreview.currencyCode} /></span>
                  </div>
                  <div className={styles.summaryItem}>
                    <span className={styles.summaryLabel}>{t("fields.sequence")}</span>
                    <span className={styles.summaryValue}><BidiText>{comparePreview.schedule.length}</BidiText></span>
                  </div>
                </div>
              )}
            </div>
          </Surface>
        </div>
      }
    />
  );
}
