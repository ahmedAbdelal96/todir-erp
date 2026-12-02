import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  TextArea
} from "../../../components/primitives/index.ts";
import { MoneyDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { RecommendationExplanation } from "../components/recommendation-explanation.tsx";
import type {
  AnalysisRecommendation,
  RecommendationDecision
} from "../services/collections-analysis-api.ts";

export interface CollectionsRecommendationReviewDialogProps {
  readonly recommendation: AnalysisRecommendation | null;
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly onSubmit: (input: {
    id: string;
    decision: RecommendationDecision;
    expectedVersion: number;
    note?: string | undefined;
  }) => Promise<void>;
  readonly isPending: boolean;
  readonly isReadOnly: boolean;
  readonly canReview: boolean;
  readonly conflictError: boolean;
  readonly submitError: string | null;
}

export function CollectionsRecommendationReviewDialog({
  recommendation,
  isOpen,
  onClose,
  onSubmit,
  isPending,
  isReadOnly,
  canReview,
  conflictError,
  submitError
}: CollectionsRecommendationReviewDialogProps): React.JSX.Element | null {
  const { t, i18n } = useTranslation("subledger");
  const [note, setNote] = useState("");
  const isArabic = i18n.language.startsWith("ar");

  useEffect(() => {
    if (isOpen) {
      setNote("");
    }
  }, [isOpen, recommendation?.id]);

  if (!recommendation) return null;

  const isLegacyMissingEnglish = !isArabic && !recommendation.explanationEn && !recommendation.amount;

  const priorityIntent =
    recommendation.priority === "High"
      ? "danger"
      : recommendation.priority === "Medium"
        ? "warning"
        : "neutral";

  const statusIntent =
    recommendation.status === "Accepted"
      ? "success"
      : recommendation.status === "Rejected"
        ? "danger"
        : recommendation.status === "Deferred"
          ? "warning"
          : "info";

  const canAct =
    canReview && !isReadOnly && recommendation.status === "Open" && !isPending;

  const handleDecision = async (decision: RecommendationDecision) => {
    if (!canAct) return;
    await onSubmit({
      id: recommendation.id,
      decision,
      expectedVersion: recommendation.version,
      note: note.trim() || undefined
    });
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => {
        if (!open && !isPending) onClose();
      }}
      title={t("collectionsAnalysis.reviewDialogTitle")}
      description={t("collectionsAnalysis.reviewDialogSubtitle")}
      size="medium"
      isDismissable={!isPending}
    >
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        <Alert variant="info" title={t("collectionsAnalysis.advisoryActionTitle")}>
          {t("collectionsAnalysis.advisoryActionDisclaimer")}
        </Alert>

        {conflictError && (
          <Alert variant="warning" title={t("collectionsAnalysis.reviewConflictTitle")}>
            {t("collectionsAnalysis.reviewConflictMessage")}
          </Alert>
        )}

        {submitError && !conflictError && (
          <Alert variant="danger" title={t("collectionsAnalysis.reviewErrorTitle")}>
            {submitError}
          </Alert>
        )}

        {isReadOnly && (
          <Alert variant="warning" title={t("collectionsAnalysis.readOnlyTitle")}>
            {t("collectionsAnalysis.readOnlyMessage")}
          </Alert>
        )}

        <div
          style={{
            display: "grid",
            gap: "0.75rem",
            padding: "1rem",
            backgroundColor: "var(--color-surface-subtle, #f8fafc)",
            border: "1px solid var(--color-border-subtle, #e2e8f0)",
            borderRadius: "var(--radius-md, 0.5rem)"
          }}
        >
          <div
            style={{
              display: "flex",
              flexWrap: "wrap",
              justifyContent: "space-between",
              alignItems: "center",
              gap: "0.5rem"
            }}
          >
            <strong style={{ fontSize: "1rem", color: "var(--color-content-primary, #0f172a)" }}>
              {recommendation.partyLabel ?? t("collectionsAnalysis.unnamedCustomer")}
            </strong>
            <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
              <StatusBadge
                intent={priorityIntent}
                label={t(`collectionsAnalysis.priorities.${recommendation.priority}`)}
                size="small"
              />
              <StatusBadge
                intent={statusIntent}
                label={t(`collectionsAnalysis.recommendationStatuses.${recommendation.status}`)}
                size="small"
              />
            </div>
          </div>

          <div
            style={{
              display: "flex",
              flexWrap: "wrap",
              gap: "1.25rem",
              fontSize: "0.875rem",
              color: "var(--color-content-secondary, #334155)"
            }}
          >
            {recommendation.amount != null && recommendation.currency && (
              <div>
                <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                  {t("collectionsAnalysis.amountLabel")}:
                </span>
                <MoneyDisplay
                  value={{ amount: String(recommendation.amount), currency: recommendation.currency }}
                  displayCurrencyCode
                />
              </div>
            )}
            {recommendation.sourceReference && (
              <div>
                <span style={{ color: "var(--color-content-muted, #64748b)", marginInlineEnd: "0.35rem" }}>
                  {t("collectionsAnalysis.sourceReference")}:
                </span>
                <BidiText>{recommendation.sourceReference}</BidiText>
              </div>
            )}
          </div>

          <div style={{ fontSize: "0.875rem", color: "var(--color-content-primary, #0f172a)", lineHeight: 1.55 }}>
            <RecommendationExplanation recommendation={recommendation} />
          </div>

          {isLegacyMissingEnglish && (
            <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted, #64748b)" }}>
              {t("collectionsAnalysis.legacyLocalizationNotice")}
            </div>
          )}
        </div>

        {recommendation.status === "Open" && canReview && !isReadOnly ? (
          <>
            <TextArea
              label={t("collectionsAnalysis.reviewNoteLabel")}
              placeholder={t("collectionsAnalysis.reviewNotePlaceholder")}
              value={note}
              onChange={(val) => setNote(val)}
              rows={3}
              isDisabled={isPending}
            />

            <div
              style={{
                display: "flex",
                flexWrap: "wrap",
                justifyContent: "flex-end",
                gap: "0.625rem",
                paddingTop: "0.5rem",
                borderTop: "1px solid var(--color-border-subtle, #e2e8f0)"
              }}
            >
              <Button variant="ghost" onPress={onClose} isDisabled={isPending}>
                {t("common.cancel")}
              </Button>
              <Button
                variant="danger"
                onPress={() => void handleDecision("Rejected")}
                isDisabled={!canAct}
              >
                {t("collectionsAnalysis.reject")}
              </Button>
              <Button
                variant="secondary"
                onPress={() => void handleDecision("Deferred")}
                isDisabled={!canAct}
              >
                {t("collectionsAnalysis.defer")}
              </Button>
              <Button
                variant="primary"
                onPress={() => void handleDecision("Accepted")}
                isLoading={isPending}
                isDisabled={!canAct}
              >
                {t("collectionsAnalysis.accept")}
              </Button>
            </div>
          </>
        ) : (
          <>
            {conflictError && note.trim().length > 0 && (
              <TextArea
                label={t("collectionsAnalysis.reviewNoteLabel")}
                placeholder={t("collectionsAnalysis.reviewNotePlaceholder")}
                value={note}
                onChange={() => {}}
                rows={3}
                isReadOnly
              />
            )}
            <div
              style={{
                display: "flex",
                justifyContent: "flex-end",
                paddingTop: "0.5rem",
                borderTop: "1px solid var(--color-border-subtle, #e2e8f0)"
              }}
            >
              <Button variant="secondary" onPress={onClose}>
                {t("collectionsAnalysis.close")}
              </Button>
            </div>
          </>
        )}
      </div>
    </Dialog>
  );
}
