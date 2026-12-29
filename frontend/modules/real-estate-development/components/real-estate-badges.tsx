import React from "react";
import { useTranslation } from "react-i18next";
import { StatusBadge, type StatusIntent } from "../../../components/fields/status-badge.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { LocalDateDisplay } from "../../../components/fields/local-date-display.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { extractRealEstateErrorCode } from "../services/real-estate-api.ts";

function intentForAvailability(status: string): StatusIntent {
  switch (status) {
    case "Available":
      return "success";
    case "Held":
    case "Reserved":
      return "warning";
    case "Contracted":
      return "info";
    case "Disputed":
    case "Blocked":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForAuthority(status: string): StatusIntent {
  switch (status) {
    case "Verified":
      return "success";
    case "EvidenceRecorded":
      return "info";
    case "Rejected":
      return "danger";
    default:
      return "warning";
  }
}

function intentForOffer(status: string): StatusIntent {
  switch (status) {
    case "Issued":
    case "Accepted":
      return "success";
    case "Expired":
    case "Withdrawn":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForInquiry(status: string): StatusIntent {
  switch (status) {
    case "Qualified":
      return "success";
    case "Open":
      return "info";
    case "Disputed":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForReservation(status: string): StatusIntent {
  switch (status) {
    case "Reserved":
    case "Converted":
      return "success";
    case "Held":
      return "warning";
    case "Disputed":
    case "Expired":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForDeposit(status: string): StatusIntent {
  switch (status) {
    case "Linked":
    case "Verified":
    case "VerifiedCleared":
    case "Protected":
      return "success";
    case "Pending":
    case "VerifiedPending":
      return "warning";
    case "Disputed":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForContract(status: string): StatusIntent {
  switch (status) {
    case "Recorded":
      return "info";
    case "Disputed":
    case "Terminated":
      return "danger";
    default:
      return "neutral";
  }
}

function intentForLegalEffect(status: string): StatusIntent {
  switch (status) {
    case "Effective":
      return "success";
    case "Blocked":
      return "danger";
    default:
      return "warning";
  }
}

function intentForFinanceEffect(status: string): StatusIntent {
  switch (status) {
    case "Posted":
      return "success";
    case "Pending":
      return "warning";
    default:
      return "neutral";
  }
}

export function useRealEstateEnumLabel() {
  const { t } = useTranslation("realEstateDevelopment");
  return (group: string, value: string): string =>
    t(`enums.${group}.${value}` as never, { defaultValue: value });
}

export function AvailabilityBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForAvailability(status)} label={label("availabilityStatus", status)} />;
}

export function ReleaseBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  const intent: StatusIntent = status === "Released" ? "success" : status === "Blocked" ? "danger" : "neutral";
  return <StatusBadge intent={intent} label={label("releaseState", status)} />;
}

export function AuthorityBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForAuthority(status)} label={label("authorityState", status)} />;
}

export function OfferBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForOffer(status)} label={label("offerState", status)} />;
}

export function InquiryBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForInquiry(status)} label={label("inquiryState", status)} />;
}

export function ReservationBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForReservation(status)} label={label("reservationState", status)} />;
}

export function DepositBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForDeposit(status)} label={label("depositState", status)} />;
}

export function ContractBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForContract(status)} label={label("contractState", status)} />;
}

export function LegalEffectBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForLegalEffect(status)} label={label("legalEffectState", status)} />;
}

export function FinanceEffectBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={intentForFinanceEffect(status)} label={label("financeEffectState", status)} />;
}

export function PossessionBadge({ status }: { readonly status: string }): React.JSX.Element {
  const label = useRealEstateEnumLabel();
  return <StatusBadge intent={status === "HandedOver" ? "success" : "neutral"} label={label("possessionState", status)} />;
}

export function RealEstateMoney({ amount, currencyCode }: { readonly amount: number | null | undefined; readonly currencyCode: string | null | undefined }): React.JSX.Element {
  if (amount === null || amount === undefined || !currencyCode) {
    return <span>—</span>;
  }
  return (
    <BidiText>
      <MoneyDisplay value={{ amount: amount.toFixed(2), currency: currencyCode }} displayCurrencyCode />
    </BidiText>
  );
}

export function RealEstateDate({ value }: { readonly value: string | null | undefined }): React.JSX.Element {
  if (!value) return <span>—</span>;
  return (
    <BidiText>
      <LocalDateDisplay value={value} />
    </BidiText>
  );
}

export function useRealEstateErrorMessage() {
  const { t } = useTranslation("realEstateDevelopment");
  return (error: unknown): string => {
    const code = extractRealEstateErrorCode(error);
    if (code) {
      return t(`errors.${code}` as never, { defaultValue: t("messages.errorTitle") });
    }
    return t("messages.errorTitle");
  };
}
