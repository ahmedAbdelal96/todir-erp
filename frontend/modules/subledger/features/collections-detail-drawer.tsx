import React from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  QuickPeekDrawer
} from "../../../components/primitives/index.ts";
import {
  LocalDateDisplay,
  MoneyDisplay,
  StatusBadge
} from "../../../components/fields/index.ts";
import type {
  AnalysisEvidence,
  AnalysisPartySummary,
  AnalysisRecommendation
} from "../services/collections-analysis-api.ts";
import { findEvidenceForRecommendation } from "../components/collections-analysis-helpers.ts";

export type CollectionsDrawerSelection =
  | { readonly kind: "recommendation"; readonly item: AnalysisRecommendation }
  | { readonly kind: "party"; readonly item: AnalysisPartySummary }
  | { readonly kind: "evidence"; readonly item: AnalysisEvidence }
  | null;

export interface CollectionsDetailDrawerProps {
  readonly selection: CollectionsDrawerSelection;
  readonly onClose: () => void;
  readonly evidenceItems: readonly AnalysisEvidence[];
  readonly recommendations: readonly AnalysisRecommendation[];
  readonly canReadSubledger: boolean;
  readonly canReadEvidence: boolean;
  readonly canReview: boolean;
  readonly isReadOnly: boolean;
  readonly definitionVersion: number;
  readonly onOpenReview: (rec: AnalysisRecommendation) => void;
}

export function CollectionsDetailDrawer({
  selection,
  onClose,
  evidenceItems,
  recommendations,
  canReadSubledger,
  canReadEvidence,
  canReview,
  isReadOnly,
  definitionVersion,
  onOpenReview
}: CollectionsDetailDrawerProps): React.JSX.Element {
  const { t, i18n } = useTranslation("subledger");
  const navigate = useNavigate();
  const isArabic = i18n.language.startsWith("ar");

  const getTitle = () => {
    if (!selection) return t("collectionsAnalysis.inspect");
    if (selection.kind === "recommendation") {
      return selection.item.partyLabel ?? t("collectionsAnalysis.unnamedCustomer");
    }
    if (selection.kind === "party") {
      return selection.item.label;
    }
    return selection.item.partyLabel ?? t("collectionsAnalysis.unnamedCustomer");
  };

  const getSubtitle = () => {
    if (!selection) return undefined;
    if (selection.kind === "recommendation") {
      return t(`collectionsAnalysis.rules.${selection.item.ruleCode}`, {
        defaultValue: t("collectionsAnalysis.defaultRuleLabel")
      });
    }
    if (selection.kind === "party") {
      return t("collectionsAnalysis.customerDetailSubtitle");
    }
    return t(`collectionsAnalysis.evidenceTypes.${selection.item.evidenceType}`, {
      defaultValue: t("collectionsAnalysis.unknownEvidence")
    });
  };

  const getFullRecordHandler = (): (() => void) | undefined => {
    if (!selection || !canReadSubledger) return undefined;
    if (selection.kind === "party" && selection.item.partyId) {
      return () => {
        onClose();
        navigate(`/subledger/parties/${encodeURIComponent(selection.item.partyId!)}`);
      };
    }
    if (selection.kind === "recommendation" && selection.item.partyId) {
      return () => {
        onClose();
        navigate(`/subledger/parties/${encodeURIComponent(selection.item.partyId!)}`);
      };
    }
    if (selection.kind === "evidence") {
      return () => {
        onClose();
        navigate("/subledger/open-items");
      };
    }
    return undefined;
  };

  const renderEvidenceCard = (ev: AnalysisEvidence, idx: number) => {
    const evExplanation = isArabic ? ev.explanation : ev.explanationEn ?? ev.explanation;
    const isCredit = ev.polarity === "Credit" || ev.evidenceType === "available_credit";
    return (
      <div
        key={`${ev.sourceItemId ?? ev.sourceReference}-${idx}`}
        style={{
          padding: "0.75rem",
          border: "1px solid var(--color-border-subtle, #e2e8f0)",
          borderRadius: "var(--radius-md, 0.5rem)",
          backgroundColor: "var(--color-surface-subtle, #f8fafc)",
          display: "grid",
          gap: "0.4rem"
        }}
      >
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.5rem", flexWrap: "wrap" }}>
          <strong style={{ fontSize: "0.875rem", color: "var(--color-content-primary, #0f172a)" }}>
            <BidiText>{ev.sourceReference}</BidiText>
          </strong>
          <StatusBadge
            intent={isCredit ? "info" : ev.evidenceType === "overdue_receivable" ? "danger" : "neutral"}
            label={t(`collectionsAnalysis.evidenceTypes.${ev.evidenceType}`, {
              defaultValue: t("collectionsAnalysis.unknownEvidence")
            })}
            size="small"
          />
        </div>
        <div style={{ display: "flex", justifyContent: "space-between", fontSize: "0.8125rem", color: "var(--color-content-secondary, #334155)", flexWrap: "wrap", gap: "0.5rem" }}>
          <span>
            {t("collectionsAnalysis.openBalance")}:{" "}
            <MoneyDisplay value={{ amount: String(ev.openAmount), currency: ev.currency }} displayCurrencyCode />
          </span>
          {ev.dueDate && (
            <span>
              {t("collectionsAnalysis.dueDate")}: <LocalDateDisplay value={ev.dueDate} />
            </span>
          )}
        </div>
        <p style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-secondary, #334155)", lineHeight: 1.5 }}>
          {evExplanation}
        </p>
      </div>
    );
  };

  return (
    <QuickPeekDrawer
      isOpen={Boolean(selection)}
      onClose={onClose}
      title={getTitle()}
      subtitle={getSubtitle()}
      onOpenFullRecord={getFullRecordHandler()}
      fullRecordLabel={
        selection?.kind === "evidence"
          ? t("collectionsAnalysis.openInSubledgerItems")
          : t("collectionsAnalysis.openCustomerCockpit")
      }
      width="500px"
    >
      {selection?.kind === "recommendation" && (() => {
        const rec = selection.item;
        const linkedEvidence = findEvidenceForRecommendation(rec, evidenceItems);
        const recText = isArabic ? rec.explanation : rec.explanationEn ?? rec.explanation;
        const isLegacyMissingEn = !isArabic && !rec.explanationEn;

        return (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
              <StatusBadge
                intent={rec.priority === "High" ? "danger" : rec.priority === "Medium" ? "warning" : "neutral"}
                label={t(`collectionsAnalysis.priorities.${rec.priority}`)}
              />
              <StatusBadge
                intent={
                  rec.status === "Accepted"
                    ? "success"
                    : rec.status === "Rejected"
                      ? "danger"
                      : rec.status === "Deferred"
                        ? "warning"
                        : "info"
                }
                label={t(`collectionsAnalysis.recommendationStatuses.${rec.status}`)}
              />
            </div>

            {rec.amount != null && rec.currency && (
              <div style={{ fontSize: "1.125rem", fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
                <MoneyDisplay
                  value={{ amount: String(rec.amount), currency: rec.currency }}
                  displayCurrencyCode
                  size="large"
                />
              </div>
            )}

            <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-primary, #0f172a)", lineHeight: 1.6 }}>
              {recText}
            </p>

            {isLegacyMissingEn && (
              <Alert variant="info" title={t("collectionsAnalysis.legacyLocalizationTitle")}>
                {t("collectionsAnalysis.legacyLocalizationNotice")}
              </Alert>
            )}

            {rec.status === "Open" && canReview && !isReadOnly && (
              <div>
                <Button
                  variant="primary"
                  onPress={() => {
                    onClose();
                    onOpenReview(rec);
                  }}
                >
                  {t("collectionsAnalysis.reviewAction")}
                </Button>
              </div>
            )}

            <div style={{ borderTop: "1px solid var(--color-border-subtle, #e2e8f0)", paddingTop: "0.875rem" }}>
              <h4 style={{ margin: "0 0 0.625rem 0", fontSize: "0.875rem", fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
                {t("collectionsAnalysis.supportingEvidenceHeading")}
              </h4>
              {!canReadEvidence ? (
                <Alert variant="info" title={t("collectionsAnalysis.noEvidencePermissionTitle")}>
                  {t("collectionsAnalysis.noEvidencePermissionMessage")}
                </Alert>
              ) : linkedEvidence.length > 0 ? (
                <div style={{ display: "grid", gap: "0.625rem" }}>
                  {linkedEvidence.map((ev, idx) => renderEvidenceCard(ev, idx))}
                </div>
              ) : (
                <p style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)" }}>
                  {t("collectionsAnalysis.evidenceNotInLoadedPage")}
                </p>
              )}
            </div>
          </div>
        );
      })()}

      {selection?.kind === "party" && (() => {
        const party = selection.item;
        const partyRecs = recommendations.filter((r) =>
          party.partyId ? r.partyId === party.partyId : r.partyLabel === party.label
        );
        const partyEvidence = evidenceItems.filter((e) =>
          party.partyId ? e.partyId === party.partyId : e.partyLabel === party.label
        );
        const isV3 = definitionVersion >= 3;

        return (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(160px, 1fr))",
                gap: "0.75rem",
                padding: "0.875rem",
                backgroundColor: "var(--color-surface-subtle, #f8fafc)",
                border: "1px solid var(--color-border-subtle, #e2e8f0)",
                borderRadius: "var(--radius-md, 0.5rem)"
              }}
            >
              <div>
                <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                  {isV3 ? t("collectionsAnalysis.grossOpenDebit") : t("collectionsAnalysis.openBalance")}
                </div>
                <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                  <MoneyDisplay
                    value={{
                      amount: String(isV3 ? party.grossOpenDebitAmount ?? 0 : party.openAmount),
                      currency: party.currency
                    }}
                    displayCurrencyCode
                  />
                </div>
              </div>
              <div>
                <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                  {isV3 ? t("collectionsAnalysis.grossOverdueDebit") : t("collectionsAnalysis.overdueBalance")}
                </div>
                <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                  <MoneyDisplay
                    value={{
                      amount: String(isV3 ? party.grossOverdueDebitAmount ?? 0 : party.overdueAmount),
                      currency: party.currency
                    }}
                    displayCurrencyCode
                  />
                </div>
              </div>
              {isV3 && (
                <>
                  <div>
                    <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                      {t("collectionsAnalysis.openCredit")}
                    </div>
                    <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                      <MoneyDisplay
                        value={{ amount: String(party.openCreditAmount ?? 0), currency: party.currency }}
                        displayCurrencyCode
                      />
                    </div>
                  </div>
                  <div>
                    <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
                      {t("collectionsAnalysis.signedNetOpen")}
                    </div>
                    <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                      <MoneyDisplay
                        value={{ amount: String(party.signedNetOpenAmount ?? 0), currency: party.currency }}
                        displayCurrencyCode
                        coloredSign
                      />
                    </div>
                  </div>
                </>
              )}
            </div>

            {partyRecs.length > 0 && (
              <div>
                <h4 style={{ margin: "0 0 0.5rem 0", fontSize: "0.875rem", fontWeight: 700 }}>
                  {t("collectionsAnalysis.recommendationsTitle")} ({partyRecs.length})
                </h4>
                <div style={{ display: "grid", gap: "0.5rem" }}>
                  {partyRecs.map((rec) => (
                    <div
                      key={rec.id}
                      style={{
                        padding: "0.75rem",
                        border: "1px solid var(--color-border-default, #cbd5e1)",
                        borderRadius: "var(--radius-md, 0.5rem)",
                        display: "flex",
                        justifyContent: "space-between",
                        alignItems: "center",
                        gap: "0.5rem",
                        flexWrap: "wrap"
                      }}
                    >
                      <div style={{ fontSize: "0.8125rem", flex: 1 }}>
                        <div style={{ fontWeight: 600 }}>
                          {t(`collectionsAnalysis.rules.${rec.ruleCode}`, {
                            defaultValue: t("collectionsAnalysis.defaultRuleLabel")
                          })}
                        </div>
                        <div style={{ color: "var(--color-content-secondary, #334155)", marginTop: "0.2rem" }}>
                          {isArabic ? rec.explanation : rec.explanationEn ?? rec.explanation}
                        </div>
                      </div>
                      {rec.status === "Open" && canReview && !isReadOnly && (
                        <Button
                          size="compact"
                          variant="secondary"
                          onPress={() => {
                            onClose();
                            onOpenReview(rec);
                          }}
                        >
                          {t("collectionsAnalysis.reviewAction")}
                        </Button>
                      )}
                    </div>
                  ))}
                </div>
              </div>
            )}

            <div>
              <h4 style={{ margin: "0 0 0.5rem 0", fontSize: "0.875rem", fontWeight: 700 }}>
                {t("collectionsAnalysis.supportingEvidenceHeading")}
              </h4>
              {!canReadEvidence ? (
                <Alert variant="info" title={t("collectionsAnalysis.noEvidencePermissionTitle")}>
                  {t("collectionsAnalysis.noEvidencePermissionMessage")}
                </Alert>
              ) : partyEvidence.length > 0 ? (
                <div style={{ display: "grid", gap: "0.625rem" }}>
                  {partyEvidence.map((ev, idx) => renderEvidenceCard(ev, idx))}
                </div>
              ) : (
                <p style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-muted, #64748b)" }}>
                  {t("collectionsAnalysis.evidenceNotInLoadedPage")}
                </p>
              )}
            </div>
          </div>
        );
      })()}

      {selection?.kind === "evidence" && (() => {
        const ev = selection.item;
        const evExplanation = isArabic ? ev.explanation : ev.explanationEn ?? ev.explanation;
        const isLegacyMissingEn = !isArabic && !ev.explanationEn;

        return (
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div style={{ display: "grid", gap: "0.625rem", fontSize: "0.875rem" }}>
              <div>
                <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.5rem" }}>
                  {t("collectionsAnalysis.sourceReference")}:
                </span>
                <strong><BidiText>{ev.sourceReference}</BidiText></strong>
              </div>
              <div>
                <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.5rem" }}>
                  {t("collectionsAnalysis.openBalance")}:
                </span>
                <MoneyDisplay value={{ amount: String(ev.openAmount), currency: ev.currency }} displayCurrencyCode />
              </div>
              {ev.transactionAmount != null && ev.transactionCurrency && (
                <div>
                  <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.5rem" }}>
                    {t("collectionsAnalysis.transactionAmount")}:
                  </span>
                  <MoneyDisplay
                    value={{ amount: String(ev.transactionAmount), currency: ev.transactionCurrency }}
                    displayCurrencyCode
                  />
                </div>
              )}
              {ev.dueDate && (
                <div>
                  <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.5rem" }}>
                    {t("collectionsAnalysis.dueDate")}:
                  </span>
                  <LocalDateDisplay value={ev.dueDate} />
                </div>
              )}
            </div>

            <p style={{ margin: 0, fontSize: "0.875rem", lineHeight: 1.6, color: "var(--color-content-primary, #0f172a)" }}>
              {evExplanation}
            </p>

            {isLegacyMissingEn && (
              <Alert variant="info" title={t("collectionsAnalysis.legacyLocalizationTitle")}>
                {t("collectionsAnalysis.legacyLocalizationNotice")}
              </Alert>
            )}
          </div>
        );
      })()}
    </QuickPeekDrawer>
  );
}
