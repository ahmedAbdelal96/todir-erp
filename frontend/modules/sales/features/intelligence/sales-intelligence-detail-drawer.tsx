import React from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  EmptyState,
  LoadingState,
  QuickPeekDrawer,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../../components/primitives/index.ts";
import {
  LocalDateDisplay,
  MoneyDisplay,
  StatusBadge
} from "../../../../components/fields/index.ts";
import type {
  AnalysisEvidence,
  AnalysisRecommendation,
  SalesAnalysisChannel
} from "../../services/sales-intelligence-api.ts";
import type { EvidenceResolutionResult } from "../../components/sales-intelligence-helpers.ts";

export type SalesIntelligenceDrawerSelection =
  | { readonly kind: "recommendation"; readonly item: AnalysisRecommendation }
  | { readonly kind: "channel"; readonly item: SalesAnalysisChannel }
  | { readonly kind: "evidence"; readonly item: AnalysisEvidence }
  | null;

interface SalesIntelligenceDetailDrawerProps {
  readonly selection: SalesIntelligenceDrawerSelection;
  readonly onClose: () => void;
  readonly resolvedEvidence?: EvidenceResolutionResult | undefined;
  readonly isLoadingEvidence: boolean;
  readonly canReadEvidence: boolean;
  readonly canReviewRecommendations: boolean;
  readonly onReviewRecommendation?: (recommendation: AnalysisRecommendation) => void;
  readonly getChannelLabel: (channel: string) => string;
  readonly getRuleLabel: (ruleCode: string) => string;
  readonly getPriorityIntent: (priority: string) => "danger" | "warning" | "info" | "neutral";
  readonly getStatusIntent: (status: string) => "neutral" | "info" | "success" | "warning";
}

export function SalesIntelligenceDetailDrawer({
  selection,
  onClose,
  resolvedEvidence,
  isLoadingEvidence,
  canReadEvidence,
  canReviewRecommendations,
  onReviewRecommendation,
  getChannelLabel,
  getRuleLabel,
  getPriorityIntent,
  getStatusIntent
}: SalesIntelligenceDetailDrawerProps): React.JSX.Element {
  const { t, i18n } = useTranslation("sales");
  const isArabic = i18n.language.startsWith("ar");

  const title =
    selection?.kind === "recommendation"
      ? getRuleLabel(selection.item.ruleCode)
      : selection?.kind === "channel"
        ? getChannelLabel(selection.item.channel)
        : selection?.kind === "evidence"
          ? selection.item.sourceReference
          : "";

  const subtitle =
    selection?.kind === "recommendation"
      ? `${t("intelligence.recommendationDrawerSubtitle")} • ${selection.item.currency}`
      : selection?.kind === "channel"
        ? `${t("intelligence.channelDrawerSubtitle")} • ${selection.item.currency}`
        : selection?.kind === "evidence"
          ? `${selection.item.sourceType ?? selection.item.evidenceType} • ${selection.item.currency}`
          : undefined;

  return (
    <QuickPeekDrawer
      isOpen={selection !== null}
      onClose={onClose}
      title={title}
      subtitle={subtitle}
    >
      {selection?.kind === "recommendation" ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <div style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem", alignItems: "center" }}>
            <StatusBadge
              label={t(`intelligence.priorities.${selection.item.priority}`, {
                defaultValue: selection.item.priority
              })}
              intent={getPriorityIntent(selection.item.priority)}
            />
            <StatusBadge
              label={t(`intelligence.reviewStatuses.${selection.item.status}`, {
                defaultValue: selection.item.status
              })}
              intent={getStatusIntent(selection.item.status)}
            />
            {selection.item.policyVersion ? (
              <StatusBadge
                label={`${t("intelligence.policyLabel")}: ${selection.item.policyVersion}`}
                intent="neutral"
              />
            ) : null}
          </div>

          <div
            style={{
              padding: "0.875rem",
              borderRadius: "var(--radius-md)",
              border: "1px solid var(--color-border-subtle)",
              background: "var(--color-surface-subtle)"
            }}
          >
            <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", marginBottom: "0.25rem" }}>
              {t("intelligence.financialImpactLabel")}
            </div>
            <div style={{ fontSize: "1.125rem", fontWeight: 700 }}>
              <MoneyDisplay
                value={{ amount: String(selection.item.amount), currency: selection.item.currency }}
                displayCurrencyCode
              />
            </div>
          </div>

          {selection.item.partyLabel ? (
            <div>
              <div style={{ fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("intelligence.historicalCustomerLabel")}
              </div>
              <BidiText>{selection.item.partyLabel}</BidiText>
            </div>
          ) : null}

          <div>
            <div style={{ fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("intelligence.explanationLabel")}
            </div>
            <p style={{ margin: 0, fontSize: "0.875rem", lineHeight: 1.6 }}>
              <BidiText>
                {isArabic
                  ? selection.item.explanation
                  : selection.item.explanationEn ?? selection.item.explanation}
              </BidiText>
            </p>
          </div>

          <div>
            <div style={{ fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
              {t("intelligence.suggestedActionLabel")}
            </div>
            <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-secondary)", lineHeight: 1.6 }}>
              {t(`intelligence.suggestedActions.${selection.item.ruleCode}`, {
                defaultValue: t("intelligence.suggestedActions.DEFAULT")
              })}
            </p>
          </div>

          {canReviewRecommendations && onReviewRecommendation ? (
            <div>
              <Button
                variant="primary"
                onClick={() => onReviewRecommendation(selection.item)}
                data-testid="drawer-review-recommendation-btn"
              >
                {t("intelligence.reviewAction")}
              </Button>
            </div>
          ) : null}

          <div>
            <div style={{ fontSize: "0.875rem", fontWeight: 700, marginBottom: "0.5rem" }}>
              {t("intelligence.supportingEvidenceTitle")}
            </div>
            {!canReadEvidence ? (
              <Alert variant="warning" title={t("intelligence.evidenceRestrictedTitle")}>
                {t("intelligence.evidenceRestrictedBody")}
              </Alert>
            ) : isLoadingEvidence ? (
              <LoadingState message={t("intelligence.loadingEvidence")} />
            ) : (resolvedEvidence?.resolved.length ?? 0) > 0 ? (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("intelligence.evidencePeriod")}</TableHead>
                    <TableHead>{t("intelligence.evidenceReference")}</TableHead>
                    <TableHead>{t("intelligence.evidenceDate")}</TableHead>
                    <TableHead>{t("intelligence.evidenceAmount")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {resolvedEvidence?.resolved.map((ev) => (
                    <TableRow key={`${ev.sourceType ?? ev.evidenceType}|${ev.sourceItemId ?? ev.sourceReference}|${ev.analysisPeriod ?? ""}`}>
                      <TableCell>
                        <StatusBadge
                          label={t(`intelligence.periods.${ev.analysisPeriod ?? "Current"}`, {
                            defaultValue: ev.analysisPeriod ?? "Current"
                          })}
                          intent={ev.analysisPeriod === "Comparison" ? "neutral" : "info"}
                        />
                      </TableCell>
                      <TableCell>
                        <BidiText>{ev.sourceReference}</BidiText>
                      </TableCell>
                      <TableCell>
                        <LocalDateDisplay value={ev.dueDate} />
                      </TableCell>
                      <TableCell>
                        <MoneyDisplay
                          value={{ amount: String(ev.openAmount), currency: ev.currency }}
                          displayCurrencyCode
                        />
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            ) : (
              <EmptyState
                title={t("intelligence.noLinkedEvidenceTitle")}
                description={t("intelligence.noLinkedEvidenceBody")}
              />
            )}

            {(resolvedEvidence?.unresolvedRefs.length ?? 0) > 0 ? (
              <Alert variant="warning" title={t("intelligence.unresolvedEvidenceTitle")}>
                {t("intelligence.unresolvedEvidenceBody", {
                  count: resolvedEvidence?.unresolvedRefs.length ?? 0
                })}
              </Alert>
            ) : null}
          </div>
        </div>
      ) : null}

      {selection?.kind === "channel" ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
            <div style={{ padding: "0.75rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)" }}>
              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.currentNetSales")}</div>
              <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                <MoneyDisplay value={{ amount: String(selection.item.netSales), currency: selection.item.currency }} displayCurrencyCode />
              </div>
            </div>
            <div style={{ padding: "0.75rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)" }}>
              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.previousNetSales")}</div>
              <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                <MoneyDisplay value={{ amount: String(selection.item.previousNetSales), currency: selection.item.currency }} displayCurrencyCode />
              </div>
            </div>
            <div style={{ padding: "0.75rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)" }}>
              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.returns")}</div>
              <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                <MoneyDisplay value={{ amount: String(selection.item.returns), currency: selection.item.currency }} displayCurrencyCode />
              </div>
            </div>
            <div style={{ padding: "0.75rem", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-subtle)" }}>
              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.discounts")}</div>
              <div style={{ fontWeight: 700, marginTop: "0.25rem" }}>
                <MoneyDisplay value={{ amount: String(selection.item.discountAmount), currency: selection.item.currency }} displayCurrencyCode />
              </div>
            </div>
          </div>
          <div style={{ fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
            {t("intelligence.documentCountLabel")}: <strong>{selection.item.saleCount}</strong>
          </div>
        </div>
      ) : null}

      {selection?.kind === "evidence" ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "0.875rem" }}>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <StatusBadge
              label={t(`intelligence.periods.${selection.item.analysisPeriod ?? "Current"}`, {
                defaultValue: selection.item.analysisPeriod ?? "Current"
              })}
              intent={selection.item.analysisPeriod === "Comparison" ? "neutral" : "info"}
            />
            <StatusBadge
              label={t(`intelligence.evidenceTypes.${selection.item.evidenceType}`, {
                defaultValue: selection.item.evidenceType
              })}
              intent={selection.item.evidenceType === "sales_return" ? "warning" : "success"}
            />
          </div>
          <div>
            <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.evidenceAmount")}</div>
            <div style={{ fontSize: "1.125rem", fontWeight: 700 }}>
              <MoneyDisplay value={{ amount: String(selection.item.openAmount), currency: selection.item.currency }} displayCurrencyCode />
            </div>
          </div>
          {selection.item.dueDate ? (
            <div>
              <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.evidenceDate")}</div>
              <div><LocalDateDisplay value={selection.item.dueDate} /></div>
            </div>
          ) : null}
          <div>
            <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>{t("intelligence.explanationLabel")}</div>
            <p style={{ margin: "0.25rem 0 0", fontSize: "0.875rem" }}>
              <BidiText>
                {isArabic
                  ? selection.item.explanation
                  : selection.item.explanationEn ?? selection.item.explanation}
              </BidiText>
            </p>
          </div>
        </div>
      ) : null}
    </QuickPeekDrawer>
  );
}
