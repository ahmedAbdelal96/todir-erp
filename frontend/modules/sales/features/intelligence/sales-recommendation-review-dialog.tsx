import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  Dialog
} from "../../../../components/primitives/index.ts";
import { MoneyDisplay, StatusBadge } from "../../../../components/fields/index.ts";
import type {
  AnalysisRecommendation,
  RecommendationDecision
} from "../../services/sales-intelligence-api.ts";

interface SalesRecommendationReviewDialogProps {
  readonly recommendation: AnalysisRecommendation | null;
  readonly isSubmitting: boolean;
  readonly errorMessage?: string | null;
  readonly onClose: () => void;
  readonly onSubmit: (decision: RecommendationDecision, note: string) => void;
  readonly getRuleLabel: (ruleCode: string) => string;
}

export function SalesRecommendationReviewDialog({
  recommendation,
  isSubmitting,
  errorMessage,
  onClose,
  onSubmit,
  getRuleLabel
}: SalesRecommendationReviewDialogProps): React.JSX.Element {
  const { t, i18n } = useTranslation("sales");
  const isArabic = i18n.language.startsWith("ar");
  const [decision, setDecision] = useState<RecommendationDecision>("Accepted");
  const [note, setNote] = useState("");

  useEffect(() => {
    if (recommendation) {
      setDecision(
        recommendation.status === "Open" ? "Accepted" : recommendation.status
      );
      setNote("");
    }
  }, [recommendation]);

  return (
    <Dialog
      isOpen={recommendation !== null}
      onClose={isSubmitting ? () => undefined : onClose}
      title={t("intelligence.reviewDialogTitle")}
      size="medium"
    >
      {recommendation ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.75rem", flexWrap: "wrap" }}>
            <strong>{getRuleLabel(recommendation.ruleCode)}</strong>
            <StatusBadge
              label={t(`intelligence.priorities.${recommendation.priority}`, {
                defaultValue: recommendation.priority
              })}
              intent={recommendation.priority === "High" ? "danger" : recommendation.priority === "Medium" ? "warning" : "info"}
            />
          </div>

          <div style={{ fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
            <BidiText>
              {isArabic
                ? recommendation.explanation
                : recommendation.explanationEn ?? recommendation.explanation}
            </BidiText>
          </div>

          <div style={{ fontSize: "0.875rem" }}>
            {t("intelligence.financialImpactLabel")}:{" "}
            <strong>
              <MoneyDisplay
                value={{ amount: String(recommendation.amount), currency: recommendation.currency }}
                displayCurrencyCode
              />
            </strong>
          </div>
          <div style={{ color: "var(--color-content-muted)", fontSize: "0.75rem", lineHeight: 1.45 }}>
            {t("intelligence.recommendationAmountNotice")}
          </div>

          <div>
            <label
              htmlFor="sales-rec-decision"
              style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.375rem" }}
            >
              {t("intelligence.reviewDecisionLabel")}
            </label>
            <select
              id="sales-rec-decision"
              value={decision}
              disabled={isSubmitting}
              onChange={(e) => setDecision(e.target.value as RecommendationDecision)}
              style={{
                width: "100%",
                padding: "0.5rem 0.75rem",
                borderRadius: "var(--radius-md)",
                border: "1px solid var(--color-border-strong)",
                background: "var(--color-surface-card)",
                color: "var(--color-content-primary)"
              }}
            >
              <option value="Accepted">{t("intelligence.reviewStatuses.Accepted")}</option>
              <option value="Rejected">{t("intelligence.reviewStatuses.Rejected")}</option>
              <option value="Deferred">{t("intelligence.reviewStatuses.Deferred")}</option>
            </select>
          </div>

          <div>
            <label
              htmlFor="sales-rec-note"
              style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.375rem" }}
            >
              {t("intelligence.reviewNoteInputLabel")}
            </label>
            <textarea
              id="sales-rec-note"
              rows={3}
              value={note}
              disabled={isSubmitting}
              onChange={(e) => setNote(e.target.value)}
              placeholder={t("intelligence.reviewNotePlaceholder")}
              style={{
                width: "100%",
                padding: "0.5rem 0.75rem",
                borderRadius: "var(--radius-md)",
                border: "1px solid var(--color-border-strong)",
                background: "var(--color-surface-card)",
                color: "var(--color-content-primary)",
                resize: "vertical"
              }}
            />
          </div>

          {errorMessage ? (
            <Alert variant="danger" title={t("intelligence.reviewErrorTitle")}>
              {errorMessage}
            </Alert>
          ) : null}

          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
            <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
              {t("common.cancel")}
            </Button>
            <Button
              variant="primary"
              isLoading={isSubmitting}
              disabled={isSubmitting}
              onClick={() => onSubmit(decision, note)}
              data-testid="submit-sales-recommendation-review-btn"
            >
              {t("intelligence.saveReviewAction")}
            </Button>
          </div>
        </div>
      ) : null}
    </Dialog>
  );
}
