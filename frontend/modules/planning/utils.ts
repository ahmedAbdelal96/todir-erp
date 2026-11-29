import type { MoneyValue } from "../../components/contracts/domain-values.ts";
import { normalizeDecimalInput, isValidDecimal } from "../../components/formatting/decimal-parser.ts";

export function toMoney(amount: number | string | null | undefined, currency: string): MoneyValue | null {
  if (amount === null || amount === undefined) return null;
  const str = String(amount).trim();
  if (!str) return null;
  return { amount: str, currency };
}

export function parseSafeDecimal(
  input: string | null | undefined,
  options?: { allowNegative?: boolean; requirePositive?: boolean }
): { value: number; isValid: boolean; normalized: string } {
  if (!input) {
    return { value: NaN, isValid: false, normalized: "" };
  }
  const normalized = normalizeDecimalInput(input);
  if (!normalized || !isValidDecimal(normalized)) {
    return { value: NaN, isValid: false, normalized: "" };
  }
  const val = Number(normalized);
  if (!Number.isFinite(val)) {
    return { value: NaN, isValid: false, normalized: "" };
  }
  if (!options?.allowNegative && val < 0) {
    return { value: val, isValid: false, normalized };
  }
  if (options?.requirePositive && val <= 0) {
    return { value: val, isValid: false, normalized };
  }
  return { value: val, isValid: true, normalized };
}

export function canonicalDimensionString(dimKey: Record<string, unknown> | null | undefined): string {
  if (!dimKey || typeof dimKey !== "object" || Object.keys(dimKey).length === 0) {
    return "{}";
  }
  const sortedKeys = Object.keys(dimKey).sort();
  const sorted: Record<string, unknown> = {};
  for (const k of sortedKeys) {
    sorted[k] = dimKey[k];
  }
  return JSON.stringify(sorted);
}

export function formatDimensionSummary(dimKey: Record<string, unknown> | null | undefined): string[] {
  if (!dimKey || typeof dimKey !== "object") return [];
  return Object.entries(dimKey)
    .filter(([_, v]) => v !== null && v !== undefined && String(v).trim().length > 0)
    .map(([k, v]) => `${k}: ${String(v)}`);
}

export function makeRowKey(
  legalEntityId: string,
  metricCode: string,
  dimKey: Record<string, unknown> | null | undefined
): string {
  return `${legalEntityId}::${metricCode}::${canonicalDimensionString(dimKey)}`;
}

export function makeCellKey(
  legalEntityId: string,
  metricCode: string,
  dimKey: Record<string, unknown> | null | undefined,
  periodStart: string
): string {
  return `${makeRowKey(legalEntityId, metricCode, dimKey)}::${periodStart}`;
}

export function generateFiscalPeriods(startPeriod: string, endPeriod: string): string[] {
  if (!startPeriod || !endPeriod) return [startPeriod || "2027-01-01"];
  const startParts = startPeriod.split("-").map(Number);
  const endParts = endPeriod.split("-").map(Number);

  const startYear = startParts[0] ?? 2027;
  const startMonth = startParts[1] ?? 1;
  const endYear = endParts[0] ?? startYear;
  const endMonth = endParts[1] ?? 12;

  const periods: string[] = [];
  let y = startYear;
  let m = startMonth;

  while (y < endYear || (y === endYear && m <= endMonth)) {
    const monthStr = m < 10 ? `0${m}` : `${m}`;
    periods.push(`${y}-${monthStr}-01`);
    m++;
    if (m > 12) {
      m = 1;
      y++;
    }
  }

  return periods.length > 0 ? periods : [startPeriod];
}

export function formatMetricLabel(metricCode: string, t: (key: any) => string): string {
  if (!metricCode) return metricCode;
  const key = `metrics.${metricCode.toLowerCase()}`;
  const translated = t(key);
  return translated && translated !== key ? `${translated} (${metricCode})` : metricCode;
}

export function formatSourceBasis(sourceBasis: string | null | undefined, t: (key: any) => string): string {
  if (!sourceBasis) return "—";
  const lower = sourceBasis.toLowerCase();
  if (lower.includes("planning coordinate plus pinned actual snapshot") || lower.includes("pinned actual")) {
    return t("provenance.pinnedActual");
  }
  if (lower.includes("ledger")) {
    return t("provenance.ledgerActual");
  }
  if (lower.includes("subledger")) {
    return t("provenance.subledgerActual");
  }
  if (lower.includes("manual") || lower.includes("input")) {
    return t("provenance.manualInput");
  }
  if (lower.includes("formula") || lower.includes("calculated")) {
    return t("provenance.formulaCalculated");
  }
  return sourceBasis;
}

export function formatCycleType(cycleType: string | null | undefined, t: (key: any) => string): string {
  if (!cycleType) return "—";
  const key = `cycleTypes.${cycleType}`;
  const translated = t(key);
  return translated && translated !== key ? translated : cycleType;
}

export function formatVersionKind(kind: string | null | undefined, t: (key: any) => string): string {
  if (!kind) return "—";
  const key = `versionKinds.${kind}`;
  const translated = t(key);
  return translated && translated !== key ? translated : kind;
}
