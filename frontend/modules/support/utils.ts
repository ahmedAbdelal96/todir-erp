import type { TFunction } from "i18next";
import { ApiError } from "../../core/api/http-client.ts";
import type { StatusIntent } from "../../components/fields/status-badge.tsx";
import type { PageHelpContent } from "../../components/pages/page-help.tsx";
import type { SupportCaseStatus, SupportPriority, SupportSeverity } from "./types.ts";

export function caseStatusIntent(status: SupportCaseStatus): StatusIntent {
  switch (status) {
    case "New":
      return "info";
    case "Open":
      return "warning";
    case "Resolved":
      return "success";
    case "Closed":
    case "Cancelled":
    case "Merged":
      return "neutral";
  }
}

export function priorityIntent(priority: SupportPriority): StatusIntent {
  switch (priority) {
    case "Urgent":
      return "danger";
    case "High":
      return "warning";
    case "Normal":
      return "info";
    case "Low":
      return "neutral";
  }
}

export function severityIntent(severity: SupportSeverity): StatusIntent {
  switch (severity) {
    case "Critical":
      return "danger";
    case "Major":
      return "warning";
    case "Normal":
      return "info";
    case "Minor":
      return "neutral";
  }
}

export function handoffStateIntent(state: string): StatusIntent {
  switch (state) {
    case "Completed":
      return "success";
    case "InProgress":
    case "Accepted":
      return "info";
    case "Requested":
      return "warning";
    case "Rejected":
    case "Cancelled":
      return "danger";
    default:
      return "neutral";
  }
}

export function mapSupportError(err: unknown, t: TFunction<"support">): string {
  const localCode = err instanceof Error && err.message.startsWith("support.") ? err.message : undefined;
  if (err instanceof ApiError) {
    const code =
      (err.problemDetails as { code?: string } | undefined)?.code ??
      err.problemDetails?.title;
    if (code && code.startsWith("support.")) {
      const key = `errors.${code}`;
      const translated = (t as unknown as (k: string, o?: { defaultValue?: string }) => string)(
        key,
        { defaultValue: "" }
      );
      if (translated) return translated;
    }
    if (err.status === 403) {
      return t("labels.noPermission");
    }
    if (err.status === 404) {
      return t("errors.support.case_not_found");
    }
    if (err.status === 409) {
      return t("errors.support.invalid_case_transition");
    }
  }
  if (localCode) {
    const translated = (t as unknown as (k: string, o?: { defaultValue?: string }) => string)(
      `errors.${localCode}`,
      { defaultValue: "" }
    );
    if (translated) return translated;
  }
  return t("labels.errorGeneric");
}

export function formatShortDateTime(iso: string | null | undefined, locale: string): string {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "—";
  return new Intl.DateTimeFormat(locale === "ar" ? "ar-EG" : "en-US", {
    year: "numeric",
    month: "short",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    numberingSystem: "latn"
  }).format(d);
}

export function formatReportPeriod(from: string | null | undefined, to: string | null | undefined, locale: string): string {
  const formatDate = (value: string | null | undefined): string => {
    if (!value) return "—";
    // Report boundaries are calendar dates. Formatting the UTC end-of-day instant
    // in a local timezone can move the displayed end date into the next day.
    const dateOnly = value.match(/^\d{4}-\d{2}-\d{2}/)?.[0];
    const date = new Date(dateOnly ? `${dateOnly}T12:00:00Z` : value);
    if (Number.isNaN(date.getTime())) return "—";
    return new Intl.DateTimeFormat(locale === "ar" ? "ar-EG" : "en-US", {
      year: "numeric",
      month: "short",
      day: "2-digit",
      numberingSystem: "latn"
    }).format(date);
  };
  return `${formatDate(from)} — ${formatDate(to)}`;
}

export function buildSupportHelp(
  t: TFunction<"support">,
  key: "overview" | "inbox" | "queues" | "sla" | "knowledge" | "reports" | "admin"
): PageHelpContent {
  const raw = (t as unknown as (k: string, o: { returnObjects: true }) => {
    summary: string;
    workflowSteps: readonly string[];
    keyConcepts: readonly { term: string; definition: string }[];
    proTips: readonly string[];
    faqs: readonly { question: string; answer: string }[];
  })(`help.${key}`, { returnObjects: true });

  return {
    summary: raw.summary,
    workflowSteps: raw.workflowSteps.map((text, idx) => ({
      step: idx + 1,
      title: text,
      description: text
    })),
    keyConcepts: raw.keyConcepts.map((kc) => ({
      term: kc.term,
      explanation: kc.definition
    })),
    proTips: [...raw.proTips],
    faqs: [...raw.faqs]
  };
}

export function translateStatus(t: TFunction<"support">, status: SupportCaseStatus): string {
  switch (status) {
    case "New": return t("statuses.New");
    case "Open": return t("statuses.Open");
    case "Resolved": return t("statuses.Resolved");
    case "Closed": return t("statuses.Closed");
    case "Cancelled": return t("statuses.Cancelled");
    case "Merged": return t("statuses.Merged");
  }
}

export function translatePriority(t: TFunction<"support">, priority: SupportPriority): string {
  switch (priority) {
    case "Low": return t("priorities.Low");
    case "Normal": return t("priorities.Normal");
    case "High": return t("priorities.High");
    case "Urgent": return t("priorities.Urgent");
  }
}

export function translateSeverity(t: TFunction<"support">, severity: SupportSeverity): string {
  switch (severity) {
    case "Minor": return t("severities.Minor");
    case "Normal": return t("severities.Normal");
    case "Major": return t("severities.Major");
    case "Critical": return t("severities.Critical");
  }
}

export function translateChannel(t: TFunction<"support">, channel: string): string {
  switch (channel) {
    case "Manual": return t("channels.Manual");
    case "Email": return t("channels.Email");
    case "WhatsApp": return t("channels.WhatsApp");
    case "Phone": return t("channels.Phone");
    case "Portal": return t("channels.Portal");
    case "Chat": return t("channels.Chat");
    default: return channel;
  }
}

export function translateWaitingOn(t: TFunction<"support">, waitingOn: string): string {
  switch (waitingOn) {
    case "Customer": return t("waitingOn.Customer");
    case "InternalTeam": return t("waitingOn.InternalTeam");
    case "ThirdParty": return t("waitingOn.ThirdParty");
    case "None": return t("waitingOn.None");
    default: return waitingOn;
  }
}

export function translatePerspective(t: TFunction<"support">, key: string): string {
  switch (key) {
    case "all": return t("perspectives.all");
    case "mine": return t("perspectives.mine");
    case "unassigned": return t("perspectives.unassigned");
    case "open": return t("perspectives.open");
    case "resolved": return t("perspectives.resolved");
    case "closed": return t("perspectives.closed");
    case "critical": return t("perspectives.critical");
    default: return key;
  }
}

export function translateHandoffState(t: TFunction<"support">, state: string): string {
  switch (state) {
    case "Requested": return t("handoffStates.Requested");
    case "Accepted": return t("handoffStates.Accepted");
    case "InProgress": return t("handoffStates.InProgress");
    case "Completed": return t("handoffStates.Completed");
    case "Rejected": return t("handoffStates.Rejected");
    case "Cancelled": return t("handoffStates.Cancelled");
    default: return state;
  }
}

export function translateHandoffCapability(t: TFunction<"support">, cap: string): string {
  switch (cap) {
    case "service": return t("handoffCapabilities.service");
    case "quality": return t("handoffCapabilities.quality");
    case "returns": return t("handoffCapabilities.returns");
    case "refunds": return t("handoffCapabilities.refunds");
    case "crm": return t("handoffCapabilities.crm");
    default: return cap;
  }
}

export function translateFulfillmentState(t: TFunction<"support">, state: string): string {
  switch (state) {
    case "NotRequired": return t("fulfillmentStates.NotRequired");
    case "Pending": return t("fulfillmentStates.Pending");
    case "PartiallyFulfilled": return t("fulfillmentStates.PartiallyFulfilled");
    case "Fulfilled": return t("fulfillmentStates.Fulfilled");
    case "Backordered": return t("fulfillmentStates.Backordered");
    default: return t("fulfillmentStates.unknown");
  }
}

export function translateKnowledgeStatus(t: TFunction<"support">, status: string): string {
  switch (status) {
    case "Draft": return t("knowledgeStatuses.Draft");
    case "InReview": return t("knowledgeStatuses.InReview");
    case "Published": return t("knowledgeStatuses.Published");
    case "Retired": return t("knowledgeStatuses.Retired");
    default: return status;
  }
}

export function translateKnowledgeLocale(t: TFunction<"support">, locale: string): string {
  if (locale.toLowerCase() === "ar") return t("locales.ar");
  if (locale.toLowerCase() === "en") return t("locales.en");
  return locale;
}

export function translateQueueName(t: TFunction<"support">, name: string): string {
  if (name === "New / Unassigned") return t("queues.default");
  return name;
}

export function translateKnownIssueStatus(t: TFunction<"support">, status: string): string {
  switch (status) {
    case "Open": return t("knownIssueStatuses.Open");
    case "Mitigated": return t("knownIssueStatuses.Mitigated");
    case "Resolved": return t("knownIssueStatuses.Resolved");
    case "Retired": return t("knownIssueStatuses.Retired");
    default: return status;
  }
}

export function translateReportMetric(t: TFunction<"support">, code: string): string {
  const key = `reports.metrics.${code}`;
  return (t as unknown as (k: string, o?: { defaultValue?: string }) => string)(key, { defaultValue: code });
}

export function translateReportDefinition(t: TFunction<"support">, code: string): string {
  return t(`reports.definitions.${code}`, { defaultValue: code });
}

export function formatReportMetric(
  t: TFunction<"support">,
  value: number | null | undefined,
  unit: string,
  count?: number | null
): string {
  if (value === null || value === undefined || ((unit === "percent" || unit === "seconds") && (count === 0 || count === null || count === undefined))) {
    return t("labels.metricUnavailable");
  }
  if (unit === "count") return new Intl.NumberFormat("en-US").format(value);
  if (unit === "percent") return `${value.toFixed(1)}%`;
  if (unit === "seconds") {
    if (value >= 3600) return `${(value / 3600).toFixed(1)} ${t("reports.units.hours")}`;
    if (value >= 60) return `${(value / 60).toFixed(1)} ${t("reports.units.minutes")}`;
    return `${value.toFixed(1)} ${t("reports.units.seconds")}`;
  }
  return `${value}`;
}

export function formatVersionTag(versionNumber: number): string {
  return `v${versionNumber}`;
}
