import React from "react";
import { useTranslation } from "react-i18next";
import { MoneyDisplay } from "../../../components/fields/index.ts";
import type { AnalysisRecommendation } from "../services/collections-analysis-api.ts";

export interface RecommendationExplanationProps {
  readonly recommendation: AnalysisRecommendation;
}

/**
 * Renders business-readable recommendation prose without exposing raw backend decimal strings
 * (e.g. `100000.000000 EGP`). For supported deterministic rules with structured `amount` and
 * `currency`, formats the amount via `MoneyDisplay`; otherwise preserves the saved text.
 */
export function RecommendationExplanation({
  recommendation
}: RecommendationExplanationProps): React.JSX.Element {
  const { t, i18n } = useTranslation("subledger");
  const isArabic = i18n.language.startsWith("ar");

  if (recommendation.amount != null && recommendation.currency) {
    if (recommendation.ruleCode === "OVERDUE_HIGH_BALANCE") {
      return (
        <span>
          {t("collectionsAnalysis.ruleProse.OVERDUE_HIGH_BALANCE.prefix")}{" "}
          <strong style={{ fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
            <MoneyDisplay
              value={{ amount: String(recommendation.amount), currency: recommendation.currency }}
              displayCurrencyCode
            />
          </strong>{" "}
          {t("collectionsAnalysis.ruleProse.OVERDUE_HIGH_BALANCE.suffix")}
        </span>
      );
    }
    if (recommendation.ruleCode === "PARTIAL_SETTLEMENT_FOLLOW_UP") {
      return (
        <span>
          {t("collectionsAnalysis.ruleProse.PARTIAL_SETTLEMENT_FOLLOW_UP.prefix")}{" "}
          <strong style={{ fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
            <MoneyDisplay
              value={{ amount: String(recommendation.amount), currency: recommendation.currency }}
              displayCurrencyCode
            />
          </strong>{" "}
          {t("collectionsAnalysis.ruleProse.PARTIAL_SETTLEMENT_FOLLOW_UP.suffix")}
        </span>
      );
    }
    if (recommendation.ruleCode === "CONCENTRATION_REVIEW") {
      return (
        <span>
          {t("collectionsAnalysis.ruleProse.CONCENTRATION_REVIEW.prefix")}{" "}
          <strong style={{ fontWeight: 700, color: "var(--color-content-primary, #0f172a)" }}>
            <MoneyDisplay
              value={{ amount: String(recommendation.amount), currency: recommendation.currency }}
              displayCurrencyCode
            />
          </strong>{" "}
          {t("collectionsAnalysis.ruleProse.CONCENTRATION_REVIEW.suffix")}
        </span>
      );
    }
  }

  return (
    <span>
      {isArabic
        ? recommendation.explanation
        : recommendation.explanationEn ?? recommendation.explanation}
    </span>
  );
}
